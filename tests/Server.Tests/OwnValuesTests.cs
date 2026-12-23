using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Server.Tests;

public sealed class OwnValuesTests
{
    [Fact]
    public void Only_Split_Personality_takes_typed_values()
    {
        Assert.True(OwnValues.Allowed("split personality"));
        Assert.False(OwnValues.Allowed("Watcher's Eye"));
        Assert.False(OwnValues.Allowed(""));
    }

    [Fact]
    public void The_path_effect_has_a_lower_limit_than_the_stats_it_multiplies()
    {
        Assert.Equal((0, 1_000), OwnValues.Range(OwnValues.PathEffectStat));
        Assert.Equal((0, 10_000), OwnValues.Range("base_maximum_life"));
    }

    [Fact]
    public void The_highest_values_fit_the_servers_int_totals()
    {
        // Two such jewels (the most a character can socket), each with the stat, at the end of a very long path.
        long total = 2L * OwnValues.MaxStat * (100 + 200L * OwnValues.MaxPathEffect) / 100;
        Assert.InRange(total, 1, int.MaxValue);
    }
}
