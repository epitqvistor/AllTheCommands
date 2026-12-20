namespace DualMod.AllTheCommands.Client.Foulborn;

/// <summary>
/// The free-mode Sockets box: a layout as /sockets takes it (R G B W, A for abyss, D for delve; letters in one word are
/// linked, dashes inside a word are ignored), written the way the server reads it ("RRGB BB"). How many sockets the base
/// takes is the server's to check (FreeSockets); the window only refuses what no item can have.
/// </summary>
public static class SocketInput
{
    /// <summary>The box's length: six letters with dashes and spaces between them.</summary>
    public const int MaxLength = 17;

    private const int Most = 6;

    /// <summary>The layout ("" for an empty box: the base's own sockets), or null and why not.</summary>
    public static string? Read(string text, out string? error)
    {
        error = null;
        var words = new List<string>();
        int count = 0;
        foreach (string raw in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            string word = raw.Replace("-", "").ToUpperInvariant();
            foreach (char c in word)
            {
                if ("RGBWAD".IndexOf(c) < 0)
                {
                    error = $"Socket colour '{c}' is not one of R G B W A D.";
                    return null;
                }
            }
            count += word.Length;
            if (word.Length > 0) words.Add(word);
        }
        if (count > Most)
        {
            error = $"An item has at most {Most} sockets ({count} typed).";
            return null;
        }
        return string.Join(' ', words);
    }
}

/// <summary>
/// The value a box last showed from the draft. A box is written only when the draft's value changes, so text the
/// player is still typing (not yet the draft's) is not written over when something else redraws the panel.
/// </summary>
public sealed class ShownValue
{
    private string _shown = "";

    /// <summary>True, and remembered, when <paramref name="value"/> is not what the box last showed.</summary>
    public bool Changed(string value)
    {
        if (value == _shown) return false;
        _shown = value;
        return true;
    }
}
