using DualMod.AllTheCommands.Server;
using Xunit;

namespace Server.Tests;

public sealed class BreachGiftsTests
{
    [Fact]
    public void No_arguments_give_one_of_each_kind_at_level_83()
    {
        var order = BreachGifts.ParseWombgifts([])!;
        Assert.Equal(4, order.BaseIds.Count);
        Assert.Equal(1, order.Count);
        Assert.Equal(83, order.Level);
    }

    [Theory]
    [InlineData("lavish", "Metadata/Items/Chayula/CurrencyFruit")]
    [InlineData("ANCIENT", "Metadata/Items/Chayula/UniqueItemFruit")]
    [InlineData("provisioning", "Metadata/Items/Chayula/EquipmentFruit")]
    [InlineData("mysterious", "Metadata/Items/Chayula/MiscFruit")]
    public void A_kind_gives_only_that_kind(string word, string id) =>
        Assert.Equal([id], BreachGifts.ParseWombgifts([word])!.BaseIds);

    [Fact]
    public void Kind_count_and_level_are_read_in_order()
    {
        var order = BreachGifts.ParseWombgifts(["all", "5", "70"])!;
        Assert.Equal(4, order.BaseIds.Count);
        Assert.Equal((5, 70), (order.Count, order.Level));
        var noKind = BreachGifts.ParseWombgifts(["10"])!;
        Assert.Equal((4, 10, 83), (noKind.BaseIds.Count, noKind.Count, noKind.Level));
    }

    [Theory]
    [InlineData("growing")]
    [InlineData("lavish", "0")]
    [InlineData("lavish", "61")]
    [InlineData("lavish", "1", "0")]
    [InlineData("lavish", "1", "101")]
    [InlineData("lavish", "1", "83", "extra")]
    [InlineData("lavish", "many")]
    public void Wrong_arguments_are_refused(params string[] args) => Assert.Null(BreachGifts.ParseWombgifts(args));

    [Fact]
    public void Hiveblood_fills_to_the_top_by_default()
    {
        Assert.Equal(int.MaxValue, BreachGifts.ParseHiveblood([]));
        Assert.Equal(int.MaxValue, BreachGifts.ParseHiveblood(["MAX"]));
        Assert.Equal(5000, BreachGifts.ParseHiveblood(["5000"]));
        Assert.Null(BreachGifts.ParseHiveblood(["0"]));
        Assert.Null(BreachGifts.ParseHiveblood(["-3"]));
        Assert.Null(BreachGifts.ParseHiveblood(["lots"]));
        Assert.Null(BreachGifts.ParseHiveblood(["1", "2"]));
    }

    [Theory]
    [InlineData(int.MaxValue, 40_000, 100_000, 60_000)]
    [InlineData(5_000, 40_000, 100_000, 5_000)]
    [InlineData(5_000, 98_000, 100_000, 2_000)]
    [InlineData(5_000, 100_000, 100_000, 0)]
    [InlineData(5_000, -10, 100_000, 5_000)]
    public void Award_never_goes_past_the_capacity(int asked, int balance, int capacity, int expected) =>
        Assert.Equal(expected, BreachGifts.ToAward(asked, balance, capacity));
}
