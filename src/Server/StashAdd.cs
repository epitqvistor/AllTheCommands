#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace DualMod.AllTheCommands.Server;

/// <summary>The kinds of stash tab /stash_add makes (StashAddGatewayCommand.cs adds them): GM Commands' normal, premium and
/// quad, and the special ones the Gateway has a layout for.</summary>
public static class StashAdd
{
    /// <summary>One kind: what is typed, its StashType row, the name new tabs get ("Currency 1") and their colour, those of
    /// the tabs every account starts with.</summary>
    public sealed record Kind(string Token, byte Type, byte R, byte G, byte B)
    {
        public string Name => char.ToUpperInvariant(Token[0]) + Token[1..];
    }

    public const byte Unique = 4, Map = 5, Breach = 22;

    /// <summary>The most tabs one command adds, as GM Commands' own.</summary>
    public const int MaxCount = 10;

    public static readonly IReadOnlyList<Kind> Kinds =
    [
        new("normal", 0, 0x7c, 0x54, 0x36), new("premium", 1, 0x2c, 0x6e, 0xc8), new("quad", 7, 0x8a, 0x2b, 0xe2),
        new("currency", 3, 0xd2, 0xb4, 0x28), new("essence", 8, 0x3c, 0xb4, 0x50), new("fragment", 9, 0xa0, 0x3c, 0x3c),
        new("divination", 6, 0x3c, 0x78, 0xc8), new("map", Map, 0x50, 0x82, 0xb4), new("unique", Unique, 0xaf, 0x60, 0x25),
        new("gem", 18, 0x28, 0xa0, 0x78), new("flask", 17, 0xb4, 0x28, 0x28), new("delve", 12, 0x8c, 0x64, 0x3c),
        new("blight", 13, 0x5a, 0xa0, 0x3c), new("ultimatum", 14, 0xb4, 0x8c, 0x3c), new("delirium", 15, 0x78, 0x78, 0x78),
        new("breach", Breach, 0x8c, 0x3c, 0xb4),
    ];

    /// <summary>/stash_add &lt;kind&gt; [count]; a kind may also be given by its StashType row, as GM Commands takes it.</summary>
    public static (Kind Kind, int Count)? Parse(IReadOnlyList<string> args, out string? error)
    {
        error = null;
        string kinds = string.Join(", ", Kinds.Select(k => k.Token));
        if (args.Count is < 1 or > 2) error = $"/stash_add <kind> [count]. Kinds: {kinds}.";
        else if (Kinds.FirstOrDefault(k => k.Token.Equals(args[0], StringComparison.OrdinalIgnoreCase) || k.Type.ToString() == args[0]) is not { } kind)
            error = $"No tab kind \"{args[0]}\". Kinds: {kinds}.";
        else
        {
            int count = 1;
            if (args.Count == 1 || int.TryParse(args[1], out count) && count is >= 1 and <= MaxCount) return (kind, count);
            error = $"The count is 1 to {MaxCount}.";
        }
        return null;
    }

    /// <summary>Why the tabs cannot be added, or null. The server makes the pages maps are kept on for the stash's first Map
    /// tab only, so a second one would hold nothing.</summary>
    public static string? Refusal(Kind kind, int count, int visible, int cap, bool hasMap) =>
        kind.Type == Map && (hasMap || count > 1) ? hasMap
                ? "The stash has a Map tab already, and the server keeps maps in the first one only: no tab was added."
                : "The server keeps maps in one Map tab only: add a single one."
            : visible + count > cap ? $"The stash has {visible} tabs and at most {cap} are allowed (asked for {count}): no tab was added."
            : null;
}
