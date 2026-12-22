using System.Globalization;
using DualMod.AllTheCommands.Shared;

namespace DualMod.AllTheCommands.Server.Foulborn;

/// <summary>
/// Turns a copied item (<see cref="CopiedItem"/>) into an item code (<see cref="FoulbornItemCode"/>): finds its unique or
/// base by name, and its modifiers by their wording (<see cref="ModTextMatcher"/>, free mode).
/// </summary>
public static class CopiedItemReader
{
    /// <param name="Code">The item, or null with <paramref name="Error"/>.</param>
    /// <param name="Problems">The modifier lines left out, or read without a part of their values.</param>
    public sealed record Result(FoulbornItemCode? Code, IReadOnlyList<FbTextMod> Problems, string? Error);

    /// <summary>Reads a copied item's text; null with why when it is not one.</summary>
    public static CopiedItem? Parse(string? text, IFoulbornCatalog catalog, out string? error)
    {
        // Read only for an item of Path of Building.
        IReadOnlyList<FbModInfo> Pool(string pool) => catalog.Bases is [var some, ..] ? catalog.Pool(pool, some.Id, "", 100, out _) ?? [] : [];
        IReadOnlyList<FbModInfo>? any = null, nodes = null;
        bool crucible = text?.Contains($"{{{ModTextLines.Crucible}}}", StringComparison.OrdinalIgnoreCase) == true;
        return CopiedItem.Parse(text, out error, lines => Math.Max(
            ModTextMatcher.OneModifier(lines, any ??= Pool(FoulbornPool.AnyExplicit), catalog.Word),
            crucible ? ModTextMatcher.OneModifier(lines, nodes ??= Pool(FoulbornPool.AnyCrucible), catalog.Word) : 1));
    }

    public static Result Read(CopiedItem item, IFoulbornCatalog catalog)
    {
        if (item.Rarity == "gem")
            return Simple(item, new FoulbornItemCode(null, null, "normal", 1, Math.Min(item.Quality, 100), false, false, null, [], null, [])
                { Gem = item.Names[0], GemLevel = Math.Min(item.Level, 100) });

        string last = item.Names[^1], name = item.Names[0];
        bool foulborn = Strip(ref name, "Foulborn "), vestigial = item.Vestigial | Strip(ref name, "Vestigial ");
        vestigial |= Strip(ref last, "Vestigial ");
        Strip(ref last, "Superior ");
        Strip(ref last, "Synthesised ");

        string unique = "", baseId = "";
        bool unsure = false;
        IReadOnlyList<FbModInfo> implicits, explicits;
        if (item.Rarity == "unique")
        {
            if (item.Names.Count < 2) return Failed($"\"{last}\" is an unidentified unique: the text does not say which one it is.");
            if ((FindUnique(item, name, last, catalog) ?? (Renamed.TryGetValue(Plain(name), out string? now) ? FindUnique(item, now, last, catalog) : null)) is not { } found) return Failed($"The server has no unique \"{name}\".");
            unique = found.Unique!.Name;
            baseId = found.Unique.BaseId;
            (implicits, explicits) = (found.Implicits, [.. found.Explicits, .. found.Mutations]);
        }
        else
        {
            if (FindBase(item, last, catalog.Bases, out unsure) is not { } found)
                // A currency, a card, a map fragment...: made as the game makes a new one.
                return item.Rarity is "magic" or "rare" ? Failed($"The server has no craftable base in \"{last}\".")
                    : Simple(item, new FoulbornItemCode(null, null, "normal", 1, 0, false, false, null, [], null, []) { Item = last });
            baseId = found.Id;
            (implicits, explicits) = (catalog.BaseDetail(baseId)?.Implicits ?? [], []);
        }

        (IReadOnlyList<FbModInfo> silentImplicits, IReadOnlyList<FbModInfo> silentExplicits) = (implicits, explicits);
        implicits = [.. implicits.SelectMany(m => Named(m, catalog.Word))];
        explicits = [.. explicits.SelectMany(m => Named(m, catalog.Word))];
        var mods = new List<FoulbornItemCode.Mod>();
        var problems = new List<FbTextMod>();
        // The lines of one kind together, wherever they are: each kind has its own modifiers that are looked at first, and
        // is read once.
        foreach (var kind in item.Mods.Take(MaxLines).GroupBy(l => (Tag: ModTextLines.TagOf(l), Fractured: ModTextLines.IsFractured(l))))
        {
            var (tag, fractured) = kind.Key;
            IReadOnlyList<FbModInfo> own = tag switch { ModTextLines.Implicit => implicits, "" => explicits, _ => [] };
            var scope = Scope(catalog, baseId, unique, item.ItemLevel, free: true, tag, own);
            foreach (FbTextMod line in ModTextMatcher.Match([.. kind], scope))
            {
                if (line.Candidates.Count == 0)
                {
                    string template = ModTextMatcher.Parse(line.Line).Template;
                    bool scaling = own.Any(m => m.Stats.Any(s => FoulbornProtocol.IsScalingStat(s.Stat)) && m.Lines.Any(l => ModTextMatcher.Parse(l).Template == template));
                    problems.Add(scaling ? line with { Problem = "Free mode takes no modifier that scales the item's others.", Suggestions = [] } : line);
                }
                else if (line.Problem is not null && mods.Count < FoulbornProtocol.MaxFreeSpecMods)
                {
                    problems.Add(line with { Candidates = [] });
                    Add(line);
                }
                else if (mods.Count >= FoulbornProtocol.MaxFreeSpecMods) problems.Add(line with { Candidates = [], Problem = $"At most {FoulbornProtocol.MaxFreeSpecMods} modifiers." });
                else Add(line);
            }

            void Add(FbTextMod line) => mods.Add(new FoulbornItemCode.Mod(line.Candidates[0].Mod.Id, tag == ModTextLines.Implicit, line.Candidates[0].Values,
                fractured && tag.Length == 0, Enchant: tag == ModTextLines.Enchant, Scourge: tag is ModTextLines.Scourge or ModTextLines.Crucible));
        }
        if (item.Mods.Count > MaxLines)
            problems.Add(new FbTextMod(item.Mods[MaxLines], [], $"This line and what follows was not read: at most {MaxLines} lines are.", []));
        if (unsure) problems.Add(new FbTextMod(last, [], "Several bases have that name, and the text does not tell which: this is the first.", []));
        if (item.MapTier is { } tier) problems.Add(new FbTextMod($"Map Tier: {tier}", [], "An item code has no map tier: the map gets its base's own.", []));
        // Path of Building writes the values from before these, and the game's advanced copy those under a scaling heading.
        if (item.Catalyst is { } catalyst)
            problems.Add(new FbTextMod($"Catalyst: {catalyst}", [], "Path of Building's values are without its catalyst, and so is the item.", []));
        foreach (string rescaled in item.Mods.Take(MaxLines).Where(ModTextLines.IsRescaled))
            problems.Add(new FbTextMod(ModTextLines.Untag(rescaled), [], "Read without what the corruption makes of its values.", []));
        foreach (string scaled in item.Mods.Take(MaxLines))
            if (ModTextLines.ScaledBy(scaled) is { } percent)
                problems.Add(new FbTextMod(ModTextLines.Untag(scaled), [], $"Read without the {percent}% the item increases it by.", []));
        // A keystone's id can be its wording: then it was in the text.
        var worded = item.Mods.SelectMany(Lines).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var read = mods.Select(m => m.Id).ToHashSet(StringComparer.Ordinal);
        // What the item never words (a unique's silent modifiers) is not in the text: it is kept.
        void KeepSilent(IEnumerable<FbModInfo> own, bool isImplicit)
        {
            foreach (FbModInfo m in own.Where(m => (m.Lines.Count == 0 || (m.Lines.Count == 1 && m.Lines[0] == m.Id && !worded.Contains(m.Id)))
                && !read.Contains(m.Id)).DistinctBy(m => m.Id))
                if (mods.Count < FoulbornProtocol.MaxFreeSpecMods) mods.Add(new FoulbornItemCode.Mod(m.Id, isImplicit, [.. m.Stats.Select(s => s.Max)], false));
        }
        KeepSilent(silentImplicits, isImplicit: true);
        KeepSilent(silentExplicits.Where(m => !m.Id.StartsWith("MutatedUnique", StringComparison.Ordinal)), isImplicit: false);

        return new Result(new FoulbornItemCode(unique.Length > 0 ? unique : null, unique.Length > 0 ? null : baseId, item.Rarity,
            item.ItemLevel, item.Quality, item.Corrupted, vestigial, foulborn ? true : null, item.States, item.Sockets, mods), problems, null);
    }

    /// <summary>Most modifier lines read of one item (no real one has nearly as many).</summary>
    public const int MaxLines = FoulbornProtocol.MaxFreeSpecMods;

    /// <summary>Most values of one stat that are worded one by one.</summary>
    private const int MaxNamed = 20;

    /// <summary>A modifier one of whose values picks a name, not a number (a timeless jewel's "in the name of Xibaqua",
    /// "... Doryani"): once per name, that stat held at its value. Any other modifier as it is.</summary>
    private static IEnumerable<FbModInfo> Named(FbModInfo mod, Func<FbModInfo, IReadOnlyList<int>, IReadOnlyList<string>> word)
    {
        yield return mod;
        int[] top = [.. mod.Stats.Select(s => s.Max)];
        string Template(IReadOnlyList<int> values) => string.Join('\n', word(mod, values).Select(l => ModTextMatcher.Parse(l).Template));
        var seen = new HashSet<string>(StringComparer.Ordinal) { string.Join('\n', mod.Lines.Select(l => ModTextMatcher.Parse(l).Template)) };
        for (int i = 0; i < mod.Stats.Count; i++)
        {
            FbStatRange stat = mod.Stats[i];
            // "(-15-15)% increased" is worded "reduced" below 0: that side of the range is found by its own wording.
            if (stat is { Min: < 0, Max: >= 0 })
            {
                int[] below = [.. top];
                below[i] = stat.Min;
                if (seen.Add(Template(below)))
                    yield return mod with { Stats = [.. mod.Stats.Select((s, n) => n == i ? s with { Max = -1 } : s)], Lines = word(mod, below) };
            }
            if ((long)stat.Max - stat.Min is < 1 or > MaxNamed) continue;
            for (int v = stat.Min; v <= stat.Max; v++)
            {
                int[] values = [.. top];
                values[i] = v;
                if (!seen.Add(Template(values))) continue;
                yield return mod with
                {
                    Stats = [.. mod.Stats.Select((s, n) => n == i ? s with { Min = v, Max = v } : s)],
                    Lines = word(mod, values),
                };
            }
        }
    }

    /// <summary>What typed or copied lines are read against on this item. With a <paramref name="tag"/>, only the pools such
    /// a line can be of (a copied item's implicit is no affix of it).</summary>
    public static ModTextMatcher.Scope Scope(IFoulbornCatalog catalog, string baseId, string unique, int itemLevel, bool free,
        string? tag = null, IReadOnlyList<FbModInfo>? own = null)
    {
        IReadOnlyList<FbModInfo> Pool(string pool) => catalog.Pool(pool, baseId, unique, itemLevel, out _) ?? [];
        string[][] groups = tag switch
        {
            ModTextLines.Implicit => unique.Length > 0 ? [[FoulbornPool.Corrupted], [FoulbornPool.UniqueImplicit]]
                : [[FoulbornPool.Eldritch], [FoulbornPool.Corrupted], [FoulbornPool.UniqueImplicit]],
            ModTextLines.Enchant or ModTextLines.Scourge or ModTextLines.Crucible => [],
            _ => unique.Length > 0
                ? [[FoulbornPool.Mutated], [FoulbornPool.Affix], [FoulbornPool.UniqueImplicit], [FoulbornPool.Corrupted]]
                : [[FoulbornPool.Affix, FoulbornPool.Essence], [FoulbornPool.Eldritch], [FoulbornPool.UniqueImplicit], [FoulbornPool.Corrupted]],
        };
        return new ModTextMatcher.Scope([.. groups.Select(g => g.Select(p => (p, Pool(p))).ToList())],
            tag == ModTextLines.Scourge && Pool(FoulbornPool.AnyScourge) is { Count: > 0 } scourge ? scourge : Pool(FoulbornPool.AnyExplicit),
            catalog.Word, free, free ? catalog.Carriers : null, own,
            // Read only for a line marked as one.
            () => (Pool(FoulbornPool.AnyCrucible), Pool(FoulbornPool.Crucible).Select(m => m.Id).ToHashSet(StringComparer.Ordinal)));
    }

    // Uniques the game data has under another name than the game shows (the Gateway's UniqueCatalog.NameKey).
    private static readonly Dictionary<string, string> Renamed = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Utula's Hunger"] = "Kitava's Hunger",
        ["Victario's Flight"] = "Ondar's Flight",
        ["Rigwald's Charge"] = "Rigvald's Charge",
        ["The Broken Elegy"] = "Broken Elegy",
        ["The Goddess Unleashed"] = "The GoddessUnleashed",
    };

    /// <summary>The unique of that name whose version (variant, legacy roll) reads most like the copied lines; the current
    /// one when several do.</summary>
    private static FbUniqueDetailResponse? FindUnique(CopiedItem item, string name, string baseName, IFoulbornCatalog catalog)
    {
        var lines = item.Mods.SelectMany(Lines).Select(l => ModTextMatcher.Parse(l)).ToList();
        return catalog.Uniques
            .Where(u => Same(u.Name, name) || Plain(u.Name).StartsWith(Plain(name) + " (", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(u => u.BaseName.Equals(baseName, StringComparison.OrdinalIgnoreCase))
            .ThenBy(u => u.Legacy)
            .Select(u => catalog.UniqueDetail(u.Name))
            .Where(d => d?.Unique is not null)
            .Select(d => (Detail: d, Score: Likeness(lines, d!.Implicits.Concat(d.Explicits).SelectMany(m => m.Lines))))
            .OrderByDescending(x => x.Score)
            .Select(x => x.Detail)
            .FirstOrDefault();
    }

    /// <summary>The base the last name line is of: that name, or (a magic item's "Virile Silken Vest of the Fox") the
    /// longest base name in it. Of bases that share a name, the one whose implicits the item has.</summary>
    /// <param name="unsure">Another base of that name, with other implicits, fits as well.</param>
    private static FbBaseInfo? FindBase(CopiedItem item, string line, IReadOnlyList<FbBaseInfo> bases, out bool unsure)
    {
        unsure = false;
        line = Plain(line);
        string spaced = $" {line} ";
        var named = bases.Where(b => b.Name.Length > 0 && (Same(b.Name, line)
            || (item.Rarity == "magic" && spaced.Contains($" {Plain(b.Name)} ", StringComparison.OrdinalIgnoreCase)))).ToList();
        // Path of Building tells bases of one name apart: "Two-Stone Ring (Fire/Lightning)".
        string kind = "";
        if (named.Count == 0 && line.EndsWith(')') && line.LastIndexOf(" (", StringComparison.Ordinal) is > 0 and var at)
        {
            (kind, line) = (line[(at + 2)..^1], line[..at]);
            named = [.. bases.Where(b => Same(b.Name, line))];
        }
        if (named.Count == 0) return null;
        int longest = named.Max(b => b.Name.Length);
        var lines = item.Mods.Where(l => ModTextLines.TagOf(l) == ModTextLines.Implicit).SelectMany(Lines).Select(l => ModTextMatcher.Parse(l)).ToList();
        string[] words = kind.Split(['/', ' '], StringSplitOptions.RemoveEmptyEntries);
        var fit = named.Where(b => b.Name.Length == longest).Select(b => (Base: b, Like: Likeness(lines, b.ImplicitLines),
                Words: words.Count(w => b.ImplicitLines.Any(l => l.Contains(w, StringComparison.OrdinalIgnoreCase)))))
            // Old maps share the names of those of now.
            .OrderByDescending(f => f.Like).ThenByDescending(f => f.Words).ThenByDescending(f => f.Base.Id.Contains("/MapWorlds", StringComparison.Ordinal)).ToList();
        unsure = fit.Skip(1).Any(f => f.Like == fit[0].Like && f.Words == fit[0].Words && !f.Base.ImplicitLines.SequenceEqual(fit[0].Base.ImplicitLines));
        return fit[0].Base;
    }

    /// <summary>The wordings of a copied line ("A / B" is two).</summary>
    private static string[] Lines(string mod) => ModTextLines.Untag(mod).Split(" / ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    // Path of Building writes some names without their marks ("Mjolner", "Maelstrom Staff"). Letter by letter: the server
    // runs without cultures (InvariantGlobalization), where a comparison that ignores marks does not.
    private const string Marked = "àáâãäåçèéêëìíîïñòóôõöøùúûüýÿÀÁÂÃÄÅÇÈÉÊËÌÍÎÏÑÒÓÔÕÖØÙÚÛÜÝ’‘ʼ", Unmarked = "aaaaaaceeeeiiiinoooooouuuuyyAAAAAACEEEEIIIINOOOOOOUUUUY'''";

    private static string Plain(string name) => string.Create(name.Length, name, static (plain, from) =>
    {
        for (int i = 0; i < from.Length; i++) plain[i] = Marked.IndexOf(from[i]) is >= 0 and var at ? Unmarked[at] : from[i];
    });

    private static bool Same(string a, string b) => Plain(a).Equals(Plain(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>How many of the lines these wordings have: 2 for one inside the wording's ranges, 1 for one past them.</summary>
    private static int Likeness(IReadOnlyList<ModTextMatcher.Parsed> lines, IEnumerable<string> wordings)
    {
        var ranges = wordings.Select(w => (Low: ModTextMatcher.Parse(w, 0), High: ModTextMatcher.Parse(w, 1))).ToList();
        return lines.Sum(l => ranges.Where(r => r.Low.Template == l.Template && r.Low.Numbers.Length == l.Numbers.Length)
            .Select(r => l.Numbers.Select((n, i) => n >= Math.Min(r.Low.Numbers[i], r.High.Numbers[i]) - 0.01
                && n <= Math.Max(r.Low.Numbers[i], r.High.Numbers[i]) + 0.01).All(inside => inside) ? 2 : 1)
            .DefaultIfEmpty(0).Max());
    }

    private static bool Strip(ref string name, string prefix)
    {
        if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        name = name[prefix.Length..];
        return true;
    }

    private static Result Simple(CopiedItem item, FoulbornItemCode code) => new(code with { Corrupted = item.Corrupted }, [], null);

    private static Result Failed(string error) => new(null, [], error);
}
