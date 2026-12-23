using DualMod.AllTheCommands.Shared;

namespace DualMod.AllTheCommands.Server;

/// <summary>
/// What the server half needs from the LocalExile Gateway. Implemented by the Roslyn entry point
/// (<c>AllTheCommandsLocalExileEntry.cs</c>), which compiles against the live Gateway, so this assembly stays testable.
/// </summary>
public interface ICommandHost
{
    /// <summary>Every chat command the player on this connection can type: the Gateway's own, then each module's and
    /// mod's, as a typed command finds them; null with an error when the player is not there.</summary>
    (IReadOnlyList<CommandInfo>? Commands, string? Error) GetCommands(string connectionId);

    /// <summary>The mod that added each command, by command name ignoring case; a command of the Gateway or a module has none.</summary>
    IReadOnlyDictionary<string, CommandMod> GetMods(string connectionId) => new Dictionary<string, CommandMod>();

    /// <summary>Runs one chat command line for the player on this connection, as if typed in chat, and returns the
    /// lines it replied with. Throws <see cref="InvalidOperationException"/> when the player is gone.</summary>
    Task<CommandRunResult> RunAsync(string connectionId, string commandLine, CancellationToken cancellationToken);

    /// <summary>Every completion value of an argument kind, or null for a kind the server does not know.</summary>
    IEnumerable<ValueOption>? GetValues(string kind);

    /// <summary>The same for a kind whose values are the player's own (their stash tabs).</summary>
    IEnumerable<ValueOption>? GetValues(string connectionId, string kind) => GetValues(kind);
}

/// <summary>What one command run did.</summary>
/// <param name="Handled">Whether the chat commands recognised the line.</param>
/// <param name="Replies">The lines the command replied with.</param>
public sealed record CommandRunResult(bool Handled, IReadOnlyList<string> Replies);
