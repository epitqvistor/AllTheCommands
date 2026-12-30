#nullable enable
// /stash_clear <kind | tab name | undo>: empty the personal stash's tabs of a kind, or of a name; the tabs stay. Compiled by
// LocalExile's ModHost against the live Gateway; the rules are StashClear.cs.
//
// The items leave in one save (StashTabBinding, StashUpgradeGatewayCommand.cs): AccountStash.Take saves the whole tab for
// each item. The last clear of each stash is kept in memory for undo, until the server or this mod is reloaded.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DualMod.AllTheCommands.Server;
using DualMod.AllTheCommands.Shared;
using GameServer.Core;
using GameServer.Core.Protocol.Instance;

public static class StashClearGatewayCommand
{
    public const string Usage = "/stash_clear <kind | tab name | undo> (dev: remove every item of the stash tabs of a kind, like currency, or of a name; undo puts the last ones back, until the server restarts)";

    /// <summary>What the last clear took, by stash (AccountStash.Key).</summary>
    private static readonly ConcurrentDictionary<string, IReadOnlyList<StashTabBinding.TabItems>> Last = new();

    public static IDisposable Register(string owner, ServerAccess access, Action<string> log) => new Hooks(
        GameEvents.Command(owner, AllTheCommandsProtocol.StashClearCommand, Usage, (player, args) =>
            access.Refusal(() => Program.Commands(player).Usages.Select(c => c.Name), Handler.StashClear) is { } refusal
                ? player.Commands!.Reply(refusal)
                : RunAsync(player, args, log)));

    private sealed class Hooks(IDisposable command) : IDisposable
    {
        public void Dispose()
        {
            command.Dispose();
            Last.Clear();
        }
    }

    /// <summary>The window's pick list of what this player can empty.</summary>
    public static IReadOnlyList<(string Value, string Detail)> Choices(Player player) =>
        StashTabBinding.TryCreate(out _) is { } binding
            ? StashClear.Choices(binding.Contents(Game.PersonalStashOf(player)), Last.TryGetValue(KeyOf(player), out var last) ? last.Sum(t => t.Items.Count) : 0)
            : [];

    private static string KeyOf(Player player) =>
        AccountStash.Key(player.Character.Account ?? Program.CharacterName(player), player.Character.League);

    private static async Task RunAsync(Player player, IReadOnlyList<string> args, Action<string> log)
    {
        if (StashTabBinding.TryCreate(out string? error) is not { } binding)
        {
            log($"/stash_clear: {error}");
            await player.Commands!.Reply($"Stash tabs cannot be emptied on this server version: {error}.");
            return;
        }
        var stash = Game.PersonalStashOf(player);
        string key = KeyOf(player);
        if (StashClear.IsUndo(args)) { await UndoAsync(player, binding, stash, key, log); return; }

        var taken = binding.Clear(stash, args, out var names, out string? why);
        if (taken.Count == 0) { await player.Commands!.Reply(why!); return; }
        Last[key] = taken;
        int count = taken.Sum(t => t.Items.Count);
        log($"/stash_clear: {count} item(s) of {names.Count} tab(s) removed for {player.Character.Name}");
        await ShowAsync(player, stash, taken, gone: true);
        await player.Commands!.Reply($"{StashClear.Count(count, "item")} removed from {string.Join(", ", names.Take(10).Select(n => $"\"{n}\""))}" +
            $"{(names.Count > 10 ? $" and {names.Count - 10} more" : "")}. /stash_clear undo puts them back, until the server restarts.");
    }

    private static async Task UndoAsync(Player player, StashTabBinding binding, AccountStash stash, string key, Action<string> log)
    {
        // Taken out first: two at once must not give the items twice.
        if (!Last.TryRemove(key, out var last)) { await player.Commands!.Reply("There is nothing to put back."); return; }
        var items = Game.ItemsFor(player);
        IReadOnlyList<StashTabBinding.TabItems> back, left;
        try
        {
            back = binding.PutBack(stash, last, i => items.ByHash(i.TypeHash) is { } t ? new(t.Width, t.Height, t.Class, t.MaxStack) : null, out left);
        }
        catch
        {
            Last.TryAdd(key, last);
            throw;
        }
        if (left.Count > 0) Last.TryAdd(key, left);
        int count = back.Sum(t => t.Items.Count), missing = left.Sum(t => t.Items.Count);
        log($"/stash_clear undo: {count} item(s) back, {missing} left for {player.Character.Name}");
        await ShowAsync(player, stash, back, gone: false);
        await player.Commands!.Reply($"{StashClear.Count(count, "item")} put back." +
            (missing > 0 ? $" {StashClear.Count(missing, "item")} had no free place: make room and run /stash_clear undo again." : ""));
    }

    /// <summary>The change to the client, for the tabs it has: it asks for the others when it shows them.</summary>
    private static async Task ShowAsync(Player player, AccountStash stash, IReadOnlyList<StashTabBinding.TabItems> tabs, bool gone)
    {
        foreach (var (tab, items) in tabs)
            if (Game.HasTabSent(player, stash, tab))
                await Game.SendTabChange(player, stash, tab, gone ? [.. items.Select(i => i.Id)] : [], gone ? [] : items,
                    $"0x00bf stash tab {tab}: {items.Count} item(s) {(gone ? "removed" : "put back")} (/stash_clear)");
        await Game.SendTabListAgain(player, InstanceStash.Personal);
    }
}
