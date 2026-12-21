using System.Globalization;
using System.Text.RegularExpressions;

namespace DualMod.AllTheCommands.Server;

/// <summary>The rules of /waypoints_reset and /quests_reset that need no Gateway (CampaignResetGatewayCommand.cs runs them).</summary>
public static partial class CampaignReset
{
    /// <summary>The campaign's last act; the epilogue (WorldAreas Act 11) goes with it.</summary>
    public const int LastAct = 10;

    /// <summary>The act the command's one argument names, from <paramref name="min"/> to <see cref="LastAct"/>; else null.</summary>
    public static int? ParseAct(IReadOnlyList<string> args, int min) =>
        args.Count == 1 && int.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out int act)
            && act >= min && act <= LastAct ? act : null;

    /// <summary>The act of a campaign quest flag (QuestFlags Id <c>a&lt;act&gt;</c> then a letter or a dash:
    /// a1q1-KilledHillock, a2b-KilledStrBandit, a4-BeastShake1, a5ApproachLilly); null for any other flag.</summary>
    public static int? QuestFlagAct(string flag) =>
        QuestFlag().Match(flag) is { Success: true } m ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;

    /// <summary>A campaign area: WorldAreas Id of part one or two (1_1_town, 2_6_3); hideouts, maps and the
    /// Labyrinth are not.</summary>
    public static bool IsCampaignArea(string areaId) => CampaignArea().IsMatch(areaId);

    /// <summary>Whether a reset to <paramref name="act"/> keeps what belongs to <paramref name="areaAct"/>.</summary>
    public static bool Keeps(int areaAct, int act) => areaAct <= act || act >= LastAct;

    [GeneratedRegex(@"^a([1-9][0-9]?)(?=[A-Za-z-])")]
    private static partial Regex QuestFlag();

    [GeneratedRegex(@"^[12]_[0-9]+_")]
    private static partial Regex CampaignArea();
}
