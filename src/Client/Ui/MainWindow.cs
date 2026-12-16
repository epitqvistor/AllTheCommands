using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>
/// The All The Commands window: loads the chrome (Panel.ui), names its tabs (<see cref="TabStrip"/>), builds
/// one <see cref="ITabPage"/> per tab and owns the footer status line. Lives from one open to the next close.
/// </summary>
public sealed class MainWindow : IDisposable
{
    private readonly IClientContext _context;
    private readonly IUiControl _host;
    private readonly IUiWindow _window;
    private readonly List<ITabPage> _pages = [];
    private readonly List<bool> _built = [];
    private readonly TabStrip? _tabs;
    private readonly ILabel? _status;
    private readonly ILabel? _keyHint;
    private readonly Func<string?>? _toggleKey;
    private string? _shownKeyHint;
    private readonly CutTextTips _statusTips;
    private readonly IDisposable? _mouse;
    private readonly (float X, float Y)? _startAt;
    private volatile WindowDrag? _drag; // set on the game thread, read by the input handler
    private (float X, float Y) _layoutOrigin; // where the layout puts the window (SetPosition moves it from there)
    private (float X, float Y) _offset; // last SetPosition
    private (float X, float Y, float Width, float Height) _screen;
    private volatile bool _interactive; // live and shown this frame: set on the game thread, read by the input handler
    private volatile float _uiPerPixel;
    private volatile bool _disposed;

    /// <summary>The switch between numbered pages and a scrollbar, left of the close button (gen_ui.py: panel).</summary>
    public const string ListSwitch = "lists_switch";
    public const float ListSwitchWidth = 220f, ListSwitchHeight = 40f;
    /// <summary>What the switch takes of the title bar, left of the close button: not for dragging the window.</summary>
    public const float ListSwitchRoom = ListSwitchWidth + 32f;

    private readonly SegmentedSwitch _lists;
    private readonly ILabel? _listsCaption;

    public event Action? Closed;

    /// <param name="host">The game's UI root (see <see cref="PanelHost"/>); the window is created inside it.</param>
    /// <param name="position">Where the last window of this session was moved to (its top-left corner), if it was.</param>
    /// <param name="toggleKey">The key bound to the toggle now (null: unbound), for the footer hint.</param>
    public MainWindow(IClientContext context, IUiControl host, IEnumerable<Func<MainWindow, ITabPage>> pageFactories,
        (float X, float Y)? position = null, Func<string?>? toggleKey = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(pageFactories);
        _context = context;
        _host = host;

        // A second Panel.ui under the same parent makes the game delete every sibling (the whole HUD); see PanelHost.
        int leftovers = PanelHost.RemoveLeftovers(host, AllTheCommandsProtocol.PanelWindowId);
        if (leftovers > 0)
            context.Logger.Warn($"Removed {leftovers} leftover '{AllTheCommandsProtocol.PanelWindowId}' control(s) before opening the window.");

        WindowLayout.Choose(Screen()?.Width);
        ExternalTabs.PublishPageSize(WindowLayout.Current.Tab, WindowLayout.TabHeight);
        // No window id: an id would register the window globally and the next open would "replace" (touch) this one.
        _window = context.Game.Ui.CreateWindowInto(host, WindowLayout.Current.Ui(AllTheCommandsProtocol.PanelUiPath), null);
        if (_window.NativeHandle == nint.Zero)
        {
            _window.Dispose();
            throw new InvalidOperationException("The game did not create the window.");
        }
        _statusTips = new CutTextTips();
        try
        {
            _window.Closed += OnWindowClosed;
            _status = _window.Find<ILabel>("status_label");
            _keyHint = _window.Find<ILabel>("hotkey_hint_label");
            _toggleKey = toggleKey;
            ShowToggleKey();
            PanelTooltip.Bind(_window);

            if (_window.Find<IButton>("close_button") is { } close)
                close.Clicked += Close;

            _listsCaption = _window.Find<ILabel>("lists_caption");
            _lists = new SegmentedSwitch(_window, ListSwitch, 2, ListSwitchWidth, ListSwitchHeight);
            _lists.SetOptions(["Pages", "Scroll"], ListStyle.Current.Scrolls ? 1 : 0);
            _lists.Changed += OnListStyle;

            // A page is built the first time its tab shows: building every tab at open was most of the open's lag.
            foreach (Func<MainWindow, ITabPage> factory in pageFactories)
            {
                ITabPage page = factory(this);
                if (_pages.Count == TabStrip.Most)
                {
                    context.Logger.Warn($"No room for the tab '{page.Title}': the window shows {TabStrip.Most}.");
                    page.Dispose();
                    continue;
                }
                _pages.Add(page);
                _built.Add(false);
            }

            _tabs = new TabStrip(_window, [.. _pages.Select(p => p.Title)], WindowLayout.Current.Inner);
            _tabs.Selected += OnActiveTabChanged;
            if (_pages.Count > 0)
            {
                // The tab shown when the window last closed, if it is still there.
                int start = Math.Max(0, _pages.FindIndex(p => p.Title == _lastTab));
                _tabs.Select(start);
                try { Show(start); }
                catch (Exception ex) when (start != 0)
                {
                    // A kept tab that fails must not stop every later open: the window falls back to the first one.
                    _context.Logger.Error($"Tab '{_pages[start].Title}' failed to build: {ex}");
                    _lastTab = null;
                    _tabs.Select(0);
                    Show(0);
                }
            }

            _startAt = position;
            _drag = CreateDrag(position);
            _mouse = context.Game.Input.OnMouse(OnMouse, priority: 10, allowWhenTextInputFocused: true);
        }
        catch
        {
            Dispose(); // a half-built window would stay on screen until the next open removed it
            throw;
        }
    }

    public IClientContext Context => _context;

    public bool IsOpen => !_disposed && _window.IsOpen;

    /// <summary>Shows a line in the footer.</summary>
    public void SetStatus(string text, string? colour = null)
    {
        if (_disposed || _status is null) return;
        _statusTips.Set(_status, text, WindowLayout.Current.StatusWidth, TextFit.Small);
        _status.ForegroundColor = colour ?? Theme.TextMuted;
    }

    // Panel.ui's "F8 - show or hide" until the first call; written only when the text changes.
    private void ShowToggleKey()
    {
        if (_keyHint is null || _toggleKey is null) return;
        string hint = ToggleKey.Hint(_toggleKey());
        if (hint == _shownKeyHint) return;
        _keyHint.Text = hint;
        _shownKeyHint = hint;
    }

    /// <summary>Where the window's top-left corner stands, in UI units (the next open in this session keeps it).</summary>
    public (float X, float Y)? Position => _drag?.Position ?? _startAt;

    /// <summary>Game thread, only while the window is mounted (the caller checks).</summary>
    public void OnFrame(float deltaSeconds)
    {
        if (!IsOpen) return;
        ShowToggleKey(); // a rebind while the window is open
        ApplyDrag();
        for (int i = 0; i < _pages.Count; i++)
            if (_built[i])
                _pages[i].OnFrame(deltaSeconds);
        PanelTooltip.OnFrame();
    }

    // SetPosition places the window relative to the spot its float = centre puts it (and drops Panel.ui's y), so
    // that spot is measured with SetPosition(0, 0), as Spectre Manager does; the rect follows at once, so nothing shows.
    // The title bar is the header without the close button and the lists switch at its right end.
    // Null until the game has laid the window and its header out; OnFrame tries again each frame.
    private WindowDrag? CreateDrag((float X, float Y)? position)
    {
        UiRect rect = _window.Rect;
        if (Screen() is not { } screen || rect.Width <= 0f || rect.Height <= 0f) return null;
        // The header's first rect can still be the centred spot before the stack layout runs: wait until it is inside.
        if (_window.Find<IUiControl>("header_bar")?.Rect is not { Width: > 0f } h || h.X < rect.X || h.X + h.Width > rect.X + rect.Width) return null;
        float right = _window.Find<IButton>("close_button") is { } close && close.Rect.Width > 0f ? close.Rect.X - ListSwitchRoom : h.X + h.Width;
        (float X, float Y, float Width, float Height) title = (h.X - rect.X, h.Y - rect.Y, right - h.X, h.Height);

        _window.SetPosition(0f, 0f);
        UiRect origin = _window.Rect;
        _layoutOrigin = (origin.X, origin.Y);
        _screen = screen;
        var drag = new WindowDrag((rect.X, rect.Y), (rect.Width, rect.Height), title, screen);
        (float X, float Y) at = drag.Clamp(position?.X ?? rect.X, position?.Y ?? rect.Y);
        drag = new WindowDrag(at, (rect.Width, rect.Height), title, screen);
        _offset = (at.X - _layoutOrigin.X, at.Y - _layoutOrigin.Y);
        _window.SetPosition(_offset.X, _offset.Y);
        return drag;
    }

    private void ApplyDrag()
    {
        _uiPerPixel = UiPerPixel();
        if (_drag is null)
        {
            _drag = CreateDrag(_startAt);
            return;
        }
        if (Screen() is not { } screen) return;
        UiRect rect = _window.Rect;
        // Another resolution or UI scale moves the spot the layout centres the window on: read it again from where the
        // window stands now (the last move was frames ago; the rect may lag a move made this frame).
        if (screen != _screen)
        {
            _screen = screen;
            _layoutOrigin = (rect.X - _offset.X, rect.Y - _offset.Y);
        }
        if (_drag.TakeMove((rect.Width, rect.Height), screen, out (float X, float Y) at))
        {
            _offset = (at.X - _layoutOrigin.X, at.Y - _layoutOrigin.Y);
            _window.SetPosition(_offset.X, _offset.Y);
        }
    }

    // The HUD's rect is the whole screen in UI units.
    private (float X, float Y, float Width, float Height)? Screen() =>
        _context.Game.Screens.GetPanelControl(GamePanel.Hud)?.Rect is { Width: > 0f, Height: > 0f } r ? (r.X, r.Y, r.Width, r.Height) : null;

    private float UiPerPixel()
    {
        CameraState camera = _context.Game.Camera.GetState();
        return camera.ViewportHeight > 0f ? CameraState.VirtualUiHeight / camera.ViewportHeight : 0f;
    }

    /// <summary>Whether the cursor at (<paramref name="x"/>, <paramref name="y"/>) in client pixels is on the live window.</summary>
    public bool ContainsPixel(int x, int y)
    {
        float scale = _uiPerPixel;
        return !_disposed && _interactive && _drag is { } drag && scale > 0f && drag.Contains(x * scale, y * scale);
    }

    // Game thread (LECE input handlers): only the drag state changes here; OnFrame moves the window. The press is left
    // to the game (the panel takes it, so no world click): LECE swallows the release of a handled press before mod
    // handlers see it, and without that release the drag would follow the cursor until the next click.
    private void OnMouse(MouseEventArgs e)
    {
        if (_disposed || _drag is not { } drag) return;
        // Presses only while the window is live (not while loading or after the game freed it); a release always counts.
        if (e.Kind == InputEventKind.Down && !_interactive) return;
        float scale = _uiPerPixel;
        switch (e.Kind)
        {
            case InputEventKind.Down when e.Button == MouseButton.Left && scale > 0f:
                drag.Press(e.X * scale, e.Y * scale);
                break;
            case InputEventKind.Move when scale > 0f:
                drag.Move(e.X * scale, e.Y * scale);
                break;
            case InputEventKind.Up: // any release ends it (one can arrive without its button); a missed one ends at the next press
                drag.Release();
                break;
        }
    }

    public void Close()
    {
        if (_disposed) return;
        if (_window.IsOpen && !IsAttached())
        {
            Abandon();
            return;
        }
        if (_window.IsOpen)
            _window.Close();
        else
            OnWindowClosed();
    }

    /// <summary>Where the window's root stands this frame; <see cref="PanelHost.Mount.Gone"/> out of the game.</summary>
    public PanelHost.Mount CheckMount()
    {
        PanelHost.Mount mount = FindMount();
        _interactive = mount == PanelHost.Mount.Live && !_disposed;
        return mount;
    }

    private PanelHost.Mount FindMount()
    {
        if (!_context.Game.Screens.IsInGame) return PanelHost.Mount.Gone;
        try
        {
            IUiControl? root = PanelHost.FindRoot(_context.Game.Screens.GetPanelControl(GamePanel.Hud));
            return PanelHost.Check(root, _host.NativeHandle, _window.NativeHandle);
        }
        catch (Exception ex)
        {
            _context.Logger.Warn($"Could not find the game's UI root: {ex.Message}");
            return PanelHost.Mount.Unknown;
        }
    }

    private bool IsAttached()
    {
        // Out of the game the root may already be freed: don't read it.
        if (!_context.Game.Screens.IsInGame) return false;
        try
        {
            IUiControl? root = PanelHost.FindRoot(_context.Game.Screens.GetPanelControl(GamePanel.Hud));
            return PanelHost.IsMounted(root, _host.NativeHandle, _window.NativeHandle);
        }
        catch (Exception ex)
        {
            _context.Logger.Warn($"Could not check the window's parent: {ex.Message}");
            return false;
        }
    }

    // The game already freed the window (its parent was rebuilt, or the game UI was torn down on leaving the game), so
    // destroying it would touch freed memory. The pages still let go of their events and tooltips.
    public void Abandon()
    {
        if (_disposed) return;
        _context.Logger.Info("The game freed the window's controls; dropping the window without destroying them.");
        _disposed = true;
        _mouse?.Dispose();
        _window.Closed -= OnWindowClosed;
        if (_tabs is not null)
            _tabs.Selected -= OnActiveTabChanged;
        // Handles zeroed first, so nothing the pages let go of can reach the freed controls natively.
        bool cleared = ClearHandles();
        UiTeardown.WhileGameUiFreed(DisposePages);
        if (cleared)
            ForgetWindow();
        Closed?.Invoke();
    }

    private bool ClearHandles()
    {
        try
        {
            if (NativeForget.ClearHandles(_window)) return true;
            _context.Logger.Warn("This LECE build hides the window's native handles; the dropped window stays in its list until unload.");
        }
        catch (Exception ex)
        {
            _context.Logger.Warn($"Could not let go of the dropped window: {ex.Message}");
        }
        return false;
    }

    // LECE keeps every window a mod created and destroys it at mod unload (hot reload, disable): with the game's controls
    // freed that would be a native destroy on freed memory. With the handles zeroed, closing now is managed-only and
    // the unload finds it already destroyed.
    private void ForgetWindow()
    {
        try
        {
            _window.Close();
            _window.Dispose();
        }
        catch (Exception ex)
        {
            _context.Logger.Warn($"Could not let go of the dropped window: {ex.Message}");
        }
    }

    private void DisposePages()
    {
        PanelTooltip.Unbind(); // first: a shown tooltip's Detach would hide the frame natively, freed when dropped
        foreach (ITabPage page in _pages)
        {
            try { page.Dispose(); }
            catch (Exception ex) { _context.Logger.Warn($"Tab '{page.Title}' failed to dispose: {ex.Message}"); }
        }
        _pages.Clear();
        _built.Clear();
        _statusTips.Dispose();
    }

    // The tab last shown, by title, while the game runs: the next window opens on it.
    private static string? _lastTab;

    private void OnActiveTabChanged(int index)
    {
        if (index < 0 || index >= _pages.Count) return;
        _lastTab = _pages[index].Title;
        try { Show(index); }
        catch (Exception ex)
        {
            // The first tab's failure stops the open (the constructor rethrows); a later tab's only that tab.
            _context.Logger.Error($"Tab '{_pages[index].Title}' failed to build: {ex}");
            SetStatus($"The {_pages[index].Title} tab failed to build: {ex.Message}", Theme.Error);
        }
    }

    private void OnListStyle(int choice)
    {
        bool scrolls = choice == 1;
        if (!ListStyle.Current.Choose(scrolls)) SetStatus(ListStyle.Current.LastError!, Theme.Error);
        else SetStatus(scrolls ? "Lists scroll now" : "Lists turn pages now");
    }

    private void Show(int index)
    {
        // Another mod's tab has lists of its own, which the switch does not change.
        bool ours = _pages[index] is not ExternalTabPage;
        _lists.Visible = ours;
        if (_listsCaption is not null) _listsCaption.Visible = ours;
        ScrollingList.ShownPage = index; // before Build: a list belongs to the page it is made in
        if (!_built[index])
        {
            _built[index] = true;
            _pages[index].Build(_tabs!.Page(index));
        }
        _pages[index].OnShown();
    }

    private void OnWindowClosed()
    {
        if (_disposed) return;
        Dispose();
        Closed?.Invoke();
    }

    public void Dispose()
    {
        if (_disposed) return;
        if (_window.IsOpen && !IsAttached())
        {
            Abandon();
            return;
        }
        _disposed = true;
        _mouse?.Dispose();
        _window.Closed -= OnWindowClosed;
        if (_tabs is not null)
            _tabs.Selected -= OnActiveTabChanged;
        DisposePages();
        if (_window.IsOpen)
            _window.Close();
        _window.Dispose();
    }
}
