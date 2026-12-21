using DualMod.AllTheCommands.Client.Ui;
using Xunit;
using static DualMod.AllTheCommands.Client.Ui.WindowArt;

namespace AllTheCommands.Client.Tests;

public sealed class WindowArtTests
{
    private static readonly string[] Images = ["Art/Mods/atc/Window", "Art/Mods/atc/Button"];
    private const string Stock = "\"Art/Stock/Icon\" \"Art/Stock.dds\" 0 0 9 9\r\n";
    private const string Window = "\"Art/Mods/atc/Window\" \"Art/atc.dds\" 0 0 9 9\r\n";
    private const string Button = "\"art/mods/atc/button\" \"Art/atc.dds\" 9 9 20 20\r\n"; // names ignore case, as in the game

    private static readonly DateTime Start = new(2026, 12, 17, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Before = Start.AddMinutes(-1), After = Start.AddSeconds(5), NextStart = Start.AddHours(1);

    [Theory]
    [InlineData(Stock + Window + Button, 0)]
    [InlineData(Stock, 2)]          // the mods' game data was not built
    [InlineData(Stock + Window, 1)] // it was built for an older version of the mod
    [InlineData(Stock + Window + "\"Art/Mods/atc/ButtonHover\" \"Art/atc.dds\" 0 0 1 1\r\n", 1)] // a longer name is another image
    [InlineData(null, 0)]           // cannot tell
    [InlineData("", 0)]
    public void Counts_the_images_the_game_does_not_know(string? list, int missing) =>
        Assert.Equal(missing, CountMissing(Images, list));

    [Theory]
    [InlineData("""{ "nativeClient": { "spritePatches": [ { "name": "A" }, { "name": "B" } ] } }""", 2)]
    [InlineData("{}", 0)]
    [InlineData("not json", 0)]
    public void Reads_the_names_from_the_manifest(string manifest, int count) => Assert.Equal(count, Names(manifest).Count);

    [Fact]
    public void Missing_images_keep_the_window_shut() =>
        Assert.Equal(State.Missing, Decide(Images, 2, null, Start, null).State);

    [Fact]
    public void Data_built_before_the_game_started_is_ready() =>
        Assert.Equal(State.Ready, Decide(Images, 0, Before, Start, null).State);

    [Fact]
    public void Data_built_by_the_starting_game_takes_one_restart()
    {
        var (state, note) = Decide(Images, 0, After, Start, null);
        Assert.Equal(State.RestartNeeded, state);
        (state, note) = Decide(Images, 0, After, Start, note); // the mod loaded again in the same run
        Assert.Equal(State.RestartNeeded, state);
        Assert.Equal(State.Ready, Decide(Images, 0, After, NextStart, note).State);
    }

    [Fact]
    public void Data_rebuilt_at_every_start_does_not_keep_the_window_shut()
    {
        string note = Decide(Images, 0, Before, Start, null).Note;
        for (int i = 1; i < 4; i++)
        {
            (State state, note) = Decide(Images, 0, Start.AddHours(i).AddSeconds(5), Start.AddHours(i), note);
            Assert.Equal(State.Ready, state);
        }
    }

    [Fact]
    public void After_a_run_without_the_data_or_with_other_images_the_restart_is_needed()
    {
        string missing = Decide(Images, 2, null, Start, Decide(Images, 0, Before, Start, null).Note).Note;
        Assert.Equal(State.RestartNeeded, Decide(Images, 0, NextStart.AddSeconds(5), NextStart, missing).State);
        string older = Decide([Images[0]], 0, Before, Start, null).Note;
        Assert.Equal(State.RestartNeeded, Decide(Images, 0, NextStart.AddSeconds(5), NextStart, older).State);
    }
}
