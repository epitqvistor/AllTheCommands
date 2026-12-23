using System.Text.Json;

namespace DualMod.AllTheCommands.Client.GmCommands;

/// <summary>
/// The commands the player put in Quick access, by <see cref="CommandEntry.Key"/> in the order they were added, in one JSON file outside the mod's
/// folder (a reinstall replaces that folder): %LOCALAPPDATA%\LocalExile\all-the-commands\quick-access.json.
/// </summary>
public sealed class QuickAccess(string path)
{
    private List<string>? _names;
    private bool _corrupt;

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LocalExile", "all-the-commands", "quick-access.json");

    /// <summary>The last load or save problem, or null.</summary>
    public string? LastError { get; private set; }

    /// <summary>Empty while the file cannot be read; it is tried again the next time.</summary>
    public IReadOnlyList<string> Names => (_names ??= Read()) ?? [];

    public bool Has(string name) => Names.Contains(name);

    /// <summary>The chosen commands the server has. One of a mod that is off now stays in the file.</summary>
    public IReadOnlyList<CommandEntry> Of(IReadOnlyList<CommandEntry> commands) =>
        [.. Names.Select(n => commands.FirstOrDefault(c => c.Key == n)).OfType<CommandEntry>()];

    /// <summary>Adds the command at the end, or takes it out. False when it could not be saved (nothing changes then).</summary>
    public bool Toggle(string name)
    {
        IReadOnlyList<string> names = Names;
        if (_names is null) return false; // Writing now would lose the list that could not be read.
        return Write(names.Contains(name) ? [.. names.Where(n => n != name)] : [.. names, name]);
    }

    /// <summary>Null when the file is there but cannot be read now. One that is not a list of names counts as empty, and
    /// is kept as quick-access.json.bad when a new one is written.</summary>
    private List<string>? Read()
    {
        try
        {
            if (!File.Exists(path)) return [];
            return [.. (JsonSerializer.Deserialize<List<string?>>(File.ReadAllText(path)) ?? []).OfType<string>().Distinct()];
        }
        catch (JsonException ex)
        {
            LastError = $"Quick access could not be read: {ex.Message}";
            _corrupt = true;
            return [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LastError = $"Quick access could not be read: {ex.Message}";
            return null;
        }
    }

    private bool Write(List<string> names)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(names));
            if (_corrupt) File.Copy(path, path + ".bad", overwrite: true);
            File.Move(temp, path, overwrite: true);
            _corrupt = false;
            _names = names;
            LastError = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LastError = $"Quick access could not be saved: {ex.Message}";
            return false;
        }
    }
}
