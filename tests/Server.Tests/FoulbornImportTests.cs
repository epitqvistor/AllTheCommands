using DualMod.AllTheCommands.Server;
using DualMod.AllTheCommands.Server.Foulborn;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.ServerBridge;
using Xunit;

namespace AllTheCommands.Server.Tests;

/// <summary>Pasting a whole character: codes are made in order; once the inventory is full the rest wait.</summary>
public sealed class FoulbornImportTests
{
    internal sealed class NullSink : IGatewayPacketSink
    {
        public Task SendPacketAsync(string connectionId, ushort opcode, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SendChatReplyAsync(string connectionId, string text, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    /// <summary>A player GM Commands is loaded for, with /item and /item_give.</summary>
    sealed class GmCommands : ICommandHost
    {
        public (IReadOnlyList<CommandInfo>? Commands, string? Error) GetCommands(string connectionId) =>
            ([new CommandInfo("item", "/item", []), new CommandInfo("item_give", "/item_give", [])], null);

        public Task<CommandRunResult> RunAsync(string connectionId, string commandLine, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public IEnumerable<ValueOption>? GetValues(string kind) => null;
    }

    internal static readonly ServerAccess GmAccess = new(new GmCommands());

    static FbModInfo Mod(string id) => new(id, id, 1, 1, [], [1], [new FbStatRange(id + "_s", 1, 5)], [id], "test", 0);

    sealed class Catalog : IFoulbornCatalog
    {
        public IReadOnlyList<FbClassInfo> Classes => [];
        public IReadOnlyList<FbBaseInfo> Bases => [];
        public IReadOnlyList<FbUniqueInfo> Uniques => [];
        public (FbBaseInfo Base, IReadOnlyList<FbModInfo> Implicits, int MaxPrefixes, int MaxSuffixes)? BaseDetail(string baseId) => null;
        public FbUniqueDetailResponse? UniqueDetail(string name) => null;
        public IReadOnlyList<FbModInfo>? Pool(string pool, string baseId, string unique, int itemLevel, out string? error) { error = null; return []; }
        public RuleContext? Context(FbSpec spec, out string? error)
        {
            error = spec.BaseId == "missing" ? "No craftable base \"missing\"." : null;
            return error is null ? new RuleContext([], [], [], _ => null, _ => null, 3, 3, true) : null;
        }
        public FbModInfo? AnyMod(string id) => id == "Life" ? Mod(id) : null;
        public IReadOnlyList<string> Word(FbModInfo mod, IReadOnlyList<int> values) => mod.Lines;
    }

    sealed class Host(int room, bool catalogThrows = false, Task? gate = null) : IFoulbornHost
    {
        public List<string> Made { get; } = [];
        public IFoulbornCatalog? CatalogFor(string connectionId, out string? error)
        {
            if (catalogThrows) throw new InvalidOperationException("catalog broke");
            error = null;
            return new Catalog();
        }
        public async Task<FbBuildOutcome> BuildAsync(string connectionId, FoulbornPlan plan, bool deliver, CancellationToken cancellationToken)
        {
            if (gate is not null) await gate;
            return Build(plan);
        }
        FbBuildOutcome Build(FoulbornPlan plan)
        {
            if (Made.Count >= room) return new FbBuildOutcome(false, false, "No room in the inventory.", null, NoRoom: true);
            Made.Add(plan.Spec.BaseId);
            return new FbBuildOutcome(true, true, "ok", null);
        }
        public FoulbornItemCode? Held(string connectionId, out uint itemId, out string? error) { itemId = 0; error = "none"; return null; }
        public Task<FbBuildOutcome> SimpleAsync(string connectionId, FoulbornItemCode code, CancellationToken cancellationToken)
        {
            if (Made.Count >= room) return Task.FromResult(new FbBuildOutcome(false, false, "No room in the inventory.", null, NoRoom: true));
            Made.Add("gem:" + code.Gem);
            return Task.FromResult(new FbBuildOutcome(true, true, "ok", null));
        }
    }

    static string Code(string baseId) => $$"""ATC:{"base":"{{baseId}}","rarity":"rare","mods":[{"id":"Life","v":[3]}]}""";

    [Fact]
    public async Task Gems_go_through_the_same_queue_and_wait_for_room()
    {
        var host = new Host(room: 2);
        var server = new FoulbornServer(new ClientBridgeHost(new NullSink()), host, GmAccess, allowFree: true);
        string gem = """ATC:{"gem":"Precision","level":21,"quality":20}""";
        var response = await server.ImportAsync("conn", new FbImportRequest(1, [Code("a"), gem, gem]), CancellationToken.None);
        Assert.Equal(["a", "gem:Precision"], host.Made);
        Assert.Equal([gem], response.Remaining);
        var parsed = FoulbornItemCode.Parse(gem, out _)!;
        Assert.True(parsed.IsSimple);
        Assert.Equal(21, parsed.GemLevel);
        Assert.Equal(20, parsed.Quality);
    }

    static FoulbornServer Server(Host host) => new(new ClientBridgeHost(new NullSink()), host, GmAccess, allowFree: true);

    [Fact]
    public async Task Codes_past_the_per_import_cap_come_back_instead_of_vanishing()
    {
        var host = new Host(room: 1000);
        var codes = Enumerable.Range(0, FoulbornProtocol.MaxImportCodes + 5).Select(i => Code("b" + i)).ToArray();
        var response = await Server(host).ImportAsync("conn", new FbImportRequest(1, codes), CancellationToken.None);
        Assert.Equal(FoulbornProtocol.MaxImportCodes, response.Made);
        Assert.Equal(codes.Length, response.Total);
        Assert.Equal(codes.Skip(FoulbornProtocol.MaxImportCodes), response.Remaining);
    }

    [Fact]
    public async Task A_catalog_failure_answers_and_keeps_every_code()
    {
        var codes = new[] { Code("a"), Code("b") };
        var response = await Server(new Host(room: 5, catalogThrows: true))
            .ImportAsync("conn", new FbImportRequest(1, codes), CancellationToken.None);
        Assert.Equal(0, response.Made);
        Assert.Single(response.Problems);
        Assert.Equal(codes, response.Remaining);
    }

    [Fact]
    public async Task An_import_while_another_is_being_made_keeps_its_codes()
    {
        var gate = new TaskCompletionSource();
        var host = new Host(room: 5, gate: gate.Task);
        var server = Server(host);
        var first = server.ImportAsync("conn", new FbImportRequest(1, [Code("a")]), CancellationToken.None);
        var second = await server.ImportAsync("conn", new FbImportRequest(2, [Code("b"), Code("c")]), CancellationToken.None);
        Assert.Equal([Code("b"), Code("c")], second.Remaining);
        Assert.Equal(0, second.Made);
        // Busy, not full: the client tells the player to try again rather than to make room.
        Assert.True(second.Busy);
        gate.SetResult();
        Assert.Equal(1, (await first).Made);
    }

    [Fact]
    public async Task An_overlong_code_is_refused_not_parsed()
    {
        string huge = "ATC:{\"base\":\"a\",\"rarity\":\"rare\",\"mods\":[]" + new string(' ', FoulbornProtocol.MaxCodeLength) + "}";
        var response = await Server(new Host(room: 5)).ImportAsync("conn", new FbImportRequest(1, [huge, Code("b")]), CancellationToken.None);
        Assert.Equal(1, response.Made);
        Assert.Contains("longer than", response.Problems.Single());
    }

    [Fact]
    public void Mod_lookup_reports_ids_past_the_cap_as_missing()
    {
        var ids = Enumerable.Repeat("Life", FoulbornProtocol.MaxFreeSpecMods).Append("Extra").ToArray();
        var response = Server(new Host(room: 1)).ModLookup("conn", new FbModLookupRequest(1, ids));
        Assert.Equal(FoulbornProtocol.MaxFreeSpecMods, response.Mods.Count);
        Assert.Equal(["Extra"], response.Missing);
    }

    [Fact]
    public async Task Codes_after_a_full_inventory_come_back_to_try_again()
    {
        var host = new Host(room: 2);
        var server = new FoulbornServer(new ClientBridgeHost(new NullSink()), host, GmAccess, allowFree: true);
        var codes = new[] { Code("a"), Code("missing"), Code("b"), Code("c"), Code("d") };
        var response = await server.ImportAsync("conn", new FbImportRequest(1, codes), CancellationToken.None);
        Assert.Equal(["a", "b"], host.Made);
        Assert.Equal(2, response.Made);
        Assert.Single(response.Problems);
        Assert.Equal([Code("c"), Code("d")], response.Remaining);
        Assert.False(response.Busy);

        var again = await new FoulbornServer(new ClientBridgeHost(new NullSink()), new Host(room: 5), GmAccess, allowFree: true)
            .ImportAsync("conn", new FbImportRequest(2, response.Remaining!), CancellationToken.None);
        Assert.Equal(2, again.Made);
        Assert.Empty(again.Remaining ?? []);
    }
}
