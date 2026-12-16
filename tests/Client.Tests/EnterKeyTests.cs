using DualMod.AllTheCommands.Client.Ui;
using Xunit;

namespace AllTheCommands.Client.Tests;

public sealed class EnterKeyTests
{
    [Theory]
    [InlineData(false, false, true)]  // a press runs the command
    [InlineData(false, true, false)]  // a press does not confirm what cannot be undone: that takes a click
    [InlineData(true, false, false)]  // held: the command ran on the press and does not run again
    [InlineData(true, true, false)]   // held: does not go on to confirm
    public void EnterRunsTheCommandOncePerPress(bool isRepeat, bool waitingForConfirm, bool runs)
    {
        EnterKey.Down(isRepeat);
        Assert.Equal(runs, EnterKey.RunsCommand(waitingForConfirm));
        Assert.Equal(!isRepeat, EnterKey.Submits);
        EnterKey.Down(isRepeat: false);
        Assert.True(EnterKey.Submits); // the next press counts again
    }
}
