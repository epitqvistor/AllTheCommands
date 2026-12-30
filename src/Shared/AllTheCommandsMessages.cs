namespace DualMod.AllTheCommands.Shared;

/// <summary>
/// Shared constants and typed RPC messages for <c>all-the-commands</c>.
/// </summary>
public static class AllTheCommandsProtocol
{
    public const string ModId = "all-the-commands";
    public const string ChannelName = "all-the-commands";
    public const string PanelUiPath = "Metadata/UI/Mods/all-the-commands/Panel.ui";
    public const string GmTabUiPath = "Metadata/UI/Mods/all-the-commands/GmCommandsTab.ui";
    public const string FoulbornTabUiPath = "Metadata/UI/Mods/all-the-commands/FoulbornTab.ui";
    public const string ListRowUiPath = "Metadata/UI/Mods/all-the-commands/ListRow.ui";
    public const string ListRowSmallUiPath = "Metadata/UI/Mods/all-the-commands/ListRowSmall.ui";
    public const string ListRowTallUiPath = "Metadata/UI/Mods/all-the-commands/ListRowTall.ui";
    public const string ListRowModifierUiPath = "Metadata/UI/Mods/all-the-commands/ListRowModifier.ui";
    public const string ListRowCardUiPath = "Metadata/UI/Mods/all-the-commands/ListRowCard.ui";

    /// <summary>The <see cref="ValuesRequest.Filter"/> values; empty asks for every value.</summary>
    public const string UniqueValues = "unique", BaseValues = "base";

    /// <summary>Value kinds the server mod adds to the Gateway's own (area, item, monster ...).</summary>
    public const string KeystoneKind = "keystone";
    public const string ClusterThemeKind = "cluster_theme";
    public const string ClusterNotableKind = "cluster_notable";
    public const string ClusterAffixKind = "cluster_affix";
    public const string TimelessKind = "timeless";
    public const string UniqueJewelKind = "unique_jewel";
    public const string RadiusJewelKind = "radius_jewel";
    public const string TimelessConquerorKind = "timeless_conqueror";
    /// <summary>The names of the player's stash tabs that /stash_upgrade can change.</summary>
    public const string StashTabKind = "stash_tab";
    /// <summary>The kinds and names of the player's stash tabs that /stash_clear can empty.</summary>
    public const string StashClearKind = "stash_clear";
    public const string PanelWindowId = "all_the_commands_panel";
    /// <summary>The HUD menu row's id (unique within this mod).</summary>
    public const string MenuEntryId = "panel";
    public const string ToggleKeybindId = "all-the-commands.toggle_panel";

    /// <summary>This mod's own command that puts the Atlas Voidstones into the inventory (no server command does).</summary>
    public const string VoidstonesCommand = "voidstones";

    /// <summary>This mod's own command that earns every Atlas passive point source (maps, Books of Skill, Maven).</summary>
    public const string AtlasAllCommand = "atlas_all";

    /// <summary>This mod's own command that opens doors as the character comes near.</summary>
    public const string AutoDoorsCommand = "auto_doors";

    /// <summary>This mod's own command that turns off the ambush of Headhunter's stolen Shroud Walker.</summary>
    public const string ShroudWalkerCommand = "shroud_walker";

    /// <summary>This mod's own command that keeps only the waypoints of the acts up to one.</summary>
    public const string WaypointsResetCommand = "waypoints_reset";

    /// <summary>This mod's own command that clears the campaign quest flags of the acts after one.</summary>
    public const string QuestsResetCommand = "quests_reset";

    /// <summary>This mod's own command that unlocks the crafting bench recipes of the campaign (or every one).</summary>
    public const string RecipesUnlockCommand = "recipes_unlock";

    /// <summary>This mod's own command that gives Breach Wombgifts.</summary>
    public const string WombgiftsCommand = "wombgifts";

    /// <summary>This mod's own command that adds Hiveblood for the Genesis Tree.</summary>
    public const string HivebloodCommand = "hiveblood";

    /// <summary>This mod's own command that turns stash tabs into premium or quad ones.</summary>
    public const string StashUpgradeCommand = "stash_upgrade";

    /// <summary>This mod's own command that empties stash tabs of a kind or name.</summary>
    public const string StashClearCommand = "stash_clear";

    /// <summary>This mod's own command that adds Thaumaturgic Dust to Kingsmarch.</summary>
    public const string DustCommand = "dust";

    /// <summary>Longest argument string the server accepts for one command (room for a pasted item JSON).</summary>
    public const int MaxArgumentsLength = 1024;

    /// <summary>Most completion values returned for one <see cref="ValuesRequest"/>.</summary>
    public const int MaxValuesPerRequest = 40;

    /// <summary>The same for the jewel lists: the whole list (there are about 300 cluster notables), so nothing is
    /// hidden until it is searched for.</summary>
    public const int MaxJewelValuesPerRequest = 500;

    /// <summary>Most completion values returned for one request of <paramref name="kind"/>.</summary>
    public static int MaxValues(string kind) => kind.ToLowerInvariant() switch
    {
        KeystoneKind or ClusterThemeKind or ClusterNotableKind or ClusterAffixKind or UniqueJewelKind or RadiusJewelKind
            or TimelessKind or TimelessConquerorKind or StashTabKind or StashClearKind => MaxJewelValuesPerRequest,
        _ => MaxValuesPerRequest,
    };
}

/// <summary>One chat command as the server registered it.</summary>
/// <param name="Name">Command name without the slash (for example <c>item</c>).</param>
/// <param name="Usage">The full usage line the command registered (<c>/item &lt;name&gt; [count] … (explanation)</c>).</param>
/// <param name="ArgumentKinds">What each leading argument names (<c>item</c>, <c>monster</c>, <c>area</c>, <c>gem</c>, <c>stat</c>, <c>npc</c>, <c>quest_flag</c>).</param>
public sealed record CommandInfo(string Name, string Usage, IReadOnlyList<string> ArgumentKinds)
{
    /// <summary>The id of the mod that added the command; empty for the Gateway's and the modules' own.</summary>
    public string ModId { get; init; } = string.Empty;

    /// <summary>That mod's display name, or empty.</summary>
    public string ModName { get; init; } = string.Empty;
}

/// <summary>C→S: asks for every chat command the player can run (the Gateway's, the modules' and the mods').</summary>
public sealed record CatalogRequest(int RequestId);

/// <summary>S→C: the commands the GM Commands mod currently registers for this player.</summary>
/// <param name="Available">False when the mod is not loaded (then <paramref name="Error"/> says why).</param>
public sealed record CatalogResponse(int RequestId, bool Available, string? Error, IReadOnlyList<CommandInfo> Commands);

/// <summary>C→S: runs <c>/<paramref name="Command"/> <paramref name="Arguments"/></c> through the player's chat commands.</summary>
public sealed record ExecuteRequest(int RequestId, string Command, string Arguments);

/// <summary>S→C: what running a command did.</summary>
/// <param name="Success">False when the command was refused, unknown, failed or reported a usage error.</param>
/// <param name="Replies">The chat lines the command answered with (also shown in the chat panel).</param>
public sealed record ExecuteResponse(int RequestId, string Command, bool Success, string Message, IReadOnlyList<string> Replies);

/// <summary>C→S: completion values of one argument kind that contain <paramref name="Query"/>, all of them or
/// only uniques or bases (<see cref="AllTheCommandsProtocol.UniqueValues"/>).</summary>
public sealed record ValuesRequest(int RequestId, string Kind, string Query, int Limit, string Filter = "");

/// <summary>One completion value: what to type, and a detail line (an Id, a name or where it comes from).</summary>
/// <param name="Unique">A unique item's name.</param>
/// <param name="Art">An item's inventory art (a .dds path of the client), or null.</param>
/// <param name="Width">The art's inventory cells across, and <paramref name="Height"/> down.</param>
public sealed record ValueOption(string Value, string Detail, bool Unique = false, string? Art = null, int Width = 1, int Height = 1);

/// <summary>S→C: matching completion values, best matches first.</summary>
public sealed record ValuesResponse(int RequestId, string Kind, string Query, IReadOnlyList<ValueOption> Values, int TotalMatches);

/// <summary>C→S: the modifiers of a unique (by name) whose rolls can be chosen.</summary>
public sealed record RollsRequest(int RequestId, string Unique);

/// <summary>One value of a modifier: its stat, roll range and the value it starts at (the top of the range).</summary>
public sealed record RollValue(string Stat, int Min, int Max, int Value);

/// <summary>One modifier of the unique, as the game words it with its ranges ("+(10-15)% to Fire Resistance").</summary>
/// <param name="Section">implicit or explicit.</param>
/// <param name="Options">The affixes this row can have instead (the rolled one among them), or null when it is fixed.</param>
public sealed record RollMod(string Id, string Section, IReadOnlyList<string> Lines, IReadOnlyList<RollValue> Values,
    IReadOnlyList<RollChoice>? Options = null);

/// <summary>One affix a roll row can have: its option id (RollChoices; mostly the Mods Id), wording and value ranges.</summary>
public sealed record RollChoice(string Id, IReadOnlyList<string> Lines, IReadOnlyList<RollValue> Values);

/// <summary>S→C: the unique's modifiers in item order, or why there are none.</summary>
public sealed record RollsResponse(int RequestId, string Unique, bool Found, string? Error, IReadOnlyList<RollMod> Mods);

/// <summary>C→S: make the unique with these values: one list per modifier of the <see cref="RollsResponse"/>, in its order,
/// each value clamped to its range by the server. <paramref name="ModIds"/> holds the chosen affix per modifier (null:
/// keep the rolled one); the values are then that affix's.</summary>
public sealed record RollsBuildRequest(int RequestId, string Unique, IReadOnlyList<IReadOnlyList<int>> Values,
    IReadOnlyList<string?>? ModIds = null);

/// <summary>S→C: whether the item is in the inventory, and what to tell the player.</summary>
public sealed record RollsBuildResponse(int RequestId, string Unique, bool Success, string Message);
