namespace DualMod.AllTheCommands.Shared;

/// <summary>
/// How a gem more than one level above its cap is written. A gem item carries only its experience: the client and the server
/// both work the level out from it, and -1 is the cap + 1. A higher level is an experience no gem can earn, which the server
/// half (GemLevels) and the client half (GemLevelHooks) read back as that level; without them it is a gem at its cap.
/// </summary>
public static class GemExperience
{
    /// <summary>The highest level: the skills' own tables (GrantedEffectsPerLevel) end here.</summary>
    public const int MaxLevel = 40;

    /// <summary>Above the highest threshold of the game (2,086,927,923, Awakened Empower's level 4) and 57 million below
    /// int.MaxValue, so experience the client adds to a worn gem by itself cannot overflow into -1.</summary>
    private const int Base = 2_090_000_000;

    public static int Of(int level) => Base + level;

    /// <summary>The level an experience stands for, or null for a gem's ordinary experience.</summary>
    public static int? LevelOf(int experience) => experience is > Base and <= Base + MaxLevel ? experience - Base : null;
}
