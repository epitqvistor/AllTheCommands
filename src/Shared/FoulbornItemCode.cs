using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DualMod.AllTheCommands.Shared;

/// <summary>
/// An item as one line of text, for pasting into the Item Creator (free mode): a JSON object, optionally after "ATC:".
/// Made by hand, by a tool (for example one that converts Path of Building items) or copied
/// from the Creator itself.
/// <code>
/// {"base":"Metadata/Items/Armours/BodyArmours/BodyStr15","rarity":"rare","ilvl":84,"quality":20,
///  "states":["mirrored"],"sockets":"BRGBRR",
///  "mods":[{"id":"FireResist1","v":[25244],"f":true},{"id":"IncreasedLife7","v":[200]},{"id":"Impl","s":"i","v":[1]}]}
/// </code>
/// "unique" (a unique's name) replaces "base". A mod's "s" is "i" for an implicit, "e" for an enchantment, "s" for a scourge modifier, else it is an explicit; "f" fractures
/// it. Also "corrupted", "vestigial", "foulborn" (true/false; left out: follows the modifiers).
/// </summary>
public sealed record FoulbornItemCode(string? Unique, string? BaseId, string Rarity, int ItemLevel, int Quality, bool Corrupted,
    bool Vestigial, bool? Foulborn, IReadOnlyList<string> States, string? Sockets, IReadOnlyList<FoulbornItemCode.Mod> Mods)
{
    public sealed record Mod(string Id, bool Implicit, IReadOnlyList<int> Values, bool Fractured, bool Enchant = false,
        bool Scourge = false);

    /// <summary>A skill gem by name ("gem": any variant, Awakened ones included); <see cref="GemLevel"/> up to one past the
    /// gem's cap (the cap + 1 is the corrupted level), <see cref="Quality"/> its quality; <see cref="Corrupted"/> corrupts it
    /// at any level.</summary>
    public string? Gem { get; init; }

    public int GemLevel { get; init; } = 1;

    /// <summary>Any other item by its base name ("item": a tattoo, a runegraft, currency...), made as the game makes a new one.</summary>
    public string? Item { get; init; }

    /// <summary>A gem or a plain item rather than a unique or base with modifiers.</summary>
    public bool IsSimple => Gem is not null || Item is not null;

    public const string Prefix = "ATC:";

    /// <summary>Reads a code; null with why when it is not one.</summary>
    public static FoulbornItemCode? Parse(string? text, out string? error)
    {
        error = null;
        text = (text ?? string.Empty).Trim();
        if (text.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) text = text[Prefix.Length..].Trim();
        if (text.Length > FoulbornProtocol.MaxCodeLength)
        {
            error = $"The item code is longer than {FoulbornProtocol.MaxCodeLength} characters.";
            return null;
        }
        if (!text.StartsWith('{'))
        {
            error = "The clipboard holds no item code (a JSON object, optionally after \"ATC:\").";
            return null;
        }
        try
        {
            using var doc = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            JsonElement o = doc.RootElement;
            string? Str(string name) => o.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
            // Whole numbers written as floats ("ilvl": 84.0, as converters often write them) are read like the modifier values.
            int Int(string name, int fallback) => o.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number ? Whole(p) : fallback;
            bool? Bool(string name) => o.TryGetProperty(name, out var p) && p.ValueKind is JsonValueKind.True or JsonValueKind.False ? p.GetBoolean() : null;

            string? unique = Str("unique"), baseId = Str("base");
            if (Str("gem") is { Length: > 0 } gem)
                return new FoulbornItemCode(null, null, "normal", 1, Math.Clamp(Int("quality", 0), 0, 100), Bool("corrupted") ?? false, false, null, [], null, [])
                    { Gem = gem, GemLevel = Math.Clamp(Int("level", 1), 1, 100) };
            if (Str("item") is { Length: > 0 } item)
                return new FoulbornItemCode(null, null, "normal", 1, 0, false, false, null, [], null, []) { Item = item };
            if (string.IsNullOrWhiteSpace(unique) && string.IsNullOrWhiteSpace(baseId))
            {
                error = "The item code names no \"unique\", \"base\", \"gem\" or \"item\".";
                return null;
            }
            var states = new List<string>();
            if (o.TryGetProperty("states", out var st) && st.ValueKind == JsonValueKind.Array)
                foreach (var s in st.EnumerateArray())
                    if (s.GetString() is { } name && FoulbornStates.All.Contains(name.ToLowerInvariant())) states.Add(name.ToLowerInvariant());
            var mods = new List<Mod>();
            if (o.TryGetProperty("mods", out var ms) && ms.ValueKind == JsonValueKind.Array)
                foreach (var m in ms.EnumerateArray())
                {
                    if (mods.Count >= FoulbornProtocol.MaxFreeSpecMods)
                    {
                        error = $"The item code has more than {FoulbornProtocol.MaxFreeSpecMods} modifiers.";
                        return null;
                    }
                    if (!m.TryGetProperty("id", out var id) || id.GetString() is not { Length: > 0 } modId) continue;
                    var values = m.TryGetProperty("v", out var v) && v.ValueKind == JsonValueKind.Array
                        ? v.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.Number ? Whole(x)
                            : throw new FormatException($"\"{modId}\" has a value that is not a number.")).ToList() : [];
                    string section = m.TryGetProperty("s", out var sec) ? sec.GetString() ?? "" : "";
                    bool isImplicit = section.StartsWith('i'), isEnchant = section.StartsWith('e'), isScourge = section.StartsWith('s');
                    bool fractured = m.TryGetProperty("f", out var f) && f.ValueKind == JsonValueKind.True;
                    mods.Add(new Mod(modId, isImplicit, values, fractured && !isImplicit && !isEnchant && !isScourge, isEnchant, isScourge));
                }
            return new FoulbornItemCode(string.IsNullOrWhiteSpace(unique) ? null : unique, string.IsNullOrWhiteSpace(unique) ? baseId : null,
                (Str("rarity") ?? "rare").ToLowerInvariant(), Math.Clamp(Int("ilvl", 84), 1, 100),
                Math.Clamp(Int("quality", 0), 0, FoulbornProtocol.MaxFreeQuality), Bool("corrupted") ?? false, Bool("vestigial") ?? false,
                Bool("foulborn"), states, Str("sockets"), mods);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            error = "The item code is not valid JSON: " + ex.Message;
            return null;
        }
    }

    /// <summary>A JSON number as a whole number: rounded, and kept inside the int range (a value past it is out of every
    /// limit anyway and is refused by the checks that follow).</summary>
    static int Whole(JsonElement number)
    {
        double d = number.GetDouble();
        if (!double.IsFinite(d)) throw new FormatException("A number is out of range.");
        return (int)Math.Clamp(Math.Round(d, MidpointRounding.AwayFromZero), int.MinValue, int.MaxValue);
    }

    /// <summary>The free-mode spec the code describes (the server builds codes straight from it).</summary>
    /// <param name="lookup">The game data's modifier of an id: a scourge modifier that is a Crucible one then takes its
    /// slot (<see cref="CrucibleSlots"/>).</param>
    public FbSpec ToSpec(Func<string, FbModInfo?>? lookup = null)
    {
        int[] crucible = CrucibleSlots(Mods, lookup ?? (_ => null));
        return ToSpec(crucible);
    }

    /// <summary>For each modifier of a code, the Crucible slot it takes, or -1. A code marks Crucible modifiers as scourge
    /// ones, so older versions read it; a scourge modifier that is no Crucible one, is past its range, or finds no slot
    /// stays one.</summary>
    public static int[] CrucibleSlots(IReadOnlyList<Mod> mods, Func<string, FbModInfo?> lookup) =>
        CrucibleItems.Place([.. mods.Select(m => m.Scourge && lookup(m.Id) is { } info && CrucibleItems.IsNode(info, m.Values) ? info.Crucible : null)]);

    FbSpec ToSpec(int[] crucible) => new(Unique is not null ? FoulbornMode.Unique : FoulbornMode.Base, Unique ?? "", BaseId ?? "",
        Unique is not null ? "unique" : Rarity, ItemLevel, Quality, Corrupted,
        [.. Mods.Select((m, i) => new FbModChoice(m.Id, crucible[i] >= 0 ? FoulbornRole.Crucible : m.Enchant ? FoulbornRole.FreeEnchant : m.Scourge ? FoulbornRole.FreeScourge
                : m.Implicit ? FoulbornRole.FreeImplicit : FoulbornRole.FreeExplicit,
            m.Values, crucible[i], m.Fractured))],
        Volatile: false, Free: true, Vestigial: Vestigial, Foulborn: Foulborn, States: States.Count > 0 ? States : null,
        Sockets: string.IsNullOrWhiteSpace(Sockets) ? null : Sockets);

    /// <summary>Every item code in a text, in order: each starts a line with "ATC:" or "{" and runs to the end of its JSON
    /// value, on one line or pretty-printed over several (both mixed in one text, with gem lines, commands and comments
    /// around them). A start whose JSON does not end is taken as its line, so Parse says what is wrong with it.</summary>
    public static List<string> Lines(string? text) => Scan(text).Codes;

    /// <summary>The pasted slash commands: lines outside the item codes whose first word is "/name" (a "// comment" or a
    /// path is not one).</summary>
    public static List<string> Commands(string? text) => Scan(text).Commands;

    static readonly Regex CommandLine = new(@"^/[A-Za-z_][A-Za-z0-9_]*(\s|$)", RegexOptions.CultureInvariant);

    static (List<string> Codes, List<string> Commands) Scan(string? text)
    {
        text ??= "";
        var codes = new List<string>();
        var commands = new List<string>();
        int at = 0;
        while (at < text.Length)
        {
            int end = text.IndexOf('\n', at);
            if (end < 0) end = text.Length;
            string line = text[at..end].Trim();
            int start = at;
            while (start < end && char.IsWhiteSpace(text[start])) start++;
            bool prefixed = line.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);
            if (prefixed || line.StartsWith('{'))
            {
                int json = prefixed ? start + Prefix.Length : start;
                while (json < text.Length && char.IsWhiteSpace(text[json])) json++;
                int length = JsonLength(text, json);
                if (length > 0)
                {
                    codes.Add(text[start..(json + length)].Trim());
                    // Whatever follows the value on its last line (a comment) is read like any other text.
                    at = json + length;
                    continue;
                }
                codes.Add(line);
            }
            else if (CommandLine.IsMatch(line)) commands.Add(line);
            at = end + 1;
        }
        return (codes, commands);
    }

    /// <summary>The length in characters of the JSON object starting at <paramref name="start"/>, or 0 when there is none
    /// (or it is longer than a code may be).</summary>
    static int JsonLength(string text, int start)
    {
        if (start >= text.Length || text[start] != '{') return 0;
        byte[] bytes = Encoding.UTF8.GetBytes(text, start, Math.Min(text.Length - start, FoulbornProtocol.MaxCodeLength + 1));
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        try
        {
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) return 0;
            reader.Skip();
            return Encoding.UTF8.GetCharCount(bytes, 0, (int)reader.BytesConsumed);
        }
        catch (JsonException)
        {
            return 0;
        }
    }

    /// <summary>Writes a code (what Copy puts on the clipboard).</summary>
    public string Write()
    {
        var o = new Dictionary<string, object?>();
        if (Gem is not null)
        {
            (o["gem"], o["level"], o["quality"]) = (Gem, GemLevel, Quality);
            if (Corrupted) o["corrupted"] = true;
            return Prefix + JsonSerializer.Serialize(o);
        }
        if (Item is not null) return Prefix + JsonSerializer.Serialize(new { item = Item });
        if (Unique is not null) o["unique"] = Unique; else o["base"] = BaseId;
        o["rarity"] = Rarity;
        o["ilvl"] = ItemLevel;
        if (Quality != 0) o["quality"] = Quality;
        if (Corrupted) o["corrupted"] = true;
        if (Vestigial) o["vestigial"] = true;
        if (Foulborn is { } fb) o["foulborn"] = fb;
        if (States.Count > 0) o["states"] = States;
        if (!string.IsNullOrWhiteSpace(Sockets)) o["sockets"] = Sockets;
        o["mods"] = Mods.Select(m =>
        {
            var d = new Dictionary<string, object> { ["id"] = m.Id, ["v"] = m.Values };
            if (m.Implicit) d["s"] = "i";
            if (m.Enchant) d["s"] = "e";
            if (m.Scourge) d["s"] = "s";
            if (m.Fractured) d["f"] = true;
            return d;
        }).ToList();
        return Prefix + JsonSerializer.Serialize(o);
    }
}
