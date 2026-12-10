using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>One line of a <see cref="ScrollingList"/>.</summary>
/// <param name="Text">What the row shows.</param>
/// <param name="Colour">The label colour (a <see cref="Theme"/> value).</param>
/// <param name="Selectable">Clicking a row that is not does nothing.</param>
/// <param name="Tooltip">Shown while the row is hovered; null for none.</param>
/// <param name="Header">Never shaded or highlighted, also when it can be clicked.</param>
public sealed record ListRow(string Text, string Colour, bool Selectable = true, Func<TooltipContent?>? Tooltip = null,
    bool Header = false);

/// <summary>
/// A selectable, scrollable list of text rows. The rows sit straight in a native <c>ScrollableFrame</c>, one every
/// <see cref="Theme.RowHeight"/> units, so the scroll range is exactly the rows (a <c>ControlListBox</c> in between laid
/// rows out and clipped them its own way: the last rows of a long list were cut off). Each row is ListRow.ui loaded
/// into a Frame made in code: a Label made in code has no font and draws nothing. A row is a BasicButton, so a click
/// selects it, and the selected row shows its highlight. The list height should be a whole number of rows.
/// A list made with <c>wrap</c> shows a text too long for one row over as many rows as it needs (the lines after the
/// first indented); the lines of one entry are clicked and highlighted together, and indices stay the entries'.
/// </summary>
public sealed class ScrollingList : IDisposable
{
    /// <summary>Room kept free on the right for the native vertical scrollbar, so rows never run under it (a row that
    /// did made the frame add a horizontal scrollbar).</summary>
    private const float ScrollbarRoom = 56f;

    /// <summary>Rows one mouse-wheel notch scrolls (the Windows default for lists).</summary>
    private const int RowsPerNotch = 3;

    /// <summary>Where the list is on screen, in the 1600-high virtual UI space, with the pixel-to-UI scale.</summary>
    private sealed record HitArea(float X, float Y, float Width, float Height, float UiPerPixel);

    private sealed record Row(IUiControl Frame, IUiWindow Window, IUiControl? Highlight, IButton? Button, int Entry);

    /// <summary>Indent of the lines after an entry's first, when wrapping.</summary>
    private const string Continuation = "   ";

    private readonly IClientContext _context;
    private readonly IScrollableFrame _scroll;
    private readonly string _idPrefix;
    private readonly float _width;
    private readonly float _height;
    private readonly float _rowWidth;

    /// <summary>How many characters one row shows before its text is cut (for wrapping long texts into rows).</summary>
    public int RowChars => TextFit.Chars(_rowWidth - 10f, _charWidth);
    private readonly string _rowUi;
    private readonly float _charWidth;
    private readonly bool _wrap;
    /// <summary>The first visual row of each entry (all of them, wrapped or not).</summary>
    private readonly List<int> _firstLine = [];
    private readonly List<IDisposable> _tooltips = [];
    private readonly List<Row> _rowControls = [];
    /// <summary>Every visual row of the list; the first <c>_rowControls.Count</c> of them are made.</summary>
    private readonly List<(ListRow Row, string Text, int Entry)> _lines = [];
    /// <summary>Native handles of the list's own controls, to tell from the game's hover that no dropdown covers it.</summary>
    private readonly HashSet<nint> _owned = [];
    private IReadOnlyList<ListRow> _rows = [];
    private int _serial;
    private int _selected = -1;
    private float _lastOffset = -1f;
    /// <summary>The offset this list itself last set, as the game kept it. A stop there is the list's own: only a stop
    /// somewhere else (the scrollbar) is settled on a row.</summary>
    private float _ownOffset = -1f;
    /// <summary>Where the list last settled, in layout units (a whole number of rows); the next move is measured from here.</summary>
    private float _settledTop;
    /// <summary>Layout units the content moves per native scroll-offset unit; measured once the list has scrolled.</summary>
    private float _unitsPerOffset = 1f;
    private int _stableFrames;
    /// <summary>A ScrollTo offset the game's range did not reach yet (it follows new rows a frame or so late), and the
    /// frames left to wait for it.</summary>
    private float _pendingScroll;
    private int _pendingFrames;
    /// <summary>Rows a pending ScrollTo needs made (through the last one on screen at its target) before its wait counts down.</summary>
    private int _pendingLines;
    /// <summary>Wheel notches over this list not yet applied (positive scrolls down); written by the input handler.</summary>
    private int _pendingNotches;
    private readonly IDisposable? _wheelSubscription;
    /// <summary>Refreshed every frame; the input handler reads it to tell whether the cursor is over the list.</summary>
    private volatile HitArea? _hitArea;
    private bool _scaleKnown;
    private bool _probing;
    private bool _scrollToUnmeasured;
    private bool _warned;

    /// <summary>Raised with the clicked row's index (only selectable rows).</summary>
    public event Action<int>? RowSelected;

    /// <param name="small">Rows in the small font (for long values such as suggestions).</param>
    /// <param name="scrollbarRoom">Width kept free on the right for the scrollbar; a list sized to never scroll can
    /// keep less.</param>
    /// <param name="wrap">Show a text too long for one row over several rows instead of cutting it.</param>
    public ScrollingList(IClientContext context, IUiControl host, string idPrefix, float width, float height, bool small = false,
        float scrollbarRoom = ScrollbarRoom, bool wrap = false)
    {
        _wrap = wrap;
        _context = context;
        _idPrefix = idPrefix;
        _width = width;
        _height = height;
        _rowWidth = width - scrollbarRoom;
        _rowUi = small ? AllTheCommandsProtocol.ListRowSmallUiPath : AllTheCommandsProtocol.ListRowUiPath;
        _charWidth = small ? TextFit.Small : TextFit.Normal;
        _scroll = context.Game.Ui.CreateScrollableFrame(host, $"{idPrefix}_scroll");
        _scroll.SetPosition(0f, 0f);
        _scroll.SetSize(width, height);

        // The game's own wheel step is a fraction of a row and animates toward a target of its own, which pulls back
        // any offset set while it runs (the list crawled, jumped, then slid back). Over the list, the wheel is ours:
        // the game never sees the notch, and the list moves whole rows in the frame after it.
        _wheelSubscription = context.Game.Input.OnMouse(OnMouse, allowWhenTextInputFocused: true);
    }

    private void OnMouse(MouseEventArgs e)
    {
        if (e.Kind != InputEventKind.Wheel || e.WheelDelta == 0 || _hitArea is not { } area) return;
        // An open combo dropdown may cover the list; the wheel is the dropdown's then, and the game routes it there.
        if (Dropdowns.IsOpen) return;
        float x = e.X * area.UiPerPixel;
        float y = e.Y * area.UiPerPixel;
        if (x < area.X || x >= area.X + area.Width || y < area.Y || y >= area.Y + area.Height) return;
        e.Handled = true;
        int notches = Math.Max(1, Math.Abs(e.WheelDelta) / 120);
        Interlocked.Add(ref _pendingNotches, e.WheelDelta > 0 ? -notches : notches);
    }

    public int Count => _rows.Count;

    /// <summary>Visual rows (an entry wrapped over several rows counts each).</summary>
    private int LineCount => _lines.Count;

    /// <summary>The lines an entry shows: one, or with <c>wrap</c> as many as its text needs.</summary>
    public static IReadOnlyList<string> Lines(string text, int rowChars, bool wrap)
    {
        if (!wrap || text.Length <= rowChars) return [text];
        var lines = TextFit.Wrap(text, Math.Max(4, rowChars - Continuation.Length));
        return lines.Count == 0 ? [text] : [lines[0], .. lines.Skip(1).Select(l => Continuation + l)];
    }

    public void SetRows(IReadOnlyList<ListRow> rows, int selectIndex = -1)
    {
        ClearRows();
        _rows = rows;
        _selected = -1;

        _firstLine.Clear();
        _lines.Clear();
        for (int e = 0; e < rows.Count; e++)
        {
            _firstLine.Add(_lines.Count);
            foreach (string text in Lines(rows[e].Text, RowChars, _wrap))
                _lines.Add((rows[e], text, e));
        }
        // Each row is a native window load (about 0.3 ms): the first screens now, the rest over the next frames.
        BuildLines(FirstBuild);

        // No UpdateContentBounds/SetMaxScrollOffset: up to LECE 1.5 they did nothing natively, and from 1.6.0 they set
        // the game's scrollbar range and lay the frame out again, which put the list back to the top on every call.
        // The game keeps the range of the rows itself; SetScrollOffset clamps to it.
        _scroll.SetScrollOffset(0f);
        _ownOffset = _scroll.ScrollOffset;
        _lastOffset = -1f;
        _settledTop = 0f;
        _pendingFrames = 0;
        _scrollToUnmeasured = false;

        if (selectIndex >= 0 && selectIndex < rows.Count && rows[selectIndex].Selectable)
            Highlight(selectIndex);
    }

    /// <summary>Rows made in the frame the list is filled: what shows, plus a wheel notch; the rest follow a frame later.</summary>
    private int FirstBuild => (int)MathF.Ceiling(_height / Theme.RowHeight) + RowsPerNotch;

    /// <summary>Rows made per later frame until the list is complete.</summary>
    private const int RowsPerFrame = 24;

    /// <summary>Makes up to <paramref name="count"/> of the rows not made yet.</summary>
    private void BuildLines(int count)
    {
        IUiService ui = _context.Game.Ui;
        float labelWidth = _rowWidth - 10f;
        int end = Math.Min(_lines.Count, _rowControls.Count + count);
        for (int i = _rowControls.Count; i < end; i++)
        {
            (ListRow row, string text, int index) = _lines[i];
            int serial = _serial++;
            IUiControl frame = ui.CreateFrame(_scroll.ContentContainer, $"{_idPrefix}_row_{serial}");
            // A Frame made in code is centred in its parent and its position is an offset from there (measured in
            // game: a 344x30 row in a 388x300 list sat 22 right and 135 down), so take the centring back out.
            frame.SetPosition(-(_width - _rowWidth) / 2f, i * Theme.RowHeight - (_height - Theme.RowHeight) / 2f);
            frame.SetSize(_rowWidth, Theme.RowHeight);

            // No window id: a registered id outlives a window the game freed (leaving the game), and the next list's row
            // with the same id would "replace" the freed one.
            IUiWindow window = ui.CreateWindowInto(frame, _rowUi, null);
            IButton? button = window.Find<IButton>("row_button");
            IUiControl? highlight = window.Find<IUiControl>("row_highlight");
            window.SetSize(_rowWidth, Theme.RowHeight); // the window is the row_root frame
            button?.SetSize(_rowWidth, Theme.RowHeight);
            if (button is null && !_warned)
            {
                _warned = true;
                _context.Logger.Warn($"{_rowUi} has no row_button; list rows cannot be clicked.");
            }
            highlight?.SetSize(_rowWidth, Theme.RowHeight - 2f);
            // Every other entry is shaded (by entry, not by line: the lines of a wrapped one belong together).
            IUiControl? stripe = window.Find<IUiControl>("row_stripe");
            stripe?.SetSize(_rowWidth, Theme.RowHeight);
            if (stripe is not null && row.Selectable && !row.Header && index % 2 == 1) stripe.Visible = true;
            if (highlight is not null && index == _selected) highlight.Visible = true; // selected before this row was made
            if (window.Find<ILabel>("row_label") is { } label)
            {
                label.SetSize(labelWidth, Theme.RowHeight);
                label.Text = TextFit.Fit(text, labelWidth, _charWidth);
                label.ForegroundColor = row.Colour;
            }
            if (button is not null)
            {
                if (row.Selectable)
                    button.Clicked += () => OnRowClicked(index);
                if (row.Tooltip is { } tooltip)
                    _tooltips.Add(PanelTooltip.Attach(button, tooltip));
            }

            _rowControls.Add(new Row(frame, window, highlight, button, index));
            Own(frame);
            Own(window);
            Own(button);
            Own(highlight);
            Own(stripe);
            Own(window.Find<ILabel>("row_label"));
        }
    }

    /// <summary>One line of native state (handles, rects, ranges) for the log, to debug how the list draws.</summary>
    public string Describe()
    {
        static string C(IUiControl? c) => c is null ? "null"
            : $"{c.ControlType}#{c.NativeHandle:X} vis={c.Visible} rect=({c.Rect.X:0},{c.Rect.Y:0},{c.Rect.Width:0}x{c.Rect.Height:0})";
        string first = _rowControls.Count > 0 ? C(_rowControls[0].Frame) : "none";
        string last = _rowControls.Count > 0 ? C(_rowControls[^1].Frame) : "none";
        return $"rows={_rows.Count} scroll=[{C(_scroll)}] first=[{first}] last=[{last}] offset={_scroll.ScrollOffset:0} maxScroll={_scroll.MaxScrollOffset:0}";
    }

    /// <summary>
    /// Call every frame. Once the scroll position has stopped moving it is snapped to a whole row, so no row is ever
    /// shown cut in half at the top or bottom edge.
    /// </summary>
    /// <remarks>
    /// The native scroll offset is not in the layout units the rows are placed in: one offset unit moves the content
    /// by a screen-dependent factor (1.3144 on a 1440p window). Positions are therefore measured where the first row
    /// actually is, snapped in layout units, and converted back with the measured factor.
    /// </remarks>
    public void OnFrame()
    {
        // Not pushed to the game as its range (see SetRows); only for where the list may settle.
        float maxTop = Math.Max(0f, LineCount * Theme.RowHeight - _height);

        if (_rowControls.Count < _lines.Count)
            BuildLines(RowsPerFrame);
        // Reading MaxScrollOffset refreshes the range SetScrollOffset clamps to. The rows are made over several frames,
        // and the game takes a frame or so to count new ones, so a range read only once was the first rows': the wheel
        // was clamped short of where it went, and settling on the clamped position crept the list back up.
        _ = _scroll.MaxScrollOffset;
        UpdateHitArea();
        Dropdowns.CloseIfHovering(_owned);

        if (_pendingFrames > 0)
        {
            // Reading MaxScrollOffset refreshes the range SetScrollOffset clamps to.
            if (PendingScrollReady(_scroll.MaxScrollOffset, _pendingScroll, _rowControls.Count, _pendingLines, ref _pendingFrames))
            {
                _pendingFrames = 0;
                _scroll.SetScrollOffset(_pendingScroll);
                _lastOffset = _ownOffset = _scroll.ScrollOffset;
                _stableFrames = 0;
            }
            return;
        }

        int notches = Interlocked.Exchange(ref _pendingNotches, 0);
        if (notches != 0)
        {
            float target = RowSnap.Settle(_settledTop, _settledTop + Math.Sign(notches), Theme.RowHeight, maxTop,
                Math.Abs(notches) * RowsPerNotch);
            MoveTo(target, _scroll.ScrollOffset);
            return;
        }

        float offset = _scroll.ScrollOffset;
        if (Math.Abs(offset - _lastOffset) > 0.01f)
        {
            _lastOffset = offset;
            _stableFrames = 0;
        }
        else
        {
            _stableFrames++;
        }

        if (_stableFrames != 3) return;

        // Standing still for three frames, so the row rects have caught up with the offset.
        float top = ContentTop(offset);
        if (offset > 0.5f && top > 0.5f)
        {
            _unitsPerOffset = top / offset;
            _scaleKnown = true;
            if (_scrollToUnmeasured)
            {
                // That ScrollTo used the guessed factor; put the row where it asked now that the factor is known.
                _scrollToUnmeasured = false;
                MoveTo(_settledTop, offset);
                return;
            }
        }
        if (_probing)
        {
            _probing = false;
            MoveTo(_settledTop, offset);
            return;
        }
        if (!_scaleKnown && maxTop > 0f && offset <= 0.5f)
        {
            // The offset-to-layout factor can only be read with the list scrolled; nudge it a couple of units (under
            // a pixel or two), read it once that shows, and put it back.
            _probing = true;
            _scroll.SetScrollOffset(2f);
            _lastOffset = _ownOffset = _scroll.ScrollOffset;
            _stableFrames = 0;
            return;
        }

        // The list stopped where it put itself: nothing else moved it, so it does not move. Settling on a measured top
        // that differs (the game clamped the offset, or the rows are measured a little off) moved a row each time and
        // made the list crawl on its own.
        if (RowSnap.IsOwnStop(offset, _ownOffset))
        {
            _settledTop = RowSnap.Accept(_settledTop, top, Theme.RowHeight, maxTop, tolerance: _unitsPerOffset + 0.5f);
            return;
        }

        // A move that was not the list's (the scrollbar): settle on the nearest row, at least one in its direction.
        MoveTo(RowSnap.Settle(_settledTop, top, Theme.RowHeight, maxTop, tolerance: _unitsPerOffset + 0.5f), offset);
    }

    /// <summary>
    /// Whether a pending ScrollTo can be set now: the game's range reaches it, or the rows it shows are made and the
    /// range still has not caught up after <paramref name="frames"/> more frames. A long list makes
    /// <see cref="RowsPerFrame"/> rows a frame, so a target past the first few hundred rows waits for them rather than
    /// a fixed number of frames.
    /// </summary>
    public static bool PendingScrollReady(float maxOffset, float pending, int built, int needed, ref int frames) =>
        maxOffset + 1f >= pending || (built >= needed && --frames <= 0);

    private void MoveTo(float top, float currentOffset)
    {
        _settledTop = top;
        // The game keeps the offset as a whole number; round rather than let it cut the fraction off.
        float target = MathF.Round(top / _unitsPerOffset);
        if (Math.Abs(target - currentOffset) > 0.01f)
        {
            _scroll.SetScrollOffset(target);
            _lastOffset = _scroll.ScrollOffset;
        }
        _ownOffset = _scroll.ScrollOffset;
        _stableFrames = 0;
    }

    private void UpdateHitArea()
    {
        CameraState camera = _context.Game.Camera.GetState();
        UiRect rect = _scroll.Rect;
        _hitArea = camera.ViewportHeight > 0f && _scroll.Visible && rect.Width > 0f && rect.Height > 0f
            ? new HitArea(rect.X, rect.Y, rect.Width, rect.Height, CameraState.VirtualUiHeight / camera.ViewportHeight)
            : null;
    }

    /// <summary>How far the content is scrolled, in layout units: where the first row sits above the list's top.</summary>
    private float ContentTop(float offset) =>
        _rowControls.Count > 0 ? _scroll.Rect.Y - _rowControls[0].Frame.Rect.Y : offset * _unitsPerOffset;

    /// <summary>Scrolls so the row is visible.</summary>
    public void ScrollTo(int index)
    {
        if (index < 0 || index >= _rows.Count) return;
        float top = _firstLine[index] * Theme.RowHeight;
        if (top < _settledTop || top + Theme.RowHeight > _settledTop + _height)
        {
            ScrollToTop(MathF.Floor((top - _height / 3f) / Theme.RowHeight) * Theme.RowHeight);
        }
    }

    /// <summary>How far the list is scrolled, in layout units (a whole number of rows).</summary>
    public float Top => _settledTop;

    /// <summary>Scrolls so the content starts this far down, as far as there are rows.</summary>
    public void ScrollToTop(float top)
    {
        float maxTop = Math.Max(0f, LineCount * Theme.RowHeight - _height);
        _settledTop = Math.Clamp(top, 0f, maxTop);
        // Right after SetRows the game's range is still the old rows': clamped now, so finish it in OnFrame.
        // Rounded like MoveTo: the game keeps the offset as a whole number.
        _pendingScroll = MathF.Round(_settledTop / _unitsPerOffset);
        _pendingFrames = 10;
        _pendingLines = Math.Min(_lines.Count, (int)MathF.Ceiling((_settledTop + _height) / Theme.RowHeight));
        _scrollToUnmeasured = !_scaleKnown;
        _scroll.SetScrollOffset(_pendingScroll);
        _ownOffset = _scroll.ScrollOffset;
    }

    private void OnRowClicked(int index)
    {
        if (index < 0 || index >= _rows.Count || !_rows[index].Selectable) return;
        if (!_rows[index].Header) Highlight(index);
        RowSelected?.Invoke(index);
    }

    /// <summary>Highlights every line of the entry (and no other).</summary>
    private void Highlight(int index)
    {
        _selected = index;
        foreach (Row row in _rowControls)
            if (row.Highlight is { } highlight)
                highlight.Visible = row.Entry == index;
    }

    private void ClearRows()
    {
        foreach (IDisposable tooltip in _tooltips)
            tooltip.Dispose();
        _tooltips.Clear();
        if (!UiTeardown.GameUiFreed)
        {
            foreach (Row row in _rowControls)
            {
                row.Window.Close();
                row.Frame.Destroy();
            }
        }
        _rowControls.Clear();
        _lines.Clear();
        _owned.Clear();
        Own(_scroll);
        Own(_scroll.ContentContainer);
    }

    private void Own(IUiControl? control)
    {
        if (control is not null && control.NativeHandle != 0) _owned.Add(control.NativeHandle);
    }

    public void Dispose()
    {
        RowSelected = null;
        _wheelSubscription?.Dispose();
        ClearRows();
    }
}
