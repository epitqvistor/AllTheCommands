using System.Collections.Concurrent;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.ServerBridge;

namespace DualMod.AllTheCommands.Server.Foulborn;

/// <summary>
/// Server half of the Foulborn Creator tab: answers its class, base, unique, modifier and build requests. Lists are
/// filtered and paged here; the data and the item itself come from <see cref="IFoulbornHost"/> (the live Gateway).
/// One build per player at a time.
/// </summary>
public sealed class FoulbornServer : IDisposable
{
    private readonly ClientBridgeHost _bridge;
    private readonly IFoulbornHost _host;
    private readonly Action<string> _log;
    private readonly List<IDisposable> _subscriptions = [];
    private readonly ConcurrentDictionary<string, byte> _building = new(StringComparer.Ordinal), _reading = new(StringComparer.Ordinal);
    private readonly ServerAccess _access;
    private readonly bool _allowFree;

    /// <param name="allowFree">The server's freeMode setting: whether free-mode specs (no game rules) are built at all.</param>
    public FoulbornServer(ClientBridgeHost bridge, IFoulbornHost host, ServerAccess access, bool allowFree, Action<string>? log = null)
    {
        ArgumentNullException.ThrowIfNull(bridge);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(access);
        _bridge = bridge;
        _host = host;
        _access = access;
        _allowFree = allowFree;
        _log = log ?? (_ => { });
    }

    private const string FreeModeOff = "Free mode is off on this server (all-the-commands setting freeMode).";

    /// <summary>The player's catalog, or null with why: also when the player may not use the window.</summary>
    private IFoulbornCatalog? Catalog(string connectionId, Handler handler, out string? error)
    {
        error = _access.Refusal(connectionId, handler);
        return error is null ? _host.CatalogFor(connectionId, out error) : null;
    }

    public void Attach()
    {
        string channel = AllTheCommandsProtocol.ChannelName;
        _subscriptions.Add(_bridge.On<FbClassesRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, Classes(session.ConnectionId, request), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<FbBasesRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, Bases(session.ConnectionId, request), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<FbUniquesRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, Uniques(session.ConnectionId, request), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<FbBaseDetailRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, BaseDetail(session.ConnectionId, request), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<FbUniqueDetailRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, UniqueDetail(session.ConnectionId, request), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<FbModsRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, Mods(session.ConnectionId, request), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<FbImportRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, await ImportAsync(session.ConnectionId, request, ct), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<FbHeldItemRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, HeldItem(session.ConnectionId, request), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<FbModLookupRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, ModLookup(session.ConnectionId, request), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<FbModTextRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, ModText(session.ConnectionId, request), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<FbItemTextRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, ItemText(session.ConnectionId, request), cancellationToken: ct)));
        _subscriptions.Add(_bridge.On<FbBuildRequest>(channel, async (session, request, ct) =>
            await session.SendAsync(channel, await BuildAsync(session.ConnectionId, request, ct), cancellationToken: ct)));
    }

    public FbClassesResponse Classes(string connectionId, FbClassesRequest request) =>
        Guard(() => Catalog(connectionId, Handler.FbClasses, out string? error) is { } catalog
                ? new FbClassesResponse(request.RequestId, true, null, catalog.Classes)
                : new FbClassesResponse(request.RequestId, false, error ?? "The game data is not loaded.", []),
            ex => new FbClassesResponse(request.RequestId, false, ex.Message, []));

    public FbBasesResponse Bases(string connectionId, FbBasesRequest request) =>
        Guard(() =>
        {
            if (Catalog(connectionId, Handler.FbBases, out _) is not { } catalog) return new FbBasesResponse(request.RequestId, [], 0, 0);
            var matches = Ranked(catalog.Bases.Where(b => request.ClassId.Length == 0 || b.ClassId == request.ClassId),
                request.Query, b => b.Name, b => b.ClassName);
            var (page, offset) = Page(matches, request.Offset, request.Limit);
            return new FbBasesResponse(request.RequestId, page, matches.Count, offset);
        }, _ => new FbBasesResponse(request.RequestId, [], 0, 0));

    public FbUniquesResponse Uniques(string connectionId, FbUniquesRequest request) =>
        Guard(() =>
        {
            if (Catalog(connectionId, Handler.FbUniques, out _) is not { } catalog) return new FbUniquesResponse(request.RequestId, [], 0, 0);
            var matches = Ranked(catalog.Uniques.Where(u => (request.ClassId.Length == 0 || u.ClassId == request.ClassId)
                    && u.Legacy == request.Legacy && (!request.FoulbornOnly || u.Mutations > 0)),
                request.Query, u => u.Name, u => u.BaseName);
            var (page, offset) = Page(matches, request.Offset, request.Limit);
            return new FbUniquesResponse(request.RequestId, page, matches.Count, offset);
        }, _ => new FbUniquesResponse(request.RequestId, [], 0, 0));

    public FbBaseDetailResponse BaseDetail(string connectionId, FbBaseDetailRequest request) =>
        Guard(() =>
        {
            if (Catalog(connectionId, Handler.FbBaseDetail, out string? error) is not { } catalog)
                return new FbBaseDetailResponse(request.RequestId, null, [], 0, 0, error);
            return catalog.BaseDetail(request.BaseId) is { } detail
                ? new FbBaseDetailResponse(request.RequestId, detail.Base, detail.Implicits, detail.MaxPrefixes, detail.MaxSuffixes, null,
                    CrucibleFits(catalog, request.Crucible, FoulbornMode.Base, "", request.BaseId, request.ItemLevel))
                : new FbBaseDetailResponse(request.RequestId, null, [], 0, 0, $"No craftable base \"{request.BaseId}\".");
        }, ex => new FbBaseDetailResponse(request.RequestId, null, [], 0, 0, ex.Message));

    public FbUniqueDetailResponse UniqueDetail(string connectionId, FbUniqueDetailRequest request) =>
        Guard(() =>
        {
            if (Catalog(connectionId, Handler.FbUniqueDetail, out string? error) is not { } catalog)
                return new FbUniqueDetailResponse(request.RequestId, null, null, 0, [], [], [], error);
            var detail = catalog.UniqueDetail(request.Name) ?? new FbUniqueDetailResponse(0, null, null, 0, [], [], [],
                $"The server cannot create \"{request.Name}\".");
            return detail with
            {
                RequestId = request.RequestId,
                CrucibleFits = detail.Unique is null ? null
                    : CrucibleFits(catalog, request.Crucible, FoulbornMode.Unique, request.Name, "", detail.ItemLevel),
            };
        }, ex => new FbUniqueDetailResponse(request.RequestId, null, null, 0, [], [], [], ex.Message));

    /// <summary>Which of the last item's Crucible modifiers this one can have too; null when none was asked about.</summary>
    private static IReadOnlyList<string>? CrucibleFits(IFoulbornCatalog catalog, IReadOnlyList<string>? ids, string mode, string unique,
        string baseId, int itemLevel)
    {
        if (ids is not { Count: > 0 }) return null;
        var context = catalog.Context(new FbSpec(mode, unique, baseId, "rare", Math.Clamp(itemLevel, 1, 100), 0, false, []), out _);
        return [.. ids.Take(CrucibleItems.Slots).Where(id => context?.Crucible?.Invoke(id) is not null)];
    }

    public FbModsResponse Mods(string connectionId, FbModsRequest request) =>
        Guard(() =>
        {
            if (Catalog(connectionId, Handler.FbMods, out string? error) is not { } catalog)
                return new FbModsResponse(request.RequestId, request.Pool, [], 0, 0, [], error);
            if (catalog.Pool(request.Pool, request.BaseId, request.Unique, Math.Clamp(request.ItemLevel, 1, 100), out error) is not { } pool)
                return new FbModsResponse(request.RequestId, request.Pool, [], 0, 0, [], error);
            var (excludedIds, excludedFamilies) = Excluded(request);
            if (request.Pool == FoulbornPool.Crucible)
            {
                pool = CrucibleNodes.ForSlot(pool, request.Slot, excludedIds);
                excludedIds = [];
            }
            var matches = FilterMods(pool.Where(m => !excludedIds.Contains(m.Id) && !m.Families.Any(excludedFamilies.Contains)),
                request.Query, request.Side, request.Tag);
            var (page, offset) = Page(matches, request.Offset, request.Limit);
            var tags = pool.SelectMany(m => m.Tags).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
            return new FbModsResponse(request.RequestId, request.Pool, page, matches.Count, offset, tags, null);
        }, ex => new FbModsResponse(request.RequestId, request.Pool, [], 0, 0, [], ex.Message));

    /// <summary>Makes every item code (free mode) into the main inventory, in order; a code that fails is reported and
    /// the rest still go.</summary>
    public async Task<FbImportResponse> ImportAsync(string connectionId, FbImportRequest request, CancellationToken cancellationToken)
    {
        // Every code this request does not make (past the per-request cap, or left when the inventory fills or the
        // request fails) goes back as Remaining, so the client keeps it for the next Import: none is dropped silently.
        var all = (request.Codes ?? []).ToList();
        var codes = all.Take(FoulbornProtocol.MaxImportCodes).ToList();
        var problems = new List<string>();
        FbImportResponse Refused(string message, bool busy = false) =>
            new(request.RequestId, 0, all.Count, [message], all.Count > 0 ? all : null, busy);
        IFoulbornCatalog catalog;
        try
        {
            // Every code is a free-mode item (CheckFree below), so Import needs what free-mode Generate needs.
            if (_access.Refusal(connectionId, Handler.FbImport) is { } refusal) return Refused(refusal);
            if (!_allowFree) return Refused(FreeModeOff);
            if (_host.CatalogFor(connectionId, out string? error) is not { } found) return Refused(error ?? "The game data is not loaded.");
            catalog = found;
        }
        catch (Exception ex) { _log($"Item code import failed: {ex}"); return Refused(ex.Message); }
        if (!_building.TryAdd(connectionId, 0)) return Refused("Another item is still being made.", busy: true);
        int made = 0;
        List<string>? remaining = null;
        int next = 0;
        try
        {
            for (int i = 0; i < codes.Count && remaining is null; i++)
            {
                next = i + 1;
                string label = $"Item {i + 1}";
                try
                {
                    if (codes[i].Length > FoulbornProtocol.MaxCodeLength)
                    {
                        problems.Add($"{label}: the code is longer than {FoulbornProtocol.MaxCodeLength} characters.");
                        continue;
                    }
                    if (FoulbornItemCode.Parse(codes[i], out string? parseError) is not { } code) { problems.Add($"{label}: {parseError}"); continue; }
                    label = $"Item {i + 1} ({code.Unique ?? code.BaseId ?? code.Gem ?? code.Item})";
                    if (code.IsSimple)
                    {
                        var made1 = await _host.SimpleAsync(connectionId, code, cancellationToken);
                        if (made1.Success && made1.Delivered) made++;
                        else if (made1.NoRoom) remaining = [.. codes.Skip(i)];
                        else problems.Add($"{label}: {made1.Message}");
                        continue;
                    }
                    var spec = code.ToSpec(catalog.AnyMod);
                    if (catalog.Context(spec, out string? contextError) is not { } context) { problems.Add($"{label}: {contextError}"); continue; }
                    if (FoulbornRules.CheckFree(spec, context, catalog.AnyMod, out var errors) is not { } plan)
                    {
                        problems.Add($"{label}: {string.Join(" ", errors)}");
                        continue;
                    }
                    var outcome = await _host.BuildAsync(connectionId, plan, deliver: true, cancellationToken);
                    if (outcome.Success && outcome.Delivered) made++;
                    // The inventory is full: this code and every one after it wait for room.
                    else if (outcome.NoRoom) remaining = [.. codes.Skip(i)];
                    else problems.Add($"{label}: {outcome.Message}");
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _log($"Item code import failed: {ex}");
                    problems.Add($"{label}: {ex.Message}");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Cancelled midway (the connection closing): what was not reached is kept, not lost.
            remaining ??= [.. codes.Skip(Math.Max(0, next - 1))];
        }
        finally
        {
            _building.TryRemove(connectionId, out _);
        }
        if (all.Count > codes.Count)
        {
            remaining = [.. remaining ?? [], .. all.Skip(codes.Count)];
            problems.Add($"{all.Count - codes.Count} more code(s) wait for the next Import (at most {FoulbornProtocol.MaxImportCodes} at a time).");
        }
        return new FbImportResponse(request.RequestId, made, all.Count, problems, remaining);
    }

    /// <summary>The item on the cursor as a code, to edit it.</summary>
    public FbHeldItemResponse HeldItem(string connectionId, FbHeldItemRequest request) =>
        Guard(() => _access.Refusal(connectionId, Handler.FbHeldItem) is { } refusal
                ? new FbHeldItemResponse(request.RequestId, null, 0, refusal)
                : _host.Held(connectionId, out uint id, out string? error) is { } code
                ? new FbHeldItemResponse(request.RequestId, code.Write(), id, null)
                : new FbHeldItemResponse(request.RequestId, null, 0, error ?? "Nothing is held."),
            ex => new FbHeldItemResponse(request.RequestId, null, 0, ex.Message));

    /// <summary>Free mode: modifiers of the game data by id (a pasted item code names them).</summary>
    public FbModLookupResponse ModLookup(string connectionId, FbModLookupRequest request) =>
        Guard(() =>
        {
            if (Catalog(connectionId, Handler.FbModLookup, out string? error) is not { } catalog)
                return new FbModLookupResponse(request.RequestId, [], [], error ?? "The game data is not loaded.");
            var all = request.Ids ?? [];
            var ids = all.Take(FoulbornProtocol.MaxFreeSpecMods).ToList();
            var found = new List<FbModInfo>();
            // Ids past the cap are reported as missing, not left out silently.
            var missing = all.Skip(FoulbornProtocol.MaxFreeSpecMods).ToList();
            foreach (string id in ids)
            {
                if (catalog.AnyMod(id) is { } mod) found.Add(mod);
                else missing.Add(id);
            }
            return new FbModLookupResponse(request.RequestId, found, missing, null);
        }, ex => new FbModLookupResponse(request.RequestId, [], [], ex.Message));

    /// <summary>Reads modifiers typed or pasted as the item words them (<see cref="ModTextMatcher"/>).</summary>
    public FbModTextResponse ModText(string connectionId, FbModTextRequest request) =>
        Guard(() =>
        {
            FbModTextResponse Refused(string message) => new(request.RequestId, [], message);
            if (Catalog(connectionId, Handler.FbModText, out string? error) is not { } catalog)
                return Refused(error ?? "The game data is not loaded.");
            if (request.Free && !_allowFree) return Refused(FreeModeOff);
            var lines = (request.Lines ?? []).Where(l => l is { Length: > 0 and <= ModTextLines.MaxLength }).Take(FoulbornProtocol.MaxTextLines).ToList();
            string unique = request.Unique ?? "", baseId = request.BaseId ?? "";
            int itemLevel = Math.Clamp(request.ItemLevel, 1, 100);
            var found = ModTextMatcher.Match(lines, CopiedItemReader.Scope(catalog, baseId, unique, itemLevel, request.Free));
            if (request.Edit is { Values: not null } edit && lines.Count == 1 && catalog.AnyMod(edit.Id) is { } edited)
            {
                // The edited modifier's lines may have been read as several modifiers: it is still one.
                FbTextMod read = found.Count == 1 ? found[0]
                    : new FbTextMod(ModTextLines.Untag(lines[0]), [], "Those are several modifiers: edit one at a time.", []);
                found = [ModTextMatcher.WithEdit(read, lines[0], edited, edit.Values, catalog.Word)];
            }
            return new FbModTextResponse(request.RequestId, found, null);
        }, ex => new FbModTextResponse(request.RequestId, [], ex.Message));

    /// <summary>Reads an item copied in game or from Path of Building into an item code (<see cref="CopiedItemReader"/>).</summary>
    public FbItemTextResponse ItemText(string connectionId, FbItemTextRequest request) =>
        Guard(() =>
        {
            FbItemTextResponse Refused(string message) => new(request.RequestId, null, [], message);
            // The access gate first, as in BuildAsync; an item code is always free mode.
            if (Catalog(connectionId, Handler.FbItemText, out string? error) is not { } catalog)
                return Refused(error ?? "The game data is not loaded.");
            if (!_allowFree) return Refused(FreeModeOff);
            if (request.Text is { Length: > FoulbornProtocol.MaxItemTextLength }) return Refused($"The copied item is longer than {FoulbornProtocol.MaxItemTextLength} characters.");
            if (!_reading.TryAdd(connectionId, 0)) return Refused("Another copied item is still being read.");
            try
            {
                if (CopiedItemReader.Parse(request.Text, catalog, out error) is not { } item) return Refused(error ?? "That is no copied item.");
                var read = CopiedItemReader.Read(item, catalog);
                return new FbItemTextResponse(request.RequestId, read.Code?.Write(), read.Problems, read.Error);
            }
            finally { _reading.TryRemove(connectionId, out _); }
        }, ex => new FbItemTextResponse(request.RequestId, null, [], ex.Message));

    /// <summary>Checks the spec against the game data and the rules (<see cref="FoulbornRules"/>), then builds it.</summary>
    public async Task<FbBuildResponse> BuildAsync(string connectionId, FbBuildRequest request, CancellationToken cancellationToken)
    {
        FbBuildResponse Fail(string message, IReadOnlyList<string>? errors = null) =>
            new(request.RequestId, false, false, message, errors ?? [message], null);

        if (request.Spec is not { } spec) return Fail("No item was described.");
        // The access gate first, as in ImportAsync: a refused player learns nothing about the server's settings.
        if (_access.Refusal(connectionId, spec.Free ? Handler.FbBuildFree : Handler.FbBuild) is { } refusal) return Fail(refusal);
        if (spec.Free && !_allowFree)
            return Fail(FreeModeOff);
        if (_host.CatalogFor(connectionId, out string? error) is not { } catalog) return Fail(error ?? "The game data is not loaded.");
        RuleContext? context;
        try { context = catalog.Context(spec, out error); }
        catch (Exception ex) { _log($"Foulborn context failed: {ex}"); return Fail(ex.Message); }
        if (context is null) return Fail(error ?? "Unknown item.");
        FoulbornPlan? plan;
        IReadOnlyList<string> errors;
        // The free check reads the ALL mods catalog, built on first use over every modifier: a failure there answers
        // the request like any other instead of leaving it unanswered.
        try
        {
            plan = spec.Free
                ? FoulbornRules.CheckFree(spec, context, catalog.AnyMod, out errors)
                : FoulbornRules.Check(spec, context, out errors);
        }
        catch (Exception ex) { _log($"Foulborn check failed: {ex}"); return Fail(ex.Message); }
        if (plan is null)
            return Fail(errors.Count == 1 ? errors[0] : $"{errors.Count} problems: {errors[0]}", errors);

        if (!_building.TryAdd(connectionId, 0)) return Fail("Another item is still being made.");
        try
        {
            var outcome = await _host.BuildAsync(connectionId, plan, request.Deliver, cancellationToken);
            return new FbBuildResponse(request.RequestId, outcome.Success, outcome.Delivered, outcome.Message,
                outcome.Success ? [] : [outcome.Message], outcome.Preview);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log($"Foulborn build failed: {ex}");
            return Fail($"The item could not be made: {ex.Message}");
        }
        finally
        {
            _building.TryRemove(connectionId, out _);
        }
    }

    /// <summary>The request's exclusions, at most <see cref="FoulbornProtocol.MaxExcluded"/> of each: an item never has more
    /// modifiers (or families) than that, so a longer list only costs the server time.</summary>
    public static (HashSet<string> Ids, HashSet<int> Families) Excluded(FbModsRequest request) =>
        ((request.ExcludeIds ?? []).Take(FoulbornProtocol.MaxExcluded).ToHashSet(StringComparer.Ordinal),
         (request.ExcludeFamilies ?? []).Take(FoulbornProtocol.MaxExcluded).ToHashSet());

    /// <summary>Modifiers of one side ("prefix", "suffix") and tag that the query matches, fzf style (see
    /// <see cref="FuzzySearch"/>) on their wording, name, id or source; best match first.</summary>
    public static List<FbModInfo> FilterMods(IEnumerable<FbModInfo> pool, string? query, string? side, string? tag)
    {
        int generation = side switch { "prefix" => 1, "suffix" => 2, _ => 0 };
        return FuzzySearch.Filter(pool.Where(m =>
                (generation == 0 || m.Generation == generation)
                && (string.IsNullOrEmpty(tag) || m.Tags.Contains(tag, StringComparer.Ordinal))),
            query, m => [string.Join('\n', m.Lines), m.Name, m.Id, m.Source]);
    }

    /// <summary>The items the query matches, fzf style (see <see cref="FuzzySearch"/>) on the name or the detail: best
    /// match first, then by name.</summary>
    public static List<T> Ranked<T>(IEnumerable<T> items, string? query, Func<T, string> name, Func<T, string> detail) =>
        FuzzySearch.Filter(items.OrderBy(name, StringComparer.OrdinalIgnoreCase), query, item => [name(item), detail(item)]);

    public static (IReadOnlyList<T> Page, int Offset) Page<T>(IReadOnlyList<T> items, int offset, int limit)
    {
        limit = Math.Clamp(limit, 1, FoulbornProtocol.MaxPageSize);
        offset = Math.Clamp(offset, 0, Math.Max(0, items.Count - 1));
        return ([.. items.Skip(offset).Take(limit)], offset);
    }

    private T Guard<T>(Func<T> answer, Func<Exception, T> failed)
    {
        try { return answer(); }
        catch (Exception ex)
        {
            _log($"Foulborn request failed: {ex}");
            return failed(ex);
        }
    }

    public void Dispose()
    {
        foreach (IDisposable subscription in _subscriptions)
            subscription.Dispose();
        _subscriptions.Clear();
    }
}
