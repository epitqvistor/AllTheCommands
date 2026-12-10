using System.Globalization;
using DualMod.AllTheCommands.Client.Ui;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Foulborn;

/// <summary>
/// The item's modifiers, one row each, tagged by what they are (implicit, unique, Foulborn, unique implicit, prefix or
/// suffix, fractured, empowered), and the editor of the selected one: its values (minimum, maximum, a random roll or
/// typed ones, all within the range the server will check), remove or restore, fracture, empower.
/// </summary>
public sealed class SelectedAffixEditor : IDisposable
{
    private static float ListWidth => WindowLayout.Current.ModifierList;

    private readonly IClientContext _context;
    private readonly ScrollingList _list;
    private readonly PolledTextBox _values;
    private readonly ILabel? _range, _removeCaption, _fractureCaption, _empowerCaption;
    private readonly Random _random = new();
    private FoulbornDraft? _draft;
    private int _selected = -1;

    /// <summary>The draft changed; the preview and the browser follow.</summary>
    public event Action? Changed;

    /// <summary>A line for the footer (errors in red).</summary>
    public event Action<string, string>? Status;

    public SelectedAffixEditor(IClientContext context, IUiWindow layout)
    {
        _context = context;
        _range = layout.Find<ILabel>("editor_range_label");
        _removeCaption = UiBits.CaptionOf(layout, "editor_remove_button");
        _fractureCaption = UiBits.CaptionOf(layout, "editor_fracture_button");
        _empowerCaption = UiBits.CaptionOf(layout, "editor_empower_button");
        _values = new PolledTextBox(layout.Require<ITextBox>("editor_values_box"), 40, delay: 10f);
        _values.Settled += _ => SetTyped();

        void On(string id, Action action)
        {
            if (layout.Find<IButton>(id) is { } button) button.Clicked += action;
        }
        On("editor_min_button", () => RollSelected(FoulbornDraft.RollKind.Min));
        On("editor_max_button", () => RollSelected(FoulbornDraft.RollKind.Max));
        On("editor_random_button", () => RollSelected(FoulbornDraft.RollKind.Random));
        On("editor_set_button", SetTyped);
        On("editor_remove_button", RemoveSelected);
        On("editor_fracture_button", ToggleFractured);
        On("editor_empower_button", ToggleEmpowered);
        On("editor_info_button", ShowDetails);
        On("editor_allmax_button", () => RollAll(FoulbornDraft.RollKind.Max));
        On("editor_allrand_button", () => RollAll(FoulbornDraft.RollKind.Random));
        On("editor_clear_button", ClearAdded);

        _list = new ScrollingList(context, layout.Require<IUiControl>("editor_list_host"), "atc_fb_sel", ListWidth, 8 * Theme.RowHeight, small: true, wrap: true);
        _list.RowSelected += i => { _selected = i; ShowSelected(); };
        ShowRows();
    }

    /// <summary>The selected modifier of the item, or null.</summary>
    public DraftMod? Selected => _draft is { } d && _selected >= 0 && _selected < d.Mods.Count ? d.Mods[_selected] : null;

    public void SetDraft(FoulbornDraft draft)
    {
        _draft = draft;
        _selected = -1;
        ShowRows();
    }

    /// <summary>Redraws the rows, keeping (or moving to) a selection.</summary>
    public void ShowRows(DraftMod? select = null)
    {
        if (_draft is not { } draft || draft.Mods.Count == 0)
        {
            _selected = -1;
            _list.SetRows([new ListRow(_draft?.HasItem == true ? "No modifiers" : "Choose an item first", Theme.TextFaint, Selectable: false)]);
            ShowSelected();
            return;
        }
        if (select is not null) _selected = draft.Mods.IndexOf(select);
        if (_selected >= draft.Mods.Count) _selected = draft.Mods.Count - 1;
        _list.SetRows([.. draft.Mods.Select(m => new ListRow(RowText(m), RowColour(m), Tooltip: () => Tooltip(m)))], _selected);
        if (_selected >= 0) _list.ScrollTo(_selected);
        ShowSelected();
    }

    public void OnFrame(float deltaSeconds)
    {
        _values.OnFrame(deltaSeconds);
        _list.OnFrame();
    }

    public static string Tag(DraftMod m) => m.Role switch
    {
        FoulbornRole.OwnImplicit => "Implicit",
        FoulbornRole.Original => "Unique",
        FoulbornRole.Mutated => "Foulborn",
        FoulbornRole.UniqueImplicit => "Unique implicit",
        FoulbornRole.CorruptedImplicit => "Corruption implicit",
        FoulbornRole.EldritchImplicit => m.Info.Generation == FoulbornProtocol.ExarchGeneration ? "Exarch implicit" : "Eater implicit",
        FoulbornRole.Affix => m.Info.Generation == 1 ? "Prefix" : "Suffix",
        FoulbornRole.FreeImplicit => "Implicit (free)",
        FoulbornRole.FreeEnchant => "Enchant (free)",
        FoulbornRole.FreeScourge => "Scourge (free)",
        FoulbornRole.FreeExplicit => m.Info.Generation switch { 1 => "Prefix (free)", 2 => "Suffix (free)", _ => "Explicit (free)" },
        _ => m.Role,
    } + (m.Fractured ? ", fractured" : "") + (m.Empowered ? ", empowered" : "");

    private static string RowText(DraftMod m)
    {
        string line = m.Info.Lines.Count > 0 ? string.Join(" / ", m.Info.Lines) : m.Info.Id;
        return $"[{Tag(m)}] {line} = {string.Join(", ", m.Values.Select(v => v.ToString(CultureInfo.InvariantCulture)))}";
    }

    /// <summary>A value a Volatile Vaal Orb took past the modifier's own roll shows in the corruption colour, as the
    /// preview shows it.</summary>
    private string RowColour(DraftMod m) =>
        m.Empowered ? FoulbornColours.Empowered
        : _draft?.VolatileScales(m) == true && m.Values.Where((v, i) => i < m.Info.Stats.Count
            && (v < m.Info.Stats[i].Min || v > m.Info.Stats[i].Max)).Any() ? FoulbornColours.Corrupted
        : m.Fractured ? FoulbornColours.Fractured
        : m.Role switch
        {
            FoulbornRole.Mutated => FoulbornColours.Mutated,
            FoulbornRole.UniqueImplicit => FoulbornColours.UniqueImplicit,
            FoulbornRole.CorruptedImplicit => FoulbornColours.Corrupted,
            FoulbornRole.EldritchImplicit => FoulbornColours.Eldritch,
            _ when m.Info.Id.StartsWith("MutatedUnique", StringComparison.Ordinal) => FoulbornColours.Mutated,
            _ => FoulbornColours.Modifier,
        };

    private TooltipContent Tooltip(DraftMod m)
    {
        TooltipContent info = AffixBrowser.Tooltip(m.Info);
        var role = new List<TooltipLine> { new(Tag(m), RowColour(m)) };
        if (m.Original is { } original)
            role.Add(new TooltipLine($"Replaces: {(original.Lines.Count > 0 ? original.Lines[0] : original.Id)}", Theme.TextMuted));
        role.Add(new TooltipLine($"Values: {string.Join(", ", m.Values)}", Theme.Text));
        return info with { Sections = [new TooltipSection(role, PrependSeparator: false), .. info.Sections] };
    }

    private void ShowSelected()
    {
        if (Selected is not { } mod)
        {
            UiBits.Set(_range, _draft?.HasItem == true ? "Select a modifier to edit its values" : "Choose an item first", WindowLayout.Current.ModifierWidth, TextFit.Small, Theme.TextMuted);
            _values.Write(string.Empty);
            return;
        }
        var ranges = mod.Info.Stats.Select((s, i) =>
        {
            var (low, high) = _draft!.Bounds(mod, i);
            return low == high ? low.ToString(CultureInfo.InvariantCulture) : $"{low} to {high}";
        });
        string why = (mod.Empowered ? " (empowered)" : "") + (_draft!.VolatileScales(mod) ? " (Volatile Vaal)" : "")
            + (_draft.Free ? " (free: any value)" : "");
        UiBits.Set(_range, $"Range: {string.Join(" | ", ranges)}{why}", WindowLayout.Current.ModifierWidth, TextFit.Small, Theme.Text);
        _values.Write(string.Join(" ", mod.Values.Select(v => v.ToString(CultureInfo.InvariantCulture))));
        if (_removeCaption is not null) _removeCaption.Text = mod.Role == FoulbornRole.Mutated ? "Restore" : "Remove";
        if (_fractureCaption is not null) _fractureCaption.Text = mod.Fractured ? "Unfracture" : "Fracture";
        if (_empowerCaption is not null) _empowerCaption.Text = mod.Empowered ? "Unempower" : "Empower";
    }

    private void RollSelected(FoulbornDraft.RollKind kind)
    {
        if (Selected is not { } mod) { Say("Select a modifier first.", Theme.Warning); return; }
        mod.Values = _draft!.RollWithin(mod, kind, _random);
        Commit(mod);
    }

    private void RollAll(FoulbornDraft.RollKind kind)
    {
        if (_draft is not { HasItem: true } draft) return;
        foreach (var mod in draft.Mods) mod.Values = draft.RollWithin(mod, kind, _random);
        Commit(Selected);
    }

    private void SetTyped()
    {
        if (Selected is not { } mod) return;
        if (_draft!.ParseValues(mod, _values.Text, out string? error) is not { } values)
        {
            Say(error ?? "Not valid values.", Theme.Error);
            return;
        }
        if (values.SequenceEqual(mod.Values)) return;
        mod.Values = values;
        Commit(mod);
    }

    private void RemoveSelected()
    {
        if (_draft is not { } draft || Selected is not { } mod) { Say("Select a modifier first.", Theme.Warning); return; }
        if (!draft.Remove(mod, _random))
        {
            Say("The unique's and the base's own modifiers stay: change their values, or mutate a unique modifier.", Theme.Warning);
            return;
        }
        Commit(draft.Mods.Contains(mod) ? mod : null);
    }

    private void ToggleFractured()
    {
        if (Selected is not { } mod) { Say("Select a modifier first.", Theme.Warning); return; }
        if (_draft?.Free == true)
        {
            if (mod.IsImplicit || mod.IsEnchant || mod.IsScourge) { Say("Only an explicit can be fractured.", Theme.Warning); return; }
            mod.Fractured = !mod.Fractured;
            Commit(mod);
            return;
        }
        if (mod.Role != FoulbornRole.Affix) { Say("Only an added prefix or suffix can be fractured.", Theme.Warning); return; }
        if (_draft?.Mode == FoulbornMode.Unique) { Say("A unique's extra affix is always fractured (Exciting Items).", Theme.Warning); return; }
        mod.Fractured = !mod.Fractured;
        Commit(mod);
    }

    private void ToggleEmpowered()
    {
        if (_draft is not { } draft || Selected is not { } mod) { Say("Select a modifier first.", Theme.Warning); return; }
        draft.SetEmpowered(mod, !mod.Empowered);
        if (mod.Empowered)
            Say($"Empowered: its values may go up to {FoulbornProtocol.MaxEmpowerPercent}% past the top of the range.", Theme.Text);
        Commit(mod);
    }

    private void ClearAdded()
    {
        if (_draft is not { HasItem: true } draft) return;
        draft.ClearAdded(_random);
        _selected = -1;
        Commit(null);
    }

    private void ShowDetails()
    {
        if (Selected is not { } mod) { Say("Select a modifier first.", Theme.Warning); return; }
        Say($"{mod.Info.Id}: {string.Join(" / ", mod.Info.Lines)}", Theme.Text);
        _context.Logger.Info($"[foulborn] {mod.Role} {mod.Info.Id} slot={mod.Slot} values=[{string.Join(", ", mod.Values)}] stats=[{string.Join(", ", mod.Info.Stats.Select(s => $"{s.Stat} {s.Min}..{s.Max}"))}]");
    }

    private void Commit(DraftMod? select)
    {
        ShowRows(select);
        Changed?.Invoke();
    }

    private void Say(string text, string colour) => Status?.Invoke(text, colour);

    public void Dispose()
    {
        Changed = null;
        Status = null;
        _list.Dispose();
    }
}
