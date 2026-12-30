#nullable enable
// /stash_upgrade [premium | quad] [tab name | all]: turn stash tabs of the personal stash into premium or quad ones, items
// kept. Compiled by LocalExile's ModHost against the live Gateway, like AllTheCommandsLocalExileEntry.cs; the rules are StashUpgrade.cs.
//
// The Gateway can add tabs (AccountStash.AddTabs) but not change one's type, so StashTabBinding sets the private record
// under the stash's own lock and saves it with the stash's own Persist, as AccountStash.SetPublic does. The client then
// gets the tab list again (S->C 0x136), as after a change in the tab settings.
//
// A quad tab is bigger, and the client keeps the size and the built page of every tab it has shown. So a quad upgrade
// waits until the stash is closed, which the Gateway knows only once the character has moved away from it. Then the
// client's copy of those tabs is dropped (their pages detached in the list, as the Gateway does before a reopen, then
// S->C 0xc1) and it asks for them again, 24 x 24, when it shows them.

using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using DualMod.AllTheCommands.Server;
using DualMod.AllTheCommands.Shared;
using GameServer.Core;
using GameServer.Core.Protocol.Instance;
using GameServer.Modding;

public static class StashUpgradeGatewayCommand
{
    public const string Usage = "/stash_upgrade [premium | quad] [tab name | all] (dev: turn the stash tabs of a name, or all of them, into premium or quad tabs; quad waits until you step away from the stash; items kept, cannot be undone)";

    /// <summary>Quad upgrades waiting for the stash to close, by player: one each, the last asked for.</summary>
    private static readonly ConcurrentDictionary<Player, IReadOnlyList<string>> Waiting = new();

    public static IDisposable Register(string owner, ServerAccess access, Action<string> log) => new Hooks(
        GameEvents.Command(owner, AllTheCommandsProtocol.StashUpgradeCommand, Usage, (player, args) =>
            access.Refusal(() => Program.Commands(player).Usages.Select(c => c.Name), Handler.StashUpgrade) is { } refusal
                ? player.Commands!.Reply(refusal)
                : UpgradeAsync(player, args, log)),
        GameEvents.AreaTick.Add(owner, GameEvents.Always((player, _) =>
            Waiting.IsEmpty || player.StashOpen || !Waiting.TryRemove(player, out var args) ? Task.CompletedTask
                : FinishAsync(player, args, log))),
        // The next area sends the stash anew, so only the save is changed here.
        GameEvents.PlayerLeaving.Add(owner, (player, _) =>
        {
            if (Waiting.TryRemove(player, out var args) && StashTabBinding.TryCreate(out string? _) is { } binding)
                binding.Upgrade(Game.PersonalStashOf(player), args, out byte _, out string? _);
            return Task.CompletedTask;
        }));

    private sealed class Hooks(params IDisposable[] hooks) : IDisposable
    {
        public void Dispose()
        {
            foreach (var hook in hooks) hook.Dispose();
            Waiting.Clear();
        }
    }

    /// <summary>The window's pick list of this player's tabs.</summary>
    public static IReadOnlyList<(string Value, string Detail)> Choices(Player player) =>
        StashTabBinding.TryCreate(out _) is { } binding ? StashUpgrade.Choices(binding.Tabs(Game.PersonalStashOf(player))) : [];

    private static async Task UpgradeAsync(Player player, IReadOnlyList<string> args, Action<string> log)
    {
        if (StashTabBinding.TryCreate(out string? error) is not { } binding)
        {
            log($"/stash_upgrade: {error}");
            await player.Commands!.Reply($"Stash tabs cannot be upgraded on this server version: {error}.");
            return;
        }
        Waiting.TryRemove(player, out _);
        var stash = Game.PersonalStashOf(player);
        if (StashUpgrade.MayBeQuad(args) && player.StashOpen)
        {
            var before = binding.Tabs(stash);
            var target = StashUpgrade.Parse(args, before);
            var chosen = StashUpgrade.Select(before, target, out string? not);
            if (chosen.Count == 0) { await player.Commands!.Reply(not!); return; }
            if (target.Type == StashUpgrade.Quad)
            {
                Waiting[player] = [.. args];
                await player.Commands!.Reply($"Close the stash and step away from it: {List([.. chosen.Select(i => before[i].Name)])} will become quad then.");
                return;
            }
        }
        await player.Commands!.Reply(await RunAsync(player, binding, args, log));
    }

    private static async Task FinishAsync(Player player, IReadOnlyList<string> args, Action<string> log)
    {
        if (StashTabBinding.TryCreate(out _) is not { } binding) return;
        await Program.Send(player, InstanceChat.ChatLine(await RunAsync(player, binding, args, log)), "0x0017 /stash_upgrade done after the stash closed");
    }

    /// <summary>Upgrades the tabs and shows them to the client; what to tell the player.</summary>
    private static async Task<string> RunAsync(Player player, StashTabBinding binding, IReadOnlyList<string> args, Action<string> log)
    {
        var stash = Game.PersonalStashOf(player);
        var tabs = binding.Upgrade(stash, args, out byte type, out string? why);
        if (tabs.Count == 0) return why!;
        string kind = StashUpgrade.KindName(type);
        log($"/stash_upgrade: {tabs.Count} {kind} tab(s) for {player.Character.Name}");
        if (type == StashUpgrade.Quad) await SendResizedAsync(player, stash, [.. tabs.Select(t => t.Index)]);
        else await Game.SendTabListAgain(player, InstanceStash.Personal);
        return $"{tabs.Count} tab(s) are {kind} now: {List([.. tabs.Select(t => t.Name)])}. If the stash still shows them as before, change area.";
    }

    private static string List(IReadOnlyList<string> names) =>
        string.Join(", ", names.Take(10).Select(n => $"\"{n}\"")) + (names.Count > 10 ? $" and {names.Count - 10} more" : "");

    /// <summary>The tab list with these tabs' pages detached, and their old inventories gone from the client.</summary>
    private static async Task SendResizedAsync(Player player, AccountStash stash, HashSet<int> resized)
    {
        List<int> known = [.. resized.Where(i => Game.UnmarkTabSent(player, stash, i))];
        foreach (int i in known) player.Connection.StashTabsPreloadedOnly.Remove(i);
        var list = stash.Records(null, Game.SnapshotTabsSent(player, stash), Game.ItemsFor(player))
            .Select(t => known.Contains(t.Index) ? t with { Inventory = 0, Loaded = false } : t).ToList();
        await Program.Send(player, InstanceStash.TabList(list, stash.StashKind), $"0x0136 stash tab list after /stash_upgrade ({known.Count} page(s) detached)");
        foreach (int i in known)
            await Program.Send(player, InstanceInventories.RemoveInventory(stash.InventoryOf(i)), $"0x00c1 stash tab {i}: removed, its size changed");
        if (known.Count > 0) await Game.SendTabListAgain(player, InstanceStash.Personal);
    }
}

/// <summary>The private parts of the Gateway's AccountStash that /stash_upgrade and /stash_clear need.</summary>
public sealed class StashTabBinding
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    private readonly FieldInfo _tabs, _lock, _saved, _items, _notesDirty;
    private readonly ConstructorInfo _newTab;
    private readonly MethodInfo _persist;
    private readonly string[] _starterNames;

    private StashTabBinding()
    {
        Type stash = typeof(AccountStash), saved = typeof(AccountStash.SavedTab);
        Type state = Need(stash.GetNestedType("TabState", Any), "TabState");
        _tabs = Need(stash.GetField("_tabs", Any), "_tabs");
        if (_tabs.FieldType != typeof(List<>).MakeGenericType(state)) throw new MissingMemberException("AccountStash._tabs is not a list of TabState");
        _lock = Need(stash.GetField("_lock", Any), "_lock");
        if (_lock.FieldType != typeof(Lock)) throw new MissingMemberException($"AccountStash._lock is a {_lock.FieldType.Name}");
        _saved = Need(state.GetField("Saved", Any), "TabState.Saved");
        if (_saved.FieldType != saved) throw new MissingMemberException($"TabState.Saved is a {_saved.FieldType.Name}");
        _items = Need(state.GetField("Items", Any), "TabState.Items");
        if (_items.FieldType != typeof(List<InventoryItem>)) throw new MissingMemberException($"TabState.Items is a {_items.FieldType.Name}");
        _notesDirty = Need(stash.GetField("_itemNotesDirty", Any), "_itemNotesDirty");
        if (_notesDirty.FieldType != typeof(bool)) throw new MissingMemberException($"AccountStash._itemNotesDirty is a {_notesDirty.FieldType.Name}");
        _newTab = Need(state.GetConstructor(Any, [saved]), "TabState(SavedTab)");
        _persist = Need(stash.GetMethod("Persist", Any, [typeof(int[])]), "Persist(int[])");
        var starters = Need(stash.GetField("StarterTabs", Any)?.GetValue(null) as AccountStash.SavedTab[], "StarterTabs");
        _starterNames = [.. starters.Where(t => t.Type == StashUpgrade.Normal).Select(t => t.Name)];
        var (normal, premium, quad) = (AccountStash.GridOf(StashUpgrade.Normal), AccountStash.GridOf(StashUpgrade.Premium), AccountStash.GridOf(StashUpgrade.Quad));
        if (normal != premium) throw new InvalidOperationException("normal and premium tabs have different sizes here");
        if (quad.Width < normal.Width || quad.Height < normal.Height) throw new InvalidOperationException("quad tabs are smaller than normal ones here");
    }

    public static StashTabBinding? TryCreate(out string? error)
    {
        try
        {
            error = null;
            return new StashTabBinding();
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }

    /// <summary>The tabs of the stash, as the rules see them.</summary>
    public IReadOnlyList<StashUpgrade.Tab> Tabs(AccountStash stash)
    {
        lock ((Lock)_lock.GetValue(stash)!) return Read((IList)_tabs.GetValue(stash)!);
    }

    /// <summary>Changes the type of the asked tabs and saves the stash; the tabs, or none and why.</summary>
    public IReadOnlyList<(int Index, string Name)> Upgrade(AccountStash stash, IReadOnlyList<string> args, out byte type, out string? why)
    {
        List<(int Index, string Name)> changed = [];
        lock ((Lock)_lock.GetValue(stash)!)
        {
            var tabs = (IList)_tabs.GetValue(stash)!;
            var before = Read(tabs);
            var target = StashUpgrade.Parse(args, before);
            type = target.Type;
            foreach (int i in StashUpgrade.Select(before, target, out why))
            {
                var saved = (AccountStash.SavedTab)_saved.GetValue(tabs[i])!;
                _saved.SetValue(tabs[i], saved with { Type = type });
                changed.Add((i, saved.Name));
            }
            if (changed.Count == 0) return changed;
            // As AccountStash.RemoveTab leaves a removed tab: a hidden, empty record at the end of the list.
            foreach (string name in StashUpgrade.NamesToKeep(Read(tabs), _starterNames))
                tabs.Add(_newTab.Invoke([new AccountStash.SavedTab(name, StashUpgrade.Normal, 0, 0, 0, [], Hidden: true)]));
        }
        // Outside the lock, as the stash's own methods: Persist takes the database's lock first. A failed save throws and
        // drops this copy of the stash.
        _persist.Invoke(stash, BindingFlags.DoNotWrapExceptions, null, [Array.Empty<int>()], null);
        return changed;
    }

    /// <summary>Items of one tab, a hidden page included.</summary>
    public sealed record TabItems(int Tab, IReadOnlyList<InventoryItem> Items);

    /// <summary>The tabs of the stash with how much they hold, as /stash_clear's rules see them.</summary>
    public IReadOnlyList<StashClear.Tab> Contents(AccountStash stash)
    {
        lock ((Lock)_lock.GetValue(stash)!) return ReadContents((IList)_tabs.GetValue(stash)!);
    }

    /// <summary>Takes every item out of the asked tabs and their pages and saves the stash; what was taken and the names of
    /// the tabs, or nothing and why.</summary>
    public IReadOnlyList<TabItems> Clear(AccountStash stash, IReadOnlyList<string> args, out IReadOnlyList<string> names, out string? why)
    {
        List<TabItems> taken = [];
        lock ((Lock)_lock.GetValue(stash)!)
        {
            var tabs = (IList)_tabs.GetValue(stash)!;
            var before = ReadContents(tabs);
            var chosen = StashClear.Select(before, StashClear.Parse(args, before), out why);
            names = [.. chosen.Where(i => before[i].Shown).Select(i => before[i].Name)];
            foreach (int i in chosen)
            {
                var items = ItemsOf(tabs, i);
                if (items.Count == 0) continue;
                taken.Add(new(i, [.. items]));
                items.Clear();
            }
            NotesChanged(stash, taken);
        }
        if (taken.Count > 0) Save(stash, taken);
        return taken;
    }

    /// <summary>Puts items <see cref="Clear"/> took back into their places, where those are still free, and saves the
    /// stash; what went back, and what did not.</summary>
    public IReadOnlyList<TabItems> PutBack(AccountStash stash, IReadOnlyList<TabItems> taken, Func<Item, PlayerInventories.Shape?> shapeOf,
        out IReadOnlyList<TabItems> left)
    {
        List<TabItems> back = [], not = [];
        lock ((Lock)_lock.GetValue(stash)!)
        {
            var tabs = (IList)_tabs.GetValue(stash)!;
            foreach (var (tab, items) in taken)
            {
                List<InventoryItem> placed = [], stay = [];
                // A tab removed since is a hidden record: nothing could be reached in it.
                bool there = tab < tabs.Count && SavedOf(tabs, tab) is { } saved && (!saved.Hidden || saved.UniqueCategory != 0 && !SavedOf(tabs, saved.Parent).Hidden);
                foreach (var item in items)
                {
                    // IsFree takes the stash's lock again, which this thread holds.
                    bool free = there && stash.IsFree(tab, item.X, item.Y, item.Item, shapeOf);
                    if (free) ItemsOf(tabs, tab).Add(item);
                    (free ? placed : stay).Add(item);
                }
                if (placed.Count > 0) back.Add(new(tab, placed));
                if (stay.Count > 0) not.Add(new(tab, stay));
            }
            NotesChanged(stash, back);
        }
        if (back.Count > 0) Save(stash, back);
        left = not;
        return back;
    }

    /// <summary>Outside the lock, as <see cref="Upgrade"/> saves.</summary>
    private void Save(AccountStash stash, IReadOnlyList<TabItems> changed) =>
        _persist.Invoke(stash, BindingFlags.DoNotWrapExceptions, null, [changed.Select(t => t.Tab).ToArray()], null);

    /// <summary>The stash saves the items' notes (trade prices) beside the tabs, only when told they changed.</summary>
    private void NotesChanged(AccountStash stash, IReadOnlyList<TabItems> changed)
    {
        if (changed.Any(t => t.Items.Any(i => i.Item.Note is { Length: > 0 }))) _notesDirty.SetValue(stash, true);
    }

    private AccountStash.SavedTab SavedOf(IList tabs, int tab) => (AccountStash.SavedTab)_saved.GetValue(tabs[tab])!;

    private List<InventoryItem> ItemsOf(IList tabs, int tab) => (List<InventoryItem>)_items.GetValue(tabs[tab])!;

    private List<StashClear.Tab> ReadContents(IList tabs) =>
        [.. Enumerable.Range(0, tabs.Count).Select(i => (Saved: SavedOf(tabs, i), ItemsOf(tabs, i).Count))
            .Select(t => new StashClear.Tab(t.Saved.Name, t.Saved.Type, t.Saved is { Hidden: false, UniqueCategory: 0 },
                t.Saved.UniqueCategory != 0 ? t.Saved.Parent : -1, t.Count))];

    private List<StashUpgrade.Tab> Read(IList tabs) =>
        [.. tabs.Cast<object>().Select(t => (AccountStash.SavedTab)_saved.GetValue(t)!)
            .Select(s => new StashUpgrade.Tab(s.Name, s.Type, s is { Hidden: false, UniqueCategory: 0 }))];

    private static T Need<T>(T? found, string name) where T : class =>
        found ?? throw new MissingMemberException($"AccountStash has no {name}");
}
