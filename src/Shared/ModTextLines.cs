using System.Globalization;
using System.Text.RegularExpressions;

namespace DualMod.AllTheCommands.Shared;

/// <summary>
/// The modifier lines of a pasted text: plain lines, an item copied in game, or one copied from Path of Building. What is
/// not a modifier (name, rarity, sockets, separators...) is left out, and what Path of Building or the game marks an
/// implicit, enchantment, scourge, Crucible or fractured line with becomes a tag in front: "{implicit}", "{enchant}",
/// "{scourge}", "{crucible}", "{fractured}". Of an item with variants (Path of Building writes the lines of every one)
/// only the selected ones' lines are taken, and no "{disabled}" line. The game's advanced copy ("{ Prefix Modifier ... }"
/// over "+90(80-99) to maximum Life") is read too; a line whose heading says that something scales it (a catalyst: "— 20%
/// Increased"), which its numbers are without, gets "{scaled:20}".
/// </summary>
public static partial class ModTextLines
{
    public const string Implicit = "implicit", Enchant = "enchant", Scourge = "scourge", Crucible = "crucible", Fractured = "fractured";

    /// <summary>Longest line read.</summary>
    public const int MaxLength = 300;

    /// <param name="oneModifier">Of a Path of Building item: how many lines, from the first, read only together
    /// (<see cref="PobSelection.Join"/>); null when what modifiers there are is not known. With it, the lines under one
    /// heading of the game's advanced copy are one too ("A / B").</param>
    /// <param name="most">Most lines returned.</param>
    public static IReadOnlyList<string> Of(string text, Func<IReadOnlyList<string>, int>? oneModifier = null, int most = int.MaxValue)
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
        if (oneModifier is not null && !copied) all = PobSelection.Join(all, oneModifier);
        var selection = new PobSelection(all);
        // Path of Building writes the bases of an item's variants, marked like modifiers, over its "Implicits:" count.
        bool head = all.Any(l => Implicits().IsMatch(l));
        string? headed = null;
        for (int i = 0; i < all.Length && lines.Count < most; i++)
        {
            string line = all[i];
            if (line.Length == 0 || line.Length > MaxLength) continue;
            if (properties && ItemLevel().IsMatch(line)) properties = false;
            if (Rarity().Match(line) is { Success: true } rarity)
            {
                // The item's name and base follow (a magic or normal item has its name only).
                skip = rarity.Groups[1].Value.ToLowerInvariant() is "rare" or "unique" or "relic" ? 2 : 1;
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
                head = false;
                continue;
            }
            if (properties || Property().IsMatch(line) || Word().IsMatch(Untag(line))) continue;
            // A map's area level is a section of its own; a map's modifier may read the same.
            if (copied && MonsterLevel().IsMatch(line) && Bar(i - 1) && Bar(i + 1)) continue;
            if (head && PobSelection.IsMarked(line)) continue;
            int times = selection.Count(line);
            if (times == 0)
            {
                // The count has the lines of every variant.
                if (implicits > 0) implicits--;
                continue;
            }
            if (Heading().IsMatch(line))
            {
                heading = line;
                headed = null;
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
                // Path of Building's own enchantments (an anoint) are marked crafted only, among the implicits.
                if (tag.Length == 0) tag = !copied && Has(line, "crafted") ? Enchant : Implicit;
            }
            if (copied && tag.Length == 0)
            {
                if (explicitsOver || Help().IsMatch(line)) continue;
                explicits = true;
            }
            string range = Range().Match(line).Value + (IsRescaled(line) ? CorruptedRange().Match(line).Value : "");
            string fractured = IsFractured(line) || heading.Contains("Fractured ", StringComparison.OrdinalIgnoreCase) ? $"{{{Fractured}}}" : "";
            if (Scaled().Match(heading) is { Success: true } scaled && !Unscalable().IsMatch(line)) range = $"{{scaled:{scaled.Groups[1].Value}}}{range}";
            string wording = Untag(Unscalable().Replace(RolledRange().Replace(line, ""), ""));
            if (wording.Length == 0) continue;
            string marks = (tag.Length > 0 ? $"{{{tag}}}" : "") + fractured + range;
            if (oneModifier is not null && heading.Length > 0 && headed == marks && lines[^1].Length + wording.Length < MaxLength) lines[^1] += " / " + wording;
            else lines.AddRange(Enumerable.Repeat(marks + wording, Math.Min(times, most - lines.Count)));
            headed = marks;
        }
        return lines;

        bool Bar(int at) => at < 0 || at >= all.Length || all[at].StartsWith("--", StringComparison.Ordinal);
    }

    /// <summary>What a line is marked as: implicit, enchant, scourge, crucible, or empty.</summary>
    public static string TagOf(string line) => Has(line, Enchant) ? Enchant : Has(line, Scourge) ? Scourge
        : Has(line, Crucible) ? Crucible : Has(line, Implicit) ? Implicit : "";

    public static bool IsFractured(string line) => Has(line, Fractured);

    /// <summary>Whether Path of Building marks the line as scaled by a corruption, which its numbers are without.</summary>
    public static bool IsRescaled(string line) => CorruptedRange().Match(line) is { Success: true } m
        && double.TryParse(m.Groups[1].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double by) && by != 1;

    /// <summary>By how many percent something on the item (a catalyst) scales the line, which its numbers are without; or null.</summary>
    public static string? ScaledBy(string line) => ScaledMark().Match(line) is { Success: true } m ? m.Groups[1].Value : null;

    private static string TagOfHeading(string heading) =>
        heading.Contains("Implicit Modifier", StringComparison.OrdinalIgnoreCase) ? Implicit
        : heading.Contains("Enchantment Modifier", StringComparison.OrdinalIgnoreCase) || heading.Contains("Enhancement", StringComparison.OrdinalIgnoreCase) ? Enchant
        : heading.Contains("Crucible Passive", StringComparison.OrdinalIgnoreCase) ? Crucible
        : heading.Contains("Scourge Modifier", StringComparison.OrdinalIgnoreCase) ? Scourge : "";

    /// <summary>Whether a line under the rarity ends the item's name: a property, or a state such as "Shaper Item".</summary>
    internal static bool EndsName(string line) => Property().IsMatch(line) || Implicits().IsMatch(line) || Word().IsMatch(line);

    /// <summary>The line without its marks ("{crafted}", "(implicit)"...).</summary>
    public static string Untag(string line) => Marks().Replace(line, "").Trim();

    private static bool Has(string line, string mark) =>
        line.Contains($"{{{mark}}}", StringComparison.OrdinalIgnoreCase) || line.Contains($"({mark})", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"\{[^}]*\}|\((implicit|enchant|scourge|crucible|crafted|fractured|augmented|mutated)\)", RegexOptions.IgnoreCase)]
    private static partial Regex Marks();

    [GeneratedRegex(@"^Rarity:\s*(\w+)", RegexOptions.IgnoreCase)]
    private static partial Regex Rarity();

    [GeneratedRegex(@"^Monster Level:\s*\d+$", RegexOptions.IgnoreCase)]
    private static partial Regex MonsterLevel();

    [GeneratedRegex(@"^Item Level:", RegexOptions.IgnoreCase)]
    private static partial Regex ItemLevel();

    // The game's advanced copy: "{ Prefix Modifier "Virile" (Tier: 2) — Life }" over the modifier's lines, each value
    // followed by its range, "90(80-99)" or "Cadiro(Caspiro-Victario)", and " — Unscalable Value" after some. Crucible
    // passives and enhancements have headings without "Modifier".
    [GeneratedRegex(@"^\{ .*\}$")]
    private static partial Regex Heading();

    [GeneratedRegex(@"(?<=\d)\(-?\d+(\.\d+)?(-{1,2}\d+(\.\d+)?)?\)|(?<=\p{L})\(\p{L}[\p{L}' ]*-\p{L}[\p{L}' ]*\)")]
    private static partial Regex RolledRange();

    [GeneratedRegex(@"\s+[—–-]\s+Unscalable Value$", RegexOptions.IgnoreCase)]
    private static partial Regex Unscalable();

    [GeneratedRegex(@"^\((?:[A-Za-z]|\d+%? of )(?!.*\)\s*\S)")]
    private static partial Regex Reminder();

    [GeneratedRegex(@"^(Right[- ]click |Place into |Travel to |Can be used in |Can only be equipped |Take this item to |Give this Contract |Shift click to |You must find the sculpture )", RegexOptions.IgnoreCase)]
    private static partial Regex Help();

    [GeneratedRegex(@"\s[—–-]\s+(\d+)% Increased\s*\}$", RegexOptions.IgnoreCase)]
    private static partial Regex Scaled();

    [GeneratedRegex(@"\{scaled:(\d+)\}")]
    private static partial Regex ScaledMark();

    [GeneratedRegex(@"^Implicits:\s*(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex Implicits();

    [GeneratedRegex(@"\{range:[0-9.]+\}")]
    private static partial Regex Range();

    [GeneratedRegex(@"\{corruptedRange:([0-9.]+)\}", RegexOptions.IgnoreCase)]
    private static partial Regex CorruptedRange();

    [GeneratedRegex(@"^(Item Class|Item Level|Map Tier|Quality( \(.*\))?|Sockets|LevelReq|Prefix|Suffix|Crafted|Unique ID|Variant|Version|Selected (Version|(Alt )?Variant.*)|Has .*Variant.*|Allow Duplicate Variants|Unreleased|Intangibility|League|Source|Radius|Limited to|Requirements|Requires.*|Level|Str|Dex|Int|Armour|Evasion( Rating)?|Energy Shield|Ward|\w+BasePercentile|Chance to Block|Physical Damage|Elemental Damage|Chaos Damage|Critical Strike Chance|Attacks per Second|Weapon Range|Talisman Tier|Catalyst\w*|Cluster Jewel .*|Stack Size|Note|Memory Strands):", RegexOptions.IgnoreCase)]
    private static partial Regex Property();

    [GeneratedRegex(@"^(Corrupted|Mirrored|Split|Unidentified|Scourged|Unmodifiable|Vestigial|Account-bound|Contraband|Map Drop|Foil Unique.*|Cannot be traded or modified|Fractured Item|Synthesised Item|Requires Class .+|(Shaper|Elder|Crusader|Redeemer|Hunter|Warlord|Searing Exarch|Eater of Worlds) Item)$", RegexOptions.IgnoreCase)]
    private static partial Regex Word();
}
