#nullable enable
// Gems up to level 40 and 100% quality. Compiled by LocalExile's ModHost against the live Gateway, like
// AllTheCommandsLocalExileEntry.cs; the rules are in GemLevels.cs.
//
// - /gem: takes the place of GM Commands' /gem (levels up to the cap, quality up to 20), only for a player who has that
//   command. Same arguments, so the window's Create Gem runs it too.
// - The levels: GemType.Thresholds of the item catalogs' gems is replaced (by reflection: it is init-only) with
//   GemLevels.Thresholds, and put back when the mod unloads. Without this mod such a gem is one at its cap. The client half shows
//   the level (GemLevelHooks.cs).
//
// Gateway APIs used:
// - ItemCatalog.All / Gem / FindGem / Create, GemType.ExperienceFor; Program.Items, Game.HardModeItems (Ruthless's, built
//   when its first character logs in, hence the PlayerStatSources subscription);
// - SkillCatalog.MaxLevelAt / PlayerLevelReq: the levels the skill has, the character level one needs;
// - GameEvents.CommandsBuilding; Game.ItemsOf + InstanceItems.InventoryChange: the delivery /item uses.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using DualMod.AllTheCommands.Server;
using GameServer.Core;
using GameServer.Core.Protocol.Instance;

public sealed class GemGatewayCommand : IDisposable
{
    public const string Name = "gem";
    public const string Usage = "/gem <name> [level] [quality] (a gem into the inventory, level 1 to 40 (less where the skill has fewer), quality 0 to 100, e.g. /gem Fireball 40 100, /gem Ice Nova of Frostbolts, /gem Vaal Fireball 5; above its cap it is corrupted)";

    private static readonly PropertyInfo? ThresholdsOf = typeof(ItemCatalog.GemType).GetProperty(nameof(ItemCatalog.GemType.Thresholds));

    private readonly string _owner;
    private readonly Action<string> _log;
    private readonly Lock _gate = new();
    private readonly List<(ItemCatalog.GemType Gem, IReadOnlyList<int> Game)> _raised = [];
    private readonly IDisposable _sources;
    private ItemCatalog? _stock, _hardMode;
    private IDisposable? _commands;
    private long _revision = -1;
    private bool _disposed;

    private GemGatewayCommand(string owner, Action<string> log)
    {
        (_owner, _log) = (owner, log);
        // Game's statics are not touched here: before the game data is loaded that would break the type for good.
        RaiseAll(Program.Items, null);
        _sources = GameEvents.PlayerStatSources.Add(owner, (_, sources) => { RaiseAll(Program.Items, Game.HardModeItems); return sources; });
        SubscribeLast();
    }

    public static GemGatewayCommand Register(string owner, Action<string> log) => new(owner, log);

    /// <summary>Makes the catalogs in use count the higher levels, those that do not yet.</summary>
    private void RaiseAll(ItemCatalog? stock, ItemCatalog? hardMode)
    {
        if (ReferenceEquals(stock, _stock) && ReferenceEquals(hardMode, _hardMode)) return;
        lock (_gate)
        {
            if (_disposed) return;
            if (!ReferenceEquals(stock, _stock)) Raise(stock);
            if (!ReferenceEquals(hardMode, _hardMode)) Raise(hardMode);
            (_stock, _hardMode) = (stock, hardMode);
        }
    }

    private void Raise(ItemCatalog? catalog)
    {
        if (catalog is null) return;
        try
        {
            foreach (var type in catalog.All)
                if (catalog.Gem(type) is { Thresholds: not GemLevels.Thresholds } gem)
                {
                    var game = gem.Thresholds;
                    ThresholdsOf!.SetValue(gem, new GemLevels.Thresholds(game));
                    _raised.Add((gem, game));
                }
        }
        catch (Exception ex)
        {
            _log($"[all-the-commands] gem levels above the cap are not available on this LocalExile: {ex.Message}");
        }
    }

    /// <summary>
    /// GM Commands adds its /gem over whatever is there, and mods run in the order they subscribed, so this one has to be the
    /// last subscriber: when another mod has subscribed since (GameEvent.Revision), it subscribes again for the next table.
    /// </summary>
    private void SubscribeLast()
    {
        lock (_gate)
        {
            if (_disposed || GameEvents.CommandsBuilding.Revision == _revision) return;
            _commands?.Dispose();
            _commands = GameEvents.CommandsBuilding.Add(_owner, Build);
            _revision = GameEvents.CommandsBuilding.Revision;
        }
    }

    private ChatCommands Build(ChatCommands commands, Player player)
    {
        SubscribeLast();
        // Only where the player already has a /gem: the server without GM Commands gives none.
        return commands.Usages.Any(c => c.Name.Equals(Name, StringComparison.OrdinalIgnoreCase))
            ? commands.Add(Name, Usage, args => GiveAsync(player, args), Name)
            : commands;
    }

    /// <summary>A gem of the variant at a level (1 to <see cref="Highest"/>) and quality; corrupted above its cap.</summary>
    public static Item Make(ItemCatalog.BaseType type, ItemCatalog.GemType gem, ItemCatalog.GemVariant variant, int level, int quality) =>
        ItemCatalog.Create(type) with
        {
            GemExperience = GemLevels.ExperienceOf(level, gem.MaxLevel) ?? gem.ExperienceFor(level),
            GemVariant = variant.Index,
            Quality = (byte)Math.Clamp(quality, 0, GemLevels.MaxQuality),
            Corrupted = level > gem.MaxLevel,
        };

    /// <summary>The highest level the variant can be given: the last its skill has data for, or its corrupted level.</summary>
    public static int Highest(Player player, ItemCatalog.GemType gem, ItemCatalog.GemVariant variant) =>
        GemLevels.Highest(gem.MaxLevel, Game.SkillsFor(player).MaxLevelAt(variant.Effect, int.MaxValue));

    private static async Task GiveAsync(Player player, string[] args)
    {
        var items = Game.ItemsFor(player);
        string? problem = items.Error;
        if (problem is null && GemLevels.Parse(args, out problem) is var (name, level, quality))
        {
            if (items.FindGem(name) is not var (type, variant) || items.Gem(type) is not { } gem) problem = $"No gem \"{name}\"";
            else if (!type.Supported) problem = $"{variant.Name} cannot be written by the server yet";
            else if (Highest(player, gem, variant) is var highest && (level < 1 || level > highest)) problem = $"{variant.Name} has levels 1 to {highest}";
            else
            {
                var inventory = Game.ItemsOf(player);
                byte main = PlayerInventories.MainInventory;
                if (inventory.FreeCell(main, type.Width, type.Height, Game.ShapeOf) is not { } cell) problem = "No room in the inventory";
                else
                {
                    var added = inventory.Put(main, new InventoryItem(inventory.NewItemId(), cell.X, cell.Y, Make(type, gem, variant, level, quality)));
                    await Program.Send(player, InstanceItems.InventoryChange(PlayerInventories.InventoryId(main), inventory.NextRevision(main), [], [added]),
                        $"0x00bf inventory 1: /gem {variant.Name} (variant {variant.Index}) level {level}, {quality}% quality");
                    if (Game.SkillsFor(player).PlayerLevelReq(variant.Effect, level) is int needs && needs > player.Pools.Level)
                        await player.Commands!.Reply($"{variant.Name} level {level} needs character level {needs}.");
                }
            }
        }
        if (problem is not null) await player.Commands!.Reply(problem);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _commands?.Dispose();
            _sources.Dispose();
            // The game's own lists back, so nothing of an unloaded mod stays reachable from the catalogs.
            foreach (var (gem, game) in _raised) ThresholdsOf!.SetValue(gem, game);
            _raised.Clear();
        }
    }
}
