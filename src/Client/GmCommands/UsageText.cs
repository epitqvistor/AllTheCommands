using System.Text;

namespace DualMod.AllTheCommands.Client.GmCommands;

/// <summary>What a piece of a usage line is, for colouring it.</summary>
public enum UsagePartKind { Command, Required, Optional, Text }

/// <summary>A piece of a usage line; the pieces of a line, joined, are the line.</summary>
public sealed record UsagePart(string Text, UsagePartKind Kind);

/// <summary>Reads the usage lines commands register (<c>/name args (explanation)</c>).</summary>
public static class UsageText
{
    /// <summary>
    /// A short usage cut into pieces: the leading <c>/word</c> is the command, a <c>&lt;...&gt;</c> is required, a
    /// <c>[...]</c> optional (brackets inside one stay in it), the rest text. An unclosed bracket runs to the end.
    /// </summary>
    public static IReadOnlyList<UsagePart> Parts(string usage)
    {
        var parts = new List<UsagePart>();
        int i = 0;
        if (usage.StartsWith('/'))
        {
            while (i < usage.Length && !char.IsWhiteSpace(usage[i])) i++;
            parts.Add(new UsagePart(usage[..i], UsagePartKind.Command));
        }
        var text = new StringBuilder();
        while (i < usage.Length)
        {
            char c = usage[i];
            if (c is not ('<' or '['))
            {
                text.Append(c);
                i++;
                continue;
            }
            if (text.Length > 0) { parts.Add(new UsagePart(text.ToString(), UsagePartKind.Text)); text.Clear(); }
            int depth = 0, start = i;
            for (; i < usage.Length; i++)
            {
                if (usage[i] is '<' or '[') depth++;
                else if (usage[i] is '>' or ']' && --depth == 0) { i++; break; }
            }
            parts.Add(new UsagePart(usage[start..i], c == '<' ? UsagePartKind.Required : UsagePartKind.Optional));
        }
        if (text.Length > 0) parts.Add(new UsagePart(text.ToString(), UsagePartKind.Text));
        return parts;
    }

    /// <summary>The usage to show in <paramref name="chars"/> characters: the server's, or when that is longer one
    /// written from the parameters (<c>/item &lt;item&gt; [count]</c>).</summary>
    public static string Shown(CommandEntry entry, int chars) =>
        entry.ShortUsage.Length <= chars || entry.Params.Count == 0 ? entry.ShortUsage
        : string.Join(' ', [$"/{entry.Name}", .. entry.Fixed.Length > 0 ? new[] { entry.Fixed } : [], .. entry.Params.Select(p => p.Label.ToLowerInvariant()).Zip(entry.Params,
            (label, p) => p.Optional ? $"[{label}]" : $"<{label}>")]);

    /// <summary>The usage without its " (explanation)".</summary>
    public static string ShortUsage(string usage)
    {
        int i = ExplanationStart(usage);
        return (i < 0 ? usage : usage[..i]).Trim();
    }

    /// <summary>The explanation in the usage's trailing parentheses, without a leading "dev: ", sentence-cased; empty when none.</summary>
    public static string Explanation(string usage)
    {
        int i = ExplanationStart(usage);
        if (i < 0) return string.Empty;
        string text = usage[(i + 2)..].Trim();
        if (text.EndsWith(')')) text = text[..^1];
        if (text.StartsWith("dev:", StringComparison.OrdinalIgnoreCase)) text = text[4..].TrimStart();
        if (text.Length == 0) return text;
        text = char.ToUpperInvariant(text[0]) + text[1..];
        return text.EndsWith('.') ? text : text + ".";
    }

    /// <summary>A readable title from a command name: <c>add_passive_points</c> → "Add Passive Points".</summary>
    public static string TitleFromName(string name)
    {
        var sb = new StringBuilder();
        foreach (string part in name.Split('_', StringSplitOptions.RemoveEmptyEntries))
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(part.ToLowerInvariant() switch
            {
                "xp" => "XP",
                "aoe" => "AoE",
                "npc" => "NPC",
                "npcs" => "NPCs",
                "wp" => "Waypoint",
                "tp" => "Teleport",
                "ui" => "UI",
                "ai" => "AI",
                _ => char.ToUpperInvariant(part[0]) + part[1..],
            });
        }
        return sb.ToString();
    }

    /// <summary>Splits text into at most <paramref name="maxLines"/> lines of about <paramref name="width"/> characters,
    /// breaking between words; the last line ends with "..." when text was left out.</summary>
    public static IReadOnlyList<string> Wrap(string text, int width, int maxLines)
    {
        var lines = new List<string>();
        var line = new StringBuilder();
        string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int consumed = 0;
        foreach (string word in words)
        {
            if (line.Length > 0 && line.Length + 1 + word.Length > width)
            {
                lines.Add(line.ToString());
                line.Clear();
                if (lines.Count == maxLines) break;
            }
            if (line.Length > 0) line.Append(' ');
            line.Append(word);
            consumed++;
        }
        if (lines.Count < maxLines && line.Length > 0)
            lines.Add(line.ToString());
        if (consumed < words.Length && lines.Count > 0)
        {
            string last = lines[^1];
            lines[^1] = (last.Length > width - 3 ? last[..Math.Max(0, width - 3)] : last).TrimEnd() + "...";
        }
        return lines;
    }

    private static int ExplanationStart(string usage) => usage.IndexOf(" (", StringComparison.Ordinal);
}
