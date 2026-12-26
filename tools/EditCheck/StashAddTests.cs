using System;
using System.IO;
using System.Linq;
using DualMod.AllTheCommands.Server;
using GameServer.Core;
using GameServer.Core.Protocol.Instance;
using Xunit;

/// <summary>/stash_add against LocalExile's own stash, in a save database of the test's own.</summary>
[Collection(GameDataFolder.Collection)]
public sealed class StashAddTests(GameDataFolder data) : IDisposable
{
    public void Dispose()
    {
        if (Saves.IsOpen) Saves.Db.Dispose();
    }

    [Fact]
    public void Every_kind_is_one_the_gateway_knows_with_the_name_it_says() =>
        Assert.All(StashAdd.Kinds, k => Assert.StartsWith(k.Name, AccountStash.Types[k.Type].Name));

    [Fact]
    public void Special_tabs_are_added_with_their_pages_and_stay_after_a_restart()
    {
        ClusterJewels.LoadGameData();
        RadiusJewelCatalogue.LoadGameData();
        TimelessJewelCatalog.LoadGameData();
        var catalog = new ItemCatalog("data");
        string saves = Path.Combine(data.Folder, "stash-add.db");
        Saves.Open(saves);
        const string account = "atc-stash-add";
        PlayerInventories.Shape? ShapeOf(Item i) => catalog.ByHash(i.TypeHash) is { } t ? new(t.Width, t.Height, t.Class, t.MaxStack) : null;
        AccountStash Stash() => AccountStash.For(account, catalog);
        int[] Shown(byte type) => [.. Enumerable.Range(0, Stash().Count).Where(i => Stash().IsShownTab(i) && Stash().TabType(i) == type)];
        int Pages(int tab) => Stash().Records(null).Count(r => r.Parent == tab);

        int before = Stash().VisibleCount;
        foreach (var kind in StashAdd.Kinds)
        {
            int had = Shown(kind.Type).Length;
            var names = StashAddGatewayCommand.Add(Stash(), account, kind, 1, 100, out string? why);
            if (kind.Type == StashAdd.Map)
            {
                Assert.Empty(names);
                Assert.NotNull(why);
                continue;
            }
            Assert.Equal([$"{kind.Name} 1"], names);
            Assert.Equal(had + 1, Shown(kind.Type).Length);
        }
        var orb = ItemCatalog.Create(catalog.Find("Chaos Orb")!);
        int currency = Shown(3)[^1];
        Assert.NotNull(Stash().CellFor(currency, orb, ShapeOf));
        Check();
        AccountStash.Forget(account);
        Saves.Open(saves);
        Check();

        void Check()
        {
            Assert.Equal(before + StashAdd.Kinds.Count - 1, Stash().VisibleCount);
            foreach (byte type in new[] { StashAdd.Unique, StashAdd.Breach })
            {
                int[] tabs = Shown(type);
                Assert.Equal(2, tabs.Length);
                Assert.True(Pages(tabs[0]) > 0);
                Assert.Equal(Pages(tabs[0]), Pages(tabs[1]));
            }
        }
    }
}
