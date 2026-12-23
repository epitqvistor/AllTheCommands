#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace DualMod.AllTheCommands.Server;

/// <summary>Which stash tabs /stash_upgrade turns into premium or quad ones (StashUpgradeGatewayCommand.cs changes them).</summary>
public static class StashUpgrade
{
    /// <summary>StashType rows: 0 NormalStash and 1 PremiumStash, both 12 x 12, and 7 QuadStash, 24 x 24: the items keep
    /// their cells, in a quad tab in its top left quarter.</summary>
    public const byte Normal = 0, Premium = 1, Quad = 7;

    /// <summary>A stash tab. <paramref name="Shown"/>: one the panel lists, not a removed tab or a page of a Map or Unique tab.</summary>
    public sealed record Tab(string Name, byte Type, bool Shown);

    /// <summary>What was asked for: every tab that can become <paramref name="Type"/>, the open one (<paramref name="Name"/>
    /// null) or those of a name.</summary>
    public sealed record Target(byte Type, bool All, string? Name);

    /// <summary>/stash_upgrade [premium | quad] [name | all], premium when left out; a name may have spaces. A tab whose
    /// whole name was typed ("Premium 1") is meant before a kind and a shorter name ("1").</summary>
    public static Target Parse(IReadOnlyList<string> args, IReadOnlyList<Tab> tabs)
    {
        string text = string.Join(' ', args).Trim(), rest = text;
        byte type = Premium;
        if (args.Count > 0 && KindOf(args[0]) is { } kind)
        {
            rest = string.Join(' ', args.Skip(1)).Trim();
            if (rest.Length > 0 && !IsAll(rest) && tabs.Any(t => t.Shown && Named(t, text))) rest = text;
            else type = kind;
        }
        return rest.Length == 0 ? new(type, false, null) : IsAll(rest) ? new(type, true, null) : new(type, false, rest);
    }

    /// <summary>Whether the kind asked for is quad: known before the tabs are read.</summary>
    public static bool MayBeQuad(IReadOnlyList<string> args) => args.Count > 0 && KindOf(args[0]) == Quad;

    public static string KindName(byte type) => type == Quad ? "quad" : "premium";

    static byte? KindOf(string word) => word.Trim().ToLowerInvariant() switch { "premium" => Premium, "quad" => Quad, _ => null };

    static bool IsAll(string text) => text.Equals("all", StringComparison.OrdinalIgnoreCase);

    static bool Named(Tab tab, string name) => tab.Name.Trim().Equals(name, StringComparison.OrdinalIgnoreCase);

    /// <summary>The indexes of the tabs to upgrade, normal ones or for quad also premium ones; empty, and why, when there is
    /// none.</summary>
    public static IReadOnlyList<int> Select(IReadOnlyList<Tab> tabs, int openTab, Target target, out string? why)
    {
        why = null;
        List<int> shown = [.. Enumerable.Range(0, tabs.Count).Where(i => tabs[i].Shown)];
        List<int> asked = target.All ? shown
            : target.Name is { } name ? [.. shown.Where(i => Named(tabs[i], name))]
            : [.. shown.Where(i => i == openTab)];
        string from = target.Type == Quad ? "normal or premium" : "normal";
        List<int> chosen = [.. asked.Where(i => tabs[i].Type == Normal || target.Type == Quad && tabs[i].Type == Premium)];
        if (chosen.Count == 0)
            why = target.All ? $"There is no {from} tab left to upgrade."
                : asked.Count > 0 ? $"\"{tabs[asked[0]].Name}\" is not a {from} tab: nothing to upgrade."
                : target.Name is { } missing ? $"No stash tab is called \"{missing}\"."
                : "Open the stash tab to upgrade first, or give its name.";
        return chosen;
    }

    /// <summary>The starter tab names that would be left without a normal tab. Loading a stash, the server adds an empty
    /// normal tab for each starter name it finds no normal tab of, removed ones counted; a removed one is left for these.</summary>
    public static IReadOnlyList<string> NamesToKeep(IReadOnlyList<Tab> after, IEnumerable<string> starterNames) =>
        [.. starterNames.Where(name => !after.Any(t => t.Type == Normal && t.Name == name))];
}
