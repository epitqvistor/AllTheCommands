using DualMod.AllTheCommands.Client.Foulborn;
using Xunit;

namespace AllTheCommands.Client.Tests;

public sealed class SocketInputTests
{
    static string? Read(string text) => SocketInput.Read(text, out _);

    [Fact]
    public void Empty_text_means_the_bases_own_sockets()
    {
        Assert.Equal("", SocketInput.Read("", out string? error));
        Assert.Null(error);
        Assert.Equal("", Read("   "));
    }

    [Fact]
    public void Letters_are_upper_cased_and_words_get_one_space() => Assert.Equal("RRGB BB", Read("rrgb  bb "));

    [Fact]
    public void Dashes_link_as_in_the_sockets_command()
    {
        Assert.Equal("RRGB", Read("R-R-G-B"));
        Assert.Equal("RRGB B", Read("RRG-B B"));
    }

    [Fact]
    public void Abyss_and_delve_sockets_are_letters_too() => Assert.Equal("A D", Read("A D"));

    [Fact]
    public void Seven_sockets_are_refused()
    {
        Assert.Null(SocketInput.Read("RRGGBBW", out string? error));
        Assert.Contains("at most 6", error);
    }

    [Fact]
    public void Another_letter_is_refused_by_name()
    {
        Assert.Null(SocketInput.Read("RRX", out string? error));
        Assert.Contains("'X'", error);
        Assert.Contains("R G B W A D", error);
    }

    [Fact]
    public void The_box_is_written_only_when_the_drafts_sockets_change()
    {
        // The box starts empty, as an empty draft; text the player is typing is not the draft's, so an unrelated
        // redraw (a settled item level) must not write over it.
        var shown = new ShownValue();
        Assert.False(shown.Changed(""));
        Assert.True(shown.Changed("RRGB"));
        Assert.False(shown.Changed("RRGB"));
        Assert.True(shown.Changed(""));
    }
}
