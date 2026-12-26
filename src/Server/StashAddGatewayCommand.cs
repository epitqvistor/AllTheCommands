#nullable enable
// /stash_add <kind> [count]: GM Commands' command, which adds normal, premium and quad tabs, with the special tabs too.
// Compiled by LocalExile's ModHost against the live Gateway; the rules are StashAdd.cs.
//
// Map, Unique and Breach tabs keep their items on hidden pages. The Gateway makes those when it reads a stash, so they are
// made here right after the tab is added. The client then gets the tab list again (S->C 0x136).

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DualMod.AllTheCommands.Server;
using GameServer.Core.Protocol.Instance;

public static class StashAddGatewayCommand
{
    public const string Name = "stash_add";

    public static readonly string Usage = $"/stash_add <{string.Join('|', StashAdd.Kinds.Select(k => k.Token))}> [count] (dev: add 1-{StashAdd.MaxCount} stash tabs of a kind, at most {Cap} tabs in all)";

    /// <summary>The most tabs in all, as GM Commands has it (Game_STASH_TAB_CAP, else 40).</summary>
    private static int Cap => int.TryParse(Environment.GetEnvironmentVariable("Game_STASH_TAB_CAP"), out int cap) && cap > 0 ? cap : 40;

    public static void Register(CommandOverrides overrides, Action<string> log) =>
        overrides.Add(Name, Usage, (player, args) => AddAsync(player, args, log));

    private static async Task AddAsync(Player player, string[] args, Action<string> log)
    {
        if (StashAdd.Parse(args, out string? error) is not var (kind, count)) { await player.Commands!.Reply(error!); return; }
        string key = AccountStash.Key(player.Character.Account ?? Program.CharacterName(player), player.Character.League);
        var names = Add(Game.PersonalStashOf(player), key, kind, count, Cap, out string? why);
        if (names.Count == 0) { await player.Commands!.Reply(why!); return; }
        log($"/stash_add: {names.Count} {kind.Token} tab(s) for {player.Character.Name}");
        await Game.SendTabListAgain(player, InstanceStash.Personal);
        await player.Commands!.Reply($"Added {string.Join(", ", names.Select(n => $"\"{n}\""))}. If the stash does not show them, change area.");
    }

    /// <summary>Adds the tabs with the pages they need and saves them; their names, or none and why.</summary>
    /// <param name="key">What the stash is loaded by (AccountStash.For).</param>
    public static IReadOnlyList<string> Add(AccountStash stash, string key, StashAdd.Kind kind, int count, int cap, out string? why)
    {
        bool hasMap = Enumerable.Range(0, stash.Count).Any(i => stash.IsShownTab(i) && stash.TabType(i) == StashAdd.Map);
        why = StashAdd.Refusal(kind, count, stash.VisibleCount, cap, hasMap);
        if (why is not null) return [];
        List<string> names = [.. stash.AddTabs(kind.Type, count, kind.Name, kind.R, kind.G, kind.B).Select(stash.NameOf)];
        switch (kind.Type)
        {
            case StashAdd.Map: stash.EnsureMapChildren(); break;
            case StashAdd.Breach: stash.EnsureBreachChildren(); break;
            // The Gateway makes these only as it reads the stash: the saved one is read again at the next use.
            case StashAdd.Unique: AccountStash.Forget(key); break;
        }
        return names;
    }
}
