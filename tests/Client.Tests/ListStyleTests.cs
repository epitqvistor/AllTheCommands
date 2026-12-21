using DualMod.AllTheCommands.Client.Foulborn;
using DualMod.AllTheCommands.Client.GmCommands;
using DualMod.AllTheCommands.Client.Ui;
using DualMod.AllTheCommands.Shared;
using Xunit;

namespace DualMod.AllTheCommands.Client.Tests;

public sealed class ListStyleTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "atc-lists-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_folder, "lists.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void Pages_until_chosen() => Assert.False(new ListStyle(FilePath).Scrolls);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_choice_is_kept(bool scrolls)
    {
        Assert.True(new ListStyle(FilePath).Choose(!scrolls));
        Assert.True(new ListStyle(FilePath).Choose(scrolls));
        Assert.Equal(scrolls, new ListStyle(FilePath).Scrolls);
    }

    [Fact]
    public void An_unreadable_file_means_pages_and_can_be_replaced()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(FilePath, "not json");
        var style = new ListStyle(FilePath);
        Assert.False(style.Scrolls);
        Assert.True(style.Choose(true));
        Assert.True(new ListStyle(FilePath).Scrolls);
    }

    [Fact]
    public void A_choice_that_cannot_be_saved_still_counts_in_this_session()
    {
        Directory.CreateDirectory(FilePath); // a folder where the file should be
        var style = new ListStyle(FilePath);
        Assert.False(style.Choose(true));
        Assert.True(style.Scrolls);
        Assert.NotNull(style.LastError);
    }

    /// <summary>The server cuts a longer page, and the next one would then skip entries.</summary>
    [Fact]
    public void A_scrolled_page_is_one_the_server_sends_whole() =>
        Assert.InRange(ListStyle.ServerPage, SourceSelector.PageSize, FoulbornProtocol.MaxPageSize);

    [Theory]
    [InlineData(64, 50, 50)]
    [InlineData(50, 8, 48)]
    [InlineData(-3, 8, 0)]
    public void An_offset_moves_to_the_start_of_its_page(int offset, int pageSize, int start) =>
        Assert.Equal(start, PagedRows.PageStart(offset, pageSize));

    /// <summary>A list that scrolls takes its pager's room too, inside its panel.</summary>
    [Fact]
    public void Scrolled_lists_fill_the_panel()
    {
        Fills(GmCommandsTab.ListTop, GmCommandsTab.ScrolledRows, GmCommandsTab.ListRows);
        Fills(CommandDetailView.SuggestionsTop, CommandDetailView.ScrolledRows, CommandDetailView.SuggestionRows);

        static void Fills(float top, int rows, int paged)
        {
            float room = DetailFlow.PanelHeight - 24f - top - rows * Theme.TallRowHeight;
            Assert.InRange(room, 0f, Theme.TallRowHeight - 1f);
            Assert.True(rows > paged);
        }
    }
}
