#nullable enable
// /stash_upgrade [premium | quad] [tab name | all]: turn stash tabs of the personal stash into premium or quad ones, items
// kept. Compiled by LocalExile's ModHost against the live Gateway, like AllTheCommandsLocalExileEntry.cs; the rules are StashUpgrade.cs.
//
// The Gateway can add tabs (AccountStash.AddTabs) but not change one's type, so StashTabBinding sets the private record
// under the stash's own lock and saves it with the stash's own Persist, as AccountStash.SetPublic does. The client then
// gets the tab list again (S->C 0x136), as after a change in the tab settings.
//
// A quad tab is bigger, and the client keeps the size and the built page of every tab it has shown. So for quad the stash
// has to be closed, which the Gateway knows only once the character has moved away from it; the client's copy of those tabs is dropped (their pages detached in the list, as the Gateway does
// before a reopen, then S->C 0xc1) and it asks for them again, 24 x 24, when it shows them.

using System;
using System.Collections;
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
    public const string Usage = "/stash_upgrade [premium | quad] [tab name | all] (dev: turn the last opened stash tab, those of a name or all of them into premium tabs, or into quad tabs, away from the stash; items kept, cannot be undone)";

    public static IDisposable Register(string owner, ServerAccess access, Action<string> log) =>
        GameEvents.Command(owner, AllTheCommandsProtocol.StashUpgradeCommand, Usage, (player, args) =>
            access.Refusal(() => Program.Commands(player).Usages.Select(c => c.Name), Handler.StashUpgrade) is { } refusal
                ? player.Commands!.Reply(refusal)
                : UpgradeAsync(player, args, log));

    private static async Task UpgradeAsync(Player player, IReadOnlyList<string> args, Action<string> log)
    {
        if (StashTabBinding.TryCreate(out string? error) is not { } binding)
        {
            log($"/stash_upgrade: {error}");
            await player.Commands!.Reply($"Stash tabs cannot be upgraded on this server version: {error}.");
            return;
        }
        if (StashUpgrade.MayBeQuad(args) && player.StashOpen)
        {
            await player.Commands!.Reply("Close the stash and step away from it, then run the command again. Nothing was changed.");
            return;
        }
        var stash = Game.PersonalStashOf(player);
        var tabs = binding.Upgrade(stash, args, out byte type, out string? why);
        if (tabs.Count == 0) { await player.Commands!.Reply(why!); return; }
        string kind = StashUpgrade.KindName(type);
        log($"/stash_upgrade: {tabs.Count} {kind} tab(s) for {player.Character.Name}");
        if (type == StashUpgrade.Quad) await SendResizedAsync(player, stash, [.. tabs.Select(t => t.Index)]);
        else await Game.SendTabListAgain(player, InstanceStash.Personal);
        string list = string.Join(", ", tabs.Take(10).Select(t => $"\"{t.Name}\"")) + (tabs.Count > 10 ? $" and {tabs.Count - 10} more" : "");
        await player.Commands!.Reply($"{tabs.Count} tab(s) are {kind} now: {list}. If the stash still shows them as before, change area.");
    }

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

/// <summary>The private parts of the Gateway's AccountStash that /stash_upgrade needs.</summary>
public sealed class StashTabBinding
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    private readonly FieldInfo _tabs, _lock, _saved;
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
            foreach (int i in StashUpgrade.Select(before, stash.LastTab, target, out why))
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

    private List<StashUpgrade.Tab> Read(IList tabs) =>
        [.. tabs.Cast<object>().Select(t => (AccountStash.SavedTab)_saved.GetValue(t)!)
            .Select(s => new StashUpgrade.Tab(s.Name, s.Type, s is { Hidden: false, UniqueCategory: 0 }))];

    private static T Need<T>(T? found, string name) where T : class =>
        found ?? throw new MissingMemberException($"AccountStash has no {name}");
}
