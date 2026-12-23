using System;
using System.IO;
using System.Linq;
using System.Reflection;
using DualMod.AllTheCommands.Server;
using GameServer.Core;
using GameServer.Core.Protocol.Instance;
using Microsoft.Data.Sqlite;
using Xunit;

/// <summary>/stash_upgrade against LocalExile's own stash, in a save database of the test's own.</summary>
public sealed class StashUpgradeTests : IDisposable
{
    // LocalExile's paths are relative to its root: the test runs in a folder of its own, with a copy of the game data, so
    // nothing of the checkout (the player's saves are in its data folder) is opened.
    readonly string _folder = Directory.CreateTempSubdirectory("atc-stash").FullName;
    readonly string _before = Directory.GetCurrentDirectory();

    public StashUpgradeTests()
    {
        string root = typeof(StashUpgradeTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "LocalExileRoot").Value!;
        Directory.CreateDirectory(Path.Combine(_folder, "data"));
        File.Copy(Path.Combine(root, "data", "client.db"), Path.Combine(_folder, "data", "client.db"));
        Environment.SetEnvironmentVariable("Game_SQL_DIR", Path.Combine(root, "sql"));
        Directory.SetCurrentDirectory(_folder);
    }

    public void Dispose()
    {
        if (Saves.IsOpen) Saves.Db.Dispose();
        ClientTables.LoadAll();   // closes client.db, which otherwise stays open and keeps the folder
        SqliteConnection.ClearAllPools();
        Directory.SetCurrentDirectory(_before);
        Environment.SetEnvironmentVariable("Game_SQL_DIR", null);
        try { Directory.Delete(_folder, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    [Fact]
    public void Upgraded_tabs_keep_their_items_and_stay_premium_after_a_restart()
    {
        // ItemCatalog reads the jewel tables the world loader fills at startup.
        ClusterJewels.LoadGameData();
        RadiusJewelCatalogue.LoadGameData();
        TimelessJewelCatalog.LoadGameData();
        var catalog = new ItemCatalog("data");
        Saves.Open(Path.Combine(_folder, "characters.db"));
        const string account = "atc-stash-upgrade";
        PlayerInventories.Shape? ShapeOf(Item i) => catalog.ByHash(i.TypeHash) is { } t ? new(t.Width, t.Height, t.Class, t.MaxStack) : null;

        var stash = AccountStash.For(account, catalog);
        int count = stash.VisibleCount;
        int[] normal = [.. Enumerable.Range(0, stash.Count).Where(i => stash.TabType(i) == 0)];
        Assert.Equal(["1", "2", "3", "4"], normal.Select(stash.NameOf));
        var item = ItemCatalog.Create(catalog.Find("Chaos Orb")!);
        Assert.NotNull(stash.Place(normal[1], 11, 11, new InventoryItem(stash.NewItemId(), 0, 0, item), ShapeOf, out _));

        var binding = StashTabBinding.TryCreate(out string? error);
        Assert.Null(error);
        stash.SetLastTab(normal[1]);
        Assert.Equal(["2"], binding!.Upgrade(stash, StashUpgrade.Parse([]), out _));
        Assert.Equal(["1", "3", "4"], binding.Upgrade(stash, StashUpgrade.Parse(["all"]), out _));
        Assert.Empty(binding.Upgrade(stash, StashUpgrade.Parse(["all"]), out string? why));
        Assert.NotNull(why);
        Check(stash);

        // Loaded again as after a restart, twice: no new normal tabs beside the upgraded ones.
        for (int i = 0; i < 2; i++)
        {
            AccountStash.Forget(account);
            Saves.Open(Path.Combine(_folder, "characters.db"));
            stash = AccountStash.For(account, catalog);
            Check(stash);
        }

        void Check(AccountStash s)
        {
            Assert.Equal(count, s.VisibleCount);
            Assert.All(normal, i => Assert.Equal((byte?)1, s.TabType(i)));
            Assert.Equal(["1", "2", "3", "4"], normal.Select(s.NameOf));
            var held = Assert.Single(s.Inventory(normal[1]).Items);
            Assert.Equal((11, 11, item.TypeHash), ((int)held.X, (int)held.Y, held.Item.TypeHash));
            Assert.True(s.Rename(normal[0], "1"));   // the server's own test for premium
        }
    }
}
