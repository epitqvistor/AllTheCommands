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
        public IReadOnlyList<FbModInfo>? Pool(string pool, string baseId, string unique, int itemLevel, out string? error)
        {
            (error, PoolReads) = (null, PoolReads + 1);
            return pool switch { FoulbornPool.AnyExplicit => Any, FoulbornPool.AnyCrucible => Nodes, _ => [] };
        }
        public int PoolReads;
        static readonly List<FbModInfo> Nodes = [Mod("NodeLife", ("life", 7, 7))];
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

    const string PobVest = "Rarity: Rare\nDoom\nSilken Vest\nItem Level: 84\n";

    static (string Id, int Value)[] Mods(string text)
    {
        var read = Read(text);
        Assert.Empty(read.Problems);
        return [.. read.Code!.Mods.Where(m => m.Id != "Silent").Select(m => (m.Id, m.Values[0]))];
    }

    [Theory]
    [InlineData("Selected Variant: 2", 50)]
    [InlineData("Selected Variant: 1", 10)]
    [InlineData("Unreleased: true", 50)] // no choice: the last one
    [InlineData("Selected Variant: 9", 50)] // past the list: the last one
    public void Path_of_Building_variants_give_the_selected_ones_lines(string selected, int life)
    {
        Assert.Equal([("RingLife", 13), ("Life", life), ("Mana", 40)], Mods($$"""
            Rarity: Rare
            Doom
            Two-Stone Ring
            Variant: Pre 3.0
            Variant: Current
            {{selected}}
            {variant:1}Vest
            {variant:2}Two-Stone Ring
            Item Level: 84
            Implicits: 2
            {variant:9}+5 to maximum Life
            +13 to maximum Life
            {variant:1}+10 to maximum Life
            {variant:2}{range:0.5}+50 to maximum Life
            {variant:1,2}+40 to maximum Mana
            {disabled}+30% to Lightning Resistance
            """));
    }

    [Fact]
    public void Alternative_variants_versions_and_groups_are_chosen_too()
    {
        Assert.Equal([("Life", 20), ("Mana", 30)], Mods(PobVest + """
            Variant: A
            Variant: B
            Variant: C
            Selected Variant: 2
            Has Alt Variant: true
            Selected Alt Variant: 2
            Has Alt Variant Two: true
            Selected Alt Variant Two: 3
            Allow Duplicate Variants: true
            Implicits: 0
            {variant:1}+10 to maximum Life
            {tags:life}{variant:2}+20 to maximum Life
            {variant:3}+30 to maximum Mana
            {variant:1}Requires Class Witch
            {variant:2}Requires Class Scion
            """));
        Assert.Equal([("Life", 20), ("Mana", 40), ("Lightning", 25)], Mods(PobVest + """
            Version: Old
            Version: Current
            Selected Version: 2
            Variant: A
            Variant: B
            Selected Variant Group: 1=1
            Selected Variant Group: 2=2
            Implicits: 0
            {version:1}+10 to maximum Life
            {version:2}+20 to maximum Life
            {version:2}{variant:1}{group:2}+30 to maximum Mana
            {version:1,2}{variant:2}{group:2}+40 to maximum Mana
            {variant:1}{group:1}+25% to Lightning Resistance
            {variant:2}{group:1}+26% to Lightning Resistance
            {variant:1}+99 to maximum Mana
            """));
        // Lines alone, with nothing chosen, are all taken.
        Assert.Equal(["+10 to maximum Life", "+50 to maximum Life"], ModTextLines.Of("{variant:1}+10 to maximum Life\n{variant:2}+50 to maximum Life"));
    }

    [Fact]
    public void A_foil_unique_from_Path_of_Building_is_a_unique()
    {
        const string text = "Rarity: RELIC\nVanity\nTimeless Jewel\nItem Level: 84\nImplicits: 0\n4567 in the name of Doryani\nFoil Unique (Celestial Quartz)";
        Assert.Equal(["4567 in the name of Doryani"], ModTextLines.Of(text));
        var read = Read(text);
        Assert.Empty(read.Problems);
        Assert.Equal(("Vanity", "unique"), (read.Code!.Unique, read.Code.Rarity));
    }

    [Fact]
    public void A_Vaal_gem_is_named_by_its_own_section_and_a_gem_stays_corrupted()
    {
        const string gem = "Item Class: Active Skill Gems\nRarity: Gem\nFireball\n--------\nVaal, Spell, Projectile, Fire\nLevel: 20 (Max)\nQuality: +20% (augmented)\n--------\n"
            + "Requirements:\nLevel: 70\n--------\nUnleashes a ball of fire.\n--------\nDeals 100 Fire Damage\n--------\n";
        const string vaal = "Vaal Fireball\n--------\nSouls Per Use: 25\n--------\nUnleashes a spiral.\n--------\n";
        FoulbornItemCode Code(string text) => FoulbornItemCode.Parse(Read(text).Code!.Write(), out _)!;
        var made = Code(gem + vaal + "Place into an item socket.\n--------\nCorrupted");
        Assert.Equal(("Vaal Fireball", 20, 20, true), (made.Gem, made.GemLevel, made.Quality, made.Corrupted));
        made = Code(gem + "Place into an item socket.");
        Assert.Equal(("Fireball", false), (made.Gem, made.Corrupted));
        Assert.DoesNotContain("corrupted", made.Write());
    }

    [Fact]
    public void Each_kind_of_line_is_read_once_and_the_lines_are_limited()
    {
        var catalog = new Catalog();
        CopiedItemReader.Result Of(string text) => CopiedItemReader.Read(CopiedItem.Parse(text, out _)!, catalog);
        string mixed = PobVest + "Implicits: 0\n" + string.Concat(Enumerable.Repeat("{enchant}+5 to maximum Life\n+6 to maximum Life\n", 5));
        var read = Of(mixed);
        Assert.Equal(5, read.Code!.Mods.Count(m => m.Enchant));
        Assert.Equal(10, read.Code.Mods.Count);
        int once = catalog.PoolReads;
        read = Of(mixed + string.Concat(Enumerable.Repeat("{enchant}+5 to maximum Life\n+6 to maximum Life\n", 395)));
        Assert.Equal(once * 2, catalog.PoolReads);
        Assert.Equal(CopiedItemReader.MaxLines, read.Code!.Mods.Count);
        Assert.Contains($"at most {CopiedItemReader.MaxLines}", Assert.Single(read.Problems).Problem);
    }

    [Fact]
    public void A_Crucible_line_becomes_the_mark_item_codes_have_for_it()
    {
        var mod = Assert.Single(Read(PobVest + "Implicits: 0\n{crucible}+7 to maximum Life").Code!.Mods);
        Assert.Equal(("NodeLife", true, 7), (mod.Id, mod.Scourge, mod.Values[0]));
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
