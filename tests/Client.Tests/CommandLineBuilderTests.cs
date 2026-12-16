using DualMod.AllTheCommands.Client.GmCommands;
using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Client.Tests;

public sealed class CommandLineBuilderTests
{
    // Usage lines as GM Commands 1.7.2 registers them.
    private static CommandEntry Entry(string name, string usage, params string[] kinds) =>
        CommandCatalog.Describe(new CommandInfo(name, usage, kinds));

    private static readonly CommandEntry Item = Entry("item",
        "/item <BaseItemTypes row, Id, name or unique> [count] [magic|rare] [max] (into the inventory, e.g. /item Small Life Flask 2)", "item");

    private static readonly CommandEntry SpawnMob = Entry("spawn_mob",
        "/spawn_mob <MonsterVarieties row, Id or name>[@level] [friendly] [normal|magic|rare|unique] [name]", "monster");

    private static CommandEntry Cluster() =>
        CommandCatalog.Describe(new CommandInfo("cluster_jewel", "/cluster_jewel <small|medium|large> [passives] [sockets] [theme] [mod ...]", []));

    [Theory]
    [InlineData("large", "", "", "", "", "", "large")]
    [InlineData("large", "", "", "fire_damage", "", "", "large 8 2 fire_damage")]
    [InlineData("medium", "", "", "", "AfflictionNotableA AfflictionNotableB", "", "medium 4 1 AfflictionNotableA AfflictionNotableB")]
    [InlineData("small", "5", "", "life", "", "", "small 5 0 life")]
    [InlineData("large", "10", "", "", "", "", "large 10")]
    [InlineData("small", "", "", "", "", "SmallA SmallB", "small 3 0 SmallA SmallB")]
    [InlineData("large", "", "", "", "NotableA", "SmallA", "large 8 2 NotableA SmallA")]
    public void Cluster_jewel_fills_the_counts_a_later_argument_needs(string size, string passives, string sockets, string theme, string mods, string affixes, string expected)
    {
        var (arguments, error) = CommandLineBuilder.Build(Cluster(), [size, passives, sockets, theme, mods, affixes]);
        Assert.Null(error);
        Assert.Equal(expected, arguments);
    }

    [Theory]
    [InlineData("Aura Effect (medium, no longer drops): 3% increased effect of Non-Curse Auras from your Skills", "Aura Effect: 3% increased effect of Non-Curse Auras from your Skills")]
    [InlineData("Fire Damage (large)", "Fire Damage")]
    public void Cluster_theme_row_shows_its_name_and_what_it_grants(string detail, string expected) =>
        Assert.Equal(expected, CommandDetailView.SuggestionText(new ValueOption("id", detail), AllTheCommandsProtocol.ClusterThemeKind));

    [Theory]
    [InlineData("Added Small Passive Skills also grant: +14 to Strength", "+14 to Strength")]
    [InlineData("Added Small Passive Skills have 35% increased Effect", "Added Small Passive Skills have 35% increased Effect")]
    public void Cluster_affix_row_shows_what_the_passives_grant(string detail, string expected) =>
        Assert.Equal(expected, CommandDetailView.SuggestionText(new ValueOption("Id", detail), AllTheCommandsProtocol.ClusterAffixKind));

    [Fact]
    public void Item_keeps_the_order_the_command_parses()
    {
        var (args, error) = CommandLineBuilder.Build(Item, ["Vaal Regalia", "2", "rare", "max"]);
        Assert.Null(error);
        Assert.Equal("Vaal Regalia 2 rare max", args);
        Assert.Equal("/item Vaal Regalia 2 rare max", CommandLineBuilder.ChatLine(Item, args!));
    }

    [Fact]
    public void Item_leaves_out_empty_optional_arguments()
    {
        var (args, error) = CommandLineBuilder.Build(Item, ["  Mageblood ", "", "", "max"]);
        Assert.Null(error);
        Assert.Equal("Mageblood max", args);
    }

    [Fact]
    public void Required_argument_missing_is_an_error()
    {
        var (args, error) = CommandLineBuilder.Build(Item, ["", "", "", ""]);
        Assert.Null(args);
        Assert.Equal("Item is required.", error);
    }

    [Theory]
    [InlineData("abc", "Count must be a whole number.")]
    [InlineData("0", "Count must be at least 1.")]
    [InlineData("61", "Count must be at most 60.")]
    public void Numbers_are_checked(string count, string expected)
    {
        var (_, error) = CommandLineBuilder.Build(Item, ["Iron Ring", count, "", ""]);
        Assert.Equal(expected, error);
    }

    [Fact]
    public void Spawn_mob_glues_the_level_with_an_at_sign()
    {
        var (args, error) = CommandLineBuilder.Build(SpawnMob, ["Zombie", "68", "friendly", "rare", "Bob"]);
        Assert.Null(error);
        Assert.Equal("Zombie@68 friendly rare Bob", args);
    }

    [Fact]
    public void Spawn_mob_name_needs_a_rarity()
    {
        var (_, error) = CommandLineBuilder.Build(SpawnMob, ["Zombie", "", "", "", "Bob"]);
        Assert.Equal("A custom name needs a rarity (Magic, Rare or Unique).", error);
    }

    [Fact]
    public void Gem_quality_needs_a_level()
    {
        CommandEntry gem = Entry("gem", "/gem <name> [level] [quality] (a gem into the inventory)", "gem");
        Assert.Equal("Quality needs a level too.", CommandLineBuilder.Build(gem, ["Fireball", "", "20"]).Error);
        Assert.Equal("Fireball 20 20", CommandLineBuilder.Build(gem, ["Fireball", "20", "20"]).Arguments);
    }

    [Fact]
    public void Line_breaks_are_collapsed()
    {
        Assert.Equal("a b c", CommandLineBuilder.Normalize("a\r\n b\tc "));
    }

    [Fact]
    public void Command_without_parameters_builds_an_empty_argument_string()
    {
        CommandEntry heal = Entry("heal", "/heal (full life; also revives)");
        Assert.Empty(heal.Params);
        Assert.Equal(string.Empty, CommandLineBuilder.Build(heal, []).Arguments);
    }
}
