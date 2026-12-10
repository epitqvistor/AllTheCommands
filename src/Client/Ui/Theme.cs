namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>
/// The window's palette, in the colour expressions native labels and tooltips take. Muted, Path of Exile-like: charcoal
/// panels, bronze borders, antique gold headings, a dark red accent. The static parts live in the .ui files with the
/// same values; this is for what is coloured at runtime.
/// </summary>
public static class Theme
{
    public const string Gold = "rgb(226, 190, 126)";
    public const string GoldMuted = "rgb(206, 180, 136)";
    public const string Accent = "rgb(208, 136, 96)";
    public const string Text = "rgb(232, 225, 210)";
    public const string TextMuted = "rgb(182, 171, 150)";
    public const string TextFaint = "rgb(152, 143, 126)";
    public const string Success = "rgb(164, 212, 130)";
    public const string Warning = "rgb(236, 188, 104)";
    public const string Error = "rgb(236, 112, 92)";

    /// <summary>A list row's height, in the 1600-high UI space.</summary>
    public const float RowHeight = 36f;
}
