using DualMod.AllTheCommands.Client.Foulborn;
using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Client.Tests;

public sealed class FoulbornFreeDraftTests
{
    static FbModInfo Mod(string id, int generation, int family, int min = 10, int max = 20) =>
        new(id, id, generation, 1, [], [family], [new FbStatRange(id + "_stat", min, max)], [id], "test", 0);

    static readonly FbUniqueInfo UniqueInfo = new("Test Unique", "base", "Base", "Ring", "Rings", 0);
    static readonly FbBaseInfo BaseInfo = new("base", "Base", "Ring", "Rings", 1, 1, 1, false, []);

    static FoulbornDraft FreeRare()
    {
        var draft = new FoulbornDraft { Free = true };
        draft.StartBase(new FbBaseDetailResponse(1, BaseInfo, [Mod("Impl", 3, 1)], 3, 3, null), new Random(1), 86);
        draft.Rarity = "magic";
        return draft;
    }

    [Fact]
    public void Free_mode_survives_a_new_item_and_adds_anything_from_the_all_mods_pools()
    {
        var draft = FreeRare();
        Assert.True(draft.Free);
        for (int i = 0; i < 6; i++)
            Assert.Null(draft.CanAdd(Mod("Pre" + i, 1, 10), FoulbornPool.AnyExplicit, null));
        for (int i = 0; i < 6; i++) draft.Add(Mod("Pre" + i, 1, 10), FoulbornPool.AnyExplicit, null, new Random(1));
        for (int i = 0; i < 4; i++) draft.Add(Mod("Imp" + i, 2, 99), FoulbornPool.AnyImplicit, null, new Random(1));
        Assert.Equal(6, draft.Mods.Count(m => m.Role == FoulbornRole.FreeExplicit));
        Assert.Equal(4 + 1, draft.Mods.Count(m => m.IsImplicit));
    }

    [Theory]
    [InlineData(FoulbornPool.Corrupted, FoulbornRole.CorruptedImplicit)]
    [InlineData(FoulbornPool.Eldritch, FoulbornRole.EldritchImplicit)]
    public void Free_mode_keeps_corruption_and_eldritch_choices_added_implicits(string pool, string role)
    {
        var draft = FreeRare();
        var mod = draft.Add(Mod("Extra", 3, 50), pool, null, new Random(1));
        Assert.Equal(role, mod.Role);
        Assert.True(mod.IsImplicit);
        Assert.True(mod.Added);
        Assert.Equal(role, draft.ToSpec().Mods.Single(m => m.Id == "Extra").Role);
    }

    [Fact]
    public void Free_mode_removes_the_items_own_implicit_and_takes_values_past_the_range()
    {
        var draft = FreeRare();
        var own = draft.Mods.Single(m => m.Role == FoulbornRole.OwnImplicit);
        Assert.True(draft.Remove(own, new Random(1)));
        var added = draft.Add(Mod("FireRes", 2, 5, 6, 11), FoulbornPool.AnyExplicit, null, new Random(1));
        Assert.Equal([25244], draft.ParseValues(added, "25244", out var error)!);
        Assert.Null(error);
        Assert.Equal([11], draft.RollWithin(added, FoulbornDraft.RollKind.Max, new Random(1)));
    }

    [Fact]
    public void The_mirrored_state_is_switched_without_touching_the_others()
    {
        var draft = FreeRare();
        draft.States.AddRange(["Mirrored", "shaper"]);
        Assert.True(draft.Mirrored);
        draft.Mirrored = false;
        Assert.False(draft.Mirrored);
        Assert.Equal(["shaper"], draft.ToSpec().States!);
        draft.Mirrored = true;
        draft.Mirrored = true;
        Assert.Equal(["shaper", "mirrored"], draft.ToSpec().States!);
        Assert.Equal(["shaper", "mirrored"], draft.ToCode().States);
    }

    [Fact]
    public void A_harvest_enchantment_keeps_its_own_values()
    {
        var draft = FreeRare();
        var info = Mod("HarvestAlternateArmourQualityIncreasedLife", 3, 5) with { Stats = [new("local_maximum_life_per_2%_quality", 1, 1)] };
        var added = draft.Add(info, FoulbornPool.AnyEnchant, null, new Random(1));
        Assert.Equal([1], draft.ParseValues(added, "1", out _)!);
        Assert.Null(draft.ParseValues(added, "2", out var error));
        Assert.Contains("outside 1 to 1", error);
    }

    [Fact]
    public void Spec_and_preset_carry_free_vestigial_and_forced_foulborn()
    {
        var draft = FreeRare();
        draft.Vestigial = true;
        draft.ForceFoulborn = true;
        draft.Add(Mod("Pre", 1, 10), FoulbornPool.AnyExplicit, null, new Random(1));
        var spec = draft.ToSpec();
        Assert.True(spec.Free);
        Assert.True(spec.Vestigial);
        Assert.True(spec.Foulborn);
        Assert.True(draft.WillBeFoulborn);

        var copy = new FoulbornDraft();
        copy.Load(draft.ToPreset("p"));
        Assert.True(copy.Free);
        Assert.True(copy.Vestigial);
        Assert.True(copy.ForceFoulborn);
        Assert.Equal(spec.Mods.Count, copy.ToSpec().Mods.Count);
    }

    [Fact]
    public void Without_free_mode_the_flags_are_not_sent()
    {
        var draft = new FoulbornDraft();
        draft.StartBase(new FbBaseDetailResponse(1, BaseInfo, [Mod("Impl", 3, 1)], 3, 3, null), new Random(1), 86);
        draft.Vestigial = true;
        draft.ForceFoulborn = true;
        var spec = draft.ToSpec();
        Assert.False(spec.Free);
        Assert.False(spec.Vestigial);
        Assert.Null(spec.Foulborn);
    }

    [Fact]
    public void A_foulborn_modifier_goes_on_a_unique_without_a_foulborn_version()
    {
        var draft = new FoulbornDraft { Free = true };
        draft.StartUnique(new FbUniqueDetailResponse(1, UniqueInfo, BaseInfo, 80, [], [Mod("Orig0", 3, 2)], [], null), new Random(1));
        var mutation = Mod("MutatedUniqueRing9", 3, 4);
        Assert.Null(draft.CanAdd(mutation, FoulbornPool.AnyExplicit, null));
        draft.Add(mutation, FoulbornPool.AnyExplicit, null, new Random(1));
        Assert.True(draft.WillBeFoulborn);
    }
}
