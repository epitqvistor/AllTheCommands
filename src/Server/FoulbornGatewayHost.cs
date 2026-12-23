#nullable enable
// The Foulborn Creator's Gateway side for 'all-the-commands'. Like AllTheCommandsLocalExileEntry.cs, LocalExile's ModHost
// compiles this file at load time against the live Gateway and the Game module (mod.json depends on Game), so it is the
// only place the Creator touches game types. Everything it reads and calls is LocalExile's own:
// - ItemCatalog / ItemCrafter.Craftable: the craftable bases, their implicits, classes, sockets;
// - UniqueCatalog (Game.UniquesFor): the uniques, their own roll ranges (RollsOf) and Create, which gives a unique its
//   name word, art and sockets;
// - MutatedUniqueCatalog.MutatedModsFor: each unique's MutatedUnique* (Foulborn) modifiers; an item with one gets
//   Item.Foulborn, as MutatedUniqueCatalog.Mutate and the Breach module mark it;
// - ItemRolls (Game.RollsFor): a base's affix pool at an item level, its rare limits, rare names, its corruption
//   implicits; Mods.dat's Searing Exarch and Eater of Worlds implicits (the ones Eldritch Embers and Ichors add);
// - EssenceCrafting (Game.EssencesFor): the modifier each essence forces on each item class;
// - StatDescriptions: the client's wording of modifiers (the server words nothing itself);
// - Game.ItemsOf + PlayerInventories + InstanceItems.InventoryChange + Program.Send: the delivery /item uses.
// Unique implicits follow the Exciting Items mod's Wild mode and default blacklist (that mod's code is private to it).

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using DualMod.AllTheCommands.Server.Foulborn;
using DualMod.AllTheCommands.Shared;
using GameServer.Core;
using GameServer.Core.Protocol.Instance;

public sealed class FoulbornGatewayHost(Func<string, Player?> playerOf, Action<string> log) : IFoulbornHost
{
    public IFoulbornCatalog? CatalogFor(string connectionId, out string? error)
    {
        if (playerOf(connectionId) is not { } player)
        {
            error = "The character is not in game.";
            return null;
        }
        var items = Game.ItemsFor(player);
        if (items.Error is { } dataError)
        {
            error = dataError;
            return null;
        }
        error = null;
        var catalog = FoulbornGameCatalog.For(items, Game.UniquesFor(player), Game.RollsFor(player), Game.EssencesFor(player));
        if (!ReferenceEquals(Interlocked.Exchange(ref _reported, catalog), catalog))
        {
            log(catalog.WikiReport);
            log(catalog.LegacyReport);
        }
        return catalog;
    }

    FoulbornGameCatalog? _reported;

    /// <summary>A new gem, corrupted when the code says so; one above its cap is whatever the code says.</summary>
    internal static Item GemOf(Item made, FoulbornItemCode code) => made with { Corrupted = made.Corrupted || code.Corrupted };

    public async Task<FbBuildOutcome> SimpleAsync(string connectionId, FoulbornItemCode code, CancellationToken cancellationToken)
    {
        if (playerOf(connectionId) is not { } player)
            return new FbBuildOutcome(false, false, "The character is not in game.", null);
        var items = Game.ItemsFor(player);
        if (items.Error is { } dataError) return new FbBuildOutcome(false, false, dataError, null);
        Item item;
        ItemCatalog.BaseType type;
        string label;
        if (code.Gem is { } gemName)
        {
            // Every variant of every gem, the ones /gem does not offer (3.29's disabled Awakened supports) included: the
            // exact name, or the name with " Support" (a partial name would make an arbitrary gem).
            var found = items.All.Select(t => (Type: t, Gem: items.Gem(t))).Where(x => x.Gem is not null)
                .SelectMany(x => x.Gem!.Variants.Select(v => (x.Type, Gem: x.Gem!, Variant: v)))
                .OrderBy(x => x.Variant.Name.Equals(gemName, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .FirstOrDefault(x => x.Variant.Name.Equals(gemName, StringComparison.OrdinalIgnoreCase)
                    || x.Variant.Name.Equals(gemName + " Support", StringComparison.OrdinalIgnoreCase));
            if (found.Type is null) return new FbBuildOutcome(false, false, $"No gem \"{gemName}\".", null);
            if (!found.Type.Supported) return new FbBuildOutcome(false, false, $"{found.Variant.Name} cannot be written by the server yet.", null);
            // Up to level 40 (GemLevels.cs); anything past the cap is corrupted.
            int level = Math.Clamp(code.GemLevel, 1, GemGatewayCommand.Highest(player, found.Gem, found.Variant));
            item = GemOf(GemGatewayCommand.Make(found.Type, found.Gem, found.Variant, level, code.Quality), code);
            (type, label) = (found.Type, $"{found.Variant.Name} {level}/{code.Quality}" + (level < code.GemLevel ? $" (the highest it goes is {level})" : ""));
        }
        else
        {
            string name = code.Item ?? "";
            if (items.All.FirstOrDefault(t => t.Supported && t.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is not { } found)
                return new FbBuildOutcome(false, false, $"No item \"{name}\".", null);
            (item, type, label) = (ItemCatalog.Create(found), found, found.Name);
        }
        cancellationToken.ThrowIfCancellationRequested();
        var inventory = Game.ItemsOf(player);
        if (inventory.FreeCell(PlayerInventories.MainInventory, type.Width, type.Height, Game.ShapeOf) is not { } cell)
            return new FbBuildOutcome(false, false, $"No room in the inventory for {label}.", null, NoRoom: true);
        var added = inventory.Put(PlayerInventories.MainInventory, new InventoryItem(inventory.NewItemId(), cell.X, cell.Y, item));
        await Program.Send(player, InstanceItems.InventoryChange(PlayerInventories.InventoryId(PlayerInventories.MainInventory),
            inventory.NextRevision(PlayerInventories.MainInventory), [], [added]), $"0x00bf inventory 1: Item Creator {label}");
        log($"Item Creator: {label} for {player.Character.Name}");
        return new FbBuildOutcome(true, true, $"{label} is in your inventory.", null);
    }

    public FoulbornItemCode? Held(string connectionId, out uint itemId, out string? error)
    {
        itemId = 0;
        if (playerOf(connectionId) is not { } player)
        {
            error = "The character is not in game.";
            return null;
        }
        if (Game.ItemsOf(player).Items(PlayerInventories.Cursor).FirstOrDefault() is not { } held)
        {
            error = "Pick the item up on the cursor first, then press Edit.";
            return null;
        }
        itemId = held.Id;
        var catalog = FoulbornGameCatalog.For(Game.ItemsFor(player), Game.UniquesFor(player), Game.RollsFor(player), Game.EssencesFor(player));
        return catalog.CodeOf(held.Item, out error);
    }

    public async Task<FbBuildOutcome> BuildAsync(string connectionId, FoulbornPlan plan, bool deliver, CancellationToken cancellationToken)
    {
        if (playerOf(connectionId) is not { } player)
            return new FbBuildOutcome(false, false, "The character is not in game.", null);
        var inventory = Game.ItemsOf(player);
        // Editing the held item (free mode only): the new item is built from it (FoulbornGameCatalog.Edit), for the
        // preview too, so the preview shows what the held item keeps.
        uint? heldId = plan.Spec.Free ? plan.Spec.ReplaceHeldId : null;
        Item? held = heldId is uint wanted ? inventory.Items(PlayerInventories.Cursor).FirstOrDefault(i => i.Id == wanted)?.Item : null;
        var catalog = FoulbornGameCatalog.For(Game.ItemsFor(player), Game.UniquesFor(player), Game.RollsFor(player), Game.EssencesFor(player));
        if (catalog.Build(plan, out string? error, held) is not { } built)
            return new FbBuildOutcome(false, false, error ?? "The item could not be made.", null);

        var (item, type, preview) = built;
        if (!deliver)
            return new FbBuildOutcome(true, false, held is not null && held.TypeHash != item.TypeHash
                ? "Preview: another base than the held item, so Generate makes it beside the held item."
                : "Preview of the item the server will make.", preview);

        cancellationToken.ThrowIfCancellationRequested();
        // The new item goes in first, the held item leaves the cursor only once it is in (HeldReplacement). Both happen in
        // the server's inventory before anything is sent, so the player cannot drop the held item in between.
        const byte Main = PlayerInventories.MainInventory, Cursor = PlayerInventories.Cursor;
        bool builtFromHeld = held is not null && held.TypeHash == item.TypeHash;
        InventoryItem? added = null;
        var swap = HeldReplacement.PutThenTake(heldId, held is not null, builtFromHeld,
            id => inventory.Items(Cursor).Any(i => i.Id == id),
            strip =>
            {
                if (inventory.FreeCell(Main, type.Width, type.Height, Game.ShapeOf) is not { } cell) return false;
                added = inventory.Put(Main, new InventoryItem(inventory.NewItemId(), cell.X, cell.Y, strip ? FoulbornGameCatalog.WithoutTakenOver(item) : item));
                return true;
            },
            id => inventory.Remove(Cursor, id) is not null,
            () =>
            {
                if (added is null || inventory.Remove(Main, added.Id) is null) return;
                added = inventory.Put(Main, added with { Item = FoulbornGameCatalog.WithoutTakenOver(added.Item) });
            });
        if (added is not null)
            await Program.Send(player, InstanceItems.InventoryChange(PlayerInventories.InventoryId(Main),
                inventory.NextRevision(Main), [], [added]), $"0x00bf inventory 1: Item Creator {preview.Name}");
        if (swap == HeldSwap.Replaced && heldId is uint old)
            await Program.Send(player, InstanceItems.InventoryChange(PlayerInventories.InventoryId(Cursor),
                inventory.NextRevision(Cursor), [old], []), $"0x00bf cursor: Item Creator replaced held item {old}");
        if (swap == HeldSwap.NoRoom)
            return new FbBuildOutcome(false, false, $"No room in the inventory for a {type.Width}x{type.Height} item.", preview, NoRoom: true);
        log($"Item Creator: {preview.Name} ({preview.BaseName}) for {player.Character.Name}: {plan.Mods.Count} modifiers"
            + (plan.Foulborn ? ", Foulborn" : "") + (plan.FracturedCount > 0 ? $", {plan.FracturedCount} fractured" : "")
            + (plan.Spec.Free ? ", free mode" : "") + (plan.Spec.Free && plan.Spec.Vestigial ? ", Vestigial" : "")
            + (heldId is not null ? $", held item: {swap}" : ""));
        return new FbBuildOutcome(true, true, HeldReplacement.Message(swap, preview.Name), preview);
    }
}

/// <summary>The Creator's view of one league's game data, built once per catalog revision.</summary>
public sealed class FoulbornGameCatalog : IFoulbornCatalog
{
    static readonly ConditionalWeakTable<UniqueCatalog, FoulbornGameCatalog> Cache = new();
    static readonly Lock CacheLock = new();
    static StatDescriptions? _descriptions;

    // Exciting Items (LocalExile-Mods/mods/excitingitems): which unique modifiers may be extra implicits, in Wild mode.
    static readonly string[] SlotWords =
    [
        "local_", "socketed", "ring", "amulet", "belt", "quiver", "shield", "off_hand", "main_hand", "weapon", "boots",
        "gloves", "helmet", "body_armour", "flask", "jewel", "wand", "bow", "staff", "sword", "axe", "mace", "claw",
        "dagger", "sceptre", "one_hand", "two_hand", "dual_wield", "wielding", "while_holding", "unarmed", "this_item",
        "item_", "radius", "passive",
    ];
    static readonly HashSet<string> JewelClasses = new(StringComparer.OrdinalIgnoreCase) { "Jewel", "AbyssJewel" };
    static readonly HashSet<string> NotGear = new(StringComparer.OrdinalIgnoreCase)
        { "Jewel", "AbyssJewel", "AnimalCharm", "Map", "MapFragment", "Relic", "SanctumRelic", "Tincture" };
    // Its default blacklist: Mods ids (by start), stat: pieces of stat ids, class: kinds of item whose uniques' modifiers stay.
    static readonly string[] BlacklistIds = ["LevelRequirementOverride", "RemoveStats", "LocalNoWhiteSockets"];
    static readonly string[] BlacklistStats =
        ["in_radius", "jewel_radius", "radius_jewel", "alternate_tree", "variable_ring", "_index", "unique_jewel", "allocated",
         "notable", "cluster_jewel", "local_unique_"];
    static readonly HashSet<string> BlacklistClasses = new(StringComparer.OrdinalIgnoreCase)
        { "LifeFlask", "ManaFlask", "HybridFlask", "UtilityFlask", "Tincture", "MapKey", "AtlasRelic", "Relic", "SanctumRelic" };

    sealed class Source(ModCatalog.Mod mod, bool bound, Dictionary<int, (int Min, int Max)> ranges, string unique)
    {
        public ModCatalog.Mod Mod => mod;
        public bool Bound => bound;
        public Dictionary<int, (int Min, int Max)> Ranges => ranges;
        public string Unique => unique;
        public HashSet<string> Classes { get; } = new(StringComparer.OrdinalIgnoreCase);
        public bool Jewel => Classes.Overlaps(JewelClasses);
        public bool Gear => Classes.Any(c => !NotGear.Contains(c));
    }

    /// <summary>One entry of the unique list: a definition, one of its variants picked by name, or one of its legacy
    /// versions (<see cref="Legacy"/>: the modifiers and ranges it had then).</summary>
    sealed record UniqueEntry(FbUniqueInfo Info, string DefinitionName, UniqueCatalog.Definition Definition,
        LegacyUnique? Legacy = null);

    readonly ItemCatalog _items;
    readonly UniqueCatalog _uniques;
    readonly ItemRolls _rolls;
    readonly EssenceCrafting _essences;
    readonly long _revision;
    readonly Dictionary<string, string> _classNames;
    readonly Dictionary<string, ItemCatalog.BaseType> _bases;
    readonly Dictionary<string, UniqueEntry> _uniqueEntries;
    readonly Lazy<List<Source>> _implicitSources;

    public IReadOnlyList<FbClassInfo> Classes { get; }
    public IReadOnlyList<FbBaseInfo> Bases { get; }
    public IReadOnlyList<FbUniqueInfo> Uniques { get; }

    /// <summary>How well the wiki's Foulborn table matched this game's data (logged once per catalog).</summary>
    public string WikiReport { get; }

    /// <summary>How many legacy versions of uniques this game's data can make (logged once per catalog).</summary>
    public string LegacyReport { get; }

    public static FoulbornGameCatalog For(ItemCatalog items, UniqueCatalog uniques, ItemRolls rolls, EssenceCrafting essences)
    {
        lock (CacheLock)
        {
            if (Cache.TryGetValue(uniques, out var cached) && cached._revision == uniques.Revision && ReferenceEquals(cached._items, items)
                && ReferenceEquals(cached._rolls, rolls) && ReferenceEquals(cached._essences, essences))
                return cached;
            var built = new FoulbornGameCatalog(items, uniques, rolls, essences);
            Cache.AddOrUpdate(uniques, built);
            return built;
        }
    }

    static StatDescriptions Descriptions => _descriptions ??= StatDescriptions.Load();

    FoulbornGameCatalog(ItemCatalog items, UniqueCatalog uniques, ItemRolls rolls, EssenceCrafting essences)
    {
        _items = items;
        _uniques = uniques;
        _rolls = rolls;
        _essences = essences;
        _revision = uniques.Revision;
        _classNames = ClassNames();

        _bases = new(StringComparer.Ordinal);
        var bases = new List<FbBaseInfo>();
        foreach (var t in items.All)
        {
            if (!ItemCrafter.Craftable(items, t) || !_bases.TryAdd(t.Id, t)) continue;
            bases.Add(BaseInfo(t));
        }
        Bases = bases;

        _uniqueEntries = new(StringComparer.OrdinalIgnoreCase);
        var list = new List<FbUniqueInfo>();
        var reported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lost = new List<string>();
        int wikiUniques = 0, lostRows = 0;
        var mutationCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in uniques.All)
        {
            // Only the Foulborn modifiers the wiki's table gives this unique (uniques sharing art share MutatedUnique*
            // modifiers in the game files).
            var wikiRows = FoulbornWiki.RowsFor(definition.Name, FoulbornWiki.Rows);
            var raw = wikiRows.Count == 0 ? [] : Candidates(definition.Name, items);
            int mutations = raw.Count == 0 ? 0 : FoulbornWiki.Count(wikiRows, raw);
            mutationCounts.TryAdd(definition.Name, mutations);
            if (wikiRows.Count > 0 && reported.Add(definition.Name))
            {
                wikiUniques++;
                // A wiki row no MutatedUnique* modifier of the unique words the same way: its Foulborn modifier is lost.
                var missing = wikiRows.Where(r => !raw.Any(m => FoulbornWiki.Count([r], [m]) > 0)).ToList();
                lostRows += missing.Count;
                lost.AddRange(missing.Select(r => $"{r.Unique}: {r.Foulborn}"));
            }
            var forms = definition.Variants is { Length: > 0 } variants
                ? variants.Select(v => (Name: $"{definition.Name} ({v.Name})", BaseId: v.BaseTypeId ?? definition.BaseTypeId))
                : [(Name: definition.Name, BaseId: definition.BaseTypeId)];
            foreach (var (name, baseId) in forms)
            {
                if (items.Find(baseId) is not { Supported: true } type || _uniqueEntries.ContainsKey(name)) continue;
                var info = new FbUniqueInfo(name, type.Id, type.Name, type.Class, ClassName(type.Class), mutations,
                    ArtPath: Art.ForUnique(name, type.Id, definition.VisualIdentityId), Width: type.Width, Height: type.Height);
                _uniqueEntries[name] = new UniqueEntry(info, definition.Name, definition);
                list.Add(info);
            }
        }
        LegacyReport = AddLegacyVersions(items, uniques, list, mutationCounts);
        Uniques = list;
        WikiReport =$"Item Creator: the wiki's Foulborn table names {FoulbornWiki.Rows.Count} modifiers on " +
            $"{FoulbornWiki.Rows.Select(r => r.Unique).Distinct(StringComparer.OrdinalIgnoreCase).Count()} uniques; " +
            $"{wikiUniques} of them are in this game's unique data, {list.Count(u => u.Mutations > 0)} entries have Foulborn " +
            $"modifiers; {lostRows} table row(s) match no game modifier" +
            (lost.Count > 0 ? ": " + string.Join("; ", lost.Take(40)) : ".");

        Classes = [.. bases.Select(b => b.ClassId).Concat(list.Select(u => u.ClassId)).Distinct(StringComparer.Ordinal)
            .Select(c => new FbClassInfo(c, ClassName(c), bases.Count(b => b.ClassId == c), list.Count(u => u.ClassId == c && !u.Legacy),
                list.Count(u => u.ClassId == c && u.Legacy)))
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)];

        _implicitSources = new(BuildImplicitSources);
        // PublicationOnly: a failed build is not cached, so the next request tries again instead of failing until a restart.
        _crucible = new(BuildCrucible, LazyThreadSafetyMode.PublicationOnly);
        _anyMods = new(BuildAnyMods, LazyThreadSafetyMode.PublicationOnly);
        _carriers = new(BuildCarriers, LazyThreadSafetyMode.PublicationOnly);
    }

    /// <summary>Adds an entry per legacy version (LegacyUniques) the game data can make: its unique is in the data, its
    /// base is a supported item, every modifier is a game mod, and it is not simply the unique as it is now.</summary>
    string AddLegacyVersions(ItemCatalog items, UniqueCatalog uniques, List<FbUniqueInfo> list, Dictionary<string, int> mutationCounts)
    {
        var definitions = new Dictionary<string, UniqueCatalog.Definition>(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in uniques.All) definitions.TryAdd(definition.Name, definition);
        int added = 0, current = 0;
        var lost = new List<string>();
        foreach (var legacy in LegacyUniques.Rows)
        {
            if (!definitions.TryGetValue(legacy.Unique, out var definition)) { lost.Add($"{legacy.EntryName}: no such unique"); continue; }
            if (LegacyBase(items, definition, legacy.Base) is not { } type) { lost.Add($"{legacy.EntryName}: no base {legacy.Base}"); continue; }
            if (legacy.Implicits.Concat(legacy.Explicits).FirstOrDefault(m => items.Mods.ById(m.Id) is null) is { } missing)
            {
                lost.Add($"{legacy.EntryName}: no mod {missing.Id}");
                continue;
            }
            if (IsCurrent(items, definition, type, legacy)) { current++; continue; }
            if (_uniqueEntries.ContainsKey(legacy.EntryName)) continue;
            var info = new FbUniqueInfo(legacy.EntryName, type.Id, type.Name, type.Class, ClassName(type.Class),
                mutationCounts.GetValueOrDefault(definition.Name), Legacy: true, ArtPath: Art.ForUnique(definition.Name, type.Id, definition.VisualIdentityId),
                Width: type.Width, Height: type.Height);
            _uniqueEntries[legacy.EntryName] = new UniqueEntry(info, definition.Name, definition, legacy);
            list.Add(info);
            added++;
        }
        return $"Item Creator: {added} of {LegacyUniques.Rows.Count} legacy unique versions can be made; {current} are the " +
            $"uniques as they are now; {lost.Count} cannot" + (lost.Count > 0 ? ": " + string.Join("; ", lost.Take(40)) : ".");
    }

    /// <summary>The base named <paramref name="name"/>: the unique's own or a variant's when it has that name (several
    /// bases share a name, as the Two-Stone Rings do), else the first supported base of that name.</summary>
    static ItemCatalog.BaseType? LegacyBase(ItemCatalog items, UniqueCatalog.Definition definition, string name)
    {
        bool Named(ItemCatalog.BaseType? t) => t is { Supported: true } && string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase);
        if (items.Find(definition.BaseTypeId) is var own && Named(own)) return own;
        foreach (var variant in definition.Variants ?? [])
            if (variant.BaseTypeId is { } id && items.Find(id) is var t && Named(t)) return t;
        return items.All.FirstOrDefault(Named);
    }

    /// <summary>The legacy version is the unique as it is now (or one of its variants): same base, modifiers and ranges.</summary>
    static bool IsCurrent(ItemCatalog items, UniqueCatalog.Definition definition, ItemCatalog.BaseType type, LegacyUnique legacy)
    {
        var baseIds = (definition.Variants ?? []).Select(v => v.BaseTypeId ?? definition.BaseTypeId).Append(definition.BaseTypeId);
        if (!baseIds.Contains(type.Id, StringComparer.Ordinal)) return false;
        string[] implicitIds = definition.Implicits is { Length: > 0 } own ? own : [.. (type.Implicits ?? []).Select(m => m.Id)];
        (int Min, int Max) Range(string id, int stat) =>
            (definition.Ranges ?? []).FirstOrDefault(r => r.Mod == id && r.Stat == stat) is { } r ? (r.Min, r.Max)
            : items.Mods.ById(id) is { } mod ? mod.RangeAt(stat) : (int.MinValue, int.MinValue);
        var explicitSets = definition.Variants is { Length: > 0 } variants
            ? variants.Select(v => definition.Mods.Concat(v.Mods).ToList())
            : [definition.Mods.ToList()];
        return explicitSets.Any(ids => LegacyUniques.SameAs(legacy, implicitIds, ids, Range));
    }

    // ---- free mode: every modifier of the game data ----

    readonly Lazy<(List<FbModInfo> List, Dictionary<string, FbModInfo> ById, List<FbModInfo> Scourge)> _anyMods;

    // ---- Crucible passive trees ----

    // Every node's modifier, in table order (so a node's tiers stand together). PublicationOnly: see _anyMods.
    readonly Lazy<(List<FbModInfo> List, Dictionary<string, FbModInfo> ById)> _crucible;

    const int SellNode = 2;     // WeaponPassiveSkills.Type: only raises the vendor price

    /// <summary>The Crucible modifiers (WeaponPassiveSkills), without the vendor price nodes and the Ruthless versions.</summary>
    (List<FbModInfo> List, Dictionary<string, FbModInfo> ById) BuildCrucible()
    {
        var byRow = new Dictionary<int, ModCatalog.Mod>();
        foreach (var m in _items.Mods.All) byRow.TryAdd(m.Row, m);
        var byId = new Dictionary<string, FbModInfo>(StringComparer.Ordinal);
        var list = new List<FbModInfo>();
        foreach (var row in ClientTables.TableOrEmpty("WeaponPassiveSkills"))
        {
            if (row.IntOrNull("Type") == SellNode || row.IntOrNull("Mod") is not int modRow || !byRow.TryGetValue(modRow, out var mod)
                || mod.Stats.Count == 0 || mod.Id.Contains("HardMode", StringComparison.Ordinal)) continue;
            int[] columns = [.. row.Ints("NodeSpawnLocation").Select(c => c - 1).Where(c => c is >= 0 and < CrucibleItems.Slots)];
            if (columns.Length == 0) continue;
            try
            {
                var info = Info(mod, i => mod.RangeAt(i), "Crucible") with
                {
                    Crucible = new FbCrucible(row.TextOrNull("Id") ?? mod.Id, columns, mod.Stats.Any(s => !CrucibleNodes.NamedStats.Contains(s.Name))),
                };
                if (byId.TryAdd(info.Id, info)) list.Add(info);
            }
            catch (Exception) { }       // A modifier the stat descriptions cannot word is left out.
        }
        return (list, byId);
    }

    /// <summary>The Crucible modifier, when this base can have it at the item level.</summary>
    FbModInfo? CrucibleFor(string id, ItemCatalog.BaseType type, int itemLevel) =>
        CrucibleItems.HasTree(type.Class) && _crucible.Value.ById.TryGetValue(id, out var info) && info.Level <= itemLevel
            && _items.Mods.ById(id) is { } mod && mod.WeightFor(type.Tags) > 0 ? info : null;

    (List<FbModInfo> List, Dictionary<string, FbModInfo> ById, List<FbModInfo> Scourge) BuildAnyMods()
    {
        var crucible = _crucible.Value.ById;
        var list = new List<FbModInfo>();
        foreach (var m in _items.Mods.All)
        {
            if (m.Stats.Count == 0) continue;
            // One modifier the stat descriptions cannot word must not take the whole list down: it is listed by its id
            // (and worded by its id in the preview, ValueLines). One the data cannot even range is left out.
            try { list.Add(Info(m, i => m.RangeAt(i), FreeSource(m)) with { Crucible = crucible.GetValueOrDefault(m.Id)?.Crucible }); }
            catch (Exception)
            {
                try
                {
                    list.Add(new FbModInfo(m.Id, m.Name, m.GenerationType, m.Level, [], [.. m.Families],
                        [.. m.Stats.Select((st, i) => new FbStatRange(st.Name, Math.Min(m.RangeAt(i).Min, m.RangeAt(i).Max),
                            Math.Max(m.RangeAt(i).Min, m.RangeAt(i).Max)))], [m.Id], FreeSource(m), 0));
                }
                catch (Exception) { }
            }
        }
        var byId = new Dictionary<string, FbModInfo>(StringComparer.Ordinal);
        foreach (var info in list) byId.TryAdd(info.Id, info);
        // The scourge pool: the Blacksmith's Anvil's modifiers (Hellscape*: generation 24 upsides, 25 downsides, 26 the
        // shift gimmicks).
        return (list, byId, [.. list.Where(m => m.Generation is ScourgeUpside or ScourgeDownside or ScourgeGimmick)]);
    }

    const int ScourgeUpside = 24, ScourgeDownside = 25, ScourgeGimmick = 26;

    static string FreeSource(ModCatalog.Mod m) => m.Id.StartsWith("MutatedUnique", StringComparison.Ordinal) ? "Foulborn"
        : m.GenerationType switch
        {
            1 => "Prefix", 2 => "Suffix", 3 => "Implicit / unique", 5 => "Corruption",
            ScourgeUpside => "Scourge upside", ScourgeDownside => "Scourge downside", ScourgeGimmick => "Scourge gimmick",
            31 or 32 => "Crucible",
            _ => $"Generation {m.GenerationType}",
        };

    public FbModInfo? AnyMod(string id) => _anyMods.Value.ById.GetValueOrDefault(id);

    // Free mode's typed lines no modifier words alone: built on first use, over the same list as AnyMod.
    readonly Lazy<StatCarriers> _carriers;

    public StatCarriers? Carriers => _carriers.Value;

    StatCarriers BuildCarriers() => new(
        Descriptions.All.Select(d => new StatDescription(d.Stats, [.. d.Variants.Select(v => new StatVariant(v.Conditions, v.Text, v.Handlers))])),
        _anyMods.Value.List,
        // A modifier that grants a skill, a buff or a monster on death does that at any value: it carries nothing else.
        info => _items.Mods.ById(info.Id) is { GrantedEffects: 0, BuffTemplate: null, MonsterOnDeath.Length: 0 });

    public IReadOnlyList<string> Word(FbModInfo mod, IReadOnlyList<int> values) =>
        _items.Mods.ById(mod.Id) is { } data ? ValueLines(data, values) : [];

    static Dictionary<string, string> ClassNames()
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!ClientTables.Has("ItemClasses")) return names;
        foreach (var row in ClientTables.Table("ItemClasses"))
            if (row.Text("Id") is { Length: > 0 } id) names.TryAdd(id, row.Text("Name") ?? id);
        return names;
    }

    string ClassName(string id) => _classNames.TryGetValue(id, out string? name) && name.Length > 0 ? name : id;

    FbBaseInfo BaseInfo(ItemCatalog.BaseType t) =>
        new(t.Id, t.Name, t.Class, ClassName(t.Class), t.DropLevel, t.Width, t.Height, t.Components.Contains("Quality"),
            [.. (t.Implicits ?? []).SelectMany(m => Lines(m, i => m.RangeAt(i)))], Art.ForBase(t.Id));

    static readonly Lazy<ItemArt> SharedArt = new(LoadArt);

    /// <summary>Inventory art paths, read once from the client tables (see ItemArt).</summary>
    internal static ItemArt Art => SharedArt.Value;

    static ItemArt LoadArt()
    {
        if (!ClientTables.Has("ItemVisualIdentity")) return ItemArt.Empty;
        List<string?> dds = [], identities = [];
        foreach (var row in ClientTables.Table("ItemVisualIdentity"))
        {
            dds.Add(row.TextOrNull("DDSFile"));
            identities.Add(row.TextOrNull("Id"));
        }
        var bases = new List<(string, int?)>();
        if (ClientTables.Has("BaseItemTypes"))
            foreach (var row in ClientTables.Table("BaseItemTypes"))
                if (row.TextOrNull("Id") is { Length: > 0 } id && row.Has("ItemVisualIdentity"))
                    bases.Add((id, row.IntOrNull("ItemVisualIdentity")));
        List<(string?, int?)> uniques = [], renamed = [];
        if (ClientTables.Has("UniqueStashLayout") && ClientTables.Has("Words"))
        {
            var words = ClientTables.Table("Words");
            foreach (var row in ClientTables.Table("UniqueStashLayout"))
            {
                string? wordsColumn = row.Has("WordsKey") ? "WordsKey" : row.Has("Words") ? "Words" : null;
                string? visualColumn = row.Has("ItemVisualIdentityKey") ? "ItemVisualIdentityKey" : row.Has("ItemVisualIdentity") ? "ItemVisualIdentity" : null;
                if (wordsColumn is null || visualColumn is null || row.IntOrNull(wordsColumn) is not int word) continue;
                var named = words.Row(word);
                uniques.Add((named?.TextOrNull("Text"), row.IntOrNull(visualColumn)));
                // A renamed unique (Tasalio's Sign, Emperor's Vigilance...) has its present name in Text2.
                renamed.Add((named?.TextOrNull("Text2"), row.IntOrNull(visualColumn)));
            }
        }
        return new ItemArt(dds, bases, uniques.Concat(renamed), identities);
    }

    static IReadOnlyList<string> Lines(ModCatalog.Mod mod, Func<int, (int Min, int Max)> range) =>
        ModWording.RangeLines([.. mod.Stats.Select((s, i) => (s.Name, range(i).Min, range(i).Max))], Describe);

    /// <summary>The modifier's lines at these values; one the stat descriptions cannot word (free mode lists those too)
    /// is shown as its id and values instead of failing the preview and the build.</summary>
    internal static IReadOnlyList<string> ValueLines(ModCatalog.Mod mod, IReadOnlyList<int> values)
    {
        try { return ModWording.Lines([.. mod.Stats.Select(s => s.Name)], values, Describe); }
        catch (Exception) { return [$"{mod.Id}: {string.Join(", ", values)}"]; }
    }

    /// <summary>The lines of plain stats and their values (a passive's); none when the descriptions cannot word them. The
    /// attributes a passive gives (base_strength) are worded as a modifier's (additional_strength).</summary>
    internal static IReadOnlyList<string> StatLines(IReadOnlyList<(string Id, int Value)> stats)
    {
        try { return ModWording.Lines([.. stats.Select(s => s.Id is "base_strength" or "base_dexterity" or "base_intelligence"
            ? "additional_" + s.Id["base_".Length..] : s.Id)], [.. stats.Select(s => s.Value)], Describe); }
        catch (Exception) { return []; }
    }

    static StatDescription? Describe(string stat) => Descriptions.For(stat) is { } d
        ? DescriptionCache.GetValue(d, x => new StatDescription(x.Stats,
            [.. x.Variants.Select(v => new StatVariant(v.Conditions, v.Text, v.Handlers))]))
        : null;

    static readonly ConditionalWeakTable<StatDescriptions.Description, StatDescription> DescriptionCache = new();

    static FbModInfo Info(ModCatalog.Mod mod, Func<int, (int Min, int Max)> range, string source, int tier = 0)
    {
        var stats = mod.Stats.Select((s, i) =>
        {
            var (min, max) = range(i);
            return new FbStatRange(s.Name, Math.Min(min, max), Math.Max(min, max), s.Scalable && !mod.Unscalable);
        }).ToList();
        return new FbModInfo(mod.Id, mod.Name, mod.GenerationType, mod.Level, [.. mod.Tags.Order(StringComparer.Ordinal)],
            [.. mod.Families], stats, Lines(mod, range), source, tier);
    }

    // ---- bases ----

    public (FbBaseInfo Base, IReadOnlyList<FbModInfo> Implicits, int MaxPrefixes, int MaxSuffixes)? BaseDetail(string baseId)
    {
        if (!_bases.TryGetValue(baseId, out var type)) return null;
        var created = ItemCatalog.Create(type);
        var (prefixes, suffixes) = _rolls.RareMaxAffixes(created);
        return (BaseInfo(type), BaseImplicits(type, created), prefixes, suffixes);
    }

    /// <summary>A new item's own implicits, by slot, with the mods' ranges.</summary>
    List<FbModInfo> BaseImplicits(ItemCatalog.BaseType type, Item created) =>
        [.. created.Mods.Where(m => m.Section == ModSection.Implicit)
            .Select(m => _items.Mods.ByHash(m.Hash))
            .OfType<ModCatalog.Mod>()
            .Select(mod => Info(mod, i => mod.RangeAt(i), type.Name))];

    // ---- uniques ----

    /// <summary>A unique's item made the same way every time: one seed per name, so the slots of the detail the player
    /// saw are the slots of the item that is built (a unique that rolls which modifiers it has, as Grand Spectrum does,
    /// keeps the same ones).</summary>
    (Item Item, ItemCatalog.BaseType Type, UniqueEntry Entry)? CreateUnique(string name)
    {
        // A unique with variants is listed as "Name (Variant)": the bare name picks its first current (not legacy) variant.
        if (!_uniqueEntries.TryGetValue(name, out var entry))
            entry = _uniqueEntries.Values.FirstOrDefault(e => e.Legacy is null
                && e.DefinitionName.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (entry is null) return null;
        var definition = entry.Legacy is { } legacy
            // The unique (its name word and art) on the legacy base with the legacy modifiers and ranges.
            ? entry.Definition with
            {
                BaseTypeId = entry.Info.BaseId,
                Implicits = [.. legacy.Implicits.Select(m => m.Id)],
                Mods = [.. legacy.Explicits.Select(m => m.Id)],
                Ranges = [.. LegacyRanges(legacy.Implicits, true), .. LegacyRanges(legacy.Explicits, false)],
                RollGroups = [],
                Variants = [],
                CreationVariant = null,
            }
            : _uniques.Find(entry.Info.Name) ?? entry.Definition;
        if (_uniques.Create(definition, new Random(Seed(entry.Info.Name))) is not { } item) return null;
        if (_items.ByHash(item.TypeHash) is not { } type) return null;
        return (item, type, entry);
    }

    static int Seed(string text)
    {
        unchecked
        {
            int hash = (int)2166136261;
            foreach (char c in text.ToLowerInvariant()) hash = (hash ^ c) * 16777619;
            return hash & 0x7fffffff;
        }
    }

    static IEnumerable<UniqueCatalog.RollRange> LegacyRanges(IEnumerable<LegacyMod> mods, bool implicitSection) =>
        mods.SelectMany(m => m.Ranges.Select((r, stat) => new UniqueCatalog.RollRange(m.Id, stat, r.Min, r.Max, implicitSection)));

    /// <summary>The entry's slots: a legacy version's from its table (its ranges, the mod's own where it names none), any
    /// other from the item the game made.</summary>
    (List<FbModInfo> Implicits, List<FbModInfo> Explicits) Slots(Item item, UniqueEntry entry)
    {
        if (entry.Legacy is not { } legacy) return UniqueSlots(item, entry.DefinitionName);
        FbModInfo? Slot(LegacyMod m) => _items.Mods.ById(m.Id) is { } mod
            ? Info(mod, i => i < m.Ranges.Count ? m.Ranges[i] : mod.RangeAt(i), entry.DefinitionName)
            : null;
        return ([.. legacy.Implicits.Select(Slot).OfType<FbModInfo>()], [.. legacy.Explicits.Select(Slot).OfType<FbModInfo>()]);
    }

    (List<FbModInfo> Implicits, List<FbModInfo> Explicits) UniqueSlots(Item item, string uniqueName)
    {
        var rolls = _uniques.RollsOf(item);
        FbModInfo? Slot(ItemMod m)
        {
            if (_items.Mods.ByHash(m.Hash) is not { } mod) return null;
            return Info(mod, i => rolls?.Invoke(mod, m.Section, i) ?? mod.RangeAt(i), uniqueName);
        }
        return ([.. item.Mods.Where(m => m.Section == ModSection.Implicit).Select(Slot).OfType<FbModInfo>()],
                [.. item.Mods.Where(m => m.Section == ModSection.Explicit).Select(Slot).OfType<FbModInfo>()]);
    }

    /// <summary>Every MutatedUnique* modifier of the unique's art (MutatedUniqueCatalog), worded.</summary>
    static IReadOnlyList<FbModInfo> Candidates(string definitionName, ItemCatalog items) =>
        FoulbornWiki.Candidates(FoulbornWiki.RowsFor(definitionName, FoulbornWiki.Rows), RawMutations(definitionName, items),
            AllMutations(items));

    /// <summary>Every MutatedUnique* modifier of the game data, worded (once per mod catalog).</summary>
    static IReadOnlyList<FbModInfo> AllMutations(ItemCatalog items)
    {
        lock (AllMutationsLock)
        {
            if (_allMutations is { } cached && ReferenceEquals(cached.Mods, items.Mods) && cached.Revision == items.Mods.Revision)
                return cached.List;
            var list = items.Mods.All.Where(m => m.Id.StartsWith("MutatedUnique", StringComparison.Ordinal))
                .Select(mod => Info(mod, i => mod.RangeAt(i), "Foulborn")).ToList();
            _allMutations = (items.Mods, items.Mods.Revision, list);
            return list;
        }
    }

    static readonly Lock AllMutationsLock = new();
    static (ModCatalog Mods, long Revision, List<FbModInfo> List)? _allMutations;

    static List<FbModInfo> RawMutations(string definitionName, ItemCatalog items) =>
        [.. MutatedUniqueCatalog.MutatedModsFor(definitionName, items.Mods).Select(mod => Info(mod, i => mod.RangeAt(i), "Foulborn"))];

    /// <summary>The unique's Foulborn modifiers, each with the slots of the original it replaces (PoE Wiki's table) and,
    /// as its source, that original's wording.</summary>
    List<FoulbornLink> Links(string definitionName, IReadOnlyList<FbModInfo> explicits)
    {
        var links = FoulbornWiki.Link(FoulbornWiki.RowsFor(definitionName, FoulbornWiki.Rows), explicits, Candidates(definitionName, _items));
        return [.. links.SelectMany(l =>
        {
            string replaces = l.Slots.Count > 0 && explicits[l.Slots[0]].Lines is { Count: > 0 } lines
                ? $"Replaces: {lines[0]}" : $"Replaces: {l.Row.Original}";
            string kind = l.Row.Kind switch { "mirage" => " (Mirage)", "legacy" => " (legacy)", _ => "" };
            // The modifier as it rolled before a patch made it weaker: the same mod id with its legacy ranges, listed
            // after it (FoulbornRules picks, by its values, which of the two a choice is).
            var legacy = _items.Mods.ById(l.Mutation.Id) is { } mod
                ? FoulbornLegacyValues.For(definitionName, l.Mutation.Id, FoulbornLegacyValues.Rows).Select(v => l with
                {
                    Mutation = Info(mod, i => i < v.Mod.Ranges.Count ? v.Mod.Ranges[i] : mod.RangeAt(i),
                        $"{replaces} (legacy, before {v.Version})"),
                })
                : [];
            return legacy.Prepend(l with { Mutation = l.Mutation with { Source = replaces + kind } });
        })];
    }

    /// <summary>A modifier by Mods Id, worded with its own ranges (the roll editor's affix options), a value given in
    /// <paramref name="fixedValues"/> in place of its range; null when unknown.</summary>
    public FbModInfo? Word(string modId, string source, int?[]? fixedValues = null) =>
        _items.Mods.ById(modId) is { } mod
            ? Info(mod, i => fixedValues is not null && i < fixedValues.Length && fixedValues[i] is int v ? (v, v) : mod.RangeAt(i), source)
            : null;

    /// <summary>A modifier by Mods Id, worded with the range <paramref name="rangeOf"/> gives each stat's name.</summary>
    public FbModInfo? Word(string modId, string source, Func<string, (int Min, int Max)> rangeOf) =>
        _items.Mods.ById(modId) is { } mod ? Info(mod, i => rangeOf(mod.Stats[i].Name), source) : null;

    public FbUniqueDetailResponse? UniqueDetail(string name)
    {
        if (CreateUnique(name) is not var (item, type, entry))
            return null;
        var (implicits, explicits) = Slots(item, entry);
        var links = Links(entry.DefinitionName, explicits);
        return new FbUniqueDetailResponse(0, entry.Info, BaseInfo(type), item.ItemLevel, implicits, explicits,
            [.. links.Select(l => l.Mutation)], null, [.. links.Select(l => l.Slots)]);
    }

    // ---- pools ----

    public IReadOnlyList<FbModInfo>? Pool(string pool, string baseId, string unique, int itemLevel, out string? error)
    {
        error = null;
        ItemCatalog.BaseType? type;
        string definitionName = "";
        if (unique.Length > 0)
        {
            if (!_uniqueEntries.TryGetValue(unique, out var entry) || _items.Find(entry.Info.BaseId) is not { } uniqueType)
            {
                error = $"Unknown unique \"{unique}\".";
                return null;
            }
            type = uniqueType;
            definitionName = entry.DefinitionName;
        }
        else if (!_bases.TryGetValue(baseId, out type))
        {
            error = $"No craftable base \"{baseId}\".";
            return null;
        }

        switch (pool)
        {
            case FoulbornPool.Mutated:
                if (definitionName.Length == 0) { error = "Only a unique has Foulborn modifiers."; return null; }
                if (CreateUnique(unique) is not var (made, _, madeEntry)) { error = $"The server cannot create \"{unique}\"."; return null; }
                return [.. Links(definitionName, Slots(made, madeEntry).Explicits).Select(l => l.Mutation)];
            case FoulbornPool.UniqueImplicit:
                if (!ImplicitTarget(type))
                {
                    error = $"{type.Name}: Exciting Items gives no unique implicits to this kind of item.";
                    return [];
                }
                return [.. _implicitSources.Value.Where(s => Fits(s, type)).Select(s => SourceInfo(s))];
            case FoulbornPool.Affix:
                return Affixes(type, itemLevel);
            case FoulbornPool.Essence:
                return EssenceMods(type);
            case FoulbornPool.Corrupted:
                return CorruptedImplicits(type, itemLevel);
            case FoulbornPool.Eldritch:
                if (definitionName.Length > 0)
                {
                    error = "Eldritch Embers and Ichors work on normal, magic and rare items only.";
                    return [];
                }
                if (!EldritchTarget(type))
                {
                    error = $"{type.Name}: only helmets, body armours, gloves and boots get Eldritch implicits.";
                    return [];
                }
                return EldritchImplicits(type);
            case FoulbornPool.AnyImplicit:
            case FoulbornPool.AnyExplicit:
            case FoulbornPool.AnyEnchant:
                return _anyMods.Value.List;
            case FoulbornPool.AnyScourge:
                return _anyMods.Value.Scourge;
            case FoulbornPool.AnyCrucible:
                return _crucible.Value.List;
            case FoulbornPool.Crucible:
                return [.. _crucible.Value.List.Where(m => CrucibleFor(m.Id, type, itemLevel) is not null)];
            default:
                error = $"Unknown pool \"{pool}\".";
                return null;
        }
    }

    FbModInfo SourceInfo(Source s) =>
        Info(s.Mod, i => s.Ranges.TryGetValue(i, out var r) ? r : s.Mod.RangeAt(i), s.Unique);

    /// <summary>The base's prefixes and suffixes at the item level (ItemRolls.Pool), each with its tier in its series
    /// (1 the best this base can roll at item level 100).</summary>
    List<FbModInfo> Affixes(ItemCatalog.BaseType type, int itemLevel)
    {
        var all = _rolls.Pool(type, 100).Select(p => p.Mod).Where(m => m.GenerationType is 1 or 2).ToList();
        static string Series(ModCatalog.Mod m) =>
            $"{m.GenerationType}|{m.ModType}|{string.Join(',', m.Families)}|{string.Join(',', m.Stats.Select(s => s.Id))}";
        var tiers = all.GroupBy(Series)
            .SelectMany(g => g.OrderByDescending(m => m.Level).Select((m, i) => (m.Id, Tier: i + 1)))
            .ToDictionary(x => x.Id, x => x.Tier, StringComparer.Ordinal);
        return [.. _rolls.Pool(type, itemLevel).Select(p => p.Mod).Where(m => m.GenerationType is 1 or 2)
            .OrderBy(m => m.GenerationType).ThenBy(m => m.ModType, StringComparer.Ordinal).ThenByDescending(m => m.Level)
            .Select(m => Info(m, i => m.RangeAt(i), m.GenerationType == 1 ? "Prefix" : "Suffix", tiers.GetValueOrDefault(m.Id)))];
    }

    /// <summary>The corruption implicits a Vaal Orb can give the base at the item level (ItemRolls.CorruptedImplicitPool).</summary>
    List<FbModInfo> CorruptedImplicits(ItemCatalog.BaseType type, int itemLevel) =>
        [.. _rolls.CorruptedImplicitPool(type, itemLevel).Select(p => p.Mod)
            .OrderBy(m => m.ModType, StringComparer.Ordinal).ThenByDescending(m => m.Level)
            .Select(m => Info(m, i => m.RangeAt(i), "Corruption implicit"))];

    // ItemRolls.EldritchImplicit: the armour classes Eldritch Embers and Ichors work on.
    static bool EldritchTarget(ItemCatalog.BaseType type) => type.Class is "Helmet" or "Body Armour" or "Gloves" or "Boots";

    static readonly string[] EldritchTierNames = ["", "Lesser", "Greater", "Grand", "Exceptional", "Exquisite", "Perfect"];

    /// <summary>The tier (1-6) of an Eldritch implicit, from its Mods.dat Id (as ItemRolls reads it), or 0.</summary>
    static int EldritchTier(string id)
    {
        if (id.Length == 0 || id[^1] is < '1' or > '6') return 0;
        string tier = id[^1..];
        return id.EndsWith("EldritchImplicit" + tier, StringComparison.Ordinal)
            || id.EndsWith("UniquePresence" + tier, StringComparison.Ordinal)
            || id.EndsWith("PinnaclePresence" + tier, StringComparison.Ordinal) ? id[^1] - '0' : 0;
    }

    /// <summary>Every Searing Exarch and Eater of Worlds implicit the base can have: the four tiers Embers and Ichors give
    /// and the two only an Orb of Conflict reaches (each allowed where its tier 1 rolls on the base's tags).</summary>
    List<FbModInfo> EldritchImplicits(ItemCatalog.BaseType type)
    {
        bool Rolls(ModCatalog.Mod m) => m.WeightFor(type.Tags) > 0
            || (_items.Mods.ById(m.Id[..^1] + "1") is { } first && first.WeightFor(type.Tags) > 0);
        return [.. _items.Mods.All
            .Where(m => m.GenerationType is FoulbornProtocol.ExarchGeneration or FoulbornProtocol.EaterGeneration
                && EldritchTier(m.Id) > 0 && Rolls(m))
            .OrderBy(m => m.GenerationType).ThenBy(m => m.Id[..^1], StringComparer.Ordinal).ThenByDescending(m => EldritchTier(m.Id))
            .Select(m =>
            {
                string influence = m.GenerationType == FoulbornProtocol.ExarchGeneration ? "Searing Exarch" : "Eater of Worlds";
                string presence = m.Id.Contains("PinnaclePresence", StringComparison.Ordinal) ? ", Pinnacle Presence"
                    : m.Id.Contains("UniquePresence", StringComparison.Ordinal) ? ", Unique Presence" : "";
                int tier = EldritchTier(m.Id);
                return Info(m, i => m.RangeAt(i), $"{influence} - {EldritchTierNames[tier]} ({tier}){presence}");
            })];
    }

    /// <summary>The prefixes and suffixes the essences force on the base's item class (EssenceCrafting.Guaranteed), each
    /// once, with the essences that give it as its source. An essence ignores the item level.</summary>
    List<FbModInfo> EssenceMods(ItemCatalog.BaseType type)
    {
        var byMod = new Dictionary<string, (ModCatalog.Mod Mod, List<string> Essences)>(StringComparer.Ordinal);
        foreach (var essence in _essences.All.OrderByDescending(e => e.Tier))
        {
            if (_essences.Guaranteed(essence, type) is not { GenerationType: 1 or 2 } mod || mod.Domain != type.ModDomain) continue;
            if (!byMod.TryGetValue(mod.Id, out var entry)) byMod[mod.Id] = entry = (mod, []);
            entry.Essences.Add(_items.Find(essence.Id)?.Name ?? essence.Id);
        }
        return [.. byMod.Values
            .OrderBy(e => e.Mod.GenerationType).ThenBy(e => e.Mod.ModType, StringComparer.Ordinal).ThenByDescending(e => e.Mod.Level)
            .Select(e => Info(e.Mod, i => e.Mod.RangeAt(i), string.Join(", ", e.Essences)))];
    }

    // Exciting Items' Target: gear and jewels with mods; not flasks, maps, cluster jewels or Timeless Jewels.
    static bool ImplicitTarget(ItemCatalog.BaseType type) => type.Components.Contains("Mods") && !type.Components.Contains("Flask")
        && !type.Components.Contains("Map") && !type.Components.Contains("MapKey")
        && (JewelClasses.Contains(type.Class) ? !type.Id.Contains("PassiveTreeExpansion") && !type.Id.Contains("Timeless") : !NotGear.Contains(type.Class));

    // Exciting Items' Rule in Wild mode: jewels and gear never mix; a modifier is welcome on its own kind of item; one bound
    // to its item (local, or naming a slot) stays there; any other goes on any gear.
    static bool Fits(Source source, ItemCatalog.BaseType type)
    {
        bool jewel = JewelClasses.Contains(type.Class);
        if (jewel ? !source.Jewel : !source.Gear) return false;
        if (source.Classes.Contains(type.Class)) return true;
        return !source.Bound;
    }

    static bool Blacklisted(ModCatalog.Mod mod) =>
        BlacklistIds.Any(id => mod.Id.StartsWith(id, StringComparison.OrdinalIgnoreCase))
        || mod.Stats.Any(s => BlacklistStats.Any(piece => s.Name.Contains(piece, StringComparison.OrdinalIgnoreCase)));

    List<Source> BuildImplicitSources()
    {
        var byId = new Dictionary<string, Source>(StringComparer.Ordinal);
        foreach (var unique in _uniques.All)
        {
            string? baseClass = _items.Find(unique.BaseTypeId)?.Class;
            var ids = unique.Mods.Concat(unique.Variants?.SelectMany(v => v.Mods) ?? []);
            foreach (string modId in ids.Distinct())
            {
                if (_items.Mods.ById(modId) is not { Stats.Count: > 0 } mod || Blacklisted(mod)) continue;
                if (!byId.TryGetValue(modId, out var source))
                {
                    string words = (mod.Id + " " + string.Join(' ', mod.Stats.Select(s => s.Name))).ToLowerInvariant();
                    bool bound = mod.Stats.Any(s => s.Local) || SlotWords.Any(words.Contains);
                    var ranges = (unique.Ranges ?? []).Where(r => r.Mod == modId && !r.Implicit)
                        .GroupBy(r => r.Stat).ToDictionary(g => g.Key, g => (g.First().Min, g.First().Max));
                    byId[modId] = source = new Source(mod, bound, ranges, unique.Name);
                }
                if (baseClass is not null) source.Classes.Add(baseClass);
            }
        }
        // A modifier only flasks, maps or the like have stays with them.
        return [.. byId.Values.Where(s => s.Classes.Count > 0 && !s.Classes.All(BlacklistClasses.Contains))
            .OrderBy(s => s.Unique, StringComparer.OrdinalIgnoreCase)];
    }

    // ---- checking and building ----

    public RuleContext? Context(FbSpec spec, out string? error)
    {
        error = null;
        if (spec.Mode == FoulbornMode.Unique)
        {
            if (CreateUnique(spec.Unique ?? "") is not var (item, type, entry))
            {
                error = $"The server cannot create the unique \"{spec.Unique}\".";
                return null;
            }
            var (implicits, explicits) = Slots(item, entry);
            var (prefixes, suffixes) = _rolls.RareMaxAffixes(item);
            var links = Links(entry.DefinitionName, explicits);
            return Rules(type, implicits, explicits, [.. links.Select(l => l.Mutation)], spec.ItemLevel, prefixes, suffixes,
                // A legacy value shares its modifier's id and slots.
                links.GroupBy(l => l.Mutation.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Slots, StringComparer.Ordinal),
                unique: true);
        }
        if (!_bases.TryGetValue(spec.BaseId ?? "", out var baseType))
        {
            error = $"No craftable base \"{spec.BaseId}\".";
            return null;
        }
        var created = ItemCatalog.Create(baseType);
        var (maxPrefixes, maxSuffixes) = _rolls.RareMaxAffixes(created);
        return Rules(baseType, BaseImplicits(baseType, created), [], [], spec.ItemLevel, maxPrefixes, maxSuffixes);
    }

    RuleContext Rules(ItemCatalog.BaseType type, List<FbModInfo> implicits, List<FbModInfo> explicits, List<FbModInfo> mutations,
        int itemLevel, int prefixes, int suffixes, IReadOnlyDictionary<string, IReadOnlyList<int>>? mutationSlots = null,
        bool unique = false)
    {
        var implicitPool = ImplicitTarget(type)
            ? _implicitSources.Value.Where(s => Fits(s, type)).ToDictionary(s => s.Mod.Id, s => s, StringComparer.Ordinal)
            : [];
        var affixes = new Lazy<Dictionary<string, FbModInfo>>(() =>
            Affixes(type, Math.Clamp(itemLevel, 1, 100)).ToDictionary(m => m.Id, StringComparer.Ordinal));
        var essences = new Lazy<Dictionary<string, FbModInfo>>(() => EssenceMods(type).ToDictionary(m => m.Id, StringComparer.Ordinal));
        var corrupted = new Lazy<Dictionary<string, FbModInfo>>(() =>
            CorruptedImplicits(type, Math.Clamp(itemLevel, 1, 100)).ToDictionary(m => m.Id, StringComparer.Ordinal));
        // Eldritch implicits are for normal, magic and rare items: a unique's context has none.
        var eldritch = new Lazy<Dictionary<string, FbModInfo>>(() => !unique && EldritchTarget(type)
            ? EldritchImplicits(type).ToDictionary(m => m.Id, StringComparer.Ordinal) : []);
        return new RuleContext(implicits, explicits, mutations,
            id => implicitPool.TryGetValue(id, out var s) ? SourceInfo(s) : null,
            id => affixes.Value.GetValueOrDefault(id) ?? essences.Value.GetValueOrDefault(id),
            prefixes, suffixes, type.Components.Contains("Quality"), mutationSlots,
            id => corrupted.Value.GetValueOrDefault(id),
            id => eldritch.Value.GetValueOrDefault(id),
            id => CrucibleFor(id, type, Math.Clamp(itemLevel, 1, 100)));
    }

    /// <summary>The item a checked plan describes, made with the game's own code, and its wording.</summary>
    /// <param name="held">Editing the held item (free mode): the item on the cursor. On its base the new item is built
    /// from it (<see cref="Edit"/>); on another base it is ignored.</param>
    public (Item Item, ItemCatalog.BaseType Type, FbItemPreview Preview)? Build(FoulbornPlan plan, out string? error, Item? held = null)
    {
        error = null;
        FbSpec spec = plan.Spec;
        Item item;
        ItemCatalog.BaseType type;
        string name;
        if (spec.Mode == FoulbornMode.Unique)
        {
            if (CreateUnique(spec.Unique) is not var (unique, uniqueType, entry))
            {
                error = $"The server cannot create the unique \"{spec.Unique}\".";
                return null;
            }
            if (!spec.Free && unique.FracturedCount > 0 && plan.FracturedCount > 0)
            {
                error = $"{entry.DefinitionName} has fractured modifiers of its own: it cannot get another.";
                return null;
            }
            // In free mode the plan names every explicit, the unique's own included, so its fractured count is the plan's.
            // The unique's own fractured modifiers (its first FracturedCount explicits) come as plain originals from the
            // draft: they stay fractured, and so go first.
            if (spec.Free && unique.FracturedCount > 0)
                plan = plan with
                {
                    Mods = [.. plan.Mods.Select(m => m.Role == FoulbornRole.Original && m.Slot >= 0 && m.Slot < unique.FracturedCount
                        ? m with { Fractured = true } : m)],
                };
            byte fractured = (byte)(spec.Free ? plan.FracturedCount : unique.FracturedCount + plan.FracturedCount);
            (item, type, name) = (unique with { FracturedCount = fractured }, uniqueType, entry.DefinitionName);
        }
        else
        {
            if (!_bases.TryGetValue(spec.BaseId, out var baseType))
            {
                error = $"No craftable base \"{spec.BaseId}\".";
                return null;
            }
            var rarity = spec.Rarity.ToLowerInvariant() switch
            {
                "magic" => ItemRarity.Magic,
                "rare" => ItemRarity.Rare,
                "unique" when spec.Free => ItemRarity.Unique,
                _ => ItemRarity.Normal,
            };
            var (sockets, links) = _items.DefaultSockets(baseType, spec.ItemLevel, random: Random.Shared);
            item = ItemCatalog.Create(baseType, sockets, links) with
            {
                Rarity = rarity,
                Identified = true,
                NameWords = rarity == ItemRarity.Rare ? _rolls.RareName(baseType, Random.Shared) : [],
                FracturedCount = (byte)plan.FracturedCount,
            };
            (type, name) = (baseType, "");
            if (rarity == ItemRarity.Rare) name = _rolls.NameOf(item.NameWords);
        }

        // The item's own lists stay where nothing replaces them (a cluster jewel's enchantments, a unique's hidden mods);
        // its implicits and explicits are the plan's, in the plan's order.
        var kept = item.Mods.Where(m => m.Section is not (ModSection.Implicit or ModSection.Explicit)).ToList();
        var implicitMods = plan.Implicits.Select(p => Mod(p, ModSection.Implicit)).ToList();
        var explicitMods = plan.Explicits.Select(p => Mod(p, ModSection.Explicit)).ToList();
        // Free mode: the player's enchantments (an anoint...) replace the item's own.
        var enchantMods = plan.Enchants.Select(p => Mod(p, ModSection.Enchant)).ToList();
        if (enchantMods.Count > 0) kept = [.. kept.Where(m => m.Section != ModSection.Enchant)];
        // Crucible modifiers are in the scourge list too, the one the client words in orange. Free mode: the plan's are the
        // item's whole scourge list (none in the plan means none).
        var scourgeMods = plan.Scourges.Select(p => Mod(p, ModSection.Scourge)).ToList();
        if (spec.Free) kept = [.. kept.Where(m => m.Section != ModSection.Scourge)];
        if (implicitMods.Any(m => m is null) || explicitMods.Any(m => m is null) || enchantMods.Any(m => m is null)
            || scourgeMods.Any(m => m is null))
        {
            error = "A modifier is missing from the game data.";
            return null;
        }
        item = item with
        {
            ItemLevel = (byte)Math.Clamp(spec.ItemLevel, 1, 100),
            Quality = (byte)Math.Clamp(spec.Quality, 0, spec.Free ? FoulbornProtocol.MaxFreeQuality : FoulbornRules.MaxQuality),
            Corrupted = item.Corrupted || spec.Corrupted || spec.Volatile,
            Foulborn = plan.Foulborn,
            Vestigial = spec.Free ? spec.Vestigial : item.Vestigial,
            Mirrored = MirroredOf(item.Mirrored, spec, editing: held is not null && held.TypeHash == item.TypeHash),
            Split = item.Split || HasState(spec, "split"),
            Synthesised = item.Synthesised || HasState(spec, "synthesised"),
            Influences = item.Influences | Influences(spec),
            Mods = [.. kept.Where(m => m.Section == ModSection.Enchant), .. enchantMods.OfType<ItemMod>(), .. implicitMods.OfType<ItemMod>(), .. explicitMods.OfType<ItemMod>(),
                .. scourgeMods.OfType<ItemMod>(), .. kept.Where(m => m.Section != ModSection.Enchant)],
        };

        // Free mode: the sockets the spec names, up to 6 on any base that can have sockets (FreeSockets; a base without
        // any keeps the sockets the game gave the made item). An edit that keeps the held item's sockets is never refused.
        if (spec.Free && !string.IsNullOrWhiteSpace(spec.Sockets))
        {
            if (ParseSockets(spec.Sockets, out var sockets, out var links, out string? socketError) is false)
            {
                error = socketError;
                return null;
            }
            string wanted = SocketText(item with { Sockets = sockets, Links = links });
            string? heldLayout = held is not null && held.TypeHash == item.TypeHash ? SocketText(held) : null;
            if (FreeSockets.Check(sockets.Count, wanted, CurrencyEffects.SocketCapacity(item, type), item.Sockets.Count, heldLayout,
                    oneSocket: type.HasOneSocket)
                is { } capError)
            {
                error = capError;
                return null;
            }
            item = item with { Sockets = sockets, Links = links };
            item = GrantAbyssalSockets(item, spec.Sockets);
        }

        // Editing the held item: on its base, the new item is the held item with what the code carries replaced.
        var fromHeld = new List<string>();
        if (spec.Free && held is not null && held.TypeHash == item.TypeHash)
        {
            if (Edit(held, item, fromHeld, out string? editError) is not { } edited)
            {
                error = editError;
                return null;
            }
            item = edited;
            if (item.Rarity == ItemRarity.Rare && item.NameWords.Count > 0) name = _rolls.NameOf(item.NameWords);
        }
        // Which of the spec's modifiers each line is of (the plan has them in the spec's order).
        int At(PlannedMod planned)
        {
            for (int i = 0; i < plan.Mods.Count; i++)
                if (ReferenceEquals(plan.Mods[i], planned)) return i;
            return -1;
        }
        var scourges = plan.Scourges.ToList();
        var scourgeLines = item.Mods.Where(m => m.Section == ModSection.Scourge)
            .SelectMany((m, i) => _items.Mods.ByHash(m.Hash) is { } mod
                ? ValueLines(mod, m.Values).Select(text => i < scourges.Count
                    ? new FbPreviewLine(text, scourges[i].Role == FoulbornRole.Crucible ? "crucible" : "scourge", At(scourges[i]))
                    : new FbPreviewLine(text, "scourge")) : []);

        var enchantLines = kept.Where(m => m.Section == ModSection.Enchant)
            .SelectMany(m => _items.Mods.ByHash(m.Hash) is { } mod ? ValueLines(mod, m.Values) : Array.Empty<string>())
            .Select(text => new FbPreviewLine(text, "enchant"))
            .Concat(plan.Enchants.SelectMany(p => _items.Mods.ById(p.Mod.Id) is { } mod
                ? ValueLines(mod, p.Values).Select(text => new FbPreviewLine(text, "enchant", At(p))) : []));
        var preview = new FbItemPreview(
            Name: name.Length > 0 ? name : type.Name,
            BaseName: type.Name,
            Rarity: item.Rarity.ToString().ToLowerInvariant(),
            ItemLevel: item.ItemLevel,
            Quality: item.Quality,
            Foulborn: item.Foulborn,
            Corrupted: item.Corrupted,
            Fractured: item.FracturedCount,
            Implicits: [.. enchantLines, .. plan.Implicits.SelectMany(p => PreviewLines(p, spec.Volatile, At(p)))],
            Explicits: [.. plan.Explicits.SelectMany(p => PreviewLines(p, spec.Volatile, At(p))), .. scourgeLines],
            Vestigial: item.Vestigial,
            States: [.. FoulbornStates.All.Where(s => s switch
            {
                "mirrored" => item.Mirrored,
                "split" => item.Split,
                "synthesised" => item.Synthesised,
                _ => Influences(s) is var f && f != ItemInfluence.None && item.Influences.HasFlag(f),
            })],
            Sockets: SocketText(item),
            Kept: fromHeld.Count > 0 ? fromHeld : null);
        return (item, type, preview);
    }

    /// <summary>An item built from the held item, without what would duplicate it when the held item stays too (it was
    /// dropped during Generate): its socketed gems, its transferred skin, its skill bar gem id.</summary>
    internal static Item WithoutTakenOver(Item item) => item with
    {
        Sockets = [.. item.Sockets.Select(s => s with { Gem = null })],
        SkinTransferSource = null,
        SkillBarGemId = null,
    };

    /// <summary>
    /// Editing a held item: the new item is the held item with only what an item code carries replaced (its unique or
    /// rarity and art, level, quality, flags, states, influences, enchantments, implicits, explicits, scourge modifiers
    /// and fractured count, sockets), so everything else (a transferred skin, catalyst quality, the defence roll, memory
    /// strands, stack size, a field added to Item later...) is kept by default. Also kept: the rare name while it stays
    /// rare, and the hidden modifiers (a code does not carry them) unless the new item makes its own (a unique's hidden
    /// ones). The scourge modifiers are the new item's: the code carries the held item's, so one the player removed in
    /// the Creator is gone, and an empty list means none. Socketed
    /// gems stay when the sockets keep their colours and links; when they change, the edit is refused rather than drop
    /// the gems. <paramref name="kept"/> gets what was kept, for the preview. Null with why when refused.
    /// </summary>
    internal static Item? Edit(Item held, Item made, List<string> kept, out string? error)
    {
        error = null;
        if (held.TypeHash != made.TypeHash)
        {
            error = "The new item is another base than the held item.";
            return null;
        }
        IReadOnlyList<ItemSocket> sockets = made.Sockets;
        IReadOnlyList<byte>? links = made.Links;
        int gems = held.Sockets.Count(s => s.Gem is not null);
        if (SocketText(held) == SocketText(made))
        {
            // The same sockets: the held item's own, with their gems.
            (sockets, links) = (held.Sockets, held.Links);
            if (gems > 0) kept.Add($"{gems} socketed gem(s)");
        }
        else if (gems > 0)
        {
            error = $"The held item has {gems} gem(s) in its sockets and the sockets change ({SocketText(held)} to {SocketText(made)}): "
                + "take the gems out first, or keep its sockets.";
            return null;
        }

        var mods = made.Mods.Where(m => m.Section != ModSection.Hidden).ToList();
        var madeHidden = made.Mods.Where(m => m.Section == ModSection.Hidden).ToList();
        var heldHidden = held.Mods.Where(m => m.Section == ModSection.Hidden).ToList();
        bool keepHidden = made.Rarity != ItemRarity.Unique && madeHidden.Count == 0;
        mods.AddRange(keepHidden ? heldHidden : madeHidden);
        if (keepHidden && heldHidden.Count > 0) kept.Add($"{heldHidden.Count} hidden modifier(s)");

        bool keepName = made.Rarity == ItemRarity.Rare && held.Rarity == ItemRarity.Rare && held.NameWords.Count > 0;
        if (keepName) kept.Add("rare name");
        if (held.AlternateQualityType is not null) kept.Add("alternate (catalyst) quality");
        if (held.SkinTransferSource is not null) kept.Add("transferred skin");
        return held with
        {
            VisualIdentity = made.VisualIdentity,
            Components = made.Components,
            Rarity = made.Rarity,
            Identified = made.Identified,
            ItemLevel = made.ItemLevel,
            Quality = made.Quality,
            Corrupted = made.Corrupted,
            Foulborn = made.Foulborn,
            Vestigial = made.Vestigial,
            Mirrored = made.Mirrored,
            Split = made.Split,
            Synthesised = made.Synthesised,
            Influences = made.Influences,
            FracturedCount = made.FracturedCount,
            Mods = mods,
            Sockets = sockets,
            Links = links,
            NameWords = keepName ? held.NameWords : made.NameWords,
        };
    }

    /// <summary>Whether the made item is mirrored: when the spec says so, or when its unique is by definition, unless it is
    /// an edit of a held item. The spec then has the held item's own state, so one taken off stays off.</summary>
    internal static bool MirroredOf(bool own, FbSpec spec, bool editing) => (own && !editing) || HasState(spec, "mirrored");

    static bool HasState(FbSpec spec, string state) =>
        spec.Free && (spec.States ?? []).Contains(state, StringComparer.OrdinalIgnoreCase);

    static ItemInfluence Influences(FbSpec spec) =>
        spec.Free ? (spec.States ?? []).Aggregate(ItemInfluence.None, (all, s) => all | Influences(s)) : ItemInfluence.None;

    static ItemInfluence Influences(string state) => state.ToLowerInvariant() switch
    {
        "shaper" => ItemInfluence.Shaper,
        "elder" => ItemInfluence.Elder,
        "crusader" => ItemInfluence.Crusader,
        "redeemer" => ItemInfluence.Redeemer,
        "hunter" => ItemInfluence.Hunter,
        "warlord" => ItemInfluence.Warlord,
        _ => ItemInfluence.None,
    };

    /// <summary>Abyssal sockets set by hand get the modifier that grants them (<see cref="AbyssSocketGrant"/>): the item's
    /// own "Has N Abyssal Sockets" implicit is raised, or one is added after its implicits.</summary>
    Item GrantAbyssalSockets(Item item, string layout)
    {
        int granted = ItemModStats.Local(item, _items.Mods).GetValueOrDefault(Stat.LocalHasXAbyssSockets);
        int missing = AbyssSocketGrant.Missing(layout, granted);
        if (missing == 0 || _items.Mods.ById(AbyssSocketGrant.ModId) is not { } row) return item;
        var mods = item.Mods.ToList();
        int own = mods.FindIndex(m => m.Hash == row.Hash && m.Values.Count > 0);
        if (own >= 0)
            mods[own] = mods[own] with { Values = [mods[own].Values[0] + missing, .. mods[own].Values.Skip(1)] };
        else
        {
            int at = mods.FindLastIndex(m => m.Section is ModSection.Enchant or ModSection.Implicit) + 1;
            mods.Insert(at, new ItemMod(ModSection.Implicit, row.Hash, [missing]));
        }
        return item with { Mods = mods };
    }

    /// <summary>"RRGB BB": R G B W A (abyss) D (delve) per socket, a word per link group (the count is checked by
    /// <see cref="FreeSockets"/>).</summary>
    static bool ParseSockets(string text, out IReadOnlyList<ItemSocket> sockets, out IReadOnlyList<byte>? links, out string? error)
    {
        var list = new List<ItemSocket>();
        var groups = new List<byte>();
        error = null;
        foreach (string word in text.Replace("-", "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (char c in word.ToUpperInvariant())
            {
                SocketColour? colour = c switch
                {
                    'R' => SocketColour.Red, 'G' => SocketColour.Green, 'B' => SocketColour.Blue,
                    'W' => SocketColour.White, 'A' => SocketColour.Abyss, 'D' => SocketColour.Delve, _ => null,
                };
                if (colour is null) { error = $"Socket colour '{c}' is not one of R G B W A D."; break; }
                list.Add(new ItemSocket(colour.Value));
            }
            if (error is not null) break;
            groups.Add((byte)word.Length);
        }
        sockets = list;
        links = groups;
        return error is null;
    }

    static string SocketText(Item item)
    {
        if (item.Sockets.Count == 0) return "";
        char C(ItemSocket s) => s.Colour switch
        {
            SocketColour.Red => 'R', SocketColour.Green => 'G', SocketColour.Blue => 'B',
            SocketColour.White => 'W', SocketColour.Abyss => 'A', _ => 'D',
        };
        var groups = item.Links ?? [.. Enumerable.Repeat((byte)1, item.Sockets.Count)];
        var words = new List<string>();
        int at = 0;
        foreach (byte size in groups)
        {
            words.Add(new string([.. item.Sockets.Skip(at).Take(size).Select(C)]));
            at += size;
        }
        return string.Join(' ', words);
    }

    /// <summary>An item as a free-mode item code: its unique (found by its base and name word) or base, rarity, level,
    /// quality, flags, states, sockets, and its enchantments, implicits, explicits and scourge modifiers by Mods.dat Id
    /// with their values. Hidden modifiers are not part of a code.</summary>
    public FoulbornItemCode? CodeOf(Item item, out string? error)
    {
        error = null;
        if (_items.ByHash(item.TypeHash) is not { } type)
        {
            error = "The held item's base is not in the game data.";
            return null;
        }
        // The unique: of those on the same base that share its name word, the variant ("Name (A)" / "Name (B)") whose own
        // modifiers and art match the item best (UniqueVariants); one whose modifiers were all replaced is still named.
        string? unique = null;
        if (item.Rarity == ItemRarity.Unique)
        {
            var itemMods = item.Mods.Where(m => m.Section is ModSection.Implicit or ModSection.Explicit).Select(m => m.Hash).ToHashSet();
            var candidates = new List<(string Name, int Score)>();
            foreach (var entry in _uniqueEntries.Values)
            {
                if (entry.Info.BaseId != type.Id || CreateUnique(entry.Info.Name) is not var (made, _, _)) continue;
                if (!made.NameWords.Intersect(item.NameWords).Any()) continue;
                candidates.Add((entry.Info.Name, UniqueVariants.Score(
                    made.Mods.Where(m => m.Section is ModSection.Implicit or ModSection.Explicit).Select(m => m.Hash), itemMods,
                    made.VisualIdentity == item.VisualIdentity)));
            }
            unique = UniqueVariants.Pick(candidates);
        }
        var mods = new List<FoulbornItemCode.Mod>();
        int explicits = 0;
        foreach (var m in item.Mods)
        {
            if (m.Section is not (ModSection.Enchant or ModSection.Implicit or ModSection.Explicit or ModSection.Scourge)) continue;
            // A modifier the game data cannot name would be left out of the code, and Generate would then delete it:
            // the item cannot be edited (or exported) instead.
            if (_items.Mods.ByHash(m.Hash) is not { } mod)
            {
                error = $"The held item has a {m.Section.ToString().ToLowerInvariant()} modifier (hash {m.Hash}) that is not in "
                    + "the game data, so it cannot be turned into an item code without losing it.";
                return null;
            }
            switch (m.Section)
            {
                case ModSection.Enchant: mods.Add(new(mod.Id, false, [.. m.Values], false, Enchant: true)); break;
                case ModSection.Scourge: mods.Add(new(mod.Id, false, [.. m.Values], false, Scourge: true)); break;
                case ModSection.Implicit: mods.Add(new(mod.Id, true, [.. m.Values], false)); break;
                case ModSection.Explicit: mods.Add(new(mod.Id, false, [.. m.Values], explicits++ < item.FracturedCount)); break;
            }
        }
        var states = FoulbornStates.All.Where(s => s switch
        {
            "mirrored" => item.Mirrored,
            "split" => item.Split,
            "synthesised" => item.Synthesised,
            _ => Influences(s) is var f && f != ItemInfluence.None && item.Influences.HasFlag(f),
        }).ToList();
        string rarity = item.Rarity.ToString().ToLowerInvariant();
        return new FoulbornItemCode(unique, unique is null ? type.Id : null, rarity, item.ItemLevel, item.Quality, item.Corrupted,
            item.Vestigial, item.Foulborn, states, SocketText(item), mods);
    }

    ItemMod? Mod(PlannedMod planned, ModSection section) =>
        _items.Mods.ById(planned.Mod.Id) is { } mod ? new ItemMod(section, mod.Hash, [.. planned.Values]) : null;

    IEnumerable<FbPreviewLine> PreviewLines(PlannedMod planned, bool volatileItem, int index)
    {
        if (_items.Mods.ById(planned.Mod.Id) is not { } mod) yield break;
        // A Volatile Vaal Orb's value past the modifier's own roll shows in the corruption colour.
        bool pastRoll = volatileItem && planned.Role is FoulbornRole.Original or FoulbornRole.Mutated
            && planned.Values.Select((v, i) => i < planned.Mod.Stats.Count && (v < planned.Mod.Stats[i].Min || v > planned.Mod.Stats[i].Max)).Any(x => x);
        string kind = planned.Empowered ? "empowered"
            : pastRoll ? "volatile"
            : planned.Fractured ? "fractured"
            : planned.Role switch
            {
                FoulbornRole.Mutated => "mutated",
                FoulbornRole.UniqueImplicit => "unique_implicit",
                FoulbornRole.CorruptedImplicit => "corrupted_implicit",
                FoulbornRole.EldritchImplicit => "eldritch_implicit",
                FoulbornRole.OwnImplicit or FoulbornRole.FreeImplicit => "implicit",
                _ when planned.Mod.Id.StartsWith("MutatedUnique", StringComparison.Ordinal) => "mutated",
                _ => "explicit",
            };
        foreach (string line in ValueLines(mod, planned.Values))
            yield return new FbPreviewLine(line, kind, index);
    }
}
