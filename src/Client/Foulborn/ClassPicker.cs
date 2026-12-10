using DualMod.AllTheCommands.Client.Ui;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Foulborn;

/// <summary>
/// The item class filter of the source list. A native ComboBox drops down only a few rows (LECE cannot size it), so
/// this is a button (source_class_button) that opens a panel (class_popup) listing every class at once, in four
/// columns filled top to bottom.
/// </summary>
public sealed class ClassPicker : IDisposable
{
    private const int Columns = 4;
    private const int RowsShown = 16;
    private const float ColumnWidth = 300f;

    private readonly ILabel? _value;
    private readonly IUiControl? _popup;
    private readonly ScrollingList?[] _lists;
    private IReadOnlyList<string> _items = [];
    private int _rowsPerColumn = 1;

    /// <summary>The chosen item's index in the list <see cref="SetItems"/> gave.</summary>
    public int SelectedIndex { get; private set; }

    /// <summary>Raised when the player picks another item.</summary>
    public event Action? Changed;

    public ClassPicker(IClientContext context, IUiWindow layout)
    {
        _value = layout.Find<ILabel>("source_class_value");
        _popup = layout.Find<IUiControl>("class_popup");
        if (layout.Find<IButton>("source_class_button") is { } button)
            button.Clicked += Toggle;
        _lists = new ScrollingList?[Columns];
        for (int i = 0; i < Columns; i++)
        {
            if (layout.Find<IUiControl>($"class_popup_host_{i}") is not { } host) continue;
            var list = new ScrollingList(context, host, $"atc_fb_cls{i}", ColumnWidth, RowsShown * Theme.RowHeight, small: true,
                scrollbarRoom: 8f);
            int column = i;
            list.RowSelected += row => Pick(column * _rowsPerColumn + row);
            _lists[i] = list;
        }
    }

    /// <summary>Replaces the items and chooses <paramref name="selected"/> (the first item when out of range) without
    /// raising <see cref="Changed"/>.</summary>
    public void SetItems(IReadOnlyList<string> items, int selected)
    {
        _items = items;
        SelectedIndex = selected >= 0 && selected < items.Count ? selected : 0;
        Show();
    }

    /// <summary>Chooses an item without raising <see cref="Changed"/>.</summary>
    public void Select(int index)
    {
        if (index < 0 || index >= _items.Count || index == SelectedIndex) return;
        SelectedIndex = index;
        Show();
    }

    public void Close()
    {
        if (_popup is not null) _popup.Visible = false;
    }

    public void OnFrame()
    {
        foreach (var list in _lists) list?.OnFrame();
    }

    private void Toggle()
    {
        if (_popup is not null) _popup.Visible = !_popup.Visible;
    }

    private void Pick(int index)
    {
        Close();
        if (index < 0 || index >= _items.Count || index == SelectedIndex) return;
        SelectedIndex = index;
        Show();
        Changed?.Invoke();
    }

    /// <summary>The chosen item on the button; the items down the columns, the chosen one highlighted; the panel fitted
    /// to the rows it shows.</summary>
    private void Show()
    {
        UiBits.Set(_value, _items.Count > 0 ? _items[SelectedIndex] : string.Empty, WindowLayout.Current.SourceWidth - 44f, TextFit.Normal, Theme.Text);
        _rowsPerColumn = Math.Max(1, (_items.Count + Columns - 1) / Columns);
        for (int i = 0; i < Columns; i++)
        {
            var rows = _items.Skip(i * _rowsPerColumn).Take(_rowsPerColumn).Select(t => new ListRow(t, Theme.Text)).ToList();
            int selected = SelectedIndex - i * _rowsPerColumn;
            _lists[i]?.SetRows(rows, selected >= 0 && selected < rows.Count ? selected : -1);
        }
        _popup?.SetSize(Columns * ColumnWidth + 10f, Math.Min(_rowsPerColumn, RowsShown) * Theme.RowHeight + 10f);
    }

    public void Dispose()
    {
        Changed = null;
        foreach (var list in _lists) list?.Dispose();
    }
}
