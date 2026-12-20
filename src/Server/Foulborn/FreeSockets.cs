namespace DualMod.AllTheCommands.Server.Foulborn;

/// <summary>
/// How many sockets a free-mode item may be given: 6 on any base that can have sockets (its class's capacity,
/// CurrencyEffects.SocketCapacity, is above 0), whatever that capacity is, so gloves or a wand take a 6-link as
/// LocalExile's /sockets does with Game_SOCKET_CAPACITY. A base without any (a belt, a ring) keeps the sockets the game
/// itself gave the made item (Darkness Enthroned's two abyssal ones) and no more, and so does a base with one fixed socket
/// (an Unset Ring, LocalExile's ItemCatalog.BaseType.HasOneSocket, whose capacity is that one socket). Unlike the currency limit it does not
/// depend on the item level, so a Tabula Rasa or a 6-socket item found below level 50 still imports.
/// Editing a held item whose sockets do not change is never refused.
/// </summary>
public static class FreeSockets
{
    /// <summary>The most sockets any item has (SocketLayout.MaximumSockets).</summary>
    public const int Most = 6;

    /// <summary>Null when <paramref name="wanted"/> sockets are allowed, else why not.</summary>
    /// <param name="wantedLayout">The sockets asked for, as an item code writes them ("RGB B").</param>
    /// <param name="capacity">The base's capacity (its class's setting; 0 for a base without sockets).</param>
    /// <param name="madeCount">The sockets the game gave the made item.</param>
    /// <param name="heldLayout">Editing the held item (same base): its sockets; null otherwise.</param>
    /// <param name="oneSocket">The base has one fixed socket (BaseType.HasOneSocket).</param>
    public static string? Check(int wanted, string wantedLayout, int capacity, int madeCount, string? heldLayout, bool oneSocket = false)
    {
        if (heldLayout is not null && string.Equals(heldLayout, wantedLayout, StringComparison.OrdinalIgnoreCase)) return null;
        int max = Math.Min(Most, oneSocket ? Math.Max(capacity, madeCount) : capacity > 0 ? Most : madeCount);
        if (wanted <= max) return null;
        return max == 0 ? $"This item cannot have sockets ({wanted} asked for)."
            : $"This item holds at most {max} sockets ({wanted} asked for).";
    }
}
