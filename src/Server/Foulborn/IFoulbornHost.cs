using DualMod.AllTheCommands.Shared;

namespace DualMod.AllTheCommands.Server.Foulborn;

/// <summary>
/// The live game data the Foulborn Creator reads, for one player's league (a Ruthless character has its own item,
/// unique and modifier catalogs). Implemented by the Gateway entry point, which reads ItemCatalog, UniqueCatalog,
/// MutatedUniqueCatalog, ItemRolls and the stat descriptions; this assembly only filters, pages and checks rules.
/// </summary>
public interface IFoulbornCatalog
{
    IReadOnlyList<FbClassInfo> Classes { get; }

    /// <summary>Every craftable base (ItemCrafter.Craftable).</summary>
    IReadOnlyList<FbBaseInfo> Bases { get; }

    /// <summary>Every unique the server can create, one entry per variant.</summary>
    IReadOnlyList<FbUniqueInfo> Uniques { get; }

    /// <summary>A base with its own implicits (with ranges) and its rare affix limits, or null.</summary>
    (FbBaseInfo Base, IReadOnlyList<FbModInfo> Implicits, int MaxPrefixes, int MaxSuffixes)? BaseDetail(string baseId);

    /// <summary>A unique as the server creates it, or null with why.</summary>
    FbUniqueDetailResponse? UniqueDetail(string name);

    /// <summary>One pool's modifiers for the base (and unique), or null with why.</summary>
    IReadOnlyList<FbModInfo>? Pool(string pool, string baseId, string unique, int itemLevel, out string? error);

    /// <summary>What a spec is checked against, or null with why (unknown unique or base).</summary>
    RuleContext? Context(FbSpec spec, out string? error);

    /// <summary>Free mode: any modifier of the game data by its Mods.dat Id, worded with its own ranges, or null.</summary>
    FbModInfo? AnyMod(string id);

    /// <summary>A modifier's lines at these values (one per stat), as the item shows them.</summary>
    IReadOnlyList<string> Word(FbModInfo mod, IReadOnlyList<int> values);
}

/// <summary>What building an item did. <paramref name="NoRoom"/>: built, but the inventory had no room for it.</summary>
public sealed record FbBuildOutcome(bool Success, bool Delivered, string Message, FbItemPreview? Preview, bool NoRoom = false);

/// <summary>What the Foulborn Creator needs from the Gateway.</summary>
public interface IFoulbornHost
{
    /// <summary>The catalog of the player's league, or null with why (not in game, game data missing).</summary>
    IFoulbornCatalog? CatalogFor(string connectionId, out string? error);

    /// <summary>Builds the checked item with the game's own item code, words it, and with <paramref name="deliver"/> puts
    /// it in the player's main inventory as /item does.</summary>
    Task<FbBuildOutcome> BuildAsync(string connectionId, FoulbornPlan plan, bool deliver, CancellationToken cancellationToken);

    /// <summary>A gem (<see cref="FoulbornItemCode.Gem"/>) or a plain item (<see cref="FoulbornItemCode.Item"/>) into the
    /// main inventory.</summary>
    Task<FbBuildOutcome> SimpleAsync(string connectionId, FoulbornItemCode code, CancellationToken cancellationToken);

    /// <summary>The item on the player's cursor as an item code (free mode), with its inventory id, or null with why.</summary>
    FoulbornItemCode? Held(string connectionId, out uint itemId, out string? error);
}
