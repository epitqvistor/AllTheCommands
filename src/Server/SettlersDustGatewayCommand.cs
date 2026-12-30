#nullable enable
// /dust <amount>: Thaumaturgic Dust for Kingsmarch, through the same hook the map's Dust Hourglass uses. The Settlers module
// saves it for the account in the league and tells the client. Compiled by LocalExile's ModHost against the live Gateway.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DualMod.AllTheCommands.Server;
using DualMod.AllTheCommands.Shared;

public static class SettlersDustGatewayCommand
{
    public const string Usage = "/dust <amount> (dev: add Thaumaturgic Dust to Kingsmarch, saved for the league)";

    public static IDisposable Register(string owner, ServerAccess access, Action<string> log) =>
        GameEvents.Command(owner, AllTheCommandsProtocol.DustCommand, Usage, (player, args) =>
            player.Commands!.Reply(access.Refusal(() => Program.Commands(player).Usages.Select(c => c.Name), Handler.Dust) ?? Give(player, args, log)));

    private static string Give(Player player, IReadOnlyList<string> args, Action<string> log)
    {
        if (SettlersDust.Parse(args) is not { } amount) return $"Usage: {Usage}; 1 to {SettlersDust.Max:N0}.";
        // Without the module the hook would store it where nothing reads it.
        if (VillageResourceHooks.Sink is null) return "No dust: the Settlers module is not loaded on this server.";
        VillageResourceHooks.GrantResource(player, VillageResourceKind.MagicDust, amount, "command:/dust");
        log($"/dust: +{amount} for {player.Character.Name}");
        return $"+{amount:N0} Thaumaturgic Dust for Kingsmarch.";
    }
}
