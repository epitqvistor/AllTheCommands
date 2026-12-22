using DualMod.AllTheCommands.Server;
using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Server.Tests;

public sealed class ItemSuggestionsTests
{
    private const string Card = "Metadata/Items/DivinationCards/DivinationCardDamnation";

    [Fact]
    public void A_base_whose_name_is_part_of_a_uniques_name_is_sent_by_its_id()
    {
        // /item looks the uniques up first, by any part of their name: "Damnation" gave Eternal Damnation, not the card.
        var values = ItemSuggestions.FindableByCommand([new("Eternal Damnation", "unique"), new("Damnation", Card)]);

        Assert.Equal([new ValueOption("Eternal Damnation", "unique"), new ValueOption(Card, "Damnation")], values);
    }

    [Fact]
    public void Letter_case_does_not_matter_as_it_does_not_to_the_command()
    {
        var values = ItemSuggestions.FindableByCommand([new("Honourhome", "unique"), new("Home", "Metadata/Items/DivinationCards/DivinationCardHome")]);

        Assert.Equal("Metadata/Items/DivinationCards/DivinationCardHome", values[1].Value);
    }

    [Fact]
    public void Other_values_stay_as_they_are()
    {
        ValueOption[] values =
        [
            new("Eternal Damnation", "unique"), new("Goldrim", "unique"),
            new("Iron Ring", "Metadata/Items/Rings/Ring1"),
            // Already sent by its id, as its name repeats.
            new("Metadata/Items/Currency/GoldCoin", "Gold"),
            // Part of two names one after the other, not of one.
            new("DamnationGoldrim", "Metadata/Items/X"),
        ];

        Assert.Equal(values, ItemSuggestions.FindableByCommand(values));
    }

    [Theory]
    [InlineData("Iron Ring", "Metadata/Items/Rings/Ring1", "Iron Ring")]
    [InlineData(Card, "Damnation", "Damnation")]
    [InlineData(Card, "", Card)]
    public void The_name_of_a_value_is_what_its_row_shows(string value, string detail, string name) =>
        Assert.Equal(name, ItemSuggestions.Name(new ValueOption(value, detail)));
}
