using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace AllTheCommands.Client.Tests;

/// <summary>
/// The window's own images (tools/gen_ui_art.py): a .ui names a sprite, mod.json says where it is on the texture, and the
/// texture ships with the mod. A name that is wrong in any of them draws nothing in the game, with no error.
/// </summary>
public sealed partial class TextureTests
{
    private const string Own = "Art/2DArt/UIImages/Mods/all-the-commands/";

    private sealed record Sprite(string Name, string Texture, int X1, int Y1, int X2, int Y2);

    private static string Repo([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "..", "..");

    private static IEnumerable<(string File, string Text)> Ui() =>
        Directory.GetFiles(Path.Combine(Repo(), "client", "Metadata", "UI", "Mods", "all-the-commands"), "*.ui")
            .Select(f => (Path.GetFileName(f), File.ReadAllText(f).Replace("\r", "")));

    private static JsonElement NativeClient() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(Repo(), "mod.json"))).RootElement.GetProperty("nativeClient");

    private static List<Sprite> Sprites() => !NativeClient().TryGetProperty("spritePatches", out JsonElement list) ? [] :
        [.. list.EnumerateArray().Select(s => new Sprite(s.GetProperty("name").GetString()!, s.GetProperty("texture").GetString()!,
            s.GetProperty("x1").GetInt32(), s.GetProperty("y1").GetInt32(), s.GetProperty("x2").GetInt32(), s.GetProperty("y2").GetInt32()))];

    [GeneratedRegex("\"(Art/2DArt/UIImages/Mods/[^\"]+)\"")]
    private static partial Regex OwnImage();

    /// <summary>A button with a caption: its type, its id and its properties up to its first child.</summary>
    [GeneratedRegex(@"begin (\w+)\n\s*id = (\w+_button);\n((?:(?!\s*begin |\s*end\b).*\n)*)")]
    private static partial Regex ButtonBlock();

    [Fact]
    public void EveryOwnImage_IsDeclared_AndEveryDeclaredOneIsUsed()
    {
        var used = Ui().SelectMany(u => OwnImage().Matches(u.Text)).Select(m => m.Groups[1].Value).Distinct().Order().ToList();
        Assert.NotEmpty(used);
        Assert.Equal(Sprites().Select(s => s.Name).Order().ToList(), used);
        Assert.All(used, name => Assert.StartsWith(Own, name));
    }

    [Fact]
    public void Sprites_LieOnATextureThatShips()
    {
        var overlays = NativeClient().GetProperty("overlays").EnumerateArray().Select(o => o.GetString()!).ToHashSet();
        foreach (string texture in Sprites().Select(s => s.Texture).Distinct())
        {
            Assert.Contains(texture, overlays);
            Assert.Contains(texture + ".header", overlays);
            Assert.True(File.Exists(Path.Combine(Repo(), "client", texture + ".header")));
            byte[] dds = File.ReadAllBytes(Path.Combine(Repo(), "client", texture));
            int height = BitConverter.ToInt32(dds, 12), width = BitConverter.ToInt32(dds, 16);
            Assert.All(Sprites().Where(s => s.Texture == texture), s =>
                Assert.True(s.X1 >= 0 && s.Y1 >= 0 && s.X1 <= s.X2 && s.Y1 <= s.Y2 && s.X2 < width && s.Y2 < height, s.Name));
        }
    }

    [Theory]
    [InlineData("GmCommandsTab.ui", "execute_button", "Primary")]
    [InlineData("GmCommandsTabCompact.ui", "execute_button", "Primary")]
    [InlineData("FoulbornTab.ui", "generate_button", "Primary")]
    [InlineData("FoulbornTabCompact.ui", "generate_button", "Primary")]
    [InlineData("GmCommandsTab.ui", "clear_search_button", "Button")]
    [InlineData("FoulbornTab.ui", "preset_save_button", "Button")]
    [InlineData("FoulbornTab.ui", "sockets_button", "Button")]
    [InlineData("FoulbornTabCompact.ui", "socket_use_button", "Button")]
    [InlineData("Panel.ui", "close_button", "Close")]
    [InlineData("PanelCompact.ui", "close_button", "Close")]
    public void Buttons_HaveANormalHoverAndPressedImage(string file, string id, string art)
    {
        Match button = ButtonBlock().Matches(Ui().Single(u => u.File == file).Text).Single(m => m.Groups[2].Value == id);
        Assert.Equal("Button", button.Groups[1].Value);
        string properties = button.Groups[3].Value;
        Assert.Contains("draw_mode = DrawModeStretched;", properties);
        Assert.Contains($"normal_image = \"{Own}{art}Normal\";", properties);
        Assert.Contains($"hover_image = \"{Own}{art}Hover\";", properties);
        Assert.Contains($"pressed_image = \"{Own}{art}Pressed\";", properties);
    }

    /// <summary>The order the game reads a frame in: top left, top, top right, left, right, bottom left, bottom, bottom right.</summary>
    [Theory]
    [InlineData("Panel.ui")]
    [InlineData("PanelCompact.ui")]
    public void TheWindow_HasAFrameOfEightPieces(string file)
    {
        string text = Ui().Single(u => u.File == file).Text;
        string pieces = Regex.Match(text, @"border = normal,([^;]+);").Groups[1].Value;
        Assert.Equal(["TopLeft", "Top", "TopRight", "Left", "Right", "BottomLeft", "Bottom", "BottomRight"],
            OwnImage().Matches(pieces).Select(m => m.Groups[1].Value[(Own.Length + "Border".Length)..]));
        Assert.Contains("border_position = outside;", text);
    }

    /// <summary>No stock .ui gives one control both, so which of them the game would draw is not known; keep to one.</summary>
    [Fact]
    public void NoControl_HasBothAnImageAndAColourBehindIt()
    {
        var both = Ui().SelectMany(u => Regex.Split(u.Text, @"\n\s*begin ").Skip(1)
            .Select(block => Regex.Split(block, @"\n\s*end\b")[0])
            .Where(block => block.Contains("background = ") && block.Contains("background_colour = "))
            .Select(block => $"{u.File}: {Regex.Match(block, @"id = (\w+)").Groups[1].Value}"));
        Assert.Empty(both);
    }
}
