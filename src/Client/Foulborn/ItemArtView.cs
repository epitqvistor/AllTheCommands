using DualMod.AllTheCommands.Client.Ui;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Foulborn;

/// <summary>
/// The chosen item's inventory art beside its name card in the preview (gen_ui.py: preview_art_host), as large as its
/// inventory footprint or shrunk to the host. Hidden while the server sends no art path.
/// </summary>
public sealed class ItemArtView : IDisposable
{
    /// <summary>One inventory cell, in UI units.</summary>
    public const float Cell = 70f;

    private readonly IUiControl? _host;
    private readonly float _width, _height;
    private IUiWindow? _art;
    private string? _shown;
    private bool _hasArt, _hidden;

    /// <summary>Keeps the art off the screen, whatever item is shown.</summary>
    public bool Hidden
    {
        get => _hidden;
        set
        {
            _hidden = value;
            if (_host is not null) _host.Visible = _hasArt && !_hidden;
        }
    }

    public ItemArtView(IUiControl layout, float width, float height)
    {
        _host = layout.Find<IUiControl>("preview_art_host");
        _width = width;
        _height = height;
    }

    public void Show(string? path, int cellsWide, int cellsHigh)
    {
        if (_host is null) return;
        _hasArt = path is not null;
        _host.Visible = _hasArt && !_hidden;
        if (path is null || path == _shown) return;
        _shown = path;
        _art?.Close();
        var (w, h) = Fit(cellsWide, cellsHigh, _width, _height);
        _art = ItemArt.Show(_host, path, w, h);
    }

    /// <summary>The art's size: <see cref="Cell"/> per inventory cell (at least one), shrunk to the box keeping its shape.</summary>
    public static (float Width, float Height) Fit(int cellsWide, int cellsHigh, float boxWidth, float boxHeight)
    {
        float w = Math.Max(1, cellsWide) * Cell, h = Math.Max(1, cellsHigh) * Cell;
        float scale = Math.Min(1f, Math.Min(boxWidth / w, boxHeight / h));
        return (w * scale, h * scale);
    }

    public void Dispose()
    {
        // Closed while its host is still there (the window closes after its pages are disposed).
        if (!UiTeardown.GameUiFreed) _art?.Close();
        _art = null;
    }
}
