#nullable enable
// The unique roll editor's Gateway side for 'all-the-commands'. Like AllTheCommandsLocalExileEntry.cs and
// FoulbornGatewayHost.cs, LocalExile's ModHost compiles this file at load time against the live Gateway.
// - FoulbornGameCatalog.UniqueDetail (FoulbornGatewayHost.cs): a unique's implicits and explicits with their own roll
//   ranges and the client's wording, the same view the Foulborn Creator shows;
// - UniqueCatalog.Find + Create + RollsOf: the unique made with its name word, art and sockets, from the same seed per
//   name as UniqueDetail, so its modifiers are the ones listed;
// - Game.ItemsOf + PlayerInventories + InstanceItems.InventoryChange + Program.Send: the delivery /item uses.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DualMod.AllTheCommands.Server;
using DualMod.AllTheCommands.Shared;
using GameServer.Core;
using GameServer.Core.Protocol.Instance;

public sealed class UniqueRollsGatewayHost(Func<string, Player?> playerOf, Action<string> log) : IUniqueRollsHost
{
    public RollsResponse Describe(string connectionId, RollsRequest request, bool ownValues)
    {
        if (playerOf(connectionId) is not { } player)
            return new RollsResponse(request.RequestId, request.Unique, false, "The character is not in game.", []);
        var items = Game.ItemsFor(player);
        var catalog = FoulbornGameCatalog.For(items, Game.UniquesFor(player), Game.RollsFor(player), Game.EssencesFor(player));
        if (catalog.UniqueDetail(request.Unique) is not { } detail)
            return new RollsResponse(request.RequestId, request.Unique, false, $"The server has no rolls for \"{request.Unique}\".", []);

        return new RollsResponse(request.RequestId, request.Unique, true, null,
            ModsOf(catalog, items, detail, Game.UniquesFor(player).Find(request.Unique), player.Character.ClassRow, ownValues));
    }

    /// <summary>The unique's modifiers as the editor lists them; with <paramref name="ownValues"/> its explicits take any
    /// value of <see cref="OwnValues.Range"/>, starting at the game's.</summary>
    internal static List<RollMod> ModsOf(FoulbornGameCatalog catalog, ItemCatalog items, FbUniqueDetailResponse detail,
        UniqueCatalog.Definition? definition, int playerClass, bool ownValues)
    {
        var choices = definition is not null ? Choices(definition) : null;
        List<RollMod> mods = [.. detail.Implicits.Select(m => Mod(m, "implicit"))
            .Concat(detail.Explicits.Select(m => Mod(m, "explicit") with
            {
                Options = IsNotableMod(items.Mods.ById(m.Id))
                    ? NotableOptions(playerClass)
                    : Options(catalog, items.Mods, choices, m.Id),
            }))];
        return ownValues ? [.. mods.Select(m => m.Section == "explicit" ? Typed(catalog, m) : m)] : mods;
    }

    static RollMod Typed(FoulbornGameCatalog catalog, RollMod mod)
    {
        var (lines, values) = Typed(catalog, mod.Id, mod.Lines, mod.Values);
        return mod with
        {
            Lines = lines,
            Values = values,
            Options = mod.Options is null ? null : [.. mod.Options.Select(o =>
            {
                var (optionLines, optionValues) = Typed(catalog, o.Id, o.Lines, o.Values);
                return new RollChoice(o.Id, optionLines, optionValues);
            })],
        };
    }

    /// <summary>The wording and values of a modifier whose values are typed: the wider ranges, the same start values.</summary>
    static (IReadOnlyList<string> Lines, IReadOnlyList<RollValue> Values) Typed(FoulbornGameCatalog catalog, string id,
        IReadOnlyList<string> lines, IReadOnlyList<RollValue> values) =>
        (catalog.Word(RollChoices.ModOf(id), "option", OwnValues.Range) is { Lines.Count: > 0 } info ? info.Lines : lines,
            [.. values.Select(v => v with { Min = OwnValues.Range(v.Stat).Min, Max = OwnValues.Range(v.Stat).Max })]);

    static RollMod Mod(FbModInfo info, string section) =>
        new(info.Id, section, info.Lines, Values(info, null));

    static IReadOnlyList<RollValue> Values(FbModInfo info, int?[]? fixedValues) =>
        [.. info.Stats.Select((s, i) => fixedValues is not null && i < fixedValues.Length && fixedValues[i] is int v
            ? new RollValue(s.Stat, v, v, v)
            : new RollValue(s.Stat, s.Min, s.Max, s.Max))];

    /// <summary>
    /// The affixes a unique can have in place of a rolled one: each pool its encounter modifiers are drawn from (Sublime
    /// Vision, Watcher's Eye, ...), and a radius jewel's variants (The Light of Meaning, Thread of Hope, ...), with the
    /// value a variant fixes. Null when the unique has none.
    /// </summary>
    static AffixChoices? Choices(UniqueCatalog.Definition definition)
    {
        var pools = new List<IReadOnlyList<string>>();
        foreach (var group in definition.RollGroups ?? [])
            pools.Add([.. group.Options.Where((_, i) => group.Weights is not { } w || i >= w.Length || w[i] > 0)]);

        IReadOnlyDictionary<string, int> fixedValues = new Dictionary<string, int>();
        if (RadiusJewelCatalogue.All.FirstOrDefault(e => e.Name.Equals(definition.Name, StringComparison.OrdinalIgnoreCase))
            is { Variants: { Length: > 0 } variants })
        {
            List<(string ModId, int? Value)> listed = [.. variants.Select(v => (v.ModId, v.Value))];
            pools.Add(RollChoices.VariantIds(listed));
            fixedValues = RollChoices.FixedValues(listed);
        }
        return pools.Count > 0 ? new AffixChoices(pools, fixedValues) : null;
    }

    /// <summary>Whether a modifier is a Forbidden Flame's or Flesh's: its value is the ascendancy notable it allocates.</summary>
    static bool IsNotableMod(ModCatalog.Mod? mod) =>
        mod is { Stats.Count: > 0 } && mod.Stats[0].Id is Stat.UniqueJewelGrantsNotableHashPart1 or Stat.UniqueJewelGrantsNotableHashPart2;

    /// <summary>
    /// Every ascendancy notable a Forbidden jewel can have, as "Notable (Ascendancy)": the player's own class first (the
    /// pair works only for that class), then by class, ascendancy and name. Without values, the notable being the choice:
    /// a few hundred options have to fit in one 64 KB message.
    /// </summary>
    static IReadOnlyList<RollChoice>? NotableOptions(int playerClass)
    {
        var ascendancies = ClientTables.TableOrEmpty("Ascendancy")
            .ToDictionary(row => row.Index, row => row.Text("Name") ?? row.Text("Id") ?? "");
        var notables = new Dictionary<int, (int Class, string Ascendancy, string Name)>();
        foreach (var row in ClientTables.TableOrEmpty("PassiveSkills"))
            if (row.IntOrNull("PassiveSkillGraphId") is int graph && ForbiddenJewels.ClassRowOf(graph) is int cls
                && row.IntOrNull("AscendancyKey") is int key && row.Text("Name") is { Length: > 0 } name)
                notables.TryAdd(graph, (cls, ascendancies.GetValueOrDefault(key, ""), name));
        if (notables.Count == 0) return null;
        return [.. notables
            .OrderBy(n => n.Value.Class == playerClass ? 0 : 1).ThenBy(n => n.Value.Class)
            .ThenBy(n => n.Value.Ascendancy, StringComparer.Ordinal).ThenBy(n => n.Value.Name, StringComparer.Ordinal)
            .Select(n => new RollChoice(RollChoices.NotableId(n.Key), [$"{n.Value.Name} ({n.Value.Ascendancy})"], []))];
    }

    sealed record AffixChoices(List<IReadOnlyList<string>> Pools, IReadOnlyDictionary<string, int> FixedValues);

    static IReadOnlyList<RollChoice>? Options(FoulbornGameCatalog catalog, ModCatalog mods, AffixChoices? choices, string modId)
    {
        if (choices is null || RollChoices.PoolOf(modId, choices.Pools) is not { } pool) return null;
        var options = new List<RollChoice>();
        foreach (string id in pool)
        {
            int?[]? fixedValues = FixedRing(id, choices, mods);
            if (catalog.Word(RollChoices.ModOf(id), "option", fixedValues) is { Lines.Count: > 0 } info)
                options.Add(new RollChoice(id, info.Lines, Values(info, fixedValues)));
        }
        return options.Count > 1 ? options : null;
    }

    /// <summary>A variant's fixed value goes on its variable ring stat, as RadiusJewelCatalogue.CreateMod puts it.</summary>
    static int?[]? FixedRing(string id, AffixChoices choices, ModCatalog mods) =>
        (RollChoices.ValueOf(id) ?? (choices.FixedValues.TryGetValue(id, out int pinned) ? pinned : null)) is int value
            && mods.ById(RollChoices.ModOf(id)) is { } mod
            ? [.. mod.Stats.Select(s => s.Id == Stat.LocalJewelVariableRingRadiusValue ? value : (int?)null)]
            : null;

    public async Task<RollsBuildResponse> BuildAsync(string connectionId, RollsBuildRequest request, bool ownValues, CancellationToken cancellationToken)
    {
        RollsBuildResponse Fail(string message) => new(request.RequestId, request.Unique, false, message);
        if (playerOf(connectionId) is not { } player)
            return Fail("The character is not in game.");

        var items = Game.ItemsFor(player);
        var uniques = Game.UniquesFor(player);
        if (uniques.Find(request.Unique) is not { } definition
            || uniques.Create(definition, new Random(Seed(request.Unique))) is not { } item
            || items.ByHash(item.TypeHash) is not { } type)
            return Fail($"The server cannot make \"{request.Unique}\".");

        if (WithRolls(items, uniques, definition, item, player.Character.ClassRow, request, ownValues, out string error) is not { } made)
            return Fail(error);
        item = made;

        cancellationToken.ThrowIfCancellationRequested();
        var inventory = Game.ItemsOf(player);
        if (inventory.FreeCell(PlayerInventories.MainInventory, type.Width, type.Height, Game.ShapeOf) is not { } cell)
            return Fail($"No room in the inventory for a {type.Width}x{type.Height} item.");
        var added = inventory.Put(PlayerInventories.MainInventory, new InventoryItem(inventory.NewItemId(), cell.X, cell.Y, item));
        await Program.Send(player, InstanceItems.InventoryChange(PlayerInventories.InventoryId(PlayerInventories.MainInventory),
            inventory.NextRevision(PlayerInventories.MainInventory), [], [added]), $"0x00bf inventory 1: rolls {request.Unique}");
        log($"Unique rolls: {request.Unique} for {player.Character.Name}");
        return new RollsBuildResponse(request.RequestId, request.Unique, true, $"{request.Unique} is in your inventory.");
    }

    /// <summary>The unique with the chosen affixes and values, or null and why not.</summary>
    internal static Item? WithRolls(ItemCatalog items, UniqueCatalog uniques, UniqueCatalog.Definition definition, Item item,
        int playerClass, RollsBuildRequest request, bool ownValues, out string error)
    {
        error = "";
        // The implicits, then the explicits, each as UniqueDetail lists them (a modifier missing from the data is not
        // listed there either); request.Values holds one list per listed modifier.
        var rolls = uniques.RollsOf(item);
        var listed = item.Mods.Where(m => m.Section == ModSection.Implicit)
            .Concat(item.Mods.Where(m => m.Section == ModSection.Explicit))
            .Where(m => items.Mods.ByHash(m.Hash) is not null)
            .ToList();
        if (request.Values.Count != listed.Count)
        {
            error = "The modifiers changed; pick the unique again.";
            return null;
        }

        // The chosen affixes: each row only to one of its own options (the pools Describe offered), none twice.
        var choices = Choices(definition);
        List<string> rolledIds = [.. listed.Select(m => items.Mods.ByHash(m.Hash)!.Id)];
        List<IReadOnlyList<string>?> options = [.. listed.Select((m, k) => m.Section != ModSection.Explicit ? null
            : IsNotableMod(items.Mods.ByHash(m.Hash)) ? NotableOptions(playerClass)?.Select(o => o.Id).ToList()
            : choices is not null ? RollChoices.PoolOf(rolledIds[k], choices.Pools) : null)];
        if (RollChoices.Validate(rolledIds, request.ModIds, options) is { } choiceError)
        {
            error = choiceError;
            return null;
        }
        var effective = RollChoices.Effective(rolledIds, request.ModIds);

        var chosen = new Dictionary<ItemMod, ItemMod>(ReferenceEqualityComparer.Instance);
        for (int k = 0; k < listed.Count; k++)
        {
            ItemMod original = listed[k];
            if (RollChoices.NotableOf(effective[k]) is int notable)
            {
                chosen[original] = original with { Values = [notable, .. original.Values.Skip(1)] };
                continue;
            }
            bool swapped = effective[k] != rolledIds[k];
            if (items.Mods.ById(RollChoices.ModOf(effective[k])) is not { } mod)
            {
                error = $"The server has no affix {effective[k]}.";
                return null;
            }
            IReadOnlyList<int> wanted = request.Values[k];
            int[] values = swapped ? mod.MaxValues().ToArray() : original.Values.ToArray();
            int?[]? fixedValues = swapped && choices is not null ? FixedRing(effective[k], choices, items.Mods) : null;
            for (int i = 0; i < values.Length; i++)
            {
                if (fixedValues is not null && i < fixedValues.Length && fixedValues[i] is int fixedValue)
                {
                    values[i] = fixedValue;
                    continue;
                }
                if (i >= wanted.Count) continue;
                var (min, max) = ownValues && original.Section == ModSection.Explicit ? OwnValues.Range(mod.Stats[i].Name)
                    : (swapped ? null : rolls?.Invoke(mod, original.Section, i)) ?? mod.RangeAt(i);
                values[i] = Math.Clamp(wanted[i], Math.Min(min, max), Math.Max(min, max));
            }
            chosen[original] = swapped ? new ItemMod(original.Section, mod.Hash, values) : original with { Values = values };
        }
        return item with { Mods = [.. item.Mods.Select(m => chosen.TryGetValue(m, out var c) ? c : m)] };
    }

    // The same seed per name as the Foulborn Creator's CreateUnique (FoulbornGatewayHost.cs), so a unique that rolls which
    // modifiers it has, as Watcher's Eye does, gets the ones UniqueDetail listed.
    static int Seed(string text)
    {
        unchecked
        {
            int hash = (int)2166136261;
            foreach (char c in text.ToLowerInvariant()) hash = (hash ^ c) * 16777619;
            return hash & 0x7fffffff;
        }
    }
}
