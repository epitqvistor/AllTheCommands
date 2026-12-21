using DualMod.AllTheCommands.Server.Foulborn;
using Xunit;

namespace AllTheCommands.Server.Tests;

public sealed class FreeSocketsTests
{
    [Fact]
    public void Any_socketable_base_takes_six()
    {
        // Gloves (class capacity 4) and a wand (3) take a 6-link in free mode, as /sockets does with Game_SOCKET_CAPACITY.
        Assert.Null(FreeSockets.Check(4, "RRGG", capacity: 4, madeCount: 2, heldLayout: null));
        Assert.Null(FreeSockets.Check(6, "RRGGBB", capacity: 4, madeCount: 2, heldLayout: null));
        Assert.Null(FreeSockets.Check(6, "RRGGBB", capacity: 3, madeCount: 1, heldLayout: null));
        Assert.Contains("at most 6", FreeSockets.Check(7, "RRGGBBW", capacity: 3, madeCount: 1, heldLayout: null));
    }

    [Fact]
    public void The_item_level_does_not_limit_a_free_item()
    {
        // A Tabula Rasa (six fixed white sockets) below item level 50, or a 6-socket body armour found low.
        Assert.Null(FreeSockets.Check(6, "WWWWWW", capacity: 6, madeCount: 6, heldLayout: null));
    }

    [Fact]
    public void The_sockets_the_game_gave_the_made_item_are_always_allowed()
    {
        // Darkness Enthroned: two abyssal sockets on a belt, whose class capacity is 0.
        Assert.Null(FreeSockets.Check(2, "A A", capacity: 0, madeCount: 2, heldLayout: null));
        Assert.Contains("at most 2", FreeSockets.Check(3, "A A A", capacity: 0, madeCount: 2, heldLayout: null));
        Assert.Contains("cannot have sockets", FreeSockets.Check(1, "R", capacity: 0, madeCount: 0, heldLayout: null));
    }

    [Fact]
    public void An_edit_that_keeps_the_held_items_sockets_is_never_refused()
    {
        Assert.Null(FreeSockets.Check(6, "RRGGBB", capacity: 4, madeCount: 2, heldLayout: "RRGGBB"));
        Assert.NotNull(FreeSockets.Check(7, "RRGGBBW", capacity: 4, madeCount: 2, heldLayout: "RRGG"));
    }

    [Fact]
    public void A_one_socket_base_keeps_its_one_socket()
    {
        // Unset Ring, fixed one-socket amulets, belts and quivers: LocalExile gives them capacity 1.
        Assert.Null(FreeSockets.Check(1, "W", capacity: 1, madeCount: 1, heldLayout: null, oneSocket: true));
        Assert.Contains("at most 1", FreeSockets.Check(6, "RRGGBB", capacity: 1, madeCount: 1, heldLayout: null, oneSocket: true));
    }

    [Fact]
    public void Never_more_than_six()
    {
        Assert.Contains("at most 6", FreeSockets.Check(7, "RRGGBBW", capacity: 9, madeCount: 0, heldLayout: null));
    }
}

public sealed class UniqueVariantsTests
{
    [Fact]
    public void A_unique_whose_modifiers_were_all_replaced_is_still_named()
    {
        int score = UniqueVariants.Score([1, 2, 3, 4], new HashSet<ushort> { 90, 91 }, sameArt: false);
        Assert.True(score < 0);
        Assert.Equal("Kaom's Heart", UniqueVariants.Pick([("Kaom's Heart", score)]));
    }

    [Fact]
    public void The_variant_with_more_of_its_own_modifiers_wins()
    {
        var item = new HashSet<ushort> { 1, 2, 5 };
        var a = ("Name (A)", UniqueVariants.Score([1, 3, 4], item, sameArt: true));
        var b = ("Name (B)", UniqueVariants.Score([1, 2, 5], item, sameArt: false));
        Assert.Equal("Name (B)", UniqueVariants.Pick([a, b]));
        Assert.Equal("Name (A)", UniqueVariants.Pick([("Name (A)", -5), ("Name (B)", -5)]));
        Assert.Null(UniqueVariants.Pick([]));
    }
}
