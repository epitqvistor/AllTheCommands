using DualMod.AllTheCommands.Client.Net;
using DualMod.AllTheCommands.Client.Ui;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Foulborn;

/// <summary>
/// The left column: the unique selector (unique mode) or the item base selector (base mode). Both lists come from the
/// server a page at a time, searched by name and filtered by item class (ItemClasses, as the game data has them); the
/// unique list's toggle steps through the uniques that have a Foulborn version, all uniques, and the uniques' legacy
/// versions.
/// </summary>
public sealed class SourceSelector : IDisposable
{
    private const int PageSize = 40;
    private static float ListWidth => WindowLayout.Current.SourceList;
    private const string AllClasses = "All item classes";

    private readonly IClientContext _context;
    private readonly FoulbornClient _client;
    private readonly ScrollingList _list;
    private readonly PolledTextBox _search;
    private readonly ClassPicker _classPicker;
    private readonly IButton? _toggle;
    private readonly ILabel? _title, _count, _page, _toggleCaption;

    private IReadOnlyList<FbClassInfo> _classes = [];
    private List<string> _classIds = [""];
    private IReadOnlyList<FbUniqueInfo> _uniques = [];
    private IReadOnlyList<FbBaseInfo> _bases = [];
    private enum UniqueFilter { FoulbornOnly, All, Legacy }

    private string _mode = FoulbornMode.Unique;
    private UniqueFilter _filter = UniqueFilter.FoulbornOnly;
    private int _offset;
    private int _total;
    private string? _selectedKey;

    public event Action<FbUniqueInfo>? UniquePicked;
    public event Action<FbBaseInfo>? BasePicked;

    public SourceSelector(IClientContext context, FoulbornClient client, IUiWindow layout)
    {
        _context = context;
        _client = client;
        _title = layout.Find<ILabel>("source_title");
        _count = layout.Find<ILabel>("source_count_label");
        _page = layout.Find<ILabel>("source_page_label");
        _toggleCaption = UiBits.CaptionOf(layout, "source_toggle_button");

        _search = new PolledTextBox(layout.Require<ITextBox>("source_search_box"), 64);
        _search.Settled += _ => Reload(0);
        if (layout.Find<IButton>("source_clear_button") is { } clear)
            clear.Clicked += () => { _search.Write(string.Empty); _classPicker?.Select(0); _classPicker?.Close(); Reload(0); };

        _classPicker = new ClassPicker(context, layout);
        _classPicker.SetItems([AllClasses], 0);
        _classPicker.Changed += () => Reload(0);

        _toggle = layout.Find<IButton>("source_toggle_button");
        if (_toggle is { } toggle)
            toggle.Clicked += () =>
            {
                _filter = (UniqueFilter)(((int)_filter + 1) % 3);
                ShowToggle();
                // The class counts are of what the list shows: legacy versions or current uniques.
                FillClasses();
                Reload(0);
            };
        if (layout.Find<IButton>("source_prev_button") is { } prev)
            prev.Clicked += () => { if (_offset > 0) Reload(Math.Max(0, _offset - PageSize)); };
        if (layout.Find<IButton>("source_next_button") is { } next)
            next.Clicked += () => { if (_offset + PageSize < _total) Reload(_offset + PageSize); };

        _list = new ScrollingList(context, layout.Require<IUiControl>("source_list_host"), "atc_fb_src", ListWidth, 24 * Theme.RowHeight, wrap: true);
        _list.RowSelected += OnRowSelected;

        _client.ClassesReceived += OnClasses;
        _client.UniquesReceived += OnUniques;
        _client.BasesReceived += OnBases;
        ShowToggle();
        ShowMessage("Loading item data from the server...");
    }

    public void SetMode(string mode)
    {
        _mode = mode;
        _selectedKey = null;
        _classPicker.Close();
        UiBits.Set(_title, mode == FoulbornMode.Unique ? "1. CHOOSE A UNIQUE" : "1. CHOOSE A BASE", WindowLayout.Current.SourceWidth, TextFit.SmallCaps, Theme.Gold);
        ShowToggle();
        FillClasses();
        Reload(0);
    }

    public void OnFrame(float deltaSeconds)
    {
        _search.OnFrame(deltaSeconds);
        _list.OnFrame();
        _classPicker.OnFrame();
    }

    private void ShowToggle()
    {
        // It only filters uniques, so the item bases have no use for it.
        if (_toggle is not null) _toggle.Visible = _mode == FoulbornMode.Unique;
        if (_toggleCaption is null) return;
        _toggleCaption.Text = _filter switch
        {
            UniqueFilter.FoulbornOnly => "Foulborn: only",
            UniqueFilter.All => "Foulborn: all",
            _ => "Legacy versions",
        };
    }

    private void OnClasses(FbClassesResponse response)
    {
        if (!response.Available)
        {
            ShowMessage(response.Error ?? "The Item Creator is not available.");
            return;
        }
        _classes = response.Classes;
        FillClasses();
        Reload(0);
    }

    /// <summary>How many entries of the class the list can show: bases, legacy versions or current uniques.</summary>
    private int CountOf(FbClassInfo c) =>
        _mode != FoulbornMode.Unique ? c.Bases : _filter == UniqueFilter.Legacy ? c.Legacy : c.Uniques;

    /// <summary>The classes with something to show, each with its count; the chosen class stays chosen while it has.</summary>
    private void FillClasses()
    {
        string keep = ClassId;
        var shown = _classes.Where(c => CountOf(c) > 0).ToList();
        _classIds = ["", .. shown.Select(c => c.Id)];
        _classPicker.SetItems([AllClasses, .. shown.Select(c => $"{c.Name} ({CountOf(c)})")], keep.Length == 0 ? 0 : _classIds.IndexOf(keep));
    }

    private string ClassId => _classPicker.SelectedIndex > 0 && _classPicker.SelectedIndex < _classIds.Count ? _classIds[_classPicker.SelectedIndex] : "";

    private void Reload(int offset)
    {
        if (_classes.Count == 0) return;
        _offset = offset;
        if (_mode == FoulbornMode.Unique)
            _client.RequestUniques(_search.Text, ClassId, _filter == UniqueFilter.FoulbornOnly, offset, PageSize, _filter == UniqueFilter.Legacy);
        else _client.RequestBases(_search.Text, ClassId, offset, PageSize);
    }

    private void OnUniques(FbUniquesResponse response)
    {
        if (_mode != FoulbornMode.Unique) return;
        _uniques = response.Uniques;
        _total = response.Total;
        _offset = response.Offset;
        var rows = _uniques.Select(u => new ListRow(u.Name, u.Mutations > 0 ? FoulbornColours.UniqueName : Theme.TextMuted,
            Tooltip: () => UniqueTooltip(u))).ToList();
        int selected = _uniques.ToList().FindIndex(u => u.Name == _selectedKey);
        ShowRows(rows, selected, _filter switch
        {
            UniqueFilter.FoulbornOnly => "No Foulborn unique matches",
            UniqueFilter.Legacy => "No legacy version matches",
            _ => "No unique matches",
        });
    }

    private void OnBases(FbBasesResponse response)
    {
        if (_mode != FoulbornMode.Base) return;
        _bases = response.Bases;
        _total = response.Total;
        _offset = response.Offset;
        var rows = _bases.Select(b => new ListRow(b.Name, FoulbornColours.NormalName, Tooltip: () => BaseTooltip(b))).ToList();
        int selected = _bases.ToList().FindIndex(b => b.Id == _selectedKey);
        ShowRows(rows, selected, "No base matches");
    }

    private void ShowRows(List<ListRow> rows, int selected, string empty)
    {
        if (rows.Count == 0) rows.Add(new ListRow(empty, Theme.TextFaint, Selectable: false));
        _list.SetRows(rows, selected);
        if (_count is not null) _count.Text = $"{_total} found";
        int pages = Math.Max(1, (_total + PageSize - 1) / PageSize);
        if (_page is not null) _page.Text = $"Page {_offset / PageSize + 1} of {pages}";
    }

    private void OnRowSelected(int index)
    {
        _classPicker.Close();
        if (_mode == FoulbornMode.Unique && index < _uniques.Count)
        {
            _selectedKey = _uniques[index].Name;
            UniquePicked?.Invoke(_uniques[index]);
        }
        else if (_mode == FoulbornMode.Base && index < _bases.Count)
        {
            _selectedKey = _bases[index].Id;
            BasePicked?.Invoke(_bases[index]);
        }
    }

    private void ShowMessage(string text) => _list.SetRows([new ListRow(text, Theme.TextFaint, Selectable: false)]);

    private static TooltipContent UniqueTooltip(FbUniqueInfo unique)
    {
        var lines = new List<TooltipLine>
        {
            new($"{unique.BaseName} ({unique.ClassName})", Theme.Text),
            unique.Mutations > 0
                ? new TooltipLine($"{unique.Mutations} Foulborn (MutatedUnique) modifiers", FoulbornColours.Mutated)
                : new TooltipLine("No Foulborn version: it can still get unique implicits.", Theme.TextMuted),
        };
        if (unique.Legacy)
            lines.Add(new TooltipLine("Legacy version: the modifiers and ranges it had before this change.", Theme.TextMuted));
        return TooltipContent.FromLines(unique.Name, lines, ItemRarity.Unique, FoulbornColours.UniqueName);
    }

    private static TooltipContent BaseTooltip(FbBaseInfo b)
    {
        var lines = new List<TooltipLine> { new($"{b.ClassName} - drop level {b.DropLevel} - {b.Width}x{b.Height}", Theme.TextMuted) };
        lines.AddRange(b.ImplicitLines.Select(l => new TooltipLine(l, FoulbornColours.Modifier)));
        if (b.ImplicitLines.Count == 0) lines.Add(new TooltipLine("No implicit modifier", Theme.TextFaint));
        lines.Add(new TooltipLine(b.Id, Theme.TextFaint));
        return TooltipContent.FromLines(b.Name, lines, ItemRarity.Normal);
    }

    public void Dispose()
    {
        _client.ClassesReceived -= OnClasses;
        _client.UniquesReceived -= OnUniques;
        _client.BasesReceived -= OnBases;
        UniquePicked = null;
        BasePicked = null;
        _list.Dispose();
        _classPicker.Dispose();
    }
}
