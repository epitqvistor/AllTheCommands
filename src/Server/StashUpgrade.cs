#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace DualMod.AllTheCommands.Server;

/// <summary>Which stash tabs /stash_upgrade turns into premium ones (StashUpgradeGatewayCommand.cs changes them).</summary>
public static class StashUpgrade
{
    /// <summary>StashType rows: 0 NormalStash, 1 PremiumStash; both 12 x 12, so the items keep their cells.</summary>
    public const byte Normal = 0, Premium = 1;

    /// <summary>A stash tab. <paramref name="Shown"/>: one the panel lists, not a removed tab or a page of a Map or Unique tab.</summary>
    public sealed record Tab(string Name, byte Type, bool Shown);

    /// <summary>What was asked for: every normal tab, the open one (<paramref name="Name"/> null) or those of a name.</summary>
    public sealed record Target(bool All, string? Name);

    /// <summary>/stash_upgrade [name | all]; a name may have spaces.</summary>
    public static Target Parse(IReadOnlyList<string> args)
    {
        string text = string.Join(' ', args).Trim();
        return text.Length == 0 ? new(false, null)
            : text.Equals("all", StringComparison.OrdinalIgnoreCase) ? new(true, null)
            : new(false, text);
    }

    /// <summary>The indexes of the normal tabs to upgrade; empty, and why, when there is none.</summary>
    public static IReadOnlyList<int> Select(IReadOnlyList<Tab> tabs, int openTab, Target target, out string? why)
    {
        why = null;
        List<int> shown = [.. Enumerable.Range(0, tabs.Count).Where(i => tabs[i].Shown)];
        List<int> asked = target.All ? shown
            : target.Name is { } name ? [.. shown.Where(i => tabs[i].Name.Trim().Equals(name, StringComparison.OrdinalIgnoreCase))]
            : [.. shown.Where(i => i == openTab)];
        List<int> normal = [.. asked.Where(i => tabs[i].Type == Normal)];
        if (normal.Count == 0)
            why = target.All ? "There is no normal tab left to upgrade."
                : asked.Count > 0 ? $"\"{tabs[asked[0]].Name}\" is not a normal tab: nothing to upgrade."
                : target.Name is { } missing ? $"No stash tab is called \"{missing}\"."
                : "Open the stash tab to upgrade first, or give its name.";
        return normal;
    }

    /// <summary>The starter tab names that would be left without a normal tab. Loading a stash, the server adds an empty
    /// normal tab for each starter name it finds no normal tab of, removed ones counted; a removed one is left for these.</summary>
    public static IReadOnlyList<string> NamesToKeep(IReadOnlyList<Tab> after, IEnumerable<string> starterNames) =>
        [.. starterNames.Where(name => !after.Any(t => t.Type == Normal && t.Name == name))];
}
