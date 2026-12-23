namespace DualMod.AllTheCommands.Server;

/// <summary>The mod a chat command comes from.</summary>
/// <param name="Id">Its folder's id.</param>
/// <param name="Name">Its display name.</param>
public sealed record CommandMod(string Id, string Name);

/// <summary>Finds who added each chat command, from the command table as it stood after each subscriber.</summary>
public static class CommandOwners
{
    /// <param name="steps">Each subscriber in the order they run, with every command's usage by name after it ran.</param>
    /// <param name="final">The usages of the table a typed command gets. A command that reads differently there was
    /// registered by someone else (the Gateway's own come first), so it is left out.</param>
    /// <returns>The owner by command name, ignoring case.</returns>
    public static IReadOnlyDictionary<string, string> Of(
        IReadOnlyList<(string Owner, IReadOnlyDictionary<string, string> After)> steps, IReadOnlyDictionary<string, string> final)
    {
        ArgumentNullException.ThrowIfNull(steps);
        ArgumentNullException.ThrowIfNull(final);
        var last = new Dictionary<string, (string Usage, string Owner)>(StringComparer.OrdinalIgnoreCase);
        foreach (var (owner, after) in steps)
            foreach (var (name, usage) in after)
                if (!last.TryGetValue(name, out var known) || known.Usage != usage)
                    last[name] = (usage, owner);

        var owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, usage) in final)
            if (last.TryGetValue(name, out var known) && known.Usage == usage)
                owners[name] = known.Owner;
        return owners;
    }
}
