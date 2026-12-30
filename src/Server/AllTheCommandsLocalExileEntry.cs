#nullable enable
// LocalExile Gateway IMod entry point for 'all-the-commands'. LocalExile's ModHost compiles this file at load time against
// the live Gateway (GameServer.Modding, GameServer.Gateway, game.dll), so it is the only file that touches Gateway types.
//
// Gateway APIs used (all public, no LocalExile changes):
// - Program.Commands(player).Usages: every chat command the player can type (the Gateway's, the modules' and the mods'),
//   with name, usage and argument kinds exactly as registered.
// - Program.Commands(player) + GameEvents.RunCommandsBuilding + ChatCommands.RunAsync: the same path a typed chat
//   command takes (Modules/Core/Game/Player/Messages.cs), with Reply wrapped so the window also gets the replies.
// - Program.GameLogicOrNull.CompletionValues(kind): the catalogs the commands look their arguments up in.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DualMod.AllTheCommands.Server;
using DualMod.AllTheCommands.Server.Foulborn;
using DualMod.AllTheCommands.Shared;
using GameServer.Modding;
using LocalExile.Client.Sdk.Extend;
using LocalExile.Client.ServerBridge;

public sealed class AllTheCommandsLocalExileEntry : IMod, IDisposable
{
    private LocalExileGatewayHost? _gatewayHost;
    private AllTheCommandsServerMod? _serverMod;
    private FoulbornServer? _foulborn;
    private IDisposable? _voidstones;
    private IDisposable? _atlasAll;
    private IDisposable? _autoDoors;
    private IDisposable? _shroudWalker;
    private IDisposable? _campaignReset;
    private IDisposable? _recipesUnlock;
    private IDisposable? _wombgifts;
    private IDisposable? _hiveblood;
    private IDisposable? _stashUpgrade;
    private IDisposable? _stashClear;
    private IDisposable? _dust;
    private IDisposable? _customStatRows;
    private IDisposable? _gems;
    private CommandOverrides? _overrides;

    public void Load(IModContext mod)
    {
        // LECE's host claims every 0xA0 envelope, which hides other mods' channels from them (expandedcurrencies and
        // others that read Client.OnRuleset themselves). The wrapper only claims the bus's own channels.
        ChannelScopedGatewayAdapter? adapter = ChannelScopedGatewayAdapter.TryWrapDefault(typeof(GameEvents).Assembly, out string? adapterError);
        if (adapter is null)
            mod.Log($"[all-the-commands] could not scope the ruleset hook, other mods' 0xA0 channels may be blocked: {adapterError}");

        _gatewayHost = LocalExileGatewayHost.Create(mod, builder =>
        {
            builder
                // LECE's defaults (its ServerVersion follows the build it supports) with our ruleset and channel.
                .WithBridgeOptions(new LocalExileGatewayHostOptions().BridgeOptions with
                {
                    HostRulesetId = IRulesetRegistry.DefaultHostChannelRulesetId,
                    DefaultChannel = AllTheCommandsProtocol.ChannelName,
                })
                .WithBus(
                    attach: true,
                    onDispatchError: (owner, ex) => mod.Log($"[all-the-commands] bus '{owner}' failed: {ex.Message}"));
            if (adapter is not null)
                builder.WithAdapter(adapter);
        });

        // settings.json: enabled off refuses every request with a message (the handlers stay attached so the window says
        // why instead of timing out); free mode (no game rules) only when the server's owner turned it on.
        Settings settings = new(Enabled: true, FreeMode: false);
        try { settings = mod.Settings<Settings>(); }
        catch (Exception ex) { mod.Log($"[all-the-commands] settings unreadable, using enabled on, free mode off: {ex.Message}"); }
        bool allowFree = settings.FreeMode;

        var commandHost = new GatewayCommandHost(_gatewayHost);
        var access = new ServerAccess(commandHost, settings.Enabled, mod.Log);
        _serverMod = new AllTheCommandsServerMod(_gatewayHost.Bridge, commandHost, mod.Log, access);
        _serverMod.Attach();

        // This mod's own chat commands, listed in the window with every other (VoidstonesGatewayCommand.cs,
        // AtlasAllGatewayCommand.cs, AutoDoorsGatewayCommand.cs, ShroudWalkerGatewayCommand.cs, CampaignResetGatewayCommand.cs,
        // RecipeUnlockGatewayCommand.cs).
        // Typed or run from the window, they follow the window's rules: only with enabled on, and only for a player whose
        // chat command table passes ServerAccess (Handler.Voidstones, Handler.AtlasAll, Handler.AutoDoors, Handler.ShroudWalker, Handler.WaypointsReset, Handler.QuestsReset, Handler.RecipesUnlock, Handler.Wombgifts, Handler.Hiveblood, Handler.StashUpgrade, Handler.StashClear, Handler.Dust).
        if (settings.Enabled)
        {
            _voidstones = VoidstonesGatewayCommand.Register(mod.Manifest.Id, access);
            _atlasAll = AtlasAllGatewayCommand.Register(mod.Manifest.Id, access);
            // /auto_doors and /shroud_walker keep each character's choice in data/mods/all-the-commands/toggles.json.
            var toggles = new ToggleStore(ToggleStore.DefaultPath, mod.Log);
            _autoDoors = AutoDoorsGatewayCommand.Register(mod.Manifest.Id, access, mod.Log, toggles);
            _shroudWalker = ShroudWalkerGatewayCommand.Register(mod.Manifest.Id, access, mod.Log, toggles);
            _campaignReset = CampaignResetGatewayCommand.Register(mod.Manifest.Id, access);
            _recipesUnlock = RecipeUnlockGatewayCommand.Register(mod.Manifest.Id, access);
            _wombgifts = BreachGiftsGatewayCommand.RegisterWombgifts(mod.Manifest.Id, access, mod.Log);
            _hiveblood = BreachGiftsGatewayCommand.RegisterHiveblood(mod.Manifest.Id, access, mod.Log);
            _stashUpgrade = StashUpgradeGatewayCommand.Register(mod.Manifest.Id, access, mod.Log);
            _stashClear = StashClearGatewayCommand.Register(mod.Manifest.Id, access, mod.Log);
            _dust = SettlersDustGatewayCommand.Register(mod.Manifest.Id, access, mod.Log);
            // /gem and gem codes up to level 40, 100% quality (GemGatewayCommand.cs), where the player has /gem already.
            _overrides = new CommandOverrides(mod.Manifest.Id);
            _gems = GemGatewayCommand.Register(mod.Manifest.Id, _overrides, mod.Log);
            // /stash_add with the special tabs (StashAddGatewayCommand.cs), where the player has /stash_add already.
            StashAddGatewayCommand.Register(_overrides, mod.Log);
        }

        // The Mods rows the client half appends for stats no stock row carries (CustomStatRowsGatewayHost.cs), before the
        // Creator's free-mode list is built from the catalog.
        if (allowFree) _customStatRows = CustomStatRowsGatewayHost.Register(mod.Manifest.Id, mod.Log);

        // The Foulborn Creator tab (FoulbornGatewayHost.cs): the item data and the item itself come from the live Gateway.
        LocalExileGatewayHost host = _gatewayHost;
        _foulborn = new FoulbornServer(_gatewayHost.Bridge, new FoulbornGatewayHost(
            connectionId => host.TryGetPlayer(connectionId, out object? obj) && obj is Player p && !p.Closed ? p : null,
            mod.Log), access, allowFree, mod.Log);
        _foulborn.Attach();

        // The unique roll editor (UniqueRollsGatewayHost.cs), on the GM Commands channel.
        _serverMod.AttachRolls(new UniqueRollsGatewayHost(
            connectionId => host.TryGetPlayer(connectionId, out object? obj) && obj is Player p && !p.Closed ? p : null,
            mod.Log));
        mod.Log($"Loaded 'all-the-commands' (GM Commands window bridge, Item Creator, free mode {(allowFree ? "on" : "off")})" +
            (settings.Enabled ? "." : "; turned off by its enabled setting: every request is refused."));
    }

    /// <summary>settings.json, as LocalExile binds it.</summary>
    private sealed record Settings(bool Enabled, bool FreeMode);

    public void Dispose()
    {
        _shroudWalker?.Dispose();
        _shroudWalker = null;
        _campaignReset?.Dispose();
        _campaignReset = null;
        _recipesUnlock?.Dispose();
        _recipesUnlock = null;
        _wombgifts?.Dispose();
        _wombgifts = null;
        _overrides?.Dispose();
        _overrides = null;
        _gems?.Dispose();
        _gems = null;
        _hiveblood?.Dispose();
        _hiveblood = null;
        _stashUpgrade?.Dispose();
        _stashUpgrade = null;
        _stashClear?.Dispose();
        _stashClear = null;
        _dust?.Dispose();
        _dust = null;
        _autoDoors?.Dispose();
        _autoDoors = null;
        _atlasAll?.Dispose();
        _atlasAll = null;
        _voidstones?.Dispose();
        _voidstones = null;
        _foulborn?.Dispose();
        _foulborn = null;
        _customStatRows?.Dispose();
        _customStatRows = null;
        _serverMod?.Dispose();
        _serverMod = null;
        _gatewayHost?.Dispose();
        _gatewayHost = null;
    }

    private sealed class GatewayCommandHost(LocalExileGatewayHost gatewayHost) : ICommandHost
    {
        private static readonly TimeSpan ValuesLifetime = TimeSpan.FromMinutes(2);
        private readonly ConcurrentDictionary<string, (DateTime Built, IReadOnlyList<ValueOption> Values)> _values =
            new(StringComparer.OrdinalIgnoreCase);

        private Player? PlayerOf(string connectionId) =>
            gatewayHost.TryGetPlayer(connectionId, out object? obj) && obj is Player p && !p.Closed ? p : null;

        public (IReadOnlyList<CommandInfo>? Commands, string? Error) GetCommands(string connectionId)
        {
            if (PlayerOf(connectionId) is not { } player)
                return (null, "The character is not in game.");

            // The table a typed command gets (the Gateway's own commands, then every module's and mod's); building it
            // only captures the player in the handlers, none runs.
            return ([.. Program.Commands(player).Usages
                .Where(c => !c.Name.Equals("commands", StringComparison.OrdinalIgnoreCase))
                .Select(c => new CommandInfo(c.Name, c.Usage, c.Arguments ?? []))], null);
        }

        public IReadOnlyDictionary<string, CommandMod> GetMods(string connectionId)
        {
            var mods = new Dictionary<string, CommandMod>(StringComparer.OrdinalIgnoreCase);
            if (PlayerOf(connectionId) is not { } player) return mods;

            // The subscribers run one by one on a table of their own, as GameEvents.RunCommandsBuilding does: what is new
            // after one is its. No handler runs.
            var table = new ChatCommands { Send = (_, _) => Task.CompletedTask, Reply = _ => Task.CompletedTask };
            var steps = new List<(string Owner, IReadOnlyDictionary<string, string> After)>();
            foreach (var (owner, run) in GameEvents.CommandsBuilding.Subscribers(player))
            {
                table = run(table, player);
                steps.Add((owner, UsagesOf(table)));
            }

            // Only mods: a module's commands are the server's own. (ModHost.LoadedModContent is newer than 0.7.3-beta.)
            var names = Program.ServerMods.Mods().Where(m => m.Error is null).GroupBy(m => m.Id, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => ModName(g.First().Id, System.IO.Path.Combine(Program.ServerMods.Folder, g.First().Id)),
                    StringComparer.OrdinalIgnoreCase);
            foreach (var (command, owner) in CommandOwners.Of(steps, UsagesOf(Program.Commands(player))))
                if (names.TryGetValue(owner, out string? name)) mods[command] = new CommandMod(owner, name);
            return mods;
        }

        private static IReadOnlyDictionary<string, string> UsagesOf(ChatCommands table) =>
            table.Usages.GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Usage, StringComparer.OrdinalIgnoreCase);

        /// <summary>The name in the mod's mod.json, or its id.</summary>
        private static string ModName(string id, string directory)
        {
            try
            {
                using var manifest = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(directory, ModHost.ManifestFile)));
                return manifest.RootElement.TryGetProperty("name", out var name) && name.GetString() is { } text && !string.IsNullOrWhiteSpace(text)
                    ? text.Trim() : id;
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException)
            {
                return id;
            }
        }

        public async Task<CommandRunResult> RunAsync(string connectionId, string commandLine, CancellationToken cancellationToken)
        {
            if (PlayerOf(connectionId) is not { } player)
                throw new InvalidOperationException("The character is not in game.");

            // The mods' commands built once on the player's own wire (set when the player came in game), their replies
            // still going to chat and also collected for the window. Only the window's offered commands get here (ExecuteAsync).
            ChatCommands wire = (player.Commands ?? Program.Commands(player)).Emptied();
            var replies = new List<string>();
            var capturing = GameEvents.RunCommandsBuilding(player, new ChatCommands
            {
                Send = wire.Send,
                Reply = async text =>
                {
                    lock (replies)
                        replies.AddRange(text.Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0));
                    await wire.Reply(text);
                },
            });

            // Handlers reply through player.Commands, so it is this table while the command runs.
            player.Commands = capturing;
            bool handled;
            try
            {
                handled = await capturing.RunAsync(commandLine);
            }
            finally
            {
                // Always put back a table with no handlers (as Program.ForgetCommands does), even for a player who left
                // meanwhile: nothing of this run, or of a mod unloaded during it, stays reachable. Typed commands build
                // their own table each time.
                player.Commands = wire;
            }

            lock (replies)
                return new CommandRunResult(handled, [.. replies]);
        }

        public IEnumerable<ValueOption>? GetValues(string connectionId, string kind) =>
            kind.Equals(AllTheCommandsProtocol.StashTabKind, StringComparison.OrdinalIgnoreCase) ? OfPlayer(connectionId, StashUpgradeGatewayCommand.Choices)
                : kind.Equals(AllTheCommandsProtocol.StashClearKind, StringComparison.OrdinalIgnoreCase) ? OfPlayer(connectionId, StashClearGatewayCommand.Choices)
                : GetValues(kind);

        private IEnumerable<ValueOption>? OfPlayer(string connectionId, Func<Player, IReadOnlyList<(string Value, string Detail)>> choices) =>
            PlayerOf(connectionId) is { } player ? choices(player).Select(c => new ValueOption(c.Value, c.Detail)) : null;

        public IEnumerable<ValueOption>? GetValues(string kind)
        {
            DateTime now = DateTime.UtcNow;
            if (_values.TryGetValue(kind, out var cached) && now - cached.Built < ValuesLifetime)
                return cached.Values;

            if ((ModValues(kind) ?? Program.GameLogicOrNull?.CompletionValues(kind)) is not { } values)
                return null;

            IReadOnlyList<ValueOption> list = [.. values.Select(v => new ValueOption(v.Value, v.Detail ?? string.Empty))];
            if (kind.Equals("item", StringComparison.OrdinalIgnoreCase)) list = ItemSuggestions.FindableByCommand(list);
            if (kind.ToLowerInvariant() is "item" or AllTheCommandsProtocol.UniqueJewelKind or AllTheCommandsProtocol.RadiusJewelKind)
                list = WithLooks(list);
            _values[kind] = (now, list);
            return list;
        }

        /// <summary>Adds what an item suggestion looks like: whether it is a unique, its inventory art and its size.</summary>
        private static IReadOnlyList<ValueOption> WithLooks(IReadOnlyList<ValueOption> values)
        {
            try
            {
                var uniques = new Dictionary<string, (string Base, string? Identity)>(StringComparer.OrdinalIgnoreCase);
                foreach (var definition in GameDataCatalog.Uniques) uniques.TryAdd(definition.Name, (definition.BaseTypeId, definition.VisualIdentityId));
                return [.. values.Select(v =>
                {
                    // A base is listed by its name with its id as the detail, or the other way round where names repeat.
                    var (uniqueBase, identity) = v.Detail.StartsWith("Metadata/", StringComparison.Ordinal) || v.Value.StartsWith("Metadata/", StringComparison.Ordinal)
                        ? (null, null) : uniques.GetValueOrDefault(v.Value);
                    string id = uniqueBase ?? (v.Value.StartsWith("Metadata/", StringComparison.Ordinal) ? v.Value : v.Detail);
                    var type = Program.Items.Find(id);
                    string? art = uniqueBase is null ? FoulbornGameCatalog.Art.ForBase(id) : FoulbornGameCatalog.Art.ForUnique(v.Value, id, identity);
                    return v with { Unique = uniqueBase is not null || v.Detail == "unique", Art = art, Width = type?.Width ?? 1, Height = type?.Height ?? 1 };
                })];
            }
            catch (Exception ex)
            {
                // The names alone are enough to run the command.
                Console.Error.WriteLine($"[all-the-commands] item suggestions without pictures: {ex.Message}");
                return [.. values.Select(v => v with { Unique = v.Detail == "unique" })];
            }
        }

        /// <summary>
        /// Kinds the Gateway's CompletionValues does not know, built here from its public catalogs for the GM commands
        /// that take them: Impossible Escape's keystones (ImpossibleEscapeCatalogue, matched by name), cluster jewel
        /// themes (ClusterJewels.Themes; /cluster_jewel takes the name with underscores) and cluster notables (the
        /// AfflictionNotable* Mods, by Id) and the affixes of its small passives.
        /// </summary>
        private static IEnumerable<(string Value, string Detail)>? ModValues(string kind) => kind switch
        {
            AllTheCommandsProtocol.KeystoneKind => ImpossibleEscapeCatalogue.All
                .Select(k => k.Name).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .Select(n => (n, "keystone")),
            AllTheCommandsProtocol.ClusterThemeKind => ClusterJewels.Themes
                .Where(t => t.Name.Length > 0)
                .GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => (g.Key.Replace(' ', '_').ToLowerInvariant(), ThemeDetail(g.Key, [.. g.OrderBy(t => t.Size)]))),
            AllTheCommandsProtocol.ClusterNotableKind => ClusterNotables(),
            AllTheCommandsProtocol.ClusterAffixKind => ClusterAffixes(),
            // /unique_jewel and /radius_jewel take the whole name, spaces and all, as their only argument.
            AllTheCommandsProtocol.UniqueJewelKind => UniqueJewelCatalogue.Global.Concat(UniqueJewelCatalogue.Special)
                .GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                .Select(e => (e.Name, e.Corrupted ? $"{e.Base}, corrupted" : e.Base))
                .Concat(OtherUniqueJewels()),
            AllTheCommandsProtocol.RadiusJewelKind => RadiusJewelCatalogue.All
                .GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                .Select(e => (e.Name, e.Base)),
            AllTheCommandsProtocol.TimelessKind => TimelessJewelCatalog.All
                .Select(e => (TimelessToken(e), $"{e.Name} ({e.Faction}, seed {e.DisplayedMinSeed}-{e.DisplayedMaxSeed})")),
            AllTheCommandsProtocol.TimelessConquerorKind => TimelessJewelCatalog.All
                .SelectMany(e => e.Conquerors.Select(c => (c.Name, $"{e.Name} ({TimelessToken(e)})"))),
            _ => null,
        };

        /// <summary>
        /// The cluster notables: AfflictionNotable* Mods, sent by Id. Their Mods.dat name is just "Notable", so the
        /// shown name is that of the passive its stat grants (PassiveTreeExpansionSpecialSkills; the stat's own words are
        /// often an old name: local_affliction_notable_grounded_commander is Introspection), or the stat's words when the
        /// table has none. Two that grant a passive of the same name show the words too.
        /// </summary>
        private static IEnumerable<(string Value, string Detail)> ClusterNotables()
        {
            var list = ClusterNotableNames().ToList();
            var twice = list.GroupBy(n => n.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1)
                .Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return list.Select(n => (n.Id, twice.Contains(n.Name) && !n.Words.Equals(n.Name, StringComparison.OrdinalIgnoreCase)
                ? $"{n.Name} ({n.Words})" : n.Name));
        }

        private static IEnumerable<(string Id, string Name, string Words)> ClusterNotableNames()
        {
            var passiveNames = new Dictionary<string, string>(StringComparer.Ordinal);
            if (GameServer.Core.ClientTables.TableOrNull("PassiveTreeExpansionSpecialSkills") is { } special
                && GameServer.Core.ClientTables.TableOrNull("PassiveSkills") is { } passives
                && GameServer.Core.ClientTables.TableOrNull("Stats") is { } statRows)
                foreach (var row in special)
                    if (statRows.Row(row.Int("StatsKey"))?.Text("Id") is { Length: > 0 } statId
                        && passives.Row(row.Int("PassiveSkillsKey"))?.Text("Name") is { Length: > 0 } passive)
                        passiveNames.TryAdd(statId, passive);

            foreach (var mod in Program.Items.Mods.All
                .Where(m => m.Id.StartsWith("AfflictionNotable", StringComparison.Ordinal))
                .GroupBy(m => m.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First()))
            {
                const string Prefix = "local_affliction_notable_";
                string stat = mod.Stats.Select(s => s.Name).FirstOrDefault(n => n.StartsWith(Prefix, StringComparison.Ordinal)) ?? "";
                string words = stat.Length > Prefix.Length ? stat[Prefix.Length..] : mod.Id["AfflictionNotable".Length..];
                words = System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(words.Replace('_', ' ').Trim());
                yield return (mod.Id, passiveNames.GetValueOrDefault(stat) ?? words, words);
            }
        }

        /// <summary>
        /// The affixes of a cluster jewel's small passives ("Added Small Passive Skills also grant: ...", "... have 35%
        /// increased Effect"): the prefixes and suffixes with such a stat, sent by Id and shown at the highest values,
        /// which /cluster_jewel gives them. Tiers of different jewel sizes that read the same are listed once.
        /// </summary>
        private static IEnumerable<(string Value, string Detail)> ClusterAffixes() =>
            Program.Items.Mods.All
                .Where(m => m.GenerationType is 1 or 2
                    && m.Stats.Any(s => s.Name.StartsWith("local_affliction_jewel_small_nodes_", StringComparison.Ordinal)))
                .Select(m => (m.Id, string.Join(" / ", FoulbornGameCatalog.ValueLines(m, m.MaxValues()))))
                .GroupBy(a => a.Item2.Length > 0 ? a.Item2 : a.Id, StringComparer.Ordinal)
                .Select(g => g.First());

        /// <summary>
        /// Unique jewels the Gateway's UniqueJewelCatalogue leaves out but UniqueCatalog makes: the encounter jewels
        /// (Sublime Vision, Watcher's Eye, ...) and the radius ones (The Light of Meaning, ...). Picking one loads its
        /// rolls, and the window builds it through UniqueCatalog (UniqueRollsGatewayHost), as it does a radius jewel.
        /// Cluster, timeless and Impossible Escape jewels have their own commands and stay out.
        /// </summary>
        private static IEnumerable<(string Value, string Detail)> OtherUniqueJewels()
        {
            var listed = new HashSet<string>(UniqueJewelCatalogue.Names, StringComparer.OrdinalIgnoreCase);
            foreach (var definition in GameDataCatalog.Uniques)
            {
                string id = definition.BaseTypeId;
                if (!id.StartsWith("Metadata/Items/Jewels/", StringComparison.Ordinal)
                    || id.Contains("PassiveTreeExpansion", StringComparison.Ordinal)
                    || id.Contains("JewelTimeless", StringComparison.Ordinal)
                    || definition.Name.Equals("Impossible Escape", StringComparison.OrdinalIgnoreCase)
                    || !listed.Add(definition.Name))
                    continue;
                string baseName = Program.Items.ById(id)?.Name ?? id[(id.LastIndexOf('/') + 1)..];
                yield return (definition.Name, definition.Corrupted ? $"{baseName}, corrupted" : baseName);
            }
        }

        /// <summary>A timeless jewel's argument: the first word of its name ("Lethal"), which /timeless finds by
        /// containment; the whole name when another jewel shares that word.</summary>
        private static string TimelessToken(TimelessJewelCatalog.Entry entry)
        {
            string first = entry.Name.Split(' ')[0];
            return TimelessJewelCatalog.All.Count(e => e.Name.Contains(first, StringComparison.OrdinalIgnoreCase)) == 1
                ? first
                : entry.Name.Replace(' ', '_');
        }

        /// <summary>A theme as "Aura Effect (medium, no longer drops): 3% increased effect of Non-Curse Auras from your
        /// Skills": its sizes, those the game no longer gives a new jewel marked, and what each small passive grants.</summary>
        private static string ThemeDetail(string name, IReadOnlyList<ClusterJewels.Theme> themes)
        {
            string sizes = string.Join("; ", themes.Select(t => SizeName(t.Size) + (t.Retired ? ", no longer drops" : "")).Distinct());
            string grants = string.Join(" / ", themes.Select(t => string.Join(", ", FoulbornGameCatalog.StatLines(t.Stats)))
                .Where(l => l.Length > 0).Distinct());
            return grants.Length > 0 ? $"{name} ({sizes}): {grants}" : $"{name} ({sizes})";
        }

        private static string SizeName(int size) => size switch { 0 => "small", 1 => "medium", _ => "large" };
    }
}
