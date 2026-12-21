using DualMod.AllTheCommands.Client.Ui;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Foulborn;

/// <summary>
/// Item tooltip colours in the game's style: unique names in bronze, modifiers in magic blue, fractured modifiers in
/// fractured tan, enchantments in pale blue, corruption in red. Foulborn (mutated) modifiers and Exciting Items' effects
/// have no colour of the base game's palette here, so they get their own, kept apart from the stock ones.
/// </summary>
public static class FoulbornColours
{
    public const string UniqueName = Theme.UniqueItem;
    public const string RareName = "rgb(255, 255, 119)";
    public const string MagicName = "rgb(154, 154, 255)";
    public const string NormalName = "rgb(200, 200, 200)";
    public const string Modifier = Theme.MagicMod;
    public const string Fractured = Theme.FracturedMod;
    public const string Enchant = "rgb(184, 218, 242)";
    public const string Mutated = Theme.FoulbornMod;
    public const string UniqueImplicit = "rgb(232, 196, 120)";
    public const string Empowered = "rgb(255, 150, 80)";
    public const string Corrupted = "rgb(236, 78, 72)";
    /// <summary>Vestigial items: the Legion (divergent) green the client words them in.</summary>
    public const string Vestigial = "rgb(80, 180, 120)";
    public const string Property = "rgb(170, 170, 170)";
    public const string Eldritch = "rgb(150, 220, 200)";
    /// <summary>Scourge and Crucible modifiers: the orange the client words them in.</summary>
    public const string Scourge = "rgb(255, 140, 40)";

    public static string ForKind(string kind) => kind switch
    {
        "mutated" => Mutated,
        "fractured" => Fractured,
        "empowered" => Empowered,
        "volatile" => Corrupted,
        "unique_implicit" => UniqueImplicit,
        "corrupted_implicit" => Corrupted,
        "eldritch_implicit" => Eldritch,
        "enchant" => Enchant,
        "scourge" or "crucible" => Scourge,
        _ => Modifier,
    };

    public static string ForRarity(string rarity) => rarity switch
    {
        "unique" => UniqueName,
        "rare" => RareName,
        "magic" => MagicName,
        _ => NormalName,
    };
}

/// <summary>
/// A native text box whose edits are polled (before LECE 1.8.0 its TextChanged never fires for typed text, see
/// <see cref="TextBoxText"/>): <see cref="Settled"/> is raised once the text has stopped changing for a moment.
/// </summary>
public sealed class PolledTextBox
{
    private readonly float _delay;
    private string _seen = string.Empty;
    private float _left = -1f;

    public PolledTextBox(ITextBox box, int maxLength, float delay = 0.25f)
    {
        Box = box;
        _delay = delay;
        box.MaxLength = maxLength;
        box.Submitted += _ => { _left = -1f; Settled?.Invoke(Text); };
    }

    private ILabel? _hint;
    private float _width;
    private bool _hintShown = true;

    /// <summary>The hint at the box's right end (gen_ui.py: placeholder), hidden while the text reaches it.</summary>
    public PolledTextBox WithHint(ILabel? hint, float width)
    {
        _hint = hint;
        _width = width;
        ShowHint();
        return this;
    }

    private void ShowHint()
    {
        if (_hint is null) return;
        bool shown = TextFit.LeavesHint(_seen, _hint.Text, _width);
        if (shown == _hintShown) return;
        _hint.Visible = _hintShown = shown;
    }

    public ITextBox Box { get; }

    public string Text => TextBoxText.Read(Box).Trim();

    /// <summary>The text as last polled: managed, so it can be read after the game freed the box.</summary>
    public string Seen => _seen.Trim();

    public event Action<string>? Settled;

    /// <summary>Sets the text without raising <see cref="Settled"/>.</summary>
    public void Write(string text)
    {
        TextBoxText.Write(Box, text);
        _seen = TextBoxText.Read(Box);
        _left = -1f;
        ShowHint();
    }

    public void OnFrame(float deltaSeconds)
    {
        string now = TextBoxText.Read(Box);
        if (now != _seen)
        {
            _seen = now;
            _left = _delay;
            ShowHint();
        }
        if (_left < 0f) return;
        _left -= deltaSeconds;
        if (_left < 0f) Settled?.Invoke(now.Trim());
    }
}

/// <summary>Small helpers for the tab's .ui controls.</summary>
public static class UiBits
{
    /// <summary>Shows the whole of a cut label text on hover; set by the tab while it is built, null otherwise.</summary>
    public static CutTextTips? Tips { get; set; }

    /// <summary>Sets a .ui label's text cut to its width (a 3.29 label wraps and spills otherwise); while it is cut, the
    /// whole text is the label's tooltip. <paramref name="tip"/> false for a label that sits on a control with its own
    /// tooltip (a label's tooltip would hide that one).</summary>
    public static void Set(ILabel? label, string text, float width, float charWidth, string? colour = null, bool tip = true)
    {
        if (label is null) return;
        if (tip && Tips is { } tips) tips.Set(label, text, width, charWidth);
        else label.Text = TextFit.Fit(text, width, charWidth);
        if (colour is not null) label.ForegroundColor = colour;
    }

    /// <summary>The caption label inside a .ui button (its id with _label for _button).</summary>
    public static ILabel? CaptionOf(IUiWindow layout, string buttonId) =>
        layout.Find<ILabel>(buttonId.Replace("_button", "_label", StringComparison.Ordinal));
}
