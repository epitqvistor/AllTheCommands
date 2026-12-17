using DualMod.AllTheCommands.Client.Foulborn;
using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Client.Tests;

/// <summary>The Crucible slots of the item being composed.</summary>
public sealed class CrucibleDraftTests
{
    static FbModInfo Node(string id, int level, params int[] columns) =>
        new(id, "", 31, level, [], [7], [new FbStatRange(id + "_stat", 10, 10)], [$"10% increased {id}"], "Crucible", 0, new FbCrucible(id, columns));

    static FbModInfo Affix(string id, int generation, int family) =>
        new(id, id, generation, 1, [], [family], [new FbStatRange(id, 10, 20)], [id], "", 0);

    static readonly FbModInfo Life = Node("Life", 1, 0), Crit = Node("Crit", 80, 2, 3), Gems = Node("Gems", 1, 4);

    static FbBaseDetailResponse Base(string classId, params string[] fits) =>
        new(1, new FbBaseInfo(classId, classId, classId, classId, 1, 2, 3, true, []), [Affix("Impl", 3, 1)], 3, 3, null, fits);

    static FoulbornDraft On(string classId, bool free = false)
    {
        var draft = new FoulbornDraft { Free = free };
        draft.StartBase(Base(classId), new Random(1), 86);
        return draft;
    }

    static string[] Slots(FoulbornDraft draft) => [.. draft.Crucible.Select(m => $"{m.Slot}:{m.Info.Id}")];

    [Theory]
    [InlineData("Shield", true)]
    [InlineData("Bow", true)]
    [InlineData("FishingRod", true)]
    [InlineData("Helmet", false)]
    [InlineData("Quiver", false)]
    public void The_view_is_for_weapons_shields_and_fishing_rods_and_always_in_free_mode(string classId, bool shown)
    {
        Assert.Equal(shown, On(classId).ShowsCrucible);
        Assert.True(On(classId, free: true).ShowsCrucible);
        Assert.False(new FoulbornDraft { Free = true }.ShowsCrucible);
    }

    [Fact]
    public void It_stays_after_free_mode_while_there_is_a_modifier_to_take_off()
    {
        var draft = On("Helmet", free: true);
        draft.SetCrucible(0, Life);
        draft.Free = false;
        Assert.True(draft.ShowsCrucible);
        Assert.True(draft.ClearCrucible(0));
        Assert.False(draft.ShowsCrucible);
        Assert.False(draft.ClearCrucible(0));
    }

    [Fact]
    public void A_slot_holds_one_and_the_spec_carries_it()
    {
        var draft = On("Shield");
        draft.SetCrucible(4, Gems);
        draft.SetCrucible(0, Crit);
        draft.SetCrucible(0, Life);
        Assert.Equal(["0:Life", "4:Gems"], Slots(draft));
        Assert.Equal([(FoulbornRole.Crucible, 0), (FoulbornRole.Crucible, 4)],
            draft.ToSpec().Mods.Where(m => m.Role == FoulbornRole.Crucible).Select(m => (m.Role, m.Slot)).Order());
    }

    [Fact]
    public void It_takes_no_affix_place_and_clashes_with_none()
    {
        var draft = On("Shield");
        draft.SetCrucible(0, Life);
        // The same family as Life.
        Assert.Null(draft.CanAdd(Affix("Pre", 1, 7), FoulbornPool.Affix, null));
        draft.Add(Affix("Pre", 1, 7), FoulbornPool.Affix, null, new Random(1));
        Assert.Equal((1, 0), (SlotCount.Of(draft).Prefixes.Used, SlotCount.Of(draft).Suffixes.Used));
        draft.ClearAdded(new Random(1));
        Assert.Equal(["0:Life"], Slots(draft));
        Assert.DoesNotContain(draft.Ordinary, m => m.Info.Id == "Pre");
        draft.Free = true;
        draft.ClearAdded(new Random(1));
        Assert.Equal(["0:Life"], Slots(draft));
    }

    [Fact]
    public void Another_item_keeps_what_fits_it_and_says_how_many_do_not()
    {
        var draft = On("Shield");
        draft.SetCrucible(0, Life);
        draft.SetCrucible(2, Crit);
        Assert.Equal(1, draft.StartBase(Base("Wand", "Crit"), new Random(1), 86));
        Assert.Equal(["2:Crit"], Slots(draft));
        // An answer of an older server names none.
        Assert.Equal(1, draft.StartBase(Base("Wand") with { CrucibleFits = null }, new Random(1), 86));
        Assert.Empty(draft.Crucible);

        var free = On("Shield", free: true);
        free.SetCrucible(0, Life);
        Assert.Equal(0, free.StartBase(Base("Helmet"), new Random(1), 86));
        Assert.Equal(["0:Life"], Slots(free));
    }

    [Fact]
    public void A_lower_item_level_empties_the_slots_that_need_more()
    {
        var draft = On("Shield");
        draft.SetCrucible(0, Life);
        draft.SetCrucible(2, Crit);
        draft.ItemLevel = 79;
        draft.Free = true;
        Assert.Equal(0, draft.DropCrucibleAboveLevel());
        draft.Free = false;
        Assert.Equal(1, draft.DropCrucibleAboveLevel());
        Assert.Equal(["0:Life"], Slots(draft));
    }

    [Fact]
    public void A_code_brings_them_back_to_their_slots()
    {
        var draft = On("Shield", free: true);
        // Put in out of order.
        draft.SetCrucible(4, Gems);
        draft.SetCrucible(0, Life);
        draft.Add(Affix("Pre", 1, 9), FoulbornPool.AnyExplicit, null, new Random(1));
        var code = FoulbornItemCode.Parse(draft.ToCode().Write(), out _)!;
        Assert.Equal(["Impl", "Pre", "Life", "Gems"], code.Mods.Select(m => m.Id));
        Assert.Equal([false, false, true, true], code.Mods.Select(m => m.Scourge));
        var again = On("Shield", free: true);
        again.ApplyCode(code, [Affix("Impl", 3, 1), Affix("Pre", 1, 9), Life, Gems]);
        Assert.Equal(["0:Life", "4:Gems"], Slots(again));
    }

    [Fact]
    public void Pasted_lines_take_free_slots_of_their_columns_first()
    {
        var draft = On("Shield", free: true);
        FbTextMod Line(FbModInfo m) => new(m.Id, [new FbTextCandidate(FoulbornPool.AnyCrucible, m, [10])], null, []);
        var (added, problems) = draft.AddText([Line(Crit), Line(Crit), Line(Life), Line(Life), Line(Gems), Line(Gems)], null, new Random(1));
        Assert.Equal(["0:Life", "1:Life", "2:Crit", "3:Crit", "4:Gems"], Slots(draft));
        Assert.Equal(5, added.Count);
        Assert.Contains("five Crucible slots", Assert.Single(problems).Problem);
    }

    [Fact]
    public void A_preset_keeps_them_and_one_from_before_still_loads()
    {
        string path = Path.Combine(Path.GetTempPath(), $"atc-crucible-{Guid.NewGuid():N}.json");
        try
        {
            var draft = On("Shield");
            draft.SetCrucible(3, Crit);
            new PresetStore(path).Save(draft.ToPreset("test"));
            string saved = File.ReadAllText(path);
            var loaded = new FoulbornDraft();
            loaded.Load(Assert.Single(new PresetStore(path).All));
            Assert.Equal(["3:Crit"], Slots(loaded));
            Assert.Equal([2, 3], loaded.CrucibleIn(3)!.Info.Crucible!.Columns);
            Assert.True(loaded.ShowsCrucible);

            // 2.9.0 knew no "Crucible" on a modifier.
            draft.ClearCrucible(3);
            new PresetStore(path).Save(draft.ToPreset("test"));
            string old = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(path), ",\\s*\"Crucible\":\\s*null", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            Assert.DoesNotContain("crucible", old, StringComparison.OrdinalIgnoreCase);
            File.WriteAllText(path, old);
            loaded.Load(Assert.Single(new PresetStore(path).All));
            Assert.Empty(loaded.Crucible);
            Assert.Single(loaded.Mods);
        }
        finally { File.Delete(path); }
    }
}
