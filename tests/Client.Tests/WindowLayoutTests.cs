using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using DualMod.AllTheCommands.Client.Foulborn;
using DualMod.AllTheCommands.Client.GmCommands;
using DualMod.AllTheCommands.Client.Ui;
using DualMod.AllTheCommands.Shared;
using Xunit;

namespace AllTheCommands.Client.Tests;

/// <summary>Holds the .ui files (tools/gen_ui.py) to the sizes the code uses, and every control inside its parent.</summary>
public sealed partial class WindowLayoutTests
{
    private sealed record Box(string Id, float X, float Y, float Width, float Height, Box? Parent, string Font = "", string Text = "");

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
            var box = new Box(p["id"], at[0], at[1], size[0], size[1], parents.Peek(), p.GetValueOrDefault("font", ""),
                p.GetValueOrDefault("text", "").Trim('"'));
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

    /// <summary>A 3.29 label too narrow for its text wraps it: "Searc / h" in 2.5.0.</summary>
    [Theory]
    [MemberData(nameof(Layouts))]
    public void Every_caption_fits_on_its_line(string name)
    {
        var narrow = new List<string>();
        foreach (string path in new[] { AllTheCommandsProtocol.PanelUiPath, AllTheCommandsProtocol.GmTabUiPath, AllTheCommandsProtocol.FoulbornTabUiPath })
            foreach (Box b in Read(Layout(name).Ui(path)).Where(b => b.Text.Length > 0 && b.Font.Length > 0))
                if (TextFit.LineWidth(b.Text, b.Font["Fonts.".Length..]) is var needed && needed > b.Width)
                    narrow.Add($"{b.Id}: \"{b.Text}\" needs {needed:0}, has {b.Width}");
        Assert.Empty(narrow);
    }

    /// <summary>Widths read off screenshots of the game: never less than what a text took, nor far more.</summary>
    [Theory]
    [InlineData("Item code", "SmallNormalSC", 115f)]
    [InlineData("Add to item", "SmallNormalSC", 137f)]
    [InlineData("name or /command", "SmallNormalSC", 231f)]
    [InlineData("Search", "NormalSC", 85f)]
    [InlineData("Category", "NormalSC", 118f)]
    [InlineData("CHOOSE A UNIQUE", "NormalSC", 237f)]
    [InlineData("0.0000951%", "NormalSC", 134f)]
    [InlineData("All The Commands", "LargeSC", 341f)]
    [InlineData("Badge of the Brotherhood", "Normal", 324f)]
    [InlineData("Amount", "NormalSC", 101f)]
    // Modifiers on the item card, where lines with many wide letters ran over the next one (2.8.0).
    [InlineData("Adds 1 to 80 Chaos Damage to Attacks", "Normal", 486f)]
    [InlineData("25% increased Movement Speed", "Normal", 399f)]
    [InlineData("Summoned Skeleton Warriors are", "Normal", 421f)]
    [InlineData("Permanent and Follow you", "Normal", 339f)]
    [InlineData("Summon Skeletons cannot Summon", "Normal", 456f)]
    [InlineData("T0 Ultra rare", "NormalSC", 177f)]
    [InlineData("T1 Very rare", "NormalSC", 159f)]
    [InlineData("Uncommon", "NormalSC", 149f)]
    [InlineData("T4 Common", "NormalSC", 153f)]
    [InlineData("T5 Junk", "NormalSC", 97f)]
    [InlineData("Divination", "NormalSC", 144f)]
    [InlineData("Cartography", "NormalSC", 168f)]
    [InlineData("Influencing", "NormalSC", 160f)]
    [InlineData("Incursion", "NormalSC", 131f)]
    [InlineData("106 cards", "SmallNormalSC", 110f)]
    [InlineData("than 1 Skeleton Warrior", "Normal", 299f)]
    [InlineData("Turn Free on to type and change modifiers", "SmallNormal", 479f)]
    public void Line_width_is_what_the_game_draws(string text, string font, float measured) =>
        Assert.InRange(TextFit.LineWidth(text, font), measured, measured * 1.2f);

    [Theory]
    [MemberData(nameof(Layouts))]
    public void Sibling_ids_are_unique(string name)
    {
        foreach (string path in new[] { AllTheCommandsProtocol.PanelUiPath, AllTheCommandsProtocol.GmTabUiPath, AllTheCommandsProtocol.FoulbornTabUiPath })
            foreach (var group in Read(Layout(name).Ui(path)).GroupBy(b => b.Parent))
                Assert.Equal(group.Count(), group.Select(b => b.Id).Distinct().Count());
    }

    /// <summary>A list made in code is centred in its host, so a host of another size shifts it.</summary>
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
        Is(panel, "all_the_commands_panel", at.Window, WindowLayout.WindowHeight);
        Is(panel, "tabs_host", at.Inner, WindowLayout.TabsHeight);
        for (int i = 0; i < TabStrip.Most; i++)
        {
            Is(panel, $"tab_page_{i}", at.Inner - 2 * TabStrip.PageInset, TabStrip.PageHeight);
            Assert.Contains(panel, b => b.Id == $"tab_{i}_button" && b.Height == TabStrip.ButtonHeight);
        }
        Is(panel, "status_label", at.StatusWidth, 34f);
        Is(panel, MainWindow.ListSwitch, MainWindow.ListSwitchWidth, MainWindow.ListSwitchHeight);
        Box lists = Assert.Single(panel, b => b.Id == MainWindow.ListSwitch), close = Assert.Single(panel, b => b.Id == "close_button");
        Assert.True(lists.X + lists.Width < close.X && lists.X > close.X - MainWindow.ListSwitchRoom);

        List<Box> gm = Read(at.Ui(AllTheCommandsProtocol.GmTabUiPath));
        Is(gm, "gm_tab_root", at.Tab, WindowLayout.TabHeight);
        Is(gm, "list_host", at.CommandList, GmCommandsTab.ListRows * Theme.TallRowHeight);
        Assert.Equal((24f, GmCommandsTab.ListTop), Assert.Single(gm.Where(b => b.Id == "list_host").Select(b => (b.X, b.Y))));
        Assert.Equal((24f, CommandDetailView.SuggestionsTop), Assert.Single(gm.Where(b => b.Id == "suggestions_host").Select(b => (b.X, b.Y))));
        Is(gm, "detail_title", at.DetailWidth, 50f);
        Is(gm, "detail_panel", at.DetailWidth + 48f, DetailFlow.PanelHeight);
        Is(gm, "param_row_0", at.DetailWidth, DetailFlow.ParameterRow);
        Is(gm, "param_choice_host_0", at.ParamWidth, DetailFlow.ComboHeight);
        Is(gm, "param_switch_0", at.ParamWidth, DetailFlow.EditorHeight);
        Is(gm, "param_input_0_edge", at.ParamWidth, DetailFlow.EditorHeight);
        Is(gm, "suggestions_host", at.SuggestionList, CommandDetailView.SuggestionRows * Theme.TallRowHeight);
        Is(gm, "suggestions_source_host", at.SideWidth, DetailFlow.ComboHeight);
        Is(gm, "suggestions_filter_host", at.SideWidth, DetailFlow.ComboHeight);
        Is(gm, "quick_host", at.SuggestionList, CommandDetailView.QuickListRows * Theme.TallRowHeight);
        Is(gm, "roll_label_0", at.DetailWidth - 96f, 36f);
        Is(gm, "line_well", at.DetailWidth, DetailFlow.Well);
        Is(gm, "preview_panel", at.DetailWidth, DetailFlow.TallPreview);
        Is(gm, "result_bar_ok", at.DetailWidth, DetailFlow.Bar);
        Is(gm, "cmd_prev_button", at.CommandPager.Each, at.CommandPager.Height);
        Is(gm, "sugg_prev_button", at.SuggestionPager.Each, at.SuggestionPager.Height);

        List<Box> items = Read(at.Ui(AllTheCommandsProtocol.FoulbornTabUiPath));
        Is(items, "source_title", at.SourceWidth - StepBadge.TitleRoom, 34f);
        Is(items, "source_list_host", at.SourceList, SourceSelector.PageSize * Theme.TallRowHeight);
        Is(items, "browser_list_host", at.ModifierList, AffixBrowser.PageSize * Theme.ModifierRowHeight);
        Is(items, "editor_list_host", at.ModifierList, SelectedAffixEditor.Rows * Theme.ModifierRowHeight);
        Is(items, "preview_header", at.CardWidth, ItemCardFlow.Header);
        Is(items, "preview_panel", at.PreviewWidth + 48f, WindowLayout.PanelHeight);
        Is(items, "props_group", at.PreviewWidth, ItemCardFlow.PropertiesHeight);
        Is(items, "custom_group", at.PreviewWidth, ItemCardFlow.CustomHeight(free: true));
        Is(items, "preview_status", at.PreviewWidth, 48f);
        Is(items, "generate_result_ok", at.PreviewWidth, 48f);
        Is(items, "rarity_host", at.PreviewHalf, DropList.Height);
        Is(items, "preset_host", at.PresetList, DropList.Height);
        Is(items, "source_prev_button", at.SourcePager.Each, at.SourcePager.Height);
        Is(items, "browser_prev_button", at.BrowserPager.Each, at.BrowserPager.Height);
        Is(items, "browser_panel", at.BrowserPager.ParentWidth, at.BrowserPager.ParentHeight);
        Is(items, "editor_panel", at.BrowserPager.ParentWidth, SlotRow.PanelHeight);
        Is(items, "free_switch", at.FreeSwitch, 48f);
        Is(items, "view_switch", WindowLayout.ViewSwitch, WindowLayout.ViewSwitchHeight);
        Is(items, "browser_hint", at.BrowserHint(besideSwitch: false), 34f);
        Is(items, "crucible_slots_host", at.ModifierList, CrucibleItems.Slots * Theme.ModifierRowHeight);
        Is(items, "crucible_list_host", at.ModifierList, CrucibleView.PageSize * Theme.ModifierRowHeight);
        Is(items, "crucible_prev_button", at.CruciblePager.Each, at.CruciblePager.Height);
        Is(items, "crucible_panel", at.CruciblePager.ParentWidth, at.CruciblePager.ParentHeight);
        foreach (string host in new[] { "pool_host", "side_host", "tag_host" })
            Is(items, host, at.FilterWidth, DropList.Height);
    }

    /// <summary>The three columns of GM Commands fill the tab, 18 units apart, under the toolbar; Execute is where DetailFlow ends.</summary>
    [Theory]
    [MemberData(nameof(Layouts))]
    public void Gm_commands_fills_the_tab_with_three_columns(string name)
    {
        WindowLayout at = Layout(name);
        List<Box> gm = Read(at.Ui(AllTheCommandsProtocol.GmTabUiPath));
        Box One(string id) => Assert.Single(gm, b => b.Id == id);
        Box toolbar = One("toolbar"), list = One("list_panel"), detail = One("detail_panel"), suggestions = One("suggestions_card"), quick = One("quick_card");
        Assert.Equal(toolbar.Y + toolbar.Height + 18f, list.Y);
        Assert.Equal(list.X + list.Width + 18f, detail.X);
        Assert.Equal(detail.X + detail.Width + 18f, suggestions.X);
        Assert.Equal(at.Tab, suggestions.X + suggestions.Width);
        Assert.All(new[] { list, detail, suggestions }, b => Assert.Equal(WindowLayout.TabHeight, b.Y + b.Height));
        Assert.Equal((suggestions.X, suggestions.Y, suggestions.Width, suggestions.Height), (quick.X, quick.Y, quick.Width, quick.Height));
        Assert.Equal(DetailFlow.ExecuteTop, One("execute_button").Y);
        Assert.Equal((at.CommandPager.X, at.CommandPager.Y), (One("cmd_prev_button").X, One("cmd_prev_button").Y));
        Assert.Equal((at.SuggestionPager.X, at.SuggestionPager.Y), (One("sugg_prev_button").X, One("sugg_prev_button").Y));
        Assert.DoesNotContain(gm, b => b.Id.StartsWith("console", StringComparison.Ordinal));
    }

    /// <summary>The Item Creator's columns fill the tab as GM Commands' do, and nothing in a panel overlaps its pager.</summary>
    [Theory]
    [MemberData(nameof(Layouts))]
    public void Item_creator_fills_the_tab_with_three_columns(string name)
    {
        WindowLayout at = Layout(name);
        List<Box> items = Read(at.Ui(AllTheCommandsProtocol.FoulbornTabUiPath));
        Box One(string id) => Assert.Single(items, b => b.Id == id);
        Box toolbar = One("toolbar"), source = One("source_panel"), browser = One("browser_panel"), editor = One("editor_panel"), preview = One("preview_panel");
        Assert.Equal(toolbar.Y + toolbar.Height + 18f, source.Y);
        Assert.Equal(source.X + source.Width + 18f, browser.X);
        Assert.Equal((browser.X, browser.Width, browser.Y + browser.Height + 18f), (editor.X, editor.Width, editor.Y));
        Assert.Equal(browser.X + browser.Width + 18f, preview.X);
        Assert.Equal(at.Tab, preview.X + preview.Width);
        Assert.All(new[] { source, editor, preview }, b => Assert.Equal(WindowLayout.TabHeight, b.Y + b.Height));
        Assert.Equal((at.SourcePager.X, at.SourcePager.Y), (One("source_prev_button").X, One("source_prev_button").Y));
        Assert.Equal((at.BrowserPager.X, at.BrowserPager.Y), (One("browser_prev_button").X, One("browser_prev_button").Y));
        Assert.True(at.BrowserPager.Left(PagerView.Buttons + 1, PagerView.Buttons + 2) + at.BrowserPager.Each <= One("browser_add_button").X);
        Assert.Equal(ItemCardFlow.PropertiesTop(free: false), One("props_group").Y);
        Assert.Equal((ItemCardFlow.Left(at), ItemCardFlow.Top), (One("preview_header").X, One("preview_header").Y));
        // Siblings of a panel do not overlap (a hidden twin, a border behind a box and the item card aside).
        Box crucible = One("crucible_panel");
        foreach (Box panel in new[] { toolbar, source, browser, editor, crucible })
        {
            var own = items.Where(b => b.Parent == panel && !b.Id.EndsWith("_edge", StringComparison.Ordinal) && !b.Id.Contains("badge", StringComparison.Ordinal)
                && !b.Id.StartsWith("slot", StringComparison.Ordinal) && !b.Id.Contains("_page_", StringComparison.Ordinal)
                && !b.Id.EndsWith("_placeholder", StringComparison.Ordinal) && !b.Id.EndsWith("next_button", StringComparison.Ordinal)).ToList();
            foreach (Box a in own)
                foreach (Box b in own.Where(b => b != a))
                    Assert.False(a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height, $"{a.Id} overlaps {b.Id}");
        }
    }

    /// <summary>Free mode's flags side by side, and Reset, Refresh and Sockets under them, each as wide as its caption needs.</summary>
    [Theory]
    [MemberData(nameof(Layouts))]
    public void The_item_flags_and_the_buttons_under_them_fit_their_rows(string name)
    {
        WindowLayout at = Layout(name);
        List<Box> items = Read(at.Ui(AllTheCommandsProtocol.FoulbornTabUiPath));
        foreach (string[] ids in new[] { new[] { "vestigial_button", "foulborn_button", "mirrored_button" }, ["reset_button", "preview_refresh_button", "sockets_button"] })
        {
            var row = ids.Select(id => Assert.Single(items, b => b.Id == id)).ToList();
            Assert.Equal(24f, row[0].X);
            Assert.All(row, b => Assert.Equal(row[0].Y, b.Y));
            for (int i = 1; i < row.Count; i++) Assert.Equal(row[i - 1].X + row[i - 1].Width + 8f, row[i].X);
            Assert.InRange(row[^1].X + row[^1].Width, 24f + at.PreviewWidth - 2f, 24f + at.PreviewWidth);
        }
        foreach (var (id, caption) in new[] { ("vestigial_button", "Vestigial: yes"), ("foulborn_button", "Foulborn: auto"), ("mirrored_button", "Mirrored: yes") })
            Assert.True(TextFit.LineWidth(caption, "SmallNormalSC") <= items.Single(b => b.Id == id).Width,
                $"{caption}: {TextFit.LineWidth(caption, "SmallNormalSC")} in {items.Single(b => b.Id == id).Width}");
    }

    /// <summary>The Crucible view lies over the browser and the editor, and the switch to it over the title row of either:
    /// clear of the titles, the hint beside it, the line under them and the filters.</summary>
    [Theory]
    [MemberData(nameof(Layouts))]
    public void The_view_switch_fits_in_the_title_row_of_both_views(string name)
    {
        WindowLayout at = Layout(name);
        List<Box> items = Read(at.Ui(AllTheCommandsProtocol.FoulbornTabUiPath));
        Box One(string id) => Assert.Single(items, b => b.Id == id);
        Box browser = One("browser_panel"), editor = One("editor_panel"), crucible = One("crucible_panel"), view = One("view_switch");
        Assert.Equal((browser.X, browser.Y, browser.Width, editor.Y + editor.Height), (crucible.X, crucible.Y, crucible.Width, crucible.Y + crucible.Height));
        Assert.Same(browser.Parent, view.Parent);
        Assert.Equal(browser.X + 24f + at.ModifierWidth, view.X + view.Width);
        float left = view.X - browser.X, bottom = view.Y + view.Height - browser.Y;
        Assert.True(WindowLayout.BrowserHintLeft + at.BrowserHint(besideSwitch: true) < left);
        Assert.True(WindowLayout.BrowserHintLeft >= One("browser_title").X + TextFit.LineWidth("Add modifiers", "NormalSC"));
        Assert.True(One("crucible_title").X + One("crucible_title").Width < left);
        Assert.All(new[] { "browser_title_rule", "pool_host", "crucible_title_rule", "crucible_slots_host" }, id => Assert.True(One(id).Y > bottom, id));
        // The longest of what stands beside the switch, "Item level 100", is whole.
        Assert.True(TextFit.LineWidth("Item level 100", "SmallNormalSC") <= at.BrowserHint(besideSwitch: true));
        Assert.True(TextFit.LineWidth("Crucible 5/5", "SmallNormalSC") <= view.Width / 2f);
        Assert.Equal((at.CruciblePager.X, at.CruciblePager.Y), (One("crucible_prev_button").X, One("crucible_prev_button").Y));
    }

    [Fact]
    public void Modifier_and_card_rows_have_what_the_lists_fill()
    {
        List<Box> modifier = Read(AllTheCommandsProtocol.ListRowModifierUiPath), card = Read(AllTheCommandsProtocol.ListRowCardUiPath);
        Assert.Equal(Theme.ModifierRowHeight, modifier.Single(b => b.Id == "row_root").Height);
        Assert.Equal(ItemCardFlow.Row, card.Single(b => b.Id == "row_root").Height);
        foreach (string id in new[] { "row_button", "row_highlight", "row_bar", "row_line", "row_label", "row_note" })
            Assert.Contains(modifier, b => b.Id == id);
        foreach (string id in new[] { "row_button", "row_label", "row_caps", "row_rule" })
            Assert.Contains(card, b => b.Id == id);
    }

    [Fact]
    public void Tall_rows_have_the_list_s_row_height()
    {
        List<Box> row = Read(AllTheCommandsProtocol.ListRowTallUiPath);
        Assert.Equal(Theme.TallRowHeight, row.Single(b => b.Id == "row_root").Height);
        Assert.Equal(ScrollingList.IconSize, row.Single(b => b.Id == "row_icon").Width);
        foreach (string id in new[] { "row_button", "row_highlight", "row_line", "row_label", "row_header", "row_note" })
            Assert.Contains(row, b => b.Id == id);
    }

    /// <summary>A line one unit thick is under a pixel at most resolutions: where it fell between two it was not drawn.</summary>
    [Fact]
    public void No_line_or_border_is_a_single_unit_thick()
    {
        string folder = Path.Combine(Client(), "Metadata", "UI", "Mods", "all-the-commands");
        foreach (string file in Directory.GetFiles(folder, "*.ui"))
        {
            string text = File.ReadAllText(file);
            Assert.DoesNotMatch(@"pixel_border_colour = (?!argb\( 0, 0, 0, 0 \))", text);
            Assert.DoesNotMatch(@"\bsize = (1, \d+|\d+, 1);", text);
        }
    }

    [Theory]
    [MemberData(nameof(Layouts))]
    public void Text_boxes_sit_inside_their_border(string name)
    {
        foreach (string path in new[] { AllTheCommandsProtocol.GmTabUiPath, AllTheCommandsProtocol.FoulbornTabUiPath })
        {
            List<Box> all = Read(Layout(name).Ui(path));
            foreach (Box edge in all.Where(b => b.Id.EndsWith("_edge", StringComparison.Ordinal)))
                if (all.SingleOrDefault(b => b.Parent == edge.Parent && b.Id == edge.Id[..^"_edge".Length]) is { } box)
                    Assert.Equal((edge.X + BoxEdge.Inset, edge.Y + BoxEdge.Line, edge.Width - 2 * BoxEdge.Inset, edge.Height - 2 * BoxEdge.Line),
                        (box.X, box.Y, box.Width, box.Height));
        }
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
