using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DualMod.AllTheCommands.Server;
using GameServer.Core;
using GameServer.Core.Protocol.Instance;
using Xunit;

/// <summary>Gems above the cap against LocalExile's own GemType and command table.</summary>
public sealed class GemTests
{
    static ItemCatalog.GemType Gem(IReadOnlyList<int> thresholds) =>
        new(1, false, [new ItemCatalog.GemVariant(0, "Fireball", 1, -1, true)], thresholds);

    [Fact]
    public void LocalExile_reads_the_levels()
    {
        int[] game = [.. Enumerable.Range(0, 20).Select(i => i * 1000)];
        var gem = Gem(game);
        // As GemGatewayCommand sets it: the property is init-only.
        typeof(ItemCatalog.GemType).GetProperty(nameof(ItemCatalog.GemType.Thresholds))!.SetValue(gem, new GemLevels.Thresholds(game));
        Assert.Equal(20, gem.MaxLevel);
        for (int level = 1; level <= 40; level++)
            Assert.Equal(level, gem.Level(GemLevels.ExperienceOf(level, gem.MaxLevel) ?? gem.ExperienceFor(level)));
    }

    /// <summary>GM Commands subscribes after this mod and adds its /gem over the table's: this mod's still wins from the next
    /// table on, and only where there is a /gem.</summary>
    [Fact]
    public void The_command_takes_the_place_of_a_later_mods()
    {
        static ChatCommands Table() => GameEvents.RunCommandsBuilding(null!, new ChatCommands { Send = (_, _) => Task.CompletedTask, Reply = _ => Task.CompletedTask });
        static string? Usage() => Table().Usages.Where(c => c.Name == "gem").Select(c => c.Usage).SingleOrDefault();
        using (var overrides = new CommandOverrides("atc-test"))
        using (GemGatewayCommand.Register("atc-test", overrides, _ => { }))
        {
            Assert.Null(Usage());
            using var gm = GameEvents.CommandsBuilding.Add("gm-test", (commands, _) => commands.Add("gem", "/gem old", _ => Task.CompletedTask));
            Usage();
            Assert.Equal(GemGatewayCommand.Usage, Usage());
            Assert.Equal(GemGatewayCommand.Usage, Usage());
        }
        Assert.Null(Usage());
    }
}
