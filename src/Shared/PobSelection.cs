using System.Globalization;
using System.Text.RegularExpressions;

namespace DualMod.AllTheCommands.Shared;

/// <summary>
/// Which lines of an item copied from Path of Building are on it. It writes the lines of all the item's variants, marked
/// "{variant:1,3}", under the list of their names ("Variant: Current") and the chosen one ("Selected Variant: 2", up to
/// five more as "Selected Alt Variant: 4"). An item with "{version:1}" or "{group:2}" marks chooses a version and one
/// variant per group instead ("Selected Version: 1", "Selected Variant Group: 2=5"). As its Item.lua (CheckModLineVariant).
/// </summary>
public sealed partial class PobSelection
{
    private readonly List<int> _variants = [];
    private readonly Dictionary<int, int> _groups = [];
    private readonly int _version;
    private readonly bool _listed, _grouped, _repeats;

    public PobSelection(IReadOnlyList<string> lines)
    {
        int variants = 0, versions = 0, variant = 0;
        foreach (string line in lines)
        {
            if (Listed().Match(line) is { Success: true } name)
            {
                if (name.Groups[1].Value.Equals("Version", StringComparison.OrdinalIgnoreCase)) versions++;
                else variants++;
            }
            else if (Selected().Match(line) is { Success: true } one && Id(one.Groups[2].Value) is int chosen)
            {
                switch (one.Groups[1].Value.ToLowerInvariant())
                {
                    case "version": _version = chosen; break;
                    case "variant": variant = chosen; break;
                    default:
                        if (_variants.Count < MostAlternatives) _variants.Add(chosen);
                        break;
                }
            }
            else if (Group().Match(line) is { Success: true } g && Id(g.Groups[1].Value) is int group && Id(g.Groups[2].Value) is int of)
                _groups[group] = of;
            else if (line.Equals("Allow Duplicate Variants: true", StringComparison.OrdinalIgnoreCase)) _repeats = true;
        }
        _listed = variants > 0 || versions > 0 || variant > 0 || _version > 0 || _groups.Count > 0;
        _grouped = versions > 0 || _version > 0 || _groups.Count > 0;
        // Without a choice Path of Building takes the last one, the item as it is now; also for one past the list.
        _variants.Add(variant > 0 && (variants == 0 || variant <= variants) ? variant : variants);
        if (_version == 0) _version = versions;
    }

    /// <summary>How often a line is on the item: more than once when the same variant is chosen again (Mageblood). Marks in
    /// a text that lists no variants say nothing.</summary>
    public int Count(string line)
    {
        if (line.Contains("{disabled}", StringComparison.OrdinalIgnoreCase)) return 0;
        return Chosen(line);
    }

    private bool IsChosen(string line) => Chosen(line) > 0;

    private int Chosen(string line)
    {
        if (!_listed) return 1;
        int[]? variants = Ids(line, "variant");
        if (!_grouped)
            return variants is null ? 1 : Math.Min(_variants.Count(variants.Contains), _repeats ? int.MaxValue : 1);
        if (Ids(line, "version") is { } versions && !versions.Contains(_version)) return 0;
        return (Ids(line, "group") is { } groups
            ? variants is not null && groups.Any(g => _groups.TryGetValue(g, out int of) && variants.Contains(of))
            : variants is null) ? 1 : 0;
    }

    /// <summary>The lines with a sentence written over several made one ("A / B"): Path of Building marks and counts such a
    /// modifier once, with its marks but for the variant's only on the first line. Two effects of one modifier it marks and
    /// counts apart, and they stay apart (<see cref="Wraps"/>).</summary>
    /// <param name="oneModifier">How many of these lines, from the first, only read together as one modifier (1: none).</param>
    public static string[] Join(string[] lines, Func<IReadOnlyList<string>, int> oneModifier)
    {
        var joined = new List<string>();
        for (int i = 0; i < lines.Length;)
        {
            string marks = Marks(lines[i]);
            var run = new List<string> { ModTextLines.Untag(lines[i]) };
            while (run[0].Length > 0 && run.Count < MostLines && i + run.Count < lines.Length && lines[i + run.Count] is var next
                && Marks(next) == marks && Mark().Replace(next, "").Trim() is { Length: > 0 } words && ModTextLines.Untag(words) == words
                && Wraps(run[^1], words))
                run.Add(words);
            int taken = run.Count > 1 ? Math.Clamp(oneModifier(run), 1, run.Count) : 1;
            string line = string.Join(" / ", run.Take(taken).Skip(1).Prepend(lines[i]));
            if (line.Length > ModTextLines.MaxLength) (line, taken) = (lines[i], 1);
            joined.Add(line);
            i += taken;
        }
        return [.. joined];
    }

    /// <summary>A text without the lines of the variants that are not chosen: Path of Building writes those of all, up to
    /// 80 KB of them. The implicits, which it counts, stay as they are.</summary>
    public static string Reduce(string text)
    {
        string[] all = [.. text.Split('\n').Select(l => l.Trim())];
        var selection = new PobSelection(all);
        int head = Array.FindIndex(all, l => l.StartsWith("Implicits:", StringComparison.OrdinalIgnoreCase));
        if (head < 0 || !selection._listed || !int.TryParse(all[head]["Implicits:".Length..], NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out int implicits)) return text;
        long counted = head + (long)implicits * MostLines;
        return string.Join('\n', all.Where((l, i) => i <= counted || !IsMarked(l) || selection.IsChosen(l)));
    }

    /// <summary>Whether a sentence goes on in the next line: that starts small, or the first ends in a word that needs more.</summary>
    private static bool Wraps(string line, string next) => char.IsAsciiLetterLower(next[0]) || Unfinished().IsMatch(line);

    /// <summary>Most alternative variants Path of Building chooses.</summary>
    private const int MostAlternatives = 5;

    /// <summary>Most lines tried as one modifier.</summary>
    private const int MostLines = 8;

    private static string Marks(string line) => string.Concat(Mark().Matches(line).Select(m => m.Value));

    /// <summary>Whether a line is one of some variant, version or group only.</summary>
    public static bool IsMarked(string line) => Mark().IsMatch(line);

    private static int[]? Ids(string line, string kind)
    {
        foreach (Match m in Mark().Matches(line))
            if (m.Groups[1].Value.Equals(kind, StringComparison.OrdinalIgnoreCase))
                return [.. m.Groups[2].Value.Split(',').Select(Id).OfType<int>()];
        return null;
    }

    private static int? Id(string text) => int.TryParse(text, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out int id) ? id : null;

    [GeneratedRegex(@"^(Variant|Version):", RegexOptions.IgnoreCase)]
    private static partial Regex Listed();

    [GeneratedRegex(@"^Selected (Version|Variant|Alt Variant(?: \w+)?):\s*(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex Selected();

    [GeneratedRegex(@"^Selected Variant Group:\s*(\d+)\s*=\s*(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex Group();

    [GeneratedRegex(@"(,| (a|an|the|this|your|their|its|each|per|if|you've|with|for|of|on|to|from|in|at|by|than|while|when|and|or|as|against|between|instead|dealing|apply|increased|reduced|more|less|chance|additional))$", RegexOptions.IgnoreCase)]
    private static partial Regex Unfinished();

    // The marks written on every line of a modifier.
    [GeneratedRegex(@"\{(variant|version|group|modGroup):([^}]*)\}", RegexOptions.IgnoreCase)]
    private static partial Regex Mark();
}
