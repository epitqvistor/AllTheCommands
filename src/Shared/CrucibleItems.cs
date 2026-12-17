namespace DualMod.AllTheCommands.Shared;

/// <summary>What both halves know about Crucible passive trees: the slots, the items that have a tree, and which slot a
/// modifier without one goes to.</summary>
public static class CrucibleItems
{
    /// <summary>The columns of a Crucible tree: an item takes one modifier from each.</summary>
    public const int Slots = 5;

    // ItemClasses Ids of the bases WeaponPassiveTreeUniqueBaseTypes names: weapons, shields and the fishing rod.
    private static readonly HashSet<string> Classes = new(StringComparer.Ordinal)
    {
        "Claw", "Dagger", "Rune Dagger", "Wand", "One Hand Sword", "Thrusting One Hand Sword", "One Hand Axe", "One Hand Mace",
        "Sceptre", "Bow", "Staff", "Warstaff", "Two Hand Sword", "Two Hand Axe", "Two Hand Mace", "Shield", "FishingRod",
    };

    /// <summary>Whether items of this class (ItemClasses Id) could have a Crucible tree.</summary>
    public static bool HasTree(string? classId) => classId is not null && Classes.Contains(classId);

    /// <summary>Whether a modifier at these values is a Crucible one: a node of the tree, each value in its own range.</summary>
    public static bool IsNode(FbModInfo? mod, IReadOnlyList<int> values) => mod?.Crucible is not null && InRange(mod, values);

    public static bool InRange(FbModInfo mod, IReadOnlyList<int> values) => values.Count == mod.Stats.Count
        && mod.Stats.Select((s, i) => values[i] >= s.Min && values[i] <= s.Max).All(ok => ok);

    /// <summary>The slots modifiers without one go to, in their order: the first free one of the modifier's columns; once
    /// all have had that, any free one (Free mode allows every column). -1 for a null (not a Crucible modifier) and for
    /// one with no slot left.</summary>
    public static int[] Place(IReadOnlyList<FbCrucible?> mods, IEnumerable<int>? taken = null)
    {
        var used = new HashSet<int>(taken ?? []);
        int[] slots = [.. mods.Select(_ => -1)];
        foreach (bool own in new[] { true, false })
            for (int i = 0; i < mods.Count; i++)
            {
                if (mods[i] is not { } mod || slots[i] >= 0) continue;
                int free = Enumerable.Range(0, Slots).FirstOrDefault(s => !used.Contains(s) && (!own || mod.Columns.Contains(s)), -1);
                if (free < 0) continue;
                slots[i] = free;
                used.Add(free);
            }
        return slots;
    }
}
