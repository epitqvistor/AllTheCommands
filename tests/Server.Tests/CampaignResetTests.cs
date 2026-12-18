using DualMod.AllTheCommands.Server;
using Xunit;

namespace AllTheCommands.Server.Tests;

public sealed class CampaignResetTests
{
    [Theory]
    [InlineData("3", 1, 3)]
    [InlineData("10", 1, 10)]
    [InlineData("0", 0, 0)]
    [InlineData("0", 1, null)]
    [InlineData("11", 1, null)]
    [InlineData("", 1, null)]
    [InlineData("three", 1, null)]
    [InlineData("3 4", 1, null)]
    [InlineData("-1", 0, null)]
    public void The_act_is_one_whole_number_in_range(string args, int min, int? act) =>
        Assert.Equal(act, CampaignReset.ParseAct(args.Split(' ', StringSplitOptions.RemoveEmptyEntries), min));

    [Theory]
    [InlineData("a1q1-KilledHillock", 1)]
    [InlineData("a10q1-KilledKitava", 10)]
    [InlineData("a2b-KilledStrBandit", 2)]
    [InlineData("a4-BeastShake1", 4)]
    [InlineData("a5ApproachLilly", 5)]
    [InlineData("VisitedSomething", null)]
    [InlineData("LabyrinthAccess", null)]
    [InlineData("a", null)]
    [InlineData("a1", null)]
    [InlineData("abc1-Thing", null)]
    public void Campaign_quest_flags_carry_their_act(string flag, int? act) =>
        Assert.Equal(act, CampaignReset.QuestFlagAct(flag));

    [Theory]
    [InlineData("1_1_town", true)]
    [InlineData("1_3_8_1", true)]
    [InlineData("2_11_town", true)]
    [InlineData("Labyrinth_Airlock", false)]
    [InlineData("MapWorldsBeach", false)]
    [InlineData("HideoutLuxurious", false)]
    [InlineData("3_1_x", false)]
    public void Campaign_areas_are_the_two_parts(string id, bool campaign) =>
        Assert.Equal(campaign, CampaignReset.IsCampaignArea(id));

    [Theory]
    [InlineData(3, 3, true)]
    [InlineData(4, 3, false)]
    [InlineData(1, 0, false)]
    [InlineData(10, 10, true)]
    [InlineData(11, 10, true)]
    [InlineData(11, 9, false)]
    public void An_act_keeps_itself_and_the_earlier_ones(int areaAct, int act, bool kept) =>
        Assert.Equal(kept, CampaignReset.Keeps(areaAct, act));
}
