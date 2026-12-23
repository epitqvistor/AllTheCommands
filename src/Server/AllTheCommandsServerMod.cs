using System.Collections.Concurrent;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.ServerBridge;

namespace DualMod.AllTheCommands.Server;

/// <summary>
/// Server half of <c>all-the-commands</c>: answers catalog, completion and execute requests over <see cref="ClientBridgeHost"/>.
/// Commands run through the player's real chat commands (<see cref="ICommandHost.RunAsync"/>); this class only checks
/// that the requested command is one the player could type in chat (the Gateway's, the modules' and the mods') and that
/// one command per player runs at a time.
/// </summary>
public sealed class AllTheCommandsServerMod : IDisposable
{
    private readonly ClientBridgeHost _bridge;
    private readonly ICommandHost _host;
    private readonly ServerAccess _access;
    private readonly Action<string> _log;
    private readonly List<IDisposable> _subscriptions = [];
    private readonly ConcurrentDictionary<string, byte> _running = new(StringComparer.Ordinal);

    public AllTheCommandsServerMod(ClientBridgeHost bridge, ICommandHost host, Action<string>? log = null, ServerAccess? access = null)
    {
        ArgumentNullException.ThrowIfNull(bridge);
        ArgumentNullException.ThrowIfNull(host);
        _bridge = bridge;
        _host = host;
        _access = access ?? new ServerAccess(host, log: log);
        _log = log ?? (_ => { });
    }

    public void Attach()
    {
        string channel = AllTheCommandsProtocol.ChannelName;
        _subscriptions.Add(_bridge.On<CatalogRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, BuildCatalog(session.ConnectionId, request.RequestId), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<ValuesRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, BuildValues(session.ConnectionId, request), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<ExecuteRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, await ExecuteAsync(session.ConnectionId, request, ct), cancellationToken: ct)));
    }

    /// <summary>Answers the unique roll editor's requests with <paramref name="rolls"/>.</summary>
    public void AttachRolls(IUniqueRollsHost rolls)
    {
        ArgumentNullException.ThrowIfNull(rolls);
        string channel = AllTheCommandsProtocol.ChannelName;
        _subscriptions.Add(_bridge.On<RollsRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, DescribeRolls(rolls, session.ConnectionId, request), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<RollsBuildRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, await BuildRollsAsync(rolls, session.ConnectionId, request, ct), cancellationToken: ct)));
    }

    public RollsResponse DescribeRolls(IUniqueRollsHost rolls, string connectionId, RollsRequest request)
    {
        if (_access.Refusal(connectionId, Handler.Rolls) is { } refusal)
            return new RollsResponse(request.RequestId, request.Unique, false, refusal, []);
        try { return rolls.Describe(connectionId, request, MayTypeValues(connectionId, request.Unique)); }
        catch (Exception ex)
        {
            _log($"[all-the-commands] rolls of '{request.Unique}' failed: {ex.Message}");
            return new RollsResponse(request.RequestId, request.Unique, false, "The server could not read that unique.", []);
        }
    }

    public async Task<RollsBuildResponse> BuildRollsAsync(IUniqueRollsHost rolls, string connectionId, RollsBuildRequest request, CancellationToken ct)
    {
        if (_access.Refusal(connectionId, Handler.RollsBuild) is { } refusal)
            return new RollsBuildResponse(request.RequestId, request.Unique, false, refusal);
        // One item build per player at a time, as with commands.
        if (!_running.TryAdd(connectionId, 0))
            return new RollsBuildResponse(request.RequestId, request.Unique, false, "Another command is still running.");
        try { return await rolls.BuildAsync(connectionId, request, MayTypeValues(connectionId, request.Unique), ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log($"[all-the-commands] making '{request.Unique}' failed: {ex.Message}");
            return new RollsBuildResponse(request.RequestId, request.Unique, false, "The server could not make that unique.");
        }
        finally { _running.TryRemove(connectionId, out _); }
    }

    /// <summary>Whether the player may type this unique's values: one that takes them, and a player who may make a free-mode
    /// item. Any other gets the game's values.</summary>
    private bool MayTypeValues(string connectionId, string unique) =>
        OwnValues.Allowed(unique) && _access.Refusal(connectionId, Handler.FbBuildFree) is null;

    public CatalogResponse BuildCatalog(string connectionId, int requestId)
    {
        var (commands, error) = OfferedCommands(connectionId, Handler.Catalog); // logs and refuses if a command builder throws
        return commands is null
            ? new CatalogResponse(requestId, false, error, [])
            : new CatalogResponse(requestId, true, null, WithMods(connectionId, commands));
    }

    /// <summary>The commands with the mod each comes from; as they are when that cannot be told.</summary>
    private IReadOnlyList<CommandInfo> WithMods(string connectionId, IReadOnlyList<CommandInfo> commands)
    {
        try
        {
            IReadOnlyDictionary<string, CommandMod> mods = _host.GetMods(connectionId);
            return [.. commands.Select(c => mods.TryGetValue(c.Name, out CommandMod? mod) ? c with { ModId = mod.Id, ModName = mod.Name } : c)];
        }
        catch (Exception ex)
        {
            _log($"[all-the-commands] could not tell which mods the commands come from: {ex.Message}");
            return commands;
        }
    }

    public ValuesResponse BuildValues(string connectionId, ValuesRequest request)
    {
        string kind = request.Kind ?? string.Empty;
        string query = (request.Query ?? string.Empty).Trim();
        ValuesResponse None() => new(request.RequestId, kind, query, [], 0);
        if (string.IsNullOrWhiteSpace(kind))
            return None();
        try
        {
            return _access.Refusal(connectionId, Handler.Values) is null ? RankValues(connectionId, request, kind, query) : None();
        }
        catch (Exception ex)
        {
            _log($"[all-the-commands] values of '{kind}' failed: {ex.Message}");
            return None();
        }
    }

    private ValuesResponse RankValues(string connectionId, ValuesRequest request, string kind, string query)
    {
        int limit = Math.Clamp(request.Limit, 1, AllTheCommandsProtocol.MaxValues(kind));
        if (_host.GetValues(connectionId, kind) is not { } all)
            return new ValuesResponse(request.RequestId, kind, query, [], 0);

        // Best first: exact, then prefix, then contains (value or detail); alphabetical inside each rank.
        all = request.Filter switch
        {
            AllTheCommandsProtocol.UniqueValues => all.Where(v => v.Unique),
            AllTheCommandsProtocol.BaseValues => all.Where(v => !v.Unique),
            _ => all,
        };
        var ranked = all
            .Select(v => (Value: v, Rank: Rank(v, query)))
            .Where(x => x.Rank >= 0)
            .OrderBy(x => x.Rank)
            // The notables' rows show their names, which their ids can differ from.
            .ThenBy(x => kind == AllTheCommandsProtocol.ClusterNotableKind ? x.Value.Detail : ItemSuggestions.Name(x.Value), StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new ValuesResponse(request.RequestId, kind, query,
            [.. ranked.Take(limit).Select(x => x.Value)], ranked.Count);
    }

    private static int Rank(ValueOption option, string query)
    {
        if (query.Length == 0) return 3;
        string name = ItemSuggestions.Name(option);
        if (name.Equals(query, StringComparison.OrdinalIgnoreCase)) return 0;
        if (name.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 1;
        if (name.Contains(query, StringComparison.OrdinalIgnoreCase)) return 2;
        return option.Detail.Contains(query, StringComparison.OrdinalIgnoreCase)
            || option.Value.Contains(query, StringComparison.OrdinalIgnoreCase) ? 3 : -1;
    }

    public async Task<ExecuteResponse> ExecuteAsync(string connectionId, ExecuteRequest request, CancellationToken cancellationToken)
    {
        string name = (request.Command ?? string.Empty).Trim().TrimStart('/');
        string arguments = (request.Arguments ?? string.Empty).Trim();

        ExecuteResponse Fail(string message) => new(request.RequestId, name, false, message, []);

        if (name.Length == 0 || name.Any(char.IsWhiteSpace))
            return Fail("No command was chosen.");
        if (arguments.Length > AllTheCommandsProtocol.MaxArgumentsLength)
            return Fail($"The arguments are longer than {AllTheCommandsProtocol.MaxArgumentsLength} characters.");
        if (arguments.Any(c => c is '\r' or '\n'))
            return Fail("The arguments cannot span several lines.");

        // Only the commands the window offers, which are the player's own chat commands: nothing chat could not run.
        var (commands, error) = OfferedCommands(connectionId, Handler.Execute);
        if (commands is null)
            return Fail(error ?? "The commands are not available.");
        if (!commands.Any(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            return Fail($"/{name} is not a chat command.");

        if (!_running.TryAdd(connectionId, 0))
            return Fail("Another command is still running.");
        try
        {
            string line = arguments.Length == 0 ? $"/{name}" : $"/{name} {arguments}";
            CommandRunResult result = await _host.RunAsync(connectionId, line, cancellationToken);
            if (!result.Handled)
                return new ExecuteResponse(request.RequestId, name, false, $"/{name} was not recognised.", result.Replies);

            bool usageError = result.Replies.Any(IsFailureReply);
            string message = result.Replies.FirstOrDefault(r => !string.IsNullOrWhiteSpace(r))?.Trim()
                ?? $"/{name} ran.";
            return new ExecuteResponse(request.RequestId, name, !usageError, message, result.Replies);
        }
        catch (InvalidOperationException ex)
        {
            return Fail(ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log($"/{name} failed: {ex}");
            return Fail($"/{name} failed: {ex.Message}");
        }
        finally
        {
            _running.TryRemove(connectionId, out _);
        }
    }

    /// <summary>Every chat command the player can type, once each (the first registration is the one chat runs); null with
    /// an error when the player is not in game.</summary>
    private (IReadOnlyList<CommandInfo>? Commands, string? Error) OfferedCommands(string connectionId, Handler handler)
    {
        var (commands, error) = _access.Allow(connectionId, handler);
        if (commands is null)
            return (null, error);

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return ([.. commands.Where(c => !string.IsNullOrWhiteSpace(c.Name) && names.Add(c.Name))], null);
    }

    /// <summary>The replies ChatCommands and GameEvents.Command use when a command did not do its work.</summary>
    public static bool IsFailureReply(string reply) =>
        reply.StartsWith("Usage: ", StringComparison.Ordinal)
        || reply.StartsWith("Unknown command ", StringComparison.Ordinal)
        || (reply.StartsWith('/') && (reply.Contains(" failed (", StringComparison.Ordinal)
            || reply.Contains("was built for another LocalExile version", StringComparison.Ordinal)));

    public void Dispose()
    {
        foreach (IDisposable subscription in _subscriptions)
            subscription.Dispose();
        _subscriptions.Clear();
    }
}
