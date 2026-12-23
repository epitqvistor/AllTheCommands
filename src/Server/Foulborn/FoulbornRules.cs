using DualMod.AllTheCommands.Shared;

namespace DualMod.AllTheCommands.Server.Foulborn;

/// <summary>What the rules check a spec against: the item's fixed slots and the pools each role draws from, all taken
/// from the live game data by the Gateway entry point.</summary>
/// <param name="OwnImplicits">The implicits the item has when it is made (the unique's or the base's), by slot.</param>
/// <param name="Originals">The unique's own explicit modifiers, by slot (empty for a base).</param>
/// <param name="Mutations">The unique's MutatedUnique* (Foulborn) modifiers.</param>
/// <param name="UniqueImplicit">A unique modifier allowed on this base as an extra implicit, or null.</param>
/// <param name="Affix">A prefix or suffix of the base's pool at the item level, or null.</param>
/// <param name="MaxPrefixes">The rare limit per side of the base.</param>
/// <param name="MutationSlots">For each Foulborn modifier, the slots of the original it replaces (PoE Wiki's table); a
/// modifier not in it may replace any slot.</param>
/// <param name="CorruptedImplicit">A corruption implicit of the base at the item level, or null.</param>
/// <param name="EldritchImplicit">A Searing Exarch or Eater of Worlds implicit the base can have, or null (always null
/// for a unique).</param>
/// <param name="Crucible">A Crucible modifier the base can have at the item level (any slot, any tier), or null.</param>
public sealed record RuleContext(
    IReadOnlyList<FbModInfo> OwnImplicits,
    IReadOnlyList<FbModInfo> Originals,
    IReadOnlyList<FbModInfo> Mutations,
    Func<string, FbModInfo?> UniqueImplicit,
    Func<string, FbModInfo?> Affix,
    int MaxPrefixes,
    int MaxSuffixes,
    bool HasQuality,
    IReadOnlyDictionary<string, IReadOnlyList<int>>? MutationSlots = null,
    Func<string, FbModInfo?>? CorruptedImplicit = null,
    Func<string, FbModInfo?>? EldritchImplicit = null,
    Func<string, FbModInfo?>? Crucible = null);

/// <summary>One modifier of a checked spec, with its game data.</summary>
public sealed record PlannedMod(FbModInfo Mod, string Role, IReadOnlyList<int> Values, int Slot, bool Fractured, bool Empowered);

/// <summary>A spec that passed every rule: what to build.</summary>
/// <param name="Foulborn">At least one original modifier is replaced by a MutatedUnique* one.</param>
public sealed record FoulbornPlan(FbSpec Spec, bool Foulborn, IReadOnlyList<PlannedMod> Mods)
{
    /// <summary>The implicits in item order: own implicits by slot, the Eldritch ones, the added unique implicits, then
    /// the corruption implicits. In free mode: every implicit in the order the player put them.</summary>
    public IEnumerable<PlannedMod> Implicits => Spec.Free
        ? Mods.Where(m => FoulbornRole.IsImplicit(m.Role))
        : Mods.Where(m => m.Role == FoulbornRole.OwnImplicit).OrderBy(m => m.Slot)
            .Concat(Mods.Where(m => m.Role == FoulbornRole.EldritchImplicit).OrderBy(m => m.Mod.Generation))
            .Concat(Mods.Where(m => m.Role == FoulbornRole.UniqueImplicit))
            .Concat(Mods.Where(m => m.Role == FoulbornRole.CorruptedImplicit));

    /// <summary>The explicits in item order: fractured affixes first (the client reads the first FracturedCount
    /// explicits as fractured), then the unique's slots, then the other affixes. In free mode: the fractured ones first,
    /// then the rest, each in the order the player put them.</summary>
    public IEnumerable<PlannedMod> Explicits => Spec.Free
        ? Mods.Where(m => FoulbornRole.IsExplicit(m.Role) && m.Fractured)
            .Concat(Mods.Where(m => FoulbornRole.IsExplicit(m.Role) && !m.Fractured))
        : Mods.Where(m => m.Role == FoulbornRole.Affix && m.Fractured)
            .Concat(Mods.Where(m => m.Role is FoulbornRole.Original or FoulbornRole.Mutated).OrderBy(m => m.Slot))
            .Concat(Mods.Where(m => m.Role == FoulbornRole.Affix && !m.Fractured));

    public int FracturedCount => Mods.Count(m => m.Fractured);

    /// <summary>Free mode: the enchantments the player put on the item (an anoint...), in order.</summary>
    public IEnumerable<PlannedMod> Enchants => Mods.Where(m => m.Role == FoulbornRole.FreeEnchant);

    /// <summary>What goes in the item's scourge list: free mode's scourge modifiers in the order the player put them,
    /// then the Crucible ones by slot.</summary>
    public IEnumerable<PlannedMod> Scourges => Mods.Where(m => m.Role == FoulbornRole.FreeScourge)
        .Concat(Mods.Where(m => m.Role == FoulbornRole.Crucible).OrderBy(m => m.Slot));
}

/// <summary>
/// The rules a Foulborn Creator spec must meet before anything is built. They are the game's and LocalExile's, not new
/// ones:
/// - a unique keeps its own slots; a slot holds its original modifier or one of the unique's own MutatedUnique*
///   modifiers (MutatedUniqueCatalog.Mutate replaces explicits the same way), and an item with one is Foulborn;
/// - extra unique implicits (at most three) and the empowered modifier (one, at most 100% past its range) are Exciting
///   Items' effects; a unique may also get Exciting Items' one extra fractured rare-style affix;
/// - affixes come from the base's own pool at the item level (ItemRolls.Pool), within the rarity's prefix and suffix
///   limits; one side may go one past its limit only when every affix of that side is fractured (Exciting Items'
///   extra fractured modifier);
/// - an essence's modifier for the base's item class is an affix like any other (EssenceCrafting);
/// - a corruption implicit (ItemRolls.CorruptedImplicitPool) needs a corrupted item, at most two (double corruption);
/// - a Searing Exarch and an Eater of Worlds implicit go only on a normal, magic or rare helmet, body armour, pair of
///   gloves or boots, at most one of each (ItemRolls.EldritchImplicit);
/// - a Crucible modifier fills one of five slots: a node of that column whose spawn tags fit the base, at the item level,
///   each node once; only weapons, shields and fishing rods have them;
/// - two modifiers of one family never share an item (ItemRolls, Exciting Items);
/// - every value is in its range: the unique's own roll where it has one, else the modifier's.
/// </summary>
public static class FoulbornRules
{
    public const int MaxQuality = FoulbornProtocol.MaxQuality;

    public static FoulbornPlan? Check(FbSpec spec, RuleContext context, out IReadOnlyList<string> errors)
    {
        var problems = new List<string>();
        errors = problems;
        bool unique = spec.Mode == FoulbornMode.Unique;
        if (!unique && spec.Mode != FoulbornMode.Base)
        {
            problems.Add($"Unknown mode \"{spec.Mode}\".");
            return null;
        }
        if (spec.ItemLevel is < 1 or > 100) problems.Add("The item level must be 1 to 100.");
        if (spec.Quality < 0 || spec.Quality > MaxQuality) problems.Add($"Quality must be 0 to {MaxQuality}%.");
        if (spec.Quality > 0 && !context.HasQuality) problems.Add("This base has no quality.");
        if (spec.Mods.Count > FoulbornProtocol.MaxSpecMods) problems.Add($"At most {FoulbornProtocol.MaxSpecMods} modifiers.");
        if (spec.Volatile && !unique) problems.Add("A Volatile Vaal Orb corrupts only a unique.");

        string rarity = unique ? "unique" : (spec.Rarity ?? "").ToLowerInvariant();
        if (!unique && rarity is not ("normal" or "magic" or "rare"))
            problems.Add($"A base item is normal, magic or rare, not \"{spec.Rarity}\".");

        var planned = new List<PlannedMod>();
        var ownSlots = new HashSet<int>();
        var explicitSlots = new HashSet<int>();
        int empowered = 0;
        foreach (FbModChoice choice in spec.Mods)
        {
            if (Resolve(choice, unique, context, ownSlots, explicitSlots, problems, spec.Volatile) is not { } mod) continue;
            if (choice.Fractured && choice.Role != FoulbornRole.Affix)
                problems.Add($"{Label(mod)}: only an added affix can be fractured.");
            if (choice.Empowered && ++empowered > 1)
                problems.Add("Only one modifier can be empowered.");
            // A Volatile Vaal Orb scales the unique's own explicit modifiers, Foulborn ones included.
            CheckValues(mod, choice, spec.Volatile && choice.Role is FoulbornRole.Original or FoulbornRole.Mutated, problems);
            planned.Add(new PlannedMod(mod, choice.Role, [.. choice.Values], choice.Slot, choice.Fractured, choice.Empowered));
        }

        // Every fixed slot is filled: the unique's or base's implicits, and each of the unique's explicit slots by its
        // original or a mutation.
        for (int slot = 0; slot < context.OwnImplicits.Count; slot++)
            if (!ownSlots.Contains(slot)) problems.Add($"Implicit {slot + 1} ({Label(context.OwnImplicits[slot])}) is missing.");
        for (int slot = 0; slot < context.Originals.Count; slot++)
            if (!explicitSlots.Contains(slot)) problems.Add($"Modifier {slot + 1} ({Label(context.Originals[slot])}) is missing.");

        // Nothing twice; added modifiers never share a family with another modifier of the item.
        // Crucible modifiers have rules of their own.
        CheckCrucible(planned, free: false, problems);
        var listed = planned.Where(p => p.Role != FoulbornRole.Crucible).ToList();
        foreach (var group in listed.GroupBy(p => p.Mod.Id).Where(g => g.Count() > 1))
            problems.Add($"{Label(group.First().Mod)} is on the item twice.");
        var reported = new HashSet<(string, string)>();
        foreach (PlannedMod mod in planned.Where(p => p.Role is FoulbornRole.UniqueImplicit or FoulbornRole.Affix
                     or FoulbornRole.CorruptedImplicit or FoulbornRole.EldritchImplicit))
            foreach (PlannedMod other in listed)
            {
                if (other.Mod.Id == mod.Mod.Id || !other.Mod.Families.Intersect(mod.Mod.Families).Any()) continue;
                var key = string.CompareOrdinal(mod.Mod.Id, other.Mod.Id) < 0 ? (mod.Mod.Id, other.Mod.Id) : (other.Mod.Id, mod.Mod.Id);
                if (reported.Add(key))
                    problems.Add($"{Label(mod.Mod)} and {Label(other.Mod)} are of the same modifier family.");
            }

        int uniqueImplicits = planned.Count(p => p.Role == FoulbornRole.UniqueImplicit);
        if (uniqueImplicits > FoulbornProtocol.MaxUniqueImplicits)
            problems.Add($"At most {FoulbornProtocol.MaxUniqueImplicits} unique implicits.");

        int corruptedImplicits = planned.Count(p => p.Role == FoulbornRole.CorruptedImplicit);
        if (corruptedImplicits > 0 && !spec.Corrupted && !spec.Volatile)
            problems.Add("Only a corrupted item has corruption implicits.");
        if (corruptedImplicits > FoulbornProtocol.MaxCorruptedImplicits)
            problems.Add($"At most {FoulbornProtocol.MaxCorruptedImplicits} corruption implicits.");
        foreach (var group in planned.Where(p => p.Role == FoulbornRole.EldritchImplicit).GroupBy(p => p.Mod.Generation).Where(g => g.Count() > 1))
            problems.Add($"At most one {(group.Key == FoulbornProtocol.ExarchGeneration ? "Searing Exarch" : "Eater of Worlds")} implicit.");

        var mutations = planned.Where(p => p.Role == FoulbornRole.Mutated).ToList();
        if (!unique && mutations.Count > 0) problems.Add("Only a unique can be Foulborn (have mutated modifiers).");

        CheckAffixes(planned, unique, rarity, context, problems);

        return problems.Count > 0 ? null : new FoulbornPlan(spec, mutations.Count > 0, planned);
    }

    static FbModInfo? Resolve(FbModChoice choice, bool unique, RuleContext context, HashSet<int> ownSlots,
        HashSet<int> explicitSlots, List<string> problems, bool volatileItem = false)
    {
        switch (choice.Role)
        {
            case FoulbornRole.OwnImplicit:
                if (choice.Slot < 0 || choice.Slot >= context.OwnImplicits.Count || context.OwnImplicits[choice.Slot].Id != choice.Id)
                { problems.Add($"{choice.Id} is not implicit {choice.Slot + 1} of this item."); return null; }
                if (!ownSlots.Add(choice.Slot)) { problems.Add($"Implicit {choice.Slot + 1} is given twice."); return null; }
                return context.OwnImplicits[choice.Slot];

            case FoulbornRole.Original:
                if (!unique || choice.Slot < 0 || choice.Slot >= context.Originals.Count || context.Originals[choice.Slot].Id != choice.Id)
                { problems.Add($"{choice.Id} is not modifier {choice.Slot + 1} of this unique."); return null; }
                if (!explicitSlots.Add(choice.Slot)) { problems.Add($"Modifier slot {choice.Slot + 1} is filled twice."); return null; }
                return context.Originals[choice.Slot];

            case FoulbornRole.Mutated:
                if (!unique) { problems.Add($"{choice.Id}: only a unique has mutated modifiers."); return null; }
                if (Mutation(context, choice, volatileItem) is not { } mutation)
                { problems.Add($"{choice.Id} is not a Foulborn modifier of this unique."); return null; }
                if (choice.Slot < 0 || choice.Slot >= context.Originals.Count)
                { problems.Add($"{Label(mutation)} must replace one of the unique's modifiers."); return null; }
                if (context.MutationSlots?.TryGetValue(mutation.Id, out var allowed) == true && !allowed.Contains(choice.Slot))
                {
                    string originals = allowed.Count == 0 ? "a modifier this unique does not have"
                        : string.Join(" or ", allowed.Select(s => Label(context.Originals[s])));
                    problems.Add($"{Label(mutation)} replaces only {originals}.");
                    return null;
                }
                if (!explicitSlots.Add(choice.Slot)) { problems.Add($"Modifier slot {choice.Slot + 1} is filled twice."); return null; }
                return mutation;

            case FoulbornRole.UniqueImplicit:
                if (context.UniqueImplicit(choice.Id) is { } implicitMod) return implicitMod;
                problems.Add($"{choice.Id} is not a unique modifier that can go on this base.");
                return null;

            case FoulbornRole.CorruptedImplicit:
                if (context.CorruptedImplicit?.Invoke(choice.Id) is { } corrupted) return corrupted;
                problems.Add($"{choice.Id} is not a corruption implicit this base rolls at item level.");
                return null;

            case FoulbornRole.EldritchImplicit:
                if (unique) { problems.Add($"{choice.Id}: Eldritch implicits go on normal, magic and rare items only."); return null; }
                if (context.EldritchImplicit?.Invoke(choice.Id) is { } eldritch) return eldritch;
                problems.Add($"{choice.Id} is not a Searing Exarch or Eater of Worlds implicit this base can have.");
                return null;

            case FoulbornRole.Crucible:
                if (context.Crucible?.Invoke(choice.Id) is { Crucible: not null } node) return node;
                problems.Add($"{choice.Id} is not a Crucible modifier this item can have at its item level.");
                return null;

            case FoulbornRole.Affix:
                if (context.Affix(choice.Id) is { Generation: 1 or 2 } affix) return affix;
                problems.Add($"{choice.Id} is not a prefix or suffix this base rolls at item level (or an essence gives it).");
                return null;

            default:
                problems.Add($"{choice.Id}: unknown role \"{choice.Role}\".");
                return null;
        }
    }

    /// <summary>The Crucible slots: five, one modifier in each, none empowered. Outside free mode each modifier is in a
    /// column its node can be in, and a node is on the item once, whatever its tier.</summary>
    static void CheckCrucible(List<PlannedMod> planned, bool free, List<string> problems)
    {
        var nodes = planned.Where(p => p.Role == FoulbornRole.Crucible).ToList();
        foreach (var node in nodes)
        {
            if (node.Slot is < 0 or >= CrucibleItems.Slots)
                problems.Add($"{Label(node.Mod)}: a Crucible slot is 1 to {CrucibleItems.Slots}, not {node.Slot + 1}.");
            else if (!free && !node.Mod.Crucible!.Columns.Contains(node.Slot))
                problems.Add($"{Label(node.Mod)} cannot be in Crucible slot {node.Slot + 1}.");
            if (node.Empowered) problems.Add($"{Label(node.Mod)}: a Crucible modifier cannot be empowered.");
        }
        foreach (var group in nodes.GroupBy(n => n.Slot).Where(g => g.Count() > 1))
            problems.Add($"Crucible slot {group.Key + 1} is filled twice.");
        if (free) return;
        foreach (var group in nodes.GroupBy(n => n.Mod.Crucible!.Node, StringComparer.Ordinal).Where(g => g.Count() > 1))
            problems.Add($"{Label(group.First().Mod)} is in two Crucible slots.");
    }

    /// <summary>The unique's Foulborn modifier the choice names: of a modifier listed more than once (as it is now and
    /// with its legacy values, FoulbornLegacyValues), the first whose ranges hold the choice's values, else the first.</summary>
    static FbModInfo? Mutation(RuleContext context, FbModChoice choice, bool volatileItem)
    {
        var listed = context.Mutations.Where(m => m.Id == choice.Id).ToList();
        bool Fits(FbModInfo m) => m.Stats.Count == choice.Values.Count && m.Stats.Select((stat, i) =>
            FoulbornBounds.Of(stat, choice.Empowered, volatileItem) is var (low, high) && choice.Values[i] >= low && choice.Values[i] <= high)
            .All(x => x);
        return listed.FirstOrDefault(Fits) ?? listed.FirstOrDefault();
    }

    /// <summary>One value per stat, each in its range; the empowered modifier up to <see cref="FoulbornProtocol.MaxEmpowerPercent"/>%
    /// past the end of its range that is farther from 0.</summary>
    static void CheckValues(FbModInfo mod, FbModChoice choice, bool volatileScaled, List<string> problems)
    {
        if (choice.Values.Count != mod.Stats.Count)
        {
            problems.Add($"{Label(mod)} takes {mod.Stats.Count} value(s), not {choice.Values.Count}.");
            return;
        }
        for (int i = 0; i < mod.Stats.Count; i++)
        {
            var (low, high) = FoulbornBounds.Of(mod.Stats[i], choice.Empowered, volatileScaled);
            int value = choice.Values[i];
            if (value < low || value > high)
                problems.Add($"{Label(mod)}: {value} is outside {low} to {high}{(choice.Empowered ? " (empowered)" : "")}" +
                    $"{(volatileScaled && mod.Stats[i].Scalable ? " (Volatile Vaal)" : "")}.");
        }
    }

    /// <summary>The values a stat may take: its range, or for the empowered modifier its range stretched away from 0 by
    /// up to <see cref="FoulbornProtocol.MaxEmpowerPercent"/>%.</summary>
    public static (int Low, int High) Bounds(FbStatRange stat, bool empowered) => FoulbornBounds.Of(stat, empowered, false);

    static void CheckAffixes(List<PlannedMod> planned, bool unique, string rarity, RuleContext context, List<string> problems)
    {
        var affixes = planned.Where(p => p.Role == FoulbornRole.Affix).ToList();
        if (unique)
        {
            // Exciting Items' extra fractured modifier: one rare-style prefix or suffix on a unique, fractured.
            if (affixes.Count > 1) problems.Add("A unique can get one extra affix, not more.");
            if (affixes.Any(a => !a.Fractured)) problems.Add("A unique's extra affix must be fractured.");
            return;
        }

        (int prefixes, int suffixes) = rarity switch
        {
            "rare" => (context.MaxPrefixes, context.MaxSuffixes),
            "magic" => (1, 1),
            _ => (0, 0),
        };
        if (rarity == "normal" && affixes.Count > 0)
        {
            problems.Add("A normal item has no prefixes or suffixes: make it magic or rare.");
            return;
        }
        if (rarity == "magic" && affixes.Any(a => a.Fractured))
            problems.Add("Only a rare or a unique gets a fractured affix here (Exciting Items' extra modifier).");

        int overflowSides = 0;
        foreach (var (generation, limit, side) in new[] { (1, prefixes, "prefixes"), (2, suffixes, "suffixes") })
        {
            var onSide = affixes.Where(a => a.Mod.Generation == generation).ToList();
            if (onSide.Count <= limit) continue;
            // One more than the limit on one side, all of that side fractured (Exciting Items' extra fractured modifier).
            bool extra = rarity == "rare" && onSide.Count == limit + 1 && onSide.All(a => a.Fractured);
            if (!extra || ++overflowSides > 1)
                problems.Add($"A {rarity} {(context.MaxPrefixes == 2 ? "jewel " : "")}item has at most {limit} {side}" +
                    (rarity == "rare" ? $" ({limit + 1} when every one of them is fractured, on one side only)." : "."));
        }
    }

    /// <summary>
    /// Free mode: only what the game needs to make the item. The unique or base exists (the context), every modifier is a
    /// row of the game data (<paramref name="anyMod"/>) with one value per stat, item level 1-100, quality 0-255, a known
    /// rarity, only explicits fractured. No limits on how many modifiers, which ones, their families or their values.
    /// The item is Foulborn when the spec says so, else when it has a MutatedUnique* (Foulborn) modifier.
    /// </summary>
    public static FoulbornPlan? CheckFree(FbSpec spec, RuleContext context, Func<string, FbModInfo?> anyMod, out IReadOnlyList<string> errors)
    {
        var problems = new List<string>();
        errors = problems;
        bool unique = spec.Mode == FoulbornMode.Unique;
        if (!unique && spec.Mode != FoulbornMode.Base)
        {
            problems.Add($"Unknown mode \"{spec.Mode}\".");
            return null;
        }
        if (spec.ItemLevel is < 1 or > 100) problems.Add("The item level must be 1 to 100.");
        if (spec.Quality < 0 || spec.Quality > FoulbornProtocol.MaxFreeQuality)
            problems.Add($"Quality must be 0 to {FoulbornProtocol.MaxFreeQuality}%.");
        if (spec.Mods.Count > FoulbornProtocol.MaxFreeSpecMods) problems.Add($"At most {FoulbornProtocol.MaxFreeSpecMods} modifiers.");
        if (!unique && (spec.Rarity ?? "").ToLowerInvariant() is not ("normal" or "magic" or "rare" or "unique"))
            problems.Add($"Unknown rarity \"{spec.Rarity}\".");

        var planned = new List<PlannedMod>();
        foreach (FbModChoice choice in spec.Mods)
        {
            if (!FoulbornRole.IsKnown(choice.Role))
            {
                problems.Add($"{choice.Id}: unknown role \"{choice.Role}\".");
                continue;
            }
            FbModInfo? mod = anyMod(choice.Id)
                ?? context.OwnImplicits.Concat(context.Originals).Concat(context.Mutations).FirstOrDefault(m => m.Id == choice.Id);
            if (mod is null)
            {
                problems.Add($"{choice.Id} is not a modifier of the game data.");
                continue;
            }
            if (choice.Values.Count != mod.Stats.Count)
            {
                problems.Add($"{Label(mod)} takes {mod.Stats.Count} value(s), not {choice.Values.Count}.");
                continue;
            }
            if (choice.Values.Any(v => v is < -FoulbornProtocol.FreeValueLimit or > FoulbornProtocol.FreeValueLimit))
            {
                problems.Add($"{Label(mod)}: values must be {-FoulbornProtocol.FreeValueLimit:N0} to {FoulbornProtocol.FreeValueLimit:N0}.");
                continue;
            }
            if (choice.Role == FoulbornRole.Crucible)
            {
                // Its own values only: that is what lets it have a stat that scales other values.
                if (mod.Crucible is null) { problems.Add($"{Label(mod)} is not a Crucible modifier."); continue; }
                if (!CrucibleItems.InRange(mod, choice.Values)) { problems.Add($"{Label(mod)}: a Crucible modifier keeps its own values."); continue; }
            }
            else if (choice.Role == FoulbornRole.FreeEnchant && FoulbornProtocol.IsHarvestEnchant(mod))
            {
                // As the Horticrafting station makes it: its own values, and one an item (checked below).
                if (!CrucibleItems.InRange(mod, choice.Values)) { problems.Add($"{Label(mod)}: a Harvest enchantment keeps its own values."); continue; }
            }
            else if (mod.Stats.FirstOrDefault(s => FoulbornProtocol.IsScalingStat(s.Stat)) is { } scaling)
            {
                problems.Add($"{Label(mod)}: free mode does not take {scaling.Stat}, which scales other values or the quality.");
                continue;
            }
            bool isExplicit = FoulbornRole.IsExplicit(choice.Role);
            if (choice.Fractured && !isExplicit) problems.Add($"{Label(mod)}: only an explicit can be fractured.");
            planned.Add(new PlannedMod(mod, choice.Role, [.. choice.Values], choice.Slot, choice.Fractured && isExplicit, choice.Empowered));
        }
        CheckCrucible(planned, free: true, problems);
        if (planned.Count(p => p.Role == FoulbornRole.FreeEnchant && FoulbornProtocol.IsHarvestEnchant(p.Mod)) > 1)
            problems.Add("An item has at most one Harvest quality enchantment: take the other off first.");
        long effect = planned.Sum(p => p.Mod.Stats.Select((s, i) => FoulbornProtocol.IsMagnitudeStat(s.Stat) ? Math.Abs((long)p.Values[i]) : 0L).Sum());
        if (effect > FoulbornProtocol.MaxFreeEffectPercent)
            problems.Add($"Modifier effect and magnitude stats may add up to {FoulbornProtocol.MaxFreeEffectPercent}% at most, not {effect:N0}%.");
        if (problems.Count > 0) return null;
        bool foulborn = spec.Foulborn ?? planned.Any(p => p.Role == FoulbornRole.Mutated
            || p.Mod.Id.StartsWith("MutatedUnique", StringComparison.Ordinal));
        return new FoulbornPlan(spec, foulborn, planned);
    }

    static string Label(FbModInfo mod) => mod.Lines.Count > 0 ? $"\"{mod.Lines[0]}\"" : mod.Id;
}
