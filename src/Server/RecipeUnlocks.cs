#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace DualMod.AllTheCommands.Server;

/// <summary>Pure rules of /recipes_unlock: which crafting bench recipes (RecipeUnlockDisplay RecipeId, league quest flags)
/// a scope covers. Campaign recipes are the ones whose UnlockArea is a campaign area (44 in 3.29, acts 2-10 and the
/// epilogue); <see cref="Scope.All"/> also takes the Labyrinth and map ones (130 in all).</summary>
public static class RecipeUnlocks
{
    public enum Scope { Campaign, All }

    /// <summary>No argument or <c>campaign</c> → Campaign, <c>all</c> → All, anything else → null.</summary>
    public static Scope? ParseScope(IReadOnlyList<string> args) => args.Count switch
    {
        0 => Scope.Campaign,
        1 when string.Equals(args[0], "campaign", StringComparison.OrdinalIgnoreCase) => Scope.Campaign,
        1 when string.Equals(args[0], "all", StringComparison.OrdinalIgnoreCase) => Scope.All,
        _ => null,
    };

    /// <summary>The distinct positive recipe ids of <paramref name="recipes"/> (RecipeId, UnlockArea Id) in the scope.</summary>
    public static IReadOnlyList<int> Select(IEnumerable<(int RecipeId, string? AreaId)> recipes, Scope scope) =>
        [.. recipes.Where(r => r.RecipeId > 0 && (scope == Scope.All || r.AreaId is { } area && CampaignReset.IsCampaignArea(area)))
            .Select(r => r.RecipeId).Distinct()];
}
