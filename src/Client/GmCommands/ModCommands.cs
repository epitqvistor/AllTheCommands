using DualMod.AllTheCommands.Shared;

namespace DualMod.AllTheCommands.Client.GmCommands;

/// <summary>
/// The <see cref="CommandCatalog.Mods"/> category: what every mod but GM Commands and this one adds and
/// <see cref="CommandCatalog"/> does not describe, by mod, with a row per form of its usage (<see cref="UsageForms"/>).
/// </summary>
public static class ModCommands
{
    /// <summary>These mods' commands are the other categories'.</summary>
    private static readonly string[] OwnMods = ["gm-commands", AllTheCommandsProtocol.ModId];

    /// <summary>Whether the category lists the command: another mod's, and not described by hand.</summary>
    public static bool IsListed(CommandInfo command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return command.ModId.Length > 0 && !OwnMods.Contains(command.ModId, StringComparer.OrdinalIgnoreCase)
            && !CommandCatalog.IsDescribed(command.Name);
    }

    /// <summary>The entries, sorted by mod, then as the server lists the commands and the usage its forms.</summary>
    public static IReadOnlyList<CommandEntry> Build(IEnumerable<CommandInfo> commands)
    {
        List<CommandInfo> mods = [.. commands.Where(IsListed)];
        var shared = mods.GroupBy(c => NameOf(c), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Select(c => c.ModId).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
            .Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. mods
            .Select(c => (Command: c, Mod: shared.Contains(NameOf(c)) ? $"{NameOf(c)} ({c.ModId})" : NameOf(c)))
            .OrderBy(x => x.Mod, StringComparer.OrdinalIgnoreCase)
            .SelectMany(x => Entries(x.Command, x.Mod))];
    }

    private static string NameOf(CommandInfo command) => command.ModName.Length > 0 ? command.ModName : command.ModId;

    private static IEnumerable<CommandEntry> Entries(CommandInfo command, string mod)
    {
        string title = UsageText.TitleFromName(command.Name);
        IReadOnlyList<UsageForm> forms = UsageForms.Read(command.Name, command.Usage, command.ArgumentKinds);
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (UsageForm form in forms)
        {
            // Forms can differ only in their arguments (/tp <x> <y> | <id>).
            int number = seen[form.Fixed] = seen.GetValueOrDefault(form.Fixed) + 1;
            string key = form.Fixed.Length == 0 ? command.Name : $"{command.Name} {form.Fixed}";
            yield return new CommandEntry(command.Name, form.Usage, command.ArgumentKinds, CommandCatalog.Mods,
                form.Fixed.Length == 0 ? title : $"{title} {UsageText.TitleFromName(form.Fixed.Replace(' ', '_'))}",
                form.Explanation.Length > 0 ? form.Explanation : form.Usage, form.Params, Destructive: false, Validate: null)
            {
                Mod = mod,
                Fixed = form.Fixed,
                Key = number == 1 ? key : $"{key} #{number}",
                Note = form.Usage,
            };
        }

        // The usage was written for people and may have been misread: any arguments can still be typed.
        if (!TakesAnything(command, forms))
            yield return new CommandEntry(command.Name, command.Usage, command.ArgumentKinds, CommandCatalog.Mods, $"{title}: own arguments", command.Usage,
                [ParamSpec.Text("Arguments", optional: true) with { MaxLength = CommandCatalog.ItemJsonMaxLength }], Destructive: false, Validate: null)
            {
                // The plain name when no form has it, so a favourite saved before 2.20.0 still opens something.
                Key = seen.ContainsKey(string.Empty) ? command.Name + " *" : command.Name,
                Mod = mod,
                Note = $"/{command.Name} ...",
            };
    }

    /// <summary>Whether the command's one form already sends any arguments it could take: the usage is only the name,
    /// boxes for free text and an explanation. Fixed words, a choice or a number may be a misreading.</summary>
    private static bool TakesAnything(CommandInfo command, IReadOnlyList<UsageForm> forms)
    {
        if (forms.Count != 1 || forms[0].Fixed.Length > 0 || forms[0].Params.Any(p => p.Kind is not (ParamKind.Text or ParamKind.Lookup)))
            return false;
        string usage = CommandLineBuilder.Normalize(command.Usage);
        if (!usage.StartsWith(forms[0].Usage, StringComparison.OrdinalIgnoreCase)) return false;
        string rest = usage[forms[0].Usage.Length..].Trim();
        return rest.Length == 0 || rest.StartsWith('(') && rest.EndsWith(')') && !rest.Contains("/" + command.Name, StringComparison.OrdinalIgnoreCase);
    }
}
