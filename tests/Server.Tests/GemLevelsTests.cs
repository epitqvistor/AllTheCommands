using DualMod.AllTheCommands.Server;
using Xunit;

namespace AllTheCommands.Server.Tests;

public sealed class GemLevelsTests
{
    /// <summary>GemType.Level as LocalExile writes it.</summary>
    private static int Level(IReadOnlyList<int> thresholds, int experience) =>
        experience == -1 ? thresholds.Count + 1 : thresholds.Count(t => t <= experience);

    private static int[] Game(int cap) => [.. Enumerable.Range(0, cap).Select(i => i * 1000)];

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(20)]
    [InlineData(38)]
    [InlineData(39)]
    [InlineData(40)]
    public void Every_level_reads_back(int cap)
    {
        var thresholds = new GemLevels.Thresholds(Game(cap));
        for (int level = 1; level <= GemLevels.Highest(cap, 40); level++)
            Assert.Equal(level, Level(thresholds, GemLevels.ExperienceOf(level, cap) ?? thresholds[level - 1]));
    }

    [Theory]
    [InlineData(20, 40, 40)]
    [InlineData(20, 60, 40)]
    [InlineData(3, 10, 10)]
    [InlineData(20, 1, 21)]
    [InlineData(40, 40, 41)]
    public void The_highest_level_is_the_last_with_data(int cap, int data, int highest) =>
        Assert.Equal(highest, GemLevels.Highest(cap, data));

    [Fact]
    public void The_cap_and_the_games_own_gems_stay()
    {
        int[] game = Game(20);
        var thresholds = new GemLevels.Thresholds(game);
        Assert.Equal(20, thresholds.Count);
        Assert.Equal(game[19], thresholds[^1]);
        // The highest threshold in the game's data.
        foreach (int experience in (int[])[0, 999, 1000, 19000, 2_086_927_923])
            Assert.Equal(Level(game, experience), Level(thresholds, experience));
        Assert.Equal(-1, GemLevels.ExperienceOf(21, 20));
        // Without the mod, a gem above level 21 is one at its cap.
        Assert.Equal(20, Level(game, GemLevels.ExperienceOf(40, 20)!.Value));
    }

    [Theory]
    [InlineData("Fireball", "Fireball", 1, 0)]
    [InlineData("Fireball 40 100", "Fireball", 40, 100)]
    [InlineData("Ice Nova of Frostbolts 21", "Ice Nova of Frostbolts", 21, 0)]
    public void Reads_the_command(string line, string name, int level, int quality)
    {
        Assert.Equal((name, level, quality), GemLevels.Parse(line.Split(' '), out string? error));
        Assert.Null(error);
    }

    [Theory]
    [InlineData("Fireball 20 101")]
    [InlineData("Fireball 20 -1")]
    [InlineData("")]
    public void Refuses_what_it_cannot_give(string line)
    {
        Assert.Null(GemLevels.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries), out string? error));
        Assert.NotNull(error);
    }
}
