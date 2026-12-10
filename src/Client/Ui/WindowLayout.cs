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
public sealed record WindowLayout(string Suffix, float Window, float SourcePanel, float PreviewPanel, float CommandPanel)
{
    public static readonly WindowLayout Wide = new("", 2400f, 560f, 746f, 640f);

    /// <summary>For a screen the wide window does not fit on (4:3, 5:4).</summary>
    public static readonly WindowLayout Compact = new("Compact", 1960f, 440f, 606f, 560f);

    /// <summary>The layout of the window that is open (or opened last). Game thread.</summary>
    public static WindowLayout Current { get; private set; } = Wide;

    /// <summary>The widest layout that fits a screen of this width.</summary>
    public static WindowLayout For(float screenWidth) => screenWidth >= Wide.Window ? Wide : Compact;

    /// <summary>Picks the layout for a window about to open; an unknown screen width gets the wide one.</summary>
    public static void Choose(float? screenWidth) => Current = screenWidth is { } width ? For(width) : Wide;

    public const float TabsHeight = 1288f;
    /// <inheritdoc cref="Tab"/>
    public const float TabHeight = 1224f;

    /// <summary>This layout's version of a .ui file.</summary>
    public string Ui(string path) => path.Insert(path.Length - ".ui".Length, Suffix);

    public float Inner => Window - 36f;
    public float StatusWidth => Inner - 600f;
    /// <summary>The room a tab's layout has.</summary>
    public float Tab => Window - 70f;

    // GM Commands
    public float CommandList => CommandPanel - 16f;
    public float DetailWidth => Tab - CommandPanel - 14f - 48f;
    /// <summary>Each of the two columns under a command's description.</summary>
    public float ParamWidth => (DetailWidth - 24f) / 2f;

    // Item Creator
    public float SourceWidth => SourcePanel - 24f;
    public float SourceList => SourcePanel - 12f;
    private float MiddlePanel => Tab - SourcePanel - PreviewPanel - 24f;
    /// <summary>The lists of the browser and the editor.</summary>
    public float ModifierList => MiddlePanel - 12f;
    public float ModifierWidth => MiddlePanel - 24f;
    public float FilterWidth => (ModifierWidth - 8f) / 2f;
    public float PreviewWidth => PreviewPanel - 24f;
    public float PreviewList => PreviewPanel - 12f;
    public float PreviewHalf => (PreviewWidth - 8f) / 2f;
    public float PresetList => Window > Compact.Window ? 470f : 310f;
}
