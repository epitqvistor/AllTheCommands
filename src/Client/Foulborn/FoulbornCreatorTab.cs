using DualMod.AllTheCommands.Client.Net;
using DualMod.AllTheCommands.Client.Ui;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Foulborn;

/// <summary>
/// The Foulborn Creator tab: pick a unique (or a base), browse the modifiers that item can really have, set their
/// values, see the item the server would make, and generate it into the inventory. The tab only composes a spec
/// (<see cref="FoulbornDraft"/>); the server checks it against LocalExile's data and rules and builds the item with the
/// game's own code (see FoulbornGatewayHost.cs), so the preview and the generated item are the same item.
/// </summary>
public sealed class FoulbornCreatorTab : ITabPage
{
    private const float PreviewDelay = 0.35f;

    private readonly IClientContext _context;
    private readonly FoulbornClient _client;
    private readonly MainWindow _main;
    // The item being made and the modifier list's settings outlive the window: closing it frees this tab, and the next
    // open picks up where this one left off. Reset starts over.
    private static FoulbornDraft? _keptDraft;
    private static AffixBrowser.State? _keptBrowser;
    private static CrucibleView.State? _keptCrucible;
    private static bool _onCrucible;
    private readonly FoulbornDraft _draft = _keptDraft ??= new FoulbornDraft();
    private readonly Random _random = new();

    private IUiWindow? _layout;
    private SourceSelector? _source;
    private AffixBrowser? _browser;
    private SelectedAffixEditor? _editor;
    private CrucibleView? _crucible;
    private IUiControl? _browserPanel, _editorPanel, _cruciblePanel;
    private ItemPreviewPanel? _preview;
    private PresetBar? _presets;
    private DropPopup? _popup;
    private CutTextTips? _tips;
    private SegmentedSwitch? _modeSwitch, _freeSwitch, _viewSwitch;
    private StepBadge[] _steps = [];
    private ResultBar? _generateResult;
    /// <summary>The slot counters (gen_ui.py: slots_{group}_caption, slot_{group}_{k}): prefixes, suffixes, fractured, Foulborn.</summary>
    private static readonly string[] SlotGroups = ["p", "s", "f", "m"];
    private (ILabel? Caption, (IUiControl? Box, IUiControl? On)[] Boxes)[] _slots = [];
    private bool _classesRequested;
    private float _previewIn = -1f;
    private FoulbornItemCode? _pendingCode;
    private uint? _pendingHeldId;
    private List<string> _waiting = [];
    private readonly PastedCommands _commands = new();
    // A paste with slash commands is only run on a second Import click (they can be destructive GM commands): the
    // paste waiting for it, and how long the confirmation stays open.
    private const float ConfirmWindow = 20f;
    private string? _armedText;
    private float _armedFor;
    private bool _shown;

    public FoulbornCreatorTab(IClientContext context, FoulbornClient client, MainWindow main)
    {
        _context = context;
        _client = client;
        _main = main;
    }

    public string Title => "Item Creator";

    public void Build(IUiControl page)
    {
        _layout = LoadLayout(page);
        if (_layout is null)
        {
            _main.SetStatus("The Item Creator layout failed to load (see logs/nativemods-shim.log).", Theme.Error);
            return;
        }

        _tips = new CutTextTips();
        UiBits.Tips = _tips;

        _modeSwitch = new SegmentedSwitch(_layout, "mode_switch", 2, WindowLayout.Current.SourceWidth, 48f);
        _modeSwitch.SetOptions(["Unique items", "Item bases"], 0);
        _modeSwitch.Changed += i => SwitchMode(i == 0 ? FoulbornMode.Unique : FoulbornMode.Base);
        _freeSwitch = new SegmentedSwitch(_layout, "free_switch", 2, WindowLayout.Current.FreeSwitch, 48f);
        _freeSwitch.SetOptions(["Off", "On"], 0);
        _freeSwitch.Changed += i => { if ((i == 1) != _draft.Free) ToggleFree(); };
        _viewSwitch = new SegmentedSwitch(_layout, "view_switch", 2, WindowLayout.ViewSwitch, WindowLayout.ViewSwitchHeight);
        _viewSwitch.Changed += i => OpenView(i == 1);
        _browserPanel = _layout.Find<IUiControl>("browser_panel");
        _editorPanel = _layout.Find<IUiControl>("editor_panel");
        _cruciblePanel = _layout.Find<IUiControl>("crucible_panel");
        _steps = [.. new[] { "source_title", "browser_title", "editor_title", "preview_title" }.Select(id => new StepBadge(_layout, id))];
        _generateResult = new ResultBar(_layout, "generate_result", WindowLayout.Current.PreviewWidth);
        IUiWindow layout = _layout;
        _slots = [.. SlotGroups.Select(g => (layout.Find<ILabel>($"slots_{g}_caption"), Enumerable.Range(0, SlotRow.MostBoxes)
            .Select(k => (layout.Find<IUiControl>($"slot_{g}_{k}"), layout.Find<IUiControl>($"slot_{g}_{k}_on"))).ToArray()))];

        _source = new SourceSelector(_context, _client, _layout);
        _source.UniquePicked += u => { _client.RequestUniqueDetail(u.Name, CrucibleIds()); Say($"Loading {u.Name}...", Theme.TextMuted); };
        _source.BasePicked += b => { _client.RequestBaseDetail(b.Id, _draft.ItemLevel, CrucibleIds()); Say($"Loading {b.Name}...", Theme.TextMuted); };

        _popup = new DropPopup(_context, _layout);
        _browser = new AffixBrowser(_context, _client, _layout, _popup);
        _browser.AddRequested += AddModifier;

        _editor = new SelectedAffixEditor(_context, _layout);
        _editor.Changed += DraftChanged;
        _editor.Status += Say;

        _crucible = new CrucibleView(_context, _client, _layout);
        _crucible.Chosen += SetCrucible;
        _crucible.Emptied += EmptyCrucible;

        _preview = new ItemPreviewPanel(_context, _layout, _popup);
        _preview.GenerateClicked += Generate;
        _preview.RefreshClicked += () => RequestPreview(now: true);
        _preview.ResetClicked += () => SwitchMode(_draft.Mode, force: true);
        _preview.CorruptToggled += ToggleCorrupted;
        _preview.VolatileToggled += ToggleVolatile;
        _preview.VestigialToggled += ToggleVestigial;
        _preview.MirroredToggled += ToggleMirrored;
        _preview.ImportClicked += ImportCode;
        _preview.ExportClicked += ExportCode;
        _preview.HeldClicked += () => { _client.RequestHeld(); Say("Reading the item on your cursor...", Theme.TextMuted); };
        _preview.FoulbornToggled += CycleFoulborn;
        _preview.SocketsChanged += SetSockets;
        _preview.CustomTyped += text => AddCustom(text, pasted: false);
        _preview.CustomPasteClicked += PasteCustom;
        _preview.ModClicked += EditMod;
        _preview.EditEmptied += StopEdit;
        _preview.PropertiesApplied += ApplyProperties;
        _preview.RarityChanged += ChangeRarity;

        _presets = new PresetBar(_layout, _popup, new PresetStore(PresetStore.DefaultPath))
        {
            Capture = name => _draft.HasItem ? _draft.ToPreset(name) : null,
        };
        _presets.Loaded += LoadPreset;
        _presets.Status += Say;

        _client.ClassesReceived += OnClasses;
        _client.UniqueDetailReceived += OnUniqueDetail;
        _client.BaseDetailReceived += OnBaseDetail;
        _client.ModLookupReceived += OnModLookup;
        _client.ModTextReceived += OnModText;
        _client.ImportCompleted += OnImportCompleted;
        _client.HeldReceived += OnHeld;
        _client.ItemTextReceived += OnItemText;
        _client.PreviewReceived += OnPreview;
        _client.GenerateCompleted += OnGenerated;

        ShowFree();
        if (_draft.HasItem) Reopen();
        else SwitchMode(_draft.Mode, force: true);
    }

    /// <summary>The window opened again on an item: everything is shown from the kept draft.</summary>
    private void Reopen()
    {
        ShowModeCaptions();
        _source?.SetMode(_draft.Mode);
        ItemChanged(newItem: true);
        if (_keptBrowser is { } browser) _browser?.Restore(browser);
        if (_keptCrucible is { } crucible) _crucible?.Restore(crucible);
        Say("Back where you left off; Reset starts a new item.", Theme.TextMuted);
    }

    private void ShowModeCaptions()
    {
        _modeSwitch?.Select(_draft.Mode == FoulbornMode.Base ? 1 : 0);
    }

    private IUiWindow? LoadLayout(IUiControl page)
    {
        IUiService ui = _context.Game.Ui;
        string path = WindowLayout.Current.Ui(AllTheCommandsProtocol.FoulbornTabUiPath);
        // No window ids: a registered id outlives a window the game freed, and the next open would "replace" it.
        IUiWindow direct = ui.CreateWindowInto(page, path, null);
        if (direct.NativeHandle != nint.Zero) return direct;
        _context.Logger.Warn($"Loading {path} into the tab page failed; retrying inside a plain frame.");
        IUiControl host = ui.CreateFrame(page, "atc_fb_tab_host");
        host.SetPosition(0f, 0f);
        host.SetSize(WindowLayout.Current.Inner, WindowLayout.TabsHeight);
        IUiWindow hosted = ui.CreateWindowInto(host, path, null);
        if (hosted.NativeHandle != nint.Zero) return hosted;
        host.Visible = false;
        _context.Logger.Error($"The game could not load {path}; see nativemods-shim.log.");
        return null;
    }

    public void OnShown()
    {
        _shown = true;
        if (!_classesRequested)
        {
            _classesRequested = true;
            _client.RequestClasses();
        }
        _main.SetStatus("Pick a unique or a base, add mods, then Generate.", Theme.TextMuted);
    }

    public void OnFrame(float deltaSeconds)
    {
        _client.OnFrame(deltaSeconds);
        _source?.OnFrame(deltaSeconds);
        _browser?.OnFrame(deltaSeconds);
        _editor?.OnFrame(deltaSeconds);
        _crucible?.OnFrame(deltaSeconds);
        _preview?.OnFrame(deltaSeconds);
        _presets?.OnFrame(deltaSeconds);
        _popup?.OnFrame();
        if (_armedText is not null && (_armedFor -= deltaSeconds) <= 0f)
        {
            Disarm();
            Say("Import not confirmed: nothing was made and no command was run.", Theme.TextMuted);
        }
        // Commands pasted with item codes (/set_level, /gem, /add_passive...) go to the server one at a time.
        if (_commands.Next(deltaSeconds, out int dropped) is { } command)
        {
            _context.Game.Chat.SendLine(command);
            if (_commands.Count == 0) Say("Pasted commands sent.", Theme.Success);
        }
        if (dropped > 0)
        {
            string text = $"{dropped} pasted command(s) dropped: their items were not all made within {PastedCommands.HoldLimit / 60f:0} minutes. Paste them again.";
            Say(text, Theme.Warning);
            _context.Game.Toasts.Show("Item Creator", text, ToastSeverity.Warning);
        }
        if (_previewIn >= 0f)
        {
            _previewIn -= deltaSeconds;
            if (_previewIn < 0f) RequestPreview(now: true);
        }
    }

    // ---- flow ----

    private void SwitchMode(string mode, bool force = false)
    {
        if (!force && mode == _draft.Mode) return;
        _draft.Reset(mode);
        _onCrucible = false;
        _modeSwitch?.Select(mode == FoulbornMode.Base ? 1 : 0);
        _source?.SetMode(mode);
        ItemChanged(newItem: true);
        _preview?.Clear(mode == FoulbornMode.Unique
            ? "Choose a unique: its Foulborn modifiers, unique implicits and one fractured affix can be added."
            : "Choose a base: give it affixes from its own pool and unique implicits.");
    }

    private void OnClasses(FbClassesResponse response)
    {
        if (!response.Available) Say(response.Error ?? "The Item Creator is not available on this server.", Theme.Error);
    }

    private void OnUniqueDetail(FbUniqueDetailResponse detail)
    {
        if (_draft.Mode != FoulbornMode.Unique) return;
        if (detail.Unique is null || detail.Error is not null)
        {
            _pendingCode = null;
            Say(detail.Error ?? "That unique could not be loaded.", Theme.Error);
            return;
        }
        int dropped = _draft.StartUnique(detail, _random);
        ItemChanged(newItem: true);
        if (ContinueImport()) return;
        Say(detail.Mutations.Count > 0
            ? $"{detail.Unique.Name}: select one of its modifiers, then pick a Foulborn modifier to replace it.{Emptied(dropped)}"
            : $"{detail.Unique.Name} has no Foulborn version; it can still get unique implicits and a fractured affix.{Emptied(dropped)}",
            dropped > 0 ? Theme.Warning : Theme.Text);
    }

    private void OnBaseDetail(FbBaseDetailResponse detail)
    {
        if (_draft.Mode != FoulbornMode.Base) return;
        if (detail.Base is null)
        {
            _pendingCode = null;
            Say(detail.Error ?? "That base could not be loaded.", Theme.Error);
            return;
        }
        int dropped = _draft.StartBase(detail, _random, _draft.ItemLevel);
        ItemChanged(newItem: true);
        if (ContinueImport()) return;
        Say($"{detail.Base.Name}: up to {detail.MaxPrefixes} prefixes and {detail.MaxSuffixes} suffixes as a rare.{Emptied(dropped)}",
            dropped > 0 ? Theme.Warning : Theme.Text);
    }

    // ---- Crucible ----

    /// <summary>The item's Crucible modifiers, to ask which of them the next item can have; null when there are none.</summary>
    private IReadOnlyList<string>? CrucibleIds() => _draft.Crucible.Select(m => m.Info.Id).ToList() is { Count: > 0 } ids ? ids : null;

    private static string Emptied(int slots) => slots == 0 ? ""
        : $" {slots} Crucible slot{(slots == 1 ? "" : "s")} emptied: {(slots == 1 ? "its modifier does" : "their modifiers do")} not fit this item.";

    private void SetCrucible(int slot, FbModInfo info)
    {
        if (_draft.SetCrucible(slot, info) is null)
        {
            Say($"At most {FoulbornProtocol.MaxFreeSpecMods} modifiers.", Theme.Warning);
            return;
        }
        Say($"Crucible slot {slot + 1}: {(info.Lines.Count > 0 ? info.Lines[0] : info.Id)}."
            + (info.Crucible?.Doubtful == true ? " It may not work on this server." : ""), Theme.Text);
        DraftChanged();
    }

    private void EmptyCrucible(int slot)
    {
        if (!_draft.ClearCrucible(slot)) return;
        Say($"Crucible slot {slot + 1} emptied.", Theme.TextMuted);
        DraftChanged();
    }

    /// <summary>The player goes to the other view; a drop-down of the one before is closed with it.</summary>
    private void OpenView(bool crucible)
    {
        _popup?.Close();
        _onCrucible = crucible;
        // The box a modifier is changed in is not in the Crucible view.
        if (crucible) StopEdit();
        ShowView();
    }

    /// <summary>The middle column: the modifier browser and editor, or the Crucible slots. An item without Crucible
    /// modifiers has no switch.</summary>
    private void ShowView()
    {
        bool offered = _draft.ShowsCrucible, crucible = offered && _onCrucible;
        if (_viewSwitch is not null)
        {
            _viewSwitch.SetOptions(["Modifiers", $"Crucible {_draft.Crucible.Count()}/{CrucibleItems.Slots}"], crucible ? 1 : 0);
            _viewSwitch.Visible = offered;
        }
        if (_browserPanel is not null) _browserPanel.Visible = !crucible;
        if (_editorPanel is not null) _editorPanel.Visible = !crucible;
        if (_cruciblePanel is not null) _cruciblePanel.Visible = crucible;
        // A hidden list would still take the mouse wheel from the one in its place.
        if (_browser is not null) _browser.OnScreen = !crucible;
        if (_editor is not null) _editor.OnScreen = !crucible;
        _crucible?.Show(crucible);
        _preview?.ShowWhole(crucible);
    }

    private void AddModifier(FbModInfo info, string pool)
    {
        DraftMod? selected = _editor?.Selected;
        if (_draft.CanAdd(info, pool, selected) is { } refused)
        {
            Say(refused, Theme.Warning);
            return;
        }
        DraftMod added = _draft.Add(info, pool, selected, _random);
        _editor?.ShowRows(added);
        Say(pool == FoulbornPool.Mutated ? "Mutated: the item is now Foulborn." : $"Added {(info.Lines.Count > 0 ? info.Lines[0] : info.Id)}.", Theme.Text);
        DraftChanged();
    }

    // ---- modifiers as text ----

    private bool _customPending, _customPasted, _customFree;
    private int _customLeftOut;

    // The modifiers the shown preview's lines are of; those of the specs still with the server, until it answers.
    private List<DraftMod> _previewMods = [], _askedMods = [], _madeMods = [];
    // The modifier in the box, if any; the one the server is reading a new text of.
    private DraftMod? _editing, _customEdit;

    /// <summary>A modifier clicked in the preview goes in the box, to change it; clicked again, it is let go. A Crucible one
    /// opens its slot instead.</summary>
    private void EditMod(int index, string text)
    {
        if (_previewMods.ElementAtOrDefault(index) is not { } mod) return;
        if (mod.IsCrucible)
        {
            OpenView(crucible: true);
            _crucible?.Open(mod.Slot);
            return;
        }
        if (!_draft.Free || !_draft.Mods.Contains(mod)) return;
        if (_onCrucible) OpenView(crucible: false);
        if (ReferenceEquals(mod, _editing))
        {
            StopEdit();
            return;
        }
        if (text.Length > ModTextLines.MaxLength)
        {
            _preview?.CustomResult("Too long to change here: use the values in 3.", Theme.Warning, []);
            return;
        }
        _editing = mod;
        _preview?.StartEdit(text);
        _editor?.ShowRows(mod);
    }

    private void StopEdit()
    {
        _editing = null;
        _preview?.StopEdit();
    }

    private void PasteCustom()
    {
        if (!_draft.Free) return;
        string text;
        try { text = _context.Game.Clipboard.GetText() ?? string.Empty; }
        catch (Exception ex)
        {
            _preview?.CustomResult("The clipboard could not be read: " + ex.Message, Theme.Error, []);
            return;
        }
        if (!CopiedItem.Is(text) && FoulbornItemCode.Lines(text).Count > 0)
        {
            _preview?.CustomResult("That is an item code: use Import.", Theme.Warning, []);
            return;
        }
        AddCustom(text, pasted: true);
    }

    /// <summary>Asks the server what the typed or pasted modifiers are.</summary>
    private void AddCustom(string text, bool pasted)
    {
        if (!_draft.Free) return;
        if (!_draft.HasItem)
        {
            _preview?.CustomResult("Choose an item first.", Theme.Warning, []);
            return;
        }
        // One at a time: an answer that a second request overtook would be dropped, and its modifiers with it.
        if (_customPending && Environment.TickCount64 - _customSentAt < CustomAnswerMs) return;
        var lines = ModTextLines.Of(text);
        DraftMod? edit = pasted ? null : _editing;
        if (edit is not null && lines.Count > 0)
            // It stays where it is: an implicit's new text is an implicit's.
            lines = [(edit.IsEnchant ? $"{{{ModTextLines.Enchant}}}" : edit.IsScourge ? $"{{{ModTextLines.Scourge}}}"
                : edit.IsImplicit ? $"{{{ModTextLines.Implicit}}}" : "") + lines[0]];
        if (lines.Count == 0)
        {
            _preview?.CustomResult(pasted ? "The clipboard has no modifier lines." : "Type a modifier first.", Theme.Warning, []);
            return;
        }
        _customPending = true;
        _customSentAt = Environment.TickCount64;
        _customPasted = pasted;
        _customEdit = edit;
        _customFree = _draft.Free;
        _customLeftOut = Math.Max(0, lines.Count - FoulbornProtocol.MaxTextLines);
        _client.RequestModText(new FbModTextRequest(0, [.. lines.Take(FoulbornProtocol.MaxTextLines)], _draft.Base?.Id ?? "",
            _draft.Mode == FoulbornMode.Unique ? _draft.Unique?.Name ?? "" : "", _draft.ItemLevel, _draft.Free, edit?.ToChoice()));
    }

    private const long CustomAnswerMs = 5_000;
    private long _customSentAt;

    private void OnModText(FbModTextResponse response)
    {
        // Another item, or free mode switched, since: the answer is about what was before.
        if (!_customPending) return;
        _customPending = false;
        if (_customFree != _draft.Free) return;
        if (response.Error is { } error)
        {
            _preview?.CustomResult(error, Theme.Error, []);
            return;
        }
        if (_customEdit is { } edit)
        {
            _customEdit = null;
            if (response.Mods.Count == 0) return;
            var (now, problem) = _draft.EditText(edit, response.Mods[0], _random);
            if (now is null)
            {
                _preview?.CustomResult("Not changed: see above.", Theme.Warning, problem is null ? [] : [problem]);
                return;
            }
            if (ReferenceEquals(edit, _editing)) StopEdit();
            _editor?.ShowRows(now);
            DraftChanged();
            _preview?.CustomResult($"Changed: {response.Mods[0].Line}", Theme.Success, []);
            return;
        }
        var (added, problems) = _draft.AddText(response.Mods, _editor?.Selected, _random);
        if (added.Count > 0)
        {
            if (!_customPasted) _preview?.ClearCustom();
            _editor?.ShowRows(added[^1]);
            DraftChanged();
        }
        string left = _customLeftOut > 0 ? $" {_customLeftOut} line(s) over {FoulbornProtocol.MaxTextLines} left out." : "";
        string done = response.Mods.Count != 1 ? $"Added {added.Count}" + (problems.Count > 0 ? $", not added {problems.Count} (listed above)." : ".")
            : added.Count == 1 ? $"Added: {response.Mods[0].Line}" : "Not added: see above.";
        _preview?.CustomResult(done + left, problems.Count == 0 && left.Length == 0 ? Theme.Success : Theme.Warning, problems);
    }

    private void ApplyProperties(int itemLevel, int quality)
    {
        if (itemLevel == _draft.ItemLevel && quality == _draft.Quality) return;
        _draft.ItemLevel = itemLevel;
        _draft.Quality = quality;
        int emptied = _draft.DropCrucibleAboveLevel();
        if (emptied > 0) Say($"Item level {itemLevel}:{Emptied(emptied)}", Theme.Warning);
        DraftChanged();
    }

    /// <summary>Corrupted or not; taking corruption away also takes the Volatile Vaal Orb away.</summary>
    private void ToggleCorrupted()
    {
        if (_draft.Corrupted)
        {
            _draft.SetVolatile(false);
            if (_draft.RemoveCorruptedImplicits() > 0) Say("Not corrupted: its corruption implicits were taken off.", Theme.TextMuted);
        }
        _draft.Corrupted = !_draft.Corrupted;
        DraftChanged();
    }

    /// <summary>A unique corrupted by a Volatile Vaal Orb (it is then corrupted too): its own and Foulborn modifiers may be
    /// 0.78 to 1.22 times their roll.</summary>
    private void ToggleVolatile()
    {
        if (_draft.Mode != FoulbornMode.Unique) return;
        _draft.SetVolatile(!_draft.Volatile);
        Say(_draft.Volatile
            ? "Volatile Vaal Orb: the unique's own and Foulborn modifiers may be 0.78-1.22 times their roll."
            : "Volatile Vaal Orb taken off: values are back in their ranges.", Theme.TextMuted);
        DraftChanged();
    }

    /// <summary>Free mode on or off. On: any modifier from the whole game data, as many as wanted, any value, and the
    /// item's Vestigial, Foulborn and Mirrored flags by hand; the server only checks that everything exists. Off: the rules again
    /// (the server says what the item breaks).</summary>
    private void ToggleFree()
    {
        _draft.Free = !_draft.Free;
        if (!_draft.Free)
        {
            _draft.Vestigial = false;
            _draft.ForceFoulborn = null;
            // The rules make a base normal, magic or rare only.
            if (string.Equals(_draft.Rarity, "unique", StringComparison.OrdinalIgnoreCase)) _draft.Rarity = "rare";
        }
        // Typing and changing modifiers as text is free mode's.
        _customPending = false;
        StopEdit();
        _preview?.CustomResult("", Theme.TextMuted, []);
        ShowFree();
        _browser?.SetDraft(_draft, newItem: true);
        Say(_draft.Free
            ? "Free mode: ALL mods pools, no limits on count, values, families or rarity; Vestigial, Foulborn and Mirrored by hand."
            : "Free mode off: the item follows the game's rules again.", _draft.Free ? Theme.Warning : Theme.TextMuted);
        DraftChanged();
    }

    private void ShowFree()
    {
        _freeSwitch?.Select(_draft.Free ? 1 : 0);
    }

    // ---- item codes ----

    /// <summary>Import: the clipboard's item code (<see cref="FoulbornItemCode"/>), or an item copied in game or from Path of
    /// Building (<see cref="CopiedItem"/>, which the server reads into a code), becomes the item. Its unique or base is
    /// loaded first, then its modifiers are looked up by id, then everything is put on the draft (free mode).</summary>
    private void ImportCode()
    {
        // One import at a time: a second one before the answer would lose the first answer's waiting items.
        if (_importSentAt is long sent && Environment.TickCount64 - sent < ImportAnswerMs)
        {
            Say("The last Import is still being made: wait for its answer.", Theme.Warning);
            return;
        }
        // Items left over from a full inventory come first: Import again once there is room.
        if (_waiting.Count > 0)
        {
            var next = _waiting;
            _waiting = [];
            SendImport(next);
            Say($"Making the {next.Count} item(s) that were waiting for room...", Theme.TextMuted);
            return;
        }
        string text;
        try { text = _context.Game.Clipboard.GetText() ?? string.Empty; }
        catch (Exception ex)
        {
            _context.Logger.Warn($"[import] clipboard read failed: {ex.Message}");
            text = string.Empty;
        }
        _context.Logger.Info($"[import] clipboard: {text.Length} chars, starts \"{Preview(text)}\"");
        // Nothing usable on the clipboard: the import file (a converter can write the codes straight there).
        string source = "clipboard";
        if (!CopiedItem.Is(text) && FoulbornItemCode.Lines(text).Count == 0 && FoulbornItemCode.Commands(text).Count == 0 && File.Exists(ImportFile))
        {
            try
            {
                text = File.ReadAllText(ImportFile);
                source = ImportFile;
                _context.Logger.Info($"[import] read {text.Length} chars from {ImportFile}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Say($"{ImportFile} could not be read: {ex.Message}", Theme.Error);
                return;
            }
        }
        // Before the codes: a copied item may have lines that start with "{" too ("{ Prefix Modifier ... }").
        if (CopiedItem.Is(text))
        {
            Disarm();
            if (text.Length > FoulbornProtocol.MaxItemTextLength) text = PobSelection.Reduce(text);
            if (text.Length > FoulbornProtocol.MaxItemTextLength) Say("That is too long for one copied item.", Theme.Error);
            else
            {
                _client.RequestItemText(text);
                Say("Reading the copied item...", Theme.TextMuted);
            }
            return;
        }
        // Several codes (a whole character, e.g. converted from Path of Building) are made straight into the inventory, and
        // the pasted slash commands (/set_level, /gem, /add_passive...) are run in order. One code goes on the item to edit.
        var codes = FoulbornItemCode.Lines(text);
        var commands = FoulbornItemCode.Commands(text);
        bool confirmed = _armedText is not null && _armedText == text;
        Disarm();
        if (codes.Count > 1 || commands.Count > 0)
        {
            // The commands are listed first and run only on a second click (the GM Commands tab asks the same for its
            // destructive ones); the items wait with them, so the paste goes as a whole or not at all.
            if (commands.Count > 0 && !confirmed)
            {
                Arm(text);
                foreach (string command in commands) _context.Logger.Info($"[import] command to confirm: {command}");
                string listed = string.Join("  ", commands.Take(4)) + (commands.Count > 4 ? $"  (+{commands.Count - 4} more, see the client log)" : "");
                Say($"This paste runs {commands.Count} chat command(s): {listed}. Press Confirm within {ConfirmWindow:0} s to run them"
                    + (codes.Count > 0 ? $" and make {codes.Count} item(s)." : "."), Theme.Warning);
                return;
            }
            if (codes.Count > 0) SendImport(codes);
            // With items, the commands wait for them (OnImportCompleted releases them once no item waits, PastedCommands
            // drops them after its hold limit); a paste of commands alone does not release commands still waiting.
            _commands.Add(commands, waitForItems: codes.Count > 0);
            Say($"Importing {codes.Count} item(s) into your inventory and running {commands.Count} command(s)...", Theme.TextMuted);
            return;
        }
        // One code: the line that holds it (comments or headers copied around it do not matter).
        if (FoulbornItemCode.Parse(codes.Count == 1 ? codes[0] : text, out string? error) is not { } code)
        {
            Say(text.Length == 0
                ? $"The clipboard is empty (copy the text itself, not the file) and there is no {ImportFile}."
                : $"{error} ({source}: {text.Length} characters, \"{Preview(text)}\")", Theme.Error);
            return;
        }
        if (code.IsSimple)
        {
            // A gem or a plain item has nothing to edit: it goes straight into the inventory.
            SendImport([codes.Count == 1 ? codes[0] : text]);
            Say($"Making {code.Gem ?? code.Item}...", Theme.TextMuted);
            return;
        }
        _pendingHeldId = null;
        StartImport(code);
    }

    // The copied item's lines that are no modifier the server knows, shown once the item is loaded.
    private IReadOnlyList<FbTextMod> _unread = [];

    private void OnItemText(FbItemTextResponse response)
    {
        if (response.Code is null || FoulbornItemCode.Parse(response.Code, out string? error) is not { } code)
        {
            Say(response.Error ?? "The copied item could not be read.", Theme.Error);
            return;
        }
        if (code.IsSimple)
        {
            SendImport([response.Code]);
            Say($"Making {code.Gem ?? code.Item}...", Theme.TextMuted);
            return;
        }
        _pendingHeldId = null;
        StartImport(code);
        _unread = response.Problems;
        foreach (FbTextMod p in _unread) _context.Logger.Warn($"[import] not read, or not in full: {p.Line}: {p.Problem}");
    }

    /// <summary>The loaded item's lines that were left out, listed over the preview; what to add to the message.</summary>
    private string ShowUnread()
    {
        if (_unread.Count == 0) return "";
        var unread = _unread;
        _unread = [];
        _preview?.CustomResult($"Not read, or not in full: {unread.Count} line(s) (listed above).", Theme.Warning, unread);
        return $" {unread.Count} line(s) of the copied item were not read in full.";
    }

    private void Arm(string text)
    {
        _armedText = text;
        _armedFor = ConfirmWindow;
        _preview?.SetImportArmed(true);
    }

    private void Disarm()
    {
        if (_armedText is null) return;
        _armedText = null;
        _armedFor = 0f;
        _preview?.SetImportArmed(false);
    }

    /// <summary>Where Import reads codes from when the clipboard holds none (next to the presets).</summary>
    public static string ImportFile => Path.Combine(Path.GetDirectoryName(PresetStore.DefaultPath)!, "import.txt");

    private static string Preview(string text)
    {
        string flat = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return flat.Length > 40 ? flat[..40] + "..." : flat;
    }

    /// <summary>One code onto the draft: its unique or base is loaded, then its modifiers.</summary>
    private void StartImport(FoulbornItemCode code)
    {
        _client.DropItemText();
        _pendingCode = code;
        _unread = [];
        _draft.Free = true;
        ShowFree();
        SwitchMode(code.Unique is not null ? FoulbornMode.Unique : FoulbornMode.Base, force: true);
        if (code.Unique is not null) _client.RequestUniqueDetail(code.Unique);
        else _client.RequestBaseDetail(code.BaseId ?? "", code.ItemLevel);
        Say($"Importing {code.Unique ?? code.BaseId} with {code.Mods.Count} modifiers...", Theme.TextMuted);
    }

    // An answer that never comes (the connection dropped) does not block Import for good.
    private const long ImportAnswerMs = 60_000;
    private long? _importSentAt;

    private void SendImport(IReadOnlyList<string> codes)
    {
        _importSentAt = Environment.TickCount64;
        _client.RequestImport(codes);
    }

    private void OnImportCompleted(FbImportResponse response, bool latest)
    {
        // A late answer (to an Import sent before the last one, past its timeout) still brings back its waiting codes.
        if (latest) _importSentAt = null;
        _waiting.AddRange(response.Remaining ?? []);
        // Every pasted item is in: the pasted commands go now. While items still wait, so do the commands.
        if (_waiting.Count == 0 && _importSentAt is null) _commands.ItemsDone();
        string waiting = _waiting.Count == 0 ? ""
            : response.Busy
                ? $" The server was still making another item (a preview or Generate): {_waiting.Count} item(s) wait. Press Import again in a moment."
                : $" Inventory full: {_waiting.Count} item(s) wait. Make room (stash) and press Import again.";
        if (_commands.Held)
            waiting += $" {_commands.Count} pasted command(s) wait for these items (dropped if not made within {PastedCommands.HoldLimit / 60f:0} minutes).";
        string text = $"{response.Made} item(s) made.{waiting}"
            + (response.Problems.Count > 0 ? $" {response.Problems[0]}" + (response.Problems.Count > 1 ? $" (+{response.Problems.Count - 1} more, see the client log)" : "") : "");
        foreach (string problem in response.Problems) _context.Logger.Warn($"[import] {problem}");
        bool clean = response.Problems.Count == 0 && _waiting.Count == 0;
        Say(text, clean ? Theme.Success : Theme.Warning);
        _context.Game.Toasts.Show("Item Creator", text, clean ? ToastSeverity.Success : ToastSeverity.Warning);
    }

    /// <summary>Edit: the held item becomes the draft; Generate then replaces it on the cursor.</summary>
    private void OnHeld(FbHeldItemResponse response)
    {
        if (response.Code is null || FoulbornItemCode.Parse(response.Code, out _) is not { } code)
        {
            Say(response.Error ?? "Nothing is held.", Theme.Warning);
            return;
        }
        _pendingHeldId = response.ItemId;
        StartImport(code);
    }

    private void FinishImport()
    {
        _draft.ReplaceHeldId = _pendingHeldId;
        _pendingHeldId = null;
    }

    /// <summary>The import's item is loaded: ask for its modifiers. False when no import is waiting.</summary>
    private bool ContinueImport()
    {
        if (_pendingCode is not { } code) return false;
        if (code.Mods.Count == 0)
        {
            _pendingCode = null;
            _draft.ApplyCode(code, []);
            FinishImport();
            ShowFree();
            ItemChanged(newItem: true);
            string left = ShowUnread();
            Say("Imported an item without modifiers." + left, left.Length == 0 ? Theme.Success : Theme.Warning);
            return true;
        }
        _client.RequestModLookup([.. code.Mods.Select(m => m.Id).Distinct(StringComparer.Ordinal)]);
        return true;
    }

    private void OnModLookup(FbModLookupResponse response)
    {
        if (_pendingCode is not { } code) return;
        _pendingCode = null;
        if (response.Error is { } error)
        {
            Say(error, Theme.Error);
            return;
        }
        // Editing the held item: a modifier the Creator cannot set would be deleted from it by Generate. The item is
        // loaded as a new one instead, and Generate leaves the held item alone.
        bool editRefused = _pendingHeldId is not null && response.Missing.Count > 0;
        if (editRefused) _pendingHeldId = null;
        _draft.ApplyCode(code, response.Mods);
        FinishImport();
        ShowFree();
        ItemChanged(newItem: true);
        if (editRefused)
        {
            Say($"The held item has modifier(s) the Creator cannot set ({string.Join(", ", response.Missing)}): it cannot be edited "
                + "without losing them. Loaded as a new item instead; Generate will not replace the held item.", Theme.Warning);
            return;
        }
        string missing = response.Missing.Count == 0 ? "" : $" Unknown modifier(s) left out: {string.Join(", ", response.Missing)}.";
        string what = _draft.ReplaceHeldId is null ? "Imported" : "Editing the held item:";
        string after = _draft.ReplaceHeldId is null ? "" : " Generate replaces it.";
        string unread = ShowUnread();
        Say($"{what} {_draft.Mods.Count} modifiers (free mode).{after}{missing}{unread}", missing.Length + unread.Length == 0 ? Theme.Success : Theme.Warning);
    }

    /// <summary>Export: the item as a code on the clipboard (paste it back with Import, or keep it anywhere).</summary>
    private void ExportCode()
    {
        if (!_draft.HasItem)
        {
            Say("Choose an item first.", Theme.Warning);
            return;
        }
        string code = _draft.ToCode().Write();
        try
        {
            _context.Game.Clipboard.SetText(code);
            Say($"Item code copied to the clipboard ({code.Length} characters).", Theme.Success);
        }
        catch (Exception ex)
        {
            Say("The clipboard could not be written: " + ex.Message, Theme.Error);
        }
    }

    private void ToggleVestigial()
    {
        if (!_draft.Free) return;
        _draft.Vestigial = !_draft.Vestigial;
        DraftChanged();
    }

    /// <summary>Mirrored or not: taken off a held item (Edit, then Generate), Harvest and currency work on it again.</summary>
    private void ToggleMirrored()
    {
        if (!_draft.Free) return;
        _draft.Mirrored = !_draft.Mirrored;
        DraftChanged();
    }

    /// <summary>The socket popup's layout (free mode): "" gives the base's own sockets.</summary>
    private void SetSockets(string layout)
    {
        if (!_draft.Free || layout == _draft.Sockets) return;
        _draft.Sockets = layout;
        DraftChanged();
    }

    /// <summary>Foulborn: auto (with a mutated modifier) -> yes -> no -> auto.</summary>
    private void CycleFoulborn()
    {
        if (!_draft.Free) return;
        _draft.ForceFoulborn = _draft.ForceFoulborn switch { null => true, true => false, false => null };
        DraftChanged();
    }

    private void ChangeRarity(string rarity)
    {
        if (_draft.Mode != FoulbornMode.Base || rarity == _draft.Rarity) return;
        _draft.Rarity = rarity;
        if (rarity != "rare" && !_draft.Free)
            foreach (var mod in _draft.Mods.Where(m => m.Fractured)) mod.Fractured = false;
        DraftChanged();
    }

    private void LoadPreset(FoulbornPreset preset)
    {
        _draft.Load(preset);
        ShowModeCaptions();
        _source?.SetMode(_draft.Mode);
        ShowFree();
        ItemChanged(newItem: true);
        Say($"Loaded preset \"{preset.Name}\"; the server checks it again for the preview.", Theme.Text);
    }

    /// <summary>A new item (or mode): every part starts over from the draft.</summary>
    private void ItemChanged(bool newItem)
    {
        if (newItem)
        {
            _client.DropItemText();
            _customPending = false;
            StopEdit();
            _preview?.CustomResult("", Theme.TextMuted, []);
            _preview?.CloseSockets();
        }
        _browser?.SetDraft(_draft, newItem);
        _editor?.SetDraft(_draft);
        _crucible?.SetDraft(_draft, newItem);
        ShowView();
        _preview?.ShowDraft(_draft);
        ShowProgress();
        if (newItem) _generateResult?.Hide();
        if (_draft.HasItem) RequestPreview(now: true);
    }

    /// <summary>The draft changed: the lists follow and a preview is asked for once the edits settle.</summary>
    private void DraftChanged()
    {
        if (_editing is { } editing && !_draft.Mods.Contains(editing)) StopEdit();
        _editor?.ShowRows(_editor.Selected);
        _browser?.Refresh();
        _crucible?.Refresh();
        ShowView();
        _preview?.ShowDraft(_draft);
        ShowProgress();
        _generateResult?.Hide();
        if (_draft.HasItem) _previewIn = PreviewDelay;
    }

    private void RequestPreview(bool now)
    {
        if (!_draft.HasItem) return;
        if (!now) { _previewIn = PreviewDelay; return; }
        _previewIn = -1f;
        _askedMods = [.. _draft.Mods];
        _client.RequestPreview(_draft.ToSpec());
        _preview?.Status("Checking with the server...", Theme.TextMuted);
    }

    private void OnPreview(FbBuildResponse response)
    {
        if (_preview is null || !_draft.HasItem) return;
        if (response.Success && response.Preview is { } preview)
        {
            _previewMods = _askedMods;
            _preview.Show(preview);
            _preview.Status(preview.Foulborn ? "Valid Foulborn item. This is what Generate gives." : "Valid item. This is what Generate gives.", Theme.Success);
        }
        else
        {
            _previewMods = _askedMods;
            _preview.ShowErrors(Reasons(response, _askedMods), _askedMods);
            _preview.Status(RefusedItem.Worded(response.Message, _askedMods), Theme.Error);
        }
    }

    private static IReadOnlyList<string> Reasons(FbBuildResponse response, IReadOnlyList<DraftMod> mods) =>
        [.. (response.Errors.Count > 0 ? response.Errors : [response.Message]).Select(e => RefusedItem.Worded(e, mods))];

    private void Generate()
    {
        if (!_draft.HasItem)
        {
            Say("Choose a unique or a base first.", Theme.Warning);
            return;
        }
        if (!_client.Generate(_draft.ToSpec()))
        {
            Say("The last item is still being made.", Theme.Warning);
            return;
        }
        _madeMods = [.. _draft.Mods];
        _preview?.SetGenerating(true);
        Say("Generating...", Theme.TextMuted);
    }

    private void OnGenerated(FbBuildResponse response)
    {
        _preview?.SetGenerating(false);
        if (response.Preview is { } preview)
        {
            _previewMods = _madeMods;
            _preview?.Show(preview);
        }
        if (response.Success && response.Delivered)
        {
            // The held item is replaced (or gone): a later Generate makes a new item instead of replacing again.
            _draft.ReplaceHeldId = null;
            Say(response.Message, Theme.Success);
            _generateResult?.Show(true, response.Message);
            _context.Game.Toasts.Show("Item Creator", response.Message, ToastSeverity.Success);
        }
        else
        {
            string reason = RefusedItem.Worded(response.Message, _madeMods);
            Say(reason, Theme.Error);
            _generateResult?.Show(false, reason);
            if (response.Errors.Count > 0 && response.Preview is null)
            {
                _previewMods = _madeMods;
                _preview?.ShowErrors(Reasons(response, _madeMods), _madeMods);
            }
            _context.Game.Toasts.Show("Item Creator", reason, ToastSeverity.Error);
        }
    }

    /// <summary>The step badges and the slot counters follow the draft.</summary>
    private void ShowProgress()
    {
        var (chosen, hasMods) = ItemSteps.Of(_draft);
        bool[] done = [chosen, hasMods, hasMods, false];
        for (int i = 0; i < _steps.Length; i++) _steps[i].Set(done[i]);

        var (prefixes, suffixes, fractured, foulborn) = SlotCount.Of(_draft);
        // A unique has no affix slots of its own; a base shows Foulborn only in free mode, once it has one.
        bool affixes = _draft.Mode == FoulbornMode.Base;
        (SlotGroup Group, bool Shown)[] groups =
        [
            (new("Prefixes", prefixes.Used, prefixes.Max), chosen && affixes),
            (new("Suffixes", suffixes.Used, suffixes.Max), chosen && affixes),
            (new("Fractured", fractured, 1), chosen),
            (new("Foulborn", foulborn, 1), chosen && (!affixes || foulborn > 0)),
        ];
        var places = new Queue<SlotPlace>(SlotRow.Place([.. groups.Where(g => g.Shown).Select(g => g.Group)], WindowLayout.Current.ModifierWidth));
        float panelWidth = WindowLayout.Current.ModifierWidth + 48f;
        for (int i = 0; i < _slots.Length; i++)
        {
            var (caption, boxes) = _slots[i];
            SlotPlace? place = groups[i].Shown ? places.Dequeue() : null;
            if (caption is not null)
            {
                caption.Visible = place is not null;
                if (place is not null)
                {
                    UiPlace.At(caption, 24f + place.Caption, SlotRow.Top, place.CaptionWidth, SlotRow.Height, panelWidth, SlotRow.PanelHeight);
                    caption.Text = groups[i].Group.Caption;
                }
            }
            for (int k = 0; k < boxes.Length; k++)
            {
                bool shown = place is not null && k < place.Boxes;
                void Box(IUiControl? box, bool visible)
                {
                    if (box is null) return;
                    box.Visible = visible;
                    if (visible) UiPlace.At(box, 24f + place!.FirstBox + k * SlotRow.Pitch, SlotRow.Top + (SlotRow.Height - SlotRow.BoxSize) / 2f,
                        SlotRow.BoxSize, SlotRow.BoxSize, panelWidth, SlotRow.PanelHeight);
                }
                Box(boxes[k].Box, shown);
                Box(boxes[k].On, shown && k < groups[i].Group.Used);
            }
        }
    }

    private void Say(string text, string colour)
    {
        // A new status (Generating..., still being made) is not hidden under the last result.
        _generateResult?.Hide();
        if (_shown) _main.SetStatus(text, colour);
        _preview?.Status(text, colour);
    }

    public void Dispose()
    {
        _client.ClassesReceived -= OnClasses;
        _client.UniqueDetailReceived -= OnUniqueDetail;
        _client.BaseDetailReceived -= OnBaseDetail;
        _client.ModLookupReceived -= OnModLookup;
        _client.ModTextReceived -= OnModText;
        _client.ImportCompleted -= OnImportCompleted;
        _client.HeldReceived -= OnHeld;
        _client.ItemTextReceived -= OnItemText;
        _client.PreviewReceived -= OnPreview;
        _client.GenerateCompleted -= OnGenerated;
        if (_browser is not null) _keptBrowser = _browser.Current;
        if (_crucible is not null) _keptCrucible = _crucible.Current;
        _source?.Dispose();
        _browser?.Dispose();
        _editor?.Dispose();
        _crucible?.Dispose();
        _preview?.Dispose();
        _popup?.Dispose();
        _popup = null;
        _source = null;
        _browser = null;
        _editor = null;
        _crucible = null;
        _preview = null;
        _presets = null;
        if (ReferenceEquals(UiBits.Tips, _tips)) UiBits.Tips = null;
        _tips?.Dispose();
        _tips = null;
        _layout = null;
    }
}
