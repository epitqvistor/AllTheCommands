using DualMod.AllTheCommands.Server.Foulborn;
using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Server.Tests;

/// <summary>Import of an item copied in game: the text, and the item code the server makes of it.</summary>
public sealed class CopiedItemTests
{
    const string Vest = """
        Rarity: Rare
        Crafted Item
        Silken Vest
        --------
        Quality: +20% (augmented)
        Energy Shield: 109 - 121
        --------
        Requirements:
        Int: 37
        Level: 11
        --------
        Sockets: B-B G 
        --------
        Item Level: 100
        --------
        Regenerate 22.57 Life per second
        +15% to Lightning Resistance
        +55 to maximum Mana
        --------
        """;

    static readonly StatDescription[] Descriptions =
    [
        new(["regen"], [new StatVariant(["#"], "Regenerate {0} Life per second", [("per_minute_to_per_second", 1)])]),
        new(["lightning"], [new StatVariant(["#"], "{0:+d}% to Lightning Resistance", [])]),
        new(["mana"], [new StatVariant(["#"], "{0:+d} to maximum Mana", [])]),
        new(["life"], [new StatVariant(["#"], "{0:+d} to maximum Life", [])]),
        new(["seed", "name"], [new StatVariant(["#", "1"], "{0} in the name of Xibaqua", []), new StatVariant(["#", "2"], "{0} in the name of Doryani", [])]),
    ];

    static StatDescription? Describe(string stat) => Descriptions.FirstOrDefault(d => d.Stats.Contains(stat));

    static FbModInfo Mod(string id, params (string Stat, int Min, int Max)[] stats) =>
        new(id, id, 1, 1, [], [1], [.. stats.Select(s => new FbStatRange(s.Stat, s.Min, s.Max))], ModWording.RangeLines(stats, Describe), "test", 0);

    sealed class Catalog : IFoulbornCatalog
    {
        static readonly FbModInfo Silent = new("Silent", "", 3, 1, [], [], [new FbStatRange("hidden", 1, 1)], [], "test", 0);
        static readonly List<FbModInfo> Any = [Mod("Life", ("life", 1, 100)), Mod("Regen", ("regen", 60, 2000)), Mod("Lightning", ("lightning", 6, 48)), Mod("Mana", ("mana", 15, 80))];
        public IReadOnlyList<FbClassInfo> Classes => [];
        public IReadOnlyList<FbBaseInfo> Bases =>
        [
            Base("vest", "Silken Vest"), Base("plain", "Vest"), Base("ring1", "Two-Stone Ring", "+(12-16)% to Lightning Resistance"), Base("ring2", "Two-Stone Ring", "+(12-16) to maximum Life"),
        ];
        static FbBaseInfo Base(string id, string name, params string[] implicits) => new(id, name, "c", "C", 1, 1, 1, true, implicits);
        public IReadOnlyList<FbUniqueInfo> Uniques => [Unique("Vanity (Legacy)", true), Unique("Vanity", false)];
        static FbUniqueInfo Unique(string name, bool legacy) => new(name, "jewel", "Timeless Jewel", "c", "C", 0, legacy);
        public (FbBaseInfo Base, IReadOnlyList<FbModInfo> Implicits, int MaxPrefixes, int MaxSuffixes)? BaseDetail(string baseId) =>
            (Bases.First(b => b.Id == baseId), baseId == "ring2" ? [Mod("RingLife", ("life", 12, 16))] : [], 3, 3);
        public FbUniqueDetailResponse? UniqueDetail(string name) => new(0, Uniques.First(u => u.Name == name), null, 84, [],
            [Mod("Seed", ("seed", 100, 8000), ("name", 1, 2)), Silent], [], null);
        public IReadOnlyList<FbModInfo>? Pool(string pool, string baseId, string unique, int itemLevel, out string? error) { error = null; return pool == FoulbornPool.AnyExplicit ? Any : []; }
        public RuleContext? Context(FbSpec spec, out string? error) { error = null; return null; }
        public FbModInfo? AnyMod(string id) => Any.FirstOrDefault(m => m.Id == id);
        public IReadOnlyList<string> Word(FbModInfo mod, IReadOnlyList<int> values) => ModWording.Lines([.. mod.Stats.Select(s => s.Stat)], values, Describe);
    }

    static CopiedItemReader.Result Read(string text) => CopiedItemReader.Read(CopiedItem.Parse(text.Replace("\n", "\r\n"), out _)!, new Catalog());

    [Fact]
    public void A_rare_copied_in_game_becomes_its_item_code()
    {
        Assert.True(CopiedItem.Is(Vest));
        var read = Read(Vest);
        Assert.Null(read.Error);
        Assert.Empty(read.Problems);
        var code = FoulbornItemCode.Parse(read.Code!.Write(), out _)!;
        Assert.Equal(("vest", "rare", 100, 20, "BB G"), (code.BaseId, code.Rarity, code.ItemLevel, code.Quality, code.Sockets));
        Assert.Equal(["Regen", "Lightning", "Mana"], code.Mods.Select(m => m.Id));
        Assert.Equal([1354, 15, 55], code.Mods.Select(m => m.Values[0]));
    }

    [Fact]
    public void The_advanced_copy_gives_kinds_values_and_states()
    {
        var read = Read("""
            Item Class: Rings
            Rarity: Rare
            Doom Band
            Two-Stone Ring
            --------
            Item Level: 84
            --------
            { Implicit Modifier — Life }
            +14(12-16) to maximum Life (implicit)
            --------
            { Fractured Suffix Modifier "of the Drake" (Tier: 4) — Resistance }
            +26(24-29)% to Lightning Resistance
            { Prefix Modifier "Blue" (Tier: 4) — Mana }
            +40(35-45) to maximum Mana — Unscalable Value
            (Mana is spent
            on skills)
            --------
            Corrupted
            --------
            Shaper Item
            """);
        Assert.Empty(read.Problems);
        Assert.Equal("ring2", read.Code!.BaseId); // the Two-Stone Ring with that implicit
        Assert.True(read.Code.Corrupted);
        Assert.Equal(["shaper"], read.Code.States);
        Assert.Equal([("RingLife", true, false, 14), ("Lightning", false, true, 26), ("Mana", false, false, 40)],
            read.Code.Mods.Select(m => (m.Id, m.Implicit, m.Fractured, m.Values[0])));
    }

    [Fact]
    public void A_unique_keeps_its_own_modifiers_and_leaves_out_its_flavour()
    {
        var read = Read("Rarity: Unique\nFoulborn Vanity\nTimeless Jewel\n--------\nRadius: Large\n--------\nItem Level: 84\n--------\n"
            + "4567 in the name of Doryani\nNonsense here\n--------\nThey believed themselves\nthe greatest\n--------\nPlace into an allocated Jewel Socket.");
        Assert.Equal("Vanity", read.Code!.Unique);
        Assert.True(read.Code.Foulborn);
        Assert.Equal(["Seed", "Silent"], read.Code.Mods.Select(m => m.Id));
        Assert.Equal([4567, 2], read.Code.Mods[0].Values);
        Assert.Equal("Nonsense here", Assert.Single(read.Problems).Line);
    }

    [Fact]
    public void Magic_names_gems_and_plain_items_are_found()
    {
        Assert.Equal("vest", Read("Rarity: Magic\nVirile Silken Vest of the Drake\n--------\nItem Level: 5").Code!.BaseId);
        Assert.Equal("plain", Read("Rarity: Normal\nSuperior Vest\n--------\nItem Level: 5").Code!.BaseId);
        var gem = FoulbornItemCode.Parse(Read("Rarity: Gem\nFireball\n--------\nFire\nLevel: 20 (Max)\nQuality: +19% (augmented)\n--------\nRequirements:\nLevel: 70").Code!.Write(), out _)!;
        Assert.Equal(("Fireball", 20, 19), (gem.Gem, gem.GemLevel, gem.Quality));
        Assert.Equal("Chaos Orb", FoulbornItemCode.Parse(Read("Rarity: Currency\nChaos Orb\n--------\nStack Size: 5/20").Code!.Write(), out _)!.Item);
        Assert.Contains("Nothing", Read("Rarity: Rare\nDoom\nNothing\n--------\nItem Level: 5").Error);
        Assert.Contains("unidentified", Read("Rarity: Unique\nVest\n--------\nItem Level: 5\n--------\nUnidentified").Error);
    }

    [Fact]
    public void Item_codes_and_several_items_are_not_one_copied_item()
    {
        Assert.False(CopiedItem.Is("""ATC:{"base":"a","rarity":"rare"}"""));
        Assert.False(CopiedItem.Is("+55 to maximum Mana"));
        Assert.Null(CopiedItem.Parse(Vest + "\n" + Vest, out string? error));
        Assert.Contains("2 copied items", error);
    }
}
