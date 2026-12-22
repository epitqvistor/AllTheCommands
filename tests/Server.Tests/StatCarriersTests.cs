using DualMod.AllTheCommands.Server.Foulborn;
using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Server.Tests;

public sealed class StatCarriersTests
{
    static readonly StatDescription[] Descriptions =
    [
        new(["life"], [new StatVariant(["#"], "{0:+d} to maximum Life", [])]),
        new(["armour"], [new StatVariant(["#"], "{0:+d} to Armour", [])]),
        new(["crit_more"], [new StatVariant(["1|#"], "{0}% more Critical Strike Chance", []),
            new StatVariant(["#|-1"], "{0}% less Critical Strike Chance", [("negate", 1)])]),
        new(["skill"], [new StatVariant(["#"], "Grants Level {0} Something", [])]),
        new(["nowhere"], [new StatVariant(["#"], "{0}% more Fun", [])]),
    ];

    static StatDescription? Describe(string stat) => Descriptions.FirstOrDefault(d => d.Stats.Contains(stat));

    static FbModInfo Mod(string id, int generation, params (string Stat, int Min, int Max)[] stats) =>
        new(id, id, generation, 1, [], [1], [.. stats.Select(s => new FbStatRange(s.Stat, s.Min, s.Max))], ModWording.RangeLines(stats, Describe), "test", 0);

    static readonly FbModInfo Hybrid = Mod("Hybrid", 1, ("armour", 20, 30), ("life", 10, 20)),
        UniqueCrit = Mod("UniqueCrit", 3, ("crit_more", 10, 10), ("life", 40, 50), ("armour", 1, 2)),
        GrantedCrit = Mod("GrantedCrit", 3, ("crit_more", 50, 50), ("skill", 20, 20)),
        Life = Mod("Life", 1, ("life", 70, 79));

    static readonly IReadOnlyList<FbModInfo> Any = [Hybrid, UniqueCrit, GrantedCrit, Life];

    static readonly StatCarriers Carriers = new(Descriptions, Any, m => m.Id != "GrantedCrit");

    static IReadOnlyList<string> Word(FbModInfo mod, IReadOnlyList<int> values) =>
        ModWording.Lines([.. mod.Stats.Select(s => s.Stat)], values, Describe);

    static FbTextMod One(string text, bool free = true, StatCarriers? carriers = null) => Assert.Single(ModTextMatcher.Match(ModTextLines.Of(text),
        new ModTextMatcher.Scope([[(FoulbornPool.Affix, (IReadOnlyList<FbModInfo>)[Life])]], Any, Word, free, carriers ?? Carriers)));

    [Fact]
    public void A_stat_only_rolled_with_others_is_carried_with_them_at_0()
    {
        var found = One("+500 to Armour");
        Assert.Null(found.Problem);
        var c = Assert.Single(found.Candidates);
        Assert.Equal("Hybrid", c.Mod.Id);
        Assert.Equal([500, 0], c.Values);
        Assert.Equal(FoulbornPool.AnyExplicit, c.Pool);
    }

    [Fact]
    public void Any_value_of_a_stat_no_item_rolls_alone()
    {
        var c = Assert.Single(One("20% more Critical Strike Chance").Candidates);
        Assert.Equal("UniqueCrit", c.Mod.Id);
        Assert.Equal([20, 0, 0], c.Values);
        Assert.Equal([-15, 0, 0], Assert.Single(One("15% less critical strike chance").Candidates).Values);
    }

    [Fact]
    public void A_modifier_that_grants_more_is_never_a_carrier() =>
        Assert.DoesNotContain(Carriers.For("20% more Critical Strike Chance"), c => c.Mod.Id == "GrantedCrit");

    [Fact]
    public void Fewest_other_stats_first() =>
        Assert.Equal(["Hybrid", "UniqueCrit"], Carriers.For("+5 to Armour").Select(c => c.Mod.Id));

    [Fact]
    public void A_modifier_that_words_the_line_alone_comes_first()
    {
        var c = Assert.Single(One("+75 to maximum Life").Candidates);
        Assert.Equal("Life", c.Mod.Id);
    }

    [Fact]
    public void Only_free_mode_and_a_stat_on_some_row()
    {
        Assert.NotNull(One("+500 to Armour", free: false).Problem);
        Assert.NotNull(One("20% more Fun").Problem);
        Assert.NotNull(One("+99999999999 to Armour").Problem);
        Assert.NotNull(One($"+{new string('9', 60)} to Armour").Problem);
        Assert.NotNull(One("+500 to Armour", carriers: new StatCarriers(Descriptions, [], _ => true)).Problem);
    }
}
