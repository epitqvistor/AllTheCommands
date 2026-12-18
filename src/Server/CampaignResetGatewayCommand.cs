#nullable enable
// /waypoints_reset and /quests_reset: take a character's campaign back to an act. Compiled by LocalExile's ModHost
// against the live Gateway, like AllTheCommandsLocalExileEntry.cs; the rules are CampaignReset.cs.
//
// /waypoints all (gm-commands) activates every waypoint and visits every pinned area; the server derives quest flags
// from both (Game.ClientHasQuestFlag, QuestFlagPresentation), so the whole campaign looks done. /waypoints reset keeps
// the towns of every act. /waypoints_reset keeps only the waypoints, and the visited campaign areas, of the acts up to
// the one given (WorldAreas Act); other visited areas (hideouts, maps) stay.
// /quests_reset clears the character's saved campaign quest flags of the later acts through Game.SetQuestFlags, which
// saves them and sends the flags and stats. Quest passive points come from those flags; the server drops passives beyond
// the budget when the character next loads (Game.TrimPassives in LoadProgress).

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DualMod.AllTheCommands.Server;
using DualMod.AllTheCommands.Shared;
using GameServer.Core;
using GameServer.Modding;

public static class CampaignResetGatewayCommand
{
    public const string WaypointsUsage = "/waypoints_reset <1-10> (dev: keep only the waypoints and visited campaign areas of the acts up to this one, saved)";
    public const string QuestsUsage = "/quests_reset <0-10> (dev: clear the character's campaign quest flags of the acts after this one, 0 all of them, saved)";

    public static IDisposable Register(string owner, ServerAccess access) => new Both(
        GameEvents.Command(owner, AllTheCommandsProtocol.WaypointsResetCommand, WaypointsUsage, (player, args) =>
            access.Refusal(() => Program.Commands(player).Usages.Select(c => c.Name), Handler.WaypointsReset) is { } refusal
                ? player.Commands!.Reply(refusal)
                : ResetWaypointsAsync(player, args)),
        GameEvents.Command(owner, AllTheCommandsProtocol.QuestsResetCommand, QuestsUsage, (player, args) =>
            access.Refusal(() => Program.Commands(player).Usages.Select(c => c.Name), Handler.QuestsReset) is { } refusal
                ? player.Commands!.Reply(refusal)
                : ResetQuestsAsync(player, args)));

    private static async Task ResetWaypointsAsync(Player player, IReadOnlyList<string> args)
    {
        if (CampaignReset.ParseAct(args, 1) is not int act) { await player.Commands!.Reply("Usage: " + WaypointsUsage); return; }
        if (AreaActs() is not { } acts) { await player.Commands!.Reply("No WorldAreas table: nothing was changed."); return; }
        bool Keep(string area) => !acts.TryGetValue(area, out int areaAct) || CampaignReset.Keeps(areaAct, act);

        string[] waypoints, visited;
        int waypointsCut, visitedCut;
        lock (player.Character.Waypoints)
        {
            waypointsCut = player.Character.Waypoints.RemoveWhere(w => !Keep(w));
            visitedCut = player.Character.Visited.RemoveWhere(v => CampaignReset.IsCampaignArea(v) && !Keep(v));
            waypoints = [.. player.Character.Waypoints];
            visited = [.. player.Character.Visited];
        }
        string name = Program.CharacterName(player);
        CharacterSaves.SetWaypoints(name, waypoints);
        CharacterSaves.SetVisited(name, visited);
        await Game.SendWaypointList(player, $"/waypoints_reset {act}");
        await player.Commands!.Reply($"Waypoints reset to act {act}: {waypointsCut} waypoint(s) and {visitedCut} visited area(s) of later acts removed, {waypoints.Length} waypoint(s) kept. Change area to refresh everything.");
    }

    private static async Task ResetQuestsAsync(Player player, IReadOnlyList<string> args)
    {
        if (CampaignReset.ParseAct(args, 0) is not int act) { await player.Commands!.Reply("Usage: " + QuestsUsage); return; }
        List<string> clear = [.. player.Character.QuestFlagsSnapshot()
            .Where(f => CampaignReset.QuestFlagAct(f) is int flagAct && !CampaignReset.Keeps(flagAct, act))];
        int pointsBefore = Game.QuestPassivePoints(player);
        if (clear.Count > 0) await Game.SetQuestFlags(player, clear, on: false);
        int pointsAfter = Game.QuestPassivePoints(player);
        string after = act == 0 ? "every act" : $"the acts after act {act}";
        string points = pointsAfter < pointsBefore
            ? $" Quest passive points {pointsBefore} → {pointsAfter}: passives beyond the new budget are taken back when the character next loads."
            : "";
        await player.Commands!.Reply($"Quests reset: {clear.Count} campaign quest flag(s) of {after} cleared.{points} Change area to refresh everything.");
    }

    // WorldAreas Id → Act, read once.
    private static Dictionary<string, int>? _areaActs;
    private static Dictionary<string, int>? AreaActs()
    {
        if (_areaActs is not null) return _areaActs;
        if (!ClientTables.Has("WorldAreas")) return null;
        var acts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var row in ClientTables.Table("WorldAreas"))
            if (row.TextOrNull("Id") is { Length: > 0 } id && row.IntOrNull("Act") is int a) acts.TryAdd(id, a);
        return _areaActs = acts;
    }

    private sealed class Both(IDisposable first, IDisposable second) : IDisposable
    {
        public void Dispose() { first.Dispose(); second.Dispose(); }
    }
}
