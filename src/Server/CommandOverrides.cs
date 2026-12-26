#nullable enable
// Chat commands of this mod that take the place of another mod's of the same name (GM Commands' /gem and /stash_add), only
// for a player who has that command. Compiled by LocalExile's ModHost against the live Gateway.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

public sealed class CommandOverrides(string owner) : IDisposable
{
    private readonly Lock _gate = new();
    private readonly List<(string Name, string Usage, Func<Player, string[], Task> Run, string[] Arguments)> _overrides = [];
    private IDisposable? _commands;
    private long _revision = -1;
    private bool _disposed;

    public void Add(string name, string usage, Func<Player, string[], Task> run, params string[] arguments)
    {
        lock (_gate) _overrides.Add((name, usage, run, arguments));
        SubscribeLast();
    }

    /// <summary>
    /// GM Commands adds its commands over whatever is there, and mods run in the order they subscribed, so this has to be the
    /// last subscriber: when another mod has subscribed since (GameEvent.Revision), it subscribes again for the next table.
    /// One subscription for every override: two would each see the other's as a later mod's.
    /// </summary>
    private void SubscribeLast()
    {
        lock (_gate)
        {
            if (_disposed || GameEvents.CommandsBuilding.Revision == _revision) return;
            _commands?.Dispose();
            _commands = GameEvents.CommandsBuilding.Add(owner, Build);
            _revision = GameEvents.CommandsBuilding.Revision;
        }
    }

    private ChatCommands Build(ChatCommands commands, Player player)
    {
        SubscribeLast();
        (string Name, string Usage, Func<Player, string[], Task> Run, string[] Arguments)[] overrides;
        lock (_gate) overrides = [.. _overrides];
        // Only where the player already has the command: the server without GM Commands gives none.
        var had = commands.Usages.Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var o in overrides)
            if (had.Contains(o.Name)) commands = commands.Add(o.Name, o.Usage, args => o.Run(player, args), o.Arguments);
        return commands;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _commands?.Dispose();
        }
    }
}
