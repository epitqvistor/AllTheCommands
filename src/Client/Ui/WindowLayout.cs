namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>
/// The widths of one set of .ui files (tools/gen_ui.py writes a set per layout): what code sizes lists, combo boxes
/// and cut texts by. In .ui units: the screen is 1600 high, and 2844 wide at 16:9.
/// </summary>
/// <param name="Suffix">What the set's .ui file names end in.</param>
/// <param name="Window">The window's width.</param>
/// <param name="SourcePanel">The Item Creator's left column.</param>
/// <param name="PreviewPanel">The Item Creator's right column.</param>
/// <param name="CommandPanel">The GM Commands list's panel.</param>
/// <param name="SidePanel">The GM Commands suggestions or quick list, right of the details.</param>
public sealed record WindowLayout(string Suffix, float Window, float SourcePanel, float PreviewPanel, float CommandPanel, float SidePanel)
{
    public static readonly WindowLayout Wide = new("", 2400f, 560f, 746f, 560f, 610f);

    /// <summary>For a screen the wide window does not fit on (4:3, 5:4).</summary>
    public static readonly WindowLayout Compact = new("Compact", 1960f, 440f, 606f, 480f, 500f);

    /// <summary>The layout of the window that is open (or opened last). Game thread.</summary>
    public static WindowLayout Current { get; private set; } = Wide;

    /// <summary>The widest layout that fits a screen of this width.</summary>
    public static WindowLayout For(float screenWidth) => screenWidth >= Wide.Window ? Wide : Compact;

    /// <summary>Picks the layout for a window about to open; an unknown screen width gets the wide one.</summary>
    public static void Choose(float? screenWidth) => Current = screenWidth is { } width ? For(width) : Wide;

    public const float WindowHeight = 1450f;
    public const float TabsHeight = 1298f;
    /// <inheritdoc cref="Tab"/>
    public const float TabHeight = 1224f;

    /// <summary>A tab's panels, under its toolbar.</summary>
    public const float PanelHeight = TabHeight - 106f;

    /// <summary>This layout's version of a .ui file.</summary>
    public string Ui(string path) => path.Insert(path.Length - ".ui".Length, Suffix);

    public float Inner => Window - 36f;
    public float StatusWidth => Inner - 600f;
    /// <summary>The room a tab's layout has.</summary>
    public float Tab => Window - 70f;

    // GM Commands
    // The lists are 8 wider than their column, the room they keep for a scrollbar they never show (ScrollingList.PagedRoom).
    public float CommandList => CommandPanel - 40f;
    public PagerPlace CommandPager => PagerPlace.In(CommandPanel);
    public PagerPlace SuggestionPager => PagerPlace.In(SidePanel);
    public float DetailWidth => Tab - CommandPanel - SidePanel - 36f - 48f;
    /// <summary>A parameter's name and hint, left of its editor.</summary>
    public float ParamLabelWidth => Window > Compact.Window ? 280f : 270f;
    /// <summary>A parameter's editor.</summary>
    public float ParamWidth => DetailWidth - ParamLabelWidth;
    public float SideWidth => SidePanel - 48f;
    public float SuggestionList => SidePanel - 40f;

    // Item Creator
    public float SourceWidth => SourcePanel - 48f;
    public float SourceList => SourcePanel - 40f;
    public PagerPlace SourcePager => PagerPlace.In(SourcePanel);
    private float MiddlePanel => Tab - SourcePanel - PreviewPanel - 36f;
    /// <summary>The lists of the browser and the editor.</summary>
    public float ModifierList => MiddlePanel - 40f;
    public float ModifierWidth => MiddlePanel - 48f;
    /// <summary>Left of the button that adds the modifier.</summary>
    public PagerPlace BrowserPager => new(24f, 534f, ModifierWidth - 268f, 44f,
        Math.Min(56f, MathF.Floor((ModifierWidth - 268f - (PagerView.Buttons + 1) * PagerPlace.Gap) / (PagerView.Buttons + 2))), MiddlePanel, 602f, Centred: false);
    /// <summary>The bottom row of the Crucible view, which takes the whole middle column.</summary>
    public PagerPlace CruciblePager => PagerPlace.In(MiddlePanel);
    /// <summary>The switch between the Modifiers and the Crucible view, at the right end of the column's title row.</summary>
    public const float ViewSwitch = 320f, ViewSwitchHeight = 40f;
    public const float BrowserHintLeft = 276f;
    /// <summary>The browser's hint, right of its title and left of the view switch when that shows.</summary>
    public float BrowserHint(bool besideSwitch) => ModifierWidth + 24f - BrowserHintLeft - (besideSwitch ? ViewSwitch + 12f : 0f);
    public float FilterWidth => (ModifierWidth - 8f) / 2f;
    public float PreviewWidth => PreviewPanel - 48f;
    public float PreviewHalf => (PreviewWidth - 8f) / 2f;
    /// <summary>The item card, right of the item's art.</summary>
    public float CardWidth => PreviewWidth - Foulborn.ItemCardFlow.ArtWidth(this) - 18f;
    public float PresetList => Window > Compact.Window ? 380f : 250f;
    public float PresetName => Window > Compact.Window ? 498f : 248f;
    public float FreeSwitch => Window > Compact.Window ? 200f : 140f;
}
