using System.Collections;
using System.Reflection;
using Xunit;

namespace AllTheCommands.EditCheck;

/// <summary>/auto_doors reaches private members of the Game module's CampaignDoors: they must be there, as it uses them.</summary>
public sealed class AutoDoorsTests
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    [Fact]
    public void Binds_to_this_LocalExile_and_reads_its_doors()
    {
        var binding = CampaignDoorsBinding.TryCreate(out string? error);
        Assert.Null(error);
        Assert.NotNull(binding);

        Type doors = typeof(Game).Assembly.GetType("CampaignDoors")!, door = doors.GetNestedType("Door", Any)!;
        object area = Activator.CreateInstance(doors.GetNestedType("Area", Any)!, nonPublic: true)!;
        Assert.Null(binding.PlanOf(area));
        Assert.Equal(1, binding.GateOf(area).CurrentCount);

        var plan = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(door))!;
        plan.Add(Activator.CreateInstance(door, 7u, "Metadata/MiscellaneousObjects/Door", null, 12, 34, 0f, null));
        area.GetType().GetField("Doors", Any)!.SetValue(area, plan);
        var read = Assert.Single(binding.Read(binding.PlanOf(area)!));
        Assert.Equal(("Metadata/MiscellaneousObjects/Door", 12, 34), (read.Type, read.X, read.Y));
        Assert.Same(plan[0], read.Source);
    }
}
