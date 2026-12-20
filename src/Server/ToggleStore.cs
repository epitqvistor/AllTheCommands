#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace DualMod.AllTheCommands.Server;

/// <summary>Per-character on/off choices of this mod's chat commands (/auto_doors, /shroud_walker), kept in one JSON file
/// so they outlive a server restart, a reload of the mod and an update of it: <c>{"autoDoors":["Name",...],...}</c>, each
/// key a set of character names (case ignored). The file is under the server's <c>data/mods/all-the-commands/</c>, a folder
/// the mod host neither watches nor replaces. It is written only on a change, whole, through a temporary file; one that
/// cannot be read is logged and the store starts empty.</summary>
public sealed class ToggleStore
{
    public const string AutoDoors = "autoDoors";
    public const string ShroudWalkerOff = "shroudWalkerOff";

    /// <summary>The file, relative to the Gateway's folder like the host's own <c>data/mods/&lt;id&gt;.json</c>.</summary>
    public static readonly string DefaultPath = Path.Combine("data", "mods", "all-the-commands", "toggles.json");

    private readonly string _path;
    private readonly Action<string> _log;
    private readonly object _lock = new();
    private readonly Dictionary<string, HashSet<string>> _sets = new(StringComparer.Ordinal);

    public ToggleStore(string path, Action<string> log)
    {
        _path = path;
        _log = log;
        try
        {
            if (!File.Exists(path)) return;
            var saved = JsonSerializer.Deserialize<Dictionary<string, string[]?>>(File.ReadAllText(path));
            foreach (var (key, names) in saved ?? [])
                if (names is not null)
                    _sets[key] = new HashSet<string>(names.Where(n => !string.IsNullOrWhiteSpace(n)), StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _sets.Clear();
            log($"[all-the-commands] {path} could not be read, starting with every command at its default: {ex.Message}");
        }
    }

    public bool Contains(string key, string name)
    {
        lock (_lock) return _sets.TryGetValue(key, out var set) && set.Contains(name);
    }

    public bool IsEmpty(string key)
    {
        lock (_lock) return !_sets.TryGetValue(key, out var set) || set.Count == 0;
    }

    /// <summary>Puts the name in the key's set or takes it out; saves the file when that changed anything.</summary>
    public void Set(string key, string name, bool on)
    {
        lock (_lock)
        {
            if (!_sets.TryGetValue(key, out var set)) _sets[key] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (on ? !set.Add(name) : !set.Remove(name)) return;
            try
            {
                if (Path.GetDirectoryName(_path) is { Length: > 0 } folder) Directory.CreateDirectory(folder);
                var all = _sets.Where(s => s.Value.Count > 0).OrderBy(s => s.Key, StringComparer.Ordinal)
                    .ToDictionary(s => s.Key, s => s.Value.Order(StringComparer.OrdinalIgnoreCase).ToArray());
                File.WriteAllText(_path + ".tmp", JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true }));
                File.Move(_path + ".tmp", _path, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Kept for this run; the next change tries the file again.
                _log($"[all-the-commands] {_path} could not be saved: {ex.Message}");
            }
        }
    }
}
