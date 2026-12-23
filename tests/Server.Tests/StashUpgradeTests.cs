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

    static IReadOnlyList<int> Select(int open, out string? why, params string[] args) =>
        StashUpgrade.Select(Tabs, open, StashUpgrade.Parse(args, Tabs), out why);

    [Fact]
    public void All_takes_every_shown_normal_tab()
    {
        Assert.Equal([0, 1, 4], Select(2, out string? why, "ALL"));
        Assert.Null(why);
    }

    [Fact]
    public void No_argument_takes_the_open_tab() => Assert.Equal([1], Select(1, out _));

    [Fact]
    public void A_name_with_spaces_takes_every_normal_tab_of_it() => Assert.Equal([1, 4], Select(0, out _, "My", "Loot"));

    [Theory]
    [InlineData(2, "Premium\" is not a normal tab")]
    [InlineData(2, "is not a normal tab", "premium")]
    [InlineData(0, "No stash tab is called \"nope\"", "nope")]
    [InlineData(0, "No stash tab is called \"gone\"", "gone")]
    [InlineData(5, "Open the stash tab")]
    [InlineData(99, "Open the stash tab")]
    [InlineData(0, "is not a normal or premium tab", "quad", "Quad")]
    public void Says_why_nothing_is_upgraded(int open, string expected, params string[] args)
    {
        Assert.Empty(Select(open, out string? why, args));
        Assert.Contains(expected, why);
    }

    [Fact]
    public void All_with_no_normal_tab_left_says_so()
    {
        StashUpgrade.Tab[] tabs = [new("Premium", 1, true)];
        Assert.Empty(StashUpgrade.Select(tabs, 0, StashUpgrade.Parse(["all"], tabs), out string? why));
        Assert.Contains("no normal tab left", why);
    }

    [Fact]
    public void Quad_takes_normal_and_premium_tabs()
    {
        Assert.Equal([0, 1, 2, 4], Select(0, out _, "quad", "all"));
        Assert.Equal([2], Select(2, out _, "Quad"));
        Assert.Equal([1, 4], Select(0, out _, "quad", "my", "loot"));
        Assert.True(StashUpgrade.MayBeQuad(["QUAD"]));
        Assert.False(StashUpgrade.MayBeQuad([]));
    }

    [Fact]
    public void A_whole_tab_name_is_not_read_as_a_kind_and_a_name()
    {
        StashUpgrade.Tab[] tabs = [new("1", 0, true), new("Premium 1", 1, true), new("Quad 1", 7, true)];
        Assert.Equal(new(1, false, "Premium 1"), StashUpgrade.Parse(["Premium", "1"], tabs));
        Assert.Equal(new(7, false, "Premium 1"), StashUpgrade.Parse(["quad", "Premium", "1"], tabs));
        Assert.Equal(new(7, false, "2"), StashUpgrade.Parse(["quad", "2"], tabs));
        Assert.Equal(new(1, true, null), StashUpgrade.Parse(["premium", "all"], tabs));
    }

    /// <summary>A removed normal tab counts, as it does for the server.</summary>
    [Fact]
    public void Starter_names_without_a_normal_tab_are_kept() =>
        Assert.Equal(["1", "4"], StashUpgrade.NamesToKeep([new("1", 1, true), new("2", 0, true), new("3", 0, false)], ["1", "2", "3", "4"]));
}
