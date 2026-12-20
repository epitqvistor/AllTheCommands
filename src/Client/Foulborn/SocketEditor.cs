namespace DualMod.AllTheCommands.Client.Foulborn;

/// <summary>
/// A free-mode item's sockets as the socket popup edits them, in the notation item codes and the server use: R G B W A
/// (abyssal) D (delve) per socket, one word per link group ("RRG A"). Sockets are filled in order, abyssal sockets are
/// never linked (as in the game), and there are at most <see cref="Most"/>. Immutable: each edit returns a new editor.
/// An empty layout means the base's own sockets.
/// </summary>
public sealed class SocketEditor
{
    /// <summary>The most sockets an item has (the server's FreeSockets.Most).</summary>
    public const int Most = 6;

    /// <summary>What a click on an ordinary socket turns it into; after A comes empty. D is never offered.</summary>
    private const string Cycle = "RGBWA";
    private const string Letters = "RGBWAD";

    private readonly char[] _colours;
    private readonly bool[] _links; // _links[i]: socket i linked to socket i + 1

    private SocketEditor(char[] colours, bool[] links)
    {
        _colours = colours;
        _links = links;
    }

    public static SocketEditor Empty { get; } = new([], []);

    /// <summary>The filled sockets in order, upper case.</summary>
    public IReadOnlyList<char> Colours => _colours;

    /// <summary>Socket <paramref name="edge"/> is linked to the next one.</summary>
    public bool Linked(int edge) => edge >= 0 && edge < _links.Length && _links[edge];

    /// <summary>Both sockets of the edge exist and neither is abyssal.</summary>
    public bool CanLink(int edge) =>
        edge >= 0 && edge + 1 < _colours.Length && _colours[edge] != 'A' && _colours[edge + 1] != 'A';

    /// <summary>Reads a layout; case, spacing and hyphens (the server drops them too) do not matter, and links touching
    /// an abyssal socket are dropped.</summary>
    public static bool TryParse(string? text, out SocketEditor editor, out string? error)
    {
        editor = Empty;
        error = null;
        var colours = new List<char>();
        var links = new List<bool>();
        foreach (string word in Normalise(text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            for (int i = 0; i < word.Length; i++)
            {
                char c = word[i];
                if (!Letters.Contains(c))
                {
                    error = $"Socket colour '{c}' is not one of R G B W A D.";
                    return false;
                }
                if (colours.Count > 0) links.Add(i > 0);
                colours.Add(c);
            }
        }
        if (colours.Count > Most)
        {
            error = $"At most {Most} sockets (the text has {colours.Count}).";
            return false;
        }
        editor = new SocketEditor([.. colours], [.. links]).WithoutAbyssalLinks();
        return true;
    }

    /// <summary>What the sockets button says for a draft's layout. <paramref name="exact"/> is false when the editor cannot
    /// show it as the server reads it (more than six sockets, an unknown letter, a link to an abyssal socket, all only
    /// from a hand-made code): the text is then shown as written, never as the base's own sockets.</summary>
    public static string Caption(string? layout, out bool exact)
    {
        exact = true;
        if (string.IsNullOrWhiteSpace(layout)) return "Sockets: base";
        if (TryParse(layout, out var editor, out _)
            && editor.Format() == string.Join(' ', Normalise(layout).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))
            return $"Sockets: {editor.Format()}";
        exact = false;
        return $"Sockets: {layout.Trim()}";
    }

    /// <summary>Upper case, without hyphens, as the server's ParseSockets reads it.</summary>
    private static string Normalise(string? text) => (text ?? "").ToUpperInvariant().Replace("-", "", StringComparison.Ordinal);

    /// <summary>The layout as text; "" for none (the base's own sockets).</summary>
    public string Format()
    {
        var text = new System.Text.StringBuilder();
        for (int i = 0; i < _colours.Length; i++)
        {
            if (i > 0 && !_links[i - 1]) text.Append(' ');
            text.Append(_colours[i]);
        }
        return text.ToString();
    }

    /// <summary>A click on a socket: the next empty one becomes R (unlinked); an ordinary one takes the next colour; an
    /// abyssal or delve one empties, with every socket after it.</summary>
    public SocketEditor Click(int socket)
    {
        if (socket < 0 || socket > _colours.Length) return this;
        if (socket == _colours.Length)
            return socket >= Most ? this : new SocketEditor([.. _colours, 'R'], socket == 0 ? [] : [.. _links, false]);
        char colour = _colours[socket];
        if (colour is 'A' or 'D')
            return new SocketEditor(_colours[..socket], _links[..Math.Max(0, socket - 1)]);
        char[] colours = [.. _colours];
        colours[socket] = Cycle[Cycle.IndexOf(colour) + 1];
        return new SocketEditor(colours, [.. _links]).WithoutAbyssalLinks();
    }

    /// <summary>Links or unlinks two neighbours; nothing where <see cref="CanLink"/> is false.</summary>
    public SocketEditor ToggleLink(int edge)
    {
        if (!CanLink(edge)) return this;
        bool[] links = [.. _links];
        links[edge] = !links[edge];
        return new SocketEditor(_colours, links);
    }

    private SocketEditor WithoutAbyssalLinks()
    {
        for (int i = 0; i < _links.Length; i++)
            if (_colours[i] == 'A' || _colours[i + 1] == 'A') _links[i] = false;
        return this;
    }
}
