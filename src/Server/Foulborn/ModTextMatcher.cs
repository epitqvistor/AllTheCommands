using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using DualMod.AllTheCommands.Shared;

namespace DualMod.AllTheCommands.Server.Foulborn;

/// <summary>
/// Reads modifiers typed or pasted as the item words them ("+90 to maximum Life"), as Path of Building does. The text
/// with its numbers taken out is the modifier's template; the numbers are then turned back into stat values by wording
/// the modifier at two far values and interpolating (every stat description handler is linear), and the result is worded
/// again and must read the same.
/// </summary>
public static partial class ModTextMatcher
{
    /// <summary>Most modifiers offered for one line, and most suggestions for one that is not understood.</summary>
    private const int MaxCandidates = 3, MaxSuggestions = 3;

    /// <summary>Most lines of one request that suggestions are looked for (each is compared with every modifier).</summary>
    private const int MaxSuggested = 10;

    /// <summary>Most modifiers worded to check one line in free mode's stat fallback (each is worded once).</summary>
    private const int MaxCarriersTried = 50;

    // Far from 0, so plurals and "always" variants of a wording are past, yet within what free mode allows.
    private const int Probe = 60_000;

    /// <summary>A text split into its template (numbers as "#", lower case) and its numbers.</summary>
    public sealed record Parsed(string Template, double[] Numbers)
    {
        public bool Same(Parsed other) => Template == other.Template && Numbers.Length == other.Numbers.Length
            && Numbers.Zip(other.Numbers).All(p => Math.Abs(p.First - p.Second) < 0.0051);
    }

    /// <summary>A group of modifiers searched by their wording.</summary>
    public sealed class Index
    {
        private readonly Dictionary<string, List<FbModInfo>> _whole = new(StringComparer.Ordinal);
        private readonly Dictionary<string, FbModInfo> _part = new(StringComparer.Ordinal);
        private readonly Dictionary<string, List<string>> _wordsOf = new(StringComparer.Ordinal);
        private readonly HashSet<string> _vocabulary = new(StringComparer.Ordinal);

        /// <param name="scaling">Take the modifiers with a stat free mode refuses too (Crucible ones keep their values).</param>
        public Index(IEnumerable<FbModInfo> mods, Func<FbModInfo, IReadOnlyList<int>, IReadOnlyList<string>> word, bool scaling = false)
        {
            foreach (var mod in mods)
            {
                if (mod.Lines.Count == 0 || (!scaling && mod.Stats.Any(s => FoulbornProtocol.IsScalingStat(s.Stat)))) continue;
                var templates = mod.Lines.Select(l => Parse(l).Template).ToList();
                string whole = string.Join('\n', templates);
                if (!_whole.TryGetValue(whole, out var list))
                {
                    _whole[whole] = list = [];
                    _wordsOf[whole] = [.. Words(whole)];
                    _vocabulary.UnionWith(_wordsOf[whole]);
                }
                list.Add(mod);
                if (templates.Count > 1) foreach (string t in templates) _part.TryAdd(t, mod);
                MaxLines = Math.Max(MaxLines, templates.Count);
                // One of something is worded without its number ("an additional Arrow"): more of it is found too.
                if (!mod.Stats.Any(s => s is { Min: 1, Max: 1 })) continue;
                var several = word(mod, [.. mod.Stats.Select(s => s is { Min: 1, Max: 1 } ? 2 : s.Max)]).Select(l => Parse(l).Template).ToList();
                string more = string.Join('\n', several);
                if (more.Length == 0 || more == whole) continue;
                if (!_whole.TryGetValue(more, out var others)) _whole[more] = others = [];
                others.Add(mod);
            }
        }

        public int MaxLines { get; private set; } = 1;

        public IReadOnlyList<FbModInfo> Find(string template) => _whole.TryGetValue(template, out var list) ? list : [];

        /// <summary>These lines' places in the order a modifier of exactly them has them, or null when none does.</summary>
        public int[]? Order(IReadOnlyList<string> templates)
        {
            foreach (string whole in _whole.Keys)
            {
                string[] wanted = whole.Split('\n');
                if (wanted.Length != templates.Count) continue;
                var left = Enumerable.Range(0, templates.Count).ToList();
                int[] order = [.. wanted.Select(w => left.FindIndex(i => templates[i] == w) is >= 0 and var at ? Take(at) : -1)];
                if (!order.Contains(-1)) return order;

                int Take(int at)
                {
                    int taken = left[at];
                    left.RemoveAt(at);
                    return taken;
                }
            }
            return null;
        }

        /// <summary>A modifier of several lines, this being one of them.</summary>
        public FbModInfo? Part(string template) => _part.GetValueOrDefault(template);

        /// <summary>The wordings closest to a text: those sharing most of its words, misspelt ones included.</summary>
        public IReadOnlyList<string> Suggest(string template)
        {
            var asked = Words(template).ToList();
            if (asked.Count == 0) return [];
            var likeness = asked.Select(a => _vocabulary.Select(v => (Word: v, Score: Likeness(a, v))).Where(x => x.Score > 0)
                .ToDictionary(x => x.Word, x => x.Score, StringComparer.Ordinal)).ToList();
            return [.. _wordsOf
                .Where(kv => kv.Value.Count > 0)
                .Select(kv => (kv.Key, Score: likeness.Sum(l => kv.Value.Max(w => l.GetValueOrDefault(w))) * 2 / (asked.Count + kv.Value.Count)))
                .Where(x => x.Score >= 0.45)
                .OrderByDescending(x => x.Score).ThenBy(x => x.Key.Length).ThenBy(x => x.Key, StringComparer.Ordinal)
                .Take(MaxSuggestions)
                .Select(x => string.Join(" / ", _whole[x.Key][0].Lines))];
        }

        private static IEnumerable<string> Words(string template) =>
            template.Split([' ', '\n', '#', '%', ',', '.', '+', '(', ')', ':'], StringSplitOptions.RemoveEmptyEntries).Distinct();
    }

    /// <summary>Everything one request is read against.</summary>
    /// <param name="Groups">The item's own pools, most wanted first; the pools of one group are equal.</param>
    /// <param name="Word">A modifier's lines at given values.</param>
    /// <param name="Carriers">Free mode, a line no modifier words alone: the modifiers that have its stats
    /// (<see cref="StatCarriers"/>), or null.</param>
    /// <param name="Own">Free mode: the modifiers the item came with, taken before any other that reads alike, also past
    /// their ranges; or null.</param>
    /// <param name="Crucible">Every Crucible modifier, and the ids of those the item can have by the rules.</param>
    public sealed record Scope(IReadOnlyList<IReadOnlyList<(string Pool, IReadOnlyList<FbModInfo> Mods)>> Groups,
        IReadOnlyList<FbModInfo> AnyMods, Func<FbModInfo, IReadOnlyList<int>, IReadOnlyList<string>> Word, bool Free,
        StatCarriers? Carriers = null, IReadOnlyList<FbModInfo>? Own = null,
        Func<(IReadOnlyList<FbModInfo> All, IReadOnlySet<string> Fitting)>? Crucible = null);

    // The all-modifiers list is made once per league, so its index is too.
    private static readonly ConditionalWeakTable<IReadOnlyList<FbModInfo>, Index> AnyIndexes = new(), CrucibleIndexes = new();

    /// <summary>How many of these lines, from the first, are one modifier that not all of them are alone (1: none).</summary>
    public static int OneModifier(IReadOnlyList<string> lines, IReadOnlyList<FbModInfo> mods, Func<FbModInfo, IReadOnlyList<int>, IReadOnlyList<string>> word)
    {
        var index = AnyIndexes.GetValue(mods, l => new Index(l, word));
        var templates = lines.Take(index.MaxLines).Select(l => Parse(l).Template).ToList();
        for (int n = templates.Count; n > 1; n--)
            if (index.Find(string.Join('\n', templates.Take(n))).Count > 0 && templates.Take(n).Any(t => index.Find(t).Count == 0)) return n;
        return 1;
    }

    public static IReadOnlyList<FbTextMod> Match(IReadOnlyList<string> lines, Scope scope)
    {
        var any = AnyIndexes.GetValue(scope.AnyMods, l => new Index(l, scope.Word));
        var groups = scope.Groups.Select(g => g.Select(p => (p.Pool, Index: new Index(p.Mods, scope.Word))).ToList()).ToList();
        var first = new Index(scope.Own ?? [], scope.Word);
        var own = new Index(scope.Groups.SelectMany(g => g).SelectMany(p => p.Mods).Concat(scope.Own ?? []), scope.Word);
        var search = scope.Free ? any : own;
        var (nodes, fitting) = scope.Crucible is { } readNodes && lines.Any(l => ModTextLines.TagOf(l) == ModTextLines.Crucible) ? readNodes() : ([], new HashSet<string>());
        var crucible = nodes.Count > 0 ? CrucibleIndexes.GetValue(nodes, l => new Index(l, scope.Word, scaling: true)) : null;
        Func<string, bool> known = t => crucible?.Find(t).Count > 0 || own.Find(t).Count > 0 || any.Find(t).Count > 0;
        var parsed = new List<(string Text, string Tag, Parsed Read)>();
        foreach (string l in lines)
        {
            string tag = ModTextLines.TagOf(l), text = ModTextLines.Untag(l);
            double roll = RangeOf(l);
            // The lines of one modifier may be typed as one, the way the lists show them.
            string[] parts = text.Split(" / ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            var read = parts.Select(p => (Text: p, Tag: tag, Read: ParseRolled(p, roll))).ToList();
            if (read.Count > 1 && known(Join(read).Read.Template)) parsed.Add(Join(read));
            else parsed.AddRange(read);
        }

        int suggested = 0;
        var results = new List<FbTextMod>();
        for (int i = 0; i < parsed.Count;)
        {
            var (found, taken) = From(i);
            results.Add(found);
            i += taken;
        }
        return results;

        static (string Text, string Tag, Parsed Read) Join(IReadOnlyList<(string Text, string Tag, Parsed Read)> run) =>
            (string.Join(" / ", run.Select(t => t.Text)), run[0].Tag,
                new Parsed(string.Join('\n', run.Select(t => t.Read.Template)), [.. run.SelectMany(t => t.Read.Numbers)]));

        // The modifier at a line: several lines make one when they are not all modifiers of their own.
        (FbTextMod Found, int Lines) From(int at)
        {
            var single = One(parsed[at].Text, parsed[at].Tag, parsed[at].Read);
            (FbTextMod, int)? failed = null;
            for (int n = Math.Min(Math.Max(crucible?.MaxLines ?? 1, Math.Max(own.MaxLines, any.MaxLines)), parsed.Count - at); n > 1; n--)
            {
                var run = parsed.Skip(at).Take(n).ToList();
                // Path of Building has the lines of some of the item's own modifiers in another order than the game.
                if (first.Order([.. run.Select(t => t.Read.Template)]) is { } order) run = [.. order.Select(o => run[o])];
                var whole = Join(run);
                if (!known(whole.Read.Template)
                    || (first.Find(whole.Read.Template).Count == 0 && run.All(t => One(t.Text, t.Tag, t.Read).Candidates.Count > 0))) continue;
                var found = One(whole.Text, whole.Tag, whole.Read);
                if (found.Candidates.Count > 0) return (found, n);
                if (run.Any(t => search.Find(t.Read.Template).Count == 0)) failed ??= (found, n);
            }
            if (single.Candidates.Count == 0 && PartOfOwn(at) is { } part) return (part, 1);
            return single.Candidates.Count == 0 && failed is { } f ? f : (single, 1);
        }

        // The item's own modifier of several lines of which the text has only this one.
        FbTextMod? PartOfOwn(int at)
        {
            var (text, tag, read) = parsed[at];
            if (first.Part(read.Template) is not { } mod || mod.Lines.Select(l => Parse(l).Template).Any(t => t != read.Template && parsed.Any(p => p.Read.Template == t))) return null;
            var values = Solve(mod, read, (m, v) => [.. scope.Word(m, v).Where(l => Parse(l).Template == read.Template)]);
            return values is null || values.Any(v => Math.Abs((long)v) > FoulbornProtocol.FreeValueLimit) ? null
                : new FbTextMod(text, [new FbTextCandidate(tag == ModTextLines.Implicit ? FoulbornPool.AnyImplicit : FoulbornPool.AnyExplicit, mod, values)],
                    $"The text has only this line of the item's own modifier: {string.Join(" / ", mod.Lines)}", []);
        }

        FbTextMod One(string line, string tag, Parsed wanted) => tag == ModTextLines.Crucible ? CrucibleMod(line, wanted) : scope.Free ? FreeMod(line, tag, wanted) : RuledMod(line, tag, wanted);

        // A Crucible modifier keeps its own values; one the item can have by the rules comes first.
        FbTextMod CrucibleMod(string line, Parsed wanted)
        {
            if (crucible is null) return new FbTextMod(line, [], "The game data has no Crucible modifiers.", []);
            var found = crucible.Find(wanted.Template).OrderBy(m => fitting.Contains(m.Id) ? 0 : 1)
                .Select(m => (Mod: m, Values: Solve(m, wanted, scope.Word))).Where(x => x.Values is { } v && Outside(x.Mod, v) == 0)
                .Select(x => new FbTextCandidate(FoulbornPool.AnyCrucible, x.Mod, x.Values!)).Take(MaxCandidates).ToList();
            return found.Count > 0 ? new FbTextMod(line, found, null, []) : Unknown(line, wanted, crucible);
        }

        FbTextMod FreeMod(string line, string tag, Parsed wanted)
        {
            string pool = tag switch
            {
                ModTextLines.Implicit => FoulbornPool.AnyImplicit,
                ModTextLines.Enchant => FoulbornPool.AnyEnchant,
                ModTextLines.Scourge => FoulbornPool.AnyScourge,
                _ => FoulbornPool.AnyExplicit,
            };
            // The item's own pools first: two modifiers may read alike, one local to the item and one not.
            var home = groups.SelectMany(g => g).SelectMany(p => p.Index.Find(wanted.Template)).OrderBy(Tier);
            var rest = any.Find(wanted.Template).OrderBy(m => m.Id.Contains("Royale", StringComparison.Ordinal) ? 4 : m.Generation switch { 1 or 2 => 0, 3 => 1, 5 => 2, _ => 3 });
            foreach (var mods in new[] { first.Find(wanted.Template).ToList(), home.ToList(), rest.ToList() })
            {
                FbTextCandidate? nearest = null;
                foreach (var mod in mods)
                {
                    if (Solve(mod, wanted, scope.Word) is not { } values) continue;
                    var found = new FbTextCandidate(pool, mod, values);
                    if (Outside(mod, values) == 0) return new FbTextMod(line, [found], null, []);
                    nearest ??= found;
                }
                if (nearest is not null)
                    return nearest.Values.All(v => Math.Abs((long)v) <= FoulbornProtocol.FreeValueLimit)
                        ? new FbTextMod(line, [nearest], null, [])
                        : new FbTextMod(line, [], $"Free mode takes values up to {FoulbornProtocol.FreeValueLimit.ToString("N0", CultureInfo.InvariantCulture)}.", []);
            }
            // No modifier words the line alone: one that has its stats carries it, the others at 0 (not shown).
            if (scope.Carriers is { } carriers && !wanted.Template.Contains('\n'))
                foreach (var (mod, values) in carriers.For(line).Take(MaxCarriersTried))
                    if (values.All(v => Math.Abs((long)v) <= FoulbornProtocol.FreeValueLimit) && Show(mod, values, scope.Word).Same(wanted))
                        return new FbTextMod(line, [new FbTextCandidate(pool, mod, values)], null, []);
            return Unknown(line, wanted, any);
        }

        FbTextMod RuledMod(string line, string tag, Parsed wanted)
        {
            if (tag is ModTextLines.Enchant or ModTextLines.Scourge)
                return new FbTextMod(line, [], $"Only Free mode can add {(tag == ModTextLines.Enchant ? "an enchantment" : "a scourge modifier")}.", []);
            FbTextCandidate? nearest = null;
            double distance = double.MaxValue;
            foreach (var group in groups)
            {
                var found = new List<FbTextCandidate>();
                foreach (var (pool, index) in group)
                {
                    if (tag == ModTextLines.Implicit && pool is not (FoulbornPool.UniqueImplicit or FoulbornPool.Corrupted or FoulbornPool.Eldritch)) continue;
                    foreach (var mod in index.Find(wanted.Template))
                    {
                        if (Solve(mod, wanted, scope.Word) is not { } values) continue;
                        double outside = Outside(mod, values);
                        var candidate = new FbTextCandidate(pool, mod, values);
                        if (outside == 0) found.Add(candidate);
                        else if (outside < distance) (nearest, distance) = (candidate, outside);
                    }
                }
                if (found.Count > 0) return new FbTextMod(line, [.. found.OrderBy(c => Tier(c.Mod)).Take(MaxCandidates)], null, []);
            }
            if (nearest is not null)
                return new FbTextMod(line, [], "That value is out of range on this item (Free mode takes any). Nearest:",
                    [string.Join(" / ", nearest.Mod.Lines)]);
            if (tag.Length > 0 && own.Find(wanted.Template).Count > 0)
                return new FbTextMod(line, [], "This item cannot have it as an implicit; Free mode can add it.", []);
            if (own.Find(wanted.Template).Count == 0 && any.Find(wanted.Template).Count > 0)
                return new FbTextMod(line, [], "This item cannot have it by the game's rules; Free mode can add it.", []);
            return Unknown(line, wanted, own);
        }

        FbTextMod Unknown(string line, Parsed wanted, Index index)
        {
            if (index.Find(wanted.Template) is { Count: > 0 } known)
                return new FbTextMod(line, [], "That modifier exists, but not with those numbers:", [string.Join(" / ", known[0].Lines)]);
            if (index.Part(wanted.Template) is { } part)
                return new FbTextMod(line, [], "It comes only together with other lines:", [string.Join(" / ", part.Lines)]);
            if (suggested++ >= MaxSuggested) return new FbTextMod(line, [], "No such modifier.", []);
            var near = index.Suggest(wanted.Template).Select(l => WithNumbers(l, wanted.Numbers)).ToList();
            return new FbTextMod(line, [], near.Count > 0 ? "No such modifier. Did you mean:" : "No such modifier.", near);
        }
    }

    /// <summary>A wording with its numbers replaced by the typed ones, when it has as many.</summary>
    private static string WithNumbers(string line, double[] numbers)
    {
        if (numbers.Length == 0 || Numbers().Count(line) != numbers.Length) return line;
        int n = 0;
        return Numbers().Replace(line, m =>
        {
            double value = numbers[n++];
            return (m.Value[0] == '+' && value >= 0 ? "+" : "") + value.ToString("0.##", CultureInfo.InvariantCulture);
        });
    }

    /// <summary>The modifier at the values the line gives it, in front of what else the line can be; the stats the line
    /// does not show keep their <paramref name="values"/>.</summary>
    public static FbTextMod WithEdit(FbTextMod found, string line, FbModInfo mod, IReadOnlyList<int> values,
        Func<FbModInfo, IReadOnlyList<int>, IReadOnlyList<string>> word)
    {
        if (values.Count != mod.Stats.Count) return found;
        var parts = ModTextLines.Untag(line).Split(" / ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(p => ParseRolled(p, RangeOf(line))).ToList();
        var wanted = new Parsed(string.Join('\n', parts.Select(p => p.Template)), [.. parts.SelectMany(p => p.Numbers)]);
        return Solve(mod, wanted, word, [.. values]) is { } solved
            ? found with { Candidates = [new FbTextCandidate(FoulbornPool.Edit, mod, solved), .. found.Candidates] }
            : found;
    }

    private static int Tier(FbModInfo m) => m.Tier == 0 ? int.MaxValue : m.Tier;

    /// <summary>How far the values are outside the modifier's ranges (0: all inside).</summary>
    private static double Outside(FbModInfo mod, IReadOnlyList<int> values) =>
        mod.Stats.Select((s, i) => values[i] < s.Min ? (double)s.Min - values[i] : values[i] > s.Max ? (double)values[i] - s.Max : 0).Sum();

    /// <summary>The stat values at which the modifier reads as <paramref name="wanted"/>, or null when there are none.</summary>
    /// <param name="from">The values it has now, kept where the text does not show them.</param>
    public static int[]? Solve(FbModInfo mod, Parsed wanted, Func<FbModInfo, IReadOnlyList<int>, IReadOnlyList<string>> word, int[]? from = null)
    {
        Parsed Show(int[] values) => ModTextMatcher.Show(mod, values, word);
        int[] top = [.. mod.Stats.Select(s => s.Max)], bottom = [.. mod.Stats.Select(s => s.Min)];
        int[][] starts = from is null ? [top, bottom] : [from, top, bottom];
        foreach (int[] start in starts)
            if (Show(start).Same(wanted)) return start;

        foreach (int[] start in starts)
        {
            int[] values = [.. start];
            for (int i = 0; i < values.Length; i++)
            {
                int sign = start[i] < 0 ? -1 : 1, min = mod.Stats[i].Min, max = mod.Stats[i].Max;
                // Far apart is exact; within the range (or next to it) is for wordings that change past it ("always").
                (int, int)[] pairs = [(sign * Probe, sign * Probe * 2), (min, max), (start[i], start[i] - sign), (start[i], start[i] + sign)];
                int nearAt = 0, farAt = 0;
                Parsed? a = null, b = null;
                foreach (var (x, y) in pairs)
                {
                    if (x == y) continue;
                    int[] near = [.. values], far = [.. values];
                    (near[i], far[i]) = (x, y);
                    (a, b, nearAt, farAt) = (Show(near), Show(far), x, y);
                    if (a.Template == wanted.Template && b.Template == wanted.Template) break;
                    (a, b) = (null, null);
                }
                if (a is null || b is null || a.Numbers.Length != wanted.Numbers.Length || b.Numbers.Length != wanted.Numbers.Length) continue;
                for (int n = 0; n < a.Numbers.Length; n++)
                {
                    double slope = (b.Numbers[n] - a.Numbers[n]) / ((double)farAt - nearAt);
                    if (slope == 0) continue;
                    double raw = nearAt + (wanted.Numbers[n] - a.Numbers[n]) / slope;
                    if (!(Math.Abs(raw) < int.MaxValue / 4)) return null;
                    values[i] = (int)Math.Round(raw, MidpointRounding.AwayFromZero);
                    break;
                }
            }
            // Several values may read alike (rounded ones): one in the range when there is one.
            int[] inside = [.. values.Select((v, i) => v == start[i] ? v : Math.Clamp(v, mod.Stats[i].Min, mod.Stats[i].Max))];
            if (Show(inside).Same(wanted)) return inside;
            if (Show(values).Same(wanted)) return values;
            // At 0 the game words nothing, but Path of Building writes "0% increased".
            if (wanted.Numbers.Length > 0 && wanted.Numbers.All(n => n == 0) && values.All(v => v == 0)) return values;
        }
        return null;
    }

    /// <summary>A modifier's wording at these values, as one text split into template and numbers.</summary>
    private static Parsed Show(FbModInfo mod, IReadOnlyList<int> values, Func<FbModInfo, IReadOnlyList<int>, IReadOnlyList<string>> word)
    {
        var lines = word(mod, values).Select(l => Parse(l)).ToList();
        return new Parsed(string.Join('\n', lines.Select(l => l.Template)), [.. lines.SelectMany(l => l.Numbers)]);
    }

    /// <summary>Splits a text into template and numbers. A range "(10-20)" counts as the number <paramref name="roll"/>
    /// (0 to 1) of the way up it.</summary>
    public static Parsed Parse(string text, double roll = 0.5)
    {
        var numbers = new List<double>();
        string flat = Spaces().Replace(text.Trim().Replace('–', '-').Replace('−', '-'), " ");
        string template = Numbers().Replace(flat, m =>
        {
            if (!m.Groups["low"].Success)
            {
                numbers.Add(Number(m.Value));
                return "#";
            }
            double value = Rolled(m, roll);
            numbers.Add(m.Value[0] == '-' ? -value : value);
            return "#";
        });
        return new Parsed(template.ToLowerInvariant(), [.. numbers]);
    }

    /// <summary>As <see cref="Parse"/>, of a line as Path of Building writes it: a range rolled below 0 says the opposite
    /// ("(-10-10)% reduced" at -6 is "6% increased").</summary>
    private static Parsed ParseRolled(string text, double roll) => Parse(Crossing().Replace(text, m =>
        Rolled(m, roll) is < 0 and var below ? string.Create(CultureInfo.InvariantCulture, $"{-below}% {Opposite(m.Groups["word"].Value)}") : m.Value), roll);

    private static string Opposite(string word) => word.ToLowerInvariant() switch
    {
        "increased" => "reduced",
        "reduced" => "increased",
        "more" => "less",
        _ => "more",
    };

    private static double Rolled(Match range, double roll)
    {
        string lowText = range.Groups["low"].Value, highText = range.Groups["high"].Value;
        double low = Number(lowText), high = Number(highText);
        return Math.Round(low + (high - low) * roll, Math.Max(Digits(lowText), Digits(highText)), MidpointRounding.AwayFromZero);
    }

    private static int Digits(string number)
    {
        int dot = number.IndexOf('.');
        return dot < 0 ? 0 : Math.Min(6, number.Length - dot - 1);
    }

    private static double Number(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : 0;

    /// <summary>Path of Building's {range:0.5}: where in its ranges the line is rolled.</summary>
    private static double RangeOf(string line) =>
        RangeTag().Match(line) is { Success: true } m ? Math.Clamp(Number(m.Groups[1].Value), 0, 1) : 0.5;

    /// <summary>How alike two words are: 1 the same, less for one typed short or misspelt, 0 for different ones.</summary>
    private static double Likeness(string asked, string word)
    {
        if (asked == word) return 1;
        if (asked.Length < 3 || word.Length < 3) return 0;
        if (word.StartsWith(asked, StringComparison.Ordinal) || asked.StartsWith(word, StringComparison.Ordinal)) return 0.8;
        int allowed = Math.Max(asked.Length, word.Length) >= 7 ? 2 : 1;
        if (Math.Abs(asked.Length - word.Length) > allowed) return 0;
        return Distance(asked, word) <= allowed ? 0.7 : 0;
    }

    private static int Distance(string a, string b)
    {
        int[] before = [.. Enumerable.Range(0, b.Length + 1)], row = new int[b.Length + 1];
        for (int i = 1; i <= a.Length; i++)
        {
            row[0] = i;
            for (int j = 1; j <= b.Length; j++)
                row[j] = Math.Min(Math.Min(row[j - 1], before[j]) + 1, before[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (before, row) = (row, before);
        }
        return before[b.Length];
    }

    [GeneratedRegex(@"[+-]?\((?<low>-?\d+(?:\.\d+)?)\s*-\s*(?<high>-?\d+(?:\.\d+)?)\)|(?<![\w.])[+-]?\d+(?:\.\d+)?")]
    private static partial Regex Numbers();

    [GeneratedRegex(@"(?<![-\w.])\((?<low>-?\d+(?:\.\d+)?)\s*-\s*(?<high>-?\d+(?:\.\d+)?)\)% (?<word>increased|reduced|more|less)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Crossing();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\{range:([0-9.]+)\}")]
    private static partial Regex RangeTag();
}
