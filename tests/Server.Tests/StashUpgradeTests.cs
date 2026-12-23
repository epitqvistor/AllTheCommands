using DualMod.AllTheCommands.Server;
using Xunit;

namespace Server.Tests;

public sealed class StashUpgradeTests
{
    static readonly StashUpgrade.Tab[] Tabs =
    [
        new("1", 0, true), new("My Loot", 0, true), new("Premium", 1, true), new("Quad", 7, true),
        new("my loot", 0, true), new("gone", 0, false), new("Folder", 16, true),
    ];

    static IReadOnlyList<int> Select(out string? why, params string[] args) =>
        StashUpgrade.Select(Tabs, StashUpgrade.Parse(args, Tabs), out why);

    [Fact]
    public void All_takes_every_shown_normal_tab()
    {
        Assert.Equal([0, 1, 4], Select(out string? why, "ALL"));
        Assert.Null(why);
    }

    [Fact]
    public void The_pick_list_has_all_and_each_name_that_can_be_upgraded() =>
        Assert.Equal([("all", "every tab that can be upgraded"), ("1", "normal"), ("My Loot", "2 normal tabs"), ("Premium", "premium")], StashUpgrade.Choices(Tabs));

    [Fact]
    public void A_name_with_double_spaces_is_found()
    {
        StashUpgrade.Tab[] tabs = [new(" My  Loot ", 0, true)];
        Assert.Equal("My Loot", StashUpgrade.Choices(tabs)[1].Value);
        Assert.Equal([0], StashUpgrade.Select(tabs, StashUpgrade.Parse(["my", "loot"], tabs), out _));
    }

    [Fact]
    public void A_name_with_spaces_takes_every_normal_tab_of_it() => Assert.Equal([1, 4], Select(out _, "My", "Loot"));

    [Theory]
    [InlineData("\"Premium\" is premium already. To make it quad, choose Quad: /stash_upgrade quad Premium", "premium", "Premium")]
    [InlineData("\"Quad\" is not a normal tab", "premium", "Quad")]
    [InlineData("/stash_upgrade premium <tab name | all>")]
    [InlineData("/stash_upgrade quad <tab name | all>", "quad")]
    [InlineData("No stash tab is called \"nope\"", "nope")]
    [InlineData("No stash tab is called \"gone\"", "gone")]
    [InlineData("is not a normal or premium tab", "quad", "Quad")]
    public void Says_why_nothing_is_upgraded(string expected, params string[] args)
    {
        Assert.Empty(Select(out string? why, args));
        Assert.Contains(expected, why);
    }

    [Fact]
    public void All_with_no_normal_tab_left_says_so()
    {
        StashUpgrade.Tab[] tabs = [new("Premium", 1, true)];
        Assert.Empty(StashUpgrade.Select(tabs, StashUpgrade.Parse(["all"], tabs), out string? why));
        Assert.Contains("no normal tab left", why);
    }

    [Fact]
    public void Quad_takes_normal_and_premium_tabs()
    {
        Assert.Equal([0, 1, 2, 4], Select(out _, "quad", "all"));
        Assert.Equal([2], Select(out _, "Quad", "Premium"));
        Assert.Equal([1, 4], Select(out _, "quad", "my", "loot"));
        Assert.True(StashUpgrade.MayBeQuad(["QUAD"]));
        Assert.False(StashUpgrade.MayBeQuad([]));
    }

    [Fact]
    public void A_first_word_is_the_kind_unless_only_the_whole_is_a_tabs_name()
    {
        StashUpgrade.Tab[] tabs = [new("1", 0, true), new("Premium 1", 1, true), new("Quad 1", 7, true)];
        Assert.Equal(new(7, false, "1"), StashUpgrade.Parse(["quad", "1"], tabs));   // though a tab is called "Quad 1"
        Assert.Equal(new(1, false, "1"), StashUpgrade.Parse(["Premium", "1"], tabs));
        Assert.Equal(new(1, false, "Premium 1"), StashUpgrade.Parse(["Premium", "1"], [tabs[1], tabs[2]]));
        Assert.Equal(new(7, false, "Premium 1"), StashUpgrade.Parse(["quad", "Premium", "1"], tabs));
        Assert.Equal(new(7, false, "2"), StashUpgrade.Parse(["quad", "2"], tabs));
        Assert.Equal(new(1, true, null), StashUpgrade.Parse(["premium", "all"], tabs));
    }

    /// <summary>A removed normal tab counts, as it does for the server.</summary>
    [Fact]
    public void Starter_names_without_a_normal_tab_are_kept() =>
        Assert.Equal(["1", "4"], StashUpgrade.NamesToKeep([new("1", 1, true), new("2", 0, true), new("3", 0, false)], ["1", "2", "3", "4"]));
}
