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

    /// <summary>What was asked for: every tab that can become <paramref name="Type"/>, or those of a name; with neither
    /// (<paramref name="Name"/> null) nothing is chosen: the server does not know which tab the panel shows, since the
    /// client reports a tab only the first time it loads it.</summary>
    public sealed record Target(byte Type, bool All, string? Name);

    /// <summary>/stash_upgrade [premium | quad] [name | all], premium when left out; a name may have spaces. A
    /// first word premium or quad is the kind, as the window sends it, also where a tab is called "Quad 3"; it is part of
    /// the name only when no tab has the rest as its name but one has the whole.</summary>
    public static Target Parse(IReadOnlyList<string> args, IReadOnlyList<Tab> tabs)
    {
        string text = string.Join(' ', args).Trim(), rest = text;
        byte type = Premium;
        if (args.Count > 0 && KindOf(args[0]) is { } kind)
        {
            rest = string.Join(' ', args.Skip(1)).Trim();
            if (rest.Length > 0 && !IsAll(rest) && !Has(rest) && Has(text)) rest = text;
            else type = kind;
        }
        return rest.Length == 0 ? new(type, false, null) : IsAll(rest) ? new(type, true, null) : new(type, false, rest);

        bool Has(string name) => tabs.Any(t => t.Shown && Named(t, name));
    }

    /// <summary>Whether the kind asked for is quad: known before the tabs are read.</summary>
    public static bool MayBeQuad(IReadOnlyList<string> args) => args.Count > 0 && KindOf(args[0]) == Quad;

    public static string KindName(byte type) => type == Quad ? "quad" : "premium";

    static byte? KindOf(string word) => word.Trim().ToLowerInvariant() switch { "premium" => Premium, "quad" => Quad, _ => null };

    static bool IsAll(string text) => text.Equals("all", StringComparison.OrdinalIgnoreCase);

    static bool Named(Tab tab, string name) => Words(tab.Name).Equals(Words(name), StringComparison.OrdinalIgnoreCase);

    /// <summary>A name as a chat line carries it: single spaces.</summary>
    static string Words(string name) => string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    static string KindOfTab(byte type) => type == Normal ? "normal" : "premium";

    /// <summary>The window's pick list: "all", then each name a tab that can still be upgraded has.</summary>
    public static IReadOnlyList<(string Value, string Detail)> Choices(IReadOnlyList<Tab> tabs)
    {
        var names = tabs.Where(t => t.Shown && (t.Type is Normal or Premium) && Words(t.Name).Length > 0)
            .GroupBy(t => Words(t.Name), StringComparer.OrdinalIgnoreCase)
            .Select(g => (g.Key, string.Join(", ", g.GroupBy(t => t.Type).OrderBy(k => k.Key)
                .Select(k => k.Count() > 1 ? $"{k.Count()} {KindOfTab(k.Key)} tabs" : KindOfTab(k.Key))))).ToList();
        return names.Count == 0 ? [] : [("all", "every tab that can be upgraded"), .. names];
    }

    /// <summary>The indexes of the tabs to upgrade, normal ones or for quad also premium ones; empty, and why, when there is
    /// none.</summary>
    public static IReadOnlyList<int> Select(IReadOnlyList<Tab> tabs, Target target, out string? why)
    {
        why = null;
        List<int> shown = [.. Enumerable.Range(0, tabs.Count).Where(i => tabs[i].Shown)];
        List<int> asked = target.All ? shown
            : target.Name is { } name ? [.. shown.Where(i => Named(tabs[i], name))]
            : [];
        string from = target.Type == Quad ? "normal or premium" : "normal";
        List<int> chosen = [.. asked.Where(i => tabs[i].Type == Normal || target.Type == Quad && tabs[i].Type == Premium)];
        if (chosen.Count == 0)
            why = target.All ? $"There is no {from} tab left to upgrade."
                : asked.Count > 0 && target.Type == Premium && tabs[asked[0]].Type == Premium
                    ? $"\"{tabs[asked[0]].Name}\" is premium already. To make it quad, choose Quad: /stash_upgrade quad {Words(tabs[asked[0]].Name)}"
                : asked.Count > 0 ? $"\"{tabs[asked[0]].Name}\" is not a {from} tab: nothing to upgrade."
                : target.Name is { } missing ? $"No stash tab is called \"{missing}\"."
                : $"Which tab? Add its name, or all: /stash_upgrade {KindName(target.Type)} <tab name | all>.";
        return chosen;
    }

    /// <summary>The starter tab names that would be left without a normal tab. Loading a stash, the server adds an empty
    /// normal tab for each starter name it finds no normal tab of, removed ones counted; a removed one is left for these.</summary>
    public static IReadOnlyList<string> NamesToKeep(IReadOnlyList<Tab> after, IEnumerable<string> starterNames) =>
        [.. starterNames.Where(name => !after.Any(t => t.Type == Normal && t.Name == name))];
}
