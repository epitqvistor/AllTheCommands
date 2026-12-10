namespace DualMod.AllTheCommands.Shared;

/// <summary>
/// The rules for choosing a unique's affixes in the roll editor, shared by the window (checked before sending) and the
/// server (checked before building): a row changes only to one of its own options, and no affix is chosen twice.
/// </summary>
public static class RollChoices
{
    /// <summary>The first pool holding <paramref name="modId"/>, or null when the modifier is fixed.</summary>
    public static IReadOnlyList<string>? PoolOf(string modId, IEnumerable<IReadOnlyList<string>> pools) =>
        pools.FirstOrDefault(pool => pool.Any(id => ModOf(id) == modId));

    /// <summary>
    /// The value a variant mod is pinned to: only when every variant using that mod gives the same value. A mod several
    /// variants share with different values (Thread of Hope's ring sizes 1-4) is not pinned: <see cref="VariantIds"/> gives
    /// it an option per value.
    /// </summary>
    public static IReadOnlyDictionary<string, int> FixedValues(IEnumerable<(string ModId, int? Value)> variants) =>
        variants.GroupBy(v => v.ModId, StringComparer.Ordinal)
            .Where(g => g.All(v => v.Value is not null) && g.Select(v => v.Value).Distinct().Count() == 1)
            .ToDictionary(g => g.Key, g => g.First().Value!.Value, StringComparer.Ordinal);

    /// <summary>
    /// The option ids of a jewel's variants, in order: the Mods Id, or "Mods Id=value" for a mod several variants share
    /// with different values (Thread of Hope's Small, Medium, Large and Very Large rings), so each is its own option.
    /// </summary>
    public static IReadOnlyList<string> VariantIds(IReadOnlyList<(string ModId, int? Value)> variants)
    {
        var shared = variants.Where(v => v.Value is not null).GroupBy(v => v.ModId, StringComparer.Ordinal)
            .Where(g => g.Select(v => v.Value).Distinct().Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        return [.. variants.Select(v => v.Value is int value && shared.Contains(v.ModId)
            ? v.ModId + "=" + value.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : v.ModId).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>The Mods Id of an option id: the part before a <see cref="VariantIds"/> value.</summary>
    public static string ModOf(string id) => id.IndexOf('=') is var at and > 0 ? id[..at] : id;

    /// <summary>The value in a <see cref="VariantIds"/> option id, or null when it has none.</summary>
    public static int? ValueOf(string id) =>
        id.IndexOf('=') is var at and > 0 && int.TryParse(id.AsSpan(at + 1), System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out int value) ? value : null;

    /// <summary>The option id of a Forbidden Flame or Flesh notable: the same modifier, its value the notable's graph id.</summary>
    public static string NotableId(int graph) => "#" + graph.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The graph id in a <see cref="NotableId"/>, or null for a Mods Id.</summary>
    public static int? NotableOf(string id) =>
        id.StartsWith('#') && int.TryParse(id.AsSpan(1), System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out int graph) ? graph : null;

    /// <summary>The affix of each row: the chosen one where there is one, else the rolled one.</summary>
    public static IReadOnlyList<string> Effective(IReadOnlyList<string> rolled, IReadOnlyList<string?>? chosen) =>
        [.. rolled.Select((id, i) => chosen is not null && i < chosen.Count && chosen[i] is { } pick ? pick : id)];

    /// <summary>Null when the choices are valid; otherwise what is wrong.</summary>
    /// <param name="rolled">The rolled affix of each row.</param>
    /// <param name="chosen">The chosen affix of each row (null: keep), or null for no choices.</param>
    /// <param name="options">The affixes each row can have, or null for a fixed row.</param>
    public static string? Validate(IReadOnlyList<string> rolled, IReadOnlyList<string?>? chosen,
        IReadOnlyList<IReadOnlyList<string>?> options)
    {
        if (chosen is null)
            return null;
        if (chosen.Count != rolled.Count)
            return "The modifiers changed; pick the unique again.";

        for (int i = 0; i < rolled.Count; i++)
        {
            if (chosen[i] is not { } pick || pick == rolled[i])
                continue;
            if (i >= options.Count || options[i] is not { } allowed || !allowed.Contains(pick, StringComparer.Ordinal))
                return $"{pick} is not an affix this row can have.";
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < rolled.Count; i++)
        {
            if (i >= options.Count || options[i] is null)
                continue;
            string id = chosen[i] ?? rolled[i];
            if (!seen.Add(id))
                return $"{id} is chosen twice.";
        }
        return null;
    }
}
