using DualMod.AllTheCommands.Client.Net;
using DualMod.AllTheCommands.Client.Ui;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Foulborn;

/// <summary>
/// The Crucible view of the middle column: the five slots, and under them the modifiers the selected one can have. A click
/// on a modifier puts it in the slot, a click on the one that is in takes it out. The lists are the server's.
/// </summary>
public sealed class CrucibleView : IDisposable
{
    /// <summary>As many as the list shows (gen_ui.py: crucible_list_host).</summary>
    public const int PageSize = 15;

    private readonly FoulbornClient _client;
    private readonly ScrollingList _slots, _list;
    private readonly PolledTextBox _search;
    private readonly ILabel? _hint;
    private readonly PagerView _pager;
    private readonly PagerState _pages = new();

    private FoulbornDraft? _draft;
    private IReadOnlyList<FbModInfo> _mods = [];
    private int _slot, _offset, _total;
    private bool _scrolls = ListStyle.Current.Scrolls;
    private bool _shown;
    private string _signature = "";
    // A click is acted on in the next frame: it rebuilds the rows, the clicked one among them.
    private Action? _clicked;

    private int Page => _scrolls ? ListStyle.ServerPage : PageSize;

    /// <summary>The selected slot, the search and the page, to reopen the window on.</summary>
    public sealed record State(int Slot, string Search, int Offset);

    /// <summary>From managed copies only (safe after the game freed the controls).</summary>
    public State Current => new(_slot, _search.Seen, _offset);

    /// <summary>Raised with the slot (0 to 4) and the modifier to put in it.</summary>
    public event Action<int, FbModInfo>? Chosen;

    /// <summary>Raised with the slot to empty.</summary>
    public event Action<int>? Emptied;

    public CrucibleView(IClientContext context, FoulbornClient client, IUiWindow layout)
    {
        _client = client;
        _hint = layout.Find<ILabel>("crucible_hint");
        _search = new PolledTextBox(layout.Require<ITextBox>("crucible_search_box"), 64)
            .WithHint(layout.Find<ILabel>("crucible_search_placeholder"), WindowLayout.Current.ModifierWidth - 178f);
        _search.Settled += _ => Reload(0, force: true);
        if (layout.Find<IButton>("crucible_empty_button") is { } empty)
            empty.Clicked += () => _clicked = Empty;
        _pager = new PagerView(layout, "crucible", WindowLayout.Current.CruciblePager);
        _pager.PageChosen += page => Reload((page - 1) * Page, force: true);

        _slots = new ScrollingList(context, layout.Require<IUiControl>("crucible_slots_host"), "atc_fb_cslot", WindowLayout.Current.ModifierList,
            CrucibleItems.Slots * Theme.ModifierRowHeight, scrollbarRoom: ScrollingList.PagedRoom, look: RowLook.Modifier, fullWhenItFits: true);
        _slots.RowSelected += i => _clicked = () => Select(i);
        _list = new ScrollingList(context, layout.Require<IUiControl>("crucible_list_host"), "atc_fb_cmods", WindowLayout.Current.ModifierList,
            PageSize * Theme.ModifierRowHeight, scrollbarRoom: ScrollingList.PagedRoom, look: RowLook.Modifier, fullWhenItFits: true);
        _list.RowSelected += i => _clicked = () => Choose(i);
        _client.CrucibleReceived += OnMods;
    }

    public void SetDraft(FoulbornDraft draft, bool newItem)
    {
        _draft = draft;
        if (newItem)
        {
            _slot = _offset = 0;
            _search.Write("");
        }
        _signature = "";
        Refresh();
    }

    /// <summary>Puts the view back on <paramref name="state"/>, after <see cref="SetDraft"/>.</summary>
    public void Restore(State state)
    {
        _slot = Math.Clamp(state.Slot, 0, CrucibleItems.Slots - 1);
        _search.Write(state.Search);
        _offset = state.Offset;
        _signature = "";
        if (_shown) ShowSlots();
        Reload(_offset, force: false);
    }

    /// <summary>The item changed: the slots and the list follow it.</summary>
    public void Refresh()
    {
        if (_shown) ShowSlots();
        Reload(0, force: false);
    }

    /// <summary>On screen or not. Nothing is asked of the server for a view that is not.</summary>
    public void Show(bool shown)
    {
        _slots.OnScreen = _list.OnScreen = shown;
        if (shown == _shown) return;
        _shown = shown;
        if (!shown) return;
        ShowSlots();
        Reload(_offset, force: false);
    }

    /// <summary>Selects a slot, with the search cleared so the list has its modifier.</summary>
    public void Open(int slot)
    {
        if (slot is < 0 or >= CrucibleItems.Slots) return;
        _search.Write("");
        Select(slot);
    }

    public void OnFrame(float deltaSeconds)
    {
        if (_clicked is { } clicked)
        {
            _clicked = null;
            clicked();
        }
        _search.OnFrame(deltaSeconds);
        if (_scrolls != ListStyle.Current.Scrolls)
        {
            _scrolls = !_scrolls;
            Reload(_offset + _list.TopIndex, force: true);
        }
        _slots.OnFrame();
        _list.OnFrame();
    }

    private void Select(int slot)
    {
        _slot = slot;
        _offset = 0;
        if (_shown) ShowSlots();
        Reload(0, force: false);
    }

    private void Choose(int index)
    {
        if (_mods.ElementAtOrDefault(index) is not { } mod) return;
        if (_draft?.CrucibleIn(_slot)?.Info.Id == mod.Id)
        {
            Empty();
            return;
        }
        Chosen?.Invoke(_slot, mod);
        // Refused or not, the rows show what is in the slot.
        ShowMods(keepPlace: true);
    }

    private void Empty()
    {
        Emptied?.Invoke(_slot);
        if (_mods.Count > 0) ShowMods(keepPlace: true);
    }

    private void ShowSlots() => _slots.SetRows([.. Enumerable.Range(0, CrucibleItems.Slots).Select(slot =>
        _draft?.CrucibleIn(slot) is { } mod
            ? new ListRow($"{slot + 1}   {ModText.Of(mod)}", FoulbornColours.Scourge, Tooltip: () => AffixBrowser.Tooltip(mod.Info), Note: Doubt(mod.Info))
            : new ListRow($"{slot + 1}   Empty", Theme.TextFaint))], _slot);

    private static string? Doubt(FbModInfo mod) => mod.Crucible?.Doubtful == true ? "may not work" : null;

    private void Reload(int offset, bool force)
    {
        if (!_shown) return;
        if (_draft is not { HasItem: true } draft)
        {
            ShowMessage("Choose an item first.");
            return;
        }
        // The other slots' modifiers (and, at the server, their other tiers) are left out; free mode leaves nothing out.
        List<string> exclude = draft.Free ? [] : [.. draft.Crucible.Where(m => m.Slot != _slot).Select(m => m.Info.Id)];
        var request = new FbModsRequest(0, draft.Free ? FoulbornPool.AnyCrucible : FoulbornPool.Crucible, draft.Base?.Id ?? "",
            draft.Mode == FoulbornMode.Unique ? draft.Unique?.Name ?? "" : "", draft.ItemLevel, _search.Text, "", "",
            PagedRows.PageStart(offset, Page), Page, exclude, [], _slot);
        // What the list is of, whatever its page: while that stays, so does the page.
        string signature = $"{request with { Offset = 0, ExcludeIds = [], ExcludeFamilies = [] }}|{string.Join(',', exclude)}";
        if (!force && signature == _signature) return;
        _signature = signature;
        _client.RequestCrucible(request);
    }

    private void OnMods(FbModsResponse response)
    {
        if (response.Error is { } error && response.Mods.Count == 0)
        {
            ShowMessage(error);
            return;
        }
        _mods = response.Mods;
        _total = response.Total;
        _offset = response.Offset;
        ShowMods(keepPlace: false);
        _pages.At(_offset, _total, Page);
        _pager.Show(_pages);
    }

    /// <summary>The rows, the slot's own modifier marked.</summary>
    private void ShowMods(bool keepPlace)
    {
        string slot = $"Slot {_slot + 1}: {_total} modifier{(_total == 1 ? "" : "s")}";
        if (_hint is not null)
            _hint.Text = _draft?.Free == true ? $"{slot}, every one of the game" : $"{slot} at item level {_draft?.ItemLevel}";
        if (_mods.Count == 0)
        {
            _list.SetRows([new ListRow("Nothing matches", Theme.TextFaint, Selectable: false)]);
            return;
        }
        string? chosen = _draft?.CrucibleIn(_slot)?.Info.Id;
        int at = _mods.ToList().FindIndex(m => m.Id == chosen), top = _list.TopIndex;
        _list.SetRows([.. _mods.Select(m => new ListRow(m.Lines.Count == 0 ? m.Id : string.Join(" / ", m.Lines),
            m.Id == chosen ? FoulbornColours.Scourge : Theme.Text, Tooltip: () => AffixBrowser.Tooltip(m), Note: Doubt(m)))], at);
        if (keepPlace && top > 0) _list.ScrollToStart(top);
    }

    private void ShowMessage(string text)
    {
        _mods = [];
        _total = 0;
        _signature = "";
        if (_hint is not null) _hint.Text = "";
        _list.SetRows([new ListRow(text, Theme.TextFaint, Selectable: false)]);
        _pages.At(0, 0, Page);
        _pager.Show(_pages);
    }

    public void Dispose()
    {
        _client.CrucibleReceived -= OnMods;
        Chosen = null;
        Emptied = null;
        _slots.Dispose();
        _list.Dispose();
    }
}
