using System.Text.RegularExpressions;

namespace DualMod.AllTheCommands.Shared;

/// <summary>
/// The modifier lines of a pasted text: plain lines, an item copied in game, or one copied from Path of Building. What is
/// not a modifier (name, rarity, sockets, separators...) is left out, and what Path of Building or the game marks an
/// implicit, enchantment or scourge line with becomes a tag in front: "{implicit}", "{enchant}", "{scourge}",
/// "{crucible}" (Path of Building's own mark for it).
/// </summary>
public static partial class ModTextLines
{
    public const string Implicit = "implicit", Enchant = "enchant", Scourge = "scourge", Crucible = "crucible";

    /// <summary>Longest line read.</summary>
    public const int MaxLength = 300;

    public static IReadOnlyList<string> Of(string text)
    {
        var lines = new List<string>();
        int skip = 0, implicits = 0;
        foreach (string raw in (text ?? string.Empty).Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.Length > MaxLength) continue;
            if (Rarity().Match(line) is { Success: true } rarity)
            {
                // The item's name and base follow (a magic or normal item has its name only).
                skip = rarity.Groups[1].Value.ToLowerInvariant() is "rare" or "unique" ? 2 : 1;
                continue;
            }
            if (line.StartsWith("--", StringComparison.Ordinal))
            {
                skip = 0;
                continue;
            }
            if (skip > 0)
            {
                skip--;
                continue;
            }
            if (Implicits().Match(line) is { Success: true } count)
            {
                implicits = int.TryParse(count.Groups[1].Value, out int n) ? n : 0;
                continue;
            }
            if (Property().IsMatch(line) || Word().IsMatch(line)) continue;
            string tag = TagOf(line);
            if (implicits > 0)
            {
                implicits--;
                if (tag.Length == 0) tag = Implicit;
            }
            string range = Range().Match(line).Value;
            lines.Add((tag.Length > 0 ? $"{{{tag}}}" : "") + range + Untag(line));
        }
        return lines;
    }

    /// <summary>What a line is marked as: implicit, enchant, scourge, crucible, or empty.</summary>
    public static string TagOf(string line) => Has(line, Enchant) ? Enchant : Has(line, Scourge) ? Scourge
        : Has(line, Crucible) ? Crucible : Has(line, Implicit) ? Implicit : "";

    /// <summary>The line without its marks ("{crafted}", "(implicit)"...).</summary>
    public static string Untag(string line) => Marks().Replace(line, "").Trim();

    private static bool Has(string line, string mark) =>
        line.Contains($"{{{mark}}}", StringComparison.OrdinalIgnoreCase) || line.Contains($"({mark})", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"\{[^}]*\}|\((implicit|enchant|scourge|crucible|crafted|fractured|augmented|mutated)\)", RegexOptions.IgnoreCase)]
    private static partial Regex Marks();

    [GeneratedRegex(@"^Rarity:\s*(\w+)", RegexOptions.IgnoreCase)]
    private static partial Regex Rarity();

    [GeneratedRegex(@"^Implicits:\s*(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex Implicits();

    [GeneratedRegex(@"\{range:[0-9.]+\}")]
    private static partial Regex Range();

    [GeneratedRegex(@"^(Item Class|Item Level|Quality( \(.*\))?|Sockets|LevelReq|Prefix|Suffix|Crafted|Unique ID|Variant|Selected .*Variant|Has .*Variant.*|League|Source|Radius|Limited to|Requirements|Requires.*|Level|Str|Dex|Int|Armour|Evasion( Rating)?|Energy Shield|Ward|\w+BasePercentile|Chance to Block|Physical Damage|Elemental Damage|Chaos Damage|Critical Strike Chance|Attacks per Second|Weapon Range|Talisman Tier|Catalyst\w*|Cluster Jewel .*|Stack Size|Note):", RegexOptions.IgnoreCase)]
    private static partial Regex Property();

    [GeneratedRegex(@"^(Corrupted|Mirrored|Split|Unidentified|Fractured Item|Synthesised Item|(Shaper|Elder|Crusader|Redeemer|Hunter|Warlord|Searing Exarch|Eater of Worlds) Item)$", RegexOptions.IgnoreCase)]
    private static partial Regex Word();
}
