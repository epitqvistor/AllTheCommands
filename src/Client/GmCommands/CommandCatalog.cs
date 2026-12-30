using System.Globalization;
using DualMod.AllTheCommands.Shared;

namespace DualMod.AllTheCommands.Client.GmCommands;

/// <summary>
/// How the chat commands are presented: categories, titles, descriptions and parameter editors. The list of commands itself
/// always comes from the server (<see cref="CatalogResponse"/>: every command the player can type, from the Gateway, its
/// modules and the mods); this only dresses them. Parameters follow each command's own argument parsing, mostly in
/// LocalExile-Mods/mods/gm-commands (GmCommands.cs, Rules.*.cs). A command the server reports that is not described here
/// still appears, under <see cref="Other"/>, with one free-text arguments box; another mod's is under
/// <see cref="Mods"/> instead, read from its usage (<see cref="ModCommands"/>).
/// </summary>
public static class CommandCatalog
{
    /// <summary>The commands this mod itself adds, and the alllabs script's; a new one goes here.</summary>
    public const string Custom = "Custom commands";
    public const string Character = "Character";
    public const string Items = "Items";

    /// <summary>Longest item JSON the Give Crafted Item box takes; the server's argument limit leaves room for it.</summary>
    public const int ItemJsonMaxLength = 1000;
    public const string Jewels = "Jewels";
    public const string Monsters = "Monsters & NPCs";
    public const string Travel = "Travel & World";
    public const string Stats = "Stats & Defences";
    public const string TestHits = "Test Hits";
    public const string Quests = "Quests & Progress";
    public const string Objects = "Areas & Objects";
    public const string Trials = "Trials Tuning";
    public const string Stash = "Stash & Saves";
    public const string Panels = "Panels & Tools";
    public const string PlayerInfo = "Player Info & Social";
    public const string Diagnostics = "Diagnostics";
    public const string Server = "Server & Mods";
    /// <summary>What other mods add and this catalog does not describe.</summary>
    public const string Mods = "Mods";
    public const string Other = "Other";

    /// <summary>Category display order.</summary>
    public static readonly IReadOnlyList<string> CategoryOrder =
        [Custom, Character, Items, Jewels, Monsters, Travel, Stats, TestHits, Quests, Objects, Stash, Panels, PlayerInfo, Trials, Diagnostics, Server, Mods, Other];

    private static readonly ParamSpec[] None = [];

    private static readonly string[] DamageTypes = ["fire", "cold", "lightning", "chaos", "physical"];

    private static ParamSpec Args(string hint = "optional") => ParamSpec.Text("Arguments", optional: true, hint: hint);

    private static readonly Dictionary<string, CommandMeta> Meta = new(StringComparer.OrdinalIgnoreCase)
    {
        // ---- Custom commands ----
        // This mod's own (AtlasAllGatewayCommand.cs, AutoDoorsGatewayCommand.cs, ShroudWalkerGatewayCommand.cs,
        // CampaignResetGatewayCommand.cs, RecipeUnlockGatewayCommand.cs, VoidstonesGatewayCommand.cs on the server).
        [AllTheCommandsProtocol.AtlasAllCommand] = new(Custom, "Complete All Atlas Points")
        {
            Description = "Completes every Atlas map, the Atlas Books of Skill and the Maven Invitations, with all their Atlas passive points, saved.",
            Params = None,
        },
        [AllTheCommandsProtocol.AutoDoorsCommand] = new(Custom, "Auto Open Doors")
        {
            Description = "Campaign doors and smashable barriers open as you come near, without a click. Saved for each character.",
            Params = [ParamSpec.OptionalChoice("State", "Toggle", "on", "off")],
        },
        [AllTheCommandsProtocol.ShroudWalkerCommand] = new(Custom, "Headhunter Shroud Walker")
        {
            Description = "Off: a Shroud Walker stolen with Headhunter no longer teleports you or leaves smoke. Other stolen modifiers still work. Saved for each character.",
            Params = [ParamSpec.OptionalChoice("State", "Toggle", "on", "off")],
        },
        [AllTheCommandsProtocol.WaypointsResetCommand] = new(Custom, "Reset Waypoints to Act")
        {
            Description = "Keeps only the waypoints and visited areas of the acts up to this one, saved. Change area afterwards.",
            Params = [ParamSpec.Number("Act", min: 1, max: 10)],
            Destructive = true,
        },
        [AllTheCommandsProtocol.QuestsResetCommand] = new(Custom, "Reset Quests to Act")
        {
            Description = "Clears the campaign quests of the acts after this one, 0 all of them, saved. Change area afterwards.",
            Params = [ParamSpec.Number("Act", min: 0, max: 10)],
            Destructive = true,
        },
        [AllTheCommandsProtocol.RecipesUnlockCommand] = new(Custom, "Unlock Crafting Recipes")
        {
            Description = "Unlocks the crafting bench recipes found in the campaign; All also the Labyrinth and map ones. Saved for the league.",
            Params = [ParamSpec.OptionalChoice("Recipes", "Campaign", "all")],
        },
        [AllTheCommandsProtocol.WombgiftsCommand] = new(Custom, "Give Wombgifts")
        {
            Description = "Puts Wombgifts for the Genesis Tree into the inventory: this many of the kind, or of each kind with All. Item level 83 unless given.",
            Params = [ParamSpec.RequiredChoice("Kind", "all", "provisioning", "lavish", "ancient", "mysterious"), ParamSpec.Number("Count", min: 1, max: 60),
                ParamSpec.Number("Item level", optional: true, min: 1, max: 100)],
        },
        [AllTheCommandsProtocol.HivebloodCommand] = new(Custom, "Give Hiveblood")
        {
            Description = "Adds Hiveblood for the Genesis Tree, saved for the league. Empty fills it to the top.",
            Params = [ParamSpec.Number("Amount", optional: true, min: 1, max: 100000)],
        },
        [AllTheCommandsProtocol.StashUpgradeCommand] = new(Custom, "Upgrade Stash Tabs")
        {
            Description = "Turns a stash tab, or all, into Premium or Quad for good; items stay. Quad happens once you step away from the stash.",
            Params = [ParamSpec.RequiredChoice("Kind", "premium", "quad"), ParamSpec.Lookup("Tab", AllTheCommandsProtocol.StashTabKind, hint: "pick from the list")],
        },
        [AllTheCommandsProtocol.StashClearCommand] = new(Custom, "Empty Stash Tabs")
        {
            Description = "Removes every item from the stash tabs of a kind, like currency, or from one tab. The tabs stay.",
            Params = [ParamSpec.Lookup("Kind or tab", AllTheCommandsProtocol.StashClearKind, hint: "pick from the list")],
            Destructive = true,
            Warning = "To put the last removed items back, pick undo. That works until the server restarts.",
        },
        [AllTheCommandsProtocol.DustCommand] = new(Custom, "Add Thaumaturgic Dust")
        {
            Description = "Adds Thaumaturgic Dust to Kingsmarch, saved for the league.",
            Params = [ParamSpec.Number("Amount", min: 1, max: 1000000000)],
        },
        [AllTheCommandsProtocol.VoidstonesCommand] = new(Custom, "Give Voidstones")
        {
            Description = "Puts the Voidstones not yet socketed into the inventory; click one to socket it on the Atlas.",
            Params = None,
        },

        // The alllabs script mod's: listed only where it is installed.
        ["alllabs"] = new(Custom, "Complete All Labyrinths")
        {
            Description = "Completes every Trial of Ascendancy and all four Labyrinths, with their 8 ascendancy points. Change area afterwards to refresh everything.",
            Params = None,
        },

        // ---- Character ----
        ["set_level"] = new(Character, "Set Level")
        {
            Description = "Sets the character's level; its experience and stats are sent at once and saved.",
            Params = [ParamSpec.Number("Level", min: 1, max: 100)],
            Destructive = true,
        },
        ["add_xp"] = new(Character, "Add Experience")
        {
            Description = "Grants experience as if from a kill: levels up and is saved.",
            Params = [ParamSpec.Number("Amount", min: 1)],
        },
        ["gold"] = new(Character, "Add Gold")
        {
            Description = "Adds gold to the account, or takes it away with a negative amount.",
            Params = [ParamSpec.Number("Amount", hint: "negative takes gold")],
        },
        ["add_passive_points"] = new(Character, "Add Passive Points")
        {
            Description = "Adds extra passive skill points, saved.",
            Params = [ParamSpec.Number("Points", min: 1)],
        },
        ["add_refund_points"] = new(Character, "Add Refund Points")
        {
            Description = "Adds passive refund points, saved.",
            Params = [ParamSpec.Number("Points", min: 1)],
        },
        ["add_passive"] = new(Character, "Allocate Passives")
        {
            Description = "Allocates a connected set of passive nodes by PassiveSkillGraphId.",
            Params = [ParamSpec.Text("Node ids", hint: "space separated")],
        },
        ["reset_passives"] = new(Character, "Reset Passive Tree")
        {
            Description = "Refunds every allocated passive skill, saved.",
            Params = None,
            Destructive = true,
        },
        ["ascendancy"] = new(Character, "Choose Ascendancy")
        {
            Description = "Lists the available ascendancies, or chooses one.",
            Params = [ParamSpec.OptionalChoice("Variant", "Normal", "phrecia"), ParamSpec.Text("Ascendancy", optional: true, hint: "empty lists them")],
        },
        ["descendancy"] = new(Character, "Descendancy")
        {
            Description = "Selects or refunds the second ascendancy layer (Wildwood specialisations and Bloodline classes).",
            Params = [Args("name | none | open | refund ...")],
        },
        ["ascendancy_points"] = new(Character, "Grant Ascendancy Points")
        {
            Description = "Grants a Labyrinth's two ascendancy points, once per Labyrinth.",
            Params = [ParamSpec.RequiredChoice("Labyrinth", "normal", "cruel", "merciless", "eternal", "all")],
        },
        ["reset_ascendancy"] = new(Character, "Reset Ascendancy")
        {
            Description = "Refunds all ascendancy nodes.",
            Params = None,
            Destructive = true,
        },
        ["atlas_points"] = new(Character, "Atlas Points")
        {
            // The server takes any budget, but one below the points already allocated leaves the Atlas tree invalid
            // and the game client stops with an "Atlas invalid" error; setting the budget back fixes it.
            Description = "Shows or sets the Atlas passive point budget, saved.",
            Warning = "Not a bug: below your spent Atlas points the game shows \"Atlas invalid\". Set it back (e.g. 125) or refund the tree first.",
            Params = [ParamSpec.Number("Points", optional: true, min: 0, hint: "empty shows it")],
            Destructive = true,
        },
        // The three Atlas commands below are the server's Atlas module's, not GM Commands'; they reply in chat only.
        ["atlas_complete"] = new(Character, "Complete Atlas")
        {
            Description = "Marks Atlas maps completed with their bonus objectives and grants the Atlas points, saved for the account; all completes every map.",
            Params = [ParamSpec.Text("Map", hint: "all, a map name or AtlasNode id") with { Default = "all" }],
        },
        ["atlas_reset"] = new(Character, "Reset Atlas Progress")
        {
            Description = "Clears every completed Atlas map and Maven witness, saved for the account.",
            Params = None,
            Destructive = true,
        },
        ["atlas_unlock"] = new(Character, "Unlock Atlas")
        {
            Description = "Grants the Atlas beacons, invitations and primordial keys.",
            Params = None,
        },
        ["god"] = new(Character, "God Mode")
        {
            Description = "Huge speed, regeneration, area, life and attributes; Immune also takes no damage. Kept across areas.",
            Params = [ParamSpec.Choice("Mode",
                new ChoiceOption("Toggle", string.Empty), new ChoiceOption("On", "on"),
                new ChoiceOption("Off", "off"), new ChoiceOption("Immune", "immune"))],
        },
        ["heal"] = new(Character, "Full Heal")
        {
            Description = "Restores full life; also revives a dead character.",
            Params = None,
        },
        ["death_screen"] = new(Character, "Show Death Screen")
        {
            Params = [ParamSpec.Text("Hex flags", optional: true)],
        },
        // The server core's modules (Pantheon, Tattoos, Delve), not GM Commands'.
        ["pantheon"] = new(Character, "Choose Pantheon")
        {
            Description = "Lists the Pantheon gods, or chooses them by Id, name or panel row, e.g. TheBrineKing Tukohama.",
            Params = [ParamSpec.Text("Gods", optional: true, hint: "empty lists them")],
        },
        ["tattoo_apply"] = new(Character, "Apply Tattoo")
        {
            Description = "Applies a tattoo to an allocated passive by its node id.",
            Params = [ParamSpec.Text("Tattoo name"), ParamSpec.Number("Node", min: 0, max: 65535)],
        },
        ["journey_makanui"] = new(Character, "Apply Journey Makanui")
        {
            Description = "Applies Journey Makanui to an allocated passive, with a random or chosen keystone.",
            Params = [ParamSpec.Number("Node", min: 0, max: 65535), ParamSpec.Lookup("Keystone", AllTheCommandsProtocol.KeystoneKind, optional: true, hint: "empty: random")],
        },
        ["tattoo_remove"] = new(Character, "Remove Tattoo")
        {
            Description = "Removes the tattoo from a passive by its node id.",
            Params = [ParamSpec.Number("Node", min: 0, max: 65535)],
            Destructive = true,
        },
        ["sulphite"] = new(Character, "Set Voltaxic Sulphite")
        {
            Description = "Sets the league account's Voltaxic Sulphite.",
            Params = [ParamSpec.Number("Amount", min: 0, max: 65535)],
        },

        // ---- Items ----
        ["item"] = new(Items, "Create Item")
        {
            Description = "Puts an item into the inventory by base type, Id, name or unique name.",
            Params =
            [
                ParamSpec.Lookup("Item", "item", hint: "base, Id or unique"),
                ParamSpec.Number("Count", optional: true, min: 1, max: 60),
                ParamSpec.OptionalChoice("Rarity", "As generated", "magic", "rare"),
                ParamSpec.Choice("Rolls", new ChoiceOption("Random", string.Empty), new ChoiceOption("Best possible", "max")),
            ],
        },
        ["gem"] = new(Items, "Create Gem")
        {
            Description = "Puts a skill or support gem into the inventory at a level and quality.",
            Params =
            [
                ParamSpec.Lookup("Gem", "gem"),
                ParamSpec.Number("Level", optional: true, min: 1, max: 40),
                ParamSpec.Number("Quality", optional: true, min: 0, max: 100),
            ],
            Validate = v => v[1].Length == 0 && v[2].Length > 0 ? "Quality needs a level too." : null,
        },
        ["gem_xp"] = new(Items, "Set Gem Experience")
        {
            Description = "Sets the experience of every gem in the inventory and sockets.",
            Params = [ParamSpec.Text("Amount", hint: "number or near")],
        },
        ["item_tab"] = new(Items, "Fill Stash Tab")
        {
            Params = [ParamSpec.Text("Stash tab name"), ParamSpec.Number("Count", min: 1, max: 1000)],
        },
        ["item_give"] = new(Items, "Give Crafted Item (JSON)")
        {
            Description = "Gives an item described as one line of JSON. Paste it into the box; the whole text shows below it.",
            Params = [ParamSpec.Text("Item JSON", hint: $"up to {ItemJsonMaxLength} characters") with { MaxLength = ItemJsonMaxLength, Preview = true }],
        },
        ["stash_add"] = new(Items, "Add Stash Tabs")
        {
            Description = "Adds stash tabs of a kind, special ones included. The stash holds one Map tab only.",
            Params = [ParamSpec.RequiredChoice("Tab type", "normal", "premium", "quad", "currency", "essence", "fragment", "divination", "map", "unique", "gem", "flask", "delve", "blight", "ultimatum", "delirium", "breach"), ParamSpec.Number("Count", optional: true, min: 1, max: 10)],
        },
        ["stash"] = new(Items, "Open Stash")
        {
            Description = "Opens the stash panel where the character stands.",
            Params = None,
        },
        ["corrupt"] = new(Items, "Corrupt Held Item")
        {
            Description = "Marks the item on the cursor as corrupted.",
            Params = None,
            Destructive = true,
        },
        ["item_mod"] = new(Items, "Edit Held Item Mods")
        {
            Params = [Args("[section] <mod> [values] | set | remove | clear")],
        },
        ["roll"] = new(Items, "Reroll Held Item")
        {
            Description = "New affixes and name for the item on the cursor.",
            Params = [ParamSpec.RequiredChoice("Rarity", "magic", "rare"), ParamSpec.Number("Item level", optional: true, min: 1, max: 100)],
        },
        ["item_max"] = new(Items, "Max-Roll Held Item")
        {
            Description = "Rolls every value of the item on the cursor at the top of its range, with best tiers.",
            Params = None,
        },
        ["item_mods"] = new(Items, "Show Held Item Mods")
        {
            Description = "Lists the rarity and mods of the item on the cursor.",
            Params = None,
        },
        ["base_defence"] = new(Items, "Base Defence Roll")
        {
            Params = [ParamSpec.Number("Roll", optional: true, min: 0, max: 31, hint: "empty shows it")],
        },
        ["item_state"] = new(Items, "Held Item State")
        {
            Description = "Switches an influence or state on the item on the cursor; nothing chosen shows them.",
            Params = [ParamSpec.OptionalChoice("State", "Show current", "corrupted", "mirrored", "split", "synthesised",
                "shaper", "elder", "crusader", "redeemer", "hunter", "warlord", "clear")],
        },
        ["rarity"] = new(Items, "Set Held Item Rarity")
        {
            Params =
            [
                ParamSpec.RequiredChoice("Rarity", "normal", "magic", "rare", "unique"),
                ParamSpec.Choice("Identified", new ChoiceOption("Identified", string.Empty), new ChoiceOption("Unidentified", "unid")),
            ],
        },
        ["sockets"] = new(Items, "Set Held Item Sockets")
        {
            Description = "R G B W per socket, linked within a word: RRGBBB is a 6-link, RRG B a 3-link and a single.",
            Params = [ParamSpec.Text("Sockets", optional: true, hint: "empty shows them")],
        },
        ["cosmetic"] = new(Items, "Portal Cosmetic")
        {
            Params = [Args("portal <name> | list [filter] | off")],
        },
        ["tattoo"] = new(Items, "Create Tattoo")
        {
            Description = "Puts a tattoo currency item into the inventory; empty lists them.",
            Params = [ParamSpec.Text("Tattoo name", optional: true, hint: "empty lists them")],
        },

        // ---- Jewels ----
        ["adorned"] = new(Jewels, "The Adorned")
        {
            Params = [ParamSpec.Number("Roll", optional: true, min: 0, max: 1000)],
        },
        ["unique_jewel"] = new(Jewels, "Unique Jewel")
        {
            Description = "A unique jewel into the inventory. Pick one to choose each roll below (empty = max).",
            Params = [ParamSpec.Lookup("Jewel", AllTheCommandsProtocol.UniqueJewelKind)],
        },
        ["radius_jewel"] = new(Jewels, "Radius Jewel")
        {
            Description = "A radius unique jewel into the inventory. Pick one to choose each roll below (empty = max).",
            Params = [ParamSpec.Lookup("Jewel", AllTheCommandsProtocol.RadiusJewelKind)],
        },
        ["impossible_escape"] = new(Jewels, "Impossible Escape")
        {
            Description = "An Impossible Escape for the chosen keystone, into the inventory.",
            Params = [ParamSpec.Lookup("Keystone", AllTheCommandsProtocol.KeystoneKind)],
        },
        ["timeless"] = new(Jewels, "Timeless Jewel")
        {
            Description = "A Legion timeless jewel into the inventory. Each jewel's seed range is shown in its list.",
            Params =
            [
                ParamSpec.Lookup("Jewel", AllTheCommandsProtocol.TimelessKind, hint: "pick from the list"),
                ParamSpec.Number("Seed", optional: true, min: 1, hint: "empty: random"),
                // The conqueror list is narrowed to the chosen jewel's three (its query is the jewel when empty).
                ParamSpec.Lookup("Conqueror", AllTheCommandsProtocol.TimelessConquerorKind, optional: true, hint: "needs a seed") with { ScopeFrom = 0 },
            ],
            // /timeless <name> [seed] [conqueror]: a conqueror only counts after a seed.
            Validate = values => values.Count == 3 && values[2].Length > 0 && values[1].Length == 0
                ? "Pick a seed to choose a conqueror (the jewel's range is in its list)."
                : null,
        },
        ["voices"] = new(Jewels, "Voices")
        {
            Params = [ParamSpec.OptionalChoice("Passives", "Default", "1", "3", "5", "7")],
        },
        ["cluster_jewel"] = new(Jewels, "Cluster Jewel")
        {
            Description = "A non-unique cluster jewel into the inventory. Without a theme it gets one of its size's.",
            Params =
            [
                ParamSpec.RequiredChoice("Size", "small", "medium", "large"),
                ParamSpec.Number("Passives", optional: true, min: 1, max: 12, hint: "default 3/4/8") with { MaxLength = 4 },
                ParamSpec.Number("Sockets", optional: true, min: 0, max: 2, hint: "default 0/1/2") with { MaxLength = 4 },
                ParamSpec.Lookup("Theme", AllTheCommandsProtocol.ClusterThemeKind, optional: true, hint: "empty: random") with { MaxLength = 60 },
                ParamSpec.Lookup("Notables", AllTheCommandsProtocol.ClusterNotableKind, optional: true, hint: "type, several ok") with { Multiple = true, MaxLength = 470 },
                ParamSpec.Lookup("Passive affixes", AllTheCommandsProtocol.ClusterAffixKind, optional: true, hint: "type, several ok") with { Multiple = true, MaxLength = 470 },
            ],
            // The arguments are positional: a theme, notable or affix only counts after a passive and socket count, so the
            // size's defaults (the command's own: 3/4/8 passives, 0/1/2 sockets) stand in for empty ones.
            FillDefaults = ClusterJewelDefaults,
        },

        // ---- Monsters & NPCs ----
        ["spawn_mob"] = new(Monsters, "Spawn Monster")
        {
            Description = "Spawns a monster next to you, optionally friendly, at a level and rarity, with a custom name.",
            Params =
            [
                ParamSpec.Lookup("Monster", "monster"),
                ParamSpec.Number("Level", optional: true, min: 1, max: 100) with { JoinWithPrevious = "@" },
                ParamSpec.Choice("Side", new ChoiceOption("Hostile", string.Empty), new ChoiceOption("Friendly", "friendly")),
                ParamSpec.OptionalChoice("Rarity", "Normal", "magic", "rare", "unique"),
                ParamSpec.Text("Custom name", optional: true, hint: "needs a rarity"),
            ],
            Validate = v => v[4].Length > 0 && v[3].Length == 0 ? "A custom name needs a rarity (Magic, Rare or Unique)." : null,
        },
        ["mobs"] = new(Monsters, "List Monsters") { Description = "Lists the spawned monsters here.", Params = None },
        ["despawn"] = new(Monsters, "Despawn Monsters")
        {
            Params = [ParamSpec.Choice("Target", new ChoiceOption("Last spawned", string.Empty), new ChoiceOption("All", "all"))],
            Destructive = true,
        },
        ["kill"] = new(Monsters, "Kill Monsters")
        {
            Description = "Kills monsters through the normal death path: experience, drops and quest progress.",
            Params = [ParamSpec.Text("Target", hint: "id | name [n] | boss | near | all")],
            Destructive = true,
        },
        ["mob_mods"] = new(Monsters, "Monster Mods") { Params = [Args("[id] [mod ... | pool]")] },
        ["mob_tp"] = new(Monsters, "Pull Monster") { Params = [ParamSpec.Text("Monster id", optional: true, hint: "default: last")] },
        ["mob_move"] = new(Monsters, "Move Monster") { Params = [Args("[id] [speed]")] },
        ["mob_walk"] = new(Monsters, "Walk Monster") { Params = [Args("[id] [skill hex]")] },
        ["entity"] = new(Monsters, "Entity Drill") { Params = [ParamSpec.Text("Command", hint: "<id|nearest> <verb>")] },
        ["anim"] = new(Monsters, "Play Animation") { Params = [ParamSpec.Number("Index", min: 0), ParamSpec.Text("Speed", optional: true)] },
        ["ai"] = new(Monsters, "Monster AI")
        {
            Params = [ParamSpec.OptionalChoice("State", "Toggle", "on", "off")],
        },
        ["statue"] = new(Monsters, "Monster Statue")
        {
            Params = [ParamSpec.Lookup("Monster", "monster"), ParamSpec.Number("Variation", optional: true, min: 0)],
        },
        ["npc"] = new(Monsters, "Spawn NPC")
        {
            Description = "Spawns an NPC next to you.",
            Params = [ParamSpec.Lookup("NPC", "npc"), ParamSpec.Number("Rotation", optional: true, min: 0, max: 359, hint: "optional, degrees")],
        },
        ["npcs"] = new(Monsters, "List NPCs") { Description = "Lists the NPCs here.", Params = None },
        ["npc_place"] = new(Monsters, "Place NPC") { Params = [ParamSpec.Text("NPC name"), ParamSpec.Number("X"), ParamSpec.Number("Y"), ParamSpec.Number("Degrees")] },
        ["npc_face"] = new(Monsters, "Turn NPC") { Params = [ParamSpec.Text("NPC name"), ParamSpec.Number("Degrees")] },

        // ---- Travel & World ----
        ["tp"] = new(Travel, "Teleport")
        {
            Description = "Teleports to a cell, a monster, an NPC, a transition, a waypoint or a captured object.",
            Params = [ParamSpec.Text("Target", hint: "x y | +dx +dy | name | list")],
        },
        ["goto"] = new(Travel, "Go To Area")
        {
            Description = "Changes area as if through a transition; with a seed, a new instance at that seed.",
            Params = [ParamSpec.Lookup("Area", "area"), ParamSpec.Number("Seed", optional: true, min: 1)],
        },
        ["tour"] = new(Travel, "Area Tour") { Params = [ParamSpec.Text("Command", hint: "<list file> | stop | status")] },
        ["pos"] = new(Travel, "Current Position") { Description = "Shows the cell the character stands on.", Params = None },
        ["waypoints"] = new(Travel, "Waypoints")
        {
            Description = "Lists activated waypoints, activates all of them, or keeps only the towns'.",
            Params = [ParamSpec.Choice("Action", new ChoiceOption("List", string.Empty), new ChoiceOption("Activate all", "all"), new ChoiceOption("Reset to towns", "reset"))],
            Destructive = true,
        },
        ["atlas"] = new(Travel, "Atlas Layout") { Params = [ParamSpec.Text("Layout", optional: true, hint: "empty shows it")] },
        ["atlas_tree"] = new(Travel, "Open Atlas Tree") { Description = "Opens the Atlas passive tree.", Params = None },
        ["atlas_scry"] = new(Travel, "Open Atlas Scrying") { Description = "Opens the Atlas in scrying mode.", Params = None },
        ["lab_layout"] = new(Travel, "Labyrinth Layout")
        {
            Params = [ParamSpec.OptionalChoice("Tier", "Normal", "1", "2", "3", "4"), ParamSpec.Text("Day", optional: true, hint: "yyyy-mm-dd")],
        },
        ["map_portal"] = new(Travel, "Map Portal") { Params = [Args("[type] [created] [open ms] [model]")] },
        ["portal_rotation"] = new(Travel, "Portal Rotation") { Params = [ParamSpec.Number("Degrees")] },

        // ---- Stats & Defences ----
        ["stat"] = new(Stats, "Read Stat") { Params = [ParamSpec.Lookup("Stat", "stat")] },
        ["set_stat"] = new(Stats, "Set Stat")
        {
            Description = "Adds a value to a stat while in this area; Off takes it away.",
            Params = [ParamSpec.Lookup("Stat", "stat"), ParamSpec.Text("Value", hint: "number or off")],
        },
        ["set_speed"] = new(Stats, "Movement Speed")
        {
            Description = "Sets movement speed in percent while in this area (100 is normal).",
            Params = [ParamSpec.Text("Percent", hint: "e.g. 300, or off")],
        },
        ["set_aoe"] = new(Stats, "Area of Effect")
        {
            Description = "Adds increased area of effect in percent while in this area.",
            Params = [ParamSpec.Text("Percent", hint: "e.g. 100, or off")],
        },
        ["charges"] = new(Stats, "Charges") { Params = [Args()] },
        ["auras"] = new(Stats, "Auras & Reservations") { Params = [Args("off <name|id|all>")] },
        ["resistances"] = new(Stats, "Resistances") { Params = None },
        ["crit"] = new(Stats, "Critical Strike") { Params = None },
        ["block"] = new(Stats, "Block Chance") { Params = None },
        ["accuracy"] = new(Stats, "Accuracy") { Params = [ParamSpec.Number("Monster level", optional: true, min: 1, max: 100)] },
        ["defences"] = new(Stats, "Defences") { Params = [ParamSpec.Number("Monster level", optional: true, min: 1, max: 100)] },
        ["suppression"] = new(Stats, "Spell Suppression") { Params = None },

        // ---- Test Hits ----
        ["hit"] = new(TestHits, "Incoming Hit")
        {
            Params = [ParamSpec.RequiredChoice("Damage type", DamageTypes), ParamSpec.Number("Damage", min: 0), ParamSpec.Text("Options", optional: true, hint: "ranged freeze")],
        },
        ["spellhit"] = new(TestHits, "Incoming Spell Hit")
        {
            Params = [ParamSpec.RequiredChoice("Damage type", DamageTypes), ParamSpec.Number("Damage", min: 0)],
        },
        ["blockhit"] = new(TestHits, "Hit Through Block")
        {
            Params = [ParamSpec.RequiredChoice("Hit kind", "attack", "spell"), ParamSpec.RequiredChoice("Damage type", DamageTypes), ParamSpec.Number("Damage", min: 0)],
        },
        ["blind"] = new(TestHits, "Apply Blind") { Params = [ParamSpec.Number("Seconds", optional: true, min: 1)] },
        ["block_luck"] = new(TestHits, "Lucky Block") { Params = [ParamSpec.RequiredChoice("Mode", "attack", "spell", "both", "off")] },
        ["suppression_luck"] = new(TestHits, "Suppression Luck") { Params = [ParamSpec.RequiredChoice("Mode", "lucky", "unlucky", "off")] },

        // ---- Quests & Progress ----
        ["quest_flag"] = new(Quests, "Quest Flag")
        {
            Description = "Lists, sets or clears quest flags.",
            Params = [ParamSpec.Lookup("Quest flag", "quest_flag", optional: true, hint: "empty lists them"),
                ParamSpec.Choice("Action", new ChoiceOption("Set", string.Empty), new ChoiceOption("Clear", "off"))],
            Validate = v => v[0].Length == 0 && v[1].Length > 0 ? "Choose a quest flag to clear." : null,
        },
        ["league_flag"] = new(Quests, "League Flag")
        {
            Params = [ParamSpec.Text("Flag id", optional: true, hint: "empty lists them"),
                ParamSpec.Choice("Action", new ChoiceOption("Set", string.Empty), new ChoiceOption("Clear", "off"))],
        },
        ["trials"] = new(Quests, "Trials of Ascendancy")
        {
            Params = [ParamSpec.RequiredChoice("State", "on", "off"), ParamSpec.OptionalChoice("Labyrinth", "All", "1", "2", "3", "4")],
        },
        ["quest_preset"] = new(Quests, "Quest Preset")
        {
            Description = "Adds a preset's quest flags and the earlier acts', e.g. Act1Complete.",
            Params = [ParamSpec.Text("Preset id")],
        },

        // ---- Areas & Objects ----
        ["stash_place"] = new(Objects, "Place Stash") { Params = [ParamSpec.Number("X"), ParamSpec.Number("Y"), ParamSpec.Number("Degrees")] },
        ["guild_stash_place"] = new(Objects, "Place Guild Stash") { Params = [ParamSpec.Number("X"), ParamSpec.Number("Y"), ParamSpec.Number("Degrees")] },
        ["wp_place"] = new(Objects, "Place Waypoint") { Params = [Args("x y degrees, empty shows it")] },
        ["wp_state"] = new(Objects, "Waypoint State") { Params = [Args("active <n> | bits ... | model <.ao>")] },
        ["transition"] = new(Objects, "Edit Transition") { Params = [Args()] },
        ["hideout_keys"] = new(Objects, "Hideout Keys") { Params = [ParamSpec.Text("Key A"), ParamSpec.Text("Key B")] },
        ["save_hideout"] = new(Objects, "Save Hideout Layout") { Description = "Saves the current hideout layout and reports it.", Params = None },
        ["delve_crawler"] = new(Objects, "Delve Crawler")
        {
            Description = "Creates the Delve Crawler in the Azurite Mine Encampment, or moves and turns the one there.",
            Params = [ParamSpec.Number("X", optional: true), ParamSpec.Number("Y", optional: true), ParamSpec.Number("Degrees", optional: true)],
            Validate = v => v.Count(x => x.Length > 0) is not (0 or 3) ? "Give X, Y and degrees together, or none." : null,
        },

        // ---- Stash & Saves (the State Control mod) ----
        ["save_character"] = new(Stash, "Save Character")
        {
            Description = "Keeps this character as it is now: level, passives, items and quests.",
            Params = None,
        },
        ["save_stash"] = new(Stash, "Save Stash") { Description = "Keeps every tab of this league's stash as it is now.", Params = None },
        ["load_saves"] = new(Stash, "Load Saves")
        {
            Description = "Puts back the saved stash and every saved character; returns you to character selection. Undo restores the stash from before the last load, clear or removal.",
            Params = [ParamSpec.Choice("Action", new ChoiceOption("Load", string.Empty), new ChoiceOption("Undo", "undo"))],
            Destructive = true,
        },
        ["clear_stash"] = new(Stash, "Empty Stash")
        {
            Description = "Empties every tab of this league's stash; Load Saves with Undo puts it back.",
            Params = [ParamSpec.Text("Confirm", hint: "type confirm") with { Default = "confirm" }],
            Destructive = true,
        },
        ["fill_stash"] = new(Stash, "Fill Special Stash Tabs")
        {
            Description = "Puts every item the special stash tabs hold into them: currency, fragments, essences, cards, uniques, gems, flasks and the rest.",
            Params = [ParamSpec.Number("Amount", optional: true, min: 1)],
        },
        ["add_tab"] = new(Stash, "Add Stash Tab (any type)")
        {
            Params = [ParamSpec.Text("Type"), ParamSpec.Number("Count", optional: true, min: 1), ParamSpec.Text("Name", optional: true, hint: "needs a count")],
            Validate = v => v[2].Length > 0 && v[1].Length == 0 ? "A name needs a count too." : null,
        },
        ["remove_tab"] = new(Stash, "Remove Stash Tabs")
        {
            Description = "Removes the stash tabs of that name with what is in them, or every tab with \"all confirm\"; Load Saves with Undo puts them back.",
            Params = [ParamSpec.Text("Tab", hint: "name, or all confirm")],
            Destructive = true,
        },
        ["make_characters"] = new(Stash, "Make Every Ascendancy")
        {
            Description = "One level 100 character of every ascendancy on this account; Campaign also finishes the story with every waypoint.",
            Params = [ParamSpec.Choice("Story", new ChoiceOption("Start", string.Empty), new ChoiceOption("Campaign done", "campaign"))],
        },

        // ---- Panels & Tools (core modules and other mods) ----
        ["exchange"] = new(Panels, "Currency Exchange") { Description = "Opens the Currency Exchange.", Params = None },
        ["vendor_refresh"] = new(Panels, "Refresh Kirac Shop") { Description = "Refreshes the open Kirac shop for its progression-based Gold cost.", Params = None },
        ["expedition_refresh"] = new(Panels, "Refresh Expedition Vendor") { Description = "Refreshes the open Expedition vendor's stock for one faction refresh currency.", Params = None },
        ["deepwater_voyage"] = new(Panels, "Deepwater Voyage") { Description = "Opens the active Deepwater Voyage panel.", Params = None },
        ["ec"] = new(Panels, "Expanded Currencies Stash") { Params = [Args("status | deposit | list [filter] | take <name> [count|stack] | catalog [filter]")] },
        ["letrade"] = new(Panels, "LE.trade Market") { Description = "Opens LE.trade, or sets its league clock.", Params = [Args("time | day <n> [fresh] | speed <x> | pause | resume | time reset")] },
        ["vfscarabs"] = new(Panels, "Vaalforged Scarabs") { Description = "Lists the Vaalforged scarabs and their effects.", Params = None },
        ["pob"] = new(Panels, "Path of Building Import") { Description = "Previews a build from a PoB code or file, then imports it with confirm.", Params = [ParamSpec.Text("Build", hint: "<code> | file <name> | confirm | cancel")] },
        ["zoom"] = new(Panels, "Camera Zoom")
        {
            Description = "How far back the camera stands; 1 is the game's own view.",
            Params = [ParamSpec.OptionalChoice("Zoom", "Show current", "1", "2", "3", "out", "in", "off", "default")],
        },

        // ---- Player Info & Social (the server core's player commands) ----
        ["played"] = new(PlayerInfo, "Time Played") { Description = "Time spent online with this character.", Params = None },
        ["age"] = new(PlayerInfo, "Character Age") { Description = "How long ago this character was created.", Params = None },
        ["deaths"] = new(PlayerInfo, "Deaths") { Description = "How many times this character has died.", Params = None },
        ["kills"] = new(PlayerInfo, "Kills") { Description = "Experience-granting monsters slain on this character.", Params = None },
        ["remaining"] = new(PlayerInfo, "Monsters Remaining") { Description = "Alive hostile monsters remaining in this area.", Params = None },
        ["itemlevel"] = new(PlayerInfo, "Held Item Level") { Description = "Item level of the item on the cursor.", Params = None },
        ["passives"] = new(PlayerInfo, "Passive Points") { Description = "Passive skill points and the allocated passives.", Params = None },
        ["atlaspassives"] = new(PlayerInfo, "Atlas Passive Points") { Description = "Breakdown of the Atlas passive skill points.", Params = None },
        ["ladder"] = new(PlayerInfo, "League Ladder") { Description = "Top ten characters on the current league ladder.", Params = None },
        ["whois"] = new(PlayerInfo, "Who Is") { Description = "Level, class, league and current area of a character.", Params = [ParamSpec.Text("Character name")] },
        ["invite"] = new(PlayerInfo, "Party Invite") { Description = "Invites an online player to your party.", Params = [ParamSpec.Text("Character name")] },
        ["afk"] = new(PlayerInfo, "AFK") { Description = "Toggles AFK mode and the whisper autoreply.", Params = [ParamSpec.Text("Message", optional: true)] },
        ["autoreply"] = new(PlayerInfo, "Whisper Autoreply") { Description = "Sets the whisper autoreply, or clears it when empty.", Params = [ParamSpec.Text("Message", optional: true, hint: "empty clears it")] },
        ["dnd"] = new(PlayerInfo, "Do Not Disturb") { Description = "Toggles Do Not Disturb and ignores incoming chat.", Params = [ParamSpec.Text("Message", optional: true)] },
        ["donotdisturb"] = new(PlayerInfo, "Do Not Disturb (long)") { Description = "Toggles Do Not Disturb mode.", Params = [ParamSpec.Text("Message", optional: true)] },
        ["oos"] = new(PlayerInfo, "Resync Area") { Description = "Puts you and the monsters around you back where the server has them when out of sync.", Params = None },
        ["oosme"] = new(PlayerInfo, "Resync Position") { Description = "Resyncs your position with the server.", Params = None },

        // ---- Trials Tuning ----
        ["trial_spike_hit"] = new(Trials, "Spike Hit Window") { Params = [Args("<from ms> <to ms>")] },
        ["trial_spike_step"] = new(Trials, "Spike Wave Step") { Params = [ParamSpec.Number("Milliseconds", optional: true, min: 0)] },
        ["trial_spike_anim"] = new(Trials, "Spike Animation") { Params = [ParamSpec.Number("Milliseconds", optional: true, min: 0)] },
        ["trial_roomba_damage"] = new(Trials, "Roomba Damage") { Params = [Args("<life %> <es %> [radius]")] },
        ["trial_saw_damage"] = new(Trials, "Sawblade Damage") { Params = [Args("<life %> <es %> [radius]")] },
        ["trial_dart_poison"] = new(Trials, "Dart Poison") { Params = [ParamSpec.Number("Percent", optional: true, min: 0)] },
        ["trial_lava"] = new(Trials, "Hot Plate Lava") { Params = [Args("<life %> <es %> [peak s] [cold s]")] },

        // ---- Diagnostics ----
        ["state"] = new(Diagnostics, "Campaign State")
        {
            Params = [ParamSpec.OptionalChoice("Detail", "Default", "brief", "all")],
        },
        ["raw"] = new(Diagnostics, "Send Raw Message") { Params = [ParamSpec.Text("Hex bytes")], Destructive = true },
        ["ui"] = new(Diagnostics, "Open UI Kind") { Params = [ParamSpec.Text("Kind hex"), ParamSpec.Text("Extra", optional: true, hint: "[a] [b] [c] [d]")] },
        ["delve_chart"] = new(Diagnostics, "Next Delve Chart Data") { Params = [Args("<u32> <u16> [<u16> <u16> <u64> <u8> <u32> ...]")] },
        ["lastpackets"] = new(Diagnostics, "Last Packets to Log")
        {
            Description = "Writes the connection's last messages, both directions, to logs/live-gateway.log.",
            Params = [ParamSpec.Number("Count", optional: true, min: 1, hint: "default 64")],
        },

        // ---- Server & Mods (the Gateway's own commands) ----
        ["mod"] = new(Server, "List Mods") { Description = "The mods in Mods/Binaries: loaded ones with version, kind and hooks, then why others are not.", Params = None },
        ["module"] = new(Server, "List Modules") { Description = "The modules loaded at start, with version, kind and hooks, and why others did not load.", Params = None },
        ["mod_enable"] = new(Server, "Enable Mod") { Description = "Loads a mod, now and at every start.", Params = [ParamSpec.Text("Mod id")] },
        ["mod_disable"] = new(Server, "Disable Mod")
        {
            Description = "Unloads a mod and the mods that depend on it, now and at every start.",
            Warning = "Disabling all-the-commands closes this window's link to the server until it is enabled again from chat.",
            Params = [ParamSpec.Text("Mod id")],
            Destructive = true,
        },
        ["mod_reload"] = new(Server, "Reload Mods")
        {
            Description = "Reloads one mod and the mods that depend on it from its folder, or every mod; their state starts over.",
            Params = [ParamSpec.Text("Mod id", optional: true, hint: "empty: every mod")],
            Destructive = true,
        },
        ["module_reload"] = new(Server, "Reload Modules")
        {
            Description = "Hot-reloads one module and those that depend on it, or every module; their state starts over.",
            Params = [ParamSpec.Text("Module id", optional: true, hint: "empty: every module")],
            Destructive = true,
        },
        ["reload"] = new(Server, "Reload World Data")
        {
            Description = "Reads world.db again (settings, catalogues, drop tables, unique weights, overrides) without a restart.",
            Params = None,
            Destructive = true,
        },
    };

    /// <summary>The command names this catalog describes by hand.</summary>
    public static IReadOnlyCollection<string> DescribedNames => Meta.Keys;

    /// <summary>Whether this catalog describes the command by hand.</summary>
    public static bool IsDescribed(string name) => Meta.ContainsKey(name);

    /// <summary>/cluster_jewel's values (size, passives, sockets, theme, notables, passive affixes) with the size's default passive and
    /// socket counts put in where a later argument needs them.</summary>
    internal static IReadOnlyList<string> ClusterJewelDefaults(IReadOnlyList<string> values)
    {
        if (values.Count != 6) return values;
        var filled = values.ToArray();
        int size = values[0] switch { "small" => 0, "medium" => 1, _ => 2 };
        if (filled[2].Length == 0 && (filled[3].Length > 0 || filled[4].Length > 0 || filled[5].Length > 0))
            filled[2] = size.ToString(CultureInfo.InvariantCulture);
        if (filled[1].Length == 0 && filled[2].Length > 0)
            filled[1] = (size switch { 0 => 3, 1 => 4, _ => 8 }).ToString(CultureInfo.InvariantCulture);
        return filled;
    }

    /// <summary>Dresses the server's commands, sorted by category order, then title; <see cref="Mods"/> keeps the order of
    /// <see cref="ModCommands.Build"/>, by mod.</summary>
    public static IReadOnlyList<CommandEntry> Build(IEnumerable<CommandInfo> commands) =>
        [.. commands
            .Where(c => !ModCommands.IsListed(c))
            .Select(Describe)
            .Concat(ModCommands.Build(commands))
            .OrderBy(e => CategoryIndex(e.Category))
            .ThenBy(e => e.Mod.Length > 0 ? string.Empty : e.Title, StringComparer.OrdinalIgnoreCase)];

    /// <summary>Whether two server catalogs list the same commands, in the same order, with the same usage, arguments and mod.</summary>
    public static bool SameCommands(IReadOnlyList<CommandInfo> a, IReadOnlyList<CommandInfo> b) =>
        a.Count == b.Count && a.Zip(b).All(p => p.First.Name == p.Second.Name && p.First.Usage == p.Second.Usage
            && p.First.ModId == p.Second.ModId && p.First.ModName == p.Second.ModName
            && p.First.ArgumentKinds.SequenceEqual(p.Second.ArgumentKinds));

    public static int CategoryIndex(string category)
    {
        for (int i = 0; i < CategoryOrder.Count; i++)
            if (CategoryOrder[i] == category) return i;
        return CategoryOrder.Count;
    }

    /// <summary>One command's entry: the hand-written presentation where there is one, else one built from its usage.</summary>
    public static CommandEntry Describe(CommandInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        string explanation = UsageText.Explanation(info.Usage);
        Meta.TryGetValue(info.Name, out CommandMeta? meta);

        IReadOnlyList<ParamSpec> parameters = meta?.Params ?? GenericParams(info);
        return new CommandEntry(
            info.Name,
            info.Usage,
            info.ArgumentKinds,
            meta?.Category ?? Other,
            meta?.Title ?? UsageText.TitleFromName(info.Name),
            meta?.Description ?? (explanation.Length > 0 ? explanation : UsageText.ShortUsage(info.Usage)),
            parameters,
            meta?.Destructive ?? false,
            meta?.Validate)
        {
            Warning = meta?.Warning,
            FillDefaults = meta?.FillDefaults,
        };
    }

    /// <summary>Editors for a command described nowhere here: a search box for its first argument when the server says
    /// what that names, then a free-text box for the rest.</summary>
    private static IReadOnlyList<ParamSpec> GenericParams(CommandInfo info)
    {
        string shortUsage = UsageText.ShortUsage(info.Usage);
        bool takesArguments = shortUsage.Contains(' ');
        if (!takesArguments)
            return None;
        if (info.ArgumentKinds.Count > 0 && info.ArgumentKinds[0] is { Length: > 0 } kind)
            return [ParamSpec.Lookup(UsageText.TitleFromName(kind), kind), ParamSpec.Text("More arguments", optional: true)];
        return [ParamSpec.Text("Arguments", optional: shortUsage.Contains('[') && !shortUsage.Contains('<'))];
    }
}
