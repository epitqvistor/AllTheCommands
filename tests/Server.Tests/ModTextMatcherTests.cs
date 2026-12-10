using DualMod.AllTheCommands.Server.Foulborn;
using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Server.Tests;

public sealed class ModTextMatcherTests
{
    static readonly StatDescription[] Descriptions =
    [
        new(["life"], [new StatVariant(["#"], "{0:+d} to maximum Life", [])]),
        new(["min", "max"], [new StatVariant(["#", "#"], "Adds {0} to {1} Physical Damage", [])]),
        new(["speed"], [new StatVariant(["1|#"], "{0}% increased Attack Speed", []), new StatVariant(["#|-1"], "{0}% reduced Attack Speed", [("negate", 1)])]),
        new(["regen"], [new StatVariant(["#"], "Regenerate {0} Life per second", [("per_minute_to_per_second", 1)])]),
        new(["armour"], [new StatVariant(["#"], "{0:+d} to Armour", [])]),
        new(["freeze"], [new StatVariant(["1|99"], "{0}% chance to Freeze", []), new StatVariant(["100|#"], "Always Freeze", [])]),
        new(["arrows"], [new StatVariant(["1"], "Bow Attacks fire an additional Arrow", []), new StatVariant(["2|#"], "Bow Attacks fire {0} additional Arrows", [])]),
    ];

    static StatDescription? Describe(string stat) => Descriptions.FirstOrDefault(d => d.Stats.Contains(stat));

    static FbModInfo Mod(string id, int tier, params (string Stat, int Min, int Max)[] stats) =>
        new(id, id, 1, 1, [], [1], [.. stats.Select(s => new FbStatRange(s.Stat, s.Min, s.Max))], ModWording.RangeLines(stats, Describe), "test", tier);

    static readonly FbModInfo Life1 = Mod("Life1", 1, ("life", 80, 89)), Life2 = Mod("Life2", 2, ("life", 70, 79)),
        Damage = Mod("Damage", 1, ("min", 5, 8), ("max", 10, 15)), Slow = Mod("Slow", 0, ("speed", -20, -10)),
        Fast = Mod("Fast", 1, ("speed", 10, 20)), Regen = Mod("Regen", 1, ("regen", 60, 1000)),
        Both = Mod("Both", 1, ("life", 5, 99), ("speed", 5, 99)), Chance = Mod("Chance", 1, ("freeze", 3, 5)),
        Hybrid = Mod("Hybrid", 1, ("armour", 20, 30), ("life", 10, 20)), Arrow = Mod("Arrow", 1, ("arrows", 1, 1)),
        ArrowLocal = Mod("OtherLife", 0, ("life", 1, 1000));

    static IReadOnlyList<string> Word(FbModInfo mod, IReadOnlyList<int> values) =>
        ModWording.Lines([.. mod.Stats.Select(s => s.Stat)], values, Describe);

    static readonly IReadOnlyList<FbModInfo> Any = [ArrowLocal, Life1, Life2, Damage, Slow, Fast, Regen, Hybrid, Arrow, Both, Chance];

    static FbTextMod One(string text, bool free = false) => Assert.Single(All(text, free));

    static IReadOnlyList<FbTextMod> All(string text, bool free = false) => ModTextMatcher.Match(ModTextLines.Of(text), new ModTextMatcher.Scope(
        [[(FoulbornPool.Affix, (IReadOnlyList<FbModInfo>)[Life1, Life2, Damage, Fast, Regen, Hybrid, Both, Chance])]], Any, Word, free));

    static void Is(FbTextMod found, string id, params int[] values)
    {
        Assert.Null(found.Problem);
        Assert.Equal(id, found.Candidates[0].Mod.Id);
        Assert.Equal(values, found.Candidates[0].Values);
    }

    [Fact]
    public void A_line_gives_the_modifier_and_its_values()
    {
        Is(One("+85 to maximum Life"), "Life1", 85);
        Is(One("  72 TO  maximum life "), "Life2", 72);
        Is(One("Adds 6 to 12 Physical Damage"), "Damage", 6, 12);
        Is(One("15% increased attack speed"), "Fast", 15);
        Is(One("4% chance to Freeze"), "Chance", 4);
        Is(One("7% chance to Freeze", free: true), "Chance", 7);
        Is(One("Regenerate 5 Life per second"), "Regen", 300);
        Is(One("Bow Attacks fire an additional Arrow", free: true), "Arrow", 1);
    }

    [Fact]
    public void The_rules_bind_the_values_and_free_mode_does_not()
    {
        var over = One("+5000 to maximum Life");
        Assert.Empty(over.Candidates);
        Assert.Contains("out of range", over.Problem);
        Assert.Equal("+(80-89) to maximum Life", Assert.Single(over.Suggestions));
        Is(One("+5000 to maximum Life", free: true), "Life1", 5000);
        Is(One("Bow Attacks fire 7 additional Arrows", free: true), "Arrow", 7);
        Assert.Contains("up to", One("+900000 to maximum Life", free: true).Problem);
        Assert.Contains("Free mode", One("12% reduced Attack Speed").Problem);
        Is(One("12% reduced Attack Speed", free: true), "Slow", -12);
        Is(One("25% reduced Attack Speed", free: true), "Slow", -25);
    }

    [Fact]
    public void The_items_own_modifier_comes_before_another_that_reads_the_same() =>
        Is(One("+85 to maximum Life", free: true), "Life1", 85);

    [Fact]
    public void Lines_that_are_one_modifier_are_read_together()
    {
        Is(One("+25 to Armour\n+15 to maximum Life"), "Hybrid", 25, 15);
        Is(One("+25 to Armour / +15 to maximum Life"), "Hybrid", 25, 15);
        var half = One("+25 to Armour");
        Assert.Contains("together", half.Problem);
        Assert.Single(half.Suggestions);
        // Typed as one, they are the one modifier that has them both; on lines of their own, two modifiers if they can be.
        Is(One("+85 to maximum Life / 15% increased Attack Speed"), "Both", 85, 15);
        Is(One("+5 to maximum Life\n5% increased Attack Speed"), "Both", 5, 5);
        // Two modifiers of their own stay two.
        Assert.Equal(2, All("+85 to maximum Life\n15% increased Attack Speed").Count);
    }

    [Fact]
    public void A_misspelt_line_brings_suggestions_that_can_be_added()
    {
        var typo = One("+85 to maximun lif");
        Assert.Contains("Did you mean", typo.Problem);
        string first = typo.Suggestions[0];
        Assert.Equal("+85 to maximum Life", first);
        Assert.Null(One(first).Problem);
        Assert.Empty(One("qqqq wwww").Suggestions);
        Assert.Empty(One("12").Candidates);
    }

    [Fact]
    public void A_pasted_item_gives_its_modifiers_only()
    {
        Assert.Equal(["{implicit}{range:0.5}+(10-20) to Armour", "+85 to maximum Life", "{range:1}(10-20)% increased Attack Speed"], ModTextLines.Of(
            "Rarity: RARE\nDoom Shell\nAstral Plate\nCrafted: true\nPrefix: {range:0.5}Life1\nQuality: 20\nSockets: R-R-R\nLevelReq: 62\nImplicits: 1\n"
            + "{tags:defences}{range:0.5}+(10-20) to Armour\n{crafted}+85 to maximum Life\r\n{range:1}(10-20)% increased Attack Speed\nCorrupted\n"));
        Assert.Equal(["{enchant}+5 to Armour", "+85 to maximum Life"], ModTextLines.Of(
            "Item Class: Rings\nRarity: Rare\nDoom Loop\nGold Ring\n--------\nItem Level: 84\n--------\n+5 to Armour (enchant)\n--------\n+85 to maximum Life\n"));
        Is(One("{range:1}(10-20)% increased Attack Speed"), "Fast", 20);
        Is(One("(10-20)% increased Attack Speed"), "Fast", 15);
    }

    [Fact]
    public void An_edited_modifier_keeps_its_place_and_its_unshown_values()
    {
        var hidden = Mod("Hidden", 1, ("life", 80, 89), ("nothing_shown", 0, 100));
        FbTextMod read = One("+87 to maximum Life");
        var edited = ModTextMatcher.WithEdit(read, "+87 to maximum Life", hidden, [81, 42], Word).Candidates;
        Assert.Equal((FoulbornPool.Edit, "Hidden"), (edited[0].Pool, edited[0].Mod.Id));
        Assert.Equal([87, 42], edited[0].Values);
        Assert.Equal("Life1", edited[1].Mod.Id);
        // Values outside its range are the client's to judge; another text is not it.
        Assert.Equal([500, 42], ModTextMatcher.WithEdit(read, "+500 to maximum Life", hidden, [81, 42], Word).Candidates[0].Values);
        Assert.Same(read, ModTextMatcher.WithEdit(read, "15% increased Attack Speed", hidden, [81, 42], Word));
        Assert.Equal([25, 15], ModTextMatcher.WithEdit(read, "{implicit}+25 to Armour / +15 to maximum Life", Hybrid, [20, 10], Word).Candidates[0].Values);
    }

    [Fact]
    public void The_games_line_breaks_split_the_wording()
    {
        StatDescription broken = new(["s"], [new StatVariant(["#"], @"First {0}\nSecond", [])]);
        Assert.Equal(["First 3", "Second"], ModWording.Lines(["s"], [3], _ => broken));
    }

    [Fact]
    public void Marked_lines_go_where_they_belong()
    {
        Assert.Equal(FoulbornPool.AnyEnchant, One("+85 to maximum Life (enchant)", free: true).Candidates[0].Pool);
        Assert.Equal(FoulbornPool.AnyImplicit, One("+85 to maximum Life (implicit)", free: true).Candidates[0].Pool);
        Assert.Contains("Free mode", One("+85 to maximum Life (enchant)").Problem);
        Assert.Contains("implicit", One("+85 to maximum Life (implicit)").Problem);
    }
}
