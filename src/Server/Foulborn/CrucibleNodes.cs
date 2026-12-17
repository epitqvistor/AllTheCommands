using DualMod.AllTheCommands.Shared;

namespace DualMod.AllTheCommands.Server.Foulborn;

/// <summary>The Crucible modifiers one slot of an item is offered, and which of them may not work.</summary>
public static class CrucibleNodes
{
    const string ResourceName = "AllTheCommands.crucible-stats.txt";
    static IReadOnlySet<string>? _named;

    /// <summary>The Crucible stats the server's code names (tools/gen_crucible_stats.py), an estimate of those it
    /// implements.</summary>
    public static IReadOnlySet<string> NamedStats => _named ??= Load();

    static HashSet<string> Load()
    {
        using var stream = typeof(CrucibleNodes).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null) return [];
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>One stat id a line; "#" lines are comments.</summary>
    public static HashSet<string> Parse(string text) =>
        [.. text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#')];

    /// <summary>The modifiers of one slot: those of its column that fit the item, without the nodes of the other slots
    /// (<paramref name="excludedIds"/>, any tier of them), each node at its best tier.</summary>
    /// <param name="fitting">What the base can have at the item level, every tier.</param>
    public static List<FbModInfo> ForSlot(IReadOnlyList<FbModInfo> fitting, int slot, IReadOnlySet<string> excludedIds)
    {
        var excluded = fitting.Where(m => excludedIds.Contains(m.Id)).Select(m => m.Crucible!.Node).ToHashSet(StringComparer.Ordinal);
        return [.. fitting.Where(m => m.Crucible!.Columns.Contains(slot) && !excluded.Contains(m.Crucible.Node))
            .GroupBy(m => m.Crucible!.Node, StringComparer.Ordinal)
            .Select(g => g.MaxBy(m => m.Level)!)];
    }
}
