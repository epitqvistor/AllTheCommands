using System.Globalization;
using DualMod.AllTheCommands.Client.Ui;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Foulborn;

/// <summary>
/// The right column. The preview is never drawn from the window's own state: it is the item the server built from the
/// spec with the game's own code (a build that is not given), worded from the game's stat descriptions, so it shows
/// what Generate will give. While the server refuses the spec, its reasons show instead. Below it: item level, quality,
/// rarity (bases), corruption, and Generate.
/// </summary>
public sealed class ItemPreviewPanel : IDisposable
{
    private static float ListWidth => WindowLayout.Current.PreviewList;
    private static readonly string[] Rarities = ["Rare", "Magic", "Normal"];
    // Free mode also makes a base unique; the rules refuse that, so "Unique" is offered only there.
    private static readonly string[] FreeRarities = [.. Rarities, "Unique"];
    private bool _uniqueOffered, _refillingRarity;

    private readonly IClientContext _context;
    private readonly ILabel? _volatileCaption, _vestigialCaption, _foulbornCaption, _importCaption;
    private readonly IUiControl? _volatileButton, _vestigialButton, _foulbornButton;
    private bool _free;
    private readonly ScrollingList _list;
    private readonly ILabel? _name, _base, _props, _flags, _status, _corruptCaption, _generateCaption;
    private readonly PolledTextBox _itemLevel, _quality;
    private readonly IComboBox _rarity;
    private readonly IUiControl? _rarityHost;
    private readonly List<IDisposable> _tooltips = [];
    private const int ListRows = 15;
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
    private IReadOnlyList<(ListRow Row, int Mod)> _body = [];
    private readonly ILabel? _customAddCaption;
    /// <summary>The box holds a modifier of the item, to change it; <c>_editSeen</c> once its text has shown there.</summary>
    private bool _editing, _editSeen;
    private FbItemPreview? _preview;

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
    public event Action<string>? RarityChanged;

    public ItemPreviewPanel(IClientContext context, IUiWindow layout)
    {
        _context = context;
        _name = layout.Find<ILabel>("preview_name");
        _base = layout.Find<ILabel>("preview_base");
        _props = layout.Find<ILabel>("preview_props");
        _flags = layout.Find<ILabel>("preview_flags");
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
        _rarity = UiBits.Combo(context.Game.Ui, layout.Require<IUiControl>("rarity_host"), "atc_fb_rarity_combo", WindowLayout.Current.PreviewHalf, 36f, Rarities);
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
        On("code_import_button", () => ImportClicked?.Invoke());
        On("code_export_button", () => ExportClicked?.Invoke());
        On("code_held_button", () => HeldClicked?.Invoke());
        On("foulborn_button", () => FoulbornToggled?.Invoke());
        On("apply_props_button", ApplyProperties);

        // The whole item as one native tooltip, in the game's unique/rare frame, over the name plate.
        if (layout.Find<IUiControl>("preview_header") is { } header)
            _tooltips.Add(PanelTooltip.Attach(header, () => _preview is null ? null : WholeTooltip(_preview)));

        _customBox = layout.Require<ITextBox>("custom_box");
        _list = new ScrollingList(context, layout.Require<IUiControl>("preview_list_host"), "atc_fb_prev", ListWidth, ListRows * Theme.RowHeight);
        _list.RowSelected += i =>
        {
            if (i >= 0 && i < _notes.Count)
            {
                if (_notes[i].Text is { } text) TextBoxText.Write(_customBox, text);
                return;
            }
            int row = i - _notes.Count;
            if (_preview is { } shown && row >= 0 && row < _body.Count && _body[row].Mod is >= 0 and var mod)
                ModClicked?.Invoke(mod, string.Join(" / ", shown.Implicits.Concat(shown.Explicits).Where(l => l.Mod == mod).Select(l => l.Text)));
        };
        _customCaption = layout.Find<ILabel>("custom_caption");
        foreach (string id in new[] { "custom_box", "custom_box_edge", "custom_add_button", "custom_paste_button" })
            if (layout.Find<IUiControl>(id) is { } control) _customControls.Add(control);
        _customAddCaption = UiBits.CaptionOf(layout, "custom_add_button");
        _customBox.MaxLength = ModTextLines.MaxLength;
        void Typed() => CustomTyped?.Invoke(TextBoxText.Read(_customBox).Trim());
        _customBox.Submitted += _ => Typed();
        On("custom_add_button", Typed);
        On("custom_paste_button", () => CustomPasteClicked?.Invoke());
        Clear("Choose a unique or a base to begin.");
    }

    /// <summary>Shows the draft's level, quality, rarity and corruption in their controls.</summary>
    public void ShowDraft(FoulbornDraft draft)
    {
        _itemLevel.Write(draft.ItemLevel.ToString(CultureInfo.InvariantCulture));
        _quality.Write(draft.Quality.ToString(CultureInfo.InvariantCulture));
        if (_rarityHost is not null) _rarityHost.Visible = draft.Mode == FoulbornMode.Base;
        string[] rarities = draft.Free ? FreeRarities : Rarities;
        if (_uniqueOffered != draft.Free)
        {
            _uniqueOffered = draft.Free;
            _refillingRarity = true;
            try { UiBits.Refill(_rarity, rarities, null); }
            finally { _refillingRarity = false; }
        }
        int rarity = Array.FindIndex(rarities, r => r.Equals(draft.Rarity, StringComparison.OrdinalIgnoreCase));
        if (rarity >= 0 && _rarity.SelectedIndex != rarity) _rarity.SelectedIndex = rarity;
        if (_volatileButton is not null) _volatileButton.Visible = draft.Mode == FoulbornMode.Unique;
        if (_corruptCaption is not null) _corruptCaption.Text = draft.Corrupted ? "Corrupted: yes" : "Corrupted: no";
        // Vestigial and Foulborn by hand exist only in free mode.
        _free = draft.Free;
        if (_customShown != draft.Free)
        {
            _customShown = draft.Free;
            foreach (IUiControl control in _customControls) control.Visible = draft.Free;
            Caption("", Theme.TextMuted);
        }
        if (_vestigialButton is not null) _vestigialButton.Visible = draft.Free;
        if (_foulbornButton is not null) _foulbornButton.Visible = draft.Free;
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

    /// <summary>What became of the typed modifiers: a line over the box, and over the item each one not added, with why
    /// and what may have been meant (clicking that puts it in the box).</summary>
    public void CustomResult(string text, string colour, IReadOnlyList<FbTextMod> problems)
    {
        Caption(text, colour);
        _notes.Clear();
        foreach (FbTextMod p in problems)
        {
            foreach (string part in TextFit.Wrap($"{p.Line}: {p.Problem}", _list.RowChars))
                _notes.Add((new ListRow(part, Theme.Error, Selectable: false), null));
            foreach (string s in p.Suggestions)
                _notes.Add((new ListRow("> " + s, Theme.Gold,
                    Tooltip: () => TooltipContent.FromLines("Click to put it in the box", [new TooltipLine(s, Theme.Text)])), s));
        }
        if (_notes.Count > 0) _notes.Add((new ListRow(new string('-', Math.Min(44, _list.RowChars)), Theme.TextFaint, Selectable: false), null));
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

    private void SetBody(IReadOnlyList<ListRow> rows) => SetBody([.. rows.Select(r => (r, -1))]);

    private void SetBody(IReadOnlyList<(ListRow Row, int Mod)> rows)
    {
        _body = rows;
        Render();
    }

    private void Render() => _list.SetRows([.. _notes.Select(n => n.Row), .. _body.Select(b => b.Row)]);

    public void SetGenerating(bool busy)
    {
        if (_generateCaption is not null) _generateCaption.Text = busy ? "GENERATING..." : "GENERATE ITEM";
    }

    public void Status(string text, string colour) => UiBits.Set(_status, text, WindowLayout.Current.PreviewWidth, TextFit.Small, colour);

    /// <summary>The item exactly as the server built it.</summary>
    public void Show(FbItemPreview preview)
    {
        _preview = preview;
        string rarityColour = FoulbornColours.ForRarity(preview.Rarity);
        UiBits.Set(_name, Title(preview), WindowLayout.Current.PreviewWidth, TextFit.Normal * 1.3f, rarityColour, tip: false);
        UiBits.Set(_base, preview.BaseName, WindowLayout.Current.PreviewWidth, TextFit.Normal, rarityColour, tip: false);
        string quality = preview.Quality > 0 ? $" | Quality +{preview.Quality}%" : "";
        UiBits.Set(_props, $"Item Level {preview.ItemLevel}{quality}", WindowLayout.Current.PreviewWidth, TextFit.Small, FoulbornColours.Property, tip: false);
        var flags = new List<string>();
        if (preview.Foulborn) flags.Add("Foulborn");
        if (preview.Vestigial) flags.Add("Vestigial");
        foreach (string state in preview.States ?? []) flags.Add(char.ToUpperInvariant(state[0]) + state[1..]);
        if (!string.IsNullOrEmpty(preview.Sockets)) flags.Add(preview.Sockets);
        if (preview.Fractured > 0) flags.Add($"{preview.Fractured} fractured");
        if (preview.Corrupted) flags.Add("Corrupted");
        // Editing the held item: what it keeps that the code does not carry (last: the line may be cut, its tooltip is whole).
        if (preview.Kept is { Count: > 0 } kept) flags.Add("Keeps " + string.Join(", ", kept));
        UiBits.Set(_flags, string.Join("  -  ", flags), WindowLayout.Current.PreviewWidth, TextFit.SmallCaps,
            preview.Corrupted && !preview.Foulborn ? FoulbornColours.Corrupted : FoulbornColours.Mutated);

        var rows = new List<(ListRow Row, int Mod)>();
        foreach (FbPreviewLine line in preview.Implicits)
            rows.AddRange(Rows(line).Select(r => (r, line.Mod)));
        if (preview.Implicits.Count > 0 && preview.Explicits.Count > 0)
            rows.Add((new ListRow(new string('-', Math.Min(44, _list.RowChars)), Theme.TextFaint, Selectable: false), -1));
        foreach (FbPreviewLine line in preview.Explicits)
            rows.AddRange(Rows(line).Select(r => (r, line.Mod)));
        if (preview.Corrupted)
            rows.Add((new ListRow("Corrupted", FoulbornColours.Corrupted, Selectable: false), -1));
        if (rows.Count == 0) rows.Add((new ListRow("No modifiers", Theme.TextFaint, Selectable: false), -1));
        SetBody(rows);
    }

    /// <summary>Why the server will not build the spec, one reason per row.</summary>
    public void ShowErrors(IReadOnlyList<string> errors)
    {
        _preview = null;
        UiBits.Set(_flags, "This item cannot be made as it is", WindowLayout.Current.PreviewWidth, TextFit.SmallCaps, Theme.Error);
        // Each reason wrapped over as many rows as it needs, so none is cut.
        SetBody([.. errors.SelectMany(e => TextFit.Wrap(e, _list.RowChars).Select(part => new ListRow(part, Theme.Error, Selectable: false,
            Tooltip: () => TooltipContent.FromLines("Not allowed", [new TooltipLine(e, Theme.Text)]))))]);
    }

    public void Clear(string message)
    {
        _preview = null;
        UiBits.Set(_name, "", WindowLayout.Current.PreviewWidth, TextFit.Normal, tip: false);
        UiBits.Set(_base, "", WindowLayout.Current.PreviewWidth, TextFit.Normal, tip: false);
        UiBits.Set(_props, "", WindowLayout.Current.PreviewWidth, TextFit.Small, tip: false);
        UiBits.Set(_flags, "", WindowLayout.Current.PreviewWidth, TextFit.Small);
        SetBody([.. TextFit.Wrap(message, _list.RowChars).Select(part => new ListRow(part, Theme.TextFaint, Selectable: false))]);
    }

    public void OnFrame(float deltaSeconds)
    {
        _itemLevel.OnFrame(deltaSeconds);
        _quality.OnFrame(deltaSeconds);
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

    private int MaxQuality => _free ? FoulbornProtocol.MaxFreeQuality : FoulbornProtocol.MaxQuality;

    private static string Title(FbItemPreview preview) =>
        preview.Foulborn && preview.Rarity == "unique" ? $"Foulborn {preview.Name}" : preview.Name;

    /// <summary>One modifier line of the item, wrapped over as many rows as it needs (the preview cuts nothing).</summary>
    private IEnumerable<ListRow> Rows(FbPreviewLine line) =>
        TextFit.Wrap(line.Text, _list.RowChars).Select(part => new ListRow(part, FoulbornColours.ForKind(line.Kind), Selectable: _free && line.Mod >= 0, Header: true,
            Tooltip: () => TooltipContent.FromLines(KindName(line.Kind), [new TooltipLine(line.Text, FoulbornColours.ForKind(line.Kind)),
                .. _free && line.Mod >= 0 ? new[] { new TooltipLine("Click to change it", Theme.TextMuted) } : []])));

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
        RarityChanged = null;
        _list.Dispose();
    }
}
