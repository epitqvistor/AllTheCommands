using System.Globalization;
using System.Text.RegularExpressions;

namespace DualMod.AllTheCommands.Shared;

/// <summary>
/// Which lines of an item copied from Path of Building are on it. It writes the lines of all the item's variants, marked
/// "{variant:1,3}", under the list of their names ("Variant: Current") and the chosen one ("Selected Variant: 2", up to
/// five more as "Selected Alt Variant: 4"). An item with "{version:1}" or "{group:2}" marks chooses a version and one
/// variant per group instead ("Selected Version: 1", "Selected Variant Group: 2=5"). As its Item.lua (CheckModLineVariant).
/// </summary>
internal sealed partial class PobSelection
{
    private readonly HashSet<int> _variants = [];
    private readonly Dictionary<int, int> _groups = [];
    private readonly int _version;
    private readonly bool _listed, _grouped;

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
                    default: _variants.Add(chosen); break;
                }
            }
            else if (Group().Match(line) is { Success: true } g && Id(g.Groups[1].Value) is int group && Id(g.Groups[2].Value) is int of)
                _groups[group] = of;
        }
        _listed = variants > 0 || versions > 0 || variant > 0 || _version > 0 || _groups.Count > 0;
        _grouped = versions > 0 || _version > 0 || _groups.Count > 0;
        // Without a choice Path of Building takes the last one, the item as it is now; also for one past the list.
        _variants.Add(variant > 0 && (variants == 0 || variant <= variants) ? variant : variants);
        if (_version == 0) _version = versions;
    }

    /// <summary>Whether a line is on the item. Marks in a text that lists no variants say nothing.</summary>
    public bool Takes(string line)
    {
        if (line.Contains("{disabled}", StringComparison.OrdinalIgnoreCase)) return false;
        if (!_listed) return true;
        int[]? variants = Ids(line, "variant");
        if (!_grouped) return variants is null || variants.Any(_variants.Contains);
        if (Ids(line, "version") is { } versions && !versions.Contains(_version)) return false;
        return Ids(line, "group") is { } groups
            ? variants is not null && groups.Any(g => _groups.TryGetValue(g, out int chosen) && variants.Contains(chosen))
            : variants is null;
    }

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

    [GeneratedRegex(@"\{(variant|version|group):([\d,\s]*)\}", RegexOptions.IgnoreCase)]
    private static partial Regex Mark();
}
