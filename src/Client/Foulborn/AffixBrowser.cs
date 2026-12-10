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
    private const int PageSize = 50;
    private static float ListWidth => WindowLayout.Current.ModifierList;
    private const string AllTags = "All categories";
    private static readonly string[] Sides = ["Both sides", "Prefixes only", "Suffixes only"];
    // The classes Eldritch Embers and Ichors work on (ItemRolls.EldritchImplicit).
    private static readonly HashSet<string> EldritchClasses = new(StringComparer.Ordinal) { "Helmet", "Body Armour", "Gloves", "Boots" };

    private readonly FoulbornClient _client;
    private readonly ScrollingList _list;
    private readonly PolledTextBox _search;
    private readonly IComboBox _poolCombo, _sideCombo, _tagCombo;
    private readonly ILabel? _page, _hint, _addCaption;
    private readonly IUiControl? _sideHost;

    private List<(string Pool, string Label)> _pools = [];
    private IReadOnlyList<FbModInfo> _mods = [];
    private List<string> _tags = [];
    private FoulbornDraft? _draft;
    private int _offset, _total;
    private int _selected = -1;
    private string _signature = "";

    /// <summary>Raised with the chosen modifier and its pool when the player adds it.</summary>
    public event Action<FbModInfo, string>? AddRequested;

    public AffixBrowser(IClientContext context, FoulbornClient client, IUiWindow layout)
    {
        _client = client;
        IUiService ui = context.Game.Ui;
        _page = layout.Find<ILabel>("browser_page_label");
        _hint = layout.Find<ILabel>("browser_hint");
        _addCaption = UiBits.CaptionOf(layout, "browser_add_button");
        _sideHost = layout.Find<IUiControl>("side_host");

        _poolCombo = UiBits.Combo(ui, layout.Require<IUiControl>("pool_host"), "atc_fb_pool_combo", WindowLayout.Current.FilterWidth, 36f, ["-"]);
        _poolCombo.SelectionChanged += _ => { _tags = []; Reload(0, force: true); };
        _sideCombo = UiBits.Combo(ui, layout.Require<IUiControl>("side_host"), "atc_fb_side_combo", WindowLayout.Current.FilterWidth, 36f, Sides);
        _sideCombo.SelectionChanged += _ => Reload(0, force: true);
        _tagCombo = UiBits.Combo(ui, layout.Require<IUiControl>("tag_host"), "atc_fb_tag_combo", WindowLayout.Current.FilterWidth, 36f, [AllTags]);
        _tagCombo.SelectionChanged += _ => Reload(0, force: true);

        _search = new PolledTextBox(layout.Require<ITextBox>("browser_search_box"), 64);
        _search.Settled += _ => Reload(0, force: true);

        if (layout.Find<IButton>("browser_prev_button") is { } prev)
            prev.Clicked += () => { if (_offset > 0) Reload(Math.Max(0, _offset - PageSize), force: true); };
        if (layout.Find<IButton>("browser_next_button") is { } next)
            next.Clicked += () => { if (_offset + PageSize < _total) Reload(_offset + PageSize, force: true); };
        if (layout.Find<IButton>("browser_add_button") is { } add)
            add.Clicked += AddSelected;

        _list = new ScrollingList(context, layout.Require<IUiControl>("browser_list_host"), "atc_fb_mods", ListWidth, 12 * Theme.RowHeight, small: true, wrap: true);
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
            UiBits.Refill(_poolCombo, [.. _pools.Select(p => p.Label)], null);
            _tags = [];
        }
        Reload(0, force: newItem);
    }

    /// <summary>The item changed (a modifier added or removed, another level): the list follows it.</summary>
    public void Refresh() => Reload(0, force: false);

    public void OnFrame(float deltaSeconds)
    {
        _search.OnFrame(deltaSeconds);
        _list.OnFrame();
    }

    private void Reload(int offset, bool force)
    {
        if (_draft is not { HasItem: true } draft || Pool.Length == 0)
        {
            ShowMessage("Choose an item first.");
            return;
        }
        bool sided = Pool is FoulbornPool.Affix or FoulbornPool.Essence or FoulbornPool.AnyExplicit;
        string side = sided ? _sideCombo.SelectedIndex switch { 1 => "prefix", 2 => "suffix", _ => "" } : "";
        string tag = _tagCombo.SelectedIndex > 0 && _tagCombo.SelectedIndex - 1 < _tags.Count ? _tags[_tagCombo.SelectedIndex - 1] : "";
        // A Foulborn modifier replaces a slot, so only the ones already chosen are left out; any other pool leaves out the
        // item's modifiers and their families.
        bool mutated = Pool == FoulbornPool.Mutated;
        // Free mode leaves nothing out: the same modifier twice, or two of one family, are allowed.
        var excludeIds = draft.Free ? [] : draft.Mods.Select(m => m.Info.Id).ToList();
        var excludeFamilies = mutated || draft.Free ? [] : draft.Mods.SelectMany(m => m.Info.Families).Distinct().ToList();
        var request = new FbModsRequest(0, Pool, draft.Base?.Id ?? "", draft.Mode == FoulbornMode.Unique ? draft.Unique?.Name ?? "" : "",
            draft.ItemLevel, _search.Text, side, tag, offset, PageSize, excludeIds, excludeFamilies);
        string signature = $"{request with { RequestId = 0, ExcludeIds = [], ExcludeFamilies = [] }}|{draft.Corrupted || draft.Volatile}|{string.Join(',', excludeIds)}|{string.Join(',', excludeFamilies)}";
        if (!force && signature == _signature) return;
        _signature = signature;
        _client.RequestMods(request);
        if (_sideHost is not null) _sideHost.Visible = sided;
        UiBits.Set(_hint, Pool switch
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
        }, WindowLayout.Current.ModifierWidth - 340f, TextFit.Small);
        if (_addCaption is not null) _addCaption.Text = mutated ? "Replace original" : "Add to item";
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
            string? keep = _tagCombo.SelectedText;
            _tags = [.. response.Tags];
            UiBits.Refill(_tagCombo, [AllTags, .. _tags], keep);
        }
        var rows = _mods.Select(m => new ListRow(RowText(m), RowColour(m), Tooltip: () => Tooltip(m))).ToList();
        if (rows.Count == 0) rows.Add(new ListRow("Nothing matches (or it would clash with the item)", Theme.TextFaint, Selectable: false));
        _list.SetRows(rows);
        int pages = Math.Max(1, (_total + PageSize - 1) / PageSize);
        if (_page is not null) _page.Text = $"{_total} - page {_offset / PageSize + 1}/{pages}";
    }

    private void AddSelected()
    {
        if (_selected < 0 || _selected >= _mods.Count) return;
        AddRequested?.Invoke(_mods[_selected], Pool);
    }

    private string RowText(FbModInfo m)
    {
        string line = m.Lines.Count == 0 ? m.Id : string.Join(" / ", m.Lines);
        // Scourge modifiers (Hellscape*): "+" an upside, "-" a downside, "G" a shift gimmick.
        string side = m.Generation switch { 1 => "P", 2 => "S", 24 => "+", 25 => "-", 26 => "G", _ => "" };
        if (Pool == FoulbornPool.Essence) return $"{side} {line}";
        if (FoulbornPool.IsAny(Pool)) return $"{(side.Length > 0 ? side : m.Generation == 3 ? "I" : "?")} {line}";
        return Pool == FoulbornPool.Affix ? $"{side}{(m.Tier > 0 ? m.Tier.ToString(System.Globalization.CultureInfo.InvariantCulture) : "")} {line}" : line;
    }

    private string RowColour(FbModInfo m) => Pool switch
    {
        FoulbornPool.Mutated => FoulbornColours.Mutated,
        FoulbornPool.UniqueImplicit => FoulbornColours.UniqueImplicit,
        FoulbornPool.Corrupted => FoulbornColours.Corrupted,
        FoulbornPool.Eldritch => FoulbornColours.Eldritch,
        FoulbornPool.AnyScourge => FoulbornColours.Scourge,
        _ when FoulbornPool.IsAny(Pool) && m.Id.StartsWith("MutatedUnique", StringComparison.Ordinal) => FoulbornColours.Mutated,
        _ when FoulbornPool.IsAny(Pool) => FoulbornColours.Modifier,
        _ when _draft?.Mode == FoulbornMode.Unique && _draft.Free != true => FoulbornColours.Fractured,
        _ => FoulbornColours.Modifier,
    };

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
            _ => $"Generation {m.Generation}",
        };

    private void ShowMessage(string text)
    {
        _mods = [];
        _selected = -1;
        _list.SetRows([new ListRow(text, Theme.TextFaint, Selectable: false)]);
        if (_page is not null) _page.Text = string.Empty;
    }

    public void Dispose()
    {
        _client.ModsReceived -= OnMods;
        AddRequested = null;
        _list.Dispose();
    }
}
