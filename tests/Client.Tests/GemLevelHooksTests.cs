using System.Runtime.InteropServices;
using DualMod.AllTheCommands.Client;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk.Raw;
using Xunit;

namespace AllTheCommands.Client.Tests;

/// <summary>The hooks on components laid out as the client's.</summary>
public sealed class GemLevelHooksTests : IDisposable
{
    private readonly List<nint> _memory = [];

    private nint Block()
    {
        nint block = Marshal.AllocHGlobal(0x80);
        for (int i = 0; i < 0x80; i += 8) Marshal.WriteInt64(block, i, 0);
        _memory.Add(block);
        return block;
    }

    private nint Type(int cap, int data)
    {
        nint type = Block();
        Marshal.WriteInt32(type, 0x28, cap);
        Marshal.WriteInt32(type, 0x38, data);
        return type;
    }

    private nint Gem(nint type, int experience, int level = 0)
    {
        nint gem = Block();
        Marshal.WriteIntPtr(gem, 0x20, type);
        Marshal.WriteInt32(gem, 0x28, experience);
        Marshal.WriteInt32(gem, 0x2C, level);
        return gem;
    }

    private static HookContext Call(params nint[] args)
    {
        var call = new HookContext(0);
        for (int i = 0; i < args.Length; i++) call.Args[i] = (ulong)args[i];
        return call;
    }

    [Theory]
    [InlineData(20, 40, 40, 40)]
    [InlineData(20, 40, 22, 22)]
    [InlineData(3, 10, 40, 10)] // Empower: its skill has 10 levels
    [InlineData(20, 1, 40, 21)]
    public void A_level_above_the_cap_is_set(int cap, int data, int level, int shown)
    {
        nint gem = Gem(Type(cap, data), GemExperience.Of(level));
        var call = Call(gem);
        GemLevelHooks.Deriving(call);
        Assert.True(call.SkipOriginal);
        Assert.Equal(shown, Marshal.ReadInt32(gem, 0x2C));
        Assert.Equal(0, Marshal.ReadInt32(gem, 0x28));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(2_086_927_923)]
    [InlineData(int.MaxValue)]
    public void Other_gems_are_the_games(int experience)
    {
        nint gem = Gem(Type(20, 40), experience);
        var call = Call(gem);
        GemLevelHooks.Deriving(call);
        Assert.False(call.SkipOriginal);
        Assert.Equal(experience, Marshal.ReadInt32(gem, 0x28));
        Assert.Equal(0, Marshal.ReadInt32(gem, 0x2C));
    }

    [Theory]
    [InlineData(40, 21, 40)]
    [InlineData(21, 21, 21)]
    [InlineData(20, 20, 20)]
    public void A_copy_keeps_the_level(int level, int copied, int expected)
    {
        nint type = Type(20, 40), to = Gem(type, 0, copied);
        GemLevelHooks.Copied(Call(Gem(type, 0, level), to));
        Assert.Equal(expected, Marshal.ReadInt32(to, 0x2C));
    }

    public void Dispose() => _memory.ForEach(Marshal.FreeHGlobal);
}
