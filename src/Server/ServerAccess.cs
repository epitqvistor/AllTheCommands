using System.Collections.Frozen;
using DualMod.AllTheCommands.Shared;

namespace DualMod.AllTheCommands.Server;

/// <summary>Every request handler of the server half, named after its request record (<c>FbBuildRequest</c> is
/// <see cref="FbBuild"/>), plus <see cref="FbBuildFree"/>, a free-mode build, and this mod's own chat commands
/// (<see cref="Voidstones"/>, <see cref="AtlasAll"/>, <see cref="AutoDoors"/>, <see cref="ShroudWalker"/>, <see cref="WaypointsReset"/>, <see cref="QuestsReset"/>, <see cref="RecipesUnlock"/>, <see cref="Wombgifts"/>, <see cref="Hiveblood"/>, <see cref="StashUpgrade"/>, <see cref="StashClear"/>, <see cref="Dust"/>), typed or run from the window.</summary>
public enum Handler
{
    Catalog, Values, Execute, Rolls, RollsBuild,
    FbClasses, FbBases, FbUniques, FbBaseDetail, FbUniqueDetail, FbMods, FbModLookup, FbModText, FbItemText, FbHeldItem, FbImport, FbBuild, FbBuildFree,
    Voidstones, AtlasAll, AutoDoors, ShroudWalker, WaypointsReset, QuestsReset, RecipesUnlock, Wombgifts, Hiveblood, StashUpgrade, StashClear, Dust,
}

/// <summary>
/// Who may use each handler: a player may do from the window only what they could type in chat. LocalExile has no
/// permission model of its own, so the player's chat command table (<see cref="ICommandHost.GetCommands"/>) is the gate:
/// each handler needs the chat command in <see cref="Commands"/>. Fail-closed: a handler without an entry, or a table
/// that cannot be built, refuses.
/// </summary>
public sealed class ServerAccess(ICommandHost host, bool enabled = true, Action<string>? log = null)
{
    public const string CheckFailed = "The server could not check your commands; see the server log.";

    /// <summary>The handlers that need no more than a command table (the player is in game): they only list what the
    /// player can type, or (Execute) run a line only when its command is in that table.</summary>
    public const string OwnTable = "";

    /// <summary>The chat command each handler needs, in one place. Making an item needs /item; a free-mode item (any
    /// modifiers, values out of the game's ranges) and an imported item code (always free mode) need /item_give, which
    /// gives an item as composed. Reading the Item Creator's and the roll editor's data needs /item, as they exist only
    /// to make items; the roll editor's typed values (OwnValues) are offered only with FbBuildFree's command. /voidstones
    /// gives items, so it needs /item; /atlas_all sets saved quest flags and completes the Atlas, a GM action with no chat
    /// command of its own, so it needs /item too, as the window's other GM actions; /auto_doors, /shroud_walker,
    /// /waypoints_reset and /quests_reset likewise.</summary>
    public static readonly IReadOnlyDictionary<Handler, string> Commands = new Dictionary<Handler, string>
    {
        [Handler.Catalog] = OwnTable,
        [Handler.Values] = OwnTable,
        [Handler.Execute] = OwnTable,
        [Handler.Rolls] = "item",
        [Handler.RollsBuild] = "item",
        [Handler.FbClasses] = "item",
        [Handler.FbBases] = "item",
        [Handler.FbUniques] = "item",
        [Handler.FbBaseDetail] = "item",
        [Handler.FbUniqueDetail] = "item",
        [Handler.FbMods] = "item",
        [Handler.FbModLookup] = "item",
        [Handler.FbModText] = "item",
        [Handler.FbItemText] = "item_give",
        [Handler.FbHeldItem] = "item",
        [Handler.FbImport] = "item_give",
        [Handler.FbBuild] = "item",
        [Handler.FbBuildFree] = "item_give",
        [Handler.Voidstones] = "item",
        [Handler.AtlasAll] = "item",
        [Handler.AutoDoors] = "item",
        [Handler.ShroudWalker] = "item",
        [Handler.WaypointsReset] = "item",
        [Handler.QuestsReset] = "item",
        [Handler.RecipesUnlock] = "item",
        [Handler.Wombgifts] = "item",
        [Handler.Hiveblood] = "item",
        [Handler.StashUpgrade] = "item",
        [Handler.StashClear] = "item",
        [Handler.Dust] = "item",
    }.ToFrozenDictionary();

    /// <summary>Why nobody may use the window: the server's <c>enabled</c> setting is off. Null when it is on.</summary>
    public string? Off => enabled ? null : "All The Commands is turned off on this server (setting enabled).";

    /// <summary>Why the player on this connection may not use <paramref name="handler"/>, or null when they may.</summary>
    public string? Refusal(string connectionId, Handler handler) => Allow(connectionId, handler).Error;

    /// <summary>The player's command table when they may use <paramref name="handler"/>; otherwise null and why not.</summary>
    public (IReadOnlyList<CommandInfo>? Commands, string? Error) Allow(string connectionId, Handler handler)
    {
        if (Off is { } off) return (null, off);
        if (!Commands.TryGetValue(handler, out string? needed))
        {
            log?.Invoke($"all-the-commands: handler {handler} has no chat command entry; refused.");
            return (null, $"The server does not know which chat command {handler} needs.");
        }
        var (commands, error) = Table(connectionId);
        if (commands is null) return (null, error);
        return Missing(commands.Select(c => c.Name), needed) is { } missing ? (null, missing) : (commands, null);
    }

    /// <summary>Why a player may not use <paramref name="handler"/>, or null when they may, for a typed command: it has
    /// the player at hand, not a connection, so it passes the player's chat command names. Fail-closed like the window's
    /// check: names that cannot be read refuse.</summary>
    public string? Refusal(Func<IEnumerable<string>> commandNames, Handler handler)
    {
        if (Off is { } off) return off;
        if (!Commands.TryGetValue(handler, out string? needed))
        {
            log?.Invoke($"all-the-commands: handler {handler} has no chat command entry; refused.");
            return $"The server does not know which chat command {handler} needs.";
        }
        try { return Missing([.. commandNames()], needed); }
        catch (Exception ex)
        {
            log?.Invoke($"all-the-commands: checking the commands for {handler} failed: {ex}");
            return CheckFailed;
        }
    }

    private static string? Missing(IEnumerable<string> commandNames, string needed) =>
        needed.Length == 0 || commandNames.Any(c => needed.Equals(c, StringComparison.OrdinalIgnoreCase))
            ? null
            : $"This needs the /{needed} chat command, which you cannot use on this server.";

    // shortcut: builds the player's command table on every request (cheap, nothing runs); cache per connection if it shows up in profiles.
    // Building the table runs every mod's command builder for the player: one that throws refuses the request instead
    // of failing the handler with no reply.
    /// <summary>The player's chat command table on this connection, or why there is none.</summary>
    private (IReadOnlyList<CommandInfo>? Commands, string? Error) Table(string connectionId)
    {
        try
        {
            var (commands, error) = host.GetCommands(connectionId);
            return (commands, commands is null ? error ?? "The commands are not available." : null);
        }
        catch (Exception ex)
        {
            log?.Invoke($"all-the-commands: checking the commands of {connectionId} failed: {ex}");
            return (null, CheckFailed);
        }
    }
}
