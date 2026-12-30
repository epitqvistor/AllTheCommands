using System.Text.RegularExpressions;
using DualMod.AllTheCommands.Client.GmCommands;
using DualMod.AllTheCommands.Client.Ui;
using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Client.Tests;

public sealed partial class CommandCatalogTests
{
    [Fact]
    public void Warnings_fit_under_the_parameters()
    {
        int width = TextFit.Chars(WindowLayout.Compact.DetailWidth, TextFit.Small);
        foreach (string name in CommandCatalog.DescribedNames)
        {
            CommandEntry entry = CommandCatalog.Describe(new CommandInfo(name, "/" + name, []));
            if (entry.Warning is not { } warning) continue;
            Assert.True(entry.Params.Count <= CommandMeta.MaxParamsWithWarning, $"/{name} has a warning and {entry.Params.Count} parameters");
            Assert.DoesNotContain("...", string.Join(" ", UsageText.Wrap(warning, width, 5)));
        }
    }

    [Fact]
    public void Descriptions_fit_their_lines()
    {
        int width = TextFit.Chars(WindowLayout.Compact.DetailWidth, TextFit.Normal);
        foreach (string name in CommandCatalog.DescribedNames)
        {
            string text = CommandCatalog.Describe(new CommandInfo(name, "/" + name, [])).Description;
            Assert.Equal(text, string.Join(" ", UsageText.Wrap(text, width, CommandDetailView.DescriptionLines)));
        }
    }

    [Fact]
    public void Same_commands_compares_names_usage_and_argument_kinds()
    {
        CommandInfo[] shown = [new("gem", "/gem <name>", ["gem"]), new("level", "/level <n>", ["int"])];
        Assert.True(CommandCatalog.SameCommands(shown, [new("gem", "/gem <name>", ["gem"]), new("level", "/level <n>", ["int"])]));
        Assert.False(CommandCatalog.SameCommands(shown, [shown[0]]));
        Assert.False(CommandCatalog.SameCommands(shown, [shown[0], new("level", "/level <n> [x]", ["int"])]));
        Assert.False(CommandCatalog.SameCommands(shown, [shown[0], new("level", "/level <n>", ["text"])]));
        Assert.False(CommandCatalog.SameCommands(shown, [shown[1], shown[0]]));
    }

    [Fact]
    public void Atlas_points_explains_its_invalid_atlas_error()
    {
        CommandEntry entry = CommandCatalog.Describe(new CommandInfo("atlas_points", "/atlas_points [<n>]", []));
        Assert.Contains("Atlas invalid", entry.Warning);
        Assert.True(entry.Destructive);
    }

    [Fact]
    public void Atlas_complete_is_a_character_command_that_completes_the_whole_atlas_by_default()
    {
        CommandEntry entry = CommandCatalog.Describe(new CommandInfo("atlas_complete", "/atlas_complete <map name or AtlasNode id | all>", []));
        Assert.Equal(CommandCatalog.Character, entry.Category);
        Assert.Equal("Complete Atlas", entry.Title);
        Assert.Equal("all", Assert.Single(entry.Params).Default);
    }

    [Theory]
    [InlineData("atlas_reset", true)]
    [InlineData("atlas_unlock", false)]
    public void Atlas_module_commands_are_character_commands(string name, bool destructive)
    {
        CommandEntry entry = CommandCatalog.Describe(new CommandInfo(name, "/" + name, []));
        Assert.Equal(CommandCatalog.Character, entry.Category);
        Assert.Empty(entry.Params);
        Assert.Equal(destructive, entry.Destructive);
    }

    [Fact]
    public void Auto_doors_toggles_by_default()
    {
        CommandEntry entry = CommandCatalog.Describe(new CommandInfo("auto_doors", "/auto_doors [on | off]", []));
        Assert.Equal("Auto Open Doors", entry.Title);
        Assert.True(Assert.Single(entry.Params).Optional);
    }

    [Fact]
    public void Shroud_walker_is_a_custom_toggle()
    {
        CommandEntry entry = CommandCatalog.Describe(new CommandInfo("shroud_walker", "/shroud_walker [on | off]", []));
        Assert.Equal("Headhunter Shroud Walker", entry.Title);
        Assert.Equal(CommandCatalog.Custom, entry.Category);
        Assert.True(Assert.Single(entry.Params).Optional);
    }

    [Theory]
    [InlineData("waypoints_reset", "Reset Waypoints to Act", 1)]
    [InlineData("quests_reset", "Reset Quests to Act", 0)]
    public void Campaign_resets_take_an_act_and_ask_first(string name, string title, int min)
    {
        CommandEntry entry = CommandCatalog.Describe(new CommandInfo(name, "/" + name + " <act>", []));
        Assert.Equal(title, entry.Title);
        Assert.Equal(CommandCatalog.Custom, entry.Category);
        Assert.True(entry.Destructive);
        ParamSpec act = Assert.Single(entry.Params);
        Assert.False(act.Optional);
        Assert.Equal(min, act.Min);
        Assert.Equal(10, act.Max);
    }

    [Fact]
    public void Stash_upgrade_takes_a_kind_and_a_tab_from_the_list()
    {
        var entry = CommandCatalog.Describe(new CommandInfo(AllTheCommandsProtocol.StashUpgradeCommand, "/stash_upgrade", []));
        Assert.Equal("Upgrade Stash Tabs", entry.Title);
        Assert.Equal(CommandCatalog.Custom, entry.Category);
        Assert.Equal(2, entry.Params.Count);
        Assert.Equal(["premium", "quad"], entry.Params[0].Choices.Select(o => o.Token));
        Assert.Equal(AllTheCommandsProtocol.StashTabKind, entry.Params[1].LookupKind);
        Assert.False(entry.Params[1].Optional);
        Assert.Equal("quad My Loot", CommandLineBuilder.Build(entry, ["quad", "My Loot"]).Arguments);
    }

    [Fact]
    public void Stash_clear_asks_twice_and_says_how_to_undo()
    {
        var entry = CommandCatalog.Describe(new CommandInfo(AllTheCommandsProtocol.StashClearCommand, "/stash_clear", []));
        Assert.True(entry.Destructive);
        Assert.Contains("undo", entry.Warning);
        Assert.Equal(AllTheCommandsProtocol.StashClearKind, Assert.Single(entry.Params).LookupKind);
        Assert.Equal("tab My Loot", CommandLineBuilder.Build(entry, ["tab My Loot"]).Arguments);
    }

    [Fact]
    public void Stash_add_offers_the_special_tabs()
    {
        var entry = CommandCatalog.Describe(new CommandInfo("stash_add", "/stash_add", []));
        Assert.Equal(16, entry.Params[0].Choices.Count);
        Assert.Equal("currency 2", CommandLineBuilder.Build(entry, ["currency", "2"]).Arguments);
    }

    [Fact]
    public void Wombgifts_take_a_kind_a_count_and_an_optional_level()
    {
        var entry = CommandCatalog.Describe(new CommandInfo(AllTheCommandsProtocol.WombgiftsCommand, "/wombgifts", []));
        Assert.Equal("Give Wombgifts", entry.Title);
        Assert.Equal(CommandCatalog.Custom, entry.Category);
        Assert.Equal(3, entry.Params.Count);
        Assert.Equal(["all", "provisioning", "lavish", "ancient", "mysterious"], entry.Params[0].Choices.Select(o => o.Token));
        Assert.False(entry.Params[0].Optional);
        Assert.False(entry.Params[1].Optional);
        Assert.True(entry.Params[2].Optional);
        var hiveblood = CommandCatalog.Describe(new CommandInfo(AllTheCommandsProtocol.HivebloodCommand, "/hiveblood", []));
        Assert.Equal("Give Hiveblood", hiveblood.Title);
        Assert.True(Assert.Single(hiveblood.Params).Optional);
    }

    [Fact]
    public void Recipe_unlock_takes_an_optional_scope()
    {
        CommandEntry entry = CommandCatalog.Describe(new CommandInfo("recipes_unlock", "/recipes_unlock [campaign | all]", []));
        Assert.Equal("Unlock Crafting Recipes", entry.Title);
        Assert.Equal(CommandCatalog.Custom, entry.Category);
        Assert.False(entry.Destructive);
        ParamSpec scope = Assert.Single(entry.Params);
        Assert.True(scope.Optional);
        Assert.Equal(["", "all"], scope.Choices.Select(o => o.Token));
    }

    [Fact]
    public void Custom_commands_have_their_own_section_listed_first()
    {
        string[] own = [AllTheCommandsProtocol.AtlasAllCommand, AllTheCommandsProtocol.AutoDoorsCommand, AllTheCommandsProtocol.ShroudWalkerCommand, AllTheCommandsProtocol.VoidstonesCommand, AllTheCommandsProtocol.WaypointsResetCommand, AllTheCommandsProtocol.QuestsResetCommand, AllTheCommandsProtocol.RecipesUnlockCommand, AllTheCommandsProtocol.WombgiftsCommand, AllTheCommandsProtocol.HivebloodCommand, AllTheCommandsProtocol.StashUpgradeCommand, AllTheCommandsProtocol.StashClearCommand, AllTheCommandsProtocol.DustCommand, "alllabs"];
        Assert.Equal(own.Order(), CommandCatalog.DescribedNames
            .Where(n => CommandCatalog.Describe(new CommandInfo(n, "/" + n, [])).Category == CommandCatalog.Custom).Order());
        Assert.Equal("Custom commands", CommandCatalog.CategoryOrder[0]);
    }

    /// <summary>tools/gen_ui.py sizes the category list by hand: a new category needs a row more there.</summary>
    [Theory]
    [InlineData("GmCommandsTab.ui")]
    [InlineData("GmCommandsTabCompact.ui")]
    public void The_category_list_has_room_for_every_category(string file)
    {
        string path = Path.Combine(FindUp("client")!, "Metadata", "UI", "Mods", "all-the-commands", file);
        var size = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(path), @"id = category_popup_host;\s+location = [^;]+;\s+size = \d+, (\d+);");
        Assert.Equal((CommandCatalog.CategoryOrder.Count + 1) * (int)Theme.RowHeight, int.Parse(size.Groups[1].Value)); // and "All categories"
    }

    [Fact]
    public void Unknown_command_is_listed_under_other_with_its_explanation()
    {
        CommandEntry entry = CommandCatalog.Describe(new CommandInfo("brand_new", "/brand_new <x> (dev: does something new)", []));
        Assert.Equal(CommandCatalog.Other, entry.Category);
        Assert.Equal("Brand New", entry.Title);
        Assert.Equal("Does something new.", entry.Description);
        Assert.Single(entry.Params);
        Assert.Equal(ParamKind.Text, entry.Params[0].Kind);
        Assert.False(entry.Params[0].Optional);
    }

    [Fact]
    public void Unknown_command_with_an_argument_kind_gets_a_lookup()
    {
        CommandEntry entry = CommandCatalog.Describe(new CommandInfo("find_npc", "/find_npc <npc>", ["npc"]));
        Assert.Equal(ParamKind.Lookup, entry.Params[0].Kind);
        Assert.Equal("npc", entry.Params[0].LookupKind);
    }

    [Fact]
    public void Unknown_command_without_arguments_has_no_parameters()
    {
        Assert.Empty(CommandCatalog.Describe(new CommandInfo("ping", "/ping (pong)", [])).Params);
    }

    [Fact]
    public void Build_orders_by_category_then_title()
    {
        var entries = CommandCatalog.Build(
        [
            new CommandInfo("zzz_unknown", "/zzz_unknown", []),
            new CommandInfo("item", "/item <name>", ["item"]),
            new CommandInfo("set_level", "/set_level <1 to 100>", []),
            new CommandInfo("add_xp", "/add_xp <amount>", []),
        ]);
        Assert.Equal(["add_xp", "set_level", "item", "zzz_unknown"], entries.Select(e => e.Name));
    }

    [Fact]
    public void Search_matches_every_word_in_name_title_category_or_description()
    {
        CommandEntry entry = CommandCatalog.Describe(new CommandInfo("spawn_mob", "/spawn_mob <name>", ["monster"]));
        Assert.True(entry.Matches("spawn"));
        Assert.True(entry.Matches("/spawn_mob"));
        Assert.True(entry.Matches("monster friendly"));
        Assert.False(entry.Matches("monster gold"));
    }

    [Fact]
    public void Usage_text_helpers()
    {
        const string usage = "/goto <area id or name> [seed] (dev: change area as if through an area transition)";
        Assert.Equal("/goto <area id or name> [seed]", UsageText.ShortUsage(usage));
        Assert.Equal("Change area as if through an area transition.", UsageText.Explanation(usage));
        Assert.Equal("Add XP", UsageText.TitleFromName("add_xp"));
        Assert.Equal(["one two", "three..."], UsageText.Wrap("one two three four five", 9, 2));
    }

    /// <summary>The described commands the server core registers (the Gateway's own and its modules': Atlas, Pantheon,
    /// Tattoos, Delve, the player commands ...), not gm-commands.</summary>
    private static readonly string[] CoreCommands =
    [
        "atlas_complete", "atlas_reset", "atlas_unlock", "atlas_scry", "pantheon", "tattoo", "tattoo_apply", "journey_makanui",
        "tattoo_remove", "sulphite", "delve_crawler", "delve_chart", "save_hideout", "exchange", "vendor_refresh",
        "expedition_refresh", "deepwater_voyage", "played", "age", "deaths", "kills", "remaining", "itemlevel", "passives",
        "atlaspassives", "ladder", "whois", "invite", "afk", "autoreply", "dnd", "donotdisturb", "oos", "oosme", "lastpackets",
        "mod", "module", "mod_enable", "mod_disable", "mod_reload", "module_reload", "reload",
    ];

    /// <summary>The described commands other mods register (State Control, Expanded Currencies, LE.trade bridge, PoB,
    /// Vaalforged Scarabs, Zoom, All Labyrinths) and this mod itself; their sources are not checked out next to this repository.</summary>
    private static readonly string[] ModCommands =
    [
        "save_character", "save_stash", "load_saves", "clear_stash", "fill_stash", "add_tab", "remove_tab", "make_characters",
        "alllabs", "ec", "letrade", "pob", "vfscarabs", "zoom", AllTheCommandsProtocol.VoidstonesCommand, AllTheCommandsProtocol.AtlasAllCommand,
        AllTheCommandsProtocol.AutoDoorsCommand, AllTheCommandsProtocol.ShroudWalkerCommand, AllTheCommandsProtocol.WaypointsResetCommand,
        AllTheCommandsProtocol.QuestsResetCommand, AllTheCommandsProtocol.RecipesUnlockCommand, AllTheCommandsProtocol.WombgiftsCommand,
        AllTheCommandsProtocol.HivebloodCommand, AllTheCommandsProtocol.StashUpgradeCommand,
        AllTheCommandsProtocol.StashClearCommand, AllTheCommandsProtocol.DustCommand,
    ];

    /// <summary>Every hand-described name is a command something really registers: gm-commands (checked against a
    /// LocalExile-Mods checkout next to this repository), the server core (against a LocalExile-src checkout) or a mod.
    /// Skipped where the checkouts are missing.</summary>
    [Fact]
    public void Described_commands_exist_in_gm_commands_source()
    {
        string? root = FindUp("LocalExile-Mods");
        if (root is null) return;
        string server = Path.Combine(root, "mods", "gm-commands", "Server");
        if (!Directory.Exists(server)) return;

        var registered = Directory.EnumerateFiles(server, "*.cs")
            .SelectMany(f => AddRegex().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Empty(registered.Intersect(CoreCommands, StringComparer.OrdinalIgnoreCase));
        registered.UnionWith(CoreCommands);
        registered.UnionWith(ModCommands);

        var missing = CommandCatalog.DescribedNames.Where(n => !registered.Contains(n)).ToList();
        Assert.True(missing.Count == 0, $"Registered by nothing known: {string.Join(", ", missing)}");
    }

    [Fact]
    public void Core_commands_exist_in_the_server_source()
    {
        string? root = FindUp("LocalExile-src");
        if (root is null || !Directory.Exists(Path.Combine(root, "Modules"))) return;

        var registered = new[] { Path.Combine(root, "Modules"), Path.Combine(root, "src", "GameServer.Gateway") }
            .Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, "*.cs", SearchOption.AllDirectories))
            .SelectMany(f => CoreRegexes().SelectMany(r => r.Matches(File.ReadAllText(f))).Select(m => m.Groups[1].Value))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var missing = CoreCommands.Where(n => !registered.Contains(n)).ToList();
        Assert.True(missing.Count == 0, $"Not registered by the server core: {string.Join(", ", missing)}");
    }

    private static IEnumerable<Regex> CoreRegexes() => [AddRegex(), CommandRegex()];

    private static string? FindUp(string sibling)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, sibling);
            if (Directory.Exists(candidate)) return candidate;
        }
        return null;
    }

    [Fact]
    public void Previews_are_on_a_commands_sole_parameter_and_fit_the_server_limit()
    {
        foreach (string name in CommandCatalog.DescribedNames)
        {
            CommandEntry entry = CommandCatalog.Describe(new CommandInfo(name, "/" + name, []));
            int total = entry.Params.Sum(p => p.Kind == ParamKind.Choice ? 0 : p.MaxLength + 1);
            Assert.True(total <= AllTheCommandsProtocol.MaxArgumentsLength, $"/{name} can send {total} characters");
            if (!entry.Params.Any(p => p.Preview)) continue;
            Assert.Single(entry.Params);
            Assert.Null(entry.Warning);
            Assert.Null(entry.Params[0].LookupKind);
        }
    }

    [Fact]
    public void Give_crafted_item_takes_a_long_json_with_a_preview()
    {
        CommandEntry entry = CommandCatalog.Describe(new CommandInfo("item_give", "/item_give <json>", []));
        ParamSpec json = Assert.Single(entry.Params);
        Assert.True(json.Preview);
        Assert.Equal(CommandCatalog.ItemJsonMaxLength, json.MaxLength);
        Assert.True(json.MaxLength > ParamSpec.DefaultMaxLength);
    }

    [Fact]
    public void Preview_lines_hold_a_full_item_json()
    {
        int perLine = TextFit.Chars(WindowLayout.Compact.DetailWidth - 16f, TextFit.Small);
        Assert.True(perLine * CommandDetailView.PreviewLines >= CommandCatalog.ItemJsonMaxLength);
    }

    [GeneratedRegex("""\.Add\("([a-z_]+)",""")]
    private static partial Regex AddRegex();

    [GeneratedRegex("""GameEvents\.Command\([^,]+, "([a-z_]+)",""")]
    private static partial Regex CommandRegex();
}
