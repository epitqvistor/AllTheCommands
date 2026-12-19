using DualMod.AllTheCommands.Server;
using Xunit;

namespace AllTheCommands.Server.Tests;

public sealed class RecipeUnlocksTests
{
    [Theory]
    [InlineData("", RecipeUnlocks.Scope.Campaign)]
    [InlineData("campaign", RecipeUnlocks.Scope.Campaign)]
    [InlineData("Campaign", RecipeUnlocks.Scope.Campaign)]
    [InlineData("all", RecipeUnlocks.Scope.All)]
    [InlineData("ALL", RecipeUnlocks.Scope.All)]
    [InlineData("maps", null)]
    [InlineData("all all", null)]
    [InlineData("1", null)]
    public void Parses_the_scope(string args, RecipeUnlocks.Scope? scope) =>
        Assert.Equal(scope, RecipeUnlocks.ParseScope(args.Split(' ', StringSplitOptions.RemoveEmptyEntries)));

    private static readonly (int, string?)[] Recipes =
    [
        (146, "1_3_1"), (161, "1_2_14_3"), (146, "1_3_1"), (300, "2_11_town"),
        (139, "1_Labyrinth_boss_3"), (140, "EndGame_Labyrinth_boss_3"), (500, "MapWorldsPit"), (501, null), (0, "1_3_1"),
    ];

    [Fact]
    public void Campaign_takes_only_campaign_areas_once() =>
        Assert.Equal([146, 161, 300], RecipeUnlocks.Select(Recipes, RecipeUnlocks.Scope.Campaign));

    [Fact]
    public void All_takes_every_positive_recipe_once() =>
        Assert.Equal([146, 161, 300, 139, 140, 500, 501], RecipeUnlocks.Select(Recipes, RecipeUnlocks.Scope.All));
}
