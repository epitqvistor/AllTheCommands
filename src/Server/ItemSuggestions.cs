using System;
using System.Collections.Generic;
using System.Linq;
using DualMod.AllTheCommands.Shared;

namespace DualMod.AllTheCommands.Server;

/// <summary>The values the window offers for /item.</summary>
public static class ItemSuggestions
{
    private const string IdPrefix = "Metadata/";

    /// <summary>Lists a base by its id where /item would not find it by its name. The command looks the uniques up first
    /// and takes any part of their name, so "Damnation" gives Eternal Damnation, not the divination card.</summary>
    /// <param name="values">The uniques by name with the detail "unique"; the bases by name with their id as the detail,
    /// or the other way round where names repeat.</param>
    public static IReadOnlyList<ValueOption> FindableByCommand(IReadOnlyList<ValueOption> values)
    {
        // One text with a name a line: a search in it is far cheaper than one in each of the 1400 names.
        string uniques = string.Join('\n', values.Where(v => v.Detail == "unique").Select(v => v.Value));
        return [.. values.Select(v => v.Detail.StartsWith(IdPrefix, StringComparison.Ordinal)
            && uniques.Contains(v.Value, StringComparison.OrdinalIgnoreCase)
                ? v with { Value = v.Detail, Detail = v.Value } : v)];
    }

    /// <summary>The name a value's row shows: the detail of one listed by its id.</summary>
    public static string Name(ValueOption option) =>
        option.Detail.Length > 0 && option.Value.StartsWith(IdPrefix, StringComparison.Ordinal) ? option.Detail : option.Value;
}
