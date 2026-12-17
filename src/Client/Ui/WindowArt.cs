using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalExile.Client.Sdk;

namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>
/// Whether the game knows the window's images (<c>spritePatches</c> in mod.json). LECE adds them to the game's sprite list
/// when it builds the mods' game data (<c>.merged-cache</c>), and the game reads that list once, as it starts. Without them
/// the game fails while it loads Panel.ui and then drops every child of the UI root, the whole HUD, so the window must not
/// be loaded at all. The data is missing when LECE finds no Node.js to read the game's files with (Waypoint 0.26.0 no
/// longer offers it the one LocalExile ships). When the data is built by the starting game itself, the list is complete on
/// disk but the game read the old one: that takes one restart.
/// </summary>
public static class WindowArt
{
    public enum State { Ready, Missing, RestartNeeded }

    private const string SpriteList = "art/uiimages1.txt";
    private const string NoteFile = "window-art.txt";

    /// <summary>The short reason, for a toast (LECE's has room for two lines of text).</summary>
    public static string Toast(State state) => state == State.RestartNeeded
        ? "Can't open yet: restart the game once."
        : "Can't open: game data missing. See the chat.";

    /// <summary>What to do about it, for the chat and the log.</summary>
    public static string Help(State state) => state == State.RestartNeeded
        ? "All The Commands can't open yet: the mods' game data was built while the game was starting. Close the game and start it again."
        : "All The Commands can't open: the mods' game data is missing. "
            + "Install Node.js 24 from nodejs.org, close Waypoint fully, then start the game from it again.";

    /// <summary>The state for this run of the game, asked once as the mod loads. Any doubt is <see cref="State.Ready"/>.</summary>
    public static State Check(IClientContext context)
    {
        try
        {
            var names = Names(File.ReadAllText(Path.Combine(context.ModDirectory, "mod.json")));
            int missing = CountMissing(names, context.Game.Files.ReadAllText(SpriteList));

            string? mods = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(context.ModDirectory)));
            var built = new FileInfo(Path.Combine(mods ?? "", ".merged-cache", "art", "uiimages1.txt"));
            using var game = Process.GetCurrentProcess();
            DateTime started = game.StartTime.ToUniversalTime();

            string notePath = Path.Combine(context.ModDataDirectory, NoteFile);
            string? note = File.Exists(notePath) ? File.ReadAllText(notePath) : null;
            var (state, newNote) = Decide(names, missing, built.Exists ? built.LastWriteTimeUtc : null, started, note);
            if (newNote != note)
            {
                Directory.CreateDirectory(context.ModDataDirectory);
                File.WriteAllText(notePath, newNote);
            }
            return state;
        }
        catch (Exception ex)
        {
            context.Logger.Warn($"Could not check the window's images: {ex.Message}");
            return State.Ready;
        }
    }

    /// <summary>
    /// The state, and the note to keep for the next load. A list written after the game started is one the game may not
    /// have read. It may also only replace one that was there all along (LECE rebuilds for any mod that changed): the note
    /// of an earlier run that had these same images tells. So at most one run in a row is refused, whatever LECE does.
    /// </summary>
    public static (State State, string Note) Decide(IReadOnlyCollection<string> names, int missing, DateTime? listBuilt, DateTime gameStarted, string? note)
    {
        if (missing > 0) return (State.Missing, "");
        string images = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', names))));
        string run = gameStarted.Ticks.ToString(CultureInfo.InvariantCulture);
        string[] had = (note ?? "").Split('|');
        bool known = had.Length == 3 && had[0] == images && (had[1] != run || had[2] == nameof(State.Ready));
        State state = listBuilt > gameStarted && !known ? State.RestartNeeded : State.Ready;
        return (state, $"{images}|{run}|{state}");
    }

    /// <summary>The image names in a mod.json's <c>nativeClient.spritePatches</c>; none when there are none to read.</summary>
    public static IReadOnlyList<string> Names(string manifestJson)
    {
        try
        {
            using var manifest = JsonDocument.Parse(manifestJson);
            return manifest.RootElement.GetProperty("nativeClient").GetProperty("spritePatches").EnumerateArray()
                .Select(s => s.GetProperty("name").GetString()).OfType<string>().ToList();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return [];
        }
    }

    /// <summary>How many of the names the sprite list (lines of <c>"name" "texture" x1 y1 x2 y2</c>) lacks; 0 without a
    /// list, as a doubt must not keep the window shut.</summary>
    public static int CountMissing(IEnumerable<string> names, string? spriteList) =>
        string.IsNullOrWhiteSpace(spriteList) ? 0
            : names.Count(name => !spriteList.Contains($"\"{name}\"", StringComparison.OrdinalIgnoreCase));
}
