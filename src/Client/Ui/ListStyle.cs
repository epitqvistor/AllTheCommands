using System.Text.Json;

namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>
/// How the long lists move: numbered pages, or a scrollbar. The player's choice, in one JSON file outside the mod's
/// folder (a reinstall replaces that folder): %LOCALAPPDATA%\LocalExile\all-the-commands\lists.json. The lists look at
/// <see cref="Current"/> every frame, so a change shows at once. Game thread.
/// </summary>
public sealed class ListStyle(string path)
{
    /// <summary>Entries on one page of a list the server pages (uniques, bases, modifiers) while lists scroll: each is a
    /// control of the game's, so thousands at once would freeze it.</summary>
    public const int ServerPage = 50;

    private sealed record Saved(bool Scroll);

    private bool? _scrolls;

    public static ListStyle Current { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LocalExile", "all-the-commands", "lists.json"));

    /// <summary>The last save problem, or null.</summary>
    public string? LastError { get; private set; }

    public bool Scrolls => _scrolls ??= Read();

    /// <summary>Sets the choice. False when it could not be saved: it then lasts until the game closes.</summary>
    public bool Choose(bool scrolls)
    {
        _scrolls = scrolls;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(new Saved(scrolls)));
            File.Move(temp, path, overwrite: true);
            LastError = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LastError = $"The choice of lists could not be saved: {ex.Message}";
            return false;
        }
    }

    private bool Read()
    {
        try
        {
            return File.Exists(path) && JsonSerializer.Deserialize<Saved>(File.ReadAllText(path)) is { Scroll: true };
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
