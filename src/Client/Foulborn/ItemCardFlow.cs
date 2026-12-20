using DualMod.AllTheCommands.Client.Ui;

namespace DualMod.AllTheCommands.Client.Foulborn;

/// <summary>
/// Where the preview panel puts the item card (name, level, modifiers), as tall as the item needs, the line or box for
/// typed modifiers under it, and the item's properties at the bottom. tools/gen_ui.py writes the same numbers.
/// </summary>
/// <param name="Height">The whole card.</param>
/// <param name="ListTop">The rows' top in the panel.</param>
/// <param name="CustomTop">The top of what is under the card and the art.</param>
/// <param name="Scrolls">There are more rows than the card shows.</param>
public sealed record ItemCardFlow(float Height, float ListTop, float ListHeight, float CustomTop, bool Scrolls)
{
    public const float Top = 76f, Header = 84f, Props = 40f, Row = 28f;
    /// <summary>A character of the card's lines (Fonts.SmallNormal, with TextFit.LineWidth's margin for it).</summary>
    public const float CharWidth = TextFit.Small * 1.06f;
    /// <summary>The item's art, left of the card.</summary>
    public static float ArtWidth(WindowLayout at) => at.Window > WindowLayout.Compact.Window ? 150f : 110f;
    public const float ArtHeight = 300f;

    private const float Pad = 8f, Gap = 10f;

    /// <summary>The item level, quality, rarity and corruption controls, moved as one; free mode has two rows more under
    /// them (Sockets, then Vestigial and Foulborn).</summary>
    public const float PropertiesHeight = 150f;
    public static float PropertiesTop(bool free) => free ? 634f : 732f;

    /// <summary>Free mode: the Sockets row's top (gen_ui.py: sockets_caption, sockets_box, sockets_info_button).</summary>
    public const float SocketsTop = 794f;

    /// <summary>The line about typed modifiers, and in free mode its box.</summary>
    public static float CustomHeight(bool free) => free ? 78f : 28f;

    /// <summary>The card's left edge and width: right of the art, or the panel's whole width.</summary>
    public static float Left(WindowLayout at, bool whole = false) => whole ? 24f : 24f + ArtWidth(at) + 18f;
    public static float Width(WindowLayout at, bool whole) => whole ? at.PreviewWidth : at.CardWidth;

    /// <summary>Where a whole card's room ends: over Reset and Refresh (gen_ui.py: reset_button).</summary>
    public const float WholeBottom = 902f - 16f;

    private static float RoomForRows(bool free, bool whole) =>
        (whole ? WholeBottom : PropertiesTop(free) - 16f - CustomHeight(free) - Gap) - Pad - Top - Header - Props - Pad;

    public static int MostRows(bool free, bool whole = false) => (int)(RoomForRows(free, whole) / Row);

    /// <param name="whole">The card has the panel down to Reset to itself, without the art, the typed modifiers and the
    /// item's properties: the Crucible view, where an item has the most lines.</param>
    public static ItemCardFlow For(int rows, bool props, bool free, bool whole = false)
    {
        int shown = Math.Clamp(rows, 1, MostRows(free, whole));
        float list = shown * Row, head = Header + (props ? Props : 0f) + Pad;
        float height = head + list + Pad;
        // What is under the card starts at the panel's left edge, so it is under the art too, which a short card ends above.
        float bottom = Top + (whole ? height : Math.Max(height, ArtHeight));
        return new ItemCardFlow(height, Top + head, list, bottom + Gap, rows > shown);
    }
}

/// <summary>A slot counter: what it counts, how many are used and how many the item may have.</summary>
public sealed record SlotGroup(string Caption, int Used, int Max);

/// <summary>Where a <see cref="SlotGroup"/> goes in its row.</summary>
public sealed record SlotPlace(float Caption, float CaptionWidth, float FirstBox, int Boxes);

/// <summary>The row of slot counters over the item's modifiers: each caption with a box per slot, filled while used.</summary>
public static class SlotRow
{
    /// <summary>gen_ui.py: slot_{group}_{k}, and the panel they are in.</summary>
    public const int MostBoxes = 6;
    public const float BoxSize = 20f, Pitch = 24f, PanelHeight = 498f, Top = 78f, Height = 28f;
    private const float Apart = 18f;

    /// <summary>A box per slot (more while free mode goes past it), fewer where they would not all fit.</summary>
    public static IReadOnlyList<SlotPlace> Place(IReadOnlyList<SlotGroup> groups, float width)
    {
        for (int most = MostBoxes; ; most--)
        {
            var places = new List<SlotPlace>();
            float x = 0f;
            foreach (SlotGroup group in groups)
            {
                float caption = TextFit.LineWidth(group.Caption, "SmallNormalSC") + 8f;
                int boxes = Math.Clamp(Math.Max(group.Max, group.Used), 1, most);
                places.Add(new SlotPlace(x, caption, x + caption, boxes));
                x += caption + boxes * Pitch + Apart;
            }
            if (x - Apart <= width || most == 1) return places;
        }
    }
}
