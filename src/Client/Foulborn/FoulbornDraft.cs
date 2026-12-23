using DualMod.AllTheCommands.Shared;

namespace DualMod.AllTheCommands.Client.Foulborn;

/// <summary>One modifier of the item being composed.</summary>
/// <param name="Info">The modifier's game data as the server sent it (id, ranges, wording).</param>
/// <param name="Original">For a mutation: the unique's modifier it replaces (to restore it).</param>
public sealed class DraftMod(FbModInfo info, string role, int slot, int[] values, FbModInfo? original = null)
{
    public FbModInfo Info { get; set; } = info;
    public string Role { get; set; } = role;
    public int Slot { get; } = slot;
    public int[] Values { get; set; } = values;
    public FbModInfo? Original { get; set; } = original;
    public bool Fractured { get; set; }
    public bool Empowered { get; set; }

    /// <summary>Added by the player (can be removed), as opposed to a slot of the unique or base.</summary>
    public bool Added => Role is FoulbornRole.UniqueImplicit or FoulbornRole.Affix or FoulbornRole.CorruptedImplicit
        or FoulbornRole.EldritchImplicit or FoulbornRole.FreeImplicit or FoulbornRole.FreeExplicit or FoulbornRole.FreeEnchant
        or FoulbornRole.FreeScourge or FoulbornRole.Crucible;

    public bool IsEnchant => Role == FoulbornRole.FreeEnchant;

    public bool IsScourge => Role == FoulbornRole.FreeScourge;

    /// <summary>In one of the Crucible slots (<see cref="Slot"/>, 0 to 4): set in the Crucible view, not with the others.</summary>
    public bool IsCrucible => Role == FoulbornRole.Crucible;

    public bool IsImplicit => FoulbornRole.IsImplicit(Role);

    public FbModChoice ToChoice() => new(Info.Id, Role, [.. Values], Slot, Fractured, Empowered);
}

/// <summary>
/// The item the player is composing: where it starts (a unique or a base), its level, quality, rarity and modifiers.
/// Pure state and the rules the window checks before the server does (the server checks everything again, so these are
/// conveniences, not the authority).
/// </summary>
public sealed class FoulbornDraft
{
    public string Mode { get; private set; } = FoulbornMode.Unique;
    public FbUniqueInfo? Unique { get; private set; }
    public FbBaseInfo? Base { get; private set; }
    public int UniqueMutations { get; private set; }
    public int MaxPrefixes { get; private set; } = 3;
    public int MaxSuffixes { get; private set; } = 3;
    public string Rarity { get; set; } = "rare";
    public int ItemLevel { get; set; } = 86;
    public int Quality { get; set; }
    public bool Corrupted { get; set; }

    /// <summary>Free mode: any modifier on any item, as many as wanted, any value; the server skips the rules. Kept when
    /// the item changes.</summary>
    public bool Free { get; set; }

    /// <summary>Free mode: the item is Vestigial.</summary>
    public bool Vestigial { get; set; }

    /// <summary>Free mode: Foulborn forced on or off; null follows the modifiers (on with a mutated one).</summary>
    public bool? ForceFoulborn { get; set; }

    /// <summary>Free mode: mirrored, split, synthesised and influences (<see cref="FoulbornStates"/>).</summary>
    public List<string> States { get; } = [];

    /// <summary>Free mode: the item is mirrored (one of <see cref="States"/>). Harvest and most currency refuse such an item.</summary>
    public bool Mirrored
    {
        get => States.Contains("mirrored", StringComparer.OrdinalIgnoreCase);
        set
        {
            States.RemoveAll(s => s.Equals("mirrored", StringComparison.OrdinalIgnoreCase));
            if (value) States.Add("mirrored");
        }
    }

    /// <summary>Free mode: the sockets ("RRGB BB"), or empty for the base's own.</summary>
    public string Sockets { get; set; } = "";

    /// <summary>Editing the held item: its inventory id; Generate then replaces it.</summary>
    public uint? ReplaceHeldId { get; set; }

    /// <summary>The widest value free mode lets a stat take (FoulbornProtocol.FreeValueLimit, checked by the server too).</summary>
    public const int FreeValueLimit = FoulbornProtocol.FreeValueLimit;

    /// <summary>Corrupted by a Volatile Vaal Orb: the unique's own and Foulborn modifiers may be 0.78 to 1.22 times their
    /// roll (<see cref="FoulbornBounds"/>).</summary>
    public bool Volatile { get; private set; }

    /// <summary>For each Foulborn modifier of the unique, the slots of the original it replaces.</summary>
    public Dictionary<string, int[]> MutationSlots { get; } = new(StringComparer.Ordinal);

    public List<DraftMod> Mods { get; } = [];

    public bool HasItem => Mode == FoulbornMode.Unique ? Unique is not null : Base is not null;

    public bool IsFoulborn => Mods.Any(m => m.Role == FoulbornRole.Mutated);

    /// <summary>Clears the item and switches mode.</summary>
    public void Reset(string mode)
    {
        Mode = mode;
        Unique = null;
        Base = null;
        UniqueMutations = 0;
        Mods.Clear();
        Quality = 0;
        Corrupted = false;
        Volatile = false;
        Vestigial = false;
        ForceFoulborn = null;
        States.Clear();
        Sockets = "";
        ReplaceHeldId = null;
        MutationSlots.Clear();
        Rarity = "rare";
        ItemLevel = 86;
    }

    // ---- Crucible slots ----

    /// <summary>The Crucible modifiers, by slot.</summary>
    public IEnumerable<DraftMod> Crucible => Mods.Where(m => m.IsCrucible).OrderBy(m => m.Slot);

    /// <summary>The modifiers the Modifiers view edits: all but the Crucible ones.</summary>
    public IEnumerable<DraftMod> Ordinary => Mods.Where(m => !m.IsCrucible);

    public DraftMod? CrucibleIn(int slot) => Mods.FirstOrDefault(m => m.IsCrucible && m.Slot == slot);

    /// <summary>Whether the window offers the Crucible view: an item that could have a tree, any item in free mode, and one
    /// that has such modifiers (to take them off).</summary>
    public bool ShowsCrucible => HasItem && (Free || CrucibleItems.HasTree(Base?.ClassId) || Mods.Any(m => m.IsCrucible));

    /// <summary>Puts a modifier in a Crucible slot, in place of the one there. Null when the item can take no more.</summary>
    public DraftMod? SetCrucible(int slot, FbModInfo info)
    {
        var mod = new DraftMod(info, FoulbornRole.Crucible, slot, [.. info.Stats.Select(s => s.Max)]);
        if (CrucibleIn(slot) is { } old) Mods[Mods.IndexOf(old)] = mod;
        else if (Free && Mods.Count >= FoulbornProtocol.MaxFreeSpecMods) return null;
        else Mods.Add(mod);
        return mod;
    }

    /// <summary>Empties a Crucible slot; false when it was empty.</summary>
    public bool ClearCrucible(int slot) => Mods.RemoveAll(m => m.IsCrucible && m.Slot == slot) > 0;

    /// <summary>Outside free mode, empties the Crucible slots whose modifier needs a higher item level; how many.</summary>
    public int DropCrucibleAboveLevel() => Free ? 0 : Mods.RemoveAll(m => m.IsCrucible && m.Info.Level > ItemLevel);

    /// <summary>Puts the last item's Crucible modifiers on this one: those it can have too, or all in free mode. How many
    /// were left out.</summary>
    int KeepCrucible(List<DraftMod> last, IReadOnlyList<string>? fits)
    {
        var kept = last.Where(m => Free || fits?.Contains(m.Info.Id) == true).ToList();
        Mods.AddRange(kept);
        return last.Count - kept.Count;
    }

    int FreeCrucibleSlot(FbModInfo info) =>
        CrucibleItems.Place([info.Crucible], Mods.Where(m => m.IsCrucible).Select(m => m.Slot))[0];

    /// <summary>Starts from a unique as the server creates it: its implicits and explicits in their slots, and the last
    /// item's Crucible modifiers where they fit. How many of those were left out.</summary>
    public int StartUnique(FbUniqueDetailResponse detail, Random random)
    {
        var crucible = Crucible.ToList();
        Reset(FoulbornMode.Unique);
        Unique = detail.Unique;
        Base = detail.Base;
        UniqueMutations = detail.Mutations.Count;
        for (int i = 0; i < detail.Mutations.Count; i++)
            if (detail.MutationSlots?.ElementAtOrDefault(i) is { } slots)
                MutationSlots[detail.Mutations[i].Id] = [.. slots];
        ItemLevel = Math.Clamp(detail.ItemLevel, 1, 100);
        for (int i = 0; i < detail.Implicits.Count; i++)
            Mods.Add(new DraftMod(detail.Implicits[i], FoulbornRole.OwnImplicit, i, Roll(detail.Implicits[i], RollKind.Random, random)));
        for (int i = 0; i < detail.Explicits.Count; i++)
            Mods.Add(new DraftMod(detail.Explicits[i], FoulbornRole.Original, i, Roll(detail.Explicits[i], RollKind.Random, random)));
        return KeepCrucible(crucible, detail.CrucibleFits);
    }

    /// <summary>Starts from a base: its own implicits, no affixes yet, and the last item's Crucible modifiers where they
    /// fit. How many of those were left out.</summary>
    public int StartBase(FbBaseDetailResponse detail, Random random, int itemLevel)
    {
        var crucible = Crucible.ToList();
        Reset(FoulbornMode.Base);
        Base = detail.Base;
        MaxPrefixes = detail.MaxPrefixes;
        MaxSuffixes = detail.MaxSuffixes;
        ItemLevel = Math.Clamp(itemLevel, 1, 100);
        for (int i = 0; i < detail.Implicits.Count; i++)
            Mods.Add(new DraftMod(detail.Implicits[i], FoulbornRole.OwnImplicit, i, Roll(detail.Implicits[i], RollKind.Random, random)));
        return KeepCrucible(crucible, detail.CrucibleFits);
    }

    public enum RollKind { Min, Max, Random }

    /// <summary>One value per stat: the bottom, the top or a random value of each range.</summary>
    public static int[] Roll(FbModInfo info, RollKind kind, Random random) =>
        [.. info.Stats.Select(s => kind switch
        {
            RollKind.Min => s.Min,
            RollKind.Max => s.Max,
            _ => s.Min >= s.Max ? s.Max : random.Next(s.Min, s.Max + 1),
        })];

    /// <summary>One value per stat within what the modifier may take now (<see cref="Bounds"/>): the bottom, the top, or a
    /// random value.</summary>
    public int[] RollWithin(DraftMod mod, RollKind kind, Random random) =>
        [.. mod.Info.Stats.Select((_, i) =>
        {
            // Free mode takes any value, but Min/Max/Random still mean the modifier's own range.
            var (low, high) = Free ? FoulbornBounds.Of(mod.Info.Stats[i], mod.Empowered, VolatileScales(mod)) : Bounds(mod, i);
            return kind switch { RollKind.Min => low, RollKind.Max => high, _ => random.Next(low, high + 1) };
        })];

    /// <summary>Why a modifier cannot be added, or null when it can. <paramref name="replaceSlot"/>: the unique slot a
    /// mutation would replace.</summary>
    public string? CanAdd(FbModInfo info, string pool, DraftMod? selected)
    {
        if (!HasItem) return "Choose an item first.";
        if (Free && Mods.Count >= FoulbornProtocol.MaxFreeSpecMods) return $"At most {FoulbornProtocol.MaxFreeSpecMods} modifiers.";
        if (FoulbornPool.IsCrucible(pool)) return FreeCrucibleSlot(info) < 0 ? "All five Crucible slots are taken." : null;
        if (Free) return null;
        // A Crucible modifier takes no place among the others, and clashes with none.
        if (Ordinary.Any(m => m.Info.Id == info.Id)) return "That modifier is already on the item.";
        var clash = Ordinary.FirstOrDefault(m => m.Info.Families.Intersect(info.Families).Any()
            && !(pool == FoulbornPool.Mutated && ReferenceEquals(m, selected)));
        if (clash is not null && pool != FoulbornPool.Mutated) return $"Same modifier family as \"{First(clash.Info)}\".";
        switch (pool)
        {
            case FoulbornPool.Mutated:
                if (Mode != FoulbornMode.Unique) return "Only a unique has Foulborn modifiers.";
                return MutationTarget(info, selected) is null
                    ? MutationSlots.TryGetValue(info.Id, out var slots) && slots.Length > 1
                        ? "Select the modifier it replaces: " + string.Join(" or ", slots.Select(SlotLine)) + "."
                        : "This unique has no modifier this Foulborn modifier replaces."
                    : null;
            case FoulbornPool.UniqueImplicit:
                return Mods.Count(m => m.Role == FoulbornRole.UniqueImplicit) >= FoulbornProtocol.MaxUniqueImplicits
                    ? $"At most {FoulbornProtocol.MaxUniqueImplicits} unique implicits." : null;
            case FoulbornPool.Corrupted:
                if (!Corrupted && !Volatile) return "Corrupt the item first (Corrupted: yes).";
                return Mods.Count(m => m.Role == FoulbornRole.CorruptedImplicit) >= FoulbornProtocol.MaxCorruptedImplicits
                    ? $"At most {FoulbornProtocol.MaxCorruptedImplicits} corruption implicits." : null;
            case FoulbornPool.Eldritch:
                if (Mode != FoulbornMode.Base) return "Eldritch implicits go on normal, magic and rare items only.";
                return Mods.Any(m => m.Role == FoulbornRole.EldritchImplicit && m.Info.Generation == info.Generation)
                    ? $"The item already has a {(info.Generation == FoulbornProtocol.ExarchGeneration ? "Searing Exarch" : "Eater of Worlds")} implicit."
                    : null;
            case FoulbornPool.Affix or FoulbornPool.Essence:
                if (Mode == FoulbornMode.Unique)
                    return Mods.Any(m => m.Role == FoulbornRole.Affix) ? "A unique can get one extra (fractured) affix." : null;
                if (Rarity == "normal") return "A normal item has no affixes: make it magic or rare.";
                int limit = info.Generation == 1 ? (Rarity == "magic" ? 1 : MaxPrefixes) : (Rarity == "magic" ? 1 : MaxSuffixes);
                int onSide = Mods.Count(m => m.Role == FoulbornRole.Affix && m.Info.Generation == info.Generation);
                // A rare may go one past a side's limit when that whole side ends up fractured.
                int otherGeneration = info.Generation == 1 ? 2 : 1;
                int otherLimit = otherGeneration == 1 ? MaxPrefixes : MaxSuffixes;
                bool otherOverflows = Mods.Count(m => m.Role == FoulbornRole.Affix && m.Info.Generation == otherGeneration) > otherLimit;
                if (onSide >= limit && !(Rarity == "rare" && onSide == limit && !otherOverflows))
                    return $"No room for another {(info.Generation == 1 ? "prefix" : "suffix")}.";
                return null;
            default:
                return "Unknown pool.";
        }
    }

    /// <summary>The unique slot a Foulborn modifier goes in: the original it replaces (the selected one when it may
    /// replace several), or null when there is none.</summary>
    public DraftMod? MutationTarget(FbModInfo info, DraftMod? selected)
    {
        var slotMods = Mods.Where(m => m.Role is FoulbornRole.Original or FoulbornRole.Mutated).ToList();
        if (!MutationSlots.TryGetValue(info.Id, out var slots))
            return selected is { Role: FoulbornRole.Original or FoulbornRole.Mutated } ? selected : null;
        if (selected is not null && slotMods.Contains(selected) && slots.Contains(selected.Slot)) return selected;
        var candidates = slotMods.Where(m => slots.Contains(m.Slot)).ToList();
        return candidates.Count == 1 ? candidates[0] : null;
    }

    /// <summary>Free mode takes any value, but a Harvest enchantment keeps its own (the server checks it too).</summary>
    static (int Low, int High) FreeBounds(DraftMod mod, int stat) => mod.IsEnchant && FoulbornProtocol.IsHarvestEnchant(mod.Info)
        ? (mod.Info.Stats[stat].Min, mod.Info.Stats[stat].Max) : (-FreeValueLimit, FreeValueLimit);

    string SlotLine(int slot)
    {
        var mod = Mods.FirstOrDefault(m => m.Role is FoulbornRole.Original or FoulbornRole.Mutated && m.Slot == slot);
        var info = mod?.Original ?? mod?.Info;
        return info is null ? $"modifier {slot + 1}" : $"\"{First(info)}\"";
    }

    /// <summary>Adds a modifier from a pool (rolled at random), or puts a mutation in the slot of the original it replaces.</summary>
    public DraftMod Add(FbModInfo info, string pool, DraftMod? selected, Random random)
    {
        if (FoulbornPool.IsCrucible(pool) && SetCrucible(FreeCrucibleSlot(info), info) is { } crucible) return crucible;
        int[] values = Roll(info, RollKind.Random, random);
        if (FoulbornPool.IsAny(pool) || (Free && pool == FoulbornPool.Mutated && MutationTarget(info, selected) is null))
        {
            var free = new DraftMod(info, pool switch
            {
                FoulbornPool.AnyImplicit => FoulbornRole.FreeImplicit,
                FoulbornPool.AnyEnchant => FoulbornRole.FreeEnchant,
                FoulbornPool.AnyScourge => FoulbornRole.FreeScourge,
                _ => FoulbornRole.FreeExplicit,
            }, -1, values);
            Mods.Add(free);
            return free;
        }
        if (pool == FoulbornPool.Mutated && MutationTarget(info, selected) is { } target)
        {
            target.Original ??= target.Info;
            target.Info = info;
            target.Role = FoulbornRole.Mutated;
            target.Values = values;
            target.Empowered = false;
            return target;
        }
        var mod = new DraftMod(info, RoleOf(pool), -1, values);
        // A unique's extra affix is Exciting Items' fractured one; a rare's affix past a side's limit fractures its side.
        if (mod.Role == FoulbornRole.Affix && Mode == FoulbornMode.Unique && !Free) mod.Fractured = true;
        if (mod.Role == FoulbornRole.Affix && Mode == FoulbornMode.Base && Rarity == "rare" && !Free)
        {
            int limit = info.Generation == 1 ? MaxPrefixes : MaxSuffixes;
            var side = Mods.Where(m => m.Role == FoulbornRole.Affix && m.Info.Generation == info.Generation).ToList();
            if (side.Count >= limit)
            {
                mod.Fractured = true;
                foreach (var other in side) other.Fractured = true;
            }
        }
        Mods.Add(mod);
        return mod;
    }

    /// <summary>Adds typed or pasted modifiers as the server read them, each the first way the item takes it, at the
    /// typed values. Returns those added and those that were not, with why.</summary>
    public (IReadOnlyList<DraftMod> Added, IReadOnlyList<FbTextMod> Problems) AddText(IReadOnlyList<FbTextMod> mods, DraftMod? selected, Random random)
    {
        var added = new List<DraftMod>();
        var problems = new List<FbTextMod>();
        foreach (FbTextMod mod in mods)
        {
            string? why = mod.Problem;
            DraftMod? now = null;
            foreach (FbTextCandidate c in mod.Candidates)
            {
                if (CanAdd(c.Mod, c.Pool, selected) is { } refused)
                {
                    why ??= refused;
                    continue;
                }
                now = Add(c.Mod, c.Pool, selected, random);
                now.Values = [.. c.Values];
                break;
            }
            if (now is not null) added.Add(now);
            else problems.Add(mod with { Problem = why ?? "It cannot be added." });
        }
        return (added, problems);
    }

    /// <summary>Changes a modifier of the item to the text the player gave it, as the server read it: its own values where
    /// they may be so, else another modifier in its place (one of the item's own only gives way to a Foulborn one, or in
    /// free mode). Returns the modifier now there, or null and the problem, with nothing changed.</summary>
    public (DraftMod? Now, FbTextMod? Problem) EditText(DraftMod mod, FbTextMod read, Random random)
    {
        int at = Mods.IndexOf(mod);
        if (at < 0) return (null, read with { Problem = "It is no longer on the item." });
        var own = read.Candidates.FirstOrDefault(c => c.Pool == FoulbornPool.Edit);
        if (own is not null && own.Values.Count == mod.Info.Stats.Count && own.Values.Select((v, i) =>
        {
            // A value that stays as it is needs no check: the item has it already.
            var (low, high) = Free ? FreeBounds(mod, i) : Bounds(mod, i);
            return (v >= low && v <= high) || (i < mod.Values.Length && v == mod.Values[i]);
        }).All(ok => ok))
        {
            mod.Values = [.. own.Values];
            return (mod, null);
        }

        bool replaceable = mod.Added || Free;
        var others = read.Candidates.Where(c => c.Pool != FoulbornPool.Edit && (replaceable || c.Pool == FoulbornPool.Mutated)).ToList();
        if (replaceable) Mods.RemoveAt(at);
        var (added, problems) = AddText([read with { Candidates = others }], replaceable ? null : mod, random);
        if (added.Count > 0)
        {
            DraftMod now = added[0];
            if (replaceable && Mods.Remove(now)) Mods.Insert(Math.Min(at, Mods.Count), now);
            if (Free && now.Role == FoulbornRole.FreeExplicit) now.Fractured = mod.Fractured;
            return (now, null);
        }
        if (replaceable) Mods.Insert(at, mod);
        if (own is not null && others.Count == 0)
            return (null, read with { Problem = mod.IsEnchant && FoulbornProtocol.IsHarvestEnchant(mod.Info) ? "A Harvest enchantment keeps its own values."
                : Free ? $"Values go up to {FreeValueLimit}." : "That value is out of range (Free mode takes any). It rolls:",
                Suggestions = Free ? [] : [string.Join(" / ", mod.Info.Lines)] });
        return (null, !replaceable && own is null
            ? read with { Problem = "It is the item's own: only its numbers can change (Free mode takes anything)." } : problems[0]);
    }

    /// <summary>The role a modifier from <paramref name="pool"/> takes on the item (an essence's modifier is an affix).</summary>
    public static string RoleOf(string pool) => pool switch
    {
        FoulbornPool.UniqueImplicit => FoulbornRole.UniqueImplicit,
        FoulbornPool.Corrupted => FoulbornRole.CorruptedImplicit,
        FoulbornPool.Eldritch => FoulbornRole.EldritchImplicit,
        _ => FoulbornRole.Affix,
    };

    /// <summary>Takes the corruption implicits off (the item is no longer corrupted); how many there were.</summary>
    public int RemoveCorruptedImplicits() => Mods.RemoveAll(m => m.Role == FoulbornRole.CorruptedImplicit);

    /// <summary>Removes an added modifier, or turns a mutation back into the unique's original. False for a fixed slot.</summary>
    public bool Remove(DraftMod mod, Random random)
    {
        // Free mode removes anything, the item's own modifiers included.
        if (Free && !(mod.Role == FoulbornRole.Mutated && mod.Original is not null)) return Mods.Remove(mod);
        if (mod.Role == FoulbornRole.Mutated && mod.Original is { } original)
        {
            mod.Info = original;
            mod.Original = null;
            mod.Role = FoulbornRole.Original;
            mod.Values = Roll(original, RollKind.Random, random);
            mod.Empowered = false;
            return true;
        }
        return mod.Added && Mods.Remove(mod);
    }

    /// <summary>Removes every added modifier and restores every mutated slot. The Crucible slots stay.</summary>
    public void ClearAdded(Random random)
    {
        foreach (var mod in Ordinary.ToList()) Remove(mod, random);
    }

    /// <summary>Makes a modifier the one empowered modifier (any other stops being empowered), or stops it being one; values
    /// past its range are brought back in.</summary>
    public void SetEmpowered(DraftMod mod, bool on)
    {
        foreach (var other in Mods.Where(m => m.Empowered && !ReferenceEquals(m, mod)))
        {
            other.Empowered = false;
            Clamp(other);
        }
        mod.Empowered = on;
        if (!on) Clamp(mod);
    }

    void Clamp(DraftMod mod)
    {
        for (int i = 0; i < mod.Values.Length && i < mod.Info.Stats.Count; i++)
        {
            var (low, high) = Bounds(mod, i);
            mod.Values[i] = Math.Clamp(mod.Values[i], low, high);
        }
    }

    /// <summary>Corrupts the unique with a Volatile Vaal Orb (it is then corrupted too), or takes that back; values past
    /// their range are brought back in.</summary>
    public void SetVolatile(bool on)
    {
        Volatile = on && Mode == FoulbornMode.Unique;
        if (Volatile) Corrupted = true;
        else foreach (var mod in Mods) Clamp(mod);
    }

    /// <summary>Whether a Volatile Vaal Orb scales this modifier (the unique's own and Foulborn ones).</summary>
    public bool VolatileScales(DraftMod mod) => Volatile && mod.Role is FoulbornRole.Original or FoulbornRole.Mutated;

    /// <summary>The values a stat of the modifier may take now: its range, scaled by a Volatile Vaal Orb, stretched when it
    /// is the empowered one.</summary>
    public (int Low, int High) Bounds(DraftMod mod, int stat) =>
        FoulbornBounds.Of(mod.Info.Stats[stat], mod.Empowered, VolatileScales(mod));

    /// <summary>Parses "12 30" (or "12,30") into one value per stat, each within its bounds; null with why otherwise.</summary>
    public int[]? ParseValues(DraftMod mod, string text, out string? error)
    {
        string[] parts = text.Split([' ', ',', ';', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != mod.Info.Stats.Count)
        {
            error = $"Give {mod.Info.Stats.Count} value(s), one per stat.";
            return null;
        }
        var values = new int[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out values[i]))
            {
                error = $"\"{parts[i]}\" is not a whole number.";
                return null;
            }
            var (low, high) = Free ? FreeBounds(mod, i) : Bounds(mod, i);
            if (values[i] < low || values[i] > high)
            {
                error = $"{values[i]} is outside {low} to {high}.";
                return null;
            }
        }
        error = null;
        return values;
    }

    /// <summary>What the server is asked to build.</summary>
    public FbSpec ToSpec() => new(Mode, Unique?.Name ?? string.Empty, Base?.Id ?? string.Empty, Rarity, ItemLevel, Quality,
        Corrupted || Volatile, [.. Mods.Select(m => m.ToChoice())], Volatile, Free, Free && Vestigial, Free ? ForceFoulborn : null,
        Free && States.Count > 0 ? [.. States] : null, Free && Sockets.Length > 0 ? Sockets : null, Free ? ReplaceHeldId : null);

    /// <summary>
    /// Puts a pasted item code on the item the draft was just started from (its unique or base): free mode, every
    /// modifier the code names in its order (the item's own are replaced), its values (missing ones at the top of the
    /// range, extra ones dropped), and the code's level, quality, rarity and flags. <paramref name="infos"/> are the
    /// game data's modifiers the server found; the ids it did not find are left out. A scourge modifier that is a Crucible
    /// one takes its slot (<see cref="FoulbornItemCode.CrucibleSlots"/>).
    /// </summary>
    public void ApplyCode(FoulbornItemCode code, IReadOnlyList<FbModInfo> infos)
    {
        Free = true;
        if (Mode == FoulbornMode.Base) Rarity = code.Rarity;
        ItemLevel = code.ItemLevel;
        Quality = code.Quality;
        Corrupted = code.Corrupted;
        Vestigial = code.Vestigial;
        ForceFoulborn = code.Foulborn;
        States.Clear();
        States.AddRange(code.States);
        Sockets = code.Sockets ?? "";
        var byId = infos.GroupBy(i => i.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        Mods.Clear();
        List<FoulbornItemCode.Mod> known = [.. code.Mods.Where(m => byId.ContainsKey(m.Id))
            .Select(m => m with { Values = [.. byId[m.Id].Stats.Select((s, i) => i < m.Values.Count ? m.Values[i] : s.Max)] })];
        int[] slots = FoulbornItemCode.CrucibleSlots(known, byId.GetValueOrDefault);
        for (int k = 0; k < known.Count; k++)
        {
            FoulbornItemCode.Mod m = known[k];
            Mods.Add(new DraftMod(byId[m.Id], slots[k] >= 0 ? FoulbornRole.Crucible : m.Enchant ? FoulbornRole.FreeEnchant : m.Scourge ? FoulbornRole.FreeScourge
                    : m.Implicit ? FoulbornRole.FreeImplicit : FoulbornRole.FreeExplicit,
                slots[k], [.. m.Values])
            {
                Fractured = m.Fractured && !m.Implicit && !m.Enchant && !m.Scourge,
            });
        }
    }

    /// <summary>The item as a pasteable code (<see cref="FoulbornItemCode"/>); Crucible modifiers last, by slot, as scourge.</summary>
    public FoulbornItemCode ToCode() => new(Mode == FoulbornMode.Unique ? Unique?.Name : null,
        Mode == FoulbornMode.Unique ? null : Base?.Id, Mode == FoulbornMode.Unique ? "unique" : Rarity, ItemLevel, Quality,
        Corrupted || Volatile, Free && Vestigial, Free ? ForceFoulborn : null, Free ? [.. States] : [], Free ? Sockets : null,
        [.. Ordinary.Concat(Crucible).Select(m => new FoulbornItemCode.Mod(m.Info.Id, m.IsImplicit, [.. m.Values], m.Fractured, m.IsEnchant,
            m.IsScourge || m.IsCrucible))]);

    /// <summary>Whether the item will be Foulborn: forced in free mode, else with a mutated modifier.</summary>
    public bool WillBeFoulborn => Free && ForceFoulborn is { } forced ? forced
        : IsFoulborn || (Free && Mods.Any(m => m.Info.Id.StartsWith("MutatedUnique", StringComparison.Ordinal)));

    /// <summary>A preset: the spec (modifier ids and values, as the server takes them) plus what the window shows.</summary>
    public FoulbornPreset ToPreset(string name) => new(name, ToSpec() with { ReplaceHeldId = null }, Unique, Base, UniqueMutations, MaxPrefixes, MaxSuffixes,
        [.. Mods.Select(m => m.Info)], [.. Mods.Select(m => m.Original)],
        MutationSlots.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal));

    /// <summary>Restores a preset exactly as it was saved (the server checks it again on the next preview).</summary>
    public void Load(FoulbornPreset preset)
    {
        Reset(preset.Spec.Mode == FoulbornMode.Base ? FoulbornMode.Base : FoulbornMode.Unique);
        Unique = preset.Unique;
        Base = preset.Base;
        UniqueMutations = preset.UniqueMutations;
        MaxPrefixes = preset.MaxPrefixes;
        MaxSuffixes = preset.MaxSuffixes;
        Rarity = preset.Spec.Rarity;
        ItemLevel = preset.Spec.ItemLevel;
        Quality = preset.Spec.Quality;
        Corrupted = preset.Spec.Corrupted;
        Volatile = preset.Spec.Volatile && Mode == FoulbornMode.Unique;
        Free = preset.Spec.Free;
        Vestigial = preset.Spec.Free && preset.Spec.Vestigial;
        ForceFoulborn = preset.Spec.Free ? preset.Spec.Foulborn : null;
        if (preset.Spec.Free)
        {
            States.AddRange(preset.Spec.States ?? []);
            Sockets = preset.Spec.Sockets ?? "";
        }
        foreach (var (id, slots) in preset.MutationSlots ?? new Dictionary<string, int[]>())
            MutationSlots[id] = slots;
        for (int i = 0; i < preset.Spec.Mods.Count && i < preset.Infos.Count; i++)
        {
            FbModChoice choice = preset.Spec.Mods[i];
            Mods.Add(new DraftMod(preset.Infos[i], choice.Role, choice.Slot, [.. choice.Values], preset.Originals.ElementAtOrDefault(i))
            {
                Fractured = choice.Fractured,
                Empowered = choice.Empowered,
            });
        }
    }

    static string First(FbModInfo info) => info.Lines.Count > 0 ? info.Lines[0] : info.Id;
}

/// <summary>A saved configuration. <see cref="Spec"/> is exactly what the server builds from (ids and values);
/// <see cref="Infos"/> and <see cref="Originals"/> (aligned with Spec.Mods) are what the window shows.</summary>
public sealed record FoulbornPreset(string Name, FbSpec Spec, FbUniqueInfo? Unique, FbBaseInfo? Base, int UniqueMutations,
    int MaxPrefixes, int MaxSuffixes, IReadOnlyList<FbModInfo> Infos, IReadOnlyList<FbModInfo?> Originals,
    IReadOnlyDictionary<string, int[]>? MutationSlots = null);
