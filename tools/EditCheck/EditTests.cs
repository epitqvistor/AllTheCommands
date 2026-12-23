using DualMod.AllTheCommands.Shared;
using GameServer.Core.Protocol.Instance;
using Xunit;

namespace AllTheCommands.EditCheck;

/// <summary>Editing a held item (FoulbornGameCatalog.Edit) against LocalExile's own Item: what a code carries is
/// replaced, everything else is kept, and nothing is lost or duplicated.</summary>
public sealed class EditTests
{
    static readonly string[] Components = ["Base", "Mods", "Sockets", "Quality", "Armour"];

    static Item Held() => new Item(42, Components, 7)
    {
        ItemLevel = 84, Quality = 20, Rarity = ItemRarity.Rare, NameWords = [1, 2], DefenceBaseRoll = 30,
        AlternateQualityType = 3, StackSize = 1, Intangibility = 5, ScryingAreaHash = 99, GemFlags = 4,
        SkinTransferSource = new Item(77, ["Base"], 1), OriginalItem = new Item(78, ["Base"], 1),
        Sockets = [new ItemSocket(SocketColour.Red, new Item(500, ["Base"], 1)), new ItemSocket(SocketColour.Blue)], Links = [2],
        Mods = [new ItemMod(ModSection.Explicit, 10, [5]), new ItemMod(ModSection.Scourge, 11, [1]), new ItemMod(ModSection.Hidden, 12, [1])],
    };

    static Item Made(ItemRarity rarity = ItemRarity.Rare, params ItemSocket[] sockets) => new Item(42, Components, 9)
    {
        ItemLevel = 86, Quality = 28, Rarity = rarity, NameWords = [8, 9], Mirrored = true, FracturedCount = 1,
        Sockets = sockets.Length > 0 ? sockets : [new ItemSocket(SocketColour.Red), new ItemSocket(SocketColour.Blue)], Links = [2],
        Mods = [new ItemMod(ModSection.Enchant, 20, [1]), new ItemMod(ModSection.Explicit, 21, [7])],
    };

    [Fact]
    public void Keeps_every_uncarried_field_and_replaces_the_carried_ones()
    {
        var kept = new List<string>();
        var item = FoulbornGameCatalog.Edit(Held(), Made(), kept, out var error)!;
        Assert.Null(error);
        // Carried by the code: from the new item.
        Assert.Equal(86, item.ItemLevel);
        Assert.Equal(28, item.Quality);
        Assert.True(item.Mirrored);
        Assert.Equal(1, item.FracturedCount);
        Assert.Equal(9, item.VisualIdentity);
        // Not carried: from the held item.
        Assert.Equal(30, item.DefenceBaseRoll);
        Assert.Equal((byte?)3, item.AlternateQualityType);
        Assert.Equal(5, item.Intangibility);
        Assert.Equal((ushort?)99, item.ScryingAreaHash);
        Assert.Equal(4, item.GemFlags);
        Assert.Equal(77u, item.SkinTransferSource!.TypeHash);
        Assert.Equal(78u, item.OriginalItem!.TypeHash);
        Assert.Equal([1u, 2u], item.NameWords);
        // Mods: the new item's (its scourge list is the code's: none here), then the held hidden ones.
        Assert.Equal([(ModSection.Enchant, (ushort)20), (ModSection.Explicit, (ushort)21), (ModSection.Hidden, (ushort)12)],
            item.Mods.Select(m => (m.Section, m.Hash)));
        // Same sockets: the held ones, gem included.
        Assert.Equal(500u, item.Sockets[0].Gem!.TypeHash);
        Assert.Contains("rare name", kept);
        Assert.Contains("1 socketed gem(s)", kept);
    }

    [Fact]
    public void Taking_the_mirrored_state_off_keeps_the_harvest_enchantment()
    {
        var held = Held() with { Mirrored = true, Split = true };
        var made = Made() with { Mirrored = false, Split = true };
        var item = FoulbornGameCatalog.Edit(held, made, [], out var error)!;
        Assert.Null(error);
        Assert.False(item.Mirrored);
        Assert.True(item.Split);
        Assert.Contains(item.Mods, m => m is { Section: ModSection.Enchant, Hash: 20 });
        Assert.Equal(500u, item.Sockets[0].Gem!.TypeHash);
    }

    [Theory]
    [InlineData(true, false, false, true)]  // made new: a unique mirrored by definition stays so
    [InlineData(true, false, true, false)]  // edited: the button decides
    [InlineData(true, true, true, true)]
    [InlineData(false, true, false, true)]
    [InlineData(false, false, false, false)]
    public void The_spec_decides_whether_an_edited_item_is_mirrored(bool own, bool said, bool editing, bool mirrored)
    {
        var spec = new FbSpec(FoulbornMode.Unique, "u", "", "unique", 86, 0, false, [], Free: true, States: said ? ["mirrored"] : null);
        Assert.Equal(mirrored, FoulbornGameCatalog.MirroredOf(own, spec, editing));
    }

    [Theory]
    [InlineData(false, 20, false)]
    [InlineData(true, 20, true)]
    [InlineData(false, 21, true)]
    [InlineData(false, 40, true)]
    public void A_gem_is_corrupted_when_the_code_or_its_level_is(bool said, int level, bool corrupted)
    {
        var code = FoulbornItemCode.Parse($"{{\"gem\":\"Fireball\",\"level\":{level},\"quality\":20{(said ? ",\"corrupted\":true" : "")}}}", out string? error)!;
        Assert.Null(error);
        var gem = FoulbornGatewayHost.GemOf(new Item(42, ["Base"], 1) { Corrupted = level > 20 }, code);
        Assert.Equal(corrupted, gem.Corrupted);
    }

    [Fact]
    public void Changed_sockets_with_gems_are_refused_not_dropped()
    {
        var made = Made(ItemRarity.Rare, new ItemSocket(SocketColour.Green), new ItemSocket(SocketColour.Blue));
        Assert.Null(FoulbornGameCatalog.Edit(Held(), made, [], out var error));
        Assert.Contains("gem", error);
        var noGems = Held() with { Sockets = [new ItemSocket(SocketColour.Red), new ItemSocket(SocketColour.Blue)] };
        var item = FoulbornGameCatalog.Edit(noGems, made, [], out error)!;
        Assert.Equal(SocketColour.Green, item.Sockets[0].Colour);
    }

    [Fact]
    public void A_unique_keeps_its_own_name_and_hidden_mods()
    {
        var made = Made(ItemRarity.Unique) with { Mods = [new ItemMod(ModSection.Explicit, 21, [7])] };
        var item = FoulbornGameCatalog.Edit(Held(), made, [], out _)!;
        Assert.Equal([8u, 9u], item.NameWords);
        Assert.DoesNotContain(item.Mods, m => m.Section == ModSection.Hidden);
    }

    [Fact]
    public void The_scourge_modifiers_come_from_the_code_not_the_held_item()
    {
        // The code (the draft) carries the held item's scourge list as the player left it: changed...
        var made = Made() with
        {
            Mods = [new ItemMod(ModSection.Explicit, 21, [7]), new ItemMod(ModSection.Scourge, 30, [25]), new ItemMod(ModSection.Scourge, 31, [-15])],
        };
        var item = FoulbornGameCatalog.Edit(Held(), made, [], out var error)!;
        Assert.Null(error);
        Assert.Equal([(ushort)30, (ushort)31], item.Mods.Where(m => m.Section == ModSection.Scourge).Select(m => m.Hash));
        Assert.Equal([-15], item.Mods.Single(m => m.Hash == 31).Values);
        // ...or emptied: the held item's scourge modifier is gone, its hidden one stays.
        item = FoulbornGameCatalog.Edit(Held(), Made() with { Mods = [new ItemMod(ModSection.Explicit, 21, [7])] }, [], out _)!;
        Assert.DoesNotContain(item.Mods, m => m.Section == ModSection.Scourge);
        Assert.Contains(item.Mods, m => m.Section == ModSection.Hidden && m.Hash == 12);
    }

    [Fact]
    public void Another_base_is_refused()
    {
        Assert.Null(FoulbornGameCatalog.Edit(Held(), Made() with { TypeHash = 43 }, [], out var error));
        Assert.NotNull(error);
    }

    [Fact]
    public void An_item_left_beside_the_held_one_loses_its_gems_and_skin_not_its_sockets()
    {
        var item = FoulbornGameCatalog.WithoutTakenOver(Held());
        Assert.Equal(2, item.Sockets.Count);
        Assert.All(item.Sockets, s => Assert.Null(s.Gem));
        Assert.Null(item.SkinTransferSource);
        Assert.Equal(30, item.DefenceBaseRoll);
    }
}
