using System.Globalization;
using System.Text.RegularExpressions;

namespace DualMod.AllTheCommands.Client.GmCommands;

/// <summary>One way to call a command, read from its usage line.</summary>
/// <param name="Fixed">The words after the name, sent as they are (<c>next implicit</c>); may be empty.</param>
/// <param name="Params">The arguments after them.</param>
/// <param name="Explanation">What the usage says about it, sentence-cased; may be empty.</param>
/// <param name="Usage">Its own line, the name included, without the explanation.</param>
public sealed record UsageForm(string Fixed, IReadOnlyList<ParamSpec> Params, string Explanation, string Usage);

/// <summary>
/// Reads the forms of a command nobody described by hand from the usage line it registered, for example
/// <c>/exciting (the chances) | /exciting next implicit [1-3] | empowered (the next drop)</c>. The line is written for
/// people, so what cannot be read becomes a free-text box; it never throws.
/// </summary>
public static partial class UsageForms
{
    /// <param name="argumentKinds">What each leading argument names, as the server registered it.</param>
    public static IReadOnlyList<UsageForm> Read(string name, string usage, IReadOnlyList<string> argumentKinds)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(usage);
        ArgumentNullException.ThrowIfNull(argumentKinds);

        string command = "/" + name;
        usage = CommandLineBuilder.Normalize(usage);
        var forms = new List<UsageForm>();
        string[] before = []; // the fixed words of the form before
        foreach (string part in Split(usage))
        {
            string text = UsageText.ShortUsage(" " + part), explanation = UsageText.Explanation(" " + part);
            bool whole = text.Equals(command, StringComparison.OrdinalIgnoreCase)
                || text.StartsWith(command + " ", StringComparison.OrdinalIgnoreCase);
            if (whole) text = text[command.Length..].Trim();
            if (!whole && text.Length == 0) continue;
            if (!whole && forms.Count == 0)
            {
                // Not a usage of this command (a sentence, another name): its words are not arguments.
                forms.Add(new UsageForm(string.Empty, [], part, command));
                continue;
            }

            List<string> tokens = Tokens(text);
            string[] words = [.. tokens.TakeWhile(t => !IsArgument(t))];
            // "next implicit [1-3] | empowered": the piece takes the place of the last fixed word before it.
            if (!whole && forms.Count > 0 && before.Length > 0) words = [.. before[..^1], .. words];
            before = words;

            string arguments = string.Join(' ', tokens.SkipWhile(t => !IsArgument(t)));
            string line = string.Join(' ', words.Prepend(command).Append(arguments).Where(s => s.Length > 0));
            forms.Add(new UsageForm(string.Join(' ', words), Params(tokens), explanation, line));
        }
        if (forms.Count == 0) return [new UsageForm(string.Empty, [], string.Empty, command)];

        // One explanation at the end speaks for the forms before it.
        for (int i = forms.Count - 2; i >= 0; i--)
            if (forms[i].Explanation.Length == 0) forms[i] = forms[i] with { Explanation = forms[i + 1].Explanation };

        // The server's argument kinds count from the first argument, so they only fit a command with one form.
        if (forms.Count == 1 && forms[0] is { Fixed.Length: 0, Params.Count: > 0 } only && only.Params[0] is { Kind: ParamKind.Text } first
            && argumentKinds.Count > 0 && argumentKinds[0] is { Length: > 0 } kind)
            forms[0] = only with { Params = [ParamSpec.Lookup(first.Label, kind, first.Optional), .. only.Params.Skip(1)] };
        return forms;
    }

    /// <summary>The usage cut at each <c>|</c> outside brackets and parentheses.</summary>
    private static IEnumerable<string> Split(string usage)
    {
        int depth = 0, start = 0;
        for (int i = 0; i < usage.Length; i++)
        {
            if (usage[i] is '<' or '[' or '(') depth++;
            else if (usage[i] is '>' or ']' or ')') depth = Math.Max(0, depth - 1);
            else if (usage[i] == '|' && depth == 0)
            {
                yield return usage[start..i].Trim();
                start = i + 1;
            }
        }
        yield return usage[start..].Trim();
    }

    /// <summary>The words and the bracketed arguments, each argument whole.</summary>
    private static List<string> Tokens(string text)
    {
        var tokens = new List<string>();
        for (int i = 0; i < text.Length;)
        {
            if (char.IsWhiteSpace(text[i])) { i++; continue; }
            int start = i, depth = 0;
            for (; i < text.Length && (depth > 0 || !char.IsWhiteSpace(text[i])); i++)
            {
                if (text[i] is '<' or '[') depth++;
                else if (text[i] is '>' or ']') depth = Math.Max(0, depth - 1);
            }
            tokens.Add(text[start..i]);
        }
        return tokens;
    }

    private static bool IsArgument(string token) => token.IndexOfAny(['<', '[', '>', ']']) >= 0;

    private static IReadOnlyList<ParamSpec> Params(List<string> tokens)
    {
        List<string> arguments = [.. tokens.SkipWhile(t => !IsArgument(t))];
        if (arguments.Count == 0) return [];
        var specs = arguments.Select(Argument).ToList();
        return specs.Count <= CommandDetailView.SlotCount && !specs.Contains(null)
            ? [.. specs.OfType<ParamSpec>()]
            : [Text("Arguments", optional: arguments.All(a => a.StartsWith('[')))];
    }

    /// <summary>The editor for one <c>&lt;...&gt;</c> or <c>[...]</c>; null for anything else, brackets inside included.</summary>
    private static ParamSpec? Argument(string token)
    {
        if (token.Length < 3 || !(token[0] == '<' && token[^1] == '>' || token[0] == '[' && token[^1] == ']')) return null;
        string inside = token[1..^1].Trim();
        if (inside.Length == 0 || IsArgument(inside)) return null;
        bool optional = token[0] == '[';

        string[] options = [.. inside.Split('|').Select(o => o.Trim())];
        if (options.Length > 1 && options.All(o => o.Length > 0 && !o.Any(char.IsWhiteSpace)))
            return optional ? ParamSpec.OptionalChoice("Option", "None", options) : ParamSpec.RequiredChoice("Option", options);

        if (Range().Match(inside) is { Success: true } range
            && int.TryParse(range.Groups[2].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int min)
            && int.TryParse(range.Groups[3].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int max) && min < max)
            return ParamSpec.Number(range.Groups[1].Value.Trim() is { Length: > 0 } label ? ParamSpec.Capitalize(label) : "Number", optional, min, max);

        return Text(ParamSpec.Capitalize(inside), optional);
    }

    /// <summary>With room for a pasted link or build code.</summary>
    private static ParamSpec Text(string label, bool optional) =>
        ParamSpec.Text(label, optional) with { MaxLength = CommandCatalog.ItemJsonMaxLength };

    /// <summary><c>1-3</c>, or with a name before it: <c>tree 1-3</c>.</summary>
    [GeneratedRegex(@"^(.*?)\s*\b(\d+)\s*-\s*(\d+)$")]
    private static partial Regex Range();
}
