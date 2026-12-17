namespace DualMod.AllTheCommands.Server;

/// <summary>The rules of /auto_doors that need no Gateway (AutoDoorsGatewayCommand.cs runs them).</summary>
public static class AutoDoors
{
    /// <summary>How near, in grid cells, the character comes before a door opens.</summary>
    public const int Reach = 30;

    /// <summary>Seconds between two looks for doors: short enough that a running character never stops at one.</summary>
    public const double CheckEvery = 0.1;

    /// <summary>The state the command's arguments ask for: none toggles, on or off sets it, anything else is null.</summary>
    public static bool? Wanted(bool current, IReadOnlyList<string> args) => args.Count switch
    {
        0 => !current,
        1 when args[0].Equals("on", StringComparison.OrdinalIgnoreCase) => true,
        1 when args[0].Equals("off", StringComparison.OrdinalIgnoreCase) => false,
        _ => null,
    };

    public static bool InReach((int X, int Y) from, (int X, int Y) door)
    {
        long dx = door.X - from.X, dy = door.Y - from.Y;
        return dx * dx + dy * dy <= (long)Reach * Reach;
    }
}
