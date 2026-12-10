using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using DualMod.AllTheCommands.Client.Ui;
using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Client.Tests;

/// <summary>Holds the .ui files (tools/gen_ui.py) to the sizes the code uses, and every control inside its parent.</summary>
public sealed partial class WindowLayoutTests
{
    private sealed record Box(string Id, float X, float Y, float Width, float Height, Box? Parent);

    public static TheoryData<string> Layouts => new("Wide", "Compact");

    private static WindowLayout Layout(string name) => name == "Wide" ? WindowLayout.Wide : WindowLayout.Compact;

    [GeneratedRegex(@"^(\w+) = (.+);$")]
    private static partial Regex Property();

    private static string Client([CallerFilePath] string here = "") =>
        Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "client");

    private static List<Box> Read(string uiPath)
    {
        var boxes = new List<Box>();
        var open = new Stack<Dictionary<string, string>>();
        var parents = new Stack<Box?>();
        parents.Push(null);
        bool pushed = true;

        void Flush()
        {
            if (pushed) return;
            pushed = true;
            Dictionary<string, string> p = open.Peek();
            float[] Pair(string key) => p.TryGetValue(key, out string? v) && v.Contains(',')
                ? [.. v.Split(',').Select(n => float.Parse(n, CultureInfo.InvariantCulture))] : [0f, 0f];
            float[] at = Pair("location"), size = Pair("size");
            var box = new Box(p["id"], at[0], at[1], size[0], size[1], parents.Peek());
            boxes.Add(box);
            parents.Push(box);
        }

        foreach (string line in File.ReadLines(Path.Combine(Client(), uiPath)).Select(l => l.Trim()))
        {
            if (line.StartsWith("begin ", StringComparison.Ordinal)) { Flush(); open.Push([]); pushed = false; }
            else if (line == "end") { Flush(); open.Pop(); parents.Pop(); }
            else if (open.Count > 0 && !pushed && Property().Match(line) is { Success: true } m)
            {
                // "size = ..." only, not auto_size/min_size
                open.Peek()[m.Groups[1].Value] = m.Groups[2].Value;
            }
        }
        Assert.Empty(open);
        return boxes;
    }

    [Theory]
    [MemberData(nameof(Layouts))]
    public void Every_control_is_inside_its_parent(string name)
    {
        foreach (string path in new[] { AllTheCommandsProtocol.GmTabUiPath, AllTheCommandsProtocol.FoulbornTabUiPath })
            foreach (Box b in Read(Layout(name).Ui(path)).Where(b => b.Parent is not null))
                Assert.True(b.X >= 0 && b.Y >= 0 && b.Width > 0 && b.Height > 0
                    && b.X + b.Width <= b.Parent!.Width && b.Y + b.Height <= b.Parent.Height, $"{path}: {b.Id} leaves {b.Parent!.Id}");
    }

    [Theory]
    [MemberData(nameof(Layouts))]
    public void Sibling_ids_are_unique(string name)
    {
        foreach (string path in new[] { AllTheCommandsProtocol.PanelUiPath, AllTheCommandsProtocol.GmTabUiPath, AllTheCommandsProtocol.FoulbornTabUiPath })
            foreach (var group in Read(Layout(name).Ui(path)).GroupBy(b => b.Parent))
                Assert.Equal(group.Count(), group.Select(b => b.Id).Distinct().Count());
    }

    /// <summary>A list or combo made in code is centred in its host, so a host of another size shifts it.</summary>
    [Theory]
    [MemberData(nameof(Layouts))]
    public void Hosts_are_the_size_the_code_gives_what_it_makes_in_them(string name)
    {
        WindowLayout at = Layout(name);
        void Is(List<Box> file, string id, float width, float height)
        {
            Box b = Assert.Single(file, b => b.Id == id);
            Assert.True(Math.Abs(b.Width - width) < 0.6f && b.Height == height, $"{id} is {b.Width}x{b.Height}, not {width}x{height}");
        }

        List<Box> panel = Read(at.Ui(AllTheCommandsProtocol.PanelUiPath));
        Is(panel, "all_the_commands_panel", at.Window, 1440f);
        Is(panel, "tabs_host", at.Inner, WindowLayout.TabsHeight);
        Is(panel, "status_label", at.StatusWidth, 34f);

        List<Box> gm = Read(at.Ui(AllTheCommandsProtocol.GmTabUiPath));
        Is(gm, "gm_tab_root", at.Tab, WindowLayout.TabHeight);
        Is(gm, "list_host", at.CommandList, 31 * Theme.RowHeight);
        Is(gm, "detail_title", at.DetailWidth, 44f);
        Is(gm, "param_choice_host_0", at.ParamWidth, 36f);
        Is(gm, "suggestions_host", at.ParamWidth - 8f, 20 * Theme.RowHeight);
        Is(gm, "roll_label_0", at.ParamWidth - 96f, 36f);

        List<Box> items = Read(at.Ui(AllTheCommandsProtocol.FoulbornTabUiPath));
        Is(items, "source_title", at.SourceWidth, 32f);
        Is(items, "source_list_host", at.SourceList, 24 * Theme.RowHeight);
        Is(items, "browser_list_host", at.ModifierList, 12 * Theme.RowHeight);
        Is(items, "editor_list_host", at.ModifierList, 8 * Theme.RowHeight);
        Is(items, "preview_list_host", at.PreviewList, 15 * Theme.RowHeight);
        Is(items, "preview_status", at.PreviewWidth, 34f);
        Is(items, "rarity_host", at.PreviewHalf, 36f);
        Is(items, "preset_host", at.PresetList, 36f);
        foreach (string host in new[] { "pool_host", "side_host", "tag_host" })
            Is(items, host, at.FilterWidth, 36f);
    }

    [Theory]
    [InlineData(2844f, "Wide")] // 16:9
    [InlineData(2560f, "Wide")] // 16:10
    [InlineData(2133f, "Compact")] // 4:3
    [InlineData(2000f, "Compact")] // 5:4
    public void The_window_fits_the_screen(float screenWidth, string expected)
    {
        Assert.Same(Layout(expected), WindowLayout.For(screenWidth));
        Assert.True(WindowLayout.For(screenWidth).Window <= screenWidth);
    }
}
