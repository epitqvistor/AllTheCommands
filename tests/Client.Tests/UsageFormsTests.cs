using DualMod.AllTheCommands.Client.GmCommands;
using Xunit;

namespace AllTheCommands.Client.Tests;

public sealed class UsageFormsTests
{
    public const string Exciting = "/exciting (Exciting Items: the chances) | /exciting next implicit [1-3] | empowered | extra | all (the next magic, rare or unique drop gets it)";

    private static IReadOnlyList<UsageForm> Read(string name, string usage, params string[] kinds) => UsageForms.Read(name, usage, kinds);

    private static void Forms(string name, string usage, params (string Fixed, int Params)[] expected) =>
        Assert.Equal(expected, Read(name, usage).Select(f => (f.Fixed, f.Params.Count)));

    [Fact]
    public void A_form_without_the_name_replaces_the_last_fixed_word()
    {
        Forms("exciting", Exciting, ("", 0), ("next implicit", 1), ("next empowered", 0), ("next extra", 0), ("next all", 0));
        IReadOnlyList<UsageForm> forms = Read("exciting", Exciting);
        ParamSpec number = Assert.Single(forms[1].Params);
        Assert.Equal((ParamKind.Number, true, 1, 3), (number.Kind, number.Optional, number.Min, number.Max));
        Assert.Equal("Exciting Items: the chances.", forms[0].Explanation);
        Assert.Equal("The next magic, rare or unique drop gets it.", forms[1].Explanation);
        Assert.Equal("/exciting next implicit [1-3]", forms[1].Usage);
        Assert.Equal("/exciting next all", forms[4].Usage);
    }

    [Fact]
    public void A_plain_command_is_one_form() => Forms("maxchar", "/maxchar (level 100, every quest done)", ("", 0));

    [Fact]
    public void Brackets_become_parameters()
    {
        UsageForm form = Assert.Single(Read("atlasimport", "/atlasimport <Atlas tree link or code> [tree 1-3] (no link: reads tree.txt)"));
        Assert.Equal(2, form.Params.Count);
        Assert.Equal((ParamKind.Text, false, "Atlas tree link or code"), (form.Params[0].Kind, form.Params[0].Optional, form.Params[0].Label));
        Assert.Equal((ParamKind.Number, true, 1, 3, "Tree"),
            (form.Params[1].Kind, form.Params[1].Optional, form.Params[1].Min, form.Params[1].Max, form.Params[1].Label));
    }

    [Fact]
    public void A_form_after_one_without_fixed_words_stands_alone() =>
        Forms("tp", "/tp <x> <y> | <+dx> <+dy> | <id> | <name> [n] | list [filter] (dev: teleport)",
            ("", 2), ("", 2), ("", 1), ("", 2), ("list", 1));

    [Fact]
    public void A_form_may_repeat_the_name() =>
        Forms("cosmetic", "/cosmetic portal <name> | /cosmetic list [filter] | /cosmetic off (the portal)", ("portal", 1), ("list", 1), ("off", 0));

    [Fact]
    public void Usages_of_released_mods_are_read()
    {
        Forms("pob", "/pob <code> | file <name> | confirm | cancel", ("", 1), ("file", 1), ("confirm", 0), ("cancel", 0));
        Forms("eldritch_atlas", "/eldritch_atlas [0-28] [noflags] | reset (test: trackers)", ("", 2), ("reset", 0));
        Forms("fortwave", "/fortwave [n] | escape | hands | hand [1,2,4] (test: waves)", ("", 1), ("escape", 0), ("hands", 0), ("hand", 1));
        Forms("smartatlas", "/smartatlas preview|apply|help (import an Atlas tree link)", ("preview", 0), ("apply", 0), ("help", 0));
        Forms("letrade", "/letrade (opens LE.trade); /letrade time, day <n> [fresh], pause", ("", 0));
    }

    [Fact]
    public void A_text_parameter_takes_a_long_link() =>
        Assert.Equal(CommandCatalog.ItemJsonMaxLength, Read("pob", "/pob <code>")[0].Params[0].MaxLength);

    [Theory]
    [InlineData("Toggles god mode")]
    [InlineData("/x: toggles god mode")]
    [InlineData("/other_name <item>")]
    public void A_line_that_does_not_start_with_the_command_is_not_sent(string usage)
    {
        UsageForm form = Assert.Single(Read("x", usage));
        Assert.Equal(("", 0, "/x", usage), (form.Fixed, form.Params.Count, form.Usage, form.Explanation));
    }

    [Fact]
    public void Tabs_and_line_breaks_are_spaces() => Forms("x", "/x\t<a>\n[b]", ("", 2));

    [Fact]
    public void Nested_brackets_give_one_text_box()
    {
        ParamSpec only = Assert.Single(Assert.Single(Read("entity", "/entity <id or nearest> <skills | skill <name> | kill> (dev: one action)")).Params);
        Assert.Equal((ParamKind.Text, false), (only.Kind, only.Optional));
    }

    [Fact]
    public void More_parameters_than_the_window_has_give_one_text_box() =>
        Assert.Equal(ParamKind.Text, Assert.Single(Assert.Single(Read("x", "/x <a> <b> <c> <d> <e> <f> <g>")).Params).Kind);

    [Fact]
    public void Fixed_words_after_a_parameter_give_one_text_box() => Forms("x", "/x set <a> to <b>", ("set", 1));

    [Fact]
    public void Alternatives_in_brackets_are_a_choice()
    {
        ParamSpec choice = Assert.Single(Assert.Single(Read("x", "/x [normal|magic|rare]")).Params);
        Assert.True(choice.Optional);
        Assert.Equal(["", "normal", "magic", "rare"], choice.Choices.Select(c => c.Token));
        choice = Assert.Single(Assert.Single(Read("x", "/x <on | off>")).Params);
        Assert.False(choice.Optional);
        Assert.Equal(["on", "off"], choice.Choices.Select(c => c.Token));
        Forms("x", "/x on | off", ("on", 0), ("off", 0));
    }

    [Fact]
    public void Alternatives_that_are_no_words_stay_text() =>
        Assert.Equal(ParamKind.Text, Assert.Single(Assert.Single(Read("x", "/x <page number | any name>")).Params).Kind);

    [Fact]
    public void The_servers_argument_kind_makes_a_search_box()
    {
        UsageForm form = Assert.Single(Read("give", "/give <item> [count]", "item"));
        Assert.Equal((ParamKind.Lookup, "item"), (form.Params[0].Kind, form.Params[0].LookupKind));
    }

    [Theory]
    [InlineData("")]
    [InlineData("/x")]
    [InlineData("/x |")]
    [InlineData("/x <a")]
    [InlineData("/x a] | ")]
    [InlineData("/x (a")]
    [InlineData("/x []")]
    [InlineData("/x [9-1]")]
    [InlineData("/x [1-99999999999]")]
    [InlineData("no slash at all")]
    public void Odd_usages_still_give_a_form(string usage)
    {
        IReadOnlyList<UsageForm> forms = Read("x", usage);
        Assert.NotEmpty(forms);
        Assert.All(forms, f => Assert.StartsWith("/x", f.Usage));
        Assert.All(forms.SelectMany(f => f.Params), p => Assert.NotEqual("", p.Label));
    }
}
