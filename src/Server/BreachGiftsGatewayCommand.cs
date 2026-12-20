#nullable enable
// /wombgifts [kind | all] [count] [level] and /hiveblood [amount | max]: give the Breach league's Wombgifts and Hiveblood.
// Compiled by LocalExile's ModHost against the live Gateway, like AllTheCommandsLocalExileEntry.cs; the argument rules
// are BreachGifts.cs.
//
// Both live in the Breach module, which a mod cannot reference (only the Game module), so BreachBinding reaches its
// public statics by reflection, looked up on each use so a reloaded module is picked up. A Wombgift is made by the
// module's own factory (BreachGenesisTree.CreateWombgift, the one a drop uses) and put in the inventory. Hiveblood goes
// through BreachHiveblood.AwardAsync, which saves it for the account in the league, keeps it under the capacity and
// tells the client.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using DualMod.AllTheCommands.Server;
using DualMod.AllTheCommands.Shared;
using GameServer.Core;
using GameServer.Core.Protocol.Instance;
using GameServer.Modding;

public static class BreachGiftsGatewayCommand
{
    public const string WombgiftsUsage = "/wombgifts [provisioning | lavish | ancient | mysterious | all] [count 1-60] [item level 1-100] (dev: Wombgifts into the inventory; default one of each kind at item level 83)";
    public const string HivebloodUsage = "/hiveblood [amount | max] (dev: add Hiveblood for the Genesis Tree, saved for the league; default fills it to the top)";

    public static IDisposable RegisterWombgifts(string owner, ServerAccess access, Action<string> log) =>
        GameEvents.Command(owner, AllTheCommandsProtocol.WombgiftsCommand, WombgiftsUsage, (player, args) =>
            access.Refusal(() => Program.Commands(player).Usages.Select(c => c.Name), Handler.Wombgifts) is { } refusal
                ? player.Commands!.Reply(refusal)
                : WombgiftsAsync(player, args, log));

    public static IDisposable RegisterHiveblood(string owner, ServerAccess access, Action<string> log) =>
        GameEvents.Command(owner, AllTheCommandsProtocol.HivebloodCommand, HivebloodUsage, (player, args) =>
            access.Refusal(() => Program.Commands(player).Usages.Select(c => c.Name), Handler.Hiveblood) is { } refusal
                ? player.Commands!.Reply(refusal)
                : HivebloodAsync(player, args, log));

    private static async Task WombgiftsAsync(Player player, IReadOnlyList<string> args, Action<string> log)
    {
        if (BreachGifts.ParseWombgifts(args) is not { } order) { await player.Commands!.Reply("Usage: " + WombgiftsUsage); return; }
        if (BreachBinding.TryCreate(out string? error) is not { } breach) { await player.Commands!.Reply($"No Wombgifts: {error}."); return; }

        var inventory = Game.ItemsOf(player);
        var added = new List<InventoryItem>();
        int wanted = order.BaseIds.Count * order.Count, unmade = 0;
        bool full = false;
        foreach (string id in order.BaseIds)
        {
            for (int n = 0; n < order.Count && !full; n++)
            {
                if (breach.CreateWombgift(player, id, order.Level) is not { } item) { unmade++; continue; }
                if (inventory.FreeCell(PlayerInventories.MainInventory, 1, 1, Game.ShapeOf) is not { } cell) { full = true; break; }
                added.Add(inventory.Put(PlayerInventories.MainInventory, new InventoryItem(inventory.NewItemId(), cell.X, cell.Y, item)));
            }
        }
        if (added.Count > 0)
            await Program.Send(player, InstanceItems.InventoryChange(PlayerInventories.InventoryId(PlayerInventories.MainInventory),
                inventory.NextRevision(PlayerInventories.MainInventory), [], added), $"0x00bf inventory 1: /wombgifts × {added.Count}");
        log($"/wombgifts: {added.Count} of {wanted} at item level {order.Level} for {player.Character.Name}");

        string reply = $"{added.Count} Wombgift(s) of item level {order.Level} are in your inventory.";
        if (full) reply += $" No room for the other {wanted - added.Count - unmade}.";
        if (unmade > 0) reply += $" {unmade} could not be made.";
        await player.Commands!.Reply(reply);
    }

    private static async Task HivebloodAsync(Player player, IReadOnlyList<string> args, Action<string> log)
    {
        if (BreachGifts.ParseHiveblood(args) is not { } asked) { await player.Commands!.Reply("Usage: " + HivebloodUsage); return; }
        if (BreachBinding.TryCreate(out string? error) is not { } breach) { await player.Commands!.Reply($"No Hiveblood: {error}."); return; }

        int capacity = breach.Capacity(player);
        int award = BreachGifts.ToAward(asked, breach.Balance(player), capacity);
        int gained = award > 0 ? await breach.AwardAsync(player, award, "/hiveblood") : 0;
        int now = breach.Balance(player);
        log($"/hiveblood: +{gained} for {player.Character.Name} ({now}/{capacity})");
        await player.Commands!.Reply(gained > 0
            ? $"+{gained:N0} Hiveblood: you have {now:N0} of {capacity:N0}."
            : $"Hiveblood is already full: {now:N0} of {capacity:N0}.");
    }
}

/// <summary>The public statics of the Breach module that /wombgifts and /hiveblood need.</summary>
public sealed class BreachBinding
{
    public const string TreeType = "GameServer.Modules.Breach.BreachGenesisTree";
    public const string HivebloodType = "GameServer.Modules.Breach.BreachHiveblood";

    private const BindingFlags Statics = BindingFlags.Public | BindingFlags.Static;

    private readonly MethodInfo _create, _award, _balance, _capacity;

    private BreachBinding(Assembly breach)
    {
        Type tree = Need(breach.GetType(TreeType), "BreachGenesisTree");
        Type hiveblood = Need(breach.GetType(HivebloodType), "BreachHiveblood");
        _create = Method(tree, "CreateWombgift", typeof(Item), typeof(Player), typeof(string), typeof(int), typeof(Random));
        _award = Method(hiveblood, "AwardAsync", typeof(Task<int>), typeof(Player), typeof(int), typeof(string));
        _balance = Method(hiveblood, "Balance", typeof(int), typeof(Player));
        _capacity = Method(hiveblood, "Capacity", typeof(int), typeof(Player));
    }

    /// <summary>The newest loaded Breach module; null, and what is missing, when there is none or it works another way.</summary>
    public static BreachBinding? TryCreate(out string? error) =>
        AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(a => a.GetType(HivebloodType) is not null) is { } breach
            ? TryCreate(breach, out error)
            : Fail("the Breach module is not loaded", out error);

    public static BreachBinding? TryCreate(Assembly breach, out string? error)
    {
        try
        {
            error = null;
            return new BreachBinding(breach);
        }
        catch (Exception ex)
        {
            return Fail(ex.Message, out error);
        }
    }

    public Item? CreateWombgift(Player player, string baseId, int level) =>
        (Item?)_create.Invoke(null, [player, baseId, level, Random.Shared]);

    public Task<int> AwardAsync(Player player, int amount, string reason) => (Task<int>)_award.Invoke(null, [player, amount, reason])!;

    public int Balance(Player player) => (int)_balance.Invoke(null, [player])!;

    public int Capacity(Player player) => (int)_capacity.Invoke(null, [player])!;

    private static MethodInfo Method(Type type, string name, Type returns, params Type[] parameters)
    {
        var method = Need(type.GetMethod(name, Statics, parameters), $"{type.Name}.{name}({string.Join(", ", parameters.Select(p => p.Name))})");
        return method.ReturnType == returns ? method : throw new MissingMemberException($"{type.Name}.{name} returns {method.ReturnType.Name}");
    }

    private static BreachBinding? Fail(string why, out string? error)
    {
        error = why;
        return null;
    }

    private static T Need<T>(T? found, string name) where T : class =>
        found ?? throw new MissingMemberException($"the Breach module has no {name}");
}
