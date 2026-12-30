using System.Reflection;
using System.Runtime.CompilerServices;
using Xunit;

namespace AllTheCommands.EditCheck;

/// <summary>/shroud_walker reaches private members of the UniqueBelts module: they must be there, as it uses them.</summary>
public sealed class ShroudWalkerTests
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    [Fact]
    public void Binds_to_UniqueBelts_and_clears_a_stolen_timer()
    {
        Assembly belts = Assembly.Load("uniquebelts");
        var binding = StolenShroudBinding.TryCreate(out string? error);
        Assert.Null(error);
        Assert.NotNull(binding);

        Type feature = belts.GetType("UniqueBeltsFeature")!, stateType = feature.GetNestedType("StolenSpecialState", Any)!;
        object specials = feature.GetField("Specials", Any)!.GetValue(null)!;
        var player = NewPlayer();
        var other = NewPlayer();

        object state = Activator.CreateInstance(stateType, nonPublic: true)!;
        FieldInfo until = stateType.GetField("ShroudWalkerUntil", Any)!;
        until.SetValue(state, 99.0);
        specials.GetType().GetMethod("AddOrUpdate")!.Invoke(specials, [player, state]);

        Assert.True(binding.Clear(player));
        Assert.Equal(0.0, until.GetValue(state));
        Assert.False(binding.Clear(player));

        Assert.False(binding.Clear(other));
        object?[] args = [other, null];
        Assert.False((bool)specials.GetType().GetMethod("TryGetValue")!.Invoke(specials, args)!);
    }

    // LocalExile 0.10.0 keeps the state in the player's Components, which an uninitialized object lacks.
    static Player NewPlayer()
    {
        var player = (Player)RuntimeHelpers.GetUninitializedObject(typeof(Player));
        FieldInfo components = typeof(Player).GetFields(Any).Single(f => f.FieldType == typeof(Components));
        components.SetValue(player, Activator.CreateInstance(typeof(Components), nonPublic: true));
        return player;
    }
}
