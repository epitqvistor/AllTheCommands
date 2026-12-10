using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Server.Tests;

public sealed class RollChoicesTests
{
    [Fact]
    public void PoolOf_finds_the_pool_holding_the_mod() =>
        Assert.Equal(["a", "b"], RollChoices.PoolOf("b", [["x"], ["a", "b"]]));

    [Fact]
    public void PoolOf_is_null_for_a_fixed_mod() => Assert.Null(RollChoices.PoolOf("z", [["a"]]));

    [Fact]
    public void Notable_ids_round_trip_and_mod_ids_are_not_notables()
    {
        Assert.Equal(40813, RollChoices.NotableOf(RollChoices.NotableId(40813)));
        Assert.Null(RollChoices.NotableOf("PuzzlePieceCleansingFireUnique__1"));
        Assert.Null(RollChoices.NotableOf("#x"));
    }

    [Fact]
    public void A_notable_is_chosen_in_place_of_the_rolled_mod()
    {
        Assert.Null(RollChoices.Validate(["mod"], ["#12"], [["#11", "#12"]]));
        Assert.Equal(["#12"], RollChoices.Effective(["mod"], ["#12"]));
        Assert.NotNull(RollChoices.Validate(["mod"], ["#13"], [["#11", "#12"]]));
    }

    [Theory]
    [InlineData(AllTheCommandsProtocol.KeystoneKind)]
    [InlineData(AllTheCommandsProtocol.ClusterThemeKind)]
    [InlineData(AllTheCommandsProtocol.ClusterNotableKind)]
    [InlineData(AllTheCommandsProtocol.ClusterAffixKind)]
    [InlineData(AllTheCommandsProtocol.UniqueJewelKind)]
    [InlineData(AllTheCommandsProtocol.RadiusJewelKind)]
    [InlineData(AllTheCommandsProtocol.TimelessKind)]
    [InlineData(AllTheCommandsProtocol.TimelessConquerorKind)]
    public void Jewel_lists_are_shown_whole(string kind) =>
        // The longest, the cluster notables, has about 300.
        Assert.True(AllTheCommandsProtocol.MaxValues(kind) >= 301);

    [Fact]
    public void Other_lists_are_cut() =>
        Assert.Equal(AllTheCommandsProtocol.MaxValuesPerRequest, AllTheCommandsProtocol.MaxValues("item"));

    [Fact]
    public void Null_or_same_choice_keeps_the_rolled_mod() =>
        Assert.Null(RollChoices.Validate(["a", "fixed"], [null, "fixed"], [["a", "b"], null]));

    [Fact]
    public void Choice_outside_its_rows_options_is_refused() =>
        Assert.NotNull(RollChoices.Validate(["a"], ["c"], [["a", "b"]]));

    [Fact]
    public void Changing_a_fixed_row_is_refused() =>
        Assert.NotNull(RollChoices.Validate(["fixed"], ["other"], [null]));

    [Fact]
    public void Same_affix_twice_is_refused() =>
        Assert.Contains("twice", RollChoices.Validate(["a", "b"], ["b", null], [["a", "b"], ["a", "b"]]));

    [Fact]
    public void Count_mismatch_is_refused() =>
        Assert.NotNull(RollChoices.Validate(["a", "b"], ["a"], [["a", "b"], ["a", "b"]]));

    [Fact]
    public void No_choices_is_valid() => Assert.Null(RollChoices.Validate(["a"], null, [["a", "b"]]));

    [Fact]
    public void A_mod_shared_by_variants_with_different_values_is_not_pinned()
    {
        // Thread of Hope: Small..Very Large share one mod with ring values 1-4; Massive has its own mod at 5.
        var fixedValues = RollChoices.FixedValues([("ring1", 1), ("ring1", 2), ("ring1", 3), ("ring1", 4), ("ring2", 5)]);
        Assert.False(fixedValues.ContainsKey("ring1"));
        Assert.Equal(5, fixedValues["ring2"]);
    }

    [Fact]
    public void Each_variant_of_a_shared_mod_is_its_own_option()
    {
        var ids = RollChoices.VariantIds([("ring1", 1), ("ring1", 2), ("ring1", 3), ("ring1", 4), ("ring2", 5)]);
        Assert.Equal(["ring1=1", "ring1=2", "ring1=3", "ring1=4", "ring2"], ids);
        Assert.Equal(2, RollChoices.ValueOf(ids[1]));
        Assert.Equal("ring1", RollChoices.ModOf(ids[1]));
        Assert.Null(RollChoices.ValueOf("ring2"));
        Assert.Equal("ring2", RollChoices.ModOf("ring2"));
        // Whichever of the two mods the jewel rolled, its row offers them all.
        Assert.Equal(ids, RollChoices.PoolOf("ring1", [ids]));
        Assert.Equal(ids, RollChoices.PoolOf("ring2", [ids]));
        Assert.Null(RollChoices.Validate(["ring2"], ["ring1=2"], [ids]));
    }

    [Fact]
    public void Variants_without_values_are_listed_by_mod() =>
        Assert.Equal(["life", "mana"], RollChoices.VariantIds([("life", null), ("mana", null), ("life", null)]));

    [Fact]
    public void A_variant_without_a_value_fixes_nothing() =>
        Assert.Empty(RollChoices.FixedValues([("life", null), ("mana", null)]));

    [Fact]
    public void Effective_mixes_chosen_and_rolled() =>
        Assert.Equal(["b", "x"], RollChoices.Effective(["a", "x"], ["b", null]));
}
