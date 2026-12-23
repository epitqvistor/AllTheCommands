using System;
using System.IO;
using System.Linq;
using DualMod.AllTheCommands.Shared;
using GameServer.Core;
using GameServer.Core.Protocol.Instance;
using GameServer.Storage;
using Xunit;

/// <summary>Split Personality in the roll editor, described and made from LocalExile's own data (copies of it).</summary>
[Collection(GameDataFolder.Collection)]
public sealed class SplitPersonalityTests : IDisposable
{
    const string Name = "Split Personality", Life = "LifePerPointToClassStartUnique__1_", Strength = "StrengthPerPointToClassStartUnique__1";

    readonly ItemCatalog _items;
    readonly UniqueCatalog _uniques;
    readonly FoulbornGameCatalog _catalog;

    public SplitPersonalityTests(GameDataFolder data)
    {
        using (var world = new GameDataStore(Path.Combine(data.Folder, "data", "world.db"))) GameDataCatalog.Reload(world);
        ClusterJewels.LoadGameData();
        RadiusJewelCatalogue.LoadGameData();
        TimelessJewelCatalog.LoadGameData();
        _items = new ItemCatalog("data");
        var rolls = new ItemRolls(_items);
        _uniques = new UniqueCatalog(_items, "data", rolls);
        _catalog = FoulbornGameCatalog.For(_items, _uniques, rolls, new EssenceCrafting(_items, rolls));
    }

    public void Dispose() => GameDataCatalog.Reset();

    [Fact]
    public void Its_values_are_typed_and_its_stats_picked()
    {
        var definition = _uniques.Find(Name)!;
        var detail = _catalog.UniqueDetail(Name)!;

        // Without /item_give: the stats are picked, the values are the game's.
        var stock = UniqueRollsGatewayHost.ModsOf(_catalog, _items, detail, definition, 0, false);
        Assert.Equal(3, stock.Count);
        Assert.All(stock.SelectMany(m => m.Values), v => Assert.Equal(v.Min, v.Max));

        var mods = UniqueRollsGatewayHost.ModsOf(_catalog, _items, detail, definition, 0, true);
        Assert.Equal(stock.Select(m => m.Id), mods.Select(m => m.Id));
        Assert.Equal([0, 1000, 25], new[] { mods[0].Values[0].Min, mods[0].Values[0].Max, mods[0].Values[0].Value });
        Assert.Null(mods[0].Options);
        foreach (var stat in mods.Skip(1))
        {
            Assert.Equal(9, stat.Options!.Count);
            Assert.All(stat.Options, o => Assert.Equal((0, 10_000), (Assert.Single(o.Values).Min, o.Values[0].Max)));
            Assert.Equal(5, stat.Options.Single(o => o.Id == Life).Values[0].Value);
            Assert.Equal("(0-10000) to maximum Life", Assert.Single(stat.Options.Single(o => o.Id == Life).Lines));
        }

        Item Make(bool own, int effect, int life, int strength)
        {
            var item = _uniques.Create(definition, new Random(1))!;
            var made = UniqueRollsGatewayHost.WithRolls(_items, _uniques, definition, item, 0,
                new RollsBuildRequest(1, Name, [[effect], [life], [strength]], [null, Life, Strength]), own, out string error);
            Assert.Equal("", error);
            return made!;
        }
        (string, int)[] Values(Item item) => [.. item.Mods.Where(m => m.Section == ModSection.Explicit)
            .Select(m => (_items.Mods.ByHash(m.Hash)!.Id, Assert.Single(m.Values)))];

        string effectMod = mods[0].Id;
        Assert.Equal([(effectMod, 100), (Life, 50), (Strength, 7)], Values(Make(true, 100, 50, 7)));
        Assert.Equal([(effectMod, 25), (Life, 5), (Strength, 5)], Values(Make(true, 25, 5, 5)));
        // Past the limits, and a request for own values from a player who may not type them.
        Assert.Equal([(effectMod, 1000), (Life, 10_000), (Strength, 0)], Values(Make(true, 999_999, 999_999, -5)));
        Assert.Equal([(effectMod, 25), (Life, 5), (Strength, 5)], Values(Make(false, 100, 50, 7)));

        // The same stat twice makes nothing.
        Assert.Null(UniqueRollsGatewayHost.WithRolls(_items, _uniques, definition, _uniques.Create(definition, new Random(1))!, 0,
            new RollsBuildRequest(1, Name, [[25], [5], [5]], [null, Life, Life]), true, out string twice));
        Assert.Contains("twice", twice);
    }
}
