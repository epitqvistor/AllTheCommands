using System.Globalization;
using System.Text.RegularExpressions;

namespace DualMod.AllTheCommands.Shared;

/// <summary>
/// An item as text, as the game (Ctrl+C on an item, or its advanced copy) or Path of Building writes it: what it says
/// about itself, not yet matched to the game data (the server does that). Its modifiers are <see cref="ModTextLines"/>.
/// </summary>
/// <param name="Rarity">normal, magic, rare, unique, or gem, currency, "divination card"...</param>
/// <param name="Names">The lines under the rarity: the name and the base, or one line of both.</param>
/// <param name="Quality">0 for a catalyst's: the plain copy has it in the modifiers' values already, the advanced copy
/// says it over each (<see cref="ModTextLines.ScaledBy"/>).</param>
/// <param name="Catalyst">Path of Building's catalyst ("Abrasive 20%"), which it writes the modifiers without; or null.</param>
/// <param name="Sockets">As an item code has them ("RGB B"), or null when the text names none.</param>
/// <param name="Level">A gem's level.</param>
/// <param name="Mods">At most one more than an item code can have.</param>
/// <param name="MapTier">A map's tier, or null.</param>
public sealed partial record CopiedItem(string Rarity, IReadOnlyList<string> Names, int ItemLevel, int Quality, string? Catalyst,
    bool Corrupted, bool Vestigial, IReadOnlyList<string> States, string? Sockets, int Level, IReadOnlyList<string> Mods, string? MapTier = null)
{
    /// <summary>Whether a text is a copied item: it has a "Rarity:" line, with at most an item class before it.</summary>
    public static bool Is(string? text)
    {
        string? first = Lines(text).FirstOrDefault(l => l.Length > 0 && !l.StartsWith("Item Class:", StringComparison.OrdinalIgnoreCase));
        return first is not null && RarityLine().IsMatch(first);
    }

    /// <summary>Reads a copied item; null with why when it is not one.</summary>
    /// <param name="oneModifier">As <see cref="ModTextLines.Of"/> takes it.</param>
    public static CopiedItem? Parse(string? text, out string? error, Func<IReadOnlyList<string>, int>? oneModifier = null)
    {
        error = null;
        string[] lines = [.. Lines(text).Where(l => l.Length > 0)];
        int[] rarities = [.. Enumerable.Range(0, lines.Length).Where(i => RarityLine().IsMatch(lines[i]))];
        if (rarities.Length != 1)
        {
            error = rarities.Length == 0 ? "That is no copied item: it has no \"Rarity:\" line." : $"That is {rarities.Length} copied items: Import takes one at a time.";
            return null;
        }
        string rarity = RarityLine().Match(lines[rarities[0]]).Groups[1].Value.Trim().ToLowerInvariant();
        // Path of Building's word for a foil unique.
        if (rarity == "relic") rarity = "unique";
        int named = rarity is "rare" or "unique" ? 2 : 1;
        // The first line is the name whatever it looks like ("Contract: Bunker").
        var names = lines.Skip(rarities[0] + 1).Take(named).TakeWhile((l, i) => !l.StartsWith("--", StringComparison.Ordinal) && (i == 0 || !ModTextLines.EndsName(l))).ToList();
        if (names.Count == 0)
        {
            error = "The copied item has no name.";
            return null;
        }
        // A Vaal gem has the normal gem's name under its rarity, and its own alone in a later section.
        if (rarity == "gem")
            for (int i = rarities[0] + 2; i < lines.Length; i++)
                if (lines[i].StartsWith("Vaal ", StringComparison.OrdinalIgnoreCase) && lines[i - 1].StartsWith("--", StringComparison.Ordinal)
                    && (i + 1 == lines.Length || lines[i + 1].StartsWith("--", StringComparison.Ordinal)))
                {
                    names = [lines[i]];
                    break;
                }

        string? Value(string property) => lines.FirstOrDefault(l => l.StartsWith(property + ":", StringComparison.OrdinalIgnoreCase))?[(property.Length + 1)..].Trim();
        int Number(string property, int fallback) => Value(property) is { } v && Digits().Match(v) is { Success: true } m
            && int.TryParse(m.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : fallback;
        bool Has(string word) => lines.Contains(word, StringComparer.OrdinalIgnoreCase);

        var states = FoulbornStates.All.Where(s => Has(s) || Has(s + " Item")).ToList();
        string? sockets = Value("Sockets") is { Length: > 0 } s ? string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(g => g.Replace("-", ""))) : null;
        string? catalyst = Value("Catalyst") is { Length: > 0 } c ? $"{c} {Number("CatalystQuality", 20)}%" : null;
        return new CopiedItem(rarity, names, Math.Clamp(Number("Item Level", 84), 1, 100),
            Math.Min(Number("Quality", 0), FoulbornProtocol.MaxFreeQuality), catalyst,
            Has("Corrupted"), Has("Vestigial") || lines.Any(l => l.Contains("{vestigial}", StringComparison.OrdinalIgnoreCase)), states, sockets, Math.Max(1, Number("Level", 1)), ModTextLines.Of(string.Join('\n', lines), oneModifier, FoulbornProtocol.MaxFreeSpecMods + 1),
            Value("Map Tier") is { Length: > 0 } tier ? tier : null);
    }

    private static IEnumerable<string> Lines(string? text) => (text ?? "").Split('\n').Select(l => l.Trim('﻿', ' ', '\t', '\r'));

    [GeneratedRegex(@"^Rarity:\s*(\S.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex RarityLine();

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();
}
