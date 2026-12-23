namespace DualMod.AllTheCommands.Shared;

// Foulborn Creator protocol. Every list is a paged server query: one bridge message carries at most 64 KB, and the game
// data (about 1,500 craftable bases, 1,000 uniques, thousands of modifiers) is far larger than that.

/// <summary>Constants of the Foulborn Creator protocol.</summary>
public static class FoulbornProtocol
{
    /// <summary>Most rows one list page carries (each row is a few hundred bytes at most).</summary>
    public const int MaxPageSize = 80;

    /// <summary>Most modifiers one item spec may name.</summary>
    public const int MaxSpecMods = 32;

    /// <summary>Most extra unique implicits an item may get (Exciting Items' limit).</summary>
    public const int MaxUniqueImplicits = 3;

    /// <summary>Most corruption implicits an item may have (a double-corrupted item has two).</summary>
    public const int MaxCorruptedImplicits = 2;

    /// <summary>Mods.dat GenerationType of the Searing Exarch and the Eater of Worlds implicits (ItemRolls).</summary>
    public const int ExarchGeneration = 28, EaterGeneration = 29;

    /// <summary>Mods.dat GenerationType of corruption implicits (ItemRolls.CorruptedImplicit).</summary>
    public const int CorruptedGeneration = 5;

    /// <summary>Highest quality the creator gives (ordinary quality currency stops at 20%).</summary>
    public const int MaxQuality = 20;

    /// <summary>How much stronger an empowered modifier may roll than the top of its range (Exciting Items: 10-100%).</summary>
    public const int MaxEmpowerPercent = 100;

    /// <summary>Most modifiers a free-mode spec may name.</summary>
    public const int MaxFreeSpecMods = 64;

    /// <summary>Most modifiers, and most families, a mods request may exclude (each modifier has a few families).</summary>
    public const int MaxExcluded = MaxFreeSpecMods * 4;

    /// <summary>Highest quality free mode gives (the item's quality is one byte).</summary>
    public const int MaxFreeQuality = 255;

    /// <summary>Most item codes one Import makes; the rest come back to wait for the next one.</summary>
    public const int MaxImportCodes = 64;

    /// <summary>Most typed or pasted modifier lines read at once (their answer must fit one bridge message).</summary>
    public const int MaxTextLines = 24;

    /// <summary>Longest item code the server parses.</summary>
    public const int MaxCodeLength = 16 * 1024;

    /// <summary>Longest copied item sent to the server: half of what one message holds, as line ends take two characters in
    /// it. The longest text Path of Building has (Pearl of Tsoatha, 79 KB) is 23 KB without its other variants' lines.</summary>
    public const int MaxItemTextLength = 32 * 1024;

    /// <summary>The widest value free mode lets a stat take, on the client and on the server: small enough that one stat,
    /// raised by the item's modifier effect (at most <see cref="MaxFreeEffectPercent"/>, so doubled) and summed over
    /// <see cref="MaxFreeSpecMods"/> modifiers on each of <see cref="FreeStackedItems"/> items, still fits the Gateway's int
    /// stat totals (ItemModStats sums them unchecked, so a wider value wraps to a negative stat).</summary>
    public const int FreeValueLimit = 500_000;

    /// <summary>Most a free-mode item's modifier-effect stats (explicit, prefix, suffix, unveiled "+% effect") may add up
    /// to, counted without sign: the Gateway multiplies the item's explicit values by (100 + their sum) / 100.</summary>
    public const int MaxFreeEffectPercent = 100;

    /// <summary>The stats the Gateway reads as the item's modifier effect (ItemModStats.Effect).</summary>
    public static bool IsEffectStat(string? stat) => stat is "local_explicit_mod_effect_+%" or "local_prefix_mod_effect_+%"
        or "local_suffix_mod_effect_+%" or "unveiled_mod_effect_+%";

    /// <summary>Stats free mode refuses because the Gateway multiplies other values or the quality by them, unchecked:
    /// Heist enchant/implicit magnitudes, doubled/tripled implicits, Harvest "per N% quality" stats and added quality.</summary>
    public static bool IsScalingStat(string? stat) => stat is not null
        && (stat is "local_item_quality_+" or "local_implicit_modifier_magnitudes_doubled" or "local_implicit_modifier_magnitudes_tripled"
            || stat.EndsWith("_stat_magnitude_+%", StringComparison.Ordinal)
            || (stat.StartsWith("heist_enchantment_", StringComparison.Ordinal) && stat.EndsWith("_mod_effect_+%", StringComparison.Ordinal))
            || (stat.Contains("_per_", StringComparison.Ordinal) && stat.EndsWith("%_quality", StringComparison.Ordinal)));

    /// <summary>The stats that raise the item's other values by a percentage: what <see cref="MaxFreeEffectPercent"/>
    /// limits. A Crucible modifier may have one of those <see cref="IsScalingStat"/> refuses, at its own value.</summary>
    public static bool IsMagnitudeStat(string? stat) => IsEffectStat(stat) || (IsScalingStat(stat) && stat!.EndsWith("_+%", StringComparison.Ordinal));

    /// <summary>A Harvest quality enchantment (the Horticrafting station's "Quality does not increase..., grants N per N%
    /// quality"). Its stat is one of those <see cref="IsScalingStat"/> refuses, but free mode takes it as an enchantment,
    /// one an item and at its own values.</summary>
    public static bool IsHarvestEnchant(FbModInfo mod) => mod.Id.StartsWith("HarvestAlternate", StringComparison.Ordinal)
        && mod.Stats.Any(s => IsScalingStat(s.Stat))
        && mod.Stats.All(s => !IsScalingStat(s.Stat) || s.Stat.EndsWith("%_quality", StringComparison.Ordinal));

    /// <summary>How many free-mode items <see cref="FreeValueLimit"/> allows to stack one stat: every equipment slot and
    /// flask, with room to spare.</summary>
    public const int FreeStackedItems = 32;
}

/// <summary>What kind of item the creator starts from.</summary>
public static class FoulbornMode
{
    /// <summary>An existing unique (UniqueCatalog), optionally turned Foulborn with its own MutatedUnique* modifiers.</summary>
    public const string Unique = "unique";

    /// <summary>A craftable base (ItemCrafter.Craftable) rolled as a normal, magic or rare item.</summary>
    public const string Base = "base";
}

/// <summary>What one modifier of an item spec is. The server checks each against the pool its role allows.</summary>
public static class FoulbornRole
{
    /// <summary>An implicit of the base type or of the unique itself (kept in its slot; values may change).</summary>
    public const string OwnImplicit = "own_implicit";

    /// <summary>One of the unique's own explicit modifiers (kept in its slot; values may change).</summary>
    public const string Original = "original";

    /// <summary>A MutatedUnique* (Foulborn) modifier of this unique, replacing the original explicit in <c>Slot</c>.</summary>
    public const string Mutated = "mutated";

    /// <summary>A unique item's modifier added as an extra implicit (Exciting Items' "unique implicit").</summary>
    public const string UniqueImplicit = "unique_implicit";

    /// <summary>A prefix or suffix from the base's own affix pool at the item level, or one an essence forces on the
    /// base's item class.</summary>
    public const string Affix = "affix";

    /// <summary>A corruption implicit (Vaal Orb) of the base: only on a corrupted item.</summary>
    public const string CorruptedImplicit = "corrupted_implicit";

    /// <summary>A Searing Exarch or Eater of Worlds implicit (Eldritch Ember or Ichor) of a normal, magic or rare helmet,
    /// body armour, pair of gloves or boots: at most one of each.</summary>
    public const string EldritchImplicit = "eldritch_implicit";

    /// <summary>Free mode: any modifier of the game data, as an implicit.</summary>
    public const string FreeImplicit = "free_implicit";

    /// <summary>Free mode: any modifier of the game data, as an explicit (prefix, suffix or anything else).</summary>
    public const string FreeExplicit = "free_explicit";

    /// <summary>Free mode: any modifier of the game data, as an enchantment (an anoint, a Labyrinth enchant...).</summary>
    public const string FreeEnchant = "free_enchant";

    /// <summary>Free mode: any modifier of the game data, as a scourge modifier (the Blacksmith's Anvil's Hellscape*
    /// upsides and downsides, which LocalExile cannot add otherwise).</summary>
    public const string FreeScourge = "free_scourge";

    /// <summary>A Crucible passive tree modifier of a weapon, shield or fishing rod (free mode: of any item), one in each of
    /// <see cref="CrucibleItems.Slots"/> slots (<c>Slot</c>: the tree's column). It goes in the item's scourge list.</summary>
    public const string Crucible = "crucible";

    /// <summary>The roles whose modifier goes in the item's implicit list.</summary>
    public static bool IsImplicit(string role) => role is OwnImplicit or UniqueImplicit or CorruptedImplicit or EldritchImplicit
        or FreeImplicit;

    /// <summary>The roles whose modifier goes in the item's explicit list.</summary>
    public static bool IsExplicit(string role) => !IsImplicit(role) && role is not (FreeEnchant or FreeScourge or Crucible);

    /// <summary>Whether <paramref name="role"/> is one of the roles above.</summary>
    public static bool IsKnown(string? role) => role is OwnImplicit or Original or Mutated or UniqueImplicit or Affix
        or CorruptedImplicit or EldritchImplicit or FreeImplicit or FreeExplicit or FreeEnchant or FreeScourge
        or Crucible;
}

/// <summary>Which pool an affix query lists.</summary>
public static class FoulbornPool
{
    /// <summary>The unique's MutatedUnique* (Foulborn) modifiers.</summary>
    public const string Mutated = "mutated";

    /// <summary>Unique modifiers that may go on the base as extra implicits.</summary>
    public const string UniqueImplicit = "unique_implicit";

    /// <summary>The base's prefixes and suffixes at the item level.</summary>
    public const string Affix = "affix";

    /// <summary>The prefixes and suffixes the essences force on the base's item class (Essences.dat), any item level;
    /// they join the item as affixes.</summary>
    public const string Essence = "essence";

    /// <summary>The base's corruption implicits at the item level.</summary>
    public const string Corrupted = "corrupted";

    /// <summary>The Searing Exarch and Eater of Worlds implicits the base can have, every tier.</summary>
    public const string Eldritch = "eldritch";

    /// <summary>Free mode: every modifier of the game data, added as an implicit.</summary>
    public const string AnyImplicit = "any_implicit";

    /// <summary>Free mode: every modifier of the game data, added as an explicit.</summary>
    public const string AnyExplicit = "any_explicit";

    /// <summary>Free mode: every modifier of the game data, added as an enchantment.</summary>
    public const string AnyEnchant = "any_enchant";

    /// <summary>Free mode: the scourge modifiers of the game data (Hellscape*: upsides, downsides), added as scourge.</summary>
    public const string AnyScourge = "any_scourge";

    /// <summary>The Crucible modifiers of one slot (<see cref="FbModsRequest.Slot"/>) the base can have at the item level,
    /// each at the best tier it allows.</summary>
    public const string Crucible = "crucible";

    /// <summary>Free mode: every Crucible modifier, every tier, for any slot.</summary>
    public const string AnyCrucible = "any_crucible";

    public static bool IsCrucible(string pool) => pool is Crucible or AnyCrucible;

    /// <summary>Not a pool: the modifier being edited, at other values (<see cref="FbModTextRequest.Edit"/>).</summary>
    public const string Edit = "edit";

    public static bool IsAny(string pool) => pool is AnyImplicit or AnyExplicit or AnyEnchant or AnyScourge;
}

/// <summary>One stat of a modifier and the range it rolls in (the unique's own range where it has one).</summary>
/// <param name="Stat">The Stats.dat Id.</param>
/// <param name="Scalable">A Volatile Vaal Orb may take the value past its range (Stats.IsScalable and not
/// Mods.IsUnscalable).</param>
public sealed record FbStatRange(string Stat, int Min, int Max, bool Scalable = true);

/// <summary>What makes a modifier a Crucible one (WeaponPassiveSkills).</summary>
/// <param name="Node">The node's Id, the same for each of its tiers.</param>
/// <param name="Columns">The tree columns it can be in, 0 to 4 (NodeSpawnLocation less 1).</param>
/// <param name="Doubtful">The server's code names not all of its stats, so it may not work (an estimate).</param>
public sealed record FbCrucible(string Node, IReadOnlyList<int> Columns, bool Doubtful = false);

/// <summary>One modifier as the browser and the editor show it.</summary>
/// <param name="Id">Mods.dat Id: what a spec and a preset store.</param>
/// <param name="Name">The affix name ("Virile"); often empty for unique modifiers.</param>
/// <param name="Generation">Mods.dat GenerationType: 1 prefix, 2 suffix, 3 unique / base implicit, ...</param>
/// <param name="Level">The item level the modifier needs.</param>
/// <param name="Tags">Mods.dat ImplicitTags (the category filter).</param>
/// <param name="Families">Mods.dat Families: two modifiers of one family cannot share an item.</param>
/// <param name="Lines">The modifier worded as the client words it, with each rolling value as (min-max).</param>
/// <param name="Source">Where it comes from: the unique it belongs to, "base", the pool name.</param>
/// <param name="Tier">Tier within its series on this base (1 best), 0 when it has none.</param>
/// <param name="Crucible">Set when it is a Crucible passive tree modifier.</param>
public sealed record FbModInfo(string Id, string Name, int Generation, int Level, IReadOnlyList<string> Tags,
    IReadOnlyList<int> Families, IReadOnlyList<FbStatRange> Stats, IReadOnlyList<string> Lines, string Source, int Tier,
    FbCrucible? Crucible = null);

/// <summary>An item class (ItemClasses Id and name) with how many bases, uniques and legacy versions of uniques it has.</summary>
public sealed record FbClassInfo(string Id, string Name, int Bases, int Uniques, int Legacy = 0);

/// <summary>One craftable base.</summary>
/// <param name="ArtPath">Its inventory art (ItemVisualIdentity DDSFile); null when the tables give none.</param>
public sealed record FbBaseInfo(string Id, string Name, string ClassId, string ClassName, int DropLevel, int Width, int Height,
    bool Quality, IReadOnlyList<string> ImplicitLines, string? ArtPath = null);

/// <summary>One unique (one entry per variant: "Name (Variant)").</summary>
/// <param name="Mutations">How many MutatedUnique* (Foulborn) modifiers it has; 0 means no Foulborn version exists.</param>
/// <param name="Legacy">An older version of the unique (Path of Building's legacy variants), not the one the game drops.</param>
/// <param name="ArtPath">Its inventory art (its own, else its base's); null when the tables give none.</param>
/// <param name="Width">Its inventory cells, for drawing the art in shape.</param>
public sealed record FbUniqueInfo(string Name, string BaseId, string BaseName, string ClassId, string ClassName, int Mutations,
    bool Legacy = false, string? ArtPath = null, int Width = 1, int Height = 1);

/// <summary>C→S: the item classes.</summary>
public sealed record FbClassesRequest(int RequestId);

/// <summary>S→C: the item classes, or why the creator cannot work.</summary>
public sealed record FbClassesResponse(int RequestId, bool Available, string? Error, IReadOnlyList<FbClassInfo> Classes);

/// <summary>C→S: a page of bases whose name contains <paramref name="Query"/>, of <paramref name="ClassId"/> (empty: all).</summary>
public sealed record FbBasesRequest(int RequestId, string Query, string ClassId, int Offset, int Limit);

public sealed record FbBasesResponse(int RequestId, IReadOnlyList<FbBaseInfo> Bases, int Total, int Offset);

/// <summary>C→S: a page of uniques; <paramref name="FoulbornOnly"/> keeps those with a Foulborn version.</summary>
/// <param name="Legacy">List the uniques' legacy versions instead of the current ones.</param>
public sealed record FbUniquesRequest(int RequestId, string Query, string ClassId, bool FoulbornOnly, int Offset, int Limit,
    bool Legacy = false);

public sealed record FbUniquesResponse(int RequestId, IReadOnlyList<FbUniqueInfo> Uniques, int Total, int Offset);

/// <summary>C→S: one base's details.</summary>
/// <param name="Crucible">The Crucible modifiers of the item before: the answer names those this one can have too.</param>
public sealed record FbBaseDetailRequest(int RequestId, string BaseId, int ItemLevel, IReadOnlyList<string>? Crucible = null);

/// <summary>S→C: the base, its own implicits (with their ranges) and its affix limits.</summary>
/// <param name="Implicits">The implicits a new item of the base gets, in slot order.</param>
/// <param name="MaxPrefixes">The rare limit per side for this base (3/3, jewels 2/2).</param>
public sealed record FbBaseDetailResponse(int RequestId, FbBaseInfo? Base, IReadOnlyList<FbModInfo> Implicits,
    int MaxPrefixes, int MaxSuffixes, string? Error, IReadOnlyList<string>? CrucibleFits = null);

/// <summary>C→S: one unique's details.</summary>
/// <param name="Crucible">As <see cref="FbBaseDetailRequest"/>'s.</param>
public sealed record FbUniqueDetailRequest(int RequestId, string Name, IReadOnlyList<string>? Crucible = null);

/// <summary>S→C: a unique as the server creates it: its base, implicits and explicits in slot order (each with the
/// unique's own roll ranges), and its MutatedUnique* (Foulborn) modifiers. <paramref name="MutationSlots"/>, aligned with
/// Mutations, are the explicit slots each Foulborn modifier may replace (the original it belongs to).</summary>
public sealed record FbUniqueDetailResponse(int RequestId, FbUniqueInfo? Unique, FbBaseInfo? Base, int ItemLevel,
    IReadOnlyList<FbModInfo> Implicits, IReadOnlyList<FbModInfo> Explicits, IReadOnlyList<FbModInfo> Mutations, string? Error,
    IReadOnlyList<IReadOnlyList<int>>? MutationSlots = null, IReadOnlyList<string>? CrucibleFits = null);

/// <summary>C→S: a page of one pool's modifiers that may go on the base.</summary>
/// <param name="Pool">A <see cref="FoulbornPool"/> value.</param>
/// <param name="Unique">The unique (for the mutated pool), or empty.</param>
/// <param name="Side">"prefix", "suffix" or empty for both (the affix pool).</param>
/// <param name="Tag">A modifier tag (category), or empty.</param>
/// <param name="ExcludeIds">Modifiers already on the item: not listed again.</param>
/// <param name="ExcludeFamilies">Families of the item's modifiers: a modifier of one of them cannot join the item, so it
/// is not listed.</param>
/// <param name="Slot">The Crucible slot (0 to 4) the list is for.</param>
public sealed record FbModsRequest(int RequestId, string Pool, string BaseId, string Unique, int ItemLevel, string Query,
    string Side, string Tag, int Offset, int Limit, IReadOnlyList<string> ExcludeIds, IReadOnlyList<int> ExcludeFamilies,
    int Slot = -1);

/// <summary>S→C: the page, the total that matched, and every tag of the whole pool (for the category filter).</summary>
public sealed record FbModsResponse(int RequestId, string Pool, IReadOnlyList<FbModInfo> Mods, int Total, int Offset,
    IReadOnlyList<string> Tags, string? Error);

/// <summary>One modifier of an item spec.</summary>
/// <param name="Role">A <see cref="FoulbornRole"/> value.</param>
/// <param name="Values">One value per stat, in the modifier's stat order.</param>
/// <param name="Slot">For own implicits, originals and mutations: the slot it fills (index in the unique's or base's list).
/// For a Crucible modifier: its slot, 0 to 4.</param>
/// <param name="Fractured">An affix that is fractured.</param>
/// <param name="Empowered">The one modifier allowed past the top of its range (up to <see cref="FoulbornProtocol.MaxEmpowerPercent"/>%).</param>
public sealed record FbModChoice(string Id, string Role, IReadOnlyList<int> Values, int Slot = -1, bool Fractured = false,
    bool Empowered = false);

/// <summary>The item the player composed. Presets store this record as it is.</summary>
/// <param name="Mode">A <see cref="FoulbornMode"/> value.</param>
/// <param name="Unique">The unique's name (unique mode).</param>
/// <param name="BaseId">The BaseItemTypes Id (base mode; ignored for a unique, whose base is its own).</param>
/// <param name="Rarity">normal, magic or rare (base mode).</param>
/// <param name="Volatile">A unique corrupted by a Volatile Vaal Orb: each of its own (and Foulborn) modifiers may be
/// 0.78 to 1.22 times its roll (<see cref="FoulbornBounds"/>). Implies <paramref name="Corrupted"/>.</param>
/// <param name="Free">Free mode: the server checks only that the item and every modifier exist and that each modifier
/// gets one value per stat; no limits on how many, which ones, their values, families or rarity.</param>
/// <param name="Vestigial">Free mode: the item is Vestigial (Mods flag bit 10; currency cannot change it).</param>
/// <param name="Foulborn">Free mode: the item is Foulborn even without a mutated modifier (null: only when it has one).</param>
/// <param name="States">Free mode: mirrored, split, synthesised and the influences (shaper, elder, crusader, redeemer,
/// hunter, warlord), as /item_state names them.</param>
/// <param name="Sockets">Free mode: the sockets as /sockets takes them (R G B W A D, linked within a word: "RRGB BB");
/// null or empty keeps the base's own.</param>
public sealed record FbSpec(string Mode, string Unique, string BaseId, string Rarity, int ItemLevel, int Quality,
    bool Corrupted, IReadOnlyList<FbModChoice> Mods, bool Volatile = false, bool Free = false, bool Vestigial = false,
    bool? Foulborn = null, IReadOnlyList<string>? States = null, string? Sockets = null, uint? ReplaceHeldId = null);

/// <summary>The item states free mode can set (FbSpec.States).</summary>
public static class FoulbornStates
{
    public static readonly string[] All = ["mirrored", "split", "synthesised", "shaper", "elder", "crusader", "redeemer", "hunter", "warlord"];
}

/// <summary>C→S: makes every item code (free mode) and puts the items in the main inventory, one after another.</summary>
public sealed record FbImportRequest(int RequestId, IReadOnlyList<string> Codes);

/// <summary>S→C: how many of the codes became items, and what went wrong with the others. <paramref name="Remaining"/>:
/// the codes not made because the inventory ran out of room (from the first that did not fit, in order), to send again
/// once there is room. <paramref name="Busy"/>: nothing was made because another item was still being made (a preview
/// or a Generate), not for want of room: the codes come back as Remaining to send again.</summary>
public sealed record FbImportResponse(int RequestId, int Made, int Total, IReadOnlyList<string> Problems,
    IReadOnlyList<string>? Remaining = null, bool Busy = false);

/// <summary>C→S: the item on the cursor, as an item code (to edit it).</summary>
public sealed record FbHeldItemRequest(int RequestId);

/// <summary>S→C: the held item's code and inventory id, or why there is none.</summary>
public sealed record FbHeldItemResponse(int RequestId, string? Code, uint ItemId, string? Error);

/// <summary>C→S: any modifiers of the game data by Mods.dat Id (free mode; pasting an item code).</summary>
public sealed record FbModLookupRequest(int RequestId, IReadOnlyList<string> Ids);

/// <summary>S→C: the modifiers found, in the order asked, and the ids that are not modifiers of the game data.</summary>
public sealed record FbModLookupResponse(int RequestId, IReadOnlyList<FbModInfo> Mods, IReadOnlyList<string> Missing, string? Error);

/// <summary>C→S: modifiers as the item words them ("+90 to maximum Life"), typed or pasted, for this item.</summary>
/// <param name="Lines">As <see cref="ModTextLines"/> gives them.</param>
/// <param name="Free">Free mode: any modifier at any value.</param>
/// <param name="Edit">The item's modifier the one line is a new text of: when it can read so at other values, that is the
/// first candidate (pool <see cref="FoulbornPool.Edit"/>; its values are not checked).</param>
public sealed record FbModTextRequest(int RequestId, IReadOnlyList<string> Lines, string BaseId, string Unique, int ItemLevel, bool Free,
    FbModChoice? Edit = null);

/// <summary>S→C: what the lines are, in order.</summary>
public sealed record FbModTextResponse(int RequestId, IReadOnlyList<FbTextMod> Mods, string? Error);

/// <summary>C→S: an item as the game or Path of Building copies it (<see cref="CopiedItem"/>), to make an item code of.</summary>
public sealed record FbItemTextRequest(int RequestId, string Text);

/// <summary>S→C: the copied item's code, or why there is none. <paramref name="Problems"/>: its modifiers the code lacks.</summary>
public sealed record FbItemTextResponse(int RequestId, string? Code, IReadOnlyList<FbTextMod> Problems, string? Error);

/// <summary>One typed modifier (several lines, when they are one modifier).</summary>
/// <param name="Candidates">The modifiers it can be, best first; empty when it cannot be added.</param>
/// <param name="Problem">Why it cannot be added.</param>
/// <param name="Suggestions">Wordings that may have been meant.</param>
public sealed record FbTextMod(string Line, IReadOnlyList<FbTextCandidate> Candidates, string? Problem, IReadOnlyList<string> Suggestions);

/// <summary>A modifier a typed line can be: the pool it is added from and its values.</summary>
public sealed record FbTextCandidate(string Pool, FbModInfo Mod, IReadOnlyList<int> Values);

/// <summary>C→S: builds the item: <paramref name="Deliver"/> false only words it (the preview), true also puts it in the
/// main inventory.</summary>
public sealed record FbBuildRequest(int RequestId, FbSpec Spec, bool Deliver);

/// <summary>One tooltip line of a built item.</summary>
/// <param name="Kind">implicit, unique_implicit, corrupted_implicit, eldritch_implicit, explicit, mutated, fractured,
/// empowered, enchant, crafted, scourge, crucible.</param>
/// <param name="Mod">The modifier of the spec (index in <see cref="FbSpec.Mods"/>) the line is of, or -1 for none.</param>
public sealed record FbPreviewLine(string Text, string Kind, int Mod = -1);

/// <summary>The item exactly as the server built it. <paramref name="Kept"/>: editing the held item, what it keeps that an
/// item code does not carry (its rare name, scourge and hidden modifiers, catalyst quality, socketed gems...).</summary>
public sealed record FbItemPreview(string Name, string BaseName, string Rarity, int ItemLevel, int Quality, bool Foulborn,
    bool Corrupted, int Fractured, IReadOnlyList<FbPreviewLine> Implicits, IReadOnlyList<FbPreviewLine> Explicits,
    bool Vestigial = false, IReadOnlyList<string>? States = null, string? Sockets = null, IReadOnlyList<string>? Kept = null);

/// <summary>S→C: the built item (the preview), or the reasons it cannot be built.</summary>
/// <param name="Delivered">The item went into the inventory.</param>
public sealed record FbBuildResponse(int RequestId, bool Success, bool Delivered, string Message, IReadOnlyList<string> Errors,
    FbItemPreview? Preview);
