using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace DualMod.AllTheCommands.Server.Foulborn;

/// <summary>A reading of one modifier line: the stats of the description it matched and a raw value for each (the
/// number the server stores, before the description's handlers), and the line as the client would word it.</summary>
public sealed record ParsedStats(StatDescription Description, IReadOnlyList<string> Stats, IReadOnlyList<int> Values, string Line);

/// <summary>
/// Reads a modifier written the way the game words it ("20% more Critical Strike Chance", "+50 to maximum Life",
/// "Adds 5 to 10 Fire Damage to Attacks") back into stats and values, as Path of Building's custom modifiers do, but
/// from the game's own stat descriptions instead of a hand-written parser: each variant's text is a template, and a line
/// that fits it gives the values. The handlers a variant applies before showing a value (negate, per minute to per
/// second ...) are undone, and every reading is worded again with <see cref="ModWording"/> and kept only when it gives
/// back the same line, so the variant the client would pick is the one used ("10% reduced X" is X at -10).
/// One line can fit several descriptions (a local and a global stat word alike): every reading is returned.
/// </summary>
public sealed class ModTextParser
{
    sealed record Template(StatDescription Description, StatVariant Variant, IReadOnlyList<Slot> Slots);

    /// <summary>One number of a template: a stat's value (Stat >= 0) or a number written in the text (Literal).</summary>
    readonly record struct Slot(int Stat, decimal Literal);

    readonly Dictionary<string, List<Template>> _byKey = new(StringComparer.Ordinal);
    readonly Func<string, StatDescription?> _describe;

    public ModTextParser(IEnumerable<StatDescription> descriptions)
    {
        var first = new Dictionary<string, StatDescription>(StringComparer.Ordinal);
        foreach (var description in descriptions)
        {
            foreach (string stat in description.Stats) first.TryAdd(stat, description);
            foreach (var variant in description.Variants)
            {
                if (TemplateKey(variant.Text, description.Stats.Count) is not var (key, slots)) continue;
                if (!_byKey.TryGetValue(key, out var list)) _byKey[key] = list = [];
                list.Add(new Template(description, variant, slots));
            }
        }
        _describe = stat => first.GetValueOrDefault(stat);
    }

    /// <summary>Every reading of <paramref name="line"/>, in the stat descriptions' order.</summary>
    public IReadOnlyList<ParsedStats> Parse(string line)
    {
        var (key, numbers) = InputKey(line);
        if (!_byKey.TryGetValue(key, out var templates)) return [];
        var readings = new List<ParsedStats>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var template in templates)
        {
            if (Read(template, numbers) is not { } values) continue;
            var stats = template.Description.Stats;
            // The client's own wording of these values must be the line typed (same variant, same rounding).
            IReadOnlyList<string> worded;
            try { worded = ModWording.Lines(stats, values, _describe); }
            catch (Exception) { continue; }
            if (worded.Count == 0 || string.Join(' ', worded.Select(l => InputKey(l).Key)) != key) continue;
            if (!NumbersEqual(worded.SelectMany(l => InputKey(l).Numbers).ToList(), numbers)) continue;
            string identity = string.Join(',', stats) + "=" + string.Join(',', values);
            if (seen.Add(identity)) readings.Add(new ParsedStats(template.Description, stats, values, string.Join(" / ", worded)));
        }
        return readings;
    }

    /// <summary>The raw value of each stat from the numbers typed, or null when a number written in the text differs.</summary>
    static int[]? Read(Template template, IReadOnlyList<decimal> numbers)
    {
        int count = template.Description.Stats.Count;
        var shown = new decimal?[count];
        for (int i = 0; i < template.Slots.Count; i++)
        {
            var slot = template.Slots[i];
            if (slot.Stat < 0)
            {
                if (numbers[i] != slot.Literal) return null;
                continue;
            }
            // "{0} to {0}" uses one value twice: both must agree.
            if (shown[slot.Stat] is { } before && before != numbers[i]) return null;
            shown[slot.Stat] = numbers[i];
        }
        var values = new int[count];
        for (int s = 0; s < count; s++)
        {
            string condition = s < template.Variant.Conditions.Count ? template.Variant.Conditions[s] : "#";
            if (shown[s] is not { } value)
            {
                // A stat the text does not show takes a value its condition allows ("1" exactly, "1|#" at least 1).
                values[s] = Hidden(condition);
                continue;
            }
            if (Math.Abs(value) > int.MaxValue) return null;
            foreach (var (name, stat) in template.Variant.Handlers.Reverse())
                if (stat - 1 == s) value = Undo(name, value);
            if (Math.Abs(value) > int.MaxValue) return null;
            values[s] = (int)Math.Round(value, MidpointRounding.AwayFromZero);
            if (!ModWording.Meets(condition, values[s])) return null;
        }
        return values;
    }

    static int Hidden(string condition)
    {
        condition = condition.Trim();
        if (condition.StartsWith('!')) return int.TryParse(condition[1..], out int not) && not == 1 ? 2 : 1;
        int bar = condition.IndexOf('|');
        if (bar < 0) return int.TryParse(condition, out int exact) ? exact : 1;
        if (int.TryParse(condition[..bar], out int low)) return low;
        if (int.TryParse(condition[(bar + 1)..], out int high)) return high;
        // "#": any value, and a flag is on at 1 (a stat at 0 shows nothing).
        return 1;
    }

    /// <summary>The inverse of a handler <see cref="ModWording"/> applies (rounding ones give the middle of what rounds to
    /// the value shown; the re-wording check rejects a value that does not).</summary>
    static decimal Undo(string name, decimal value) => name switch
    {
        "negate" => -value,
        "negate_and_double" => -value / 2,
        "double" => value / 2,
        "plus_two_hundred" => value - 200,
        "times_twenty" => value / 20,
        "times_one_point_five" => value / 1.5m,
        "30%_of_value" => value / 0.3m,
        "60%_of_value" => value / 0.6m,
        "divide_by_two_0dp" => value * 2,
        "divide_by_three" => value * 3,
        "divide_by_four" => value * 4,
        "divide_by_five" => value * 5,
        "divide_by_six" => value * 6,
        "divide_by_ten_0dp" or "divide_by_ten_1dp" or "divide_by_ten_1dp_if_required" => value * 10,
        "divide_by_twelve" => value * 12,
        "divide_by_fifteen_0dp" => value * 15,
        "divide_by_twenty" => value * 20,
        "divide_by_twenty_then_double_0dp" => value * 10,
        "divide_by_one_hundred" or "divide_by_one_hundred_2dp" or "divide_by_one_hundred_2dp_if_required" => value * 100,
        "divide_by_one_hundred_and_negate" => -value * 100,
        "divide_by_one_thousand" => value * 1000,
        "per_minute_to_per_second" or "per_minute_to_per_second_0dp" or "per_minute_to_per_second_1dp"
            or "per_minute_to_per_second_2dp" or "per_minute_to_per_second_2dp_if_required" => value * 60,
        "permyriad_per_minute_to_%_per_second" => value * 6000,
        "milliseconds_to_seconds" or "milliseconds_to_seconds_2dp" or "milliseconds_to_seconds_2dp_if_required"
            or "milliseconds_to_seconds_0dp" or "milliseconds_to_seconds_1dp" => value * 1000,
        "deciseconds_to_seconds" or "locations_to_metres" => value * 10,
        "old_leech_percent" => value * 5,
        "old_leech_permyriad" => value * 500,
        _ => value,
    };

    static bool NumbersEqual(IReadOnlyList<decimal> a, IReadOnlyList<decimal> b) =>
        a.Count == b.Count && a.Zip(b).All(p => p.First == p.Second);

    // A number as typed or shown: a sign only at the start of a word ("1-2" is 1, "-", 2).
    static readonly Regex Number = new(@"(?<![\w.])[+-]?\d+(?:\.\d+)?|\d+(?:\.\d+)?", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    static readonly Regex Placeholder = new(@"\{(\d*)(?::[^}]*)?\}", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>A line reduced to its words with every number as '#', and the numbers in order (the sign kept, a '+' dropped).</summary>
    public static (string Key, IReadOnlyList<decimal> Numbers) InputKey(string line)
    {
        var numbers = new List<decimal>();
        string replaced = Number.Replace(line, m =>
        {
            numbers.Add(decimal.TryParse(m.Value.TrimStart('+'), NumberStyles.Number | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out decimal n) ? n : decimal.MaxValue);
            return "#";
        });
        return (Normalise(replaced), numbers);
    }

    /// <summary>A variant's text as a key: placeholders and written numbers as '#', with what each one is.</summary>
    static (string Key, IReadOnlyList<Slot> Slots)? TemplateKey(string text, int stats)
    {

        var slots = new List<Slot>();
        var output = new StringBuilder();
        int next = 0, at = 0;
        foreach (Match m in Placeholder.Matches(text))
        {
            AppendLiteral(text[at..m.Index], output, slots);
            int index = m.Groups[1].Value.Length == 0 ? next : int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            if (index < 0 || index >= stats) return null;
            next = index + 1;
            // A '+' written before the value, or a "+d" format, is part of the number typed.
            if (output.Length > 0 && output[^1] == '+') output.Length--;
            output.Append('#');
            slots.Add(new Slot(index, 0));
            at = m.Index + m.Length;
        }
        AppendLiteral(text[at..], output, slots);
        return (Normalise(output.ToString()), slots);
    }

    static void AppendLiteral(string literal, StringBuilder output, List<Slot> slots) =>
        output.Append(Number.Replace(literal, m =>
        {
            slots.Add(new Slot(-1, decimal.Parse(m.Value.TrimStart('+'), NumberStyles.Number | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture)));
            return "#";
        }));

    /// <summary>Lower case, one space between words, no full stop at the end.</summary>
    static string Normalise(string text)
    {
        var builder = new StringBuilder(text.Length);
        bool space = false;
        // A description's line break is written "\n" in stat_descriptions.txt; one typed line stands for them all.
        text = text.Replace("\\n", " ").Replace('\n', ' ');
        foreach (char c in text.Trim().TrimEnd('.'))
        {
            if (char.IsWhiteSpace(c)) { space = builder.Length > 0; continue; }
            if (space) builder.Append(' ');
            space = false;
            builder.Append(char.ToLowerInvariant(c));
        }
        return builder.ToString();
    }
}
