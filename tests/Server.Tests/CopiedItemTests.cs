using DualMod.AllTheCommands.Server.Foulborn;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.ServerBridge;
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
        new(["armour", "slow"], [new StatVariant(["#", "#"], "{0}% increased Armour\n{1}% reduced Movement Speed", [])]),
        new(["explode"], [new StatVariant(["#"], "Enemies you Kill Explode, dealing {0}% of\ntheir Maximum Life as Physical Damage", [])]),
        new(["conduit"], [new StatVariant(["#"], "Conduit", [])]),
        new(["duration"], [new StatVariant(["1|#"], "{0}% increased Skill Effect Duration", []), new StatVariant(["#|-1"], "{0}% reduced Skill Effect Duration", [("negate", 1)])]),
        new(["seed", "name"], [new StatVariant(["#", "1"], "{0} in the name of Xibaqua", []), new StatVariant(["#", "2"], "{0} in the name of Doryani", [])]),
    ];

    static StatDescription? Describe(string stat) => Descriptions.FirstOrDefault(d => d.Stats.Contains(stat));

    static FbModInfo Mod(string id, params (string Stat, int Min, int Max)[] stats) =>
        new(id, id, 1, 1, [], [1], [.. stats.Select(s => new FbStatRange(s.Stat, s.Min, s.Max))], ModWording.RangeLines(stats, Describe), "test", 0);

    sealed class Catalog : IFoulbornCatalog
    {
        static readonly FbModInfo Silent = new("Silent", "", 3, 1, [], [], [new FbStatRange("hidden", 1, 1)], [], "test", 0);
        static readonly List<FbModInfo> Any = [Mod("Life", ("life", 1, 100)), Mod("Regen", ("regen", 60, 2000)), Mod("Lightning", ("lightning", 6, 48)), Mod("Mana", ("mana", 15, 80)), Mod("Heavy", ("armour", 10, 50), ("slow", 1, 9)), Mod("Explode", ("explode", 1, 10))];
        public IReadOnlyList<FbClassInfo> Classes => [];
        public IReadOnlyList<FbBaseInfo> Bases =>
        [
            Base("vest", "Silken Vest"), Base("plain", "Vest"), Base("ring1", "Two-Stone Ring", "+(12-16)% to Lightning Resistance"), Base("ring2", "Two-Stone Ring", "+(12-16) to maximum Life"), Base("contract", "Contract: Bunker"), Base("staff", "Maelström Staff"),
            Base("Metadata/Items/Maps/MapTier6_3", "Strand Map"), Base("Metadata/Items/Maps/MapWorldsStrand", "Strand Map"), Base("treads", "Dual Treads", "20% increased Armour\n5% reduced Movement Speed"),
        ];
        static FbBaseInfo Base(string id, string name, params string[] implicits) => new(id, name, "c", "C", 1, 1, 1, true, implicits);
        public Action? OnUniques;
        public IReadOnlyList<FbUniqueInfo> Uniques { get { OnUniques?.Invoke(); return All; } }
        static IReadOnlyList<FbUniqueInfo> All => [Unique("Vanity (Legacy)", true), Unique("Vanity", false), Unique("Timetwist", false), Unique("Contract: The Twins", false), Unique("Kitava's Hunger", false), Unique("Mjölner", false)];
        static FbUniqueInfo Unique(string name, bool legacy) => new(name, "jewel", "Timeless Jewel", "c", "C", 0, legacy);
        public (FbBaseInfo Base, IReadOnlyList<FbModInfo> Implicits, int MaxPrefixes, int MaxSuffixes)? BaseDetail(string baseId) =>
            (Bases.First(b => b.Id == baseId), baseId == "ring2" ? [Mod("RingLife", ("life", 12, 16))] : baseId == "treads" ? [Mod("OwnHeavy", ("armour", 10, 50), ("slow", 1, 9))] : [], 3, 3);
        public FbUniqueDetailResponse? UniqueDetail(string name) => new(0, Uniques.First(u => u.Name == name), null, 84, [],
            name == "Timetwist" ? [Mod("Duration", ("duration", -15, 15)), Mod("Conduit", ("conduit", 1, 1))]
                : [Mod("Seed", ("seed", 100, 8000), ("name", 1, 2)), Silent], [], null);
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

    static CopiedItemReader.Result Read(string text)
    {
        var catalog = new Catalog();
        return CopiedItemReader.Read(CopiedItemReader.Parse(text.Replace("\n", "\r\n"), catalog, out _)!, catalog);
    }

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
        Assert.Equal([("Life", 20), ("Life", 20), ("Mana", 30)], Mods(PobVest + """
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
    public void A_modifier_of_two_lines_from_Path_of_Building_is_one()
    {
        Assert.Equal([("Heavy", 20), ("Life", 10)], Mods(PobVest + "Implicits: 0\n{range:0.5}20% increased Armour\n5% reduced Movement Speed\n+10 to maximum Life"));
        Assert.Equal([("Life", 10)], Mods(PobVest + "Implicits: 0\n{disabled}20% increased Armour\n{disabled}5% reduced Movement Speed\n+10 to maximum Life"));
        // One of them off: the other is still on the item, and is not lost silently.
        var half = Read(PobVest + "Implicits: 0\n{disabled}20% increased Armour\n5% reduced Movement Speed\n+10 to maximum Life");
        Assert.Equal(("Life", "5% reduced Movement Speed"), (Assert.Single(half.Code!.Mods).Id, Assert.Single(half.Problems).Line));
        // A sentence over two lines it marks and counts once.
        const string kill = "Enemies you Kill Explode, dealing 5% of\ntheir Maximum Life as Physical Damage\n";
        Assert.Equal([("Life", 10)], Mods(PobVest + "Implicits: 0\n{disabled}" + kill + "+10 to maximum Life"));
        var sentence = Read(PobVest + "Implicits: 1\n" + kill + "+10 to maximum Life");
        Assert.Empty(sentence.Problems);
        Assert.Equal([("Explode", true), ("Life", false)], sentence.Code!.Mods.Select(m => (m.Id, m.Implicit)));
        // Path of Building counts and marks two effects of one modifier apart.
        var read = Read(PobVest + "Implicits: 2\n20% increased Armour\n5% reduced Movement Speed\n+10 to maximum Life");
        Assert.Empty(read.Problems);
        Assert.Equal([("Heavy", true), ("Life", false)], read.Code!.Mods.Select(m => (m.Id, m.Implicit)));
        Assert.Equal([20, 5], read.Code.Mods[0].Values);
        read = Read(PobVest + "Implicits: 0\n{fractured}20% increased Armour\n{fractured}5% reduced Movement Speed");
        Assert.True(Assert.Single(read.Code!.Mods).Fractured);
        Assert.Equal([("Heavy", 30)], Mods(PobVest + "Variant: A\nVariant: B\nSelected Variant: 2\nImplicits: 0\n{variant:1}20% increased Armour\n{variant:1}5% reduced Movement Speed\n"
            + "{variant:2}30% increased Armour\n{variant:2}6% reduced Movement Speed"));
    }

    [Fact]
    public void The_same_variant_chosen_twice_gives_its_line_twice() =>
        Assert.Equal([("Life", 20), ("Life", 20)], Mods(PobVest + "Variant: A\nVariant: B\nSelected Variant: 2\nHas Alt Variant: true\nSelected Alt Variant: 2\n"
            + "Allow Duplicate Variants: true\nImplicits: 0\n{variant:1}+10 to maximum Life\n{variant:2}+20 to maximum Life"));

    [Fact]
    public void Modifiers_the_text_words_are_not_added_again()
    {
        var read = Read("Rarity: Unique\nTimetwist\nTimeless Jewel\n--------\nItem Level: 84\n--------\n12% increased Skill Effect Duration\nConduit");
        Assert.Empty(read.Problems);
        Assert.Equal([("Duration", 12), ("Conduit", 1)], read.Code!.Mods.Select(m => (m.Id, m.Values[0])));
    }

    [Fact]
    public void A_unique_s_own_modifier_is_found_on_both_sides_of_0()
    {
        foreach (string line in new[] { "12% reduced", "3% reduced", "1% increased" })
        {
            var read = Read($"Rarity: Unique\nTimetwist\nTimeless Jewel\n--------\nItem Level: 84\n--------\n{line} Skill Effect Duration\nConduit");
            Assert.Empty(read.Problems);
            Assert.Equal(("Duration", (line.Contains("reduced") ? -1 : 1) * int.Parse(line[..line.IndexOf('%')])), (read.Code!.Mods[0].Id, read.Code.Mods[0].Values[0]));
        }
    }

    [Fact]
    public void A_range_of_Path_of_Building_s_past_0_says_the_opposite()
    {
        foreach (var (roll, value) in new[] { ("0", 10), ("0.2", 6), ("0.5", 0), ("0.8", -6), ("1", -10) })
        {
            var read = Read($"Rarity: Unique\nTimetwist\nTimeless Jewel\nImplicits: 0\n{{range:{roll}}}(-10-10)% reduced Skill Effect Duration\nConduit");
            Assert.Empty(read.Problems);
            Assert.Equal(("Duration", value), (read.Code!.Mods[0].Id, read.Code.Mods[0].Values[0]));
        }
    }

    [Fact]
    public void An_item_s_own_modifier_is_read_with_its_lines_in_any_order_or_in_part()
    {
        const string treads = "Rarity: Rare\nDoom\nDual Treads\nItem Level: 84\n";
        var read = Read(treads + "Implicits: 2\n5% reduced Movement Speed\n20% increased Armour\n+10 to maximum Life");
        Assert.Empty(read.Problems);
        Assert.Equal([("OwnHeavy", true), ("Life", false)], read.Code!.Mods.Select(m => (m.Id, m.Implicit)));
        Assert.Equal([20, 5], read.Code.Mods[0].Values);
        read = Read(treads + "Implicits: 1\n20% increased Armour\n+10 to maximum Life");
        Assert.Equal("OwnHeavy", read.Code!.Mods[0].Id);
        Assert.Equal(20, read.Code.Mods[0].Values[0]);
        Assert.Contains("only this line", Assert.Single(read.Problems).Problem);
    }

    [Fact]
    public void A_map_keeps_its_modifiers_under_its_monster_level()
    {
        var read = Read("Rarity: Rare\nDoom\nStrand Map\n--------\nMap Tier: 14\n--------\nItem Level: 84\n--------\nMonster Level: 83\n--------\n+10 to maximum Life\n+20 to maximum Mana");
        Assert.Equal("Metadata/Items/Maps/MapWorldsStrand", read.Code!.BaseId);
        Assert.Equal(["Life", "Mana"], read.Code.Mods.Select(m => m.Id));
        Assert.Equal("Map Tier: 14", Assert.Single(read.Problems).Line);
    }

    [Fact]
    public void The_lines_under_one_heading_of_the_advanced_copy_are_one_modifier()
    {
        const string text = "Rarity: Rare\nDoom\nSilken Vest\n--------\nItem Level: 84\n--------\n{ Prefix Modifier \"Heavy\" }\n20(10-50)% increased Armour\n5(1-9)% reduced Movement Speed\n{ Prefix Modifier \"Blue\" }\n+40(35-45) to maximum Mana";
        Assert.Equal(["20% increased Armour / 5% reduced Movement Speed", "+40 to maximum Mana"], CopiedItemReader.Parse(text, new Catalog(), out _)!.Mods);
        Assert.Equal([("Heavy", 20), ("Mana", 40)], Mods(text));
    }

    [Fact]
    public void Alternatives_and_lines_past_what_an_item_can_have_are_not_read()
    {
        string text = PobVest + "Variant: A\nSelected Variant: 1\nAllow Duplicate Variants: true\n" + string.Concat(Enumerable.Repeat("Selected Alt Variant: 1\n", 500))
            + "Implicits: 0\n" + string.Concat(Enumerable.Repeat("{variant:1}+10 to maximum Life\n", 500));
        Assert.Equal(6, ModTextLines.Of(PobVest + "Variant: A\nSelected Variant: 1\nAllow Duplicate Variants: true\n" + string.Concat(Enumerable.Repeat("Selected Alt Variant: 1\n", 9)) + "Implicits: 0\n{variant:1}+10 to maximum Life").Count);
        Assert.Equal(CopiedItemReader.MaxLines + 1, CopiedItemReader.Parse(text, new Catalog(), out _)!.Mods.Count);
    }

    [Fact]
    public void Enchantments_Path_of_Building_marks_crafted_only_are_enchantments()
    {
        var read = Read(PobVest + "Implicits: 2\n{crafted}+5 to maximum Life\n+6 to maximum Life\n{crafted}+7 to maximum Life");
        Assert.Equal([(5, true, false), (6, false, true), (7, false, false)], read.Code!.Mods.Select(m => (m.Values[0], m.Enchant, m.Implicit)));
    }

    [Fact]
    public void What_a_catalyst_adds_to_an_advanced_copy_is_reported()
    {
        const string text = "Rarity: Rare\nDoom\nTwo-Stone Ring\n--------\nQuality (Life and Mana Modifiers): +20% (augmented)\n--------\nItem Level: 84\n--------\n"
            + "{ Implicit Modifier — Life }\n+14(12-16) to maximum Life (implicit)\n--------\n{ Prefix Modifier \"Blue\" (Tier: 4) — Mana  — 20% Increased }\n+40(35-45) to maximum Mana";
        var read = Read(text);
        Assert.Equal(40, read.Code!.Mods.Single(m => m.Id == "Mana").Values[0]);
        var problem = Assert.Single(read.Problems);
        Assert.Equal("+40 to maximum Mana", problem.Line);
        Assert.Contains("20%", problem.Problem);
        Assert.Empty(Read(text + " — Unscalable Value").Problems);
    }

    [Fact]
    public void Names_without_their_marks_and_bases_that_cannot_be_told_apart()
    {
        Assert.Equal("staff", Read("Rarity: Rare\nDoom\nMaelstrom Staff\nItem Level: 84\nImplicits: 0\n+10 to maximum Life").Code!.BaseId);
        Assert.Equal("staff", Read("Rarity: Magic\nHale Maelstrom Staff of the Fox\nItem Level: 84\nImplicits: 0\n+10 to maximum Life").Code!.BaseId);
        Assert.Equal("Mjölner", Read("Rarity: Unique\nMjolner\nTimeless Jewel\nItem Level: 84").Code!.Unique);
        Assert.Equal("Kitava's Hunger", Read("Rarity: Unique\nUtula’s Hunger\nTimeless Jewel\nItem Level: 84").Code!.Unique);
        Assert.Contains("Several bases", Assert.Single(Read("Rarity: Rare\nDoom\nTwo-Stone Ring (Armour/Evasion)\nItem Level: 84\nImplicits: 0\n+10 to maximum Life").Problems).Problem);
    }

    [Fact]
    public void A_plain_quiver_s_help_is_no_modifier() =>
        Assert.Empty(ModTextLines.Of("Rarity: Normal\nQuiver\n--------\nItem Level: 84\n--------\nCan only be equipped if you are wielding a Bow."));

    [Fact]
    public void A_text_with_very_many_variants_is_read_the_same_without_the_others()
    {
        string text = PobVest + string.Concat(Enumerable.Range(1, 900).Select(i => $"Variant: V{i}\n")) + "Selected Variant: 700\nHas Alt Variant: true\nSelected Alt Variant: 3\nImplicits: 2\n"
            + "{variant:1}+1 to maximum Mana\n{variant:700}+2 to maximum Mana\n+3 to maximum Mana\n"
            + string.Concat(Enumerable.Range(1, 900).Select(i => $"{{variant:{i}}}+{i} to maximum Life\n"));
        string reduced = PobSelection.Reduce(text);
        Assert.True(text.Length > FoulbornProtocol.MaxItemTextLength && reduced.Length < FoulbornProtocol.MaxItemTextLength, $"{text.Length} -> {reduced.Length}");
        Assert.Equal(ModTextLines.Of(text), ModTextLines.Of(reduced));
        Assert.Equal(["{implicit}+2 to maximum Mana", "+3 to maximum Mana", "+3 to maximum Life", "+700 to maximum Life"], ModTextLines.Of(reduced));
        Assert.Equal(Vest, PobSelection.Reduce(Vest));
    }

    sealed class Host(Catalog catalog) : IFoulbornHost
    {
        public IFoulbornCatalog? CatalogFor(string connectionId, out string? error) { error = null; return catalog; }
        public Task<FbBuildOutcome> BuildAsync(string connectionId, FoulbornPlan plan, bool deliver, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FbBuildOutcome> SimpleAsync(string connectionId, FoulbornItemCode code, CancellationToken cancellationToken) => throw new NotSupportedException();
        public FoulbornItemCode? Held(string connectionId, out uint itemId, out string? error) => throw new NotSupportedException();
    }

    [Fact]
    public void The_server_refuses_what_it_should_not_read()
    {
        var catalog = new Catalog();
        FoulbornServer Server(bool free) => new(new ClientBridgeHost(new FoulbornImportTests.NullSink()), new Host(catalog), FoulbornImportTests.GmAccess, free);
        Assert.NotNull(Server(true).ItemText("c1", new FbItemTextRequest(1, Vest)).Code);
        Assert.Null(Server(false).ItemText("c1", new FbItemTextRequest(1, Vest)).Code);
        Assert.Contains("longer", Server(true).ItemText("c1", new FbItemTextRequest(1, Vest + new string(' ', FoulbornProtocol.MaxItemTextLength))).Error);
        Assert.Contains("no copied item", Server(true).ItemText("c1", new FbItemTextRequest(1, "hello")).Error);
        // While one is read, a second of the same player is refused; another player's is not, nor the next one.
        var server = Server(true);
        FbItemTextResponse? same = null, other = null;
        catalog.OnUniques = () =>
        {
            catalog.OnUniques = null;
            same = server.ItemText("c1", new FbItemTextRequest(2, Vest));
            other = server.ItemText("c2", new FbItemTextRequest(3, Vest));
        };
        Assert.NotNull(server.ItemText("c1", new FbItemTextRequest(1, "Rarity: Unique\nTimetwist\nTimeless Jewel\n--------\nItem Level: 84")).Code);
        Assert.Contains("still being read", same!.Error);
        Assert.NotNull(other!.Code);
        Assert.NotNull(server.ItemText("c1", new FbItemTextRequest(4, Vest)).Code);
    }

    [Fact]
    public void Names_with_a_kind_a_colon_or_a_state_after_them_are_found()
    {
        const string pob = "Rarity: Rare\nDoom\nTwo-Stone Ring ({0})\nItem Level: 84\nImplicits: 0\n";
        Assert.Equal("ring1", Read(pob.Replace("{0}", "Lightning/Cold")).Code!.BaseId);
        Assert.Equal("ring2", Read(pob.Replace("{0}", "Mana/Life")).Code!.BaseId);
        Assert.Equal("contract", Read("Rarity: Normal\nContract: Bunker\n--------\nItem Level: 80").Code!.BaseId);
        Assert.Equal("Contract: The Twins", Read("Rarity: Unique\nContract: The Twins\nTimeless Jewel\n--------\nItem Level: 80").Code!.Unique);
        var read = Read("Rarity: Rare\nSilken Vest\nShaper Item\n--------\nItem Level: 80");
        Assert.Equal(("vest", "shaper"), (read.Code!.BaseId, Assert.Single(read.Code.States)));
        Assert.True(Read(PobVest + "Implicits: 0\n{vestigial}+10 to maximum Life").Code!.Vestigial);
    }

    [Fact]
    public void The_advanced_copy_of_names_Crucible_passives_and_enhancements_is_read()
    {
        var read = Read("Rarity: Unique\nVanity\nTimeless Jewel\n--------\nItem Level: 84\n--------\n{ Unique Modifier }\n"
            + "4567(100-8000) in the name of Doryani(Xibaqua-Doryani)\n(50% of what is recovered\nis shown here)");
        Assert.Empty(read.Problems);
        Assert.Equal([4567, 2], read.Code!.Mods[0].Values);
        read = Read("Rarity: Rare\nDoom\nSilken Vest\n--------\nItem Level: 84\n--------\n{ Prefix Modifier \"Blue\" }\n+40(35-45) to maximum Mana\n--------\n"
            + "{ Allocated Crucible Passive Skill (Tier: 1) }\n+7 to maximum Life\n--------\n{ Enhancement }\n+9 to maximum Life");
        Assert.Empty(read.Problems);
        Assert.Equal([("Mana", false, false), ("NodeLife", false, true), ("Life", true, false)], read.Code!.Mods.Select(m => (m.Id, m.Enchant, m.Scourge)));
    }

    [Fact]
    public void What_Path_of_Building_leaves_out_of_the_values_is_said()
    {
        var read = Read(PobVest + "Catalyst: Fertile\nCatalystQuality: 12\nImplicits: 0\n{tags:life}+10 to maximum Life\n{corruptedRange:1.2}+20 to maximum Mana\n{corruptedRange:1}+30 to maximum Mana");
        Assert.Equal(3, read.Code!.Mods.Count);
        Assert.Equal(["Catalyst: Fertile 12%", "+20 to maximum Mana"], read.Problems.Select(p => p.Line).Order(StringComparer.Ordinal).Reverse());
    }

    [Fact]
    public void Suggestions_are_looked_for_on_the_first_lines_only()
    {
        var read = Read(PobVest + "Implicits: 0\n" + string.Concat(Enumerable.Repeat("+10 to maximun Lifes\n", 50)));
        Assert.Equal((50, 10), (read.Problems.Count, read.Problems.Count(p => p.Suggestions.Count > 0)));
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
