using DualMod.AllTheCommands.Client.Ui;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Foulborn;

/// <summary>
/// Free mode's socket editor: sockets_button shows the item's layout and opens socket_popup (gen_ui.py), where a click
/// on a socket changes its colour, a click between two links them, and socket_text_box takes the layout as text. Each
/// socket is seven orbs on top of each other (socket_{i}_{R G B W A D E}_button, E the next free one) of which this shows
/// the one of its colour, with its letter under it; each gap a gold bar (link_{i}_on_button) or a dot (link_{i}_off_button).
/// <see cref="SocketEditor"/> holds the rules; this only shows it and raises <see cref="Changed"/> with the new layout
/// ("" for the base's own sockets). The server checks the layout against the base when the preview is asked for.
/// </summary>
public sealed class SocketPicker : IDisposable
{
    /// <summary>gen_ui.py: sockets_button, what the free-mode row leaves after Vestigial (180) and Foulborn (204).</summary>
    private static float ButtonWidth => WindowLayout.Current.PreviewWidth - 180f - 204f - 16f;
    private const int TextLength = 11; // six sockets and five spaces

    private readonly IUiControl? _button;
    private readonly ILabel? _buttonCaption;
    private readonly IUiControl? _popup;
    /// <summary>The orbs' colours, as gen_ui.py names them: E is the next free socket.</summary>
    public const string Orbs = "RGBWADE";

    private readonly IUiControl?[,] _orbs = new IUiControl?[SocketEditor.Most, Orbs.Length];
    private readonly ILabel?[] _letters = new ILabel?[SocketEditor.Most];
    private readonly IUiControl?[] _linksOn = new IUiControl?[SocketEditor.Most - 1];
    private readonly IUiControl?[] _linksOff = new IUiControl?[SocketEditor.Most - 1];
    private readonly ILabel? _error;
    private readonly ITextBox? _text;
    private string? _shown;
    private SocketEditor _editor = SocketEditor.Empty;
    private bool _visible = true;

    /// <summary>The player changed the layout: the new text, "" for the base's own sockets.</summary>
    public event Action<string>? Changed;

    public SocketPicker(IUiWindow layout)
    {
        _button = layout.Find<IUiControl>("sockets_button");
        _buttonCaption = UiBits.CaptionOf(layout, "sockets_button");
        _popup = layout.Find<IUiControl>("socket_popup");
        _error = layout.Find<ILabel>("socket_error");
        // Read only on Enter or Use text: applying while the player types would apply half a layout.
        if (layout.Find<ITextBox>("socket_text_box") is { } box)
        {
            _text = box;
            box.MaxLength = TextLength;
            box.Submitted += _ => { if (EnterKey.Submits) UseText(TextBoxText.Read(box)); };
        }

        void On(string id, Action action)
        {
            if (layout.Find<IButton>(id) is { } button) button.Clicked += action;
        }
        On("sockets_button", Toggle);
        On("socket_close_button", Close);
        On("socket_use_button", () => UseText(_text is null ? "" : TextBoxText.Read(_text)));
        On("socket_base_button", () => Apply(SocketEditor.Empty));
        for (int i = 0; i < SocketEditor.Most; i++)
        {
            int socket = i;
            for (int c = 0; c < Orbs.Length; c++)
            {
                string id = $"socket_{i}_{Orbs[c]}_button";
                _orbs[i, c] = layout.Find<IUiControl>(id);
                On(id, () => Apply(_editor.Click(socket)));
            }
            _letters[i] = layout.Find<ILabel>($"socket_{i}_letter");
            if (i == SocketEditor.Most - 1) continue;
            _linksOn[i] = layout.Find<IUiControl>($"link_{i}_on_button");
            _linksOff[i] = layout.Find<IUiControl>($"link_{i}_off_button");
            On($"link_{i}_on_button", () => Apply(_editor.ToggleLink(socket)));
            On($"link_{i}_off_button", () => Apply(_editor.ToggleLink(socket)));
        }
        ShowEditor();
    }

    /// <summary>Shows the draft's layout without raising <see cref="Changed"/>; text the editor cannot read (only from a
    /// hand-made code) is shown as the base's own sockets.</summary>
    public void Show(string layout)
    {
        if (layout == _shown) return;
        _shown = layout;
        _editor = SocketEditor.TryParse(layout, out var editor, out _) ? editor : SocketEditor.Empty;
        WriteText();
        if (_error is not null) _error.Text = "";
        ShowEditor();
    }

    /// <summary>The button exists in free mode only (with Vestigial and Foulborn); hiding it closes the popup.</summary>
    public void SetVisible(bool visible)
    {
        _visible = visible;
        if (_button is not null) _button.Visible = visible;
        if (!visible) Close();
    }

    public void Close()
    {
        if (_popup is not null) _popup.Visible = false;
    }

    private void Toggle()
    {
        if (_popup is null || !_visible) return;
        _popup.Visible = !_popup.Visible;
        if (_popup.Visible)
        {
            WriteText();
            if (_error is not null) _error.Text = "";
        }
    }

    private void WriteText()
    {
        if (_text is not null) TextBoxText.Write(_text, _editor.Format());
    }

    private void UseText(string text)
    {
        if (!SocketEditor.TryParse(text, out var editor, out string? error))
        {
            if (_error is not null) UiBits.Set(_error, error ?? "", WindowLayout.Current.PreviewWidth - 20f, TextFit.Normal, Theme.Error);
            return;
        }
        Apply(editor);
    }

    private void Apply(SocketEditor editor)
    {
        _editor = editor;
        _shown = editor.Format();
        WriteText();
        if (_error is not null) _error.Text = "";
        ShowEditor();
        Changed?.Invoke(editor.Format());
    }

    /// <summary>The button's caption, the orb of each filled socket's colour with its letter under it (the empty orb in
    /// the next free one, the rest hidden), and between two sockets that can be linked a bar while they are, else a dot.</summary>
    private void ShowEditor()
    {
        // The draft's own text: a hand-made code the editor cannot show as the server reads it is shown as written.
        string text = SocketEditor.Caption(_shown, out bool exact);
        UiBits.Set(_buttonCaption, text, ButtonWidth, TextFit.SmallCaps, exact ? Theme.Text : Theme.Warning);
        int count = _editor.Colours.Count;
        for (int i = 0; i < SocketEditor.Most; i++)
        {
            char? orb = OrbOf(_editor, i);
            for (int c = 0; c < Orbs.Length; c++)
                if (_orbs[i, c] is { } control) control.Visible = Orbs[c] == orb;
            if (_letters[i] is { } letter)
            {
                letter.Text = orb is { } shown and not 'E' ? shown.ToString() : "";
                letter.ForegroundColor = orb is { } coloured ? ColourOf(coloured) : Theme.TextFaint;
            }
            if (i >= _linksOn.Length) continue;
            bool can = _editor.CanLink(i), linked = _editor.Linked(i);
            if (_linksOn[i] is { } on) on.Visible = can && linked;
            if (_linksOff[i] is { } off) off.Visible = can && !linked;
        }
    }

    /// <summary>The orb socket <paramref name="socket"/> shows: its colour, E for the next free socket, null past it.</summary>
    public static char? OrbOf(SocketEditor editor, int socket) =>
        socket < editor.Colours.Count ? editor.Colours[socket] : socket == editor.Colours.Count && socket < SocketEditor.Most ? 'E' : null;

    /// <summary>The game's socket colours.</summary>
    private static string ColourOf(char colour) => colour switch
    {
        'R' => "rgb(220, 70, 60)",
        'G' => "rgb(110, 200, 90)",
        'B' => "rgb(100, 140, 240)",
        'W' => "rgb(240, 240, 240)",
        'A' => "rgb(150, 160, 255)",
        'D' => "rgb(230, 170, 90)",
        _ => Theme.TextMuted,
    };

    public void Dispose()
    {
        Changed = null;
    }
}
