#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DualMod.AllTheCommands.Shared;

namespace DualMod.AllTheCommands.Server;

/// <summary>
/// Pure rules of gems above the game's level cap. LocalExile keeps no level on a gem: it counts the thresholds the gem's
/// experience reaches (ItemCatalog.GemType.Level), and -1 is the cap + 1, the corrupted level. A level above that is
/// written as an experience no gem can earn (<see cref="ExperienceOf"/>), and <see cref="Thresholds"/> makes the server
/// count it, while every other gem and the cap itself stay as they are.
/// </summary>
public static class GemLevels
{
    public const int MaxQuality = 100;

    /// <summary>The highest level a gem with this cap can be given: the last its skill has data for
    /// (<see cref="GemExperience.MaxLevel"/> for most), or its corrupted level if that is higher.</summary>
    public static int Highest(int cap, int dataLevel) => Math.Max(Math.Min(GemExperience.MaxLevel, dataLevel), cap + 1);

    /// <summary>The experience a gem of this level is written with, or null for a level up to the cap (the game's own threshold).</summary>
    public static int? ExperienceOf(int level, int cap) => level <= cap ? null : level == cap + 1 ? -1 : GemExperience.Of(level);

    /// <summary>
    /// A gem type's thresholds with the levels above its corrupted one: enumerating them, as GemType.Level does, also gives
    /// the over-cap ones, while Count and the indexer, which are the cap and the experience of a level, stay the game's.
    /// </summary>
    public sealed class Thresholds : IReadOnlyList<int>
    {
        private readonly IReadOnlyList<int> _game;
        private readonly IEnumerable<int> _all;

        public Thresholds(IReadOnlyList<int> game)
        {
            _game = game;
            // The level is how many thresholds are reached, so reaching the first extra one has to count for two levels
            // (the corrupted level has no threshold of its own).
            _all = game.Count == 0 || game.Count + 2 > GemExperience.MaxLevel ? [.. game]
                : (int[])[.. game, GemExperience.Of(game.Count + 2), .. Enumerable.Range(game.Count + 2, GemExperience.MaxLevel - game.Count - 1).Select(GemExperience.Of)];
        }

        public IReadOnlyList<int> Game => _game;
        public int Count => _game.Count;
        public int this[int index] => _game[index];
        public IEnumerator<int> GetEnumerator() => _all.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>What /gem was asked for: the name, then the trailing level and quality; null and why when it cannot be read.</summary>
    public static (string Name, int Level, int Quality)? Parse(IReadOnlyList<string> args, out string? error)
    {
        var words = args.ToList();
        var numbers = new List<int>();
        while (words.Count > 1 && numbers.Count < 2 && int.TryParse(words[^1], out int n))
        {
            numbers.Insert(0, n);
            words.RemoveAt(words.Count - 1);
        }
        error = null;
        if (words.Count == 0) error = "which gem?";
        int level = numbers.Count > 0 ? numbers[0] : 1, quality = numbers.Count > 1 ? numbers[1] : 0;
        if (error is null && quality is < 0 or > MaxQuality) error = $"Quality is 0 to {MaxQuality}";
        return error is null ? (string.Join(' ', words), level, quality) : null;
    }
}
