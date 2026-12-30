using DualMod.AllTheCommands.Server;
using DualMod.AllTheCommands.Server.Foulborn;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.ServerBridge;
using Xunit;

namespace AllTheCommands.Server.Tests;

/// <summary>The handler → chat command table (<see cref="ServerAccess.Commands"/>): complete, fail-closed, and a player
/// whose table lacks /item or /item_give gets no item and no item data from the window.</summary>
public sealed class HandlerCommandsTests
{
    private sealed class NullSink : IGatewayPacketSink
    {
        public Task SendPacketAsync(string connectionId, ushort opcode, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SendChatReplyAsync(string connectionId, string text, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    /// <summary>A player whose chat command table holds exactly <see cref="Names"/>.</summary>
    private sealed class Table(params string[] names) : ICommandHost
    {
        public string[] Names { get; set; } = names;
        public List<string> Ran { get; } = [];

        public (IReadOnlyList<CommandInfo>? Commands, string? Error) GetCommands(string connectionId) =>
            ([.. Names.Select(n => new CommandInfo(n, "/" + n, []))], null);

        public Task<CommandRunResult> RunAsync(string connectionId, string commandLine, CancellationToken cancellationToken)
        {
            Ran.Add(commandLine);
            return Task.FromResult(new CommandRunResult(true, ["ok"]));
        }

        public IEnumerable<ValueOption>? GetValues(string kind) => [new ValueOption("Iron Ring", "")];
    }

    /// <summary>Counts every call that got past the gate.</summary>
    private sealed class Counting : IFoulbornHost, IUniqueRollsHost
    {
        public int Calls { get; private set; }
        public List<bool> OwnValues { get; } = [];

        public IFoulbornCatalog? CatalogFor(string connectionId, out string? error) { Calls++; error = "no data"; return null; }
        public Task<FbBuildOutcome> BuildAsync(string connectionId, FoulbornPlan plan, bool deliver, CancellationToken cancellationToken) { Calls++; throw new NotSupportedException(); }
        public Task<FbBuildOutcome> SimpleAsync(string connectionId, FoulbornItemCode code, CancellationToken cancellationToken) { Calls++; throw new NotSupportedException(); }
        public FoulbornItemCode? Held(string connectionId, out uint itemId, out string? error) { Calls++; itemId = 0; error = "nothing held"; return null; }
        public RollsResponse Describe(string connectionId, RollsRequest request, bool ownValues) { Calls++; OwnValues.Add(ownValues); return new(request.RequestId, request.Unique, true, null, []); }
        public Task<RollsBuildResponse> BuildAsync(string connectionId, RollsBuildRequest request, bool ownValues, CancellationToken cancellationToken)
        {
            Calls++;
            OwnValues.Add(ownValues);
            return Task.FromResult(new RollsBuildResponse(request.RequestId, request.Unique, true, "made"));
        }
    }

    [Fact]
    public void Every_handler_has_a_chat_command()
    {
        foreach (Handler handler in Enum.GetValues<Handler>())
            Assert.True(ServerAccess.Commands.ContainsKey(handler), $"{handler} has no entry in ServerAccess.Commands");
    }

    [Fact]
    public void Every_request_the_server_answers_is_a_handler()
    {
        // Each C→S request record is one handler of the same name; a new request without a Handler fails here.
        var requests = typeof(CatalogRequest).Assembly.GetTypes()
            .Where(t => t.Name.EndsWith("Request", StringComparison.Ordinal) && t.Namespace == typeof(CatalogRequest).Namespace)
            .Select(t => t.Name[..^"Request".Length])
            .ToList();
        Assert.NotEmpty(requests);
        foreach (string name in requests)
            Assert.True(Enum.TryParse<Handler>(name, out _), $"{name}Request has no Handler");
    }

    [Fact]
    public void Item_handlers_need_item_and_free_ones_item_give()
    {
        Assert.Equal("item", ServerAccess.Commands[Handler.FbBuild]);
        Assert.Equal("item", ServerAccess.Commands[Handler.RollsBuild]);
        Assert.Equal("item_give", ServerAccess.Commands[Handler.FbBuildFree]);
        Assert.Equal("item_give", ServerAccess.Commands[Handler.FbImport]);
    }

    [Theory]
    [InlineData("Split Personality", true, true)]
    [InlineData("Split Personality", false, false)]
    [InlineData("Watcher's Eye", true, false)]
    public async Task Typed_roll_values_need_item_give_and_a_unique_that_takes_them(string unique, bool give, bool expected)
    {
        var table = give ? new Table("item", "item_give") : new Table("item");
        var host = new Counting();
        var mod = new AllTheCommandsServerMod(new ClientBridgeHost(new NullSink()), table, access: new ServerAccess(table));

        Assert.True(mod.DescribeRolls(host, "c1", new RollsRequest(1, unique)).Found);
        Assert.True((await mod.BuildRollsAsync(host, "c1", new RollsBuildRequest(2, unique, []), default)).Success);
        Assert.Equal([expected, expected], host.OwnValues);
    }

    [Fact]
    public void A_handler_missing_from_the_table_is_refused()
    {
        var access = new ServerAccess(new Table("item", "item_give"));
        string? refusal = access.Refusal("c1", (Handler)999);
        Assert.NotNull(refusal);
        Assert.Contains("does not know", refusal);
    }

    [Fact]
    public async Task A_player_without_item_gets_no_item_and_no_item_data()
    {
        var table = new Table("heal", "help");
        var host = new Counting();
        var access = new ServerAccess(table);
        var foulborn = new FoulbornServer(new ClientBridgeHost(new NullSink()), host, access, allowFree: true);
        var mod = new AllTheCommandsServerMod(new ClientBridgeHost(new NullSink()), table, access: access);
        const string noItem = "This needs the /item chat command, which you cannot use on this server.";

        Assert.Equal(noItem, foulborn.Classes("c1", new FbClassesRequest(1)).Error);
        Assert.Empty(foulborn.Bases("c1", new FbBasesRequest(2, "", "", 0, 10)).Bases);
        Assert.Equal(noItem, foulborn.UniqueDetail("c1", new FbUniqueDetailRequest(3, "Mageblood")).Error);
        Assert.Equal(noItem, foulborn.HeldItem("c1", new FbHeldItemRequest(4)).Error);
        Assert.Equal(noItem, foulborn.ModLookup("c1", new FbModLookupRequest(5, ["x"])).Error);
        Assert.Equal(noItem, (await foulborn.BuildAsync("c1", Build(free: false), default)).Message);
        Assert.Equal(noItem, mod.DescribeRolls(host, "c1", new RollsRequest(6, "Mageblood")).Error);
        Assert.Equal(noItem, (await mod.BuildRollsAsync(host, "c1", new RollsBuildRequest(7, "Mageblood", []), default)).Message);
        Assert.Equal(0, host.Calls);

        // The window still lists and runs what the player can type, and nothing else.
        Assert.Equal(["heal", "help"], mod.BuildCatalog("c1", 8).Commands.Select(c => c.Name));
        Assert.False((await mod.ExecuteAsync("c1", new ExecuteRequest(9, "item", "Mageblood"), default)).Success);
        Assert.True((await mod.ExecuteAsync("c1", new ExecuteRequest(10, "heal", ""), default)).Success);
        Assert.Equal(["/heal"], table.Ran);
    }

    [Fact]
    public async Task Free_mode_and_item_codes_need_item_give_even_with_item()
    {
        var host = new Counting();
        var table = new Table("item");
        var foulborn = new FoulbornServer(new ClientBridgeHost(new NullSink()), host, new ServerAccess(table), allowFree: true);
        const string noGive = "This needs the /item_give chat command, which you cannot use on this server.";

        Assert.Equal(noGive, (await foulborn.BuildAsync("c1", Build(free: true), default)).Message);
        Assert.Equal(noGive, (await foulborn.ImportAsync("c1", new FbImportRequest(1, ["ATC:{}"]), default)).Problems[0]);
        Assert.Equal(0, host.Calls);

        // A ruled build gets past the gate to the game data.
        Assert.Equal("no data", (await foulborn.BuildAsync("c1", Build(free: false), default)).Message);
        table.Names = ["item", "item_give"];
        Assert.Equal("no data", (await foulborn.BuildAsync("c1", Build(free: true), default)).Message);
    }

    /// <summary>This mod's own chat commands, checked with the player's table at hand (ServerAccess.Refusal(names, handler)).</summary>
    private static readonly Handler[] Typed = [Handler.Voidstones, Handler.AtlasAll, Handler.AutoDoors, Handler.ShroudWalker, Handler.WaypointsReset, Handler.QuestsReset, Handler.RecipesUnlock, Handler.Wombgifts, Handler.Hiveblood, Handler.StashUpgrade, Handler.StashClear, Handler.Dust];

    [Fact]
    public void Typed_commands_are_gated_like_the_window()
    {
        string[] every = [.. ServerAccess.Commands.Values.Where(c => c != ServerAccess.OwnTable).Distinct()];
        foreach (Handler handler in Typed)
        {
            string needed = ServerAccess.Commands[handler];
            Assert.NotEqual(ServerAccess.OwnTable, needed);
            var access = new ServerAccess(new Table());
            Assert.Null(access.Refusal(() => every, handler));
            Assert.Equal($"This needs the /{needed} chat command, which you cannot use on this server.",
                access.Refusal(() => every.Where(c => c != needed), handler));
            // Fail-closed: a table that cannot be built, or the server turned off, refuses.
            Assert.Equal(ServerAccess.CheckFailed, access.Refusal(() => throw new InvalidOperationException("no table"), handler));
            Assert.NotNull(new ServerAccess(new Table(), enabled: false).Refusal(() => every, handler));
        }
        Assert.NotNull(new ServerAccess(new Table()).Refusal(() => every, (Handler)999));
    }

    [Fact]
    public async Task Each_handler_is_gated_on_its_own_chat_command()
    {
        // One call per gated handler. Without exactly its command the call must stop at the gate; with every command it
        // must get through. A handler that passes the wrong Handler, or has no row here, fails.
        var calls = new Dictionary<Handler, Func<FoulbornServer, AllTheCommandsServerMod, Counting, Task>>
        {
            [Handler.FbClasses] = (f, _, _) => Task.FromResult(f.Classes("c1", new FbClassesRequest(1))),
            [Handler.FbBases] = (f, _, _) => Task.FromResult(f.Bases("c1", new FbBasesRequest(1, "", "", 0, 10))),
            [Handler.FbUniques] = (f, _, _) => Task.FromResult(f.Uniques("c1", new FbUniquesRequest(1, "", "", false, 0, 10))),
            [Handler.FbBaseDetail] = (f, _, _) => Task.FromResult(f.BaseDetail("c1", new FbBaseDetailRequest(1, "base", 86))),
            [Handler.FbUniqueDetail] = (f, _, _) => Task.FromResult(f.UniqueDetail("c1", new FbUniqueDetailRequest(1, "Mageblood"))),
            [Handler.FbMods] = (f, _, _) => Task.FromResult(f.Mods("c1", new FbModsRequest(1, "prefix", "base", "", 86, "", "", "", 0, 10, [], []))),
            [Handler.FbModLookup] = (f, _, _) => Task.FromResult(f.ModLookup("c1", new FbModLookupRequest(1, ["x"]))),
            [Handler.FbModText] = (f, _, _) => Task.FromResult(f.ModText("c1", new FbModTextRequest(1, ["x"], "base", "", 86, false))),
            [Handler.FbItemText] = (f, _, _) => Task.FromResult(f.ItemText("c1", new FbItemTextRequest(1, "Rarity: Normal\nRing"))),
            [Handler.FbHeldItem] = (f, _, _) => Task.FromResult(f.HeldItem("c1", new FbHeldItemRequest(1))),
            [Handler.FbImport] = (f, _, _) => f.ImportAsync("c1", new FbImportRequest(1, ["ATC:{}"]), default),
            [Handler.FbBuild] = (f, _, _) => f.BuildAsync("c1", Build(free: false), default),
            [Handler.FbBuildFree] = (f, _, _) => f.BuildAsync("c1", Build(free: true), default),
            [Handler.Rolls] = (_, m, h) => Task.FromResult(m.DescribeRolls(h, "c1", new RollsRequest(1, "Mageblood"))),
            [Handler.RollsBuild] = (_, m, h) => m.BuildRollsAsync(h, "c1", new RollsBuildRequest(1, "Mageblood", []), default),
        };
        string[] every = [.. ServerAccess.Commands.Values.Where(c => c != ServerAccess.OwnTable).Distinct()];

        foreach (Handler handler in Enum.GetValues<Handler>())
        {
            string needed = ServerAccess.Commands[handler];
            if (needed == ServerAccess.OwnTable) continue; // Catalog, Values, Execute: the test above
            if (Typed.Contains(handler)) continue; // this mod's chat commands: Typed_commands_are_gated_like_the_window
            Assert.True(calls.ContainsKey(handler), $"{handler} has no call in this test");
            foreach (bool has in new[] { false, true })
            {
                var table = new Table(has ? every : [.. every.Where(c => c != needed)]);
                var access = new ServerAccess(table);
                var host = new Counting();
                var foulborn = new FoulbornServer(new ClientBridgeHost(new NullSink()), host, access, allowFree: true);
                var mod = new AllTheCommandsServerMod(new ClientBridgeHost(new NullSink()), table, access: access);
                try { await calls[handler](foulborn, mod, host); } catch (NotSupportedException) { } // past the gate
                Assert.True(has ? host.Calls > 0 : host.Calls == 0, $"{handler} {(has ? "with" : "without")} /{needed}: {host.Calls} host calls");
            }
        }
    }

    [Fact]
    public async Task A_refused_build_says_why_before_the_free_mode_setting()
    {
        var foulborn = new FoulbornServer(new ClientBridgeHost(new NullSink()), new Counting(), new ServerAccess(new Table("item")), allowFree: false);
        Assert.Equal("This needs the /item_give chat command, which you cannot use on this server.",
            (await foulborn.BuildAsync("c1", Build(free: true), default)).Message);
    }

    private static FbBuildRequest Build(bool free) =>
        new(1, new FbSpec(FoulbornMode.Base, "", "base", "rare", 86, 0, false, [], Free: free), Deliver: true);
}
