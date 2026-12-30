using DualMod.AllTheCommands.Server;
using Xunit;

namespace Server.Tests;

public sealed class StashClearTests
{
    // 0 a normal tab, 1-2 currency tabs, 3 a unique tab with page 4, 5 a removed tab, 6 a normal tab called like a kind.
    static readonly StashClear.Tab[] Tabs =
    [
        new("My  Loot", 0, true, -1, 3), new("Currency", 3, true, -1, 10), new("Orbs", 3, true, -1, 1),
        new("Unique", 4, true, -1, 0), new("1", 4, false, 3, 7), new("Currency", 3, false, -1, 0), new("currency", 0, true, -1, 2),
    ];

    static IReadOnlyList<int> Select(string line, out string? why) =>
        StashClear.Select(Tabs, StashClear.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries), Tabs), out why);

    [Theory]
    [InlineData("currency", new[] { 1, 2 })]
    [InlineData("CURRENCY", new[] { 1, 2 })]
    [InlineData("tab currency", new[] { 1, 6 })]
    [InlineData("orbs", new[] { 2 })]
    [InlineData("tab my loot", new[] { 0 })]
    [InlineData("unique", new[] { 3, 4 })]
    [InlineData("normal", new[] { 0, 6 })]
    public void Takes_a_kind_or_a_name(string line, int[] tabs)
    {
        Assert.Equal(tabs, Select(line, out string? why));
        Assert.Null(why);
    }

    [Theory]
    [InlineData("", "Which tabs?")]
    [InlineData("gem", "no gem tab")]
    [InlineData("tab nope", "no tab called \"nope\"")]
    public void Says_why_nothing_is_emptied(string line, string part)
    {
        Assert.Empty(Select(line, out string? why));
        Assert.Contains(part, why);
    }

    [Fact]
    public void A_tab_called_tab_something_is_found_and_empty_ones_are_told()
    {
        StashClear.Tab[] tabs = [new("Tab 1", 0, true, -1, 0)];
        Assert.Empty(StashClear.Select(tabs, StashClear.Parse(["tab", "1"], tabs), out string? why));
        Assert.Contains("empty already", why);
    }

    [Fact]
    public void Lists_only_what_holds_items()
    {
        Assert.Equal(
        [
            ("undo", "put back 5 items"), ("normal", "every normal tab (2), 5 items"), ("currency", "every currency tab (2), 11 items"),
            ("unique", "every unique tab (1), 7 items"), ("tab My Loot", "1 tab, 3 items"), ("tab Currency", "2 tabs, 12 items"),
            ("tab Orbs", "1 tab, 1 item"), ("tab Unique", "1 tab, 7 items"),
        ], StashClear.Choices(Tabs, 5));
        Assert.Empty(StashClear.Choices([new("1", 0, true, -1, 0)], 0));
    }

    [Theory]
    [InlineData("5000", 5000)]
    [InlineData("1000000000", 1000000000)]
    [InlineData("0", null)]
    [InlineData("-5", null)]
    [InlineData("1000000001", null)]
    [InlineData("x", null)]
    [InlineData("1 2", null)]
    public void Reads_the_dust_amount(string line, int? amount) => Assert.Equal(amount, SettlersDust.Parse(line.Split(' ')));
}
