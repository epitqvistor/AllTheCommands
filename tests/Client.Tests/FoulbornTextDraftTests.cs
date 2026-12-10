using DualMod.AllTheCommands.Client.Foulborn;
using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Client.Tests;

public sealed class FoulbornTextDraftTests
{
    static FbModInfo Mod(string id, int family) => new(id, id, 1, 1, [], [family], [new FbStatRange(id, 10, 20)], [id], "test", 0);

    static FbTextMod Text(params FbTextCandidate[] candidates) => new("line", candidates, candidates.Length == 0 ? "No such modifier." : null, []);

    [Fact]
    public void Typed_modifiers_join_the_item_at_their_values_and_the_refused_ones_come_back()
    {
        var draft = new FoulbornDraft();
        draft.StartBase(new FbBaseDetailResponse(1, new FbBaseInfo("b", "B", "Ring", "Rings", 1, 1, 1, false, []), [], 3, 3, null), new Random(1), 86);
        var life = new FbTextCandidate(FoulbornPool.Affix, Mod("Life", 1), [17]);
        var corrupted = new FbTextCandidate(FoulbornPool.Corrupted, Mod("Vaal", 2), [12]);
        var other = new FbTextCandidate(FoulbornPool.Affix, Mod("Other", 3), [11]);

        var (added, problems) = draft.AddText([Text(life), Text(life), Text(corrupted), Text(), Text(corrupted, other)], null, new Random(1));

        Assert.Equal(["Life", "Other"], added.Select(m => m.Info.Id));
        Assert.Equal([17], added[0].Values);
        Assert.Equal(FoulbornRole.Affix, added[0].Role);
        Assert.Equal(["That modifier is already on the item.", "Corrupt the item first (Corrupted: yes).", "No such modifier."], problems.Select(p => p.Problem));
        Assert.Equal(2, draft.Mods.Count);
    }

    static FoulbornDraft Draft(params FbModInfo[] implicits)
    {
        var draft = new FoulbornDraft();
        draft.StartBase(new FbBaseDetailResponse(1, new FbBaseInfo("b", "B", "Ring", "Rings", 1, 1, 1, false, []), implicits, 3, 3, null), new Random(1), 86);
        return draft;
    }

    static FbTextCandidate Edit(FbModInfo info, int value) => new(FoulbornPool.Edit, info, [value]);

    [Fact]
    public void Editing_changes_the_values_or_puts_another_modifier_in_its_place()
    {
        var draft = Draft();
        FbModInfo life = Mod("Life", 1), better = new("Life2", "", 1, 1, [], [1], [new FbStatRange("Life2", 21, 30)], ["Life2"], "test", 0);
        var first = draft.Add(life, FoulbornPool.Affix, null, new Random(1));
        draft.Add(Mod("Other", 2), FoulbornPool.Affix, null, new Random(1));

        var (now, problem) = draft.EditText(first, Text(Edit(life, 18)), new Random(1));
        Assert.Same(first, now);
        Assert.Null(problem);
        Assert.Equal([18], first.Values);

        // Out of its range, but another tier of the same family has it: that one, in the same place.
        (now, _) = draft.EditText(first, Text(Edit(life, 25), new FbTextCandidate(FoulbornPool.Affix, better, [25])), new Random(1));
        Assert.Equal(["Life2", "Other"], draft.Mods.Select(m => m.Info.Id));
        Assert.Equal([25], now!.Values);

        // Nothing can be so: nothing changes.
        (now, problem) = draft.EditText(draft.Mods[0], Text(Edit(better, 99)) with { Problem = "No." }, new Random(1));
        Assert.Null(now);
        Assert.Contains("out of range", problem!.Problem);
        Assert.Equal([25], draft.Mods[0].Values);
        Assert.Equal(2, draft.Mods.Count);

        draft.Free = true;
        Assert.NotNull(draft.EditText(draft.Mods[0], Text(Edit(better, 99)), new Random(1)).Now);
        Assert.Equal([99], draft.Mods[0].Values);
    }

    [Fact]
    public void The_items_own_modifier_only_changes_its_numbers_outside_free_mode()
    {
        var draft = Draft(Mod("Own", 1));
        var own = draft.Mods[0];
        var other = new FbTextCandidate(FoulbornPool.UniqueImplicit, Mod("Other", 2), [12]);
        Assert.Contains("own", draft.EditText(own, Text(other), new Random(1)).Problem!.Problem);
        Assert.Equal([own], draft.Mods);
        Assert.Same(own, draft.EditText(own, Text(Edit(own.Info, 13)), new Random(1)).Now);
        Assert.Equal([13], own.Values);
        draft.Free = true;
        Assert.Equal("Other", draft.EditText(own, Text(new FbTextCandidate(FoulbornPool.AnyImplicit, Mod("Other", 2), [12])), new Random(1)).Now!.Info.Id);
        Assert.Equal(["Other"], draft.Mods.Select(m => m.Info.Id));
    }
}
