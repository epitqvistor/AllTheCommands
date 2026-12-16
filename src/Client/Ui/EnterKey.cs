namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>
/// What Enter may do in a text box of the window. LECE 1.8.0 raises <see cref="LocalExile.Client.Sdk.Engine.ITextBox.Submitted"/>
/// for the .ui text boxes (before, it never came), once per key-down the box gets. The same Enter also opens the game's
/// chat, which takes the focus, so a held Enter stops there; its repeats are still ignored here, should the box keep it.
/// </summary>
public static class EnterKey
{
    private static bool _held;

    /// <summary>Told of every Enter key-down before the game, and so the text box, sees it.</summary>
    public static void Down(bool isRepeat) => _held = isRepeat;

    /// <summary>Whether a submit counts: not one that a held Enter repeats.</summary>
    public static bool Submits => !_held;

    /// <summary>Whether a submit runs the shown command. The second step of a command that cannot be undone takes a
    /// click on its button, as the window says: Enter only gets as far as asking.</summary>
    public static bool RunsCommand(bool waitingForConfirm) => Submits && !waitingForConfirm;
}
