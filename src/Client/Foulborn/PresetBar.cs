using DualMod.AllTheCommands.Client.Ui;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Foulborn;

/// <summary>The toolbar's preset controls: a list of saved configurations, a name box, Save, Load, Delete and Copy
/// (saves the current configuration again under a new name).</summary>
public sealed class PresetBar
{
    private const string None = "(no presets)";

    private readonly PresetStore _store;
    private readonly IComboBox _combo;
    private readonly PolledTextBox _name;

    /// <summary>Asks the tab for the current configuration under a name, or null with nothing to save.</summary>
    public Func<string, FoulbornPreset?>? Capture { get; set; }

    public event Action<FoulbornPreset>? Loaded;
    public event Action<string, string>? Status;

    public PresetBar(IClientContext context, IUiWindow layout, PresetStore store)
    {
        _store = store;
        _combo = UiBits.Combo(context.Game.Ui, layout.Require<IUiControl>("preset_host"), "atc_fb_preset_combo", WindowLayout.Current.PresetList, 36f, [None]);
        _name = new PolledTextBox(layout.Require<ITextBox>("preset_name_box"), 48, delay: 1000f);
        _combo.SelectionChanged += _ => { if (_combo.SelectedText is { } n && n != None) _name.Write(n); };

        void On(string id, Action action)
        {
            if (layout.Find<IButton>(id) is { } button) button.Clicked += action;
        }
        On("preset_save_button", () => Save(_name.Text.Length > 0 ? _name.Text : _store.FreeName("Preset")));
        On("preset_copy_button", () => Save(_store.FreeName(_name.Text.Length > 0 ? _name.Text : "Preset")));
        On("preset_load_button", Load);
        On("preset_delete_button", Delete);
        Fill(null);
        if (store.LastError is { } error) Status?.Invoke(error, Theme.Error);
    }

    public void OnFrame(float deltaSeconds) => _name.OnFrame(deltaSeconds);

    private void Fill(string? select)
    {
        var names = _store.All.Select(p => p.Name).ToList();
        UiBits.Refill(_combo, names.Count == 0 ? [None] : names, select);
    }

    private void Save(string name)
    {
        if (Capture?.Invoke(name) is not { } preset)
        {
            Status?.Invoke("Choose an item before saving a preset.", Theme.Warning);
            return;
        }
        if (!_store.Save(preset))
        {
            Status?.Invoke(_store.LastError ?? "The preset could not be saved.", Theme.Error);
            return;
        }
        _name.Write(name);
        Fill(name);
        Status?.Invoke($"Saved preset \"{name}\" ({preset.Spec.Mods.Count} modifiers) to {_store.Path}.", Theme.Success);
    }

    private void Load()
    {
        if (_combo.SelectedText is not { } name || _store.Find(name) is not { } preset)
        {
            Status?.Invoke("Choose a saved preset first.", Theme.Warning);
            return;
        }
        _name.Write(preset.Name);
        Loaded?.Invoke(preset);
    }

    private void Delete()
    {
        if (_combo.SelectedText is not { } name || _store.Find(name) is null)
        {
            Status?.Invoke("Choose a saved preset first.", Theme.Warning);
            return;
        }
        if (!_store.Delete(name))
        {
            Status?.Invoke(_store.LastError ?? "The preset could not be deleted.", Theme.Error);
            return;
        }
        Fill(null);
        Status?.Invoke($"Deleted preset \"{name}\".", Theme.TextMuted);
    }
}
