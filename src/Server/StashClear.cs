#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace DualMod.AllTheCommands.Server;

/// <summary>Which stash tabs /stash_clear empties (StashClearGatewayCommand.cs empties them): every tab of a kind, or those
/// of a name.</summary>
public static class StashClear
{
    /// <summary>A stash tab. <paramref name="Shown"/>: one the panel lists. <paramref name="PageOf"/>: the tab this one is a
    /// hidden page of (Map, Unique and Breach tabs keep their items on such pages), or -1.</summary>
    public sealed record Tab(string Name, byte Type, bool Shown, int PageOf, int Items);

    /// <summary>What was asked for; both null when nothing was.</summary>
    public sealed record Target(StashAdd.Kind? Kind, string? Name);

    public const string Undo = "undo";
    const string TabWord = "tab ";

    public static bool IsUndo(IReadOnlyList<string> args) => args.Count == 1 && Same(args[0], Undo);

    /// <summary>/stash_clear &lt;kind | tab name&gt;. A kind's word alone is the kind, also where a tab is called
    /// "Currency": "tab Currency" is the tab of that name.</summary>
    public static Target Parse(IReadOnlyList<string> args, IReadOnlyList<Tab> tabs)
    {
        string text = Words(string.Join(' ', args));
        if (text.Length == 0) return new(null, null);
        if (StashAdd.Kinds.FirstOrDefault(k => Same(k.Token, text)) is { } kind) return new(kind, null);
        bool named = text.StartsWith(TabWord, StringComparison.OrdinalIgnoreCase);
        string rest = named ? text[TabWord.Length..] : text;
        return new(null, named && !Has(rest) && Has(text) ? text : rest);

        bool Has(string name) => tabs.Any(t => t.Shown && Same(Words(t.Name), name));
    }

    /// <summary>The indexes to empty, the shown tabs and their pages; none, and why, when there is nothing to empty.</summary>
    public static IReadOnlyList<int> Select(IReadOnlyList<Tab> tabs, Target target, out string? why)
    {
        why = null;
        HashSet<int> asked = [.. Enumerable.Range(0, tabs.Count).Where(i => tabs[i].Shown &&
            (target.Kind is { } kind ? tabs[i].Type == kind.Type : target.Name is { } name && Same(Words(tabs[i].Name), name)))];
        List<int> all = [.. Enumerable.Range(0, tabs.Count).Where(i => asked.Contains(i) || asked.Contains(tabs[i].PageOf))];
        string what = target.Kind is { } k ? $"{k.Token} tab" : $"tab called \"{target.Name}\"";
        if (target is { Kind: null, Name: null })
            why = $"Which tabs? /stash_clear <kind | tab name>. Kinds: {string.Join(", ", StashAdd.Kinds.Select(x => x.Token))}.";
        else if (asked.Count == 0) why = $"The stash has no {what}.";
        else if (all.Sum(i => tabs[i].Items) == 0) why = $"The {what} is empty already.";
        return why is null ? all : [];
    }

    /// <summary>The window's pick list: undo when there is something to put back, then the kinds and the tabs that hold
    /// items.</summary>
    public static IReadOnlyList<(string Value, string Detail)> Choices(IReadOnlyList<Tab> tabs, int undoItems)
    {
        List<(string, string)> choices = [];
        if (undoItems > 0) choices.Add((Undo, $"put back {Count(undoItems, "item")}"));
        foreach (var kind in StashAdd.Kinds)
            Add(kind.Token, new(kind, null), n => $"every {kind.Token} tab ({n})");
        foreach (string name in tabs.Where(t => t.Shown).Select(t => Words(t.Name)).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
            Add(TabWord + name, new(null, name), n => Count(n, "tab"));
        return choices;

        void Add(string value, Target target, Func<int, string> which)
        {
            var chosen = Select(tabs, target, out _);
            if (chosen.Count > 0) choices.Add((value, $"{which(chosen.Count(i => tabs[i].Shown))}, {Count(chosen.Sum(i => tabs[i].Items), "item")}"));
        }
    }

    public static string Count(int n, string what) => $"{n:N0} {what}{(n == 1 ? "" : "s")}";

    static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    static string Words(string name) => string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
