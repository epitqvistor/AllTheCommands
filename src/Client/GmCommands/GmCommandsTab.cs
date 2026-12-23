using DualMod.AllTheCommands.Client.Net;
using DualMod.AllTheCommands.Client.Ui;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.GmCommands;

/// <summary>
/// The GM Commands tab: search box, category filter, the command list grouped by category and the
/// <see cref="CommandDetailView"/>. The commands are whatever the server's GM Commands mod registers.
/// </summary>
public sealed class GmCommandsTab : ITabPage
{
    private const string AllCategories = "All categories";
    private const float SearchDelay = 0.15f;
    private const float CategoryPopupWidth = 424f;

    private readonly IClientContext _context;
    private readonly CommandClient _client;
    private readonly MainWindow _main;

    private IUiWindow? _layout;
    private ITextBox? _search;
    private ILabel? _categoryValue;
    private IUiControl? _categoryPopup;
    private ScrollingList? _categoryList;
    private int _categoryIndex;
    private ILabel? _count;
    private ILabel? _searchPlaceholder;
    private PagedList? _list;
    /// <summary>The command list's rows on a page (gen_ui.py: list_host).</summary>
    public const int ListRows = 19;
    /// <summary>The rows of the list when it scrolls: down to where the pager ends.</summary>
    public const int ScrolledRows = 20;
    /// <summary>gen_ui.py: list_host.</summary>
    public const float ListTop = 76f;
    private CommandDetailView? _detail;

    private IReadOnlyList<CommandEntry> _entries = [];
    /// <summary>The commands the list shows; null while it shows a message instead.</summary>
    /// <summary>gen_ui.py: search_box.</summary>
    private const float SearchWidth = 488f;
    private IReadOnlyList<CommandInfo>? _shownCommands;
    /// <summary>What each row of the list is; empty while it shows a message.</summary>
    private List<CommandRow> _rows = [];
    /// <summary>The categories the player closed, kept while the game runs: closing the window frees this tab.</summary>
    private static readonly HashSet<string> ClosedCategories = [];
    /// <summary>A header was clicked; the list is rebuilt on the next frame, as that destroys the clicked row.</summary>
    private bool _toggled;
    private List<string> _categories = [AllCategories];
    private CommandEntry? _selected;
    private float _searchDelay = -1f;
    private string _searchSeen = string.Empty;
    private bool _catalogRequested;
    private bool _listDescribed;

    // Where the tab was when the window closed (search, category, command and its values): the next open starts there.
    private static string _keptSearch = string.Empty;
    private static string? _keptCategory, _keptCommand;
    private static string[] _keptValues = [];
    private bool _restorePending = true;

    public GmCommandsTab(IClientContext context, CommandClient client, MainWindow main)
    {
        _context = context;
        _client = client;
        _main = main;
    }

    public string Title => "GM Commands";

    /// <summary>
    /// Loads the tab layout into <paramref name="page"/>. The page a TabContainer hands out is created at runtime, so
    /// when the game will not load a layout straight into it, the layout goes into a plain Frame made inside the page.
    /// </summary>
    private IUiWindow? LoadLayout(IUiControl page)
    {
        IUiService ui = _context.Game.Ui;
        string path = WindowLayout.Current.Ui(AllTheCommandsProtocol.GmTabUiPath);

        // No window ids: a registered id outlives a window the game freed, and the next open would "replace" it.
        IUiWindow direct = ui.CreateWindowInto(page, path, null);
        if (direct.NativeHandle != nint.Zero)
            return direct;
        _context.Logger.Warn($"Loading {path} into the tab page failed; retrying inside a plain frame.");

        IUiControl host = ui.CreateFrame(page, "atc_gm_tab_host");
        host.SetPosition(0f, 0f);
        host.SetSize(WindowLayout.Current.Inner, WindowLayout.TabsHeight);
        IUiWindow hosted = ui.CreateWindowInto(host, path, null);
        if (hosted.NativeHandle != nint.Zero)
        {
            _context.Logger.Info($"Loaded {path} inside a plain frame in the tab page.");
            return hosted;
        }

        // A failed load can leave a half-built window behind: hide it rather than leave debris on the page.
        host.Visible = false;
        _context.Logger.Error($"The game could not load {path}; see nativemods-shim.log.");
        return null;
    }

    public void Build(IUiControl page)
    {
        _layout = LoadLayout(page);
        if (_layout is null)
        {
            // The game refused the layout (LECE logs the native exception in nativemods-shim.log): say so instead of
            // showing an empty page.
            _main.SetStatus("The GM Commands layout failed to load (see logs/nativemods-shim.log).", Theme.Error);
            return;
        }

        _search = _layout.Require<ITextBox>("search_box");
        _search.MaxLength = 64;
        _search.Submitted += _ => { _searchDelay = -1f; Refilter(); };
        if (_keptSearch.Length > 0)
        {
            TextBoxText.Write(_search, _keptSearch);
            _searchSeen = TextBoxText.Read(_search);
        }

        if (_layout.Find<IButton>("clear_search_button") is { } clear)
            clear.Clicked += ClearSearch;

        _count = _layout.Find<ILabel>("result_count_label");
        _searchPlaceholder = _layout.Find<ILabel>("search_placeholder");
        ShowPlaceholder();

        // The category picker is a button that opens a panel listing every category at once.
        _categoryValue = _layout.Find<ILabel>("category_value");
        _categoryPopup = _layout.Find<IUiControl>("category_popup");
        if (_layout.Find<IButton>("category_button") is { } categoryButton)
            categoryButton.Clicked += ToggleCategories;
        if (_layout.Find<IUiControl>("category_popup_host") is { } popupHost)
        {
            // A control made in code is centred in its parent, so the host has to be exactly the list's size: in a
            // shorter one the list hung out over the top, across the button above.
            float listHeight = (CommandCatalog.CategoryOrder.Count + 1) * Theme.RowHeight; // and "All categories"
            popupHost.SetSize(CategoryPopupWidth, listHeight);
            _categoryList = new ScrollingList(_context, popupHost, "atc_cat", CategoryPopupWidth, listHeight, scrollbarRoom: 8f);
            _categoryList.RowSelected += OnCategorySelected;
        }
        ShowCategories();

        IUiControl listHost = _layout.Require<IUiControl>("list_host");
        _list = new PagedList(new ScrollingList(_context, listHost, "atc_cmd", WindowLayout.Current.CommandList, ListRows * Theme.TallRowHeight,
                scrollbarRoom: ScrollingList.PagedRoom, look: RowLook.Tall, fullWhenItFits: true),
            new PagerView(_layout, "cmd", WindowLayout.Current.CommandPager), ListRows,
            new ListPlace(listHost, 24f, ListTop, WindowLayout.Current.CommandList, Theme.TallRowHeight,
                WindowLayout.Current.CommandPanel, DetailFlow.PanelHeight, ScrolledRows));
        _list.RowSelected += OnRowSelected;

        _detail = new CommandDetailView(_context, _client, _main, _layout);
        _detail.EntryOpened += entry =>
        {
            _selected = entry;
            _toggled = true;
        };

        _client.CatalogReceived += OnCatalog;
        if (_client.Catalog is { } catalog)
            OnCatalog(catalog);
        else
            ShowMessageRow("Loading commands from the server...");
    }

    public void OnShown()
    {
        // Ask again whenever the tab shows while the server has not answered or GM Commands was missing:
        // the mod may have been enabled since.
        if (!_catalogRequested || _client.Catalog is not { Available: true })
        {
            _catalogRequested = true;
            _client.RequestCatalog();
        }
    }

    public void OnFrame(float deltaSeconds)
    {
        _client.OnFrame(deltaSeconds);
        _detail?.OnFrame(deltaSeconds);
        if (_toggled)
        {
            _toggled = false;
            Refilter(keepTop: true);
        }
        _list?.OnFrame();
        _categoryList?.OnFrame();
        // Before LECE 1.8.0 the search box's TextChanged never fires (see TextBoxText), so its text is polled.
        if (_search is not null)
        {
            string now = TextBoxText.Read(_search);
            if (now != _searchSeen)
            {
                _searchSeen = now;
                _searchDelay = SearchDelay;
                ShowPlaceholder();
            }
        }
        if (_searchDelay >= 0f)
        {
            _searchDelay -= deltaSeconds;
            if (_searchDelay < 0f) Refilter();
        }
    }

    private void OnCatalog(CatalogResponse response)
    {
        if (!response.Available)
        {
            _entries = [];
            ShowMessageRow("GM Commands is not available.");
            _detail?.ShowEntry(null);
            _main.SetStatus(response.Error ?? "GM Commands is not loaded on the server.", Theme.Error);
            return;
        }

        // The reply to the open's catalog request is nearly always the catalog shown from the cache: rebuilding the
        // list for it was a second lag spike a few frames after the open.
        if (_shownCommands is not null && CommandCatalog.SameCommands(_shownCommands, response.Commands)) return;
        _shownCommands = response.Commands;
        _entries = CommandCatalog.Build(response.Commands);
        _detail?.SetCommands(_entries);
        string previous = _restorePending && _keptCategory is { } kept ? kept : CurrentCategory;
        _categories = [AllCategories, .. _entries.Select(e => e.Category).Distinct().OrderBy(CommandCatalog.CategoryIndex)];
        _categoryIndex = Math.Max(0, _categories.IndexOf(previous));
        ShowCategories();
        // The tab opens with the last catalog; the server's answer can lack a mod turned off since.
        if (IsGone(_selected, _entries))
        {
            _selected = null;
            _detail?.ShowEntry(null);
        }

        _main.SetStatus($"{_entries.Count} commands from GM Commands", Theme.TextMuted);
        CommandEntry? reopen = null;
        if (_restorePending)
        {
            _restorePending = false;
            reopen = _entries.FirstOrDefault(e => e.Key == _keptCommand);
            if (reopen is not null) _selected = reopen;
        }
        Refilter();
        if (reopen is not null)
        {
            _detail?.ShowEntry(reopen);
            _detail?.RestoreValues(_keptValues);
        }
    }

    private void Refilter(bool keepTop = false)
    {
        if (_list is null) return;
        string query = _search is null ? string.Empty : TextBoxText.Read(_search).Trim();
        string category = CurrentCategory;

        // fzf-style: the best matches first (within their category when the list is grouped).
        var search = FuzzySearch.Parse(query);
        List<CommandEntry> visible = [.. _entries
            .Where(e => category == AllCategories || e.Category == category)
            .Select(e => (Entry: e, Score: e.Score(search)))
            .Where(x => x.Score is not null)
            .OrderByDescending(x => x.Score)
            .Select(x => x.Entry)];

        bool grouped = category == AllCategories;
        // A search opens every category it found something in, so its headers have nothing to open or close.
        bool searching = query.Length > 0;
        _rows = grouped
            ? CommandRows.Grouped(visible, ClosedCategories, openAll: searching)
            : [.. visible.Select(e => new CommandRow(e.Category, e))];

        var rows = new List<ListRow>();
        int selectRow = -1;
        foreach (CommandRow row in _rows)
        {
            if (row.Entry is not { } entry)
            {
                rows.Add(new ListRow(row.Category, Theme.Heading, Selectable: !searching, Header: true,
                    Note: row.Open ? null : $"{row.CommandCount} hidden"));
                continue;
            }
            if (entry.Key == _selected?.Key)
                selectRow = rows.Count;
            rows.Add(new ListRow(entry.Title, entry.Destructive ? Theme.Warning : Theme.Text,
                Tooltip: () => Tooltip(entry), Note: entry.Mod.Length > 0 ? entry.Mod : entry.Note));
        }

        if (rows.Count == 0)
            rows.Add(new ListRow(searching ? $"No command matches \"{query}\"" : "No commands", Theme.TextFaint, Selectable: false));

        _list.SetRows(rows, selectRow, keepPage: keepTop);
        if (!_listDescribed) { _listDescribed = true; _context.Logger.Info($"[list] {_list.Describe()}"); }
        // Opening or closing a category changes only what is below its header, so the list stays on its page.
        if (_count is not null)
            _count.Text = visible.Count == _entries.Count
                ? $"{_entries.Count} commands"
                : $"{visible.Count} of {_entries.Count} commands";
    }

    private static TooltipContent Tooltip(CommandEntry entry)
    {
        var lines = new List<TooltipLine>();
        foreach (string line in UsageText.Wrap(entry.Description, 56, 4))
            lines.Add(new TooltipLine(line, Theme.Text));
        lines.Add(new TooltipLine(entry.ShortUsage, Theme.TextMuted));
        if (entry.Destructive)
            lines.Add(new TooltipLine("Asks for confirmation before it runs.", Theme.Warning));
        if (entry.Warning is { } warning)
            foreach (string line in UsageText.Wrap(warning, 56, 4))
                lines.Add(new TooltipLine(line, Theme.Warning));
        return TooltipContent.FromLines(entry.Title, lines, titleColor: Theme.Gold);
    }

    private void OnRowSelected(int index)
    {
        if (index < 0 || index >= _rows.Count) return;
        if (_rows[index].Entry is not { } entry)
        {
            string category = _rows[index].Category;
            if (!ClosedCategories.Remove(category)) ClosedCategories.Add(category);
            _toggled = true;
            CloseCategories();
            return;
        }
        _selected = entry;
        _detail?.ShowEntry(entry);
        CloseCategories();
    }

    /// <summary>Whether the open command is missing from a new catalog: its mod was turned off.</summary>
    public static bool IsGone(CommandEntry? open, IReadOnlyList<CommandEntry> entries) =>
        open is not null && entries.All(e => e.Key != open.Key);

    private string CurrentCategory => _categoryIndex >= 0 && _categoryIndex < _categories.Count
        ? _categories[_categoryIndex]
        : AllCategories;

    /// <summary>Puts the categories in the picker (the chosen one highlighted) and the chosen one on the button.</summary>
    private void ShowCategories()
    {
        if (_categoryValue is not null) _categoryValue.Text = CurrentCategory;
        _categoryList?.SetRows([.. _categories.Select(c => new ListRow(c, Theme.Text))], _categoryIndex);
        // The panel fits the rows, so it never shows empty space or a scrollbar.
        _categoryPopup?.SetSize(CategoryPopupWidth, _categories.Count * Theme.RowHeight + 10f);
    }

    private void ToggleCategories()
    {
        if (_categoryPopup is null) return;
        _categoryPopup.Visible = !_categoryPopup.Visible;
    }

    private void CloseCategories()
    {
        if (_categoryPopup is not null) _categoryPopup.Visible = false;
    }

    private void OnCategorySelected(int index)
    {
        CloseCategories();
        if (index < 0 || index >= _categories.Count || index == _categoryIndex) return;
        _categoryIndex = index;
        if (_categoryValue is not null) _categoryValue.Text = CurrentCategory;
        Refilter();
    }

    /// <summary>gen_ui.py: search_box is 506 wide.</summary>
    private void ShowPlaceholder()
    {
        if (_searchPlaceholder is not null) _searchPlaceholder.Visible = TextFit.LeavesHint(_searchSeen, _searchPlaceholder.Text, SearchWidth);
    }

    private void ClearSearch()
    {
        if (_search is not null) TextBoxText.Write(_search, string.Empty);
        _searchSeen = string.Empty;
        ShowPlaceholder();
        if (_categoryIndex != 0)
        {
            _categoryIndex = 0;
            ShowCategories();
        }
        CloseCategories();
        _searchDelay = -1f;
        Refilter();
    }

    private void ShowMessageRow(string text)
    {
        _rows = [];
        _shownCommands = null;
        _list?.SetRows([new ListRow(text, Theme.TextFaint, Selectable: false)]);
        if (_count is not null) _count.Text = string.Empty;
    }

    public void Dispose()
    {
        // Managed copies only: the game may have freed the controls already.
        if (!_restorePending)
        {
            _keptSearch = _searchSeen.Trim();
            _keptCategory = CurrentCategory;
            _keptCommand = _selected?.Key;
            _keptValues = _detail?.Values() ?? [];
        }
        _client.CatalogReceived -= OnCatalog;
        _detail?.Dispose();
        _list?.Dispose();
        _categoryList?.Dispose();
        _detail = null;
        _list = null;
        _categoryList = null;
        _layout = null;
    }
}
