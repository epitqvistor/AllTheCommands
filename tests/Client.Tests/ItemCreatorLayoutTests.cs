using DualMod.AllTheCommands.Client.Foulborn;
using DualMod.AllTheCommands.Client.Ui;
using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Client.Tests;

/// <summary>What the Item Creator's code lays out: the item card, the slot counters, a modifier with its values.</summary>
public sealed class ItemCreatorLayoutTests
{
    static DraftMod Mod(string line, (int Min, int Max)[] ranges, int[] values) =>
        new(new FbModInfo("id", "name", 1, 1, [], [], [.. ranges.Select((r, i) => new FbStatRange($"s{i}", r.Min, r.Max))], [line], "", 0),
            FoulbornRole.Affix, 0, values);

    // ---- a modifier's text ----

    [Fact]
    public void Text_has_the_chosen_value_in_place_of_the_range() =>
        Assert.Equal("30% increased Movement Speed", ModText.Of(Mod("(25-30)% increased Movement Speed", [(25, 30)], [30])));

    [Fact]
    public void Text_fills_every_range_in_order() =>
        Assert.Equal("Adds 4 to 9 Fire Damage", ModText.Of(Mod("Adds (3-5) to (8-10) Fire Damage", [(3, 5), (8, 10)], [4, 9])));

    [Fact]
    public void Text_of_a_negated_stat_shows_it_as_the_line_words_it() =>
        Assert.Equal("12% reduced Mana Cost", ModText.Of(Mod("(10-15)% reduced Mana Cost", [(-15, -10)], [-12])));

    [Fact]
    public void Text_of_a_range_shown_in_other_units_names_the_values() =>
        Assert.Equal("Regenerate (1-2) Life per second = 90", ModText.Of(Mod("Regenerate (1-2) Life per second", [(60, 120)], [90])));

    [Fact]
    public void Text_of_a_fixed_value_changed_in_free_mode_names_it()
    {
        Assert.Equal("Cannot be Frozen", ModText.Of(Mod("Cannot be Frozen", [(1, 1)], [1])));
        Assert.Equal("10% more Damage = 50", ModText.Of(Mod("10% more Damage", [(10, 10)], [50])));
    }

    // ---- the item card ----

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Card_never_reaches_the_item_properties(bool free)
    {
        for (int rows = 0; rows < 60; rows++)
        {
            ItemCardFlow flow = ItemCardFlow.For(rows, props: true, free);
            Assert.True(flow.CustomTop >= ItemCardFlow.Top + flow.Height, $"{rows} rows");
            Assert.True(flow.CustomTop >= ItemCardFlow.Top + ItemCardFlow.ArtHeight, $"{rows} rows: over the art");
            Assert.True(flow.CustomTop + ItemCardFlow.CustomHeight(free) <= ItemCardFlow.PropertiesTop(free), $"{rows} rows");
            Assert.True(flow.ListTop + flow.ListHeight <= ItemCardFlow.Top + flow.Height);
            Assert.Equal(0f, flow.ListHeight % ItemCardFlow.Row);
            Assert.Equal(rows > ItemCardFlow.MostRows(free), flow.Scrolls);
        }
    }

    /// <summary>In the Crucible view the card has the panel down to Reset: room for six affixes, an implicit, five
    /// Crucible modifiers of two lines each and the rules between them.</summary>
    [Fact]
    public void Whole_card_has_room_for_a_full_item_and_stays_over_reset()
    {
        foreach (bool free in new[] { false, true })
        {
            Assert.True(ItemCardFlow.MostRows(free, whole: true) >= 1 + 1 + 6 + 10 + 2, $"{ItemCardFlow.MostRows(free, whole: true)} rows");
            ItemCardFlow flow = ItemCardFlow.For(60, props: true, free, whole: true);
            Assert.True(flow.Scrolls);
            Assert.True(ItemCardFlow.Top + flow.Height <= ItemCardFlow.WholeBottom);
        }
        foreach (WindowLayout at in new[] { WindowLayout.Wide, WindowLayout.Compact })
        {
            Assert.Equal(at.PreviewPanel - 24f, ItemCardFlow.Left(at, whole: true) + ItemCardFlow.Width(at, whole: true));
            Assert.Equal(at.PreviewPanel - 24f, ItemCardFlow.Left(at) + ItemCardFlow.Width(at, whole: false));
        }
    }

    // ---- an item the server refuses ----

    static DraftMod Named(string id, string role, int slot, string line) =>
        new(new FbModInfo(id, "", 1, 1, [], [], [], [line], "", 0), role, slot, []);

    [Fact]
    public void Refused_item_still_lists_every_modifier()
    {
        DraftMod[] mods =
        [
            Named("C3", FoulbornRole.Crucible, 3, "third"), Named("A", FoulbornRole.Affix, -1, "affix"),
            Named("I", FoulbornRole.OwnImplicit, 0, "implicit"), Named("C0", FoulbornRole.Crucible, 0, "first"),
        ];
        string[][] parts = [.. RefusedItem.Parts(mods).Select(p => p.Select(l => $"{l.Mod}:{l.Text}:{l.Kind}").ToArray())];
        Assert.Equal([["2:implicit:implicit"], ["1:affix:explicit"], ["3:first:crucible", "0:third:crucible"]], parts);
        Assert.Empty(RefusedItem.Parts([]));
    }

    [Fact]
    public void Reason_names_a_modifier_by_its_words()
    {
        DraftMod[] mods = [Named("Speed1", FoulbornRole.Crucible, 0, "6% reduced"), Named("Speed12", FoulbornRole.Crucible, 1, "$0 more")];
        Assert.Equal("\"$0 more\" is not one this item can have.", RefusedItem.Worded("Speed12 is not one this item can have.", mods));
        Assert.Equal("2 problems: \"6% reduced\" is not.", RefusedItem.Worded("2 problems: Speed1 is not.", mods));
        Assert.Equal("Speed123 is not.", RefusedItem.Worded("Speed123 is not.", mods));
    }

    [Fact]
    public void Card_is_as_tall_as_its_rows() =>
        Assert.Equal(3 * ItemCardFlow.Row, ItemCardFlow.For(8, true, false).Height - ItemCardFlow.For(5, true, false).Height);

    [Fact]
    public void Card_without_an_item_has_no_level_line() =>
        Assert.Equal(ItemCardFlow.Props, ItemCardFlow.For(2, true, false).ListTop - ItemCardFlow.For(2, false, false).ListTop);

    // ---- slot counters ----

    [Theory]
    [InlineData(760f)]
    [InlineData(940f)]
    public void Slot_counters_stay_in_the_panel(float width)
    {
        var groups = new[] { new SlotGroup("Prefixes", 6, 3), new SlotGroup("Suffixes", 6, 3), new SlotGroup("Fractured", 6, 1), new SlotGroup("Foulborn", 6, 1) };
        IReadOnlyList<SlotPlace> places = SlotRow.Place(groups, width);
        Assert.Equal(4, places.Count);
        float end = 0f;
        foreach (SlotPlace p in places)
        {
            Assert.True(p.Caption >= end);
            Assert.True(p.CaptionWidth >= TextFit.LineWidth(groups[places.ToList().IndexOf(p)].Caption, "SmallNormalSC"));
            Assert.True(p.Boxes >= 1);
            end = p.FirstBox + p.Boxes * SlotRow.Pitch;
        }
        Assert.True(end <= width);
    }

    [Fact]
    public void Slot_counter_has_a_box_per_slot_and_more_once_past_it()
    {
        Assert.Equal(3, SlotRow.Place([new SlotGroup("Prefixes", 1, 3)], 900f)[0].Boxes);
        Assert.Equal(5, SlotRow.Place([new SlotGroup("Prefixes", 5, 3)], 900f)[0].Boxes);
    }

    // ---- rows ----

    [Fact]
    public void Wrapped_lines_fit_the_width_and_keep_every_word()
    {
        const string text = "Trigger a Socketed Spell when you Use a Skill, with a 4 second Cooldown";
        IReadOnlyList<string> lines = TextFit.WrapLine(text, 406f, TextFit.Normal);
        Assert.All(lines, l => Assert.True(TextFit.Width(l, TextFit.Normal) <= 406f));
        Assert.Equal(text, string.Join(' ', lines));
        Assert.Single(TextFit.WrapLine("30% increased Movement Speed", 430f, TextFit.Normal));
        Assert.All(TextFit.WrapLine(new string('m', 90), 406f, TextFit.Normal), l => Assert.True(TextFit.Width(l, TextFit.Normal) <= 406f));
    }

    [Theory]
    [InlineData(900f)]
    [InlineData(500f)]
    public void Modifier_row_fits_its_text_and_range(float width)
    {
        var (text, note) = ScrollingList.ModifierRoom(width, 80f);
        Assert.True(text > 0f && text < note);
        Assert.Equal(width, note + 80f);
        Assert.Equal((width, width), ScrollingList.ModifierRoom(width, 0f));
    }
}
