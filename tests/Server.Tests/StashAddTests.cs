using DualMod.AllTheCommands.Server;
using Xunit;

namespace Server.Tests;

public sealed class StashAddTests
{
    [Theory]
    [InlineData("currency", 3, 1)]
    [InlineData("Quad 10", 7, 10)]
    [InlineData("7 2", 7, 2)]
    [InlineData("breach", 22, 1)]
    public void Reads_a_kind_and_a_count(string line, int type, int count)
    {
        var parsed = StashAdd.Parse(line.Split(' '), out string? error);
        Assert.Null(error);
        Assert.Equal((type, count), ((int)parsed!.Value.Kind.Type, parsed.Value.Count));
    }

    [Theory]
    [InlineData("")]
    [InlineData("folder")]
    [InlineData("gem 0")]
    [InlineData("gem 11")]
    [InlineData("gem x")]
    [InlineData("gem 1 2")]
    public void Says_what_is_wrong(string line)
    {
        Assert.Null(StashAdd.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries), out string? error));
        Assert.NotNull(error);
    }

    [Fact]
    public void Refuses_a_second_map_tab_and_more_than_the_cap()
    {
        StashAdd.Kind Of(string token) => StashAdd.Kinds.Single(k => k.Token == token);
        Assert.Contains("Map tab already", StashAdd.Refusal(Of("map"), 1, 20, 40, hasMap: true));
        Assert.Contains("a single one", StashAdd.Refusal(Of("map"), 2, 20, 40, hasMap: false));
        Assert.Null(StashAdd.Refusal(Of("map"), 1, 20, 40, hasMap: false));
        Assert.Null(StashAdd.Refusal(Of("gem"), 10, 30, 40, hasMap: true));
        Assert.Contains("at most 40", StashAdd.Refusal(Of("gem"), 10, 31, 40, hasMap: true));
    }
}
