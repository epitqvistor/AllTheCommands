namespace DualMod.AllTheCommands.Server.Foulborn;

/// <summary>
/// Abyssal sockets set by hand (free mode) need a modifier that grants them: the client only lets a character equip an
/// item whose abyssal sockets its local_has_X_abyss_sockets stat accounts for (seen in game: the same wand equips with
/// two ordinary sockets and not with two abyssal ones), and LocalExile itself only makes them from that stat. The
/// Creator adds <see cref="ModId"/> (the unique implicit "Has 1 Abyssal Socket", its value set to what is missing), or
/// raises it when the item already has it.
/// </summary>
public static class AbyssSocketGrant
{
    /// <summary>Mods.dat: local_has_X_abyss_sockets, a unique implicit.</summary>
    public const string ModId = "AbyssJewelSocketImplicit";

    /// <summary>How many abyssal sockets in <paramref name="layout"/> (item-code notation) the item's modifiers, which
    /// grant <paramref name="granted"/>, do not account for.</summary>
    public static int Missing(string? layout, int granted) =>
        Math.Max(0, (layout ?? "").Count(c => c is 'A' or 'a') - granted);
}
