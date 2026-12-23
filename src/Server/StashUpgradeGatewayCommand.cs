#nullable enable
// /stash_upgrade [tab name | all]: turn normal stash tabs of the personal stash into premium ones, items kept. Compiled
// by LocalExile's ModHost against the live Gateway, like AllTheCommandsLocalExileEntry.cs; the rules are StashUpgrade.cs.
//
// The Gateway can add tabs (AccountStash.AddTabs) but not change one's type, so StashTabBinding sets the private record
// under the stash's own lock and saves it with the stash's own Persist, as AccountStash.SetPublic does. The client then
// gets the tab list again (S->C 0x136), as after a change in the tab settings.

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
    public const string Usage = "/stash_upgrade [tab name | all] (dev: turn the open normal stash tab, those of a name or all of them into premium tabs, items kept; cannot be undone)";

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
        var names = binding.Upgrade(Game.PersonalStashOf(player), StashUpgrade.Parse(args), out string? why);
        if (names.Count == 0) { await player.Commands!.Reply(why!); return; }
        log($"/stash_upgrade: {names.Count} tab(s) for {player.Character.Name}");
        await Game.SendTabListAgain(player, InstanceStash.Personal);
        string list = string.Join(", ", names.Take(10).Select(n => $"\"{n}\"")) + (names.Count > 10 ? $" and {names.Count - 10} more" : "");
        await player.Commands!.Reply($"{names.Count} tab(s) are premium now: {list}. If the stash still shows them as before, change area.");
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
        if (AccountStash.GridOf(StashUpgrade.Normal) != AccountStash.GridOf(StashUpgrade.Premium))
            throw new InvalidOperationException("normal and premium tabs have different sizes here");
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

    /// <summary>Makes the asked normal tabs premium and saves the stash; their names, or none and why.</summary>
    public IReadOnlyList<string> Upgrade(AccountStash stash, StashUpgrade.Target target, out string? why)
    {
        List<string> names = [];
        lock ((Lock)_lock.GetValue(stash)!)
        {
            var tabs = (IList)_tabs.GetValue(stash)!;
            foreach (int i in StashUpgrade.Select(Read(tabs), stash.LastTab, target, out why))
            {
                var saved = (AccountStash.SavedTab)_saved.GetValue(tabs[i])!;
                _saved.SetValue(tabs[i], saved with { Type = StashUpgrade.Premium });
                names.Add(saved.Name);
            }
            if (names.Count == 0) return names;
            // As AccountStash.RemoveTab leaves a removed tab: a hidden, empty record at the end of the list.
            foreach (string name in StashUpgrade.NamesToKeep(Read(tabs), _starterNames))
                tabs.Add(_newTab.Invoke([new AccountStash.SavedTab(name, StashUpgrade.Normal, 0, 0, 0, [], Hidden: true)]));
        }
        // Outside the lock, as the stash's own methods: Persist takes the database's lock first. A failed save throws and
        // drops this copy of the stash.
        _persist.Invoke(stash, BindingFlags.DoNotWrapExceptions, null, [Array.Empty<int>()], null);
        return names;
    }

    private List<StashUpgrade.Tab> Read(IList tabs) =>
        [.. tabs.Cast<object>().Select(t => (AccountStash.SavedTab)_saved.GetValue(t)!)
            .Select(s => new StashUpgrade.Tab(s.Name, s.Type, s is { Hidden: false, UniqueCategory: 0 }))];

    private static T Need<T>(T? found, string name) where T : class =>
        found ?? throw new MissingMemberException($"AccountStash has no {name}");
}
