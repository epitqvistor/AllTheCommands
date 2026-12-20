using DualMod.AllTheCommands.Server.Foulborn;
using Xunit;

namespace AllTheCommands.Server.Tests;

public sealed class AbyssSocketGrantTests
{
    [Theory]
    [InlineData("A A", 0, 2)]
    [InlineData("rg a a", 0, 2)]
    [InlineData("A A", 1, 1)]
    [InlineData("A", 2, 0)]
    [InlineData("RGB", 0, 0)]
    [InlineData("", 0, 0)]
    [InlineData(null, 0, 0)]
    public void Missing_counts_the_abyssal_sockets_the_mods_do_not_grant(string? layout, int granted, int missing) =>
        Assert.Equal(missing, AbyssSocketGrant.Missing(layout, granted));
}
