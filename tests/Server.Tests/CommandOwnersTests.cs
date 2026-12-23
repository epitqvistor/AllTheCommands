using DualMod.AllTheCommands.Server;
using Xunit;

namespace AllTheCommands.Server.Tests;

public sealed class CommandOwnersTests
{
    private static Dictionary<string, string> Table(params (string Name, string Usage)[] commands) =>
        commands.ToDictionary(c => c.Name, c => c.Usage);

    [Fact]
    public void A_new_command_belongs_to_the_step_that_added_it()
    {
        var owners = CommandOwners.Of([("a", Table(("x", "/x"))), ("b", Table(("x", "/x"), ("y", "/y")))],
            Table(("X", "/x"), ("y", "/y"), ("z", "/z")));
        Assert.Equal("a", owners["x"]);
        Assert.Equal("b", owners["Y"]);
        Assert.False(owners.ContainsKey("z"));
    }

    [Fact]
    public void A_replaced_usage_belongs_to_the_later_step()
    {
        var owners = CommandOwners.Of([("a", Table(("gem", "/gem 1"))), ("b", Table(("gem", "/gem 2")))], Table(("gem", "/gem 2")));
        Assert.Equal("b", owners["gem"]);
    }

    [Fact]
    public void A_command_whose_final_usage_differs_has_no_owner()
    {
        var owners = CommandOwners.Of([("a", Table(("reload", "/reload (mod)")))], Table(("reload", "/reload")));
        Assert.Empty(owners);
    }
}
