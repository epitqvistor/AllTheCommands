using DualMod.AllTheCommands.Server.Foulborn;
using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Server.Tests;

/// <summary>Crucible modifiers: five slots, the rules with Free off and on, their place on the item and in an item code.</summary>
public sealed class CrucibleRulesTests
{
    static FbModInfo Node(string id, string node, int level, int[] columns, string stat = "life", int value = 10) =>
        new(id, "", 31, level, [], [7], [new FbStatRange(stat, value, value)], [id], "Crucible", 0, new FbCrucible(node, columns));

    static readonly FbModInfo Life1 = Node("Life1", "Life", 1, [0]), Life2 = Node("Life2", "Life", 50, [0, 1]), Life3 = Node("Life3", "Life", 80, [0, 1]);
    static readonly FbModInfo Mana = Node("Mana", "Mana", 1, [0]), Crit = Node("Crit", "Crit", 1, [2, 3]);
    static readonly FbModInfo Defence = Node("Defence", "Defence", 65, [2, 3], "heist_enchantment_defence_mod_effect_+%", 15);
    static readonly FbModInfo Implicits = Node("Implicits", "Implicits", 65, [4], "local_implicit_stat_magnitude_+%", 50);
    static readonly FbModInfo Scourge = new("HellscapeUp", "", 24, 1, [], [9], [new FbStatRange("x", 1, 5)], ["x"], "", 0);
    static readonly FbModInfo Affix = new("Pre", "", 1, 1, [], [7], [new FbStatRange("p", 1, 5)], ["p"], "", 0);

    static readonly Dictionary<string, FbModInfo> All = new[] { Life1, Life2, Life3, Mana, Crit, Defence, Implicits, Scourge, Affix }.ToDictionary(m => m.Id);

    static RuleContext Context(int itemLevel = 86, bool tree = true) => new([], [], [], _ => null, id => id == "Pre" ? Affix : null, 3, 3, false,
        Crucible: id => tree && All.GetValueOrDefault(id) is { Crucible: not null } m && m.Level <= itemLevel ? m : null);

    static FbModChoice At(int slot, FbModInfo mod, bool empowered = false) =>
        new(mod.Id, FoulbornRole.Crucible, [.. mod.Stats.Select(s => s.Max)], slot, Empowered: empowered);

    static FbSpec Spec(bool free, params FbModChoice[] mods) => new(FoulbornMode.Base, "", "shield", "rare", 86, 0, false, mods, Free: free);

    static (FoulbornPlan? Plan, string Errors) Check(RuleContext context, params FbModChoice[] mods)
    {
        var plan = FoulbornRules.Check(Spec(false, mods), context, out var errors);
        return (plan, string.Join(" ", errors));
    }

    static (FoulbornPlan? Plan, string Errors) Free(params FbModChoice[] mods)
    {
        var plan = FoulbornRules.CheckFree(Spec(true, mods), Context(tree: false), All.GetValueOrDefault, out var errors);
        return (plan, string.Join(" ", errors));
    }

    [Fact]
    public void One_in_each_slot_goes_to_the_scourge_list_by_slot()
    {
        var (plan, errors) = Check(Context(), At(4, Implicits), At(0, Life3), At(3, Crit), At(2, Defence));
        Assert.Equal("", errors);
        Assert.Equal(["Life3", "Defence", "Crit", "Implicits"], plan!.Scourges.Select(m => m.Mod.Id));
        Assert.Empty(plan.Explicits);
        Assert.Empty(plan.Implicits);
    }

    [Fact]
    public void It_takes_no_affix_slot_and_clashes_with_no_family()
    {
        var (plan, errors) = Check(Context(), At(0, Life3), new FbModChoice("Pre", FoulbornRole.Affix, [3]));
        Assert.Equal("", errors);
        Assert.Equal(["Pre"], plan!.Explicits.Select(m => m.Mod.Id));
    }

    [Fact]
    public void The_rules_refuse_another_column_item_level_tier_or_place()
    {
        Assert.Contains("cannot be in Crucible slot 5", Check(Context(), At(4, Life3)).Errors);
        Assert.Contains("not a Crucible modifier this item can have", Check(Context(itemLevel: 60), At(0, Life3)).Errors);
        Assert.Contains("not a Crucible modifier this item can have", Check(Context(tree: false), At(0, Life3)).Errors);
        Assert.Contains("filled twice", Check(Context(), At(0, Life3), At(0, Mana)).Errors);
        Assert.Contains("a Crucible slot is 1 to 5", Check(Context(), At(5, Life3)).Errors);
        Assert.Contains("a Crucible slot is 1 to 5", Check(Context(), At(-1, Life3)).Errors);
        // Another tier of a node already on the item.
        Assert.Contains("in two Crucible slots", Check(Context(), At(0, Life2), At(1, Life3)).Errors);
        Assert.Contains("empowered", Check(Context(), At(0, Life3, empowered: true)).Errors);
        Assert.Contains("fractured", Check(Context(), At(0, Life3) with { Fractured = true }).Errors);
        Assert.Contains("is outside", Check(Context(), At(0, Life3) with { Values = [11] }).Errors);
    }

    [Fact]
    public void Free_takes_any_column_item_and_tier_twice_but_one_a_slot_at_its_own_values()
    {
        var (plan, errors) = Free(At(4, Life1), At(0, Life3), At(1, Life3));
        Assert.Equal("", errors);
        Assert.Equal(["Life3", "Life3", "Life1"], plan!.Scourges.Select(m => m.Mod.Id));
        Assert.Contains("filled twice", Free(At(0, Life3), At(0, Mana)).Errors);
        Assert.Contains("a Crucible slot is 1 to 5", Free(At(5, Life3)).Errors);
        Assert.Contains("keeps its own values", Free(At(0, Life3) with { Values = [11] }).Errors);
        Assert.Contains("is not a Crucible modifier", Free(new FbModChoice("Pre", FoulbornRole.Crucible, [3], 0)).Errors);
        Assert.Contains("empowered", Free(At(0, Life3, empowered: true)).Errors);
        Assert.Contains("fractured", Free(At(0, Life3) with { Fractured = true }).Errors);
    }

    [Fact]
    public void Free_lets_a_magnitude_through_and_counts_it_towards_the_limit()
    {
        Assert.Equal("", Free(At(2, Defence)).Errors);
        Assert.Equal("", Free(At(0, Implicits), At(1, Implicits)).Errors);
        Assert.Contains("at most", Free(At(0, Implicits), At(1, Implicits), At(2, Defence)).Errors);
        // The same modifier anywhere else stays refused.
        Assert.Contains("free mode does not take", Free(new FbModChoice("Defence", FoulbornRole.FreeExplicit, [15])).Errors);
    }

    [Fact]
    public void A_slot_lists_its_column_at_the_best_tier_without_the_other_slots_nodes()
    {
        var pool = new[] { Life1, Life2, Life3, Mana, Crit };
        Assert.Equal(["Life3", "Mana"], CrucibleNodes.ForSlot(pool, 0, new HashSet<string>()).Select(m => m.Id));
        Assert.Equal(["Life3"], CrucibleNodes.ForSlot(pool, 1, new HashSet<string>()).Select(m => m.Id));
        // Any tier in another slot takes the whole node off the list.
        Assert.Equal(["Mana"], CrucibleNodes.ForSlot(pool, 0, new HashSet<string> { "Life2" }).Select(m => m.Id));
        Assert.Empty(CrucibleNodes.ForSlot(pool, 4, new HashSet<string>()));
    }

    [Fact]
    public void A_code_brings_the_modifiers_back_to_slots_of_their_columns()
    {
        var code = new FoulbornItemCode(null, "shield", "rare", 86, 0, false, false, null, [], null,
            [.. new[] { Life3, Defence, Crit, Scourge }.Select(m => new FoulbornItemCode.Mod(m.Id, false, [m.Stats[0].Max], false, Scourge: true))]);
        var read = FoulbornItemCode.Parse(code.Write(), out _)!;
        var mods = read.ToSpec(All.GetValueOrDefault).Mods;
        Assert.Equal([("Life3", 0), ("Defence", 2), ("Crit", 3)], mods.Where(m => m.Role == FoulbornRole.Crucible).Select(m => (m.Id, m.Slot)));
        Assert.Equal("HellscapeUp", Assert.Single(mods, m => m.Role == FoulbornRole.FreeScourge).Id);
        // Without the game data nothing changes.
        Assert.All(read.ToSpec().Mods, m => Assert.Equal((FoulbornRole.FreeScourge, -1), (m.Role, m.Slot)));
    }

    [Fact]
    public void A_code_keeps_what_finds_no_slot_as_scourge()
    {
        FoulbornItemCode.Mod Mod(FbModInfo m, int? value = null) => new(m.Id, false, [value ?? m.Stats[0].Max], false, Scourge: true);
        // Two of one column: the second goes to a free slot, as Free mode allows any column.
        Assert.Equal([0, 1], FoulbornItemCode.CrucibleSlots([Mod(Life1), Mod(Mana)], All.GetValueOrDefault));
        // Its own column comes before another's leftovers.
        Assert.Equal([1, 4, 0], FoulbornItemCode.CrucibleSlots([Mod(Life2), Mod(Implicits), Mod(Mana)], id => id == "Life2" ? Life2 with { Crucible = new("Life", [1]) } : All[id]));
        // A sixth, and one changed past its range by an older Free mode, stay what they were.
        Assert.Equal([0, 1, 2, 3, 4, -1], FoulbornItemCode.CrucibleSlots([.. Enumerable.Repeat(Mod(Mana), 6)], All.GetValueOrDefault));
        Assert.Equal([-1], FoulbornItemCode.CrucibleSlots([Mod(Mana, 999)], All.GetValueOrDefault));
        // An explicit is never one.
        Assert.Equal([-1], FoulbornItemCode.CrucibleSlots([Mod(Mana) with { Scourge = false }], All.GetValueOrDefault));
    }

    static FbTextMod Read(string line, IReadOnlySet<string>? fitting = null) => Assert.Single(ModTextMatcher.Match(ModTextLines.Of(line),
        new ModTextMatcher.Scope([], [], (m, v) => [$"{v[0]}% increased {m.Stats[0].Stat}"], true,
            Crucible: () => ([.. All.Values.Where(m => m.Crucible is not null).Select(m => m with { Lines = [$"{m.Stats[0].Max}% increased {m.Stats[0].Stat}"] })],
                fitting ?? new HashSet<string>()))));

    [Fact]
    public void A_line_marked_crucible_is_one_at_its_own_values()
    {
        var found = Read("{crucible}10% increased life", new HashSet<string> { "Crit" });
        Assert.All(found.Candidates, c => Assert.Equal(FoulbornPool.AnyCrucible, c.Pool));
        Assert.Equal("Crit", found.Candidates[0].Mod.Id);
        // A stat Free mode refuses elsewhere.
        Assert.Equal("Implicits", Assert.Single(Read("{crucible}50% increased local_implicit_stat_magnitude_+%").Candidates).Mod.Id);
        Assert.Empty(Read("{crucible}11% increased life").Candidates);
        Assert.Empty(Read("10% increased life").Candidates);
    }

    [Fact]
    public void The_shipped_stat_list_has_stats_only()
    {
        Assert.NotEmpty(CrucibleNodes.NamedStats);
        Assert.Contains("heist_enchantment_defence_mod_effect_+%", CrucibleNodes.NamedStats);
        Assert.DoesNotContain("local_weapon_passive_tree_granted_passive_hash", CrucibleNodes.NamedStats);
        Assert.All(CrucibleNodes.NamedStats, s => Assert.DoesNotContain(' ', s));
        Assert.Equal(["a", "b"], CrucibleNodes.Parse("# note\r\na\r\n\r\nb\n").Order());
    }
}
