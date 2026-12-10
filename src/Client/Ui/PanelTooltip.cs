using System.Globalization;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>
/// The window's own hover tooltip, drawn by the <c>atc_tooltip</c> frame in Panel.ui. LECE 1.6.0's shared tooltip
/// overlay gives each line a 320-unit Fonts.Normal label 20 units apart and wraps at 46 characters, about twice what
/// fits, so every long line wrapped inside its label over its neighbours, and the overlay showed up far from the
/// hovered control. This one wraps its lines to fit (<see cref="TextFit"/>) and stays inside the window, next to the
/// hovered control. Same shape as <see cref="ITooltipService.AttachTooltip"/>; game thread.
/// </summary>
public static class PanelTooltip
{
    private sealed class Entry(IUiControl control, Func<TooltipContent?> content)
    {
        public IUiControl Control { get; } = control;
        public Func<TooltipContent?> Content { get; } = content;
    }

    /// <summary>Lines the frame has (tooltip_line_0..N-1 in Panel.ui).</summary>
    public const int MaxLines = 24;
    private static float PanelWidth => WindowLayout.Current.Window;
    private const float Width = 720f;
    private const float Pad = 12f;
    private const float TitleHeight = 34f;
    private const float LineHeight = 26f;
    private const float SectionGap = 8f;
    private const float TitleCharWidth = 17f; // Fonts.NormalSC, on the generous side
    public static readonly int LineChars = TextFit.Chars(Width - 2 * Pad, TextFit.Small);

    private static readonly List<Entry> Entries = [];
    private static IClientContext? _context;
    private static IUiWindow? _window;
    private static IUiControl? _frame;
    private static ILabel? _title;
    private static readonly ILabel?[] Lines = new ILabel?[MaxLines];
    private static Entry? _shown;
    /// <summary>Where the frame should be, in the window's units, and what is added to SetPosition to get it there.</summary>
    private static (float X, float Y) _want, _correction;
    private static int _fixes;
    private static volatile IUiControl? _hovered;

    public static void Initialize(IClientContext context)
    {
        _context = context;
        // Listening also keeps LECE reading the hover each frame.
        context.Game.Hover.HoverChanged += OnHoverChanged;
    }

    public static void Shutdown()
    {
        if (_context is { } context) context.Game.Hover.HoverChanged -= OnHoverChanged;
        _context = null;
        Unbind();
    }

    /// <summary>Uses <paramref name="window"/>'s atc_tooltip frame from now on (the window just opened).</summary>
    public static void Bind(IUiWindow window)
    {
        Unbind();
        _window = window;
        _frame = window.Find<IUiControl>("atc_tooltip");
        _title = window.Find<ILabel>("tooltip_title");
        for (int i = 0; i < MaxLines; i++) Lines[i] = window.Find<ILabel>($"tooltip_line_{i}");
        if (_frame is null) _context?.Logger.Warn("Panel.ui has no atc_tooltip frame; tooltips are off.");
        Hide();
    }

    /// <summary>Forgets the window and every tooltip (the window closed).</summary>
    public static void Unbind()
    {
        Entries.Clear();
        _shown = null;
        _window = null;
        _frame = null;
        _title = null;
        Array.Clear(Lines);
    }

    /// <summary>Shows <paramref name="content"/>'s tooltip while <paramref name="control"/> is hovered; nothing while it
    /// returns null. Dispose to stop.</summary>
    public static IDisposable Attach(IUiControl control, Func<TooltipContent?> content)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(content);
        var entry = new Entry(control, content);
        Entries.Add(entry);
        return new Detach(entry);
    }

    private sealed class Detach(Entry entry) : IDisposable
    {
        public void Dispose()
        {
            Entries.Remove(entry);
            if (ReferenceEquals(_shown, entry)) Hide();
        }
    }

    private static void OnHoverChanged(HoverChangedEventArgs args) => _hovered = args.Control;

    /// <summary>Shows, moves or hides the tooltip for what is hovered now. Game thread, each frame.</summary>
    public static void OnFrame()
    {
        if (_frame is null || _window is not { IsOpen: true }) return;
        Entry? entry = Find(_hovered);
        if (ReferenceEquals(entry, _shown))
        {
            try { Calibrate(); }
            catch (Exception) { _fixes = 3; }
            return;
        }
        if (entry is null)
        {
            Hide();
            return;
        }
        TooltipContent? content;
        try { content = entry.Content(); }
        catch (Exception) { content = null; }
        if (content is null)
        {
            Hide();
            _shown = entry; // nothing to show for it; ask again once the hover moves
            return;
        }
        try
        {
            Show(entry, content);
        }
        catch (Exception ex)
        {
            _context?.Logger.Warn($"Tooltip failed: {ex.Message}");
            Hide();
        }
    }

    private static Entry? Find(IUiControl? hovered)
    {
        if (hovered is null) return null;
        nint handle;
        try { handle = hovered.NativeHandle; }
        catch (Exception) { handle = 0; }
        for (int i = Entries.Count - 1; i >= 0; i--)
        {
            IUiControl control = Entries[i].Control;
            if (ReferenceEquals(control, hovered)) return Entries[i];
            try
            {
                if (handle != 0 && control.NativeHandle == handle) return Entries[i];
            }
            catch (Exception)
            {
                // A control already gone.
            }
        }
        return null;
    }

    /// <summary>The lines to draw: text, colour and whether a section gap comes before it.</summary>
    public static IReadOnlyList<(string Text, string Colour, bool GapBefore)> Layout(TooltipContent content)
    {
        var lines = new List<(string, string, bool)>();
        bool gap = false;
        foreach (TooltipSection section in content.Sections)
        {
            if (section?.Lines is not { Count: > 0 }) continue;
            gap = lines.Count > 0 && section.PrependSeparator;
            foreach (TooltipLine line in section.Lines)
            {
                string colour = Colour(line);
                IReadOnlyList<string> parts = TextFit.Wrap((line.Text ?? string.Empty).Replace("\\n", " ", StringComparison.Ordinal), LineChars);
                if (parts.Count == 0) parts = [string.Empty];
                foreach (string part in parts)
                {
                    if (lines.Count == MaxLines) return Cut(lines);
                    lines.Add((part, colour, gap));
                    gap = false;
                }
            }
        }
        return lines;
    }

    private static List<(string, string, bool)> Cut(List<(string Text, string Colour, bool Gap)> lines)
    {
        (string text, string colour, bool gap) = lines[^1];
        lines[^1] = (TextFit.Fit(text + "...", LineChars), colour, gap);
        return [.. lines];
    }

    private static string Colour(TooltipLine line)
    {
        if (!string.IsNullOrWhiteSpace(line.Color)) return line.Color;
        if (line.RgbaColor != 0)
        {
            uint c = line.RgbaColor;
            return string.Create(CultureInfo.InvariantCulture, $"rgb({(c >> 24) & 0xFF}, {(c >> 16) & 0xFF}, {(c >> 8) & 0xFF})");
        }
        return Theme.Text;
    }

    private static void Show(Entry entry, TooltipContent content)
    {
        IUiControl frame = _frame!;
        float y = Pad;
        bool hasTitle = !string.IsNullOrWhiteSpace(content.Title);
        if (_title is not null)
        {
            _title.Visible = hasTitle;
            if (hasTitle)
            {
                _title.Text = TextFit.Fit(content.Title, Width - 2 * Pad, TitleCharWidth);
                _title.ForegroundColor = content.TitleColor ?? Theme.Gold;
                y += TitleHeight;
            }
        }

        IReadOnlyList<(string Text, string Colour, bool GapBefore)> lines = Layout(content);
        float height = y + Pad + lines.Count * LineHeight + lines.Count(l => l.GapBefore) * SectionGap;
        frame.SetSize(Width, height);
        if (_title is not null && hasTitle) Place(_title, Width, height, Width - 2 * Pad, TitleHeight, Pad, Pad);
        for (int i = 0; i < MaxLines; i++)
        {
            if (Lines[i] is not { } label) continue;
            if (i >= lines.Count)
            {
                label.Visible = false;
                continue;
            }
            if (lines[i].GapBefore) y += SectionGap;
            label.Text = lines[i].Text;
            label.ForegroundColor = lines[i].Colour;
            Place(label, Width, height, Width - 2 * Pad, LineHeight, Pad, y);
            label.Visible = true;
            y += LineHeight;
        }

        // The hovered control's rect is in screen UI units, the frame's location in the window's own.
        UiRect panel = _window!.Rect;
        UiRect anchor = entry.Control.Rect;
        float scale = panel.Width > 0f ? panel.Width / PanelWidth : 1f;
        if (scale is < 0.25f or > 4f) scale = 1f;
        float panelHeight = panel.Height > 0f ? panel.Height / scale : 1440f;
        float left = (anchor.X - panel.X) / scale, top = (anchor.Y - panel.Y) / scale;
        float right = left + anchor.Width / scale, bottom = top + anchor.Height / scale;

        float x = right + 10f;
        if (x + Width > PanelWidth - 4f) x = left - Width - 10f; // no room on the right: the left
        float ty = top;
        if (x < 4f)
        {
            // No room on either side: below the control, else above it.
            x = left;
            ty = bottom + 6f;
            if (ty + height > panelHeight - 4f) ty = top - height - 6f;
        }
        x = Math.Clamp(x, 4f, Math.Max(4f, PanelWidth - Width - 4f));
        ty = Math.Clamp(ty, 4f, Math.Max(4f, panelHeight - height - 4f));

        frame.SetSize(Width, height);
        _want = (x, ty);
        _fixes = 0;
        Place(frame, PanelWidth, panelHeight, Width, height, x + _correction.X, ty + _correction.Y);
        frame.Visible = true;
        _shown = entry;
    }

    /// <summary>
    /// Puts <paramref name="control"/> (<paramref name="width"/> x <paramref name="height"/>) with its top-left corner at
    /// (<paramref name="x"/>, <paramref name="y"/>) in a parent of <paramref name="parentWidth"/> x
    /// <paramref name="parentHeight"/>. Under LECE 1.6.0 SetPosition is an offset from where the control sits centred in
    /// its parent (measured in game: a 720-wide tooltip set to x=422 in a 1460-wide window drew at x=792).
    /// </summary>
    private static void Place(IUiControl control, float parentWidth, float parentHeight, float width, float height, float x, float y) =>
        control.SetPosition(x - (parentWidth - width) / 2f, y - (parentHeight - height) / 2f);

    /// <summary>Should the frame not land where it was put (another LECE build placing differently), moves it by what
    /// it missed, a few times at most; the correction is kept for the next tooltip.</summary>
    private static void Calibrate()
    {
        if (_shown is null || _frame is not { } frame || _window is not { } window || _fixes >= 3) return;
        UiRect panel = window.Rect, rect = frame.Rect;
        if (panel.Width <= 0f || rect.Width <= 0f) return;
        float scale = panel.Width / PanelWidth;
        float dx = _want.X - (rect.X - panel.X) / scale, dy = _want.Y - (rect.Y - panel.Y) / scale;
        if (Math.Abs(dx) < 3f && Math.Abs(dy) < 3f) return;
        _fixes++;
        _correction = (_correction.X + dx, _correction.Y + dy);
        float panelHeight = panel.Height / scale, height = rect.Height / scale;
        Place(frame, PanelWidth, panelHeight, Width, height, _want.X + _correction.X, _want.Y + _correction.Y);
    }

    private static void Hide()
    {
        _shown = null;
        try
        {
            if (_frame is not null) _frame.Visible = false;
        }
        catch (Exception)
        {
            // The window is going away.
        }
    }
}
