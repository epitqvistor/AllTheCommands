using System;
using System.IO;
using System.Linq;
using DualMod.AllTheCommands.Server;
using GameServer.Core;
using GameServer.Core.Protocol.Instance;
using Xunit;

/// <summary>/stash_clear against LocalExile's own stash, in a save database of the test's own.</summary>
[Collection(GameDataFolder.Collection)]
public sealed class StashClearTests(GameDataFolder data) : IDisposable
{
    public void Dispose()
    {
        if (Saves.IsOpen) Saves.Db.Dispose();
    }

    [Fact]
    public void Emptied_tabs_stay_empty_after_a_restart_and_undo_puts_the_items_back()
    {
        ClusterJewels.LoadGameData();
        RadiusJewelCatalogue.LoadGameData();
        TimelessJewelCatalog.LoadGameData();
        var catalog = new ItemCatalog("data");
        string saves = Path.Combine(data.Folder, "stash-clear.db");
        Saves.Open(saves);
        const string account = "atc-stash-clear";
        PlayerInventories.Shape? ShapeOf(Item i) => catalog.ByHash(i.TypeHash) is { } t ? new(t.Width, t.Height, t.Class, t.MaxStack) : null;
        AccountStash Stash() => AccountStash.For(account, catalog);
        int Tab(byte type) => Enumerable.Range(0, Stash().Count).First(i => Stash().IsShownTab(i) && Stash().TabType(i) == type);
        void Put(int tab, string name)
        {
            var item = ItemCatalog.Create(catalog.Find(name)!);
            var cell = Stash().CellFor(tab, item, ShapeOf)!.Value;
            Assert.NotNull(Stash().Place(tab, cell.X, cell.Y, new InventoryItem(Stash().NewItemId(), 0, 0, item), ShapeOf, out _));
        }
        string[] Held() => [.. Enumerable.Range(0, Stash().Count).SelectMany(t => Stash().Inventory(t).Items.Select(i => $"{t}:{i.Id}:{i.X},{i.Y}:{i.Item.TypeHash}")).Order()];
        void Restart()
        {
            AccountStash.Forget(account);
            Saves.Open(saves);
        }

        int currency = Tab(3), normal = Tab(0);
        foreach (string orb in new[] { "Chaos Orb", "Divine Orb", "Exalted Orb" }) Put(currency, orb);
        Put(normal, "Chaos Orb");
        // A page of the Breach tab: a Wombgift is kept there, not on the tab itself.
        int breach = Tab(StashAdd.Breach);
        var gift = catalog.Find("Provisioning Wombgift") is { } g ? ItemCatalog.Create(g) : null;
        int page = Enumerable.Range(0, Stash().Count).First(i => gift is not null && !Stash().IsShownTab(i) && Stash().TabType(i) == StashAdd.Breach && Stash().CellFor(i, gift, ShapeOf) is not null);
        Assert.NotNull(Stash().Place(page, 0, 0, new InventoryItem(Stash().NewItemId(), 0, 0, gift!), ShapeOf, out _));
        string[] all = Held();
        Assert.Equal(5, all.Length);

        var binding = StashTabBinding.TryCreate(out string? error)!;
        Assert.Null(error);
        var orbs = binding.Clear(Stash(), ["currency"], out var names, out _);
        Assert.Equal([Stash().NameOf(currency)], names);
        Assert.Equal(3, Assert.Single(orbs).Items.Count);
        var gifts = binding.Clear(Stash(), ["breach"], out names, out _);
        Assert.Equal((page, Stash().NameOf(breach)), (Assert.Single(gifts).Tab, Assert.Single(names)));
        Assert.Empty(binding.Clear(Stash(), ["currency"], out _, out string? why));
        Assert.Contains("empty already", why);
        Assert.Single(Held());
        Restart();
        Assert.StartsWith($"{normal}:", Assert.Single(Held()));

        // One place is taken meanwhile: that item waits, the rest goes back as it was.
        Put(currency, "Chaos Orb");
        Assert.Equal(2, Assert.Single(binding.PutBack(Stash(), orbs, ShapeOf, out var left)).Items.Count);
        Assert.Single(Assert.Single(left).Items);
        Assert.Equal(3, binding.Clear(Stash(), ["currency"], out _, out _).Sum(t => t.Items.Count));
        Assert.Single(binding.PutBack(Stash(), orbs, ShapeOf, out left));
        Assert.Empty(left);
        Assert.Single(binding.PutBack(Stash(), gifts, ShapeOf, out left));
        Assert.Empty(left);
        Assert.Equal(all, Held());
        Restart();
        Assert.Equal(all, Held());
    }
}
