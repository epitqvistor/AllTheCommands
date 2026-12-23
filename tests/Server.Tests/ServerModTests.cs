using DualMod.AllTheCommands.Server;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.ServerBridge;
using Xunit;

namespace AllTheCommands.Server.Tests;

public sealed class ServerModTests
{
    private sealed class NullSink : IGatewayPacketSink
    {
        public Task SendPacketAsync(string connectionId, ushort opcode, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SendChatReplyAsync(string connectionId, string text, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeHost : ICommandHost
    {
        public List<string> Ran { get; } = [];
        public string[] Replies { get; set; } = ["Added Mageblood"];
        public bool InGame { get; set; } = true;
        public TaskCompletionSource? Gate { get; set; }

        public bool HasItem { get; set; } = true;
        public bool Throws { get; set; }
        public Func<IReadOnlyDictionary<string, CommandMod>> Mods { get; set; } = () => new Dictionary<string, CommandMod>();

        public IReadOnlyDictionary<string, CommandMod> GetMods(string connectionId) => Mods();

        // The Gateway's own, the modules' (Atlas) and the mods' (gm-commands, this mod), with one name registered twice.
        public (IReadOnlyList<CommandInfo>? Commands, string? Error) GetCommands(string connectionId) =>
            Throws ? throw new InvalidOperationException("broken")
            : InGame
            ? ([new CommandInfo("reload", "/reload", []), .. HasItem ? new[] { new CommandInfo("item", "/item <name>", ["item"]) } : [],
                new CommandInfo("heal", "/heal", []),
                new CommandInfo("atlas_complete", "/atlas_complete <map | all>", []), new CommandInfo("atlas_scry", "/atlas_scry", []),
                new CommandInfo("voidstones", "/voidstones", []), new CommandInfo("HEAL", "/HEAL (again)", [])], null)
            : (null, "The character is not in game.");

        public async Task<CommandRunResult> RunAsync(string connectionId, string commandLine, CancellationToken cancellationToken)
        {
            Ran.Add(commandLine);
            if (Gate is { } gate) await gate.Task;
            return new CommandRunResult(true, Replies);
        }

        public IEnumerable<ValueOption>? GetValues(string kind) => kind == "broken" ? throw new InvalidOperationException("broken") : kind == "item"
            ? [new("Iron Ring", "Metadata/Items/Rings/Ring1"), new("Ring of Iron", "x"), new("Mageblood", "unique", Unique: true), new("Gold Ring", "iron-ish")]
            : kind == "item_ids"
            ? [new("A Damnation Ring", "y"), new("Damnation Ring", "z"), new("Metadata/Items/DivinationCards/DivinationCardDamnation", "Damnation")]
            : null;
    }

    private static (AllTheCommandsServerMod Mod, FakeHost Host) Create()
    {
        var host = new FakeHost();
        return (new AllTheCommandsServerMod(new ClientBridgeHost(new NullSink()), host), host);
    }

    [Fact]
    public void The_catalog_names_the_mod_of_a_command()
    {
        var (mod, host) = Create();
        host.Mods = () => new Dictionary<string, CommandMod> { ["heal"] = new("m", "My Mod") };
        CatalogResponse r = mod.BuildCatalog("c1", 1);
        CommandInfo heal = Assert.Single(r.Commands, c => c.Name == "heal"), reload = Assert.Single(r.Commands, c => c.Name == "reload");
        Assert.Equal(("m", "My Mod"), (heal.ModId, heal.ModName));
        Assert.Equal(("", ""), (reload.ModId, reload.ModName));
    }

    [Fact]
    public void The_catalog_survives_a_failing_mod_lookup()
    {
        var host = new FakeHost { Mods = () => throw new InvalidOperationException("broken") };
        var log = new List<string>();
        CatalogResponse r = new AllTheCommandsServerMod(new ClientBridgeHost(new NullSink()), host, log.Add).BuildCatalog("c1", 1);
        Assert.True(r.Available);
        Assert.NotEmpty(r.Commands);
        Assert.All(r.Commands, c => Assert.Equal("", c.ModId));
        Assert.Single(log);
    }

    [Fact]
    public async Task Runs_a_gm_command_as_a_chat_line()
    {
        var (mod, host) = Create();
        ExecuteResponse r = await mod.ExecuteAsync("c1", new ExecuteRequest(1, "item", "Mageblood max"), default);
        Assert.True(r.Success);
        Assert.Equal("Added Mageblood", r.Message);
        Assert.Equal(["/item Mageblood max"], host.Ran);
    }

    [Theory]
    [InlineData("commands", "", "/commands is not a chat command.")]
    [InlineData("item", "a\nb", "The arguments cannot span several lines.")]
    [InlineData("", "", "No command was chosen.")]
    [InlineData("item x", "", "No command was chosen.")]
    public async Task Refuses_what_is_not_a_plain_chat_command(string command, string args, string message)
    {
        var (mod, host) = Create();
        ExecuteResponse r = await mod.ExecuteAsync("c1", new ExecuteRequest(1, command, args), default);
        Assert.False(r.Success);
        Assert.Equal(message, r.Message);
        Assert.Empty(host.Ran);
    }

    [Fact]
    public async Task Usage_reply_is_a_failure()
    {
        var (mod, host) = Create();
        host.Replies = ["Usage: /item <name> (which item?)"];
        ExecuteResponse r = await mod.ExecuteAsync("c1", new ExecuteRequest(1, "item", "zzz"), default);
        Assert.False(r.Success);
    }

    [Fact]
    public async Task One_command_per_connection_at_a_time()
    {
        var (mod, host) = Create();
        host.Gate = new TaskCompletionSource();
        Task<ExecuteResponse> first = mod.ExecuteAsync("c1", new ExecuteRequest(1, "heal", ""), default);
        ExecuteResponse second = await mod.ExecuteAsync("c1", new ExecuteRequest(2, "heal", ""), default);
        ExecuteResponse other = await Task.Run(async () =>
        {
            var t = mod.ExecuteAsync("c2", new ExecuteRequest(3, "heal", ""), default);
            host.Gate.SetResult();
            return await t;
        });
        Assert.False(second.Success);
        Assert.Equal("Another command is still running.", second.Message);
        Assert.True((await first).Success);
        Assert.True(other.Success);
    }

    [Fact]
    public void Catalog_reports_a_character_not_in_game()
    {
        var (mod, host) = Create();
        host.InGame = false;
        CatalogResponse r = mod.BuildCatalog("c1", 7);
        Assert.False(r.Available);
        Assert.Equal(7, r.RequestId);
        Assert.Equal("The character is not in game.", r.Error);
        Assert.Empty(r.Commands);
    }

    [Fact]
    public void Catalog_offers_every_chat_command_once()
    {
        var (mod, _) = Create();
        CatalogResponse r = mod.BuildCatalog("c1", 1);
        Assert.True(r.Available);
        Assert.Equal(["reload", "item", "heal", "atlas_complete", "atlas_scry", "voidstones"], r.Commands.Select(c => c.Name));
        Assert.Equal("/heal", r.Commands.Single(c => c.Name == "heal").Usage);
    }

    [Fact]
    public async Task Runs_atlas_complete_all()
    {
        var (mod, host) = Create();
        ExecuteResponse r = await mod.ExecuteAsync("c1", new ExecuteRequest(1, "atlas_complete", "all"), default);
        Assert.True(r.Success);
        Assert.Equal(["/atlas_complete all"], host.Ran);
    }

    [Fact]
    public async Task Runs_voidstones()
    {
        var (mod, host) = Create();
        ExecuteResponse r = await mod.ExecuteAsync("c1", new ExecuteRequest(1, "voidstones", ""), default);
        Assert.True(r.Success);
        Assert.Equal(["/voidstones"], host.Ran);
    }

    [Theory]
    [InlineData("atlas_scry", "/atlas_scry")]
    [InlineData("reload", "/reload")]
    public async Task Runs_module_and_gateway_commands(string command, string line)
    {
        var (mod, host) = Create();
        ExecuteResponse r = await mod.ExecuteAsync("c1", new ExecuteRequest(1, command, ""), default);
        Assert.True(r.Success);
        Assert.Equal([line], host.Ran);
    }

    [Fact]
    public void Values_rank_exact_then_prefix_then_contains_then_detail()
    {
        var (mod, _) = Create();
        ValuesResponse r = mod.BuildValues("c1", new ValuesRequest(1, "item", "iron", 10));
        Assert.Equal(["Iron Ring", "Ring of Iron", "Gold Ring"], r.Values.Select(v => v.Value));
        Assert.Equal(3, r.TotalMatches);
        Assert.Empty(mod.BuildValues("c1", new ValuesRequest(2, "nope", "", 10)).Values);
    }

    /// <summary>The suggestions' drop-down: only uniques, or only bases; its count is of those.</summary>
    [Fact]
    public void Values_can_be_only_uniques_or_only_bases()
    {
        var (mod, _) = Create();
        ValuesResponse Ask(string filter) => mod.BuildValues("c1", new ValuesRequest(1, "item", "", 10, filter));
        Assert.Equal(["Mageblood"], Ask(AllTheCommandsProtocol.UniqueValues).Values.Select(v => v.Value));
        Assert.Equal(1, Ask(AllTheCommandsProtocol.UniqueValues).TotalMatches);
        Assert.Equal(["Gold Ring", "Iron Ring", "Ring of Iron"], Ask(AllTheCommandsProtocol.BaseValues).Values.Select(v => v.Value));
        Assert.Equal(4, Ask("").TotalMatches);
    }

    [Fact]
    public void A_value_sent_by_its_id_ranks_by_the_name_its_row_shows()
    {
        var (mod, _) = Create();

        var response = mod.BuildValues("c1", new ValuesRequest(1, "item_ids", "damnation", 50));

        Assert.Equal(["Metadata/Items/DivinationCards/DivinationCardDamnation", "Damnation Ring", "A Damnation Ring"], response.Values.Select(v => v.Value));
    }

    private sealed class FakeRolls : IUniqueRollsHost
    {
        public int Built { get; private set; }

        public RollsResponse Describe(string connectionId, RollsRequest request, bool ownValues) =>
            new(request.RequestId, request.Unique, true, null, []);

        public Task<RollsBuildResponse> BuildAsync(string connectionId, RollsBuildRequest request, bool ownValues, CancellationToken cancellationToken)
        {
            Built++;
            return Task.FromResult(new RollsBuildResponse(request.RequestId, request.Unique, true, "made"));
        }
    }

    [Fact]
    public async Task Every_handler_refuses_a_player_not_in_game()
    {
        var (mod, host) = Create();
        var rolls = new FakeRolls();
        host.InGame = false;

        Assert.Empty(mod.BuildValues("c1", new ValuesRequest(1, "item", "", 10)).Values);
        RollsResponse described = mod.DescribeRolls(rolls, "c1", new RollsRequest(2, "Mageblood"));
        Assert.False(described.Found);
        Assert.Equal("The character is not in game.", described.Error);
        RollsBuildResponse built = await mod.BuildRollsAsync(rolls, "c1", new RollsBuildRequest(3, "Mageblood", []), default);
        Assert.False(built.Success);
        Assert.Equal(0, rolls.Built);
        Assert.False((await mod.ExecuteAsync("c1", new ExecuteRequest(4, "heal", ""), default)).Success);
        Assert.Empty(host.Ran);
    }

    [Fact]
    public async Task Making_a_unique_needs_the_players_item_command()
    {
        var (mod, host) = Create();
        var rolls = new FakeRolls();
        host.HasItem = false;

        RollsBuildResponse refused = await mod.BuildRollsAsync(rolls, "c1", new RollsBuildRequest(1, "Mageblood", []), default);
        Assert.False(refused.Success);
        Assert.Equal("This needs the /item chat command, which you cannot use on this server.", refused.Message);
        Assert.Equal(0, rolls.Built);

        host.HasItem = true;
        Assert.True((await mod.BuildRollsAsync(rolls, "c1", new RollsBuildRequest(2, "Mageblood", []), default)).Success);
        Assert.Equal(1, rolls.Built);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Values_of_no_kind_are_empty(string? kind)
    {
        var (mod, _) = Create();
        ValuesResponse r = mod.BuildValues("c1", new ValuesRequest(1, kind!, "iron", 10));
        Assert.Empty(r.Values);
        Assert.Equal(kind ?? string.Empty, r.Kind);
    }

    [Fact]
    public void A_failing_host_still_gets_an_answer()
    {
        var (mod, host) = Create();
        Assert.Empty(mod.BuildValues("c1", new ValuesRequest(1, "broken", "", 10)).Values);

        host.Throws = true;
        CatalogResponse catalog = mod.BuildCatalog("c1", 2);
        Assert.False(catalog.Available);
        Assert.Equal(ServerAccess.CheckFailed, catalog.Error);
        Assert.Empty(mod.BuildValues("c1", new ValuesRequest(3, "item", "", 10)).Values);
    }

    [Fact]
    public async Task A_throwing_command_builder_refuses_every_handler_instead_of_failing_it()
    {
        var host = new FakeHost { Throws = true };
        var logged = new List<string>();
        var mod = new AllTheCommandsServerMod(new ClientBridgeHost(new NullSink()), host, logged.Add);
        var rolls = new FakeRolls();

        Assert.Equal(ServerAccess.CheckFailed, (await mod.ExecuteAsync("c1", new ExecuteRequest(1, "heal", ""), default)).Message);
        Assert.Equal(ServerAccess.CheckFailed, mod.DescribeRolls(rolls, "c1", new RollsRequest(2, "Mageblood")).Error);
        Assert.Equal(ServerAccess.CheckFailed, (await mod.BuildRollsAsync(rolls, "c1", new RollsBuildRequest(3, "Mageblood", []), default)).Message);
        Assert.Empty(host.Ran);
        Assert.NotEmpty(logged);
    }

    [Fact]
    public async Task The_enabled_setting_off_refuses_every_request_with_a_message()
    {
        var host = new FakeHost();
        var mod = new AllTheCommandsServerMod(new ClientBridgeHost(new NullSink()), host, access: new ServerAccess(host, enabled: false));
        var rolls = new FakeRolls();
        const string off = "All The Commands is turned off on this server (setting enabled).";

        CatalogResponse catalog = mod.BuildCatalog("c1", 1);
        Assert.False(catalog.Available);
        Assert.Equal(off, catalog.Error);
        Assert.Empty(mod.BuildValues("c1", new ValuesRequest(2, "item", "", 10)).Values);
        Assert.Equal(off, mod.DescribeRolls(rolls, "c1", new RollsRequest(3, "Mageblood")).Error);
        Assert.Equal(off, (await mod.BuildRollsAsync(rolls, "c1", new RollsBuildRequest(4, "Mageblood", []), default)).Message);
        ExecuteResponse run = await mod.ExecuteAsync("c1", new ExecuteRequest(5, "heal", ""), default);
        Assert.False(run.Success);
        Assert.Equal(off, run.Message);
        Assert.Empty(host.Ran);
        Assert.Equal(0, rolls.Built);
    }
}
