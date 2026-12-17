using DualMod.AllTheCommands.Client.Net;
using DualMod.AllTheCommands.Client.Ui;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Foulborn;

/// <summary>
/// The modifier browser: one pool at a time, filtered by side (prefix or suffix), category (the modifier's tags), and
/// text (id, affix name, wording or source unique). Every list is the server's: only modifiers the chosen base or unique
/// can have, and none that is already on the item or shares a family with one of its modifiers.
/// </summary>
public sealed class AffixBrowser : IDisposable
{
    /// <summary>As many as the list shows: a page of it, unless it scrolls (gen_ui.py: browser_list_host).</summary>
    public const int PageSize = 8;

    /// <summary>Entries asked for at a time.</summary>
    private int Page => _scrolls ? ListStyle.ServerPage : PageSize;
    private bool _scrolls = ListStyle.Current.Scrolls;

    private static float ListWidth => WindowLayout.Current.ModifierList;
    private const string AllTags = "All categories";
    private static readonly string[] Sides = ["Both sides", "Prefixes only", "Suffixes only"];
    // The classes Eldritch Embers and Ichors work on (ItemRolls.EldritchImplicit).
    private static readonly HashSet<string> EldritchClasses = new(StringComparer.Ordinal) { "Helmet", "Body Armour", "Gloves", "Boots" };

    private readonly FoulbornClient _client;
    private readonly ScrollingList _list;
    private readonly PolledTextBox _search;
    private readonly DropList _poolCombo, _sideCombo, _tagCombo;
    private readonly ILabel? _hint, _addCaption;
    private readonly IUiControl? _sideHost;

    private List<(string Pool, string Label)> _pools = [];
    private IReadOnlyList<FbModInfo> _mods = [];
    private List<string> _tags = [];
    private FoulbornDraft? _draft;
    private int _offset, _total;
    private readonly PagerView _pager;
    private readonly PagerState _pages = new();
    private int _selected = -1;
    private string _signature = "";
    private int _poolIndex, _sideIndex;
    private string? _tag, _pendingTag;
    private int _pendingOffset;

    /// <summary>What the list is set to (pool, side, category, search, page), to reopen the window on it.</summary>
    public sealed record State(int Pool, int Side, string? Tag, string Search, int Offset);

    /// <summary>The list's settings now, from managed copies only (safe after the game freed the controls).</summary>
    public State Current => new(_poolIndex, _sideIndex, _tag, _search.Seen, _offset);

    /// <summary>Puts the list back on <paramref name="state"/>, after <see cref="SetDraft"/> filled the pools.</summary>
    public void Restore(State state)
    {
        if (state.Pool >= 0 && state.Pool < _pools.Count) _poolCombo.SelectedIndex = state.Pool;
        if (state.Side >= 0 && state.Side < Sides.Length) _sideCombo.SelectedIndex = state.Side;
        _search.Write(state.Search);
        _pendingTag = state.Tag;
        _pendingOffset = state.Offset;
        Reload(state.Offset, force: true);
    }

    /// <summary>Raised with the chosen modifier and its pool when the player adds it.</summary>
    public event Action<FbModInfo, string>? AddRequested;

    public AffixBrowser(IClientContext context, FoulbornClient client, IUiWindow layout, DropPopup popup)
    {
        _client = client;
        _hint = layout.Find<ILabel>("browser_hint");
        _addCaption = UiBits.CaptionOf(layout, "browser_add_button");
        _sideHost = layout.Find<IUiControl>("side_host");

        _poolCombo = new DropList(layout, "pool_host", popup, WindowLayout.Current.FilterWidth, ["-"]);
        _poolCombo.SelectionChanged += _ => { _tags = []; Reload(0, force: true); };
        _sideCombo = new DropList(layout, "side_host", popup, WindowLayout.Current.FilterWidth, Sides);
        _sideCombo.SelectionChanged += _ => Reload(0, force: true);
        _tagCombo = new DropList(layout, "tag_host", popup, WindowLayout.Current.FilterWidth, [AllTags]);
        _tagCombo.SelectionChanged += _ => Reload(0, force: true);

        _search = new PolledTextBox(layout.Require<ITextBox>("browser_search_box"), 64)
            .WithHint(layout.Find<ILabel>("browser_search_placeholder"), WindowLayout.Current.FilterWidth);
        _search.Settled += _ => Reload(0, force: true);

        _pager = new PagerView(layout, "browser", WindowLayout.Current.BrowserPager);
        _pager.PageChosen += page => Reload((page - 1) * Page, force: true);
        if (layout.Find<IButton>("browser_add_button") is { } add)
            add.Clicked += AddSelected;

        _list = new ScrollingList(context, layout.Require<IUiControl>("browser_list_host"), "atc_fb_mods", ListWidth, PageSize * Theme.ModifierRowHeight,
            scrollbarRoom: ScrollingList.PagedRoom, look: RowLook.Modifier, fullWhenItFits: true);
        _list.RowSelected += i => _selected = i;
        _client.ModsReceived += OnMods;
        ShowMessage("Choose an item first.");
    }

    public string Pool => _poolCombo.SelectedIndex >= 0 && _poolCombo.SelectedIndex < _pools.Count ? _pools[_poolCombo.SelectedIndex].Pool : "";

    /// <summary>The pools the draft's item can draw from (unique: its Foulborn modifiers first when it has any).</summary>
    public void SetDraft(FoulbornDraft draft, bool newItem)
    {
        _draft = draft;
        if (newItem)
        {
            _pools = draft.Mode == FoulbornMode.Unique
                ? [.. (draft.UniqueMutations > 0 ? new[] { (FoulbornPool.Mutated, "Foulborn mods") } : []),
                   (FoulbornPool.UniqueImplicit, "Unique implicits"), (FoulbornPool.Affix, draft.Free ? "Affixes" : "Fractured affix"),
                   (FoulbornPool.Corrupted, "Corruption implicits")]
                : [(FoulbornPool.Affix, "Affixes"), (FoulbornPool.Essence, "Essence mods"), (FoulbornPool.UniqueImplicit, "Unique implicits"),
                   .. (EldritchClasses.Contains(draft.Base?.ClassId ?? "") ? new[] { (FoulbornPool.Eldritch, "Eldritch implicits") } : []),
                   (FoulbornPool.Corrupted, "Corruption implicits")];
            // Free mode: every modifier of the game data, as an explicit or as an implicit.
            if (draft.Free)
                _pools = [(FoulbornPool.AnyExplicit, "ALL mods: explicit"), (FoulbornPool.AnyImplicit, "ALL mods: implicit"),
                    (FoulbornPool.AnyEnchant, "ALL mods: enchant"), (FoulbornPool.AnyScourge, "ALL mods: scourge"), .. _pools];
            _poolCombo.Refill([.. _pools.Select(p => p.Label)], null);
            _tags = [];
        }
        Reload(0, force: newItem);
    }

    /// <summary>The item changed (a modifier added or removed, another level): the list follows it.</summary>
    public void Refresh() => Reload(0, force: false);

    public void OnFrame(float deltaSeconds)
    {
        _search.OnFrame(deltaSeconds);
        if (_scrolls != ListStyle.Current.Scrolls)
        {
            _scrolls = !_scrolls;
            Reload(_offset + _list.TopIndex, force: true);
        }
        _list.OnFrame();
    }

    private void Reload(int offset, bool force)
    {
        if (_draft is not { HasItem: true } draft || Pool.Length == 0)
        {
            ShowMessage("Choose an item first.");
            return;
        }
        offset = PagedRows.PageStart(offset, Page);
        bool sided = Pool is FoulbornPool.Affix or FoulbornPool.Essence or FoulbornPool.AnyExplicit;
        string side = sided ? _sideCombo.SelectedIndex switch { 1 => "prefix", 2 => "suffix", _ => "" } : "";
        string tag = _tagCombo.SelectedIndex > 0 && _tagCombo.SelectedIndex - 1 < _tags.Count ? _tags[_tagCombo.SelectedIndex - 1] : "";
        _poolIndex = _poolCombo.SelectedIndex;
        _sideIndex = _sideCombo.SelectedIndex;
        _tag = tag.Length > 0 ? tag : null;
        // A Foulborn modifier replaces a slot, so only the ones already chosen are left out; any other pool leaves out the
        // item's modifiers and their families.
        bool mutated = Pool == FoulbornPool.Mutated;
        // Free mode leaves nothing out: the same modifier twice, or two of one family, are allowed.
        var excludeIds = draft.Free ? [] : draft.Ordinary.Select(m => m.Info.Id).ToList();
        var excludeFamilies = mutated || draft.Free ? [] : draft.Ordinary.SelectMany(m => m.Info.Families).Distinct().ToList();
        var request = new FbModsRequest(0, Pool, draft.Base?.Id ?? "", draft.Mode == FoulbornMode.Unique ? draft.Unique?.Name ?? "" : "",
            draft.ItemLevel, _search.Text, side, tag, offset, Page, excludeIds, excludeFamilies);
        string signature = $"{request with { RequestId = 0, ExcludeIds = [], ExcludeFamilies = [] }}|{draft.Corrupted || draft.Volatile}|{string.Join(',', excludeIds)}|{string.Join(',', excludeFamilies)}";
        if (!force && signature == _signature) return;
        _signature = signature;
        _client.RequestMods(request);
        if (_sideHost is not null) _sideHost.Visible = sided;
        ShowHint(draft, Pool switch
        {
            FoulbornPool.AnyScourge => "Free: + upside, - downside",
            _ when FoulbornPool.IsAny(Pool) => "Free: every modifier",
            FoulbornPool.Mutated => "Each replaces its original",
            FoulbornPool.UniqueImplicit => $"Up to {FoulbornProtocol.MaxUniqueImplicits} extra",
            FoulbornPool.Corrupted => draft.Corrupted || draft.Volatile ? $"Up to {FoulbornProtocol.MaxCorruptedImplicits}" : "Corrupt the item first",
            FoulbornPool.Eldritch => "One Exarch, one Eater",
            FoulbornPool.Essence when draft.Mode == FoulbornMode.Unique => "One, fractured",
            FoulbornPool.Essence => "Any item level",
            _ when draft.Mode == FoulbornMode.Unique => "One, fractured",
            _ => $"Item level {draft.ItemLevel}",
        });
        if (_addCaption is not null) _addCaption.Text = mutated ? "Replace original" : "Add to item";
    }

    /// <inheritdoc cref="ScrollingList.OnScreen"/>
    public bool OnScreen { set => _list.OnScreen = value; }

    /// <summary>Whose modifiers these are, and what the pool allows when there is room for both. Beside the Crucible switch
    /// there is little: what the pool allows goes first then.</summary>
    private void ShowHint(FoulbornDraft draft, string rule)
    {
        bool beside = draft.ShowsCrucible;
        WindowLayout at = WindowLayout.Current;
        float room = at.BrowserHint(beside);
        if (_hint is not null)
            UiPlace.At(_hint, WindowLayout.BrowserHintLeft, 24f, room, 34f, at.BrowserPager.ParentWidth, at.BrowserPager.ParentHeight);
        string item = $"for {(draft.Mode == FoulbornMode.Unique ? draft.Unique?.Name : null) ?? draft.Base?.Name}";
        string both = $"{item} - {rule}";
        UiBits.Set(_hint, TextFit.LineWidth(both, "SmallNormalSC") <= room ? both : beside ? rule : item, room, TextFit.SmallCaps);
    }

    private void OnMods(FbModsResponse response)
    {
        if (response.Pool != Pool) return;
        if (response.Error is { } error && response.Mods.Count == 0)
        {
            ShowMessage(error);
            return;
        }
        _mods = response.Mods;
        _total = response.Total;
        _offset = response.Offset;
        _selected = -1;
        if (!_tags.SequenceEqual(response.Tags))
        {
            string? keep = _pendingTag ?? _tagCombo.SelectedText;
            _tags = [.. response.Tags];
            _tagCombo.Refill([AllTags, .. _tags], keep);
            // Reopened on a category: its list is asked for now that the category is in the picker.
            if (_pendingTag is { } pending)
            {
                _pendingTag = null;
                if (_tags.Contains(pending))
                {
                    Reload(_pendingOffset, force: true);
                    return;
                }
            }
        }
        var rows = _mods.Select(m => new ListRow(m.Lines.Count == 0 ? m.Id : string.Join(" / ", m.Lines), Theme.Text,
            Tooltip: () => Tooltip(m))).ToList();
        if (rows.Count == 0)
            rows.Add(new ListRow(Pool == FoulbornPool.Corrupted && _draft is { Corrupted: false, Volatile: false }
                ? "Corrupt the item first" : "Nothing matches (or it would clash with the item)", Theme.TextFaint, Selectable: false));
        _list.SetRows(rows);
        _pages.At(_offset, _total, Page);
        _pager.Show(_pages);
    }

    private void AddSelected()
    {
        if (_selected < 0 || _selected >= _mods.Count) return;
        AddRequested?.Invoke(_mods[_selected], Pool);
    }

    /// <summary>Everything the game data says about a modifier.</summary>
    public static TooltipContent Tooltip(FbModInfo m)
    {
        var sections = new List<TooltipSection>
        {
            new([.. m.Lines.Select(l => new TooltipLine(l, FoulbornColours.Modifier))]),
        };
        var facts = new List<TooltipLine>
        {
            new($"{Kind(m)}{(m.Tier > 0 ? $" - tier {m.Tier}" : "")} - item level {m.Level}", Theme.Text),
            new($"Id: {m.Id}", Theme.TextMuted),
        };
        if (m.Source.StartsWith("Replaces", StringComparison.Ordinal)) facts.Add(new TooltipLine(m.Source, FoulbornColours.Mutated));
        else if (m.Source.Length > 0 && m.Source is not ("Prefix" or "Suffix"))
            facts.AddRange(TextFit.Wrap($"From: {m.Source}", 70).Select(line => new TooltipLine(line, Theme.TextMuted)));
        foreach (FbStatRange s in m.Stats)
            facts.Add(new TooltipLine($"{s.Stat}: {(s.Min == s.Max ? s.Min.ToString(System.Globalization.CultureInfo.InvariantCulture) : $"{s.Min} to {s.Max}")}", Theme.TextFaint));
        if (m.Crucible is { } crucible)
        {
            facts.Add(new TooltipLine($"Crucible slot {string.Join(", ", crucible.Columns.Select(c => c + 1))}", FoulbornColours.Scourge));
            if (crucible.Doubtful)
                facts.AddRange(TextFit.Wrap("May not work: the server's code does not name every stat of it.", 70).Select(l => new TooltipLine(l, Theme.TextMuted)));
        }
        if (m.Tags.Count > 0) facts.Add(new TooltipLine($"Categories: {string.Join(", ", m.Tags)}", Theme.TextFaint));
        sections.Add(new TooltipSection(facts));
        string title = m.Name.Length > 0 ? m.Name : Kind(m);
        return new TooltipContent(title, sections, Theme.Gold);
    }

    public static string Kind(FbModInfo m) => m.Id.StartsWith("MutatedUnique", StringComparison.Ordinal) ? "Foulborn modifier"
        : m.Generation switch
        {
            1 => "Prefix",
            2 => "Suffix",
            3 => "Unique / implicit modifier",
            FoulbornProtocol.CorruptedGeneration => "Corruption implicit",
            FoulbornProtocol.ExarchGeneration => "Searing Exarch implicit",
            FoulbornProtocol.EaterGeneration => "Eater of Worlds implicit",
            _ when m.Crucible is not null => "Crucible modifier",
            _ => $"Generation {m.Generation}",
        };

    private void ShowMessage(string text)
    {
        _mods = [];
        _selected = -1;
        _list.SetRows([new ListRow(text, Theme.TextFaint, Selectable: false)]);
        _pages.At(0, 0, Page);
        _pager.Show(_pages);
    }

    public void Dispose()
    {
        _client.ModsReceived -= OnMods;
        AddRequested = null;
        _list.Dispose();
    }
}
