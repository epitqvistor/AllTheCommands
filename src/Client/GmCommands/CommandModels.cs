using DualMod.AllTheCommands.Shared;
namespace DualMod.AllTheCommands.Client.GmCommands;

/// <summary>How a parameter is edited.</summary>
public enum ParamKind
{
    /// <summary>Free text (one or more words).</summary>
    Text,
    /// <summary>A whole number, optionally bounded.</summary>
    Number,
    /// <summary>One of fixed options (combo box).</summary>
    Choice,
    /// <summary>Free text with suggestions from a server catalog (item, monster, area, gem, stat, npc, quest_flag).</summary>
    Lookup,
}

/// <summary>One choice of a <see cref="ParamKind.Choice"/> parameter.</summary>
/// <param name="Display">What the combo box shows.</param>
/// <param name="Token">What goes into the command line; empty leaves the argument out.</param>
public sealed record ChoiceOption(string Display, string Token);

/// <summary>One argument of a command, in command-line order.</summary>
public sealed record ParamSpec(string Label, ParamKind Kind)
{
    /// <summary>Optional arguments may stay empty and are then left out.</summary>
    public bool Optional { get; init; }

    /// <summary>Short hint shown next to the label (for example "1-100" or "optional").</summary>
    public string? Hint { get; init; }

    /// <summary>The catalog of a <see cref="ParamKind.Lookup"/> parameter.</summary>
    public string? LookupKind { get; init; }

    /// <summary>The options of a <see cref="ParamKind.Choice"/> parameter; the first is the default.</summary>
    public IReadOnlyList<ChoiceOption> Choices { get; init; } = [];

    /// <summary>Glued to the previous argument with this text instead of a space (for example <c>@</c> in
    /// <c>/spawn_mob Zombie@68</c>).</summary>
    public string? JoinWithPrevious { get; init; }

    /// <summary>Inclusive bounds of a <see cref="ParamKind.Number"/> parameter.</summary>
    public int? Min { get; init; }

    /// <summary>Inclusive bounds of a <see cref="ParamKind.Number"/> parameter.</summary>
    public int? Max { get; init; }

    /// <summary>A lookup that takes several values separated by spaces: a picked suggestion is added to the text, and
    /// the last word is what is searched for.</summary>
    public bool Multiple { get; init; }

    /// <summary>For a lookup: the parameter whose text is the query while this one and the search box are empty, so
    /// the list shows only what goes with it (a timeless jewel's conquerors).</summary>
    public int? ScopeFrom { get; init; }

    /// <summary>Text put into the editor when the command is selected.</summary>
    public string? Default { get; init; }

    /// <summary>Most characters the editor takes. The command line as a whole must stay within
    /// <see cref="Shared.AllTheCommandsProtocol.MaxArgumentsLength"/>.</summary>
    public int MaxLength { get; init; } = DefaultMaxLength;

    /// <summary>Shows the whole text wrapped under the editor, with a character count: for long pasted values (item
    /// JSON) the one-line box cannot show. Only on a command's sole parameter, since the preview takes the space of the
    /// other parameter rows.</summary>
    public bool Preview { get; init; }

    public const int DefaultMaxLength = 200;

    public static ParamSpec Text(string label, bool optional = false, string? hint = null) =>
        new(label, ParamKind.Text) { Optional = optional, Hint = hint ?? (optional ? "optional" : null) };

    public static ParamSpec Number(string label, bool optional = false, int? min = null, int? max = null, string? hint = null) =>
        new(label, ParamKind.Number)
        {
            Optional = optional,
            Min = min,
            Max = max,
            Hint = hint ?? RangeHint(min, max, optional),
        };

    public static ParamSpec Lookup(string label, string kind, bool optional = false, string? hint = null) =>
        new(label, ParamKind.Lookup) { LookupKind = kind, Optional = optional, Hint = hint ?? (optional ? "optional" : "type to search") };

    public static ParamSpec Choice(string label, params ChoiceOption[] choices) =>
        new(label, ParamKind.Choice) { Choices = choices, Optional = choices.Any(c => c.Token.Length == 0) };

    /// <summary>A choice whose first option leaves the argument out.</summary>
    public static ParamSpec OptionalChoice(string label, string noneLabel, params string[] tokens) =>
        Choice(label, [new ChoiceOption(noneLabel, string.Empty), .. tokens.Select(t => new ChoiceOption(Capitalize(t), t))]) with { Hint = "optional" };

    /// <summary>A choice that always sends one of the tokens.</summary>
    public static ParamSpec RequiredChoice(string label, params string[] tokens) =>
        Choice(label, [.. tokens.Select(t => new ChoiceOption(Capitalize(t), t))]);

    private static string? RangeHint(int? min, int? max, bool optional)
    {
        string? range = (min, max) switch
        {
            ({ } a, { } b) => $"{a}-{b}",
            ({ } a, null) => $"{a} or more",
            (null, { } b) => $"up to {b}",
            _ => null,
        };
        return optional ? (range is null ? "optional" : $"{range}, optional") : range;
    }

    internal static string Capitalize(string token) =>
        token.Length == 0 ? token : char.ToUpperInvariant(token[0]) + token[1..];
}

/// <summary>Hand-written presentation of one GM command: where it is listed, how it is called and how it is edited.</summary>
public sealed record CommandMeta(string Category, string Title)
{
    /// <summary>One or two sentences; when null the usage line's own explanation is shown.</summary>
    public string? Description { get; init; }

    /// <summary>The arguments in order; null means "unknown": one free-text arguments box.</summary>
    public IReadOnlyList<ParamSpec>? Params { get; init; }

    /// <summary>Asks for a second click before running (it removes, resets or overwrites something).</summary>
    public bool Destructive { get; init; }

    /// <summary>
    /// A known pitfall shown under the parameters in the warning colour (and in the list tooltip): something the game
    /// does that looks like a bug but is not. Only for commands with at most <see cref="MaxParamsWithWarning"/>
    /// parameters, as it takes the place of the last two parameter rows.
    /// </summary>
    public string? Warning { get; init; }

    public const int MaxParamsWithWarning = 3;

    /// <summary>Extra check on the edited values, returning an error message or null.</summary>
    public Func<IReadOnlyList<string>, string?>? Validate { get; init; }

    /// <summary>Fills in values the player left empty before the line is built, for commands whose later arguments
    /// only count after earlier ones (positional optionals).</summary>
    public Func<IReadOnlyList<string>, IReadOnlyList<string>>? FillDefaults { get; init; }
}

/// <summary>A command the server reported, with its presentation.</summary>
public sealed record CommandEntry(
    string Name,
    string Usage,
    IReadOnlyList<string> ArgumentKinds,
    string Category,
    string Title,
    string Description,
    IReadOnlyList<ParamSpec> Params,
    bool Destructive,
    Func<IReadOnlyList<string>, string?>? Validate)
{
    /// <summary>Words always sent between the name and the values, for one form of a command (<c>next implicit</c>).</summary>
    public string Fixed { get; init; } = string.Empty;

    /// <summary>What tells the entry from every other one: the name, with more for the further forms of a command.</summary>
    public string Key { get; init; } = Name;

    /// <summary>What the list shows at the row's right end.</summary>
    public string Note { get; init; } = "/" + Name;

    /// <summary>The mod that added the command, for one in <see cref="CommandCatalog.Mods"/>; empty for the rest.</summary>
    public string Mod { get; init; } = string.Empty;

    /// <summary>See <see cref="CommandMeta.FillDefaults"/>.</summary>
    public Func<IReadOnlyList<string>, IReadOnlyList<string>>? FillDefaults { get; init; }

    /// <summary>A known pitfall to show with the command (see <see cref="CommandMeta.Warning"/>), or null.</summary>
    public string? Warning { get; init; }

    /// <summary>The usage without its explanation, e.g. <c>/item &lt;name&gt; [count]</c>.</summary>
    public string ShortUsage => UsageText.ShortUsage(Usage);

    /// <summary>Whether the command matches every word of a search query (name, title, category, description).</summary>
    /// <summary>How well the query matches the command, fzf style (see <see cref="FuzzySearch"/>), or null; an empty
    /// query matches every command.</summary>
    public int? Score(FuzzySearch search) => search.Score(Note, Title, Mod.Length > 0 ? $"{Category} {Mod}" : Category, Description);

    public bool Matches(string query) => Score(FuzzySearch.Parse(query)) is not null;
}
