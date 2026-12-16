using System.Text.RegularExpressions;

namespace DualMod.AllTheCommands.Shared;

/// <summary>
/// The modifier lines of a pasted text: plain lines, an item copied in game, or one copied from Path of Building. What is
/// not a modifier (name, rarity, sockets, separators...) is left out, and what Path of Building or the game marks an
/// implicit, enchantment, scourge or fractured line with becomes a tag in front: "{implicit}", "{enchant}", "{scourge}",
/// "{fractured}". The game's advanced copy ("{ Prefix Modifier ... }" over "+90(80-99) to maximum Life") is read too.
/// </summary>
public static partial class ModTextLines
{
    public const string Implicit = "implicit", Enchant = "enchant", Scourge = "scourge", Fractured = "fractured";

    /// <summary>Longest line read.</summary>
    public const int MaxLength = 300;

    public static IReadOnlyList<string> Of(string text)
    {
        var lines = new List<string>();
        int skip = 0, implicits = 0;
        string heading = "";
        bool reminder = false, explicits = false, explicitsOver = false;
        string[] all = [.. (text ?? string.Empty).Split('\n').Select(l => l.Trim())];
        // An item copied in game: its modifiers come after the item level (before it are its properties, a flask's
        // "Recovers 60 Life over 6 Seconds" for one), and what follows its explicits is flavour and help text.
        bool copied = all.Any(l => Rarity().IsMatch(l)) && all.Any(l => l.StartsWith("--", StringComparison.Ordinal));
        bool properties = copied && all.Any(l => ItemLevel().IsMatch(l));
        foreach (string line in all)
        {
            if (line.Length == 0 || line.Length > MaxLength) continue;
            if (properties && ItemLevel().IsMatch(line)) properties = false;
            if (Rarity().Match(line) is { Success: true } rarity)
            {
                // The item's name and base follow (a magic or normal item has its name only).
                skip = rarity.Groups[1].Value.ToLowerInvariant() is "rare" or "unique" ? 2 : 1;
                continue;
            }
            if (line.StartsWith("--", StringComparison.Ordinal))
            {
                skip = 0;
                heading = "";
                reminder = false;
                explicitsOver = explicits;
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
            if (properties || Property().IsMatch(line) || Word().IsMatch(line)) continue;
            if (Heading().IsMatch(line))
            {
                heading = line;
                continue;
            }
            // "(Leeched Life is recovered over time...)", on one line or several.
            if (reminder || Reminder().IsMatch(line))
            {
                reminder = !line.EndsWith(')');
                continue;
            }
            string tag = TagOf(line);
            if (tag.Length == 0) tag = TagOfHeading(heading);
            if (implicits > 0)
            {
                implicits--;
                if (tag.Length == 0) tag = Implicit;
            }
            if (copied && tag.Length == 0)
            {
                if (explicitsOver || Help().IsMatch(line)) continue;
                explicits = true;
            }
            string range = Range().Match(line).Value;
            string fractured = IsFractured(line) || heading.Contains("Fractured ", StringComparison.OrdinalIgnoreCase) ? $"{{{Fractured}}}" : "";
            string wording = Untag(Unscalable().Replace(RolledRange().Replace(line, ""), ""));
            if (wording.Length > 0) lines.Add((tag.Length > 0 ? $"{{{tag}}}" : "") + fractured + range + wording);
        }
        return lines;
    }

    /// <summary>What a line is marked as: implicit, enchant, scourge, or empty.</summary>
    public static string TagOf(string line) => Has(line, Enchant) ? Enchant : Has(line, Scourge) ? Scourge : Has(line, Implicit) ? Implicit : "";

    public static bool IsFractured(string line) => Has(line, Fractured);

    private static string TagOfHeading(string heading) =>
        heading.Contains("Implicit Modifier", StringComparison.OrdinalIgnoreCase) ? Implicit
        : heading.Contains("Enchantment Modifier", StringComparison.OrdinalIgnoreCase) ? Enchant
        : heading.Contains("Scourge Modifier", StringComparison.OrdinalIgnoreCase) ? Scourge : "";

    /// <summary>The line without its marks ("{crafted}", "(implicit)"...).</summary>
    public static string Untag(string line) => Marks().Replace(line, "").Trim();

    private static bool Has(string line, string mark) =>
        line.Contains($"{{{mark}}}", StringComparison.OrdinalIgnoreCase) || line.Contains($"({mark})", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"\{[^}]*\}|\((implicit|enchant|scourge|crafted|fractured|augmented|mutated)\)", RegexOptions.IgnoreCase)]
    private static partial Regex Marks();

    [GeneratedRegex(@"^Rarity:\s*(\w+)", RegexOptions.IgnoreCase)]
    private static partial Regex Rarity();

    [GeneratedRegex(@"^Item Level:", RegexOptions.IgnoreCase)]
    private static partial Regex ItemLevel();

    // The game's advanced copy: "{ Prefix Modifier "Virile" (Tier: 2) — Life }" over the modifier's lines, each value
    // followed by its range, "90(80-99)", and " — Unscalable Value" after some.
    [GeneratedRegex(@"^\{ .*Modifier.*\}$", RegexOptions.IgnoreCase)]
    private static partial Regex Heading();

    [GeneratedRegex(@"(?<=\d)\(-?\d+(\.\d+)?(-{1,2}\d+(\.\d+)?)?\)")]
    private static partial Regex RolledRange();

    [GeneratedRegex(@"\s+[—–-]\s+Unscalable Value$", RegexOptions.IgnoreCase)]
    private static partial Regex Unscalable();

    [GeneratedRegex(@"^\([A-Za-z](?!.*\)\s*\S)")]
    private static partial Regex Reminder();

    [GeneratedRegex(@"^(Right[- ]click |Place into |Travel to |Can be used in |Can only be equipped to |Take this item to |Give this Contract |Shift click to |You must find the sculpture )", RegexOptions.IgnoreCase)]
    private static partial Regex Help();

    [GeneratedRegex(@"^Implicits:\s*(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex Implicits();

    [GeneratedRegex(@"\{range:[0-9.]+\}")]
    private static partial Regex Range();

    [GeneratedRegex(@"^(Item Class|Item Level|Quality( \(.*\))?|Sockets|LevelReq|Prefix|Suffix|Crafted|Unique ID|Variant|Selected .*Variant|Has .*Variant.*|League|Source|Radius|Limited to|Requirements|Requires.*|Level|Str|Dex|Int|Armour|Evasion( Rating)?|Energy Shield|Ward|\w+BasePercentile|Chance to Block|Physical Damage|Elemental Damage|Chaos Damage|Critical Strike Chance|Attacks per Second|Weapon Range|Talisman Tier|Catalyst\w*|Cluster Jewel .*|Stack Size|Note|Memory Strands):", RegexOptions.IgnoreCase)]
    private static partial Regex Property();

    [GeneratedRegex(@"^(Corrupted|Mirrored|Split|Unidentified|Scourged|Unmodifiable|Vestigial|Account-bound|Contraband|Map Drop|Foil Unique.*|Cannot be traded or modified|Fractured Item|Synthesised Item|(Shaper|Elder|Crusader|Redeemer|Hunter|Warlord|Searing Exarch|Eater of Worlds) Item)$", RegexOptions.IgnoreCase)]
    private static partial Regex Word();
}
