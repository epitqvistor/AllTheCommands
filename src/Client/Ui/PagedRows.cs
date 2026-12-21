using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>Pages of a list held whole on the client.</summary>
public static class PagedRows
{
    /// <summary>The rows of a 1-based page.</summary>
    public static IReadOnlyList<T> Slice<T>(IReadOnlyList<T> rows, int page, int pageSize)
    {
        int start = (Math.Max(1, page) - 1) * pageSize;
        return start >= rows.Count ? [] : [.. rows.Skip(start).Take(pageSize)];
    }

    /// <summary>The page to show after new rows: the same page when asked to keep it (a category opened or closed),
    /// else the selected row's page, else the first.</summary>
    public static int PageFor(int selectIndex, int currentPage, bool keepPage, int pageSize) =>
        keepPage ? currentPage : selectIndex >= 0 ? PageOf(selectIndex, pageSize) : 1;

    /// <summary>The 1-based page a row is on.</summary>
    public static int PageOf(int index, int pageSize) => Math.Max(0, index) / Math.Max(1, pageSize) + 1;

    /// <summary>The offset of the first row on the page an offset is on.</summary>
    public static int PageStart(int offset, int pageSize) => (PageOf(offset, pageSize) - 1) * pageSize;
}

/// <summary>Where a paged list's host is in its panel, and the rows it holds when it scrolls: it then takes the pager's
/// room too.</summary>
public sealed record ListPlace(IUiControl Host, float Left, float Top, float Width, float RowHeight, float PanelWidth, float PanelHeight, int ScrolledRows);

/// <summary>
/// A <see cref="ScrollingList"/> that shows one page of its rows at a time, with a numbered pager under it, or all of
/// them with a scrollbar (<see cref="ListStyle"/>). Indices it raises and takes are the whole list's.
/// </summary>
public sealed class PagedList : IDisposable
{
    private readonly ScrollingList _list;
    private readonly PagerView _pager;
    private readonly PagerState _state = new();
    private readonly int _pageSize;
    private readonly ListPlace _place;
    private IReadOnlyList<ListRow> _rows = [];
    private int _selected = -1;
    private bool _scrolls;

    public event Action<int>? RowSelected;

    /// <param name="list">Made <c>fullWhenItFits</c>, for a page of rows.</param>
    public PagedList(ScrollingList list, PagerView pager, int pageSize, ListPlace place)
    {
        _list = list;
        _pager = pager;
        _pageSize = Math.Max(1, pageSize);
        _place = place;
        _list.RowSelected += i =>
        {
            int index = _state.Offset + i;
            // Remembered, so the row is highlighted again when its page comes back.
            if (index < _rows.Count && _rows[index] is { Selectable: true, Header: false }) _selected = index;
            RowSelected?.Invoke(index);
        };
        _pager.PageChosen += page => { if (_state.Go(page)) ShowPage(); };
        _scrolls = ListStyle.Current.Scrolls;
        if (_scrolls) Resize();
    }

    /// <summary>How many characters a row shows before its text is cut, beside the scrollbar when the list may have one.</summary>
    public int RowChars => _list.CharsFor(_scrolls);
    /// <inheritdoc cref="ScrollingList.OnScreen"/>
    public bool OnScreen { set => _list.OnScreen = value; }
    public string Describe() => _list.Describe();

    public void OnFrame()
    {
        if (_scrolls != ListStyle.Current.Scrolls) Switch();
        _list.OnFrame();
    }

    /// <summary>Shows the rows: in the same place (kept within the new total) when <paramref name="keepPage"/>, else at
    /// the selected row, else from the first.</summary>
    public void SetRows(IReadOnlyList<ListRow> rows, int selectIndex = -1, bool keepPage = false)
    {
        float top = _list.Top;
        _rows = rows;
        _selected = selectIndex;
        _state.SetTotal(rows.Count, PageSize);
        int page = Math.Clamp(PagedRows.PageFor(selectIndex, _state.Page, keepPage, PageSize), 1, Math.Max(1, _state.Pages));
        if (!_state.Go(page) && _state.Page != page) _state.Go(1);
        ShowPage();
        if (!_scrolls) return;
        if (keepPage) _list.ScrollToTop(top);
        else if (selectIndex >= 0) _list.ScrollTo(selectIndex);
    }

    /// <summary>A list that scrolls is one page of everything.</summary>
    private int PageSize => _scrolls ? Math.Max(1, _rows.Count) : _pageSize;

    /// <summary>The other style, with the same rows in view.</summary>
    private void Switch()
    {
        int first = _state.Offset + _list.TopIndex;
        _scrolls = !_scrolls;
        Resize();
        _state.At(first, _rows.Count, PageSize);
        ShowPage();
        if (_scrolls) _list.ScrollToStart(first);
    }

    private void Resize()
    {
        float height = (_scrolls ? _place.ScrolledRows : _pageSize) * _place.RowHeight;
        UiPlace.At(_place.Host, _place.Left, _place.Top, _place.Width, height, _place.PanelWidth, _place.PanelHeight);
        _list.SetHeight(height);
    }

    private void ShowPage()
    {
        int local = _selected - _state.Offset;
        _list.SetRows(PagedRows.Slice(_rows, _state.Page, PageSize), local >= 0 && local < PageSize ? local : -1);
        _pager.Show(_state);
    }

    public void Dispose() => _list.Dispose();
}
