using DualMod.AllTheCommands.Client.GmCommands;
using DualMod.AllTheCommands.Shared;
using Xunit;

namespace DualMod.AllTheCommands.Client.Tests;

public class CommandRowsTests
{
    private static CommandEntry Entry(string name, string category) =>
        CommandCatalog.Describe(new CommandInfo(name, "/" + name, [])) with { Category = category };

    private static readonly CommandEntry[] Entries = [Entry("a", "Character"), Entry("b", "Character"), Entry("c", "Items")];

    private static string[] Shown(HashSet<string> open, bool openAll = false) =>
        [.. CommandRows.Grouped(Entries, open, openAll).Select(r => r.Entry?.Name ?? $"{r.Category} {r.CommandCount} {r.Open}")];

    [Fact]
    public void Grouped_NothingOpen_ShowsOnlyHeaders() =>
        Assert.Equal(["Character 2 False", "Items 1 False"], Shown([]));

    [Fact]
    public void Grouped_OpenCategory_ShowsItsCommands() =>
        Assert.Equal(["Character 2 True", "a", "b", "Items 1 False"], Shown(["Character"]));

    [Fact]
    public void Grouped_OpenAll_ShowsEveryCommand() =>
        Assert.Equal(["Character 2 True", "a", "b", "Items 1 True", "c"], Shown([], openAll: true));
}
