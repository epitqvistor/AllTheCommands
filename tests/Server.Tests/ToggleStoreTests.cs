using DualMod.AllTheCommands.Server;
using Xunit;

namespace AllTheCommands.Server.Tests;

public sealed class ToggleStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "atc-toggles-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> _log = [];
    private string File_ => Path.Combine(_folder, "all-the-commands", "toggles.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void Starts_empty_without_a_file_and_writes_nothing()
    {
        var store = new ToggleStore(File_, _log.Add);
        Assert.True(store.IsEmpty(ToggleStore.AutoDoors));
        Assert.False(store.Contains(ToggleStore.AutoDoors, "Ann"));
        Assert.False(File.Exists(File_));
        Assert.Empty(_log);
    }

    [Fact]
    public void A_choice_outlives_the_store()
    {
        new ToggleStore(File_, _log.Add).Set(ToggleStore.AutoDoors, "Ann", on: true);
        var again = new ToggleStore(File_, _log.Add);
        Assert.True(again.Contains(ToggleStore.AutoDoors, "ann"));
        Assert.False(again.Contains(ToggleStore.ShroudWalkerOff, "Ann"));
        Assert.False(again.IsEmpty(ToggleStore.AutoDoors));
    }

    [Fact]
    public void Keys_and_characters_are_kept_apart()
    {
        var store = new ToggleStore(File_, _log.Add);
        store.Set(ToggleStore.AutoDoors, "Ann", on: true);
        store.Set(ToggleStore.ShroudWalkerOff, "Bob", on: true);
        store.Set(ToggleStore.AutoDoors, "Ann", on: false);
        var again = new ToggleStore(File_, _log.Add);
        Assert.True(again.IsEmpty(ToggleStore.AutoDoors));
        Assert.True(again.Contains(ToggleStore.ShroudWalkerOff, "Bob"));
        Assert.False(again.Contains(ToggleStore.ShroudWalkerOff, "Ann"));
    }

    [Fact]
    public void An_unchanged_choice_writes_nothing()
    {
        var store = new ToggleStore(File_, _log.Add);
        store.Set(ToggleStore.AutoDoors, "Ann", on: false);
        Assert.False(File.Exists(File_));
        store.Set(ToggleStore.AutoDoors, "Ann", on: true);
        DateTime written = File.GetLastWriteTimeUtc(File_);
        File.SetLastWriteTimeUtc(File_, written.AddDays(-1));
        store.Set(ToggleStore.AutoDoors, "ANN", on: true);
        Assert.Equal(written.AddDays(-1), File.GetLastWriteTimeUtc(File_));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1, 2]")]
    [InlineData("{\"autoDoors\": 5}")]
    public void A_broken_file_is_logged_and_starts_empty(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File_)!);
        File.WriteAllText(File_, text);
        var store = new ToggleStore(File_, _log.Add);
        Assert.True(store.IsEmpty(ToggleStore.AutoDoors));
        Assert.Single(_log);
        store.Set(ToggleStore.AutoDoors, "Ann", on: true);
        Assert.True(new ToggleStore(File_, _log.Add).Contains(ToggleStore.AutoDoors, "Ann"));
    }

    [Fact]
    public void Null_and_blank_entries_are_skipped()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File_)!);
        File.WriteAllText(File_, "{\"autoDoors\": null, \"shroudWalkerOff\": [\"\", \" \", \"Bob\"], \"other\": []}");
        var store = new ToggleStore(File_, _log.Add);
        Assert.True(store.IsEmpty(ToggleStore.AutoDoors));
        Assert.True(store.Contains(ToggleStore.ShroudWalkerOff, "Bob"));
        Assert.Empty(_log);
    }
}
