using System.Globalization;
using DualMod.AllTheCommands.Client.Ui;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Foulborn;

/// <summary>
/// The right column. The card beside the item's art is drawn as the game's tooltip. The preview is never drawn from the window's own state: it is the item the server built from the
/// spec with the game's own code (a build that is not given), worded from the game's stat descriptions, so it shows
/// what Generate will give. While the server refuses the spec, its reasons show, and under them the modifiers chosen. Below it: item level, quality,
/// rarity (bases), corruption, and Generate.
/// </summary>
public sealed class ItemPreviewPanel : IDisposable
{
    /// <summary>gen_ui.py: preview_list_host, inside the card's border.</summary>
    private float ListWidth => CardWidth - 8f;
    private float CardWidth => ItemCardFlow.Width(WindowLayout.Current, _whole);
    /// <summary>The card has the panel to itself (<see cref="ItemCardFlow.For"/>).</summary>
    private bool _whole;
    private static readonly string[] Rarities = ["Rare", "Magic", "Normal"];
    // Free mode also makes a base unique; the rules refuse that, so "Unique" is offered only there.
    private static readonly string[] FreeRarities = [.. Rarities, "Unique"];
    private bool _uniqueOffered, _refillingRarity;

    private readonly IClientContext _context;
    private readonly ILabel? _volatileCaption, _vestigialCaption, _foulbornCaption, _importCaption;
    private readonly IUiControl? _volatileButton, _vestigialButton, _foulbornButton;
    private bool _free;
    private readonly ScrollingList _list;
    private readonly ILabel? _name, _base, _status, _corruptCaption, _generateCaption;
    private readonly PolledTextBox _itemLevel, _quality, _sockets;
    /// <summary>Free mode: the Sockets row's caption, box, box border and hint (gen_ui.py).</summary>
    private readonly List<IUiControl> _socketsRow = [];
    /// <summary>The Sockets row's Info is shown over the item card.</summary>
    private bool _socketsInfo;
    private readonly ShownValue _shownSockets = new();
    private readonly DropList _rarity;
    private readonly IUiControl? _rarityHost;
    private readonly List<IDisposable> _tooltips = [];
    /// <summary>"Item Level:", "86", "Quality:", "+20%".</summary>
    private readonly ILabel?[] _props = new ILabel?[4];
    private readonly IUiControl? _card, _header, _artWell, _propsRule, _listHost, _customGroup, _propsGroup;
    private string _nameText = "", _baseText = "", _headerColour = Theme.TextMuted;
    private bool _hasProps;
    private const string CustomHint = "Type a modifier, e.g. +90 to maximum Life";
    private const string CustomOff = "Turn Free on to type and change modifiers";
    /// <summary>The box and its buttons: only in free mode.</summary>
    private readonly List<IUiControl> _customControls = [];
    private bool? _customShown;
    private readonly ITextBox _customBox;
    private readonly ILabel? _customCaption;
    /// <summary>The typed modifiers that were not added, above the item until the next ones: a row, and the text
    /// clicking it puts in the box.</summary>
    private readonly List<(ListRow Row, string? Text)> _notes = [];
    /// <summary>The item's rows, each with the spec's modifier it is of (-1 for none).</summary>
    private List<(ListRow Row, int Mod)> _body = [];
    private readonly ILabel? _customAddCaption;
    /// <summary>The box holds a modifier of the item, to change it; <c>_editSeen</c> once its text has shown there.</summary>
    private bool _editing, _editSeen;
    private FbItemPreview? _preview;
    /// <summary>The modifiers shown under the server's reasons, while it refuses the item.</summary>
    private IReadOnlyList<DraftMod> _refused = [];

    /// <summary>The player typed a modifier (Add or Enter).</summary>
    public event Action<string>? CustomTyped;
    public event Action? CustomPasteClicked;
    /// <summary>The player clicked a modifier of the item: its index in the spec shown, and its text.</summary>
    public event Action<int, string>? ModClicked;
    /// <summary>The player emptied the box while it held a modifier of the item.</summary>
    public event Action? EditEmptied;
    public event Action? GenerateClicked;
    public event Action? RefreshClicked;
    public event Action? ResetClicked;
    public event Action? CorruptToggled;
    public event Action? VolatileToggled;
    public event Action? VestigialToggled;
    public event Action? ImportClicked;
    public event Action? ExportClicked;
    public event Action? HeldClicked;
    public event Action? FoulbornToggled;
    /// <summary>The player applied an item level and quality (already parsed).</summary>
    public event Action<int, int>? PropertiesApplied;
    /// <summary>Free mode: the player applied a socket layout (already read by <see cref="SocketInput"/>; "" for the
    /// base's own sockets).</summary>
    public event Action<string>? SocketsApplied;
    public event Action<string>? RarityChanged;

    /// <summary>gen_ui.py: preview_art_host.</summary>
    private static float ArtBoxWidth => ItemCardFlow.ArtWidth(WindowLayout.Current) - 8f;
    private const float ArtBoxHeight = ItemCardFlow.ArtHeight - 8f;
    private readonly ItemArtView _art;

    public ItemPreviewPanel(IClientContext context, IUiWindow layout, DropPopup popup)
    {
        _context = context;
        _art = new ItemArtView(layout, ArtBoxWidth, ArtBoxHeight);
        _name = layout.Find<ILabel>("preview_name");
        _base = layout.Find<ILabel>("preview_base");
        for (int i = 0; i < _props.Length; i++) _props[i] = layout.Find<ILabel>($"preview_prop_{i}");
        _card = layout.Find<IUiControl>("preview_card");
        _header = layout.Find<IUiControl>("preview_header");
        _artWell = layout.Find<IUiControl>("preview_art_well");
        _propsRule = layout.Find<IUiControl>("preview_props_rule");
        _listHost = layout.Require<IUiControl>("preview_list_host");
        _customGroup = layout.Find<IUiControl>("custom_group");
        _propsGroup = layout.Find<IUiControl>("props_group");
        _status = layout.Find<ILabel>("preview_status");
        _corruptCaption = UiBits.CaptionOf(layout, "corrupt_button");
        _volatileCaption = UiBits.CaptionOf(layout, "volatile_button");
        _volatileButton = layout.Find<IUiControl>("volatile_button");
        _vestigialCaption = UiBits.CaptionOf(layout, "vestigial_button");
        _vestigialButton = layout.Find<IUiControl>("vestigial_button");
        _foulbornCaption = UiBits.CaptionOf(layout, "foulborn_button");
        _foulbornButton = layout.Find<IUiControl>("foulborn_button");
        _generateCaption = UiBits.CaptionOf(layout, "generate_button");
        _importCaption = UiBits.CaptionOf(layout, "code_import_button");
        _rarityHost = layout.Find<IUiControl>("rarity_host");

        _itemLevel = new PolledTextBox(layout.Require<ITextBox>("ilvl_box"), 3, delay: 0.8f);
        _quality = new PolledTextBox(layout.Require<ITextBox>("quality_box"), 2, delay: 0.8f);
        _itemLevel.Settled += _ => ApplyProperties();
        _quality.Settled += _ => ApplyProperties();
        foreach (string id in new[] { "sockets_caption", "sockets_box", "sockets_box_edge", "sockets_info_button" })
            if (layout.Find<IUiControl>(id) is { } part) _socketsRow.Add(part);
        _sockets = new PolledTextBox(layout.Require<ITextBox>("sockets_box"), SocketInput.MaxLength, delay: 0.8f);
        _sockets.Settled += _ => ApplySockets();
        _rarity = new DropList(layout, "rarity_host", popup, WindowLayout.Current.PreviewHalf, Rarities);
        _rarity.SelectionChanged += _ =>
        {
            if (!_refillingRarity) RarityChanged?.Invoke((_rarity.SelectedText ?? "Rare").ToLowerInvariant());
        };

        void On(string id, Action action)
        {
            if (layout.Find<IButton>(id) is { } button) button.Clicked += action;
        }
        On("generate_button", () => GenerateClicked?.Invoke());
        On("preview_refresh_button", () => RefreshClicked?.Invoke());
        On("reset_button", () => ResetClicked?.Invoke());
        On("corrupt_button", () => CorruptToggled?.Invoke());
        On("volatile_button", () => VolatileToggled?.Invoke());
        On("vestigial_button", () => VestigialToggled?.Invoke());
        On("sockets_info_button", ToggleSocketsInfo);
        On("code_import_button", () => ImportClicked?.Invoke());
        On("code_export_button", () => ExportClicked?.Invoke());
        On("code_held_button", () => HeldClicked?.Invoke());
        On("foulborn_button", () => FoulbornToggled?.Invoke());
        On("apply_props_button", () =>
        {
            ApplyProperties();
            if (_free) ApplySockets();
        });

        // The whole item as one native tooltip, in the game's unique/rare frame, over the name plate.
        if (_header is { } header)
            _tooltips.Add(PanelTooltip.Attach(header, () => _preview is null ? null : WholeTooltip(_preview)));

        _customBox = layout.Require<ITextBox>("custom_box");
        _list = new ScrollingList(context, _listHost, "atc_fb_prev", ListWidth, ItemCardFlow.Row,
            look: RowLook.Card, fullWhenItFits: true);
        _list.RowSelected += i =>
        {
            if (i >= 0 && i < _notes.Count)
            {
                if (_notes[i].Text is { } text) TextBoxText.Write(_customBox, text);
                return;
            }
            int row = i - _notes.Count;
            if (row < 0 || row >= _body.Count || _body[row].Mod is not (>= 0 and var mod)) return;
            if (_preview is { } shown)
                ModClicked?.Invoke(mod, string.Join(" / ", shown.Implicits.Concat(shown.Explicits).Where(l => l.Mod == mod).Select(l => l.Text)));
            else if (mod < _refused.Count)
                ModClicked?.Invoke(mod, ModText.Of(_refused[mod]));
        };
        _customCaption = layout.Find<ILabel>("custom_caption");
        foreach (string id in new[] { "custom_box", "custom_box_edge", "custom_add_button", "custom_paste_button" })
            if (layout.Find<IUiControl>(id) is { } control) _customControls.Add(control);
        _customAddCaption = UiBits.CaptionOf(layout, "custom_add_button");
        _customBox.MaxLength = ModTextLines.MaxLength;
        void Typed() => CustomTyped?.Invoke(TextBoxText.Read(_customBox).Trim());
        _customBox.Submitted += _ => { if (EnterKey.Submits) Typed(); };
        On("custom_add_button", Typed);
        On("custom_paste_button", () => CustomPasteClicked?.Invoke());
        Clear("Choose a unique or a base to begin.");
    }

    /// <summary>Gives the card the panel down to Reset (the Crucible view), or puts the art, the typed modifiers and the
    /// item's properties back.</summary>
    public void ShowWhole(bool whole)
    {
        if (whole == _whole) return;
        _whole = whole;
        _art.Hidden = whole;
        foreach (IUiControl? control in new[] { _artWell, _customGroup, _propsGroup })
            if (control is not null) control.Visible = !whole;
        ShowFlags();
        ShowHeader(_nameText, _baseText, _headerColour);
        ShowProps(_preview);
        Render();
    }

    /// <summary>Vestigial and Foulborn by hand exist only in free mode.</summary>
    private void ShowFlags()
    {
        if (_vestigialButton is not null) _vestigialButton.Visible = _free && !_whole;
        if (_foulbornButton is not null) _foulbornButton.Visible = _free && !_whole;
        foreach (IUiControl part in _socketsRow) part.Visible = _free && !_whole;
    }

    /// <summary>The name plate, as wide as the card.</summary>
    private void ShowHeader(string name, string baseName, string colour)
    {
        (_nameText, _baseText, _headerColour) = (name, baseName, colour);
        WindowLayout at = WindowLayout.Current;
        if (_header is not null)
            UiPlace.At(_header, ItemCardFlow.Left(at, _whole), ItemCardFlow.Top, CardWidth, ItemCardFlow.Header, at.PreviewPanel, WindowLayout.PanelHeight);
        // gen_ui.py: preview_name and preview_base.
        float width = CardWidth - 16f;
        if (_name is not null) UiPlace.At(_name, 8f, 6f, width, 42f, CardWidth, ItemCardFlow.Header);
        if (_base is not null) UiPlace.At(_base, 8f, 46f, width, 32f, CardWidth, ItemCardFlow.Header);
        UiBits.Set(_name, name, width, TextFit.Normal * 1.3f, colour, tip: false);
        UiBits.Set(_base, baseName, width, TextFit.Normal, colour, tip: false);
    }

    /// <summary>Shows the draft's level, quality, rarity and corruption in their controls.</summary>
    public void ShowDraft(FoulbornDraft draft)
    {
        _itemLevel.Write(draft.ItemLevel.ToString(CultureInfo.InvariantCulture));
        string? art = draft.HasItem ? draft.Unique?.ArtPath ?? draft.Base?.ArtPath : null;
        _art.Show(art, draft.Base?.Width ?? 1, draft.Base?.Height ?? 1);
        _quality.Write(draft.Quality.ToString(CultureInfo.InvariantCulture));
        if (_shownSockets.Changed(draft.Sockets)) _sockets.Write(draft.Sockets);
        if (_rarityHost is not null) _rarityHost.Visible = draft.Mode == FoulbornMode.Base;
        string[] rarities = draft.Free ? FreeRarities : Rarities;
        if (_uniqueOffered != draft.Free)
        {
            _uniqueOffered = draft.Free;
            _refillingRarity = true;
            try { _rarity.Refill(rarities, null); }
            finally { _refillingRarity = false; }
        }
        int rarity = Array.FindIndex(rarities, r => r.Equals(draft.Rarity, StringComparison.OrdinalIgnoreCase));
        if (rarity >= 0 && _rarity.SelectedIndex != rarity) _rarity.SelectedIndex = rarity;
        if (_volatileButton is not null) _volatileButton.Visible = draft.Mode == FoulbornMode.Unique;
        if (_corruptCaption is not null) _corruptCaption.Text = draft.Corrupted ? "Corrupted: yes" : "Corrupted: no";
        _free = draft.Free;
        if (_customShown != draft.Free)
        {
            _customShown = draft.Free;
            foreach (IUiControl control in _customControls) control.Visible = draft.Free;
            Caption("", Theme.TextMuted);
            if (_propsGroup is not null)
                UiPlace.At(_propsGroup, 24f, ItemCardFlow.PropertiesTop(draft.Free), WindowLayout.Current.PreviewWidth, ItemCardFlow.PropertiesHeight,
                    WindowLayout.Current.PreviewPanel, WindowLayout.PanelHeight);
            Render();
        }
        ShowFlags();
        if (_vestigialCaption is not null)
        {
            _vestigialCaption.Text = draft.Vestigial ? "Vestigial: yes" : "Vestigial: no";
            _vestigialCaption.ForegroundColor = draft.Vestigial ? FoulbornColours.Vestigial : Theme.Text;
        }
        if (_foulbornCaption is not null)
        {
            _foulbornCaption.Text = draft.ForceFoulborn switch { true => "Foulborn: yes", false => "Foulborn: no", _ => "Foulborn: auto" };
            _foulbornCaption.ForegroundColor = draft.WillBeFoulborn ? FoulbornColours.Mutated : Theme.Text;
        }
        if (_volatileCaption is not null)
        {
            _volatileCaption.Text = draft.Volatile ? "Volatile: on" : "Volatile: off";
            _volatileCaption.ForegroundColor = draft.Volatile ? FoulbornColours.Corrupted : Theme.Text;
        }
    }

    /// <summary>Info on the Sockets row: what the letters mean and how to link them, over the item card, until it is
    /// clicked again or the typed modifiers' result takes the place.</summary>
    private void ToggleSocketsInfo()
    {
        bool show = !_socketsInfo;
        _notes.Clear();
        _socketsInfo = show;
        if (show)
        {
            _notes.Add((new ListRow(SocketInput.Help.Title, Theme.Gold, Header: true, Selectable: false), null));
            foreach (TooltipLine line in SocketInput.Help.Sections.SelectMany(s => s.Lines))
                foreach (string part in Wrap(line.Text, narrow: true))
                    _notes.Add((new ListRow(part, line.Color ?? Theme.Text, Selectable: false), null));
            _notes.Add((Divider, null));
        }
        Render();
    }

    /// <summary>What became of the typed modifiers: a line over the box, and over the item each one not added, with why
    /// and what may have been meant (clicking that puts it in the box).</summary>
    public void CustomResult(string text, string colour, IReadOnlyList<FbTextMod> problems)
    {
        Caption(text, colour);
        _notes.Clear();
        _socketsInfo = false;
        foreach (FbTextMod p in problems)
        {
            foreach (string part in Wrap($"{p.Line}: {p.Problem}", narrow: true))
                _notes.Add((new ListRow(part, Theme.Error, Selectable: false), null));
            foreach (string s in p.Suggestions)
                _notes.Add((new ListRow(TextFit.FitLine("> " + s, _list.CardTextWidth(scrolls: true), ItemCardFlow.CharWidth), Theme.Gold, Header: true,
                    Tooltip: () => TooltipContent.FromLines("Click to put it in the box", [new TooltipLine(s, Theme.Text)])), s));
        }
        if (_notes.Count > 0) _notes.Add((Divider, null));
        Render();
    }

    private void Caption(string text, string colour) =>
        UiBits.Set(_customCaption, text.Length > 0 ? text : _free ? CustomHint : CustomOff, WindowLayout.Current.PreviewWidth, TextFit.Small,
            text.Length > 0 ? colour : Theme.TextMuted);

    /// <summary>Puts a modifier of the item in the box, to change it there.</summary>
    public void StartEdit(string text)
    {
        _editing = true;
        _editSeen = false;
        TextBoxText.Write(_customBox, text);
        if (_customAddCaption is not null) _customAddCaption.Text = "Save";
        Caption("Change it, then Save. Click it again to cancel.", Theme.Gold);
    }

    /// <summary>The box adds modifiers again, empty.</summary>
    public void StopEdit()
    {
        if (!_editing) return;
        _editing = false;
        ClearCustom();
        if (_customAddCaption is not null) _customAddCaption.Text = "Add";
        Caption("", Theme.TextMuted);
    }

    /// <summary>Empties the box (its modifier is on the item).</summary>
    public void ClearCustom() => TextBoxText.Write(_customBox, "");

    /// <summary>Makes the item's lines, given whether they are beside a scrollbar (and so narrower).</summary>
    private Func<bool, List<(ListRow Row, int Mod)>> _bodyOf = _ => [];

    private void SetBody(Func<bool, IEnumerable<ListRow>> rows) => SetBody(narrow => [.. rows(narrow).Select(r => (r, -1))]);

    private void SetBody(Func<bool, List<(ListRow Row, int Mod)>> rows)
    {
        _bodyOf = rows;
        Render();
    }

    /// <summary>The line between two parts of the item.</summary>
    private static readonly ListRow Divider = new("", Theme.TextFaint, Selectable: false, Rule: true);

    /// <summary>The card's lines, and the card and what is under it fitted to them.</summary>
    private void Render()
    {
        WindowLayout at = WindowLayout.Current;
        // The lines are wrapped to the list's width.
        _list.SetSize(ListWidth, ItemCardFlow.Row);
        // Whether the card scrolls is known only with every line wrapped: wrapped again beside the scrollbar if it does.
        _body = _bodyOf(false);
        if (ItemCardFlow.For(_notes.Count + _body.Count, _hasProps, _free, _whole).Scrolls) _body = _bodyOf(true);
        ItemCardFlow flow = ItemCardFlow.For(_notes.Count + _body.Count, _hasProps, _free, _whole);
        float left = ItemCardFlow.Left(at, _whole);
        void Put(IUiControl? control, float x, float y, float width, float height)
        {
            if (control is not null) UiPlace.At(control, x, y, width, height, at.PreviewPanel, WindowLayout.PanelHeight);
        }
        Put(_card, left, ItemCardFlow.Top, CardWidth, flow.Height);
        Put(_propsRule, left + 44f, ItemCardFlow.Top + ItemCardFlow.Header + 38f, CardWidth - 88f, 2f);
        Put(_listHost, left + 4f, flow.ListTop, ListWidth, flow.ListHeight);
        Put(_customGroup, 24f, flow.CustomTop, at.PreviewWidth, ItemCardFlow.CustomHeight(free: true));
        if (_propsRule is not null) _propsRule.Visible = _hasProps;
        _list.SetSize(ListWidth, flow.ListHeight);
        _list.SetRows([.. _notes.Select(n => n.Row), .. _body.Select(b => b.Row)]);
    }

    /// <summary>A text over as many of the card's lines as it needs.</summary>
    private IReadOnlyList<string> Wrap(string text, bool narrow) =>
        TextFit.WrapLine(text, _list.CardTextWidth(narrow), ItemCardFlow.CharWidth);

    /// <summary>The level and quality line, each number in its own colour, centred under the name.</summary>
    private void ShowProps(FbItemPreview? preview)
    {
        _hasProps = preview is not null;
        string[] texts = preview is null ? [] : ["Item Level:", $"{preview.ItemLevel}", "Quality:", $"+{preview.Quality}%"];
        string[] colours = [FoulbornColours.Property, Theme.Text, FoulbornColours.Property, FoulbornColours.Modifier];
        float[] gaps = [8f, 24f, 8f, 0f];
        float[] widths = [.. texts.Select(t => TextFit.LineWidth(t, "SmallNormal") + 6f)];
        WindowLayout at = WindowLayout.Current;
        float x = ItemCardFlow.Left(at, _whole) + (CardWidth - widths.Sum() - gaps.Sum()) / 2f;
        for (int i = 0; i < _props.Length; i++)
        {
            if (_props[i] is not { } label) continue;
            label.Visible = i < texts.Length;
            if (i >= texts.Length) continue;
            UiPlace.At(label, x, ItemCardFlow.Top + ItemCardFlow.Header + 4f, widths[i], 34f, at.PreviewPanel, WindowLayout.PanelHeight);
            label.Text = texts[i];
            label.ForegroundColor = colours[i];
            x += widths[i] + gaps[i];
        }
    }

    public void SetGenerating(bool busy)
    {
        if (_generateCaption is not null) _generateCaption.Text = busy ? "Generating..." : "Generate item";
    }

    public void Status(string text, string colour) => UiBits.Set(_status, text, WindowLayout.Current.PreviewWidth, TextFit.Small, colour);

    /// <summary>The item exactly as the server built it.</summary>
    public void Show(FbItemPreview preview)
    {
        _preview = preview;
        string rarityColour = FoulbornColours.ForRarity(preview.Rarity);
        // Without "Foulborn": the card says that at its end, as the game does.
        ShowHeader(preview.Name, preview.BaseName, rarityColour);
        ShowProps(preview);
        var flags = new List<string>();
        if (preview.Foulborn) flags.Add("Foulborn");
        if (preview.Vestigial) flags.Add("Vestigial");
        foreach (string state in preview.States ?? []) flags.Add(char.ToUpperInvariant(state[0]) + state[1..]);
        if (!string.IsNullOrEmpty(preview.Sockets)) flags.Add(preview.Sockets);
        if (preview.Fractured > 0) flags.Add($"{preview.Fractured} fractured");
        if (preview.Corrupted) flags.Add("Corrupted");
        // Editing the held item: what it keeps that the code does not carry (last: the line may be cut, its tooltip is whole).
        if (preview.Kept is { Count: > 0 } kept) flags.Add("Keeps " + string.Join(", ", kept));
        SetBody(narrow => Body(preview, flags, narrow));
    }

    /// <summary>The card's lines: implicits, explicits and what the item is, with a rule between the parts.</summary>
    private List<(ListRow Row, int Mod)> Body(FbItemPreview preview, List<string> flags, bool narrow)
    {
        var rows = new List<(ListRow Row, int Mod)>();
        void Part(IEnumerable<(ListRow, int)> part)
        {
            var lines = part.ToList();
            if (lines.Count == 0) return;
            if (rows.Count > 0) rows.Add((Divider, -1));
            rows.AddRange(lines);
        }
        Part(preview.Implicits.SelectMany(line => Rows(line, narrow).Select(r => (r, line.Mod))));
        // The Crucible modifiers are a part of their own, as in their view.
        foreach (bool crucible in new[] { false, true })
            Part(preview.Explicits.Where(line => line.Kind == "crucible" == crucible).SelectMany(line => Rows(line, narrow).Select(r => (r, line.Mod))));
        if (rows.Count == 0) rows.Add((new ListRow("No modifiers", Theme.TextFaint, Selectable: false), -1));
        Part(flags.SelectMany(flag => TextFit.WrapLine(flag, _list.CardTextWidth(narrow), TextFit.SmallCaps)
            .Select(text => (new ListRow(text, FlagColour(flag), Selectable: false, Caps: true), -1))));
        return rows;
    }

    private static string FlagColour(string flag) => flag switch
    {
        "Corrupted" => FoulbornColours.Corrupted,
        "Foulborn" => FoulbornColours.Mutated,
        "Vestigial" => FoulbornColours.Vestigial,
        _ => Theme.TextMuted,
    };

    /// <summary>Why the server will not build the spec, and under that the modifiers it was asked for, so the item can
    /// still be read and changed here.</summary>
    /// <param name="mods">The spec's modifiers, in its order.</param>
    public void ShowErrors(IReadOnlyList<string> errors, IReadOnlyList<DraftMod> mods)
    {
        _preview = null;
        _refused = [.. mods];
        ShowProps(null);
        // Each reason wrapped over as many rows as it needs, so none is cut.
        SetBody(narrow =>
        {
            var rows = new List<(ListRow Row, int Mod)>
            {
                (new ListRow("Not allowed", Theme.Error, Selectable: false, Caps: true), -1),
                (Divider, -1),
            };
            rows.AddRange(errors.SelectMany(e => Wrap(e, narrow).Select(part => (new ListRow(part, Theme.Error, Selectable: false,
                Tooltip: () => TooltipContent.FromLines("Not allowed", [new TooltipLine(e, Theme.Text)])), -1))));
            foreach (IReadOnlyList<FbPreviewLine> part in RefusedItem.Parts(_refused))
            {
                rows.Add((Divider, -1));
                rows.AddRange(part.SelectMany(line => Rows(line, narrow).Select(r => (r, line.Mod))));
            }
            return rows;
        });
    }

    public void Clear(string message)
    {
        _preview = null;
        _refused = [];
        ShowHeader("No item yet", "", Theme.TextMuted);
        ShowProps(null);
        SetBody(narrow => Wrap(message, narrow).Select(part => new ListRow(part, Theme.TextFaint, Selectable: false)));
    }

    public void OnFrame(float deltaSeconds)
    {
        _itemLevel.OnFrame(deltaSeconds);
        _quality.OnFrame(deltaSeconds);
        if (_free) _sockets.OnFrame(deltaSeconds);
        if (_editing)
        {
            if (TextBoxText.Read(_customBox).Length > 0) _editSeen = true;
            else if (_editSeen) EditEmptied?.Invoke();
        }
        _list.OnFrame();
    }

    private void ApplyProperties()
    {
        if (!int.TryParse(_itemLevel.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int level) || level is < 1 or > 100)
        {
            Status("Item level is a whole number from 1 to 100.", Theme.Error);
            return;
        }
        if (!int.TryParse(_quality.Text.Length == 0 ? "0" : _quality.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int quality)
            || quality < 0 || quality > MaxQuality)
        {
            Status($"Quality is a whole number from 0 to {MaxQuality}.", Theme.Error);
            return;
        }
        PropertiesApplied?.Invoke(level, quality);
    }

    /// <summary>The Sockets box read as a layout; a layout no item can have shows why instead.</summary>
    private void ApplySockets()
    {
        if (SocketInput.Read(_sockets.Text, out string? error) is { } layout) SocketsApplied?.Invoke(layout);
        else Status(error ?? "Those are not sockets.", Theme.Error);
    }

    private int MaxQuality => _free ? FoulbornProtocol.MaxFreeQuality : FoulbornProtocol.MaxQuality;

    private static string Title(FbItemPreview preview) =>
        preview.Foulborn && preview.Rarity == "unique" ? $"Foulborn {preview.Name}" : preview.Name;

    /// <summary>One modifier line of the item, wrapped over as many rows as it needs (the preview cuts nothing).</summary>
    private IEnumerable<ListRow> Rows(FbPreviewLine line, bool narrow) =>
        Wrap(line.Text, narrow).Select(part => new ListRow(part, FoulbornColours.ForKind(line.Kind), Selectable: Clickable(line), Header: true,
            Tooltip: () => TooltipContent.FromLines(KindName(line.Kind), [new TooltipLine(line.Text, FoulbornColours.ForKind(line.Kind)),
                .. Clickable(line) ? new[] { new TooltipLine(line.Kind == "crucible" ? "Click to open its Crucible slot" : "Click to change it", Theme.TextMuted) } : []])));

    /// <summary>Free mode changes any modifier as text; a Crucible one opens its slot in either mode.</summary>
    private bool Clickable(FbPreviewLine line) => line.Mod >= 0 && (_free || line.Kind == "crucible");

    private static string KindName(string kind) => kind switch
    {
        "mutated" => "Foulborn (mutated) modifier",
        "fractured" => "Fractured modifier",
        "empowered" => "Empowered modifier",
        "volatile" => "Changed by the Volatile Vaal Orb (past its roll)",
        "unique_implicit" => "Unique implicit",
        "corrupted_implicit" => "Corruption implicit",
        "eldritch_implicit" => "Eldritch implicit (Searing Exarch / Eater of Worlds)",
        "implicit" => "Implicit modifier",
        "enchant" => "Enchantment",
        "scourge" => "Scourge modifier",
        "crucible" => "Crucible modifier",
        _ => "Modifier",
    };

    /// <summary>Import waits for a second click (the paste runs chat commands): its button says so.</summary>
    public void SetImportArmed(bool armed)
    {
        if (_importCaption is not null) _importCaption.Text = armed ? "Confirm" : "Import";
    }

    /// <summary>The whole item as a native item tooltip (title in the rarity's colour, sections as the game splits them).</summary>
    private static TooltipContent WholeTooltip(FbItemPreview p)
    {
        var sections = new List<TooltipSection>
        {
            new([new TooltipLine(p.BaseName, FoulbornColours.ForRarity(p.Rarity), Centered: true),
                 new TooltipLine($"Item Level: {p.ItemLevel}{(p.Quality > 0 ? $"   Quality: +{p.Quality}%" : "")}", FoulbornColours.Property, Centered: true)],
                PrependSeparator: false),
        };
        if (p.Implicits.Count > 0)
            sections.Add(new TooltipSection([.. p.Implicits.Select(l => new TooltipLine(l.Text, FoulbornColours.ForKind(l.Kind), Centered: true))]));
        if (p.Explicits.Count > 0)
            sections.Add(new TooltipSection([.. p.Explicits.Select(l => new TooltipLine(l.Text, FoulbornColours.ForKind(l.Kind), Centered: true))]));
        var tail = new List<TooltipLine>();
        if (p.Foulborn) tail.Add(new TooltipLine("Foulborn", FoulbornColours.Mutated, Centered: true));
        if (p.Vestigial) tail.Add(new TooltipLine("Vestigial", FoulbornColours.Vestigial, Centered: true));
        if (p.Corrupted) tail.Add(new TooltipLine("Corrupted", FoulbornColours.Corrupted, Centered: true));
        if (tail.Count > 0) sections.Add(new TooltipSection(tail));
        ItemRarity rarity = p.Rarity switch { "unique" => ItemRarity.Unique, "rare" => ItemRarity.Rare, "magic" => ItemRarity.Magic, _ => ItemRarity.Normal };
        return new TooltipContent(Title(p), sections, FoulbornColours.ForRarity(p.Rarity), rarity);
    }

    public void Dispose()
    {
        foreach (IDisposable tooltip in _tooltips) tooltip.Dispose();
        _tooltips.Clear();
        _art.Dispose();
        CustomTyped = null;
        CustomPasteClicked = null;
        ModClicked = null;
        EditEmptied = null;
        GenerateClicked = null;
        RefreshClicked = null;
        ResetClicked = null;
        CorruptToggled = null;
        VolatileToggled = null;
        VestigialToggled = null;
        ImportClicked = null;
        ExportClicked = null;
        HeldClicked = null;
        FoulbornToggled = null;
        PropertiesApplied = null;
        SocketsApplied = null;
        RarityChanged = null;
        _list.Dispose();
    }
}
