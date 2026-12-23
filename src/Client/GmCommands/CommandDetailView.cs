using DualMod.AllTheCommands.Client.Net;
using DualMod.AllTheCommands.Client.Ui;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.GmCommands;

/// <summary>
/// The GM Commands tab right of the command list. The middle column has the chosen command's name, usage and
/// description, one editor per parameter (text box, switch or combo box), the command line as it will run, the result
/// and the Execute button with its confirmation and busy states. The right column has the server's suggestions for a
/// lookup parameter, or for any other command the quick list (see <see cref="QuickAccess"/>).
/// </summary>
public sealed class CommandDetailView : IDisposable
{
    public const int SlotCount = 6;
    public const int DescriptionLines = 3;
    /// <summary>The note's lines (gen_ui.py: warning_line_{i}).</summary>
    public const int WarningLines = 5;
    // Widths of the labels in GmCommandsTab.ui, in .ui units: every text set at runtime is fitted to them (TextFit).
    private static float TextWidth => WindowLayout.Current.DetailWidth;
    private static float ParamInputWidth => WindowLayout.Current.ParamWidth;
    /// <summary>gen_ui.py: param_label_{i} and param_hint_{i} end 20 before the editor.</summary>
    private static float ParamLabelWidth => WindowLayout.Current.ParamLabelWidth - 20f;
    /// <summary>A number's box.</summary>
    private const float NumberWidth = 232f;
    private static float SuggestionsWidth => WindowLayout.Current.SuggestionList;
    /// <summary>The suggestion list's rows on a page (gen_ui.py: suggestions_host).</summary>
    public const int SuggestionRows = 16;
    /// <summary>The suggestions on screen when they scroll: down to where the pager ends.</summary>
    public const int ScrolledRows = 18;
    /// <summary>gen_ui.py: suggestions_host.</summary>
    public const float SuggestionsTop = 188f;
    /// <summary>The quick list's rows on screen (gen_ui.py: quick_host).</summary>
    public const int QuickListRows = 19;
    private const float SuggestionsHeight = SuggestionRows * Theme.TallRowHeight;
    private static float SuggestionsCaptionWidth => SuggestionsSourceWidth - 200f;
    /// <summary>The suggestions' drop-down for items, with what each choice asks the server for.</summary>
    private static readonly (string Text, string Filter)[] Filters =
        [("All items", ""), ("Uniques", AllTheCommandsProtocol.UniqueValues), ("Base items", AllTheCommandsProtocol.BaseValues)];
    private static float SuggestionsSourceWidth => WindowLayout.Current.SideWidth;
    private static int DescriptionWidth => TextFit.Chars(TextWidth, TextFit.Normal);
    private static int WarningWidth => TextFit.Chars(TextWidth, TextFit.Small);
    private const float ConfirmWindow = 4f;
    private const float LookupDelay = 0.3f;
    // The unique roll editor (unique and radius jewels): one row per modifier, up to two editable values each.
    private const int RollRows = 10;
    private const int RollValuesPerRow = 2;
    private static float RollLabelWidth => TextWidth - 190f;
    // With one box (at the right edge) the text may run up to it: roll_label is this wide in GmCommandsTab.ui.
    private static float RollOneBoxLabelWidth => TextWidth - 96f;
    private static float RollFullWidth => TextWidth;
    private const float RollsDelay = 0.4f;
    // The long-text preview under a ParamSpec.Preview parameter: preview_line_* in GmCommandsTab.ui.
    public const int PreviewLines = 17;
    private static float PreviewLineWidth => TextWidth - 16f;
    private const float RollRowHeight = 36f;

    private readonly IClientContext _context;
    private readonly CommandClient _client;
    private readonly MainWindow _main;
    private readonly ILabel _category, _title, _paramsCaption, _result, _executeLabel, _suggestionsCaption;
    private readonly ILabel[] _description = new ILabel[DescriptionLines];
    private readonly ILabel[] _warning = new ILabel[WarningLines];
    private readonly ParamSlot[] _slots = new ParamSlot[SlotCount];
    private readonly IButton _execute;
    private readonly IUiControl _suggestionsCard, _quickCard;
    private readonly ILabel _suggestionsHint;
    private readonly ITextBox _suggestionsSearch;
    private readonly IUiControl _sourceHost;
    private readonly DropList _source;
    private readonly IUiControl _filterHost;
    private readonly DropList _filter;
    private readonly DropPopup _popup;
    private readonly List<int> _sourceSlots = [];
    private bool _sourceSyncing;
    private string _searchSeen = string.Empty;
    private readonly PagedList _suggestions;
    private readonly List<IDisposable> _tooltips = [];
    private IDisposable? _resultTooltip;
    private readonly string?[] _hintText = new string?[SlotCount];
    // Each choice parameter's pick, kept in managed memory (the combo is native).
    private readonly int[] _choice = new int[SlotCount];
    private readonly PieceLine _usage, _line;
    private readonly IUiControl _usageWell, _lineWell, _chip;
    private readonly ILabel[] _placeholders = new ILabel[SlotCount];
    private readonly ILabel _searchPlaceholder;
    private readonly IUiControl?[] _executeGems = new IUiControl?[2];
    private int _descriptionLines;
    private readonly ILabel?[] _required = new ILabel?[SlotCount];
    private readonly ResultBar _resultBar;
    /// <summary>A choice of at most this many options shows as a switch instead of a drop-down (gen_ui.py: param_switch_{i} has 3).</summary>
    private const int SwitchOptions = 3;
    private readonly SegmentedSwitch[] _switches = new SegmentedSwitch[SlotCount];
    private readonly ILabel _rollsCaption;
    private readonly RollRow[] _rollRows = new RollRow[RollRows];
    private RollsResponse? _rolls;
    private string _rollsSeen = string.Empty;
    private float _rollsDelay = -1f;
    private readonly ILabel _previewCaption, _previewCount;
    private readonly IUiControl _previewPanel, _previewRule, _paramsRule;
    private readonly ILabel[] _previewLines = new ILabel[PreviewLines];
    private int _previewSlot = -1;
    /// <summary>The roll row whose affixes the list on the right shows, or -1 (the list then serves a parameter).</summary>
    private int _affixRow = -1;
    private string _affixSearch = string.Empty;
    private List<int> _affixShown = [];

    /// <summary>Kept while the game runs: closing the window frees this view.</summary>
    private static readonly QuickAccess Quick = new(QuickAccess.DefaultPath);
    private readonly ScrollingList _quick;
    private readonly ILabel[] _quickEmpty = new ILabel[3];
    private readonly IUiControl _quickToggle;
    private readonly ILabel _quickToggleLabel;
    /// <summary>Kept like <see cref="Quick"/>, with the line last sent for each command.</summary>
    private static readonly Dictionary<string, string> Sent = [];
    private static readonly ReplyLog Replies = new();
    private readonly IUiControl _repliesTitle, _repliesRule, _repliesWell;
    private readonly ILabel[] _replyLines = new ILabel[DetailFlow.ReplyLines];
    private bool _resultShown;
    private IReadOnlyList<CommandEntry> _quickRows = [];
    private IReadOnlyList<CommandEntry> _commands = [];
    /// <summary>The quick list's row clicked; opened on the next frame, as that rebuilds the list and frees the row.</summary>
    private int _quickClicked = -1;
    private int _warningLines;
    /// <summary>A command was opened from the quick list.</summary>
    public event Action<CommandEntry>? EntryOpened;

    private CommandEntry? _entry;
    private IReadOnlyList<ValueOption> _suggestionValues = [];
    private readonly HashSet<string> _picked = new(StringComparer.OrdinalIgnoreCase);
    private int _lookupSlot = -1;
    private float _lookupDelay = -1f;
    private float _confirmRemaining;
    private bool _armed;

    public CommandDetailView(IClientContext context, CommandClient client, MainWindow main, IUiControl root)
    {
        _context = context;
        _client = client;
        _main = main;

        _category = root.Require<ILabel>("detail_category");
        _title = root.Require<ILabel>("detail_title");
        _chip = root.Require<IUiControl>("category_chip");
        _usage = new PieceLine(root, "usage_part", 12, TextWidth, DetailFlow.Well);
        _usageWell = root.Require<IUiControl>("usage_well");
        _line = new PieceLine(root, "line_part", 8, TextWidth, DetailFlow.Well);
        _lineWell = root.Require<IUiControl>("line_well");
        _paramsRule = root.Require<IUiControl>("params_caption_rule");
        _paramsCaption = root.Require<ILabel>("params_caption");
        _result = root.Require<ILabel>("result_label");
        _resultBar = new ResultBar(root, "result_bar", TextWidth, TextFit.Normal);
        _repliesTitle = root.Require<IUiControl>("replies_title");
        _repliesRule = root.Require<IUiControl>("replies_title_rule");
        _repliesWell = root.Require<IUiControl>("replies_well");
        for (int i = 0; i < _replyLines.Length; i++) _replyLines[i] = root.Require<ILabel>($"reply_line_{i}");
        _execute = root.Require<IButton>("execute_button");
        _executeLabel = root.Require<ILabel>("execute_label");
        _executeGems[0] = root.Find<IUiControl>("execute_button_gem_left");
        _executeGems[1] = root.Find<IUiControl>("execute_button_gem_right");
        _searchPlaceholder = root.Require<ILabel>("suggestions_placeholder");
        _suggestionsCaption = root.Require<ILabel>("suggestions_caption");
        _suggestionsCard = root.Require<IUiControl>("suggestions_card");
        _suggestionsHint = root.Require<ILabel>("suggestions_hint");
        _quickCard = root.Require<IUiControl>("quick_card");
        _suggestionsSearch = root.Require<ITextBox>("suggestions_search");
        _suggestionsSearch.MaxLength = 64;
        _sourceHost = root.Require<IUiControl>("suggestions_source_host");
        _popup = new DropPopup(context, root);
        _source = new DropList(root, "suggestions_source_host", _popup, SuggestionsSourceWidth);
        _source.SelectionChanged += OnSourceChanged;
        _filterHost = root.Require<IUiControl>("suggestions_filter_host");
        _filter = new DropList(root, "suggestions_filter_host", _popup, SuggestionsSourceWidth, Filters.Select(f => f.Text));
        _filter.SelectionChanged += OnFilterChanged;
        for (int i = 0; i < DescriptionLines; i++)
            _description[i] = root.Require<ILabel>($"desc_line_{i}");
        for (int i = 0; i < WarningLines; i++)
            _warning[i] = root.Require<ILabel>($"warning_line_{i}");

        for (int i = 0; i < SlotCount; i++)
        {
            int index = i;
            IUiControl choiceHost = root.Require<IUiControl>($"param_choice_host_{i}");
            var combo = new DropList(root, $"param_choice_host_{i}", _popup, ParamInputWidth);
            _slots[i] = new ParamSlot(
                root.Require<IUiControl>($"param_row_{i}"),
                root.Require<ILabel>($"param_label_{i}"),
                root.Require<ILabel>($"param_hint_{i}"),
                root.Require<ITextBox>($"param_input_{i}"),
                root.Require<IUiControl>($"param_input_{i}_edge"),
                choiceHost,
                combo);
            // Set in code: the 3.29 .ui parser rejects max_length on a TextBox. ShowEntry sets each parameter's own.
            _slots[i].Input.MaxLength = ParamSpec.DefaultMaxLength;
            // A hint cut to fit shows in full on hover.
            _tooltips.Add(PanelTooltip.Attach(_slots[i].Hint, () => _hintText[index] is { Length: > 0 } hint
                ? TooltipContent.FromLines(_slots[index].Label.Text, [new TooltipLine(hint, Theme.TextMuted)], titleColor: Theme.Gold)
                : null));
            _slots[i].Input.Submitted += _ => { if (EnterKey.RunsCommand(_armed)) OnExecuteClicked(); };
            combo.SelectionChanged += _ => { _choice[index] = combo.SelectedIndex; Disarm(); ShowLine(); };
            _required[i] = root.Find<ILabel>($"param_required_{i}");
            _switches[i] = new SegmentedSwitch(root, $"param_switch_{i}", SwitchOptions, ParamInputWidth, DetailFlow.EditorHeight,
                (WindowLayout.Current.ParamLabelWidth, DetailFlow.EditorTop, TextWidth, DetailFlow.ParameterRow));
            _placeholders[i] = root.Require<ILabel>($"param_placeholder_{i}");
            // Execute reads the (hidden) combo, so the switch moves it too.
            _switches[i].Changed += pick => { _choice[index] = pick; _slots[index].Combo.SelectedIndex = pick; Disarm(); ShowLine(); };
        }

        _rollsCaption = root.Require<ILabel>("rolls_caption");
        for (int i = 0; i < RollRows; i++)
        {
            int index = i;
            var boxes = new ITextBox[RollValuesPerRow];
            var edges = new IUiControl[RollValuesPerRow];
            for (int v = 0; v < RollValuesPerRow; v++)
            {
                boxes[v] = root.Require<ITextBox>($"roll_value_{i}_{v}");
                boxes[v].MaxLength = 8;
                edges[v] = root.Require<IUiControl>($"roll_value_{i}_{v}_edge");
            }
            // A row whose affix can vary shows a button with the chosen affix; it opens the affix list on the right.
            IButton pick = root.Require<IButton>($"roll_pick_{i}");
            pick.Clicked += () => BeginAffixPick(index);
            _rollRows[i] = new RollRow(root.Require<IUiControl>($"roll_row_{i}"), root.Require<ILabel>($"roll_label_{i}"),
                root.Require<ILabel>($"roll_full_{i}"), boxes, edges, pick, root.Require<IUiControl>($"roll_pick_edge_{i}"), root.Require<ILabel>($"roll_pick_text_{i}"),
                root.Require<ILabel>($"roll_pick_arrow_{i}"));
            _tooltips.Add(PanelTooltip.Attach(_rollRows[i].Label, () => RollTooltip(index)));
            _tooltips.Add(PanelTooltip.Attach(_rollRows[i].Full, () => RollTooltip(index)));
            _tooltips.Add(PanelTooltip.Attach(_rollRows[i].Pick, () => RollTooltip(index)));
        }

        _previewCaption = root.Require<ILabel>("preview_caption");
        _previewCount = root.Require<ILabel>("preview_count");
        _previewRule = root.Require<IUiControl>("preview_caption_rule");
        _previewPanel = root.Require<IUiControl>("preview_panel");
        for (int i = 0; i < PreviewLines; i++)
            _previewLines[i] = root.Require<ILabel>($"preview_line_{i}");

        IUiControl suggestionsHost = root.Require<IUiControl>("suggestions_host");
        _suggestions = new PagedList(new ScrollingList(context, suggestionsHost, "atc_suggest", SuggestionsWidth, SuggestionsHeight,
                scrollbarRoom: ScrollingList.PagedRoom, wrap: true, look: RowLook.Tall, fullWhenItFits: true),
            new PagerView(root, "sugg", WindowLayout.Current.SuggestionPager), SuggestionRows,
            new ListPlace(suggestionsHost, 24f, SuggestionsTop, SuggestionsWidth, Theme.TallRowHeight,
                WindowLayout.Current.SidePanel, DetailFlow.PanelHeight, ScrolledRows));
        _suggestions.RowSelected += OnSuggestionSelected;
        _quick = new ScrollingList(context, root.Require<IUiControl>("quick_host"), "atc_quick", SuggestionsWidth,
            QuickListRows * Theme.TallRowHeight, fullWhenItFits: true, look: RowLook.Tall);
        _quick.RowSelected += row => _quickClicked = row;
        for (int i = 0; i < _quickEmpty.Length; i++) _quickEmpty[i] = root.Require<ILabel>($"quick_empty_{i}");
        IButton toggle = root.Require<IButton>("quick_toggle_button");
        toggle.Clicked += ToggleQuick;
        _quickToggle = toggle;
        _quickToggleLabel = root.Require<ILabel>("quick_toggle_label");

        _execute.Clicked += OnExecuteClicked;
        _client.ValuesReceived += OnValuesReceived;
        _client.ExecuteCompleted += OnExecuteCompleted;
        _client.RollsReceived += OnRollsReceived;

        ShowEntry(null);
    }

    public void ShowEntry(CommandEntry? entry)
    {
        _entry = entry;
        _picked.Clear();
        Disarm();
        HideSuggestions();
        SetResult(string.Empty, Theme.TextMuted, []);
        ClearRolls();
        _rollsSeen = string.Empty;
        _rollsDelay = -1f;
        _previewSlot = -1;

        if (entry is null)
        {
            ShowCategory(string.Empty);
            _title.Text = "Choose a command";
            ShowUsage(string.Empty);
            SetDescription("Pick a command on the left. Hover one to read what it does.");
            _paramsCaption.Visible = _paramsRule.Visible = false;
            SetWarning(null);
            foreach (ParamSlot slot in _slots) slot.Row.Visible = false;
            _execute.Visible = false;
            ShowLine();
            Arrange();
            ShowQuick();
            return;
        }

        ShowCategory(entry.Mod.Length > 0 ? $"{entry.Category}: {entry.Mod}" : entry.Category);
        _title.Text = TextFit.Fit(entry.Title, TextWidth, 24f);
        ShowUsage(UsageText.Shown(entry, TextFit.Chars(TextWidth - 60f, TextFit.Normal)));
        SetDescription(entry.Description);
        SetWarning(entry.Warning);
        _paramsCaption.Visible = _paramsRule.Visible = entry.Params.Count > 0;
        _execute.Visible = true;
        UpdateExecuteState();

        for (int i = 0; i < SlotCount; i++)
        {
            ParamSlot slot = _slots[i];
            if (i >= entry.Params.Count)
            {
                slot.Row.Visible = false;
                continue;
            }

            ParamSpec spec = entry.Params[i];
            slot.Row.Visible = true;
            slot.Label.Text = TextFit.Fit(spec.Label, ParamLabelWidth, TextFit.NormalCaps);
            if (_required[i] is { } mark) mark.Visible = !spec.Optional;
            _hintText[i] = spec.Hint;
            // A name without a hint under it is level with its editor; the star is right after the name.
            float nameTop = string.IsNullOrEmpty(spec.Hint) ? 16f : 2f;
            UiPlace.At(slot.Label, 0f, nameTop, ParamLabelWidth, 32f, TextWidth, DetailFlow.ParameterRow);
            if (_required[i] is { } star)
                UiPlace.At(star, Math.Min(ParamLabelWidth - 10f, TextFit.LineWidth(slot.Label.Text, "NormalSC") + 8f), nameTop, 20f, 32f, TextWidth, DetailFlow.ParameterRow);
            slot.Hint.Text = TextFit.Fit(spec.Hint, ParamLabelWidth, TextFit.SmallCaps);
            // A number needs a short box.
            float editor = spec.Kind == ParamKind.Number ? NumberWidth : ParamInputWidth;
            BoxEdge.Place(slot.Input, slot.Edge, WindowLayout.Current.ParamLabelWidth, DetailFlow.EditorTop, editor, DetailFlow.EditorHeight, TextWidth, DetailFlow.ParameterRow);
            _placeholders[i].Visible = false;

            bool isChoice = spec.Kind == ParamKind.Choice;
            slot.Input.Visible = slot.Edge.Visible = !isChoice;
            bool asSwitch = isChoice && spec.Choices.Count is > 1 and <= SwitchOptions;
            slot.ChoiceHost.Visible = isChoice && !asSwitch;
            _switches[i].Visible = asSwitch;
            if (isChoice)
            {
                slot.Combo.ClearItems();
                foreach (ChoiceOption option in spec.Choices)
                    slot.Combo.AddItem(option.Display);
                slot.Combo.SelectedIndex = _choice[i] = spec.Choices.Count > 0 ? 0 : -1;
                if (asSwitch) _switches[i].SetOptions([.. spec.Choices.Select(c => c.Display)], 0);
            }
            else
            {
                slot.Input.MaxLength = spec.MaxLength;
                slot.SetTextSilently(spec.Default ?? string.Empty);
                if (spec.Preview && _previewSlot < 0) _previewSlot = i;
            }
        }

        if (entry.Params.Count > SlotCount)
            _context.Logger.Warn($"/{entry.Name} has {entry.Params.Count} parameters; only {SlotCount} are shown.");

        // With more than one lookup parameter (a cluster jewel's theme and notables) a switch picks whose list is shown.
        _sourceSyncing = true;
        try
        {
            _source.ClearItems();
            _sourceSlots.Clear();
            for (int i = 0; i < entry.Params.Count && i < SlotCount; i++)
            {
                if (entry.Params[i].LookupKind is null) continue;
                _sourceSlots.Add(i);
                _source.AddItem($"Search {entry.Params[i].Label}");
            }
        }
        finally { _sourceSyncing = false; }

        // A lookup parameter shows its catalog's first values straight away.
        int lookup = FirstLookupSlot(entry);
        if (lookup >= 0)
            BeginLookup(lookup, immediately: true);
        ShowLine();
        Arrange();
        ShowQuick();
    }

    /// <summary>The command's category in a small frame as wide as its name.</summary>
    private void ShowCategory(string category)
    {
        _chip.Visible = category.Length > 0;
        _category.Text = category;
        float width = category.Length * TextFit.SmallCaps + 24f;
        foreach (IUiControl part in new[] { _chip, _category })
            UiPlace.At(part, DetailFlow.Inset, 24f, width, 30f, TextWidth + 2 * DetailFlow.Inset, DetailFlow.PanelHeight);
    }

    /// <summary>The commands the server has, for the quick list.</summary>
    public void SetCommands(IReadOnlyList<CommandEntry> commands)
    {
        _commands = commands;
        ShowQuick();
    }

    /// <summary>Fills Quick access: the commands the player put there. The suggestions, when the command has any, are shown
    /// in its place.</summary>
    private void ShowQuick()
    {
        _quickToggle.Visible = _entry is not null;
        _quickToggleLabel.Text = _entry is { } open && Quick.Has(open.Key) ? "Remove from Quick access" : "Add to Quick access";
        _quickRows = Quick.Of(_commands);
        foreach (ILabel line in _quickEmpty) line.Visible = Quick.Names.Count == 0;
        _quick.SetRows([.. _quickRows.Select(entry => new ListRow(entry.Title, entry.Destructive ? Theme.Warning : Theme.Text,
            Tooltip: () => TooltipContent.FromLines(entry.Title,
                [.. UsageText.Wrap(entry.Description, 56, 4).Select(l => new TooltipLine(l, Theme.Text)),
                    new TooltipLine(entry.ShortUsage, Theme.TextMuted)],
                titleColor: Theme.Gold),
            Note: entry.Note))], _quickRows.ToList().FindIndex(e => e.Key == _entry?.Key));
    }

    /// <summary>Puts the open command in Quick access, or takes it out.</summary>
    private void ToggleQuick()
    {
        if (_entry is not { } entry) return;
        bool saved = Quick.Toggle(entry.Key);
        ShowQuick();
        if (!saved) _main.SetStatus(Quick.LastError ?? "Quick access could not be saved.", Theme.Error);
        else _main.SetStatus(Quick.Has(entry.Key) ? $"{entry.Title} is in Quick access." : $"{entry.Title} is no longer in Quick access.");
    }

    /// <summary>Opens the quick list's clicked command. It is not run.</summary>
    private void OpenQuick(int index)
    {
        if (index < 0 || index >= _quickRows.Count) return;
        CommandEntry entry = _quickRows[index];
        ShowEntry(entry);
        EntryOpened?.Invoke(entry);
    }

    /// <summary>Switches the right column between the suggestions and the quick list.</summary>
    private void ShowSuggestions(bool shown)
    {
        _suggestionsCard.Visible = shown;
        _quickCard.Visible = !shown;
        _suggestions.OnScreen = shown;
        _quick.OnScreen = !shown;
    }

    /// <summary>Puts each part of the command under the one before it (see <see cref="DetailFlow"/>).</summary>
    private void Arrange()
    {
        int parameters = Math.Min(_entry?.Params.Count ?? 0, SlotCount);
        int rolls = _rollsCaption.Visible ? Math.Min(_rolls?.Mods.Count ?? 0, RollRows) : -1;
        DetailFlow flow = DetailFlow.Lay(_descriptionLines, parameters, rolls, _warningLines, _previewSlot >= 0);
        void At(IUiControl? control, float top, float height, float left = 0f, float? width = null)
        {
            if (control is not null)
                UiPlace.At(control, DetailFlow.Inset + left, top, width ?? TextWidth, height, TextWidth + 2 * DetailFlow.Inset, DetailFlow.PanelHeight);
        }

        // gen_ui.py: heading, the title 190 wide where a note shares its line.
        At(_paramsCaption, flow.ParametersTitle, 34f);
        At(_paramsRule, flow.ParametersTitle + 38f, 2f);
        for (int i = 0; i < SlotCount; i++)
            At(_slots[i].Row, flow.Parameters + i * DetailFlow.ParameterPitch, DetailFlow.ParameterRow);
        At(_rollsCaption, flow.RollsCaption, 26f);
        for (int i = 0; i < RollRows; i++)
            At(_rollRows[i].Row, flow.Rolls + i * DetailFlow.RollPitch, RollRowHeight);
        for (int i = 0; i < WarningLines; i++)
            At(_warning[i], flow.Warning + i * DetailFlow.WarningLine, DetailFlow.WarningLine);
        At(_previewCaption, flow.PreviewTitle, 34f, width: 190f);
        At(_previewCount, flow.PreviewTitle, 34f, 200f, TextWidth - 200f);
        At(_previewRule, flow.PreviewTitle + 38f, 2f);
        At(_lineWell, flow.Preview, DetailFlow.Well);
        At(_previewPanel, flow.Preview, DetailFlow.TallPreview);
        At(_result, flow.Result, DetailFlow.Bar);
        _resultBar.Place(DetailFlow.Inset, flow.Result, TextWidth, DetailFlow.Bar, TextWidth + 2 * DetailFlow.Inset, DetailFlow.PanelHeight);

        RepliesPlace replies = flow.Replies(_resultShown, execute: _entry is not null);
        _repliesTitle.Visible = _repliesRule.Visible = _repliesWell.Visible = replies.Lines > 0;
        if (replies.Lines == 0) return;
        At(_repliesTitle, replies.Title, 34f);
        At(_repliesRule, replies.Title + 38f, 2f);
        At(_repliesWell, replies.Well, replies.Height);
        float lineWidth = TextWidth - 32f;
        var lines = Replies.Lines(replies.Lines, TextFit.Chars(lineWidth, TextFit.Normal));
        for (int i = 0; i < _replyLines.Length; i++)
        {
            bool empty = lines.Count == 0 && i == 0, used = i < lines.Count || empty;
            _replyLines[i].Visible = used;
            if (!used) continue;
            UiPlace.At(_replyLines[i], 16f, DetailFlow.ReplyInset + i * DetailFlow.ReplyLine, lineWidth, DetailFlow.ReplyLine, TextWidth, replies.Height);
            _replyLines[i].Text = empty ? "Nothing yet. Run a command." : lines[i].Text;
            _replyLines[i].ForegroundColor = empty ? Theme.TextFaint : lines[i].Kind switch
            {
                ReplyKind.Command => Theme.AccentBright,
                ReplyKind.Failed => Theme.Error,
                _ => Theme.Text,
            };
        }
    }

    /// <summary>Shows the chat line Execute sends, or what is missing for it, and the hints in the boxes it leaves room in.</summary>
    private void ShowLine()
    {
        bool tall = _entry is not null && _previewSlot >= 0;
        _previewCaption.Visible = _previewCount.Visible = _previewRule.Visible = _entry is not null;
        _lineWell.Visible = _entry is not null && !tall;
        _previewPanel.Visible = tall;
        if (_entry is not { } entry) return;

        for (int i = 0; i < SlotCount && i < entry.Params.Count; i++)
            _placeholders[i].Visible = entry.Params[i].Kind == ParamKind.Lookup
                && TextFit.LeavesHint(_slots[i].LastText, _placeholders[i].Text, ParamInputWidth);

        if (tall)
        {
            ShowLongText(entry.Params[_previewSlot], _slots[_previewSlot].CurrentText());
            return;
        }
        List<string> values = ParamValues(entry);
        _line.Show([.. CommandLineBuilder.Pieces(entry, values).Select(p => (p.Text, Colour(p.Kind, Theme.TextFaint)))]);
        var (arguments, _) = CommandLineBuilder.Build(entry, values);
        _previewCount.Text = arguments is null ? string.Empty : $"{CommandLineBuilder.ChatLine(entry, arguments).Length} characters";
        _previewCount.ForegroundColor = Theme.TextMuted;
    }

    private static string Colour(UsagePartKind kind, string text = Theme.Text) => kind switch
    {
        UsagePartKind.Command => Theme.AccentBright,
        UsagePartKind.Required => Theme.Changed,
        UsagePartKind.Optional => Theme.TextMuted,
        _ => text,
    };

    /// <summary>The shown command's parameter values (a choice as its index), from managed copies only: safe after the
    /// game freed the controls.</summary>
    public string[] Values() => _entry is { } entry
        ? [.. Enumerable.Range(0, Math.Min(entry.Params.Count, SlotCount)).Select(i =>
            entry.Params[i].Kind == ParamKind.Choice ? _choice[i].ToString(System.Globalization.CultureInfo.InvariantCulture) : _slots[i].LastText)]
        : [];

    /// <summary>Puts <see cref="Values"/> kept from an earlier window back into the shown command's parameters.</summary>
    public void RestoreValues(IReadOnlyList<string> values)
    {
        if (_entry is not { } entry) return;
        for (int i = 0; i < values.Count && i < entry.Params.Count && i < SlotCount; i++)
        {
            if (entry.Params[i].Kind == ParamKind.Choice)
            {
                if (int.TryParse(values[i], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int pick)
                    && pick >= 0 && pick < entry.Params[i].Choices.Count)
                {
                    _slots[i].Combo.SelectedIndex = _choice[i] = pick;
                    _switches[i].Select(pick);
                }
            }
            else
                _slots[i].SetTextSilently(values[i]);
        }
        UpdateExecuteState();
        ShowLine();
    }

    public void OnFrame(float deltaSeconds)
    {
        if (_quickClicked >= 0)
        {
            int clicked = _quickClicked;
            _quickClicked = -1;
            OpenQuick(clicked);
        }
        _suggestions.OnFrame();
        _quick.OnFrame();
        _popup.OnFrame();
        // Before LECE 1.8.0 TextChanged never fires for typed text (see TextBoxText), so the visible boxes are polled.
        if (_entry is { } shown)
        {
            for (int i = 0; i < shown.Params.Count && i < SlotCount; i++)
            {
                if (shown.Params[i].Kind == ParamKind.Choice) continue;
                string now = _slots[i].CurrentText();
                if (now == _slots[i].LastText) continue;
                _slots[i].LastText = now;
                OnInputChanged(i);
            }
        }
        // The roll editor follows the jewel's name, typed or picked from the suggestions.
        if (_entry is { } rollsEntry && HasRolls(rollsEntry))
        {
            string jewel = _slots[0].CurrentText().Trim();
            if (!string.Equals(jewel, _rollsSeen, StringComparison.Ordinal))
            {
                _rollsSeen = jewel;
                ClearRolls();
                Arrange();
                _rollsDelay = jewel.Length > 0 ? RollsDelay : -1f;
            }
            if (_rollsDelay >= 0f)
            {
                _rollsDelay -= deltaSeconds;
                if (_rollsDelay < 0f)
                {
                    _rollsCaption.Text = TextFit.Fit($"Reading the rolls of {jewel}...", RollFullWidth, TextFit.SmallCaps);
                    _rollsCaption.ForegroundColor = Theme.TextMuted;
                    _rollsCaption.Visible = true;
                    Arrange();
                    _client.RequestRolls(jewel);
                }
            }
        }
        if (_affixRow >= 0)
        {
            string search = TextBoxText.Read(_suggestionsSearch);
            _searchPlaceholder.Visible = TextFit.LeavesHint(search, _searchPlaceholder.Text, SuggestionsSourceWidth);
            if (search != _affixSearch)
            {
                _affixSearch = search;
                ShowAffixes();
            }
        }
        else if (_lookupSlot >= 0)
        {
            string search = TextBoxText.Read(_suggestionsSearch);
            _searchPlaceholder.Visible = TextFit.LeavesHint(search, _searchPlaceholder.Text, SuggestionsSourceWidth);
            if (search != _searchSeen)
            {
                _searchSeen = search;
                _lookupDelay = LookupDelay;
            }
        }
        if (_armed)
        {
            _confirmRemaining -= deltaSeconds;
            if (_confirmRemaining <= 0f) Disarm();
        }

        if (_lookupDelay >= 0f)
        {
            _lookupDelay -= deltaSeconds;
            if (_lookupDelay < 0f && _entry is { } entry && _lookupSlot >= 0 && _lookupSlot < entry.Params.Count
                && entry.Params[_lookupSlot].LookupKind is { } kind)
            {
                // The search box above the list wins; empty, the parameter's own text is the query.
                string search = _searchSeen.Trim();
                ParamSpec spec = entry.Params[_lookupSlot];
                string query = search.Length > 0 ? search : LookupQuery(spec, _slots[_lookupSlot].CurrentText()).Trim();
                if (query.Length == 0 && spec.ScopeFrom is int scope && scope >= 0 && scope < SlotCount)
                    query = _slots[scope].CurrentText().Trim();
                _client.RequestValues(kind, query, _filterHost.Visible ? Filters[Math.Clamp(_filter.SelectedIndex, 0, Filters.Length - 1)].Filter : string.Empty);
            }
        }
    }

    private void OnInputChanged(int index)
    {
        Disarm();
        ShowLine();
        if (_entry is { } entry && index < entry.Params.Count && entry.Params[index].Kind == ParamKind.Lookup)
            BeginLookup(index, immediately: false);
    }

    /// <summary>Asks for this slot's suggestions after a short pause (the text is read when the request goes out).</summary>
    private void BeginLookup(int index, bool immediately)
    {
        if (_entry is not { } entry || entry.Params[index].LookupKind is null) return;
        if (_affixRow >= 0)
        {
            EndAffixPick();
            ClearSearch();
        }
        if (index != _lookupSlot) ClearSearch();
        _lookupSlot = index;
        _lookupDelay = immediately ? 0f : LookupDelay;
        ShowSuggestions(true);
        _sourceHost.Visible = _sourceSlots.Count > 1;
        _filterHost.Visible = !_sourceHost.Visible && entry.Params[index].LookupKind == "item";
        // With nothing to choose there, the same line says what a click does.
        _suggestionsHint.Visible = !_sourceHost.Visible && !_filterHost.Visible;
        _suggestionsCaption.Text = TextFit.Fit($"for {entry.Params[index].Label}", SuggestionsCaptionWidth, TextFit.SmallCaps);
        _suggestionsHint.Text = TextFit.Fit($"Click one to use it as {entry.Params[index].Label}", SuggestionsSourceWidth, TextFit.Small);
        int source = _sourceSlots.IndexOf(index);
        if (source >= 0 && _source.SelectedIndex != source)
        {
            _sourceSyncing = true;
            try { _source.SelectedIndex = source; }
            finally { _sourceSyncing = false; }
        }
    }

    private void OnSourceChanged(int index)
    {
        if (_sourceSyncing || index < 0 || index >= _sourceSlots.Count) return;
        BeginLookup(_sourceSlots[index], immediately: true);
    }

    private void OnFilterChanged(int index)
    {
        if (_lookupSlot >= 0 && _affixRow < 0) BeginLookup(_lookupSlot, immediately: true);
    }

    private void ClearSearch()
    {
        TextBoxText.Write(_suggestionsSearch, string.Empty);
        _searchSeen = string.Empty;
    }

    private void OnValuesReceived(ValuesResponse response)
    {
        if (_entry is not { } entry || _lookupSlot < 0 || _lookupSlot >= entry.Params.Count
            || !string.Equals(entry.Params[_lookupSlot].LookupKind, response.Kind, StringComparison.OrdinalIgnoreCase))
            return;

        _suggestionValues = response.Values;
        bool pictures = response.Values.Any(v => v.Art is not null);
        var rows = response.Values
            .Select(v => new ListRow(
                SuggestionText(v, response.Kind),
                v.Unique ? Theme.UniqueItem : Theme.Text,
                Tooltip: () => TooltipContent.FromLines(v.Value,
                    v.Detail.Length > 0 ? [new TooltipLine(v.Detail, Theme.TextMuted)] : [],
                    titleColor: v.Unique ? Theme.UniqueItem : Theme.Gold),
                Icon: pictures ? new RowIcon(v.Art, v.Width, v.Height) : null))
            .ToList();
        if (rows.Count == 0)
            rows.Add(new ListRow(response.Query.Length > 0 ? $"Nothing matches \"{response.Query}\"" : "No values", Theme.TextFaint, Selectable: false));
        // The value in the box stays marked.
        string used = _slots[_lookupSlot].CurrentText().Trim();
        _suggestions.SetRows(rows, response.Values.ToList().FindIndex(v => v.Value.Equals(used, StringComparison.OrdinalIgnoreCase)));
    }

    private void OnSuggestionSelected(int index)
    {
        if (_affixRow >= 0)
        {
            OnAffixSelected(index);
            return;
        }
        if (_lookupSlot < 0 || index < 0 || index >= _suggestionValues.Count) return;
        string picked = _suggestionValues[index].Value;
        if (_entry is { } entry && _lookupSlot < entry.Params.Count && entry.Params[_lookupSlot].Multiple)
        {
            // Replace the word being typed (the search), keep the values picked before it.
            List<string> words = [.. _slots[_lookupSlot].CurrentText().Split(' ', StringSplitOptions.RemoveEmptyEntries)];
            // A query typed in the parameter itself is its last word: the pick replaces it.
            if (_searchSeen.Trim().Length == 0 && words.Count > 0 && !_picked.Contains(words[^1])) words.RemoveAt(words.Count - 1);
            if (!words.Contains(picked, StringComparer.OrdinalIgnoreCase)) words.Add(picked);
            _picked.Add(picked);
            picked = string.Join(' ', words) + " ";
        }
        _slots[_lookupSlot].SetTextSilently(picked);
        Disarm();
        ShowLine();
    }

    private void HideSuggestions()
    {
        _lookupSlot = -1;
        _lookupDelay = -1f;
        _suggestionValues = [];
        _suggestionsCaption.Text = string.Empty;
        ShowSuggestions(false);
        _sourceHost.Visible = _filterHost.Visible = false;
        ClearSearch();
    }

    private void OnExecuteClicked()
    {
        if (_entry is not { } entry || _client.IsExecuting) return;

        var (arguments, error) = CommandLineBuilder.Build(entry, ParamValues(entry));
        if (error is not null || arguments is null)
        {
            Disarm();
            SetResult(error ?? "The parameters are not valid.", Theme.Warning, []);
            return;
        }

        string line = CommandLineBuilder.ChatLine(entry, arguments);
        if (entry.Destructive && !_armed)
        {
            _armed = true;
            _confirmRemaining = ConfirmWindow;
            ShowExecute("Click to confirm", Theme.Warning);
            SetResult(entry.Warning is null
                ? $"{line} changes things that cannot be undone. Click again to run it."
                : "Read the note above, then click again to run it.", Theme.Warning, []);
            return;
        }

        Disarm();
        if (CurrentRolls(entry) is { } rolls)
        {
            var (chosen, modIds, rollError) = ChosenRolls(rolls);
            if (chosen is null)
            {
                SetResult(rollError ?? "A roll is not valid.", Theme.Warning, []);
                return;
            }
            if (!_client.BuildRolls(entry.Name, rolls.Unique, chosen, modIds))
            {
                SetResult("Another command is still running.", Theme.Warning, []);
                return;
            }
            SetResult($"Making {rolls.Unique} with the chosen rolls", Theme.TextMuted, []);
            _main.SetStatus($"Making {rolls.Unique}");
            Started(entry, line);
            return;
        }

        if (!_client.Execute(entry.Name, arguments))
        {
            SetResult("Another command is still running.", Theme.Warning, []);
            return;
        }

        SetResult($"Running {line}", Theme.TextMuted, []);
        _main.SetStatus($"Running {line}");
        Started(entry, line);
    }

    /// <summary>Remembers the line just sent, for the server's reply.</summary>
    private void Started(CommandEntry entry, string line)
    {
        Sent[entry.Name] = line;
        UpdateExecuteState();
    }

    /// <summary>The parameters' values as the command line takes them (a choice as its token).</summary>
    private List<string> ParamValues(CommandEntry entry)
    {
        var values = new List<string>(entry.Params.Count);
        for (int i = 0; i < entry.Params.Count && i < SlotCount; i++)
        {
            ParamSpec spec = entry.Params[i];
            if (spec.Kind == ParamKind.Choice)
            {
                int selected = _slots[i].Combo.SelectedIndex;
                values.Add(selected >= 0 && selected < spec.Choices.Count ? spec.Choices[selected].Token : string.Empty);
            }
            else
            {
                values.Add(_slots[i].CurrentText());
            }
        }
        return values;
    }

    private void OnExecuteCompleted(ExecuteResponse response)
    {
        UpdateExecuteState();
        string colour = response.Success ? Theme.Success : Theme.Error;
        Replies.Add(Sent.GetValueOrDefault(response.Command) ?? $"/{response.Command}", response.Success,
            response.Replies.Count > 0 ? response.Replies : [response.Message]);
        SetResult(response.Message, colour, response.Replies);
        _main.SetStatus($"/{response.Command}: {(response.Success ? "done" : "failed")}", colour);
        _context.Game.Toasts.Show(
            $"/{response.Command}",
            response.Message,
            response.Success ? ToastSeverity.Success : ToastSeverity.Error);
    }

    private void UpdateExecuteState()
    {
        bool busy = _client.IsExecuting;
        _execute.Enabled = !busy;
        if (!_armed)
        {
            if (busy) ShowExecute("Running...", Theme.TextMuted);
            else ShowExecute("Execute", "rgb(255, 255, 255)");
        }
    }

    /// <summary>The button's caption; its gems have room only beside "Execute".</summary>
    private void ShowExecute(string text, string colour)
    {
        _executeLabel.Text = text;
        _executeLabel.ForegroundColor = colour;
        foreach (IUiControl? gem in _executeGems)
            if (gem is not null) gem.Visible = text == "Execute";
    }

    private void Disarm()
    {
        if (!_armed) return;
        _armed = false;
        _confirmRemaining = 0f;
        UpdateExecuteState();
    }

    /// <summary>What a suggestion row shows: a readable name rather than a long metadata path (the row's tooltip
    /// carries both, and picking the row still inserts the exact value).</summary>
    /// <summary>What a lookup searches for: the whole text, or for a <see cref="ParamSpec.Multiple"/> one the word
    /// being typed (nothing when the text ends with a space, so the list shows everything again).</summary>
    private static string LookupQuery(ParamSpec spec, string text)
    {
        if (!spec.Multiple) return text;
        if (text.Length == 0 || text.EndsWith(' ')) return string.Empty;
        int space = text.LastIndexOf(' ');
        return space < 0 ? text : text[(space + 1)..];
    }

    public static string SuggestionText(ValueOption option, string kind)
    {
        // Cluster themes and notables are sent as tokens (fire_damage, AfflictionNotable...): the row shows the name.
        // A theme's detail is "Aura Effect (medium): 3% increased effect of ...": the row leaves out only the sizes.
        if (kind == AllTheCommandsProtocol.ClusterThemeKind && option.Detail.IndexOf(" (", StringComparison.Ordinal) is int sizes and > 0
            && option.Detail.IndexOf("): ", sizes, StringComparison.Ordinal) is int grants and > 0)
            return option.Detail[..sizes] + option.Detail[(grants + 1)..];
        // Without what it grants it is "Fire Damage (large)", a timeless jewel's "Lethal Pride (Karui, seed ...)": the row
        // shows the name, the tooltip the rest too.
        if (option.Detail.Length > 0 && (kind == AllTheCommandsProtocol.ClusterThemeKind || kind == AllTheCommandsProtocol.TimelessKind))
            return option.Detail.IndexOf(" (", StringComparison.Ordinal) is int paren and > 0 ? option.Detail[..paren] : option.Detail;
        if (option.Detail.Length > 0 && kind == AllTheCommandsProtocol.ClusterNotableKind)
            return option.Detail;
        // "Added Small Passive Skills also grant: +14 to Strength": the row shows what they grant, the tooltip all of it.
        if (option.Detail.Length > 0 && kind == AllTheCommandsProtocol.ClusterAffixKind)
            return option.Detail.Replace("Added Small Passive Skills also grant: ", "", StringComparison.Ordinal);
        if (!option.Value.Contains('/')) return option.Value;
        if (option.Detail.Length > 0) return option.Detail;
        return option.Value[(option.Value.LastIndexOf('/') + 1)..];
    }

    private void SetDescription(string text)
    {
        IReadOnlyList<string> lines = UsageText.Wrap(text, DescriptionWidth, DescriptionLines);
        for (int i = 0; i < DescriptionLines; i++)
            _description[i].Text = i < lines.Count ? lines[i] : string.Empty;
        _descriptionLines = Math.Min(lines.Count, DescriptionLines);
    }

    /// <summary>Shows a long parameter's whole text wrapped, with how many characters it holds: the one-line box shows
    /// only a slice of a pasted JSON, and a paste cut at the limit is easy to miss.</summary>
    private void ShowLongText(ParamSpec spec, string text)
    {
        bool full = text.Length >= spec.MaxLength;
        _previewCount.Text = full
            ? $"{text.Length} / {spec.MaxLength} characters - may be cut"
            : $"{text.Length} / {spec.MaxLength} characters";
        _previewCount.ForegroundColor = full ? Theme.Warning : Theme.TextMuted;

        IReadOnlyList<string> lines = TextFit.Wrap(text, TextFit.Chars(PreviewLineWidth, TextFit.Small), PreviewLines);
        for (int i = 0; i < PreviewLines; i++)
            _previewLines[i].Text = i < lines.Count ? lines[i] : string.Empty;
    }

    private void SetWarning(string? text)
    {
        IReadOnlyList<string> lines = text is null ? [] : UsageText.Wrap(text, WarningWidth, WarningLines);
        _warningLines = lines.Count;
        for (int i = 0; i < WarningLines; i++)
            _warning[i].Text = i < lines.Count ? lines[i] : string.Empty;
    }

    private void SetResult(string message, string colour, IReadOnlyList<string> replies)
    {
        IReadOnlyList<string> shown = UsageText.Wrap(message, TextFit.Chars(TextWidth, TextFit.Normal), 1);
        // A finished or refused command shows in the green or red bar; "Running ..." stays a plain line.
        bool done = colour == Theme.Success, failed = colour == Theme.Error || colour == Theme.Warning;
        if (message.Length > 0 && (done || failed))
        {
            _resultBar.Show(done, message);
            _result.Text = string.Empty;
        }
        else
        {
            _resultBar.Hide();
            _result.Text = shown.Count > 0 ? shown[0] : string.Empty;
            _result.ForegroundColor = colour;
        }

        _resultShown = message.Length > 0;
        Arrange(); // the replies make room for the result

        _resultTooltip?.Dispose();
        _resultTooltip = null;
        if (replies.Count > 1 || message.Length > ResultBar.CharsFor(TextWidth, TextFit.Normal))
        {
            IReadOnlyList<string> lines = replies.Count > 0 ? replies : [message];
            _resultTooltip = PanelTooltip.Attach(_result, () => TooltipContent.FromLines(
                "Server reply",
                [.. lines.Take(16).Select(l => new TooltipLine(l, Theme.Text))],
                titleColor: Theme.Gold));
        }
    }

    /// <summary>The usage line in colours: command red, required gold, optional muted, the rest plain.</summary>
    private void ShowUsage(string usage)
    {
        // No command chosen: no empty box under the title.
        _usageWell.Visible = usage.Length > 0;
        _usage.Show([.. (usage.Length == 0 ? [] : UsageText.Parts(usage)).Where(p => !string.IsNullOrWhiteSpace(p.Text))
            .Select(p => (p.Text.Trim(), Colour(p.Kind)))]);
    }

    /// <summary>Unique and radius jewels: their first parameter names a unique whose rolls can be chosen.</summary>
    private static bool HasRolls(CommandEntry entry) =>
        entry.Params.Count > 0 && entry.Params[0].LookupKind is AllTheCommandsProtocol.UniqueJewelKind or AllTheCommandsProtocol.RadiusJewelKind;

    /// <summary>The rolls shown, when they belong to the jewel named now.</summary>
    private RollsResponse? CurrentRolls(CommandEntry entry) =>
        HasRolls(entry) && _rolls is { Found: true } rolls
        && string.Equals(rolls.Unique, _slots[0].CurrentText().Trim(), StringComparison.OrdinalIgnoreCase)
            ? rolls
            : null;

    /// <summary>A value a player can choose: its range has more than one value.</summary>
    private static List<int> Editable(IReadOnlyList<RollValue> values)
    {
        var editable = new List<int>();
        for (int v = 0; v < values.Count && editable.Count < RollValuesPerRow; v++)
            if (values[v].Min != values[v].Max) editable.Add(v);
        return editable;
    }

    /// <summary>The affix a row shows: the chosen option of a row that has options, else the modifier itself.</summary>
    private RollChoice? ChosenOption(int index) =>
        _rolls is { } rolls && index < rolls.Mods.Count && index < RollRows && rolls.Mods[index].Options is { } options
        && _rollRows[index].Chosen is int chosen && chosen >= 0 && chosen < options.Count
            ? options[chosen]
            : null;

    private IReadOnlyList<RollValue> ShownValues(int index, RollMod mod) => ChosenOption(index)?.Values ?? mod.Values;

    private IReadOnlyList<string> ShownLines(int index, RollMod mod) => ChosenOption(index)?.Lines ?? mod.Lines;

    private void OnRollsReceived(RollsResponse response)
    {
        if (_entry is not { } entry || !HasRolls(entry)
            || !string.Equals(response.Unique, _rollsSeen, StringComparison.OrdinalIgnoreCase))
            return;

        ClearRolls();
        _rollsCaption.Visible = true;
        if (!response.Found)
        {
            Arrange();
            _rollsCaption.Text = TextFit.Fit($"No roll editor: {response.Error}", RollFullWidth, TextFit.SmallCaps);
            _rollsCaption.ForegroundColor = Theme.Warning;
            return;
        }

        _rolls = response;
        Arrange();
        int editable = response.Mods.Count(m => Editable(m.Values).Count > 0 || m.Options is not null);
        string more = response.Mods.Count > RollRows ? $", {response.Mods.Count - RollRows} more at max" : string.Empty;
        // A value that does not start at its maximum (Split Personality's typed ones) starts at the game's own.
        string empty = response.Mods.Any(m => m.Values.Any(v => v.Value != v.Max)) ? "default" : "max";
        _rollsCaption.Text = TextFit.Fit(editable == 0
            ? "Rolls - all fixed"
            : response.Mods.Any(m => m.Options is not null)
                ? $"Rolls - pick affix, empty = {empty}{more}"
                : $"Rolls - empty box = {empty}{more}", RollFullWidth, TextFit.SmallCaps);
        _rollsCaption.ForegroundColor = Theme.Heading;

        for (int i = 0; i < RollRows && i < response.Mods.Count; i++)
        {
            RollMod mod = response.Mods[i];
            RollRow row = _rollRows[i];
            row.Row.Visible = true;
            row.Chosen = -1;
            if (mod.Options is { } options)
                row.Chosen = Math.Max(0, options.ToList().FindIndex(o => RollChoices.ModOf(o.Id) == mod.Id));
            ShowRow(i);
        }
    }

    /// <summary>Lays out one roll row for the affix it shows: the drop-down or a label, and a box per value to choose
    /// (reset to that affix's start values).</summary>
    private void ShowRow(int index)
    {
        if (_rolls is not { } rolls || index >= rolls.Mods.Count) return;
        RollMod mod = rolls.Mods[index];
        RollRow row = _rollRows[index];
        IReadOnlyList<RollValue> shownValues = ShownValues(index, mod);
        List<int> values = Editable(shownValues);
        float width = values.Count switch { 0 => RollFullWidth, 1 => RollOneBoxLabelWidth, _ => RollLabelWidth };
        bool choosing = mod.Options is not null;
        row.Pick.Visible = choosing;
        Array.Fill(row.ValueIndex, -1);
        if (choosing)
        {
            // The button fills the room the value boxes leave; its text is the affix without the words all share.
            float buttonWidth = width - 6f;
            UiPlace.At(row.Pick, 0f, 0f, buttonWidth, RollRowHeight, RollFullWidth, RollRowHeight);
            UiPlace.At(row.PickEdge, 0f, 0f, buttonWidth, RollRowHeight, buttonWidth, RollRowHeight);
            UiPlace.At(row.PickText, 8f, 0f, buttonWidth - 34f, RollRowHeight, buttonWidth, RollRowHeight);
            UiPlace.At(row.PickArrow, buttonWidth - 26f, 0f, 22f, RollRowHeight, buttonWidth, RollRowHeight);
            string shown = AffixText.Short(string.Join(" / ", ShownLines(index, mod)), AffixPrefix(mod));
            row.PickText.Text = TextFit.Fit(shown, buttonWidth - 40f, TextFit.Small);
            row.PickText.ForegroundColor = index == _affixRow ? Theme.Gold : Theme.Text;
            row.Label.Visible = false;
            row.Full.Visible = false;
        }
        else
        {
            // A modifier with nothing to choose uses the full-width label; the others leave room for their boxes.
            string text = string.Join(" / ", mod.Lines);
            ILabel shownLabel = values.Count > 0 ? row.Label : row.Full;
            row.Label.Visible = values.Count > 0;
            row.Full.Visible = values.Count == 0;
            shownLabel.Text = TextFit.Fit(text, width - 24f, TextFit.Small); // a margin: a line too long wraps onto the next row
            shownLabel.ForegroundColor = values.Count == 0 ? Theme.TextMuted : mod.Section == "implicit" ? Theme.TextMuted : Theme.Text;
        }
        for (int v = 0; v < RollValuesPerRow; v++)
        {
            // With one value the box sits at the right edge, under the second column.
            int slot = values.Count == 1 ? RollValuesPerRow - 1 : v;
            bool shown = values.Count == 1 ? v == RollValuesPerRow - 1 : v < values.Count;
            row.Boxes[v].Visible = row.Edges[v].Visible = shown;
            if (!shown) continue;
            int valueIndex = values[values.Count == 1 ? 0 : v];
            row.ValueIndex[slot] = valueIndex;
            TextBoxText.Write(row.Boxes[v], shownValues[valueIndex].Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    /// <summary>The words every option of a row opens with (shown once, in the affix list's caption).</summary>
    private static string AffixPrefix(RollMod mod) =>
        mod.Options is { } options ? AffixText.CommonPrefix([.. options.Select(o => string.Join(" / ", o.Lines))]) : string.Empty;

    /// <summary>Shows the row's affixes in the list on the right, the chosen one highlighted; the search box filters them.</summary>
    private void BeginAffixPick(int index)
    {
        if (_rolls is not { } rolls || index >= rolls.Mods.Count || rolls.Mods[index].Options is null) return;
        HideSuggestions();
        int previous = _affixRow;
        _affixRow = index;
        if (previous >= 0 && previous != index) ShowRow(previous);
        ShowRow(index);
        ShowSuggestions(true);
        _suggestionsHint.Visible = true;
        _filterHost.Visible = false;
        ShowAffixes();
    }

    private void ShowAffixes()
    {
        if (_affixRow < 0 || _rolls is not { } rolls || _affixRow >= rolls.Mods.Count
            || rolls.Mods[_affixRow].Options is not { } options)
            return;
        RollMod mod = rolls.Mods[_affixRow];
        string prefix = AffixPrefix(mod);
        string search = _affixSearch.Trim();
        List<int> matching = [.. Enumerable.Range(0, options.Count).Where(o => search.Length == 0
            || string.Join(" ", options[o].Lines).Contains(search, StringComparison.OrdinalIgnoreCase))];
        // A long affix takes several rows of the list instead of being cut; any of its rows picks it.
        var (lines, owners) = AffixText.WrapAll(
            [.. matching.Select(o => AffixText.Short(string.Join(" / ", options[o].Lines), prefix))], _suggestions.RowChars);
        _affixShown = [.. owners.Select(k => matching[k])];
        int chosen = _rollRows[_affixRow].Chosen;
        var rows = lines.Select((line, r) =>
        {
            RollChoice option = options[_affixShown[r]];
            return new ListRow(line, _affixShown[r] == chosen ? Theme.Gold : Theme.Text,
                Tooltip: () => TooltipContent.FromLines("Affix", [.. option.Lines.Select(l => new TooltipLine(l, Theme.Text))],
                    titleColor: Theme.Gold));
        }).ToList();
        if (rows.Count == 0)
            rows.Add(new ListRow($"No affix matches \"{search}\"", Theme.TextFaint, Selectable: false));
        _suggestions.SetRows(rows, _affixShown.IndexOf(chosen));
        _suggestionsCaption.Text = $"{matching.Count} affixes";
        _suggestionsHint.Text = TextFit.Fit(prefix.Length > 0 ? $"{prefix}..." : "Click an affix to use it", SuggestionsSourceWidth, TextFit.Small);
    }

    private void OnAffixSelected(int shown)
    {
        if (_affixRow < 0 || shown < 0 || shown >= _affixShown.Count) return;
        Disarm();
        _rollRows[_affixRow].Chosen = _affixShown[shown];
        ShowRow(_affixRow);
        ShowAffixes();
    }

    private void EndAffixPick()
    {
        if (_affixRow < 0) return;
        int row = _affixRow;
        _affixRow = -1;
        _affixSearch = string.Empty;
        _affixShown = [];
        ShowRow(row);
    }

    /// <summary>One list of values per modifier, in the server's order: the typed ones, the rest at their start value; and
    /// the chosen affix per modifier (null: a row without options), or null when no row has options.</summary>
    private (IReadOnlyList<IReadOnlyList<int>>? Values, IReadOnlyList<string?>? ModIds, string? Error) ChosenRolls(RollsResponse rolls)
    {
        var result = new List<IReadOnlyList<int>>(rolls.Mods.Count);
        var modIds = new List<string?>(rolls.Mods.Count);
        for (int m = 0; m < rolls.Mods.Count; m++)
        {
            RollMod mod = rolls.Mods[m];
            IReadOnlyList<RollValue> ranges = m < RollRows ? ShownValues(m, mod) : mod.Values;
            IReadOnlyList<string> lines = m < RollRows ? ShownLines(m, mod) : mod.Lines;
            modIds.Add(m < RollRows && mod.Options is not null ? ChosenOption(m)?.Id ?? mod.Id : null);
            int[] values = [.. ranges.Select(v => v.Value)];
            if (m < RollRows)
            {
                RollRow row = _rollRows[m];
                for (int v = 0; v < RollValuesPerRow; v++)
                {
                    int index = row.ValueIndex[v];
                    if (index < 0 || !row.Boxes[v].Visible) continue;
                    string text = TextBoxText.Read(row.Boxes[v]).Trim();
                    if (text.Length == 0) continue;
                    if (!int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int typed))
                        return (null, null, $"\"{text}\" is not a whole number ({TextFit.Fit(lines.FirstOrDefault(), 40)}).");
                    RollValue range = ranges[index];
                    int low = Math.Min(range.Min, range.Max), high = Math.Max(range.Min, range.Max);
                    if (typed < low || typed > high)
                        return (null, null, $"{typed} is outside {low}-{high} ({TextFit.Fit(lines.FirstOrDefault(), 40)}).");
                    values[index] = typed;
                }
            }
            result.Add(values);
        }

        if (!rolls.Mods.Any(m => m.Options is not null))
            return (result, null, null);
        // The same rules the server applies: a row changes only to its own options, no affix twice.
        string? error = RollChoices.Validate([.. rolls.Mods.Select(m => m.Id)], modIds,
            [.. rolls.Mods.Select(m => m.Options?.Select(o => o.Id).ToList())]);
        return error is null ? (result, modIds, null) : (null, null, error);
    }

    private TooltipContent? RollTooltip(int index)
    {
        if (_rolls is not { Found: true } rolls || index >= rolls.Mods.Count) return null;
        RollMod mod = rolls.Mods[index];
        var lines = ShownLines(index, mod).Select(l => new TooltipLine(l, Theme.Text)).ToList();
        foreach (RollValue value in ShownValues(index, mod))
            lines.Add(new TooltipLine($"{value.Stat}: {value.Min} to {value.Max}", Theme.TextMuted));
        return TooltipContent.FromLines(mod.Section == "implicit" ? "Implicit modifier" : "Explicit modifier", lines, titleColor: Theme.Gold);
    }

    private void ClearRolls()
    {
        if (_affixRow >= 0)
        {
            _affixRow = -1;
            _affixSearch = string.Empty;
            _affixShown = [];
            HideSuggestions();
        }
        _rolls = null;
        _rollsCaption.Visible = false;
        foreach (RollRow row in _rollRows)
        {
            row.Row.Visible = false;
            row.Pick.Visible = false;
            row.Chosen = -1;
            Array.Fill(row.ValueIndex, -1);
        }
    }

    private static int FirstLookupSlot(CommandEntry entry)
    {
        for (int i = 0; i < entry.Params.Count && i < SlotCount; i++)
            if (entry.Params[i].Kind == ParamKind.Lookup) return i;
        return -1;
    }

    public void Dispose()
    {
        _client.ValuesReceived -= OnValuesReceived;
        _client.ExecuteCompleted -= OnExecuteCompleted;
        _client.RollsReceived -= OnRollsReceived;
        _execute.Clicked -= OnExecuteClicked;
        _source.SelectionChanged -= OnSourceChanged;
        _filter.SelectionChanged -= OnFilterChanged;
        _suggestions.Dispose();
        _quick.Dispose();
        _popup.Dispose();
        _resultTooltip?.Dispose();
        foreach (IDisposable tooltip in _tooltips) tooltip.Dispose();
        _tooltips.Clear();
    }

    private sealed class RollRow(IUiControl row, ILabel label, ILabel full, ITextBox[] boxes, IUiControl[] edges, IButton pick, IUiControl pickEdge, ILabel pickText,
        ILabel pickArrow)
    {
        /// <summary>The affix button, shown in place of the label when the modifier has options.</summary>
        public IButton Pick { get; } = pick;
        public IUiControl PickEdge { get; } = pickEdge;
        public ILabel PickText { get; } = pickText;
        public ILabel PickArrow { get; } = pickArrow;
        /// <summary>The chosen option's index, or -1.</summary>
        public int Chosen { get; set; } = -1;
        public IUiControl Row { get; } = row;
        public ILabel Label { get; } = label;
        public ILabel Full { get; } = full;
        /// <summary>The border behind each value box.</summary>
        public IUiControl[] Edges { get; } = edges;
        /// <summary>The value boxes, left to right.</summary>
        public ITextBox[] Boxes { get; } = boxes;
        /// <summary>Which of the modifier's values each box edits, or -1.</summary>
        public int[] ValueIndex { get; } = [.. Enumerable.Repeat(-1, RollValuesPerRow)];
    }

    private sealed class ParamSlot(IUiControl row, ILabel label, ILabel hint, ITextBox input, IUiControl edge, IUiControl choiceHost, DropList combo)
    {
        public IUiControl Row { get; } = row;
        public ILabel Label { get; } = label;
        public ILabel Hint { get; } = hint;
        public ITextBox Input { get; } = input;
        /// <summary>The border behind the text box.</summary>
        public IUiControl Edge { get; } = edge;
        public IUiControl ChoiceHost { get; } = choiceHost;
        public DropList Combo { get; } = combo;
        /// <summary>The text seen on the last frame; a difference means the player typed.</summary>
        public string LastText { get; set; } = string.Empty;

        public void SetTextSilently(string text)
        {
            TextBoxText.Write(Input, text);
            LastText = text;
        }

        public string CurrentText() => TextBoxText.Read(Input);
    }
}
