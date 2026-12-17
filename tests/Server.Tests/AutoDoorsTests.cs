using DualMod.AllTheCommands.Server;
using Xunit;

namespace AllTheCommands.Server.Tests;

public sealed class AutoDoorsTests
{
    [Theory]
    [InlineData(false, "", true)]
    [InlineData(true, "", false)]
    [InlineData(true, "on", true)]
    [InlineData(false, "ON", true)]
    [InlineData(true, "off", false)]
    [InlineData(false, "off", false)]
    [InlineData(false, "maybe", null)]
    [InlineData(false, "on off", null)]
    public void No_argument_toggles_and_on_or_off_sets(bool current, string args, bool? wanted) =>
        Assert.Equal(wanted, AutoDoors.Wanted(current, args.Split(' ', StringSplitOptions.RemoveEmptyEntries)));

    [Fact]
    public void A_door_is_in_reach_up_to_thirty_cells_away()
    {
        Assert.True(AutoDoors.InReach((100, 100), (130, 100)));
        Assert.True(AutoDoors.InReach((100, 100), (79, 79)));
        Assert.False(AutoDoors.InReach((100, 100), (131, 100)));
        Assert.False(AutoDoors.InReach((100, 100), (122, 122)));
    }
}
