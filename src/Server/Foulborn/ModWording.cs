using System.Globalization;

namespace DualMod.AllTheCommands.Server.Foulborn;

/// <summary>One stat description variant (StatDescriptions.Variant as plain data).</summary>
/// <param name="Conditions">One per stat: "#" any, "5" exactly, "1|#" at least 1, "#|-1" at most -1, "1|5" 1 to 5, "!0" not 0.</param>
/// <param name="Handlers">(name, 1-based stat index), applied in order before the value is shown.</param>
public sealed record StatVariant(IReadOnlyList<string> Conditions, string Text, IReadOnlyList<(string Name, int Stat)> Handlers);

/// <summary>One stat description (StatDescriptions.Description as plain data): the stats it covers and its variants.</summary>
public sealed record StatDescription(IReadOnlyList<string> Stats, IReadOnlyList<StatVariant> Variants);

/// <summary>
/// Words a modifier the way the client does, from the game's English stat descriptions (Agents/docs/dev/item-crafter.md,
/// "Stat descriptions"; the server itself words nothing). A modifier's lines are the descriptions of its stats, each
/// description used once; a stat no description covers shows nothing. The first variant whose every condition holds is
/// the line; handlers change a value before it is shown. A range is shown as the client's bench shows it: "(min-max)"
/// when the two differ.
/// </summary>
public static class ModWording
{
    /// <summary>The lines of a modifier with one value per stat.</summary>
    public static IReadOnlyList<string> Lines(IReadOnlyList<string> stats, IReadOnlyList<int> values,
        Func<string, StatDescription?> describe) =>
        Word(stats, i => (values.ElementAtOrDefault(i), values.ElementAtOrDefault(i)), describe);

    /// <summary>The lines of a modifier with a range per stat.</summary>
    public static IReadOnlyList<string> RangeLines(IReadOnlyList<(string Stat, int Min, int Max)> stats,
        Func<string, StatDescription?> describe) =>
        Word([.. stats.Select(s => s.Stat)], i => (stats[i].Min, stats[i].Max), describe);

    static IReadOnlyList<string> Word(IReadOnlyList<string> stats, Func<int, (int Min, int Max)> valueAt,
        Func<string, StatDescription?> describe)
    {
        var lines = new List<string>();
        var used = new HashSet<StatDescription>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < stats.Count; i++)
        {
            if (describe(stats[i]) is not { } description || !used.Add(description)) continue;
            // Each stat of the description takes the modifier's value of that stat, 0 when the modifier lacks it.
            var ranges = description.Stats.Select(s =>
            {
                int at = IndexOf(stats, s);
                return at < 0 ? (0, 0) : valueAt(at);
            }).ToList();
            // Hidden when every value is 0 (the client shows nothing for a stat at 0).
            if (ranges.All(r => r.Item1 == 0 && r.Item2 == 0)) continue;
            if (Pick(description, ranges) is not { } variant) continue;
            string text = Format(variant, ranges);
            // The game's text has its line breaks as a backslash and an n.
            foreach (string line in text.Replace("\\n", "\n").Split('\n'))
                if (line.Trim().Length > 0) lines.Add(line.Trim());
        }
        return lines;
    }

    static int IndexOf(IReadOnlyList<string> stats, string stat)
    {
        for (int i = 0; i < stats.Count; i++)
            if (stats[i] == stat) return i;
        return -1;
    }

    /// <summary>The first variant whose every condition holds for the values; for a range, the top value decides, then
    /// the bottom one.</summary>
    static StatVariant? Pick(StatDescription description, IReadOnlyList<(int Min, int Max)> ranges) =>
        description.Variants.FirstOrDefault(v => Holds(v, ranges.Select(r => r.Max).ToList()))
        ?? description.Variants.FirstOrDefault(v => Holds(v, ranges.Select(r => r.Min).ToList()));

    static bool Holds(StatVariant variant, IReadOnlyList<int> values)
    {
        for (int i = 0; i < variant.Conditions.Count && i < values.Count; i++)
            if (!Meets(variant.Conditions[i], values[i])) return false;
        return true;
    }

    /// <summary>"#" any, "5" exactly, "1|#" at least 1, "#|-1" at most -1, "1|5" 1 to 5, "!0" anything but 0.</summary>
    public static bool Meets(string condition, int value)
    {
        condition = condition.Trim();
        if (condition.Length == 0 || condition == "#") return true;
        if (condition.StartsWith('!'))
            return !int.TryParse(condition[1..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int not) || value != not;
        int bar = condition.IndexOf('|');
        if (bar < 0)
            return !int.TryParse(condition, NumberStyles.Integer, CultureInfo.InvariantCulture, out int exact) || value == exact;
        string low = condition[..bar], high = condition[(bar + 1)..];
        if (low != "#" && int.TryParse(low, NumberStyles.Integer, CultureInfo.InvariantCulture, out int min) && value < min) return false;
        if (high != "#" && int.TryParse(high, NumberStyles.Integer, CultureInfo.InvariantCulture, out int max) && value > max) return false;
        return true;
    }

    static string Format(StatVariant variant, IReadOnlyList<(int Min, int Max)> ranges)
    {
        // Each stat's value as shown: handlers first, then (min-max) when the two ends differ.
        var shown = ranges.Select((r, i) =>
        {
            decimal min = Apply(variant, i, r.Min), max = Apply(variant, i, r.Max);
            if (min > max) (min, max) = (max, min);
            return (Min: min, Max: max);
        }).ToList();

        var output = new System.Text.StringBuilder();
        string text = variant.Text;
        int next = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c != '{')
            {
                output.Append(c);
                continue;
            }
            int close = text.IndexOf('}', i);
            if (close < 0) { output.Append(text[i..]); break; }
            string inside = text[(i + 1)..close];
            string indexPart = inside, format = string.Empty;
            int colon = inside.IndexOf(':');
            if (colon >= 0) (indexPart, format) = (inside[..colon], inside[(colon + 1)..]);
            int index = indexPart.Length == 0 ? next : int.TryParse(indexPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : -1;
            next = index + 1;
            if (index < 0 || index >= shown.Count)
            {
                output.Append(text, i, close - i + 1);
            }
            else
            {
                var (min, max) = shown[index];
                bool plus = format.Contains('+');
                // The sign goes outside the range, as the client shows it: "+(40-60)".
                output.Append(min == max ? Number(max, plus)
                    : $"{(plus && min > 0 ? "+" : "")}({Number(min, false)}-{Number(max, false)})");
            }
            i = close;
        }
        return output.ToString();
    }

    static string Number(decimal value, bool plus)
    {
        string text = value.ToString("0.##", CultureInfo.InvariantCulture);
        return plus && value > 0 ? "+" + text : text;
    }

    static decimal Apply(StatVariant variant, int stat, int raw)
    {
        decimal value = raw;
        foreach (var (name, handlerStat) in variant.Handlers)
        {
            if (handlerStat - 1 != stat) continue;
            // The handler names stat_descriptions.txt uses (3.29). Ones that pick a name (passive_hash,
            // display_indexable_*, mod_value_to_item_class ...) leave the number as it is.
            value = name switch
            {
                "negate" => -value,
                "negate_and_double" => -value * 2,
                "double" => value * 2,
                "plus_two_hundred" => value + 200,
                "times_twenty" => value * 20,
                "times_one_point_five" => value * 1.5m,
                "30%_of_value" => value * 0.3m,
                "60%_of_value" => value * 0.6m,
                "divide_by_two_0dp" => Math.Round(value / 2, 0, MidpointRounding.ToZero),
                "divide_by_three" => Math.Round(value / 3, 2),
                "divide_by_four" => value / 4,
                "divide_by_five" => value / 5,
                "divide_by_six" => Math.Round(value / 6, 2),
                "divide_by_ten_0dp" => Math.Round(value / 10, 0),
                "divide_by_ten_1dp" or "divide_by_ten_1dp_if_required" => Math.Round(value / 10, 1),
                "divide_by_twelve" => Math.Round(value / 12, 2),
                "divide_by_fifteen_0dp" => Math.Round(value / 15, 0),
                "divide_by_twenty" => value / 20,
                "divide_by_twenty_then_double_0dp" => Math.Round(value / 20, 0) * 2,
                "divide_by_one_hundred" => value / 100,
                "divide_by_one_hundred_2dp" or "divide_by_one_hundred_2dp_if_required" => Math.Round(value / 100, 2),
                "divide_by_one_hundred_and_negate" => -value / 100,
                "divide_by_one_thousand" => value / 1000,
                // The client shows two decimals ("Regenerate 22.57 Life per second", copied in game).
                "per_minute_to_per_second" => Math.Round(value / 60, 2),
                "per_minute_to_per_second_0dp" => Math.Round(value / 60, 0),
                "per_minute_to_per_second_1dp" => Math.Round(value / 60, 1),
                "per_minute_to_per_second_2dp" or "per_minute_to_per_second_2dp_if_required" => Math.Round(value / 60, 2),
                "permyriad_per_minute_to_%_per_second" => Math.Round(value / 6000, 2),
                "milliseconds_to_seconds" or "milliseconds_to_seconds_2dp" or "milliseconds_to_seconds_2dp_if_required" => Math.Round(value / 1000, 2),
                "milliseconds_to_seconds_0dp" => Math.Round(value / 1000, 0),
                "milliseconds_to_seconds_1dp" => Math.Round(value / 1000, 1),
                "deciseconds_to_seconds" => value / 10,
                "locations_to_metres" => value / 10,
                "old_leech_percent" => value / 5,
                "old_leech_permyriad" => value / 500,
                _ => value,
            };
        }
        return value;
    }
}
