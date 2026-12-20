using System.Linq;
using DualMod.AllTheCommands.Server;
using Xunit;

public sealed class BreachGiftsTests
{
    /// <summary>The Breach module this was built against has every static /wombgifts and /hiveblood call, with these signatures.</summary>
    [Fact]
    public void The_breach_module_binds()
    {
        var breach = typeof(GameServer.Modules.Breach.BreachHiveblood).Assembly;
        Assert.NotNull(BreachBinding.TryCreate(breach, out string? error));
        Assert.Null(error);
    }

    [Fact]
    public void Another_assembly_says_what_is_missing()
    {
        Assert.Null(BreachBinding.TryCreate(typeof(BreachGiftsTests).Assembly, out string? error));
        Assert.Contains("Breach module has no BreachGenesisTree", error);
    }

    /// <summary>Every Wombgift the command names is one of the module's own fruit bases.</summary>
    [Fact]
    public void The_kinds_are_the_modules_fruits()
    {
        string[] module =
        [
            GameServer.Modules.Breach.BreachGenesisTree.EquipmentFruitId, GameServer.Modules.Breach.BreachGenesisTree.CurrencyFruitId,
            GameServer.Modules.Breach.BreachGenesisTree.UniqueItemFruitId, GameServer.Modules.Breach.BreachGenesisTree.MiscFruitId,
        ];
        Assert.Equal(module.Order(), BreachGifts.Kinds.Select(k => k.BaseId).Order());
    }
}
