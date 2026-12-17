using System.Text.RegularExpressions;
using DualMod.AllTheCommands.Shared;

namespace DualMod.AllTheCommands.Client.Foulborn;

/// <summary>An item the server refuses, worded from the window's own state: there is no built item to show.</summary>
public static class RefusedItem
{
    /// <summary>The modifiers as the item lists them: implicits, explicits, then the Crucible ones by slot; empty parts
    /// are left out. Each line has its modifier's index.</summary>
    public static IReadOnlyList<IReadOnlyList<FbPreviewLine>> Parts(IReadOnlyList<DraftMod> mods)
    {
        var all = mods.Select((mod, index) => (Mod: mod, Line: new FbPreviewLine(ModText.Of(mod), Kind(mod), index))).ToList();
        IReadOnlyList<FbPreviewLine>[] parts =
        [
            [.. all.Where(m => m.Mod.IsImplicit || m.Mod.IsEnchant).OrderBy(m => !m.Mod.IsEnchant).Select(m => m.Line)],
            [.. all.Where(m => !m.Mod.IsImplicit && !m.Mod.IsEnchant && !m.Mod.IsCrucible).Select(m => m.Line)],
            [.. all.Where(m => m.Mod.IsCrucible).OrderBy(m => m.Mod.Slot).Select(m => m.Line)],
        ];
        return [.. parts.Where(p => p.Count > 0)];
    }

    private static string Kind(DraftMod mod) => mod switch
    {
        { IsCrucible: true } => "crucible",
        { IsScourge: true } => "scourge",
        { IsEnchant: true } => "enchant",
        { Fractured: true } => "fractured",
        { Empowered: true } => "empowered",
        { Role: FoulbornRole.Mutated } => "mutated",
        { Role: FoulbornRole.UniqueImplicit } => "unique_implicit",
        { Role: FoulbornRole.CorruptedImplicit } => "corrupted_implicit",
        { Role: FoulbornRole.EldritchImplicit } => "eldritch_implicit",
        { IsImplicit: true } => "implicit",
        _ => "explicit",
    };

    /// <summary>A reason of the server with the modifiers it names by id worded instead.</summary>
    public static string Worded(string reason, IReadOnlyList<DraftMod> mods)
    {
        foreach (DraftMod mod in mods.Where(m => m.Info.Id.Length > 0 && m.Info.Lines.Count > 0).DistinctBy(m => m.Info.Id))
            reason = Regex.Replace(reason, $@"(?<!\w){Regex.Escape(mod.Info.Id)}(?!\w)", _ => $"\"{ModText.Of(mod)}\"");
        return reason;
    }
}
