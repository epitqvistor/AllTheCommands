using DualMod.AllTheCommands.Client.Foulborn;
using DualMod.AllTheCommands.Client.GmCommands;
using DualMod.AllTheCommands.Client.Net;
using DualMod.AllTheCommands.Client.Ui;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client;

/// <summary>
/// Client half of <c>all-the-commands</c>: the HUD menu row and the hotkey (F8 unless rebound) that toggle the window, the protocol
/// client, and the list of tabs. To add a tab, add its factory to <see cref="TabFactories"/>.
/// </summary>
public sealed class AllTheCommandsClientMod : IClientMod
{
    private IClientContext? _context;
    private CommandClient? _client;
    private FoulbornClient? _foulborn;
    private MainWindow? _window;
    /// <summary>A stock HUD icon for the menu row (the game's sprite list has no room for a mod's own without a spritePatch).</summary>
    private const string MenuIcon = "Art/2DArt/UIImages/InGame/HUDCharacterPanel";
    private IHudMenuEntry? _menuEntry;
    private string? _menuLabel;
    private ReplyGate? _replies;
    // Where the window was dragged to; the next open in this session starts there. Not saved: a position from another
    // resolution or UI scale could open the window off screen, and the centre is a fine start for a new session.
    private (float X, float Y)? _position;
#if DEBUG
    private UiProbe? _probe;
#endif
    private bool _unloading;
    // Close asked while there was no HUD (loading): done once the window's mount is known again.
    private bool _closeWhenBack;
    // The window closed while one of its text boxes had focus: the game keeps that focus on the hidden box.
    private bool _focusLeftByWindow;
    // The focus was last put in a text box of the window, so a focused box can be the window's (not the chat or a stash search).
    private volatile bool _clickedInWindow;
    private IDisposable? _keys;
    // Whether the game got the window's images at startup: without them loading the window would take the HUD down.
    private WindowArt.State _art;

    private IEnumerable<Func<MainWindow, ITabPage>> TabFactories(IClientContext context, CommandClient client, FoulbornClient foulborn) =>
    [
        main => new GmCommandsTab(context, client, main),
        main => new FoulbornCreatorTab(context, foulborn, main),
        // Tabs other client mods registered (contract AllTheCommands.ExternalTabs.v1), after our own, by mod id.
        .. ExternalTabs.Factories(),
    ];

    public void Load(IClientContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        _unloading = false;
        // A reply updates the window's controls natively: hold it while the window is there but not known to be live.
        _replies = new ReplyGate(() => _window is not { } window || window.CheckMount() == PanelHost.Mount.Live);
        _client = new CommandClient(context, _replies);
        context.TrackDisposable(_client);
        _foulborn = new FoulbornClient(context, _replies);
        context.TrackDisposable(_foulborn);

        _art = WindowArt.Check(context);
        if (_art != WindowArt.State.Ready)
            context.Logger.Error($"{WindowArt.Help(_art)} The window stays shut.");

        // A row in the game's HUD menu (Options, Social, ...); the HUD shows it from the next character-select round trip.
        // HUD menu entries came in LECE 1.6.11, which mod.json requires.
        RegisterMenuEntry(context);

        context.TrackDisposable(context.Game.Input.Keybinds.Register(
            AllTheCommandsProtocol.ToggleKeybindId,
            "Toggle All The Commands",
            // VK_F8. Not Insert: LECE 1.5.0's shared overlay toggles on Insert and swallows the key before mods see it.
            KeyChord.FromKey(0x77),
            () =>
            {
                if (_unloading) return false;
                if (!ToggleKey.Toggles(context.Game.Input.IsTextInputFocused, ToggleKey.CanType(ToggleKey.CurrentChord(context)), _focusLeftByWindow))
                    return false; // a key that types, in a text box: it goes to the box
                ToggleWindow();
                return true;
            },
            // Called in text boxes too, so the toggle itself decides (ToggleKey.Toggles): a search box that had focus
            // when the window closed keeps it while hidden, and the key must still open the window then.
            allowWhenTextInputFocused: true));
        _keys = context.Game.Input.OnKey(OnKey, priority: 50, allowWhenTextInputFocused: true);
        context.TrackDisposable(_keys);
        // Seen in game (LECE 1.6.11): a click on a box of the window focuses it, a click elsewhere on the window leaves the
        // focus where it was (the chat keeps it), and a click outside it (the HUD menu) clears it. Only the first and the last
        // move the focus, so only they drop the focus a closed window left. (On 1.6.11 that focus did not outlive a reopen in the
        // robot run, but nothing in the SDK promises it.)
        context.TrackDisposable(context.Game.Input.OnMouse(e =>
        {
            if (e.Button != MouseButton.Left || e.Kind != InputEventKind.Down) return;
            if (_window?.ContainsPixel(e.X, e.Y) != true) { _focusLeftByWindow = false; _clickedInWindow = false; }
            else if (context.Game.Hover.HoveredControl is ITextBox) { _focusLeftByWindow = false; _clickedInWindow = true; }
        }, priority: 50, allowWhenTextInputFocused: true));

        TextBoxText.Initialize(context);
        GemLevelHooks.Install(context);
        Dropdowns.Initialize(context);
        ItemArt.Initialize(context);
        PanelTooltip.Initialize(context);
#if DEBUG
        _probe = UiProbe.CreateIfEnabled(context);
#endif
        ExternalTabs.PublishHost(ShowExternalStatus);
        ExternalTabs.PublishText(TextBoxText.Read, TextBoxText.Write);
        // An area change closes the window, as it closes the game's own panels.
        context.Game.Lifecycle.AreaLeft += OnAreaChanged;
        context.Game.Lifecycle.AreaEntered += OnAreaChanged;
        context.Game.Frame += OnFrame;
        context.Logger.Info("Loaded all-the-commands client module.");
    }

    private void RegisterMenuEntry(IClientContext context)
    {
        _menuLabel = ToggleKey.MenuLabel(ToggleKey.Current(context));
        _menuEntry = context.Game.Screens.RegisterHudMenuEntry(
            AllTheCommandsProtocol.MenuEntryId, _menuLabel, MenuIcon + "Normal", ToggleWindow,
            hoverSprite: MenuIcon + "Hover", pressedSprite: MenuIcon + "Down");
        context.TrackDisposable(_menuEntry);
    }

    public void Unload()
    {
        _unloading = true;
        ExternalTabs.WithdrawHost();
        if (_context is { } context)
        {
            context.Game.Frame -= OnFrame;
            context.Game.Lifecycle.AreaLeft -= OnAreaChanged;
            context.Game.Lifecycle.AreaEntered -= OnAreaChanged;
        }
        CloseWindow();
        _menuEntry = null; // disposed by the context (TrackDisposable)
#if DEBUG
        _probe?.Dispose();
        _probe = null;
#endif
        Dropdowns.Shutdown();
        ItemArt.Shutdown();
        PanelTooltip.Shutdown();
        _client = null;
        _foulborn = null;
        _replies = null;
        _context = null;
    }

    private void ToggleWindow() => OnGameThread(() =>
    {
        if (_unloading || _context is not { } context || _client is not { } client || _foulborn is not { } foulborn)
            return;

        if (_window is { IsOpen: true })
        {
            CloseWindow();
            return;
        }

        // Like the game's own panels, none over the pause menu. LECE (1.6.11) still fires mod keybinds while it is open.
        if (context.Game.Screens.IsPanelOpen(GamePanel.EscapeMenu))
        {
            context.Logger.Info("Pause menu open: not opening the window.");
            return;
        }

        IUiControl? host = context.Game.Screens.IsInGame
            ? PanelHost.FindRoot(context.Game.Screens.GetPanelControl(GamePanel.Hud))
            : null;
        if (host is null)
        {
            // Login, character select, loading: ignore the key, like the game's own panel keys (no message window).
            context.Logger.Info("Not in game (no HUD): not opening the window.");
            return;
        }

        if (_art != WindowArt.State.Ready)
        {
            context.Logger.Info($"Not opening the window: {_art}.");
            context.Game.Toasts.Show("All The Commands", WindowArt.Toast(_art), ToastSeverity.Error, TimeSpan.FromSeconds(12));
            context.Game.Chat.AddLocalMessage(WindowArt.Help(_art));
            return;
        }

        try
        {
            OpenMainWindow(context, host, client, foulborn);
        }
        catch (Exception ex)
        {
            context.Logger.Error($"All The Commands window failed to open: {ex}");
            context.Game.Toasts.Show("All The Commands", "The window failed to open; see the client log.", ToastSeverity.Error);
            CloseWindow();
        }
    });

    // The window goes into the game's real UI root (PanelHost) instead of LECE's captured root, which can be a detached
    // or transient tree; that also covers what the old root-refresh probe (a throwaway top-level Load) worked around.
    private void OpenMainWindow(IClientContext context, IUiControl host, CommandClient client, FoulbornClient foulborn)
    {
        var window = new MainWindow(context, host, TabFactories(context, client, foulborn), _position,
            () => ToggleKey.Current(context));
        window.Closed += () =>
        {
            _position = window.Position ?? _position;
            // Any close (the X too): a box of the window that had the focus keeps it while hidden. _clickedInWindow says
            // the last click that moved the focus put it in one of the window's boxes.
            if (_context is { } ctx) _focusLeftByWindow |= _clickedInWindow && ctx.Game.Input.IsTextInputFocused;
            if (!ReferenceEquals(_window, window)) return;
            _window = null;
            _closeWhenBack = false;
            Dropdowns.Reset();
        };
        _window = window;
        _closeWhenBack = false;
    }

    /// <summary>The footer line, for tabs from other mods (the "host" entry of ExternalTabs.v1).</summary>
    private void ShowExternalStatus(string text) => OnGameThread(() => _replies?.Run(() =>
    {
        // Through the reply gate, like a server reply: not into a window whose controls the game is rebuilding.
        if (!_unloading)
            _window?.SetStatus(text);
    }));

    // Game thread, before the game sees the key.
    private void OnKey(KeyEventArgs e)
    {
        if (_unloading || !e.IsDown) return;
        if (e.VirtualKey == 0x0D) // VK_RETURN
        {
            EnterKey.Down(e.IsRepeat);
            // The closed window's box can't take it: it opens or submits the chat.
            _focusLeftByWindow = false;
            // A box the window's click focused takes it (search, run a command) and may keep the focus; else it's the chat.
            if (!e.IsTextInputFocused) _clickedInWindow = false;
        }
        // Escape closes the window like the game's own panels, without also opening the game menu. This handler runs
        // before Dropdowns' (lower priority first), so an open dropdown is still flagged here and keeps this Escape.
        // A text box the window's last click can't have focused (the chat) keeps its own Escape, as in the game.
        if (ToggleKey.EscapeCloses(e.VirtualKey, e.IsRepeat, _window is { IsOpen: true }, Dropdowns.IsOpen)
            && (!e.IsTextInputFocused || _clickedInWindow))
        {
            CloseWindow();
            e.Handled = true;
        }
    }

    private void OnAreaChanged<T>(T _) => OnGameThread(() =>
    {
        if (!_unloading && _window is not null)
            CloseWindow(); // during the load (no HUD) it waits for the next frame that can tell
    });

    private void OnFrame(float deltaSeconds)
    {
        if (_unloading) return;
#if DEBUG
        _probe?.OnFrame();
#endif
        // Outside the game the window's boxes are gone with the game UI, so no focus there can be one the window left:
        // a stale flag (left the game with no click or Enter: disconnect, kick) would swallow a typing key on the login form.
        if (_context is { } c && !c.Game.Screens.IsInGame && (_focusLeftByWindow || _clickedInWindow))
        {
            c.Logger.Info("Out of game: dropped the text focus the window had left.");
            _focusLeftByWindow = false;
            _clickedInWindow = false;
        }
        // The menu row names the key bound now (a rebind shows without a restart).
        if (_menuEntry is { } entry && _context is { } ctx && ToggleKey.MenuLabel(ToggleKey.Current(ctx)) is var label
            && label != _menuLabel)
        {
            _menuLabel = label;
            entry.Label = label;
        }
        // Leaving the game (character select, login) frees the game UI the window is mounted in, and a rebuilt UI hangs
        // the HUD under a new root; either way drop the window without touching it: a parent check would read freed
        // memory and could pass. Without a HUD (loading) leave the window alone until it is back. All of this before
        // Dropdowns.OnFrame, which reads the open drop-down's place.
        if (_window is { } window)
        {
            switch (window.CheckMount())
            {
                case PanelHost.Mount.Gone:
                    _window = null;
                    _closeWhenBack = false;
                    Dropdowns.Reset(); // its drop-downs are freed with the window
                    window.Abandon();
                    return;
                case PanelHost.Mount.Unknown:
                    return;
            }
            if (_closeWhenBack)
            {
                CloseWindow();
                return;
            }
        }
        _replies?.Flush();
        Dropdowns.OnFrame();
        _window?.OnFrame(deltaSeconds);
    }

    private void CloseWindow()
    {
        MainWindow? window = _window;
        // Without a HUD the window may still be live and on screen, or already freed: dropping it now could leave it
        // showing, closing it could touch freed memory. Wait for the next frame that can tell (not on unload: no frames).
        if (window is not null && !_unloading && window.CheckMount() == PanelHost.Mount.Unknown)
        {
            _closeWhenBack = true;
            return;
        }
        _window = null;
        _closeWhenBack = false;
        Dropdowns.Reset();
        if (window is { IsOpen: true } && _context is { } context)
            _focusLeftByWindow |= _clickedInWindow && context.Game.Input.IsTextInputFocused; // read before the close moves anything
        window?.Close();
        window?.Dispose();
    }

    private void OnGameThread(Action action)
    {
        if (_context is not { } context) return;
        if (context.Scheduler.IsOnGameThread) action();
        else context.Scheduler.RunOnGameThread(action);
    }
}
