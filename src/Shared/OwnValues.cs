namespace DualMod.AllTheCommands.Shared;

/// <summary>
/// The uniques whose fixed values the roll editor lets a player type: Split Personality, whose every modifier has the one
/// value the game gives it. The server offers these ranges to a player who may make a free-mode item (/item_give).
/// </summary>
public static class OwnValues
{
    /// <summary>The stat that raises the jewel's other values per passive allocated on the way to the class start.</summary>
    public const string PathEffectStat = "local_jewel_+%_effect_per_passive_between_jewel_and_class_start";

    /// <summary>The highest effect per passive. The Gateway multiplies the jewel's stats by it and the length of the path:
    /// with <see cref="MaxStat"/> and a path of 200 passives a stat is about 20 million, well inside its int totals.</summary>
    public const int MaxPathEffect = 1_000;

    /// <summary>The highest value of the other stats.</summary>
    public const int MaxStat = 10_000;

    /// <summary>Whether a unique's explicit values may be typed freely.</summary>
    public static bool Allowed(string unique) => unique.Equals("Split Personality", StringComparison.OrdinalIgnoreCase);

    /// <summary>The range a player may type for a stat of such a unique.</summary>
    public static (int Min, int Max) Range(string stat) => (0, stat == PathEffectStat ? MaxPathEffect : MaxStat);
}
