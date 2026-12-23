using DualMod.AllTheCommands.Client.GmCommands;
using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Client.Tests;

public sealed class ModCommandsTests
{
    private static CommandInfo Of(string mod, string modName, string name, string usage) =>
        new(name, usage, []) { ModId = mod, ModName = modName };

    private static readonly CommandInfo Exciting = Of("excitingitems", "Exciting Items", "exciting", UsageFormsTests.Exciting);
    private static readonly CommandInfo LoadSaves = Of("statecontrol", "State Control", "load_saves", "/load_saves [undo] (State Control: put back)");
    private static readonly CommandInfo Item = Of("gm-commands", "GM Commands", "item", "/item <name>");
    private static readonly CommandInfo Doors = Of("all-the-commands", "All The Commands", "new_own_command", "/new_own_command");
    private static readonly CommandInfo Unowned = new("mystery", "/mystery", []);

    [Fact]
    public void Each_form_is_a_row()
    {
        IReadOnlyList<CommandEntry> rows = ModCommands.Build([Exciting]);
        Assert.Equal(["Exciting", "Exciting Next Implicit", "Exciting Next Empowered", "Exciting Next Extra", "Exciting Next All",
            "Exciting: own arguments"], rows.Select(r => r.Title));
        Assert.All(rows, r => Assert.Equal(("exciting", "Mods", "Exciting Items"), (r.Name, r.Category, r.Mod)));
        Assert.Equal("exciting", rows[0].Key);
        Assert.Equal(rows.Count, rows.Select(r => r.Key).Distinct().Count());
        Assert.Equal("/exciting next implicit [1-3]", rows[1].Note);
        Assert.Equal("The next magic, rare or unique drop gets it.", rows[1].Description);
        Assert.Equal("/exciting ...", rows[5].Note);
    }

    [Theory]
    [InlineData("2", "next implicit 2")]
    [InlineData("", "next implicit")]
    public void The_fixed_words_go_before_the_values(string value, string arguments)
    {
        CommandEntry entry = ModCommands.Build([Exciting])[1];
        Assert.Equal((arguments, null), CommandLineBuilder.Build(entry, [value]));
        Assert.Equal("/exciting " + arguments, string.Join(' ', CommandLineBuilder.Pieces(entry, [value]).Select(p => p.Text)));
    }

    [Fact]
    public void Own_arguments_are_sent_as_typed()
    {
        CommandEntry own = ModCommands.Build([Exciting])[^1];
        Assert.Equal(("next all", null), CommandLineBuilder.Build(own, ["next all"]));
        Assert.Equal((string.Empty, null), CommandLineBuilder.Build(own, [""]));
    }

    [Fact]
    public void A_long_usage_rewritten_from_the_parameters_keeps_the_fixed_words() =>
        Assert.Equal("/exciting next implicit [number]", UsageText.Shown(ModCommands.Build([Exciting])[1], 5));

    [Fact]
    public void Forms_with_the_same_words_have_different_keys()
    {
        IReadOnlyList<CommandEntry> rows = ModCommands.Build([Of("m", "M", "go", "/go <x> <y> | <id> | <name> [n]")]);
        Assert.Equal(["go", "go #2", "go #3", "go *"], rows.Select(r => r.Key));
    }

    [Fact]
    public void A_simple_command_has_no_own_arguments_row() =>
        Assert.Equal("Maxchar", Assert.Single(ModCommands.Build([Of("maxchar", "Max character", "maxchar", "/maxchar (level 100)")])).Title);

    [Fact]
    public void A_usage_that_names_the_command_again_gets_own_arguments() =>
        Assert.Equal(["shop", "shop *"],
            ModCommands.Build([Of("t", "T", "shop", "/shop (opens it); /shop time, pause")]).Select(r => r.Key));

    /// <summary>Whatever was misread, the player can still type the arguments.</summary>
    [Theory]
    [InlineData("/x [on|off|range|allow|reset]")] // Pet Loot: "range 40", "allow <item>"
    [InlineData("/x name count")]
    [InlineData("/x N (the size)")]
    [InlineData("/x <1-100|max>")]
    [InlineData("/x <0.5-10>")]
    [InlineData("/x - toggles god mode")]
    [InlineData("Toggles god mode")]
    [InlineData("/x: toggles god mode")]
    [InlineData("/other_name <item>")]
    [InlineData("/x (when life < 50%) | on | off")]
    public void A_usage_that_may_be_misread_gets_own_arguments(string usage)
    {
        CommandEntry own = ModCommands.Build([Of("m", "M", "x", usage)])[^1];
        Assert.Equal("X: own arguments", own.Title);
        Assert.Equal(("range 40", null), CommandLineBuilder.Build(own, ["range 40"]));
    }

    [Theory]
    [InlineData("/x")]
    [InlineData("/x (does it, now)")]
    [InlineData("/x <code>")]
    [InlineData("/x <name> [count] (gives it)")]
    public void A_usage_whose_boxes_take_any_text_needs_no_more(string usage) =>
        Assert.Single(ModCommands.Build([Of("m", "M", "x", usage)]));

    [Fact]
    public void Old_favourites_open_where_every_form_has_fixed_words()
    {
        IReadOnlyList<CommandEntry> rows = ModCommands.Build([Of("m", "M", "loottools", "/loottools magnet|pickup|status")]);
        Assert.Equal("Loottools: own arguments", Assert.Single(rows, r => r.Key == "loottools").Title);
        Assert.Equal(rows.Count, rows.Select(r => r.Key).Distinct().Count());
    }

    /// <summary>Every command is listed once: only one nobody described goes to Mods.</summary>
    [Fact]
    public void Each_command_goes_to_its_category()
    {
        IReadOnlyList<CommandEntry> all = CommandCatalog.Build([Exciting, LoadSaves, Item, Doors, Unowned]);
        Assert.Equal(["exciting"], all.Where(e => e.Category == CommandCatalog.Mods).Select(e => e.Name).Distinct());
        Assert.Equal(["item", "load_saves", "mystery", "new_own_command"], all.Where(e => e.Category != CommandCatalog.Mods).Select(e => e.Name).Order());
        Assert.Equal(CommandCatalog.Other, all.Single(e => e.Name == "mystery").Category);
        Assert.Equal(CommandCatalog.Describe(LoadSaves), all.Single(e => e.Name == "load_saves"));
    }

    /// <summary>Some come from a mod of their own as well (alllabs, voidstones), whatever the case of the name.</summary>
    [Fact]
    public void Custom_commands_are_never_under_mods()
    {
        string[] custom = [.. CommandCatalog.DescribedNames.Where(n => CommandCatalog.Describe(new CommandInfo(n, "/" + n, [])).Category == CommandCatalog.Custom)];
        Assert.Contains("alllabs", custom);
        Assert.Contains("voidstones", custom);
        IReadOnlyList<CommandEntry> all = CommandCatalog.Build([.. custom.Select(n => Of(n, n, n, $"/{n} on|off")),
            .. custom.Select(n => Of("all-the-commands", "All The Commands", n.ToUpperInvariant(), $"/{n} on|off"))]);
        Assert.Equal(custom.Length * 2, all.Count);
        Assert.All(all, e => Assert.Equal(CommandCatalog.Custom, e.Category));
    }

    [Fact]
    public void The_category_keeps_each_mods_commands_together_and_in_order()
    {
        IReadOnlyList<CommandEntry> all = CommandCatalog.Build([Unowned, Of("z", "Zed", "aaa", "/aaa"), Exciting, Item]);
        Assert.Equal(["Exciting", "Exciting Next Implicit", "Exciting Next Empowered", "Exciting Next Extra", "Exciting Next All",
            "Exciting: own arguments", "Aaa"], all.Where(e => e.Category == CommandCatalog.Mods).Select(e => e.Title));
        Assert.Equal(CommandCatalog.Other, all[^1].Category);
    }

    [Fact]
    public void A_search_for_the_mods_name_finds_its_commands() =>
        Assert.True(ModCommands.Build([Of("m", "Max character", "lvl", "/lvl")])[0].Matches("max character"));

    [Fact]
    public void The_open_command_closes_when_a_new_catalog_lacks_it()
    {
        IReadOnlyList<CommandEntry> before = CommandCatalog.Build([Item, Exciting]), after = CommandCatalog.Build([Item]);
        CommandEntry open = before.First(e => e.Key == "exciting next all");
        Assert.True(GmCommandsTab.IsGone(open, after));
        Assert.False(GmCommandsTab.IsGone(open, before));
        Assert.False(GmCommandsTab.IsGone(null, after));
    }

    [Fact]
    public void Mods_of_the_same_name_stay_apart() =>
        Assert.Equal(["Tools (a)", "Tools (b)"],
            ModCommands.Build([Of("b", "Tools", "y", "/y"), Of("a", "Tools", "x", "/x")]).Select(e => e.Mod));

    [Fact]
    public void A_favourite_from_before_opens_the_first_form()
    {
        string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            File.WriteAllText(file, """["exciting"]""");
            Assert.Equal("exciting", Assert.Single(new QuickAccess(file).Of(ModCommands.Build([Exciting]))).Key);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void Another_mod_behind_a_command_is_a_change() =>
        Assert.False(CommandCatalog.SameCommands([Exciting], [Exciting with { ModId = "x" }]));
}
