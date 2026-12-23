using DualMod.AllTheCommands.Server.Foulborn;
using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Server.Tests;

/// <summary>Free mode: the server checks only that the item and every modifier exist and that each gets one value per stat.</summary>
public sealed class FoulbornFreeModeTests
{
    static FbModInfo Mod(string id, int generation, int family, params (string Stat, int Min, int Max)[] stats) =>
        new(id, id, generation, 1, [], [family], [.. stats.Select(s => new FbStatRange(s.Stat, s.Min, s.Max))], [id], "test", 0);

    static readonly FbModInfo Implicit = Mod("Impl", 3, 1, ("life", 10, 20));
    static readonly FbModInfo Prefix1 = Mod("Pre1", 1, 10, ("p1", 1, 5));
    static readonly FbModInfo Prefix1SameFamily = Mod("Pre1b", 1, 10, ("p1b", 1, 5));
    static readonly FbModInfo Suffix1 = Mod("Suf1", 2, 20, ("s1", 1, 5));
    static readonly FbModInfo Mutation = Mod("MutatedUniqueAmulet1", 3, 4, ("int", 5, 10));
    static readonly FbModInfo Hybrid = Mod("Hybrid", 1, 30, ("a", 1, 2), ("b", 3, 4));

    static readonly Dictionary<string, FbModInfo> All = new[] { Implicit, Prefix1, Prefix1SameFamily, Suffix1, Mutation, Hybrid }
        .ToDictionary(m => m.Id);

    static FbModInfo? Any(string id) => All.GetValueOrDefault(id);

    static RuleContext BaseContext() => new([Implicit], [], [], _ => null, _ => null, 3, 3, false);

    static FbSpec Free(string rarity, params FbModChoice[] mods) =>
        new(FoulbornMode.Base, "", "base", rarity, 86, 0, false, mods, Free: true);

    static FbModChoice Explicit(string id, params int[] values) => new(id, FoulbornRole.FreeExplicit, values);
    static FbModChoice ImplicitChoice(string id, params int[] values) => new(id, FoulbornRole.FreeImplicit, values);

    [Fact]
    public void Free_mode_allows_any_count_family_value_and_side()
    {
        // Six prefixes on a magic item, two of one family, the same modifier twice, values far past their range.
        var spec = Free("magic", Explicit("Pre1", 999), Explicit("Pre1b", -50), Explicit("Pre1", 1), Explicit("Hybrid", 7, 8),
            Explicit("Pre1", 2), Explicit("Pre1b", 3), Explicit("Suf1", 25244));
        var plan = FoulbornRules.CheckFree(spec, BaseContext(), Any, out var errors);
        Assert.Empty(errors);
        Assert.NotNull(plan);
        Assert.Equal(7, plan.Explicits.Count());
        Assert.Equal(25244, plan.Explicits.Last().Values[0]);
    }

    [Fact]
    public void Free_mode_puts_any_number_of_implicits_first_and_fractured_explicits_first()
    {
        var spec = Free("rare", ImplicitChoice("Pre1", 1), ImplicitChoice("Suf1", 2), ImplicitChoice("Hybrid", 1, 2), ImplicitChoice("Impl", 99),
            Explicit("Suf1", 1), new FbModChoice("Pre1", FoulbornRole.FreeExplicit, [5], Fractured: true));
        var plan = FoulbornRules.CheckFree(spec, BaseContext(), Any, out var errors);
        Assert.Empty(errors);
        Assert.Equal(["Pre1", "Suf1", "Hybrid", "Impl"], plan!.Implicits.Select(m => m.Mod.Id));
        Assert.Equal(["Pre1", "Suf1"], plan.Explicits.Select(m => m.Mod.Id));
        Assert.True(plan.Explicits.First().Fractured);
        Assert.Equal(1, plan.FracturedCount);
    }

    [Theory]
    [InlineData(FoulbornRole.CorruptedImplicit)]
    [InlineData(FoulbornRole.EldritchImplicit)]
    public void Free_mode_keeps_a_corruption_or_eldritch_choice_an_implicit(string role)
    {
        // A modifier taken from the Corruption or Eldritch pool keeps its role in free mode: it must land among the
        // implicits (not the explicits) and cannot be fractured.
        var spec = Free("rare", new FbModChoice("Impl", role, [15]), Explicit("Suf1", 1));
        var plan = FoulbornRules.CheckFree(spec, BaseContext(), Any, out var errors);
        Assert.Empty(errors);
        Assert.Equal(["Impl"], plan!.Implicits.Select(m => m.Mod.Id));
        Assert.Equal(["Suf1"], plan.Explicits.Select(m => m.Mod.Id));

        var fractured = Free("rare", new FbModChoice("Impl", role, [15], Fractured: true));
        Assert.Null(FoulbornRules.CheckFree(fractured, BaseContext(), Any, out var refused));
        Assert.Single(refused);
    }

    [Theory]
    [InlineData(int.MinValue)]
    [InlineData(-FoulbornProtocol.FreeValueLimit - 1)]
    [InlineData(FoulbornProtocol.FreeValueLimit + 1)]
    public void Free_mode_refuses_a_value_past_the_free_limit(int value)
    {
        Assert.Null(FoulbornRules.CheckFree(Free("rare", Explicit("Suf1", value)), BaseContext(), Any, out var errors));
        Assert.Single(errors);
        Assert.NotNull(FoulbornRules.CheckFree(Free("rare", Explicit("Suf1", FoulbornProtocol.FreeValueLimit),
            Explicit("Pre1", -FoulbornProtocol.FreeValueLimit)), BaseContext(), Any, out _));
    }

    static readonly FbModInfo Effect = Mod("Eff", 2, 40, ("local_explicit_mod_effect_+%", 10, 20));
    static readonly FbModInfo PrefixEffect = Mod("PEff", 1, 41, ("local_prefix_mod_effect_+%", 10, 20));

    static FbModInfo? AnyWithEffect(string id) => id == Effect.Id ? Effect : id == PrefixEffect.Id ? PrefixEffect : Any(id);

    // ItemModStats.Scale, the Gateway's increased-effect multiplication of one explicit value (clamped to int).
    static int Scale(int value, long percent) =>
        (int)Math.Clamp(Math.Floor((decimal)value * (100 + percent) / 100), int.MinValue, int.MaxValue);

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void One_stat_at_the_free_limit_raised_by_the_most_effect_on_every_stacked_item_fits_an_int(int sign)
    {
        // The Gateway raises every explicit by the item's effect stats (ItemModStats.Scale) and sums a stat over the
        // equipped items' modifiers in int (ItemModStats.Global, unchecked): the limits must keep the widest stack whole.
        int value = sign * FoulbornProtocol.FreeValueLimit;
        var full = Free("rare", [Explicit("Eff", FoulbornProtocol.MaxFreeEffectPercent),
            .. Enumerable.Repeat(Explicit("Suf1", value), FoulbornProtocol.MaxFreeSpecMods - 1)]);
        var plan = FoulbornRules.CheckFree(full, BaseContext(), AnyWithEffect, out var errors);
        Assert.Empty(errors);
        long percent = plan!.Explicits.Where(m => m.Mod == Effect).Sum(m => (long)m.Values[0]);
        int sum = 0;
        for (int item = 0; item < FoulbornProtocol.FreeStackedItems; item++)
            for (int m = 0; m < FoulbornProtocol.MaxFreeSpecMods; m++) // every modifier as wide as the widest, to spare
                checked { sum += Scale(value, percent); }
        Assert.Equal((long)value * 2 * FoulbornProtocol.MaxFreeSpecMods * FoulbornProtocol.FreeStackedItems, sum);
    }

    [Theory]
    [InlineData("local_item_quality_+")]
    [InlineData("local_implicit_modifier_magnitudes_doubled")]
    [InlineData("local_implicit_modifier_magnitudes_tripled")]
    [InlineData("local_implicit_stat_magnitude_+%")]
    [InlineData("local_enchant_stat_magnitude_+%")]
    [InlineData("heist_enchantment_defence_mod_effect_+%")]
    [InlineData("local_maximum_life_per_2%_quality")]
    [InlineData("local_attack_speed_+%_per_8%_quality")]
    public void Free_mode_refuses_stats_that_scale_other_values_or_the_quality(string stat)
    {
        var scaling = Mod("Scaling", 2, 50, (stat, 1, 2));
        var spec = Free("rare", Explicit("Scaling", 1));
        Assert.Null(FoulbornRules.CheckFree(spec, BaseContext(), id => id == scaling.Id ? scaling : Any(id), out var errors));
        Assert.Contains(errors, e => e.Contains(stat, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("local_explicit_mod_effect_+%")]
    [InlineData("base_maximum_life")]
    [InlineData("local_quality_does_not_increase_defences")]
    public void Ordinary_and_effect_stats_are_not_scaling_stats(string stat) =>
        Assert.False(FoulbornProtocol.IsScalingStat(stat));

    [Fact]
    public void Free_mode_caps_the_modifier_effect_stats_together()
    {
        var over = Free("rare", Explicit("Eff", 60), Explicit("PEff", -41));
        Assert.Null(FoulbornRules.CheckFree(over, BaseContext(), AnyWithEffect, out var errors));
        Assert.Contains(errors, e => e.Contains("Modifier effect", StringComparison.Ordinal));

        var fits = Free("rare", Explicit("Eff", 60), Explicit("PEff", -40));
        Assert.NotNull(FoulbornRules.CheckFree(fits, BaseContext(), AnyWithEffect, out errors));
        Assert.Empty(errors);
    }

    [Theory]
    [InlineData("")]
    [InlineData("prefix")]
    [InlineData(null)]
    public void Free_mode_refuses_an_unknown_role(string? role)
    {
        var spec = Free("rare", new FbModChoice("Suf1", role!, [1]), Explicit("Pre1", 1));
        Assert.Null(FoulbornRules.CheckFree(spec, BaseContext(), Any, out var errors));
        Assert.Single(errors);
        Assert.Contains("unknown role", errors[0]);
    }

    [Fact]
    public void Free_mode_still_needs_known_modifiers_and_one_value_per_stat()
    {
        var spec = Free("rare", Explicit("NoSuchMod", 1), Explicit("Hybrid", 1));
        Assert.Null(FoulbornRules.CheckFree(spec, BaseContext(), Any, out var errors));
        Assert.Equal(2, errors.Count);
    }

    [Fact]
    public void Free_mode_refuses_a_fractured_implicit_and_an_unknown_rarity()
    {
        var spec = Free("legendary", new FbModChoice("Impl", FoulbornRole.FreeImplicit, [10], Fractured: true));
        Assert.Null(FoulbornRules.CheckFree(spec, BaseContext(), Any, out var errors));
        Assert.Equal(2, errors.Count);
    }

    [Fact]
    public void Foulborn_follows_mutated_modifiers_unless_forced()
    {
        var withMutation = Free("rare", Explicit("MutatedUniqueAmulet1", 7));
        Assert.True(FoulbornRules.CheckFree(withMutation, BaseContext(), Any, out _)!.Foulborn);
        Assert.False(FoulbornRules.CheckFree(withMutation with { Foulborn = false }, BaseContext(), Any, out _)!.Foulborn);
        var plain = Free("unique", Explicit("Pre1", 3));
        Assert.False(FoulbornRules.CheckFree(plain, BaseContext(), Any, out _)!.Foulborn);
        Assert.True(FoulbornRules.CheckFree(plain with { Foulborn = true }, BaseContext(), Any, out _)!.Foulborn);
    }

    [Fact]
    public void Quality_up_to_255_in_free_mode_only()
    {
        var spec = Free("rare", Explicit("Pre1", 3)) with { Quality = 255 };
        Assert.NotNull(FoulbornRules.CheckFree(spec, BaseContext(), Any, out _));
        Assert.Null(FoulbornRules.CheckFree(spec with { Quality = 256 }, BaseContext(), Any, out _));
        Assert.Null(FoulbornRules.Check(spec with { Free = false, Mods = [new FbModChoice("Impl", FoulbornRole.OwnImplicit, [15], 0)] },
            BaseContext(), out _));
    }
}

public sealed class FoulbornFreeEnchantTests
{
    static FbModInfo Mod(string id, int generation) =>
        new(id, id, generation, 1, [], [1], [new FbStatRange(id + "_s", 1, 5)], [id], "test", 0);

    static readonly FbModInfo HarvestLife = new("HarvestAlternateArmourQualityIncreasedLife", "", 3, 1, [], [1],
        [new("local_quality_does_not_increase_defences", 1, 1), new("local_maximum_life_per_2%_quality", 1, 1)], ["life per quality"], "test", 0);

    static IReadOnlyList<string> CheckHarvest(params FbModChoice[] mods)
    {
        var spec = new FbSpec(FoulbornMode.Base, "", "base", "rare", 86, 20, false, mods, Free: true);
        FoulbornRules.CheckFree(spec, new RuleContext([], [], [], _ => null, _ => null, 3, 3, true),
            id => id == HarvestLife.Id ? HarvestLife : null, out var errors);
        return errors;
    }

    [Fact]
    public void A_harvest_quality_enchantment_is_taken_at_its_own_values_once_and_only_as_an_enchantment()
    {
        var own = new FbModChoice(HarvestLife.Id, FoulbornRole.FreeEnchant, [1, 1]);
        Assert.Empty(CheckHarvest(own));
        Assert.Contains(CheckHarvest(own with { Values = [1, 2] }), e => e.Contains("own values", StringComparison.Ordinal));
        Assert.Contains(CheckHarvest(own, own), e => e.Contains("one Harvest", StringComparison.Ordinal));
        foreach (string role in new[] { FoulbornRole.FreeExplicit, FoulbornRole.FreeImplicit, FoulbornRole.FreeScourge })
            Assert.Contains(CheckHarvest(own with { Role = role }), e => e.Contains("scales other values", StringComparison.Ordinal));
    }

    [Fact]
    public void Only_harvests_own_quality_modifiers_are_harvest_enchantments()
    {
        Assert.True(FoulbornProtocol.IsHarvestEnchant(HarvestLife));
        Assert.False(FoulbornProtocol.IsHarvestEnchant(HarvestLife with { Id = "SomeUniquePerQuality" }));
        Assert.False(FoulbornProtocol.IsHarvestEnchant(HarvestLife with { Stats = [new("local_enchant_stat_magnitude_+%", 1, 1)] }));
    }

    [Fact]
    public void Enchants_stay_out_of_implicits_and_explicits_and_cannot_fracture()
    {
        var all = new[] { Mod("Anoint", 3), Mod("Imp", 3), Mod("Pre", 1) }.ToDictionary(m => m.Id);
        var context = new RuleContext([], [], [], _ => null, _ => null, 3, 3, true);
        var spec = new FbSpec(FoulbornMode.Base, "", "base", "rare", 86, 0, false,
            [new("Anoint", FoulbornRole.FreeEnchant, [1]), new("Imp", FoulbornRole.FreeImplicit, [2]), new("Pre", FoulbornRole.FreeExplicit, [3])], Free: true);
        var plan = FoulbornRules.CheckFree(spec, context, id => all.GetValueOrDefault(id), out var errors);
        Assert.Empty(errors);
        Assert.Equal(["Anoint"], plan!.Enchants.Select(m => m.Mod.Id));
        Assert.Equal(["Imp"], plan.Implicits.Select(m => m.Mod.Id));
        Assert.Equal(["Pre"], plan.Explicits.Select(m => m.Mod.Id));

        var fractured = spec with { Mods = [new("Anoint", FoulbornRole.FreeEnchant, [1], -1, Fractured: true)] };
        Assert.Null(FoulbornRules.CheckFree(fractured, context, id => all.GetValueOrDefault(id), out _));
    }

    [Fact]
    public void An_item_code_becomes_a_free_spec_with_roles_by_section()
    {
        var code = FoulbornItemCode.Parse("""ATC:{"unique":"Choir of the Storm","foulborn":true,"corrupted":true,"mods":[{"id":"A","s":"e","v":[1]},{"id":"B","s":"i","v":[2]},{"id":"C","v":[3],"f":true}]}""", out _)!;
        var spec = code.ToSpec();
        Assert.True(spec.Free);
        Assert.Equal(FoulbornMode.Unique, spec.Mode);
        Assert.Equal("Choir of the Storm", spec.Unique);
        Assert.True(spec.Corrupted);
        Assert.True(spec.Foulborn);
        Assert.Equal([FoulbornRole.FreeEnchant, FoulbornRole.FreeImplicit, FoulbornRole.FreeExplicit], spec.Mods.Select(m => m.Role));
        Assert.True(spec.Mods[2].Fractured);
    }

    [Fact]
    public void Lines_picks_every_code_out_of_a_pasted_file()
    {
        string text = "# Marauder\r\n/set_level 100\r\n\r\n# Helmet\r\nATC:{\"unique\":\"Mindspiral\",\"mods\":[]}\r\n{\"base\":\"x\",\"mods\":[]}\r\n/gem Smite 20 0\r\n";
        Assert.Equal(2, FoulbornItemCode.Lines(text).Count);
    }
}

public sealed class FoulbornFreeScourgeTests
{
    static FbModInfo Mod(string id, int generation) =>
        new(id, id, generation, 1, [], [1], [new FbStatRange(id + "_s", -30, 40)], [id], "test", 0);

    static readonly Dictionary<string, FbModInfo> All = new[]
    {
        Mod("HellscapeUpsideIncreasedLife1__", 24), Mod("HellscapeDownsideReducedFireResistance0", 25), Mod("Imp", 3), Mod("Pre", 1),
    }.ToDictionary(m => m.Id);

    static readonly RuleContext Context = new([], [], [], _ => null, _ => null, 3, 3, true);

    static FbSpec Spec(params FbModChoice[] mods) => new(FoulbornMode.Base, "", "base", "rare", 86, 0, false, mods, Free: true);

    [Fact]
    public void Free_mode_puts_scourge_modifiers_in_their_own_list_in_order()
    {
        var spec = Spec(new("HellscapeDownsideReducedFireResistance0", FoulbornRole.FreeScourge, [-15]),
            new("Pre", FoulbornRole.FreeExplicit, [3]), new("HellscapeUpsideIncreasedLife1__", FoulbornRole.FreeScourge, [25]),
            new("Imp", FoulbornRole.FreeImplicit, [2]));
        var plan = FoulbornRules.CheckFree(spec, Context, id => All.GetValueOrDefault(id), out var errors);
        Assert.Empty(errors);
        Assert.Equal(["HellscapeDownsideReducedFireResistance0", "HellscapeUpsideIncreasedLife1__"], plan!.Scourges.Select(m => m.Mod.Id));
        Assert.Equal(["Pre"], plan.Explicits.Select(m => m.Mod.Id));
        Assert.Equal(["Imp"], plan.Implicits.Select(m => m.Mod.Id));
        Assert.Empty(plan.Enchants);
    }

    [Fact]
    public void A_scourge_modifier_cannot_be_fractured()
    {
        var spec = Spec(new FbModChoice("HellscapeUpsideIncreasedLife1__", FoulbornRole.FreeScourge, [25], -1, Fractured: true));
        Assert.Null(FoulbornRules.CheckFree(spec, Context, id => All.GetValueOrDefault(id), out var errors));
        Assert.Contains(errors, e => e.Contains("explicit", StringComparison.Ordinal));
    }

    [Fact]
    public void Rules_mode_refuses_the_scourge_role()
    {
        var spec = Spec(new FbModChoice("HellscapeUpsideIncreasedLife1__", FoulbornRole.FreeScourge, [25])) with { Free = false };
        Assert.Null(FoulbornRules.Check(spec, Context, out var errors));
        Assert.Contains(errors, e => e.Contains("unknown role", StringComparison.Ordinal));
    }

    [Fact]
    public void An_item_code_scourge_section_becomes_the_scourge_role()
    {
        var code = FoulbornItemCode.Parse("""ATC:{"base":"b","mods":[{"id":"A","s":"s","v":[1]},{"id":"B","v":[2]}]}""", out _)!;
        Assert.Equal([FoulbornRole.FreeScourge, FoulbornRole.FreeExplicit], code.ToSpec().Mods.Select(m => m.Role));
        Assert.False(FoulbornRole.IsExplicit(FoulbornRole.FreeScourge));
        Assert.False(FoulbornRole.IsImplicit(FoulbornRole.FreeScourge));
        Assert.True(FoulbornPool.IsAny(FoulbornPool.AnyScourge));
    }
}
