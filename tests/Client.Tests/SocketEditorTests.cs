using System.Runtime.CompilerServices;
using DualMod.AllTheCommands.Client.Foulborn;
using Xunit;

namespace AllTheCommands.Client.Tests;

public sealed class SocketEditorTests
{
    private static SocketEditor Parse(string text)
    {
        Assert.True(SocketEditor.TryParse(text, out var editor, out string? error), error);
        return editor;
    }

    [Fact]
    public void Parse_and_format_round_trip() => Assert.Equal("RRG B A", Parse("RRG B A").Format());

    [Fact]
    public void Parse_normalises_case_and_spaces() => Assert.Equal("RRG A", Parse("  rrg   a ").Format());

    [Fact]
    public void Parse_unlinks_abyssal_sockets()
    {
        Assert.Equal("R A", Parse("RA").Format());
        Assert.Equal("A A", Parse("AA").Format());
        Assert.Equal("R A G", Parse("RAG").Format());
    }

    [Theory]
    [InlineData("RRGGBBW", "at most 6")]
    [InlineData("RX", "'X'")]
    public void Parse_refuses_bad_text(string text, string inError)
    {
        Assert.False(SocketEditor.TryParse(text, out _, out string? error));
        Assert.Contains(inError, error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Empty_text_is_the_base_default() => Assert.Equal("", Parse("").Format());

    [Fact]
    public void Click_cycles_the_colours()
    {
        var editor = SocketEditor.Empty.Click(0);
        Assert.Equal("R", editor.Format());
        foreach (string want in new[] { "G", "B", "W", "A", "" })
        {
            editor = editor.Click(0);
            Assert.Equal(want, editor.Format());
        }
    }

    [Fact]
    public void Click_past_the_next_socket_is_ignored() => Assert.Equal("", SocketEditor.Empty.Click(2).Format());

    [Fact]
    public void Emptying_a_socket_empties_the_ones_after_it()
    {
        // Socket 1: G, B, W, A, then empty, which drops socket 2 too.
        var editor = Parse("RR A").Click(1).Click(1).Click(1).Click(1).Click(1);
        Assert.Equal("R", editor.Format());
    }

    [Fact]
    public void Click_on_delve_empties_it() => Assert.Equal("R", Parse("R D").Click(1).Format());

    [Fact]
    public void A_socket_turning_abyssal_drops_its_links()
    {
        var editor = Parse("RWB").Click(1);
        Assert.Equal("R A B", editor.Format());
        Assert.False(editor.CanLink(0));
        Assert.False(editor.CanLink(1));
    }

    [Fact]
    public void Links_toggle_between_ordinary_sockets()
    {
        var editor = Parse("R G");
        Assert.True(editor.CanLink(0));
        Assert.Equal("RG", editor.ToggleLink(0).Format());
        Assert.Equal("R G", editor.ToggleLink(0).ToggleLink(0).Format());
        Assert.False(editor.CanLink(1));
        Assert.Equal("R G", editor.ToggleLink(1).Format());
    }

    [Fact]
    public void A_new_socket_starts_unlinked() => Assert.Equal("RG R", Parse("RG").Click(2).Format());

    [Fact]
    public void No_seventh_socket() => Assert.Equal("RRRRRR", Parse("RRRRRR").Click(6).Format());

    [Fact]
    public void Parse_accepts_hyphens_as_the_server_does()
    {
        Assert.Equal("RGB", Parse("R-G-B").Format());
        Assert.Equal("RG B", Parse("r-g b").Format());
    }

    [Theory]
    [InlineData("", "Sockets: base", true)]
    [InlineData("rrg  a", "Sockets: RRG A", true)]
    [InlineData("R-G-B", "Sockets: RGB", true)]
    [InlineData("RRGGBBW", "Sockets: RRGGBBW", false)]   // the server refuses it: shown as written, not as base
    [InlineData("R-X", "Sockets: R-X", false)]
    [InlineData("RA", "Sockets: RA", false)]             // the server links R to A: shown as written
    public void Caption_shows_what_the_draft_holds(string layout, string caption, bool exact)
    {
        Assert.Equal(caption, SocketEditor.Caption(layout, out bool isExact));
        Assert.Equal(exact, isExact);
    }

    private static string Repo([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "..", "..");

    [Theory]
    [InlineData("FoulbornTab.ui")]
    [InlineData("FoulbornTabCompact.ui")]
    public void The_layout_has_the_socket_popup(string file)
    {
        string ui = File.ReadAllText(Path.Combine(Repo(), "client", "Metadata", "UI", "Mods", "all-the-commands", file));
        foreach (string id in new[] { "sockets_button", "socket_popup", "socket_5_letter", "link_4_on_button", "link_4_off_button",
                                      "socket_text_box", "socket_use_button", "socket_base_button", "socket_close_button", "socket_error" })
            Assert.Contains($"id = {id};", ui);
        Assert.DoesNotContain("max_length", ui);
        Assert.DoesNotContain("id = socket_0_button;", ui);
    }

    /// <summary>Each socket's orbs are the game's own item socket of their colour (and gen_ui_art.py's empty one), so the one
    /// SocketPicker shows looks like the item's; a link is the game's own, an unlinked gap our dot.</summary>
    [Theory]
    [InlineData("FoulbornTab.ui")]
    [InlineData("FoulbornTabCompact.ui")]
    public void Every_orb_and_bar_is_drawn_from_its_own_sprite(string file)
    {
        string ui = File.ReadAllText(Path.Combine(Repo(), "client", "Metadata", "UI", "Mods", "all-the-commands", file)).Replace("\r", "");
        string Images(string id)
        {
            int at = ui.IndexOf($"id = {id};", StringComparison.Ordinal);
            Assert.True(at >= 0, id);
            return ui[at..ui.IndexOf("end", at, StringComparison.Ordinal)];
        }
        const string Own = "Art/2DArt/UIImages/Mods/all-the-commands/";
        const string Game = "Art/2DArt/UIImages/InGame/";
        var stock = new Dictionary<char, string>
        {
            ['R'] = "ItemsSocketRed", ['G'] = "ItemsSocketGreen", ['B'] = "ItemsSocketBlue", ['W'] = "ItemsSocketWhite",
            ['A'] = "AbyssSocket", ['D'] = "DelveSocket",
        };
        for (int i = 0; i < SocketEditor.Most; i++)
        {
            foreach (char colour in SocketPicker.Orbs)
                Assert.Contains(colour == 'E' ? $"normal_image = \"{Own}SocketENormal\";" : $"normal_image = \"{Game}{stock[colour]}\";",
                    Images($"socket_{i}_{colour}_button"));
            if (i == SocketEditor.Most - 1) continue;
            Assert.Contains($"hover_image = \"{Game}ItemsSocketConnection\";", Images($"link_{i}_on_button"));
            Assert.Contains($"pressed_image = \"{Own}LinkOffPressed\";", Images($"link_{i}_off_button"));
            // The link is drawn over the sockets it joins: after the last orb.
            Assert.True(ui.IndexOf($"id = link_{i}_on_button;", StringComparison.Ordinal)
                        > ui.IndexOf("id = socket_5_E_button;", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Each_socket_shows_its_colour_then_one_empty_orb()
    {
        SocketEditor editor = Parse("RG A");
        Assert.Equal(['R', 'G', 'A', 'E', null, null], Enumerable.Range(0, SocketEditor.Most).Select(i => SocketPicker.OrbOf(editor, i)));
        Assert.Equal('E', SocketPicker.OrbOf(SocketEditor.Empty, 0));
        Assert.Equal('R', SocketPicker.OrbOf(Parse("RRRRRR"), 5));    // six filled: no empty orb after them
    }
}
