#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;

namespace DualMod.AllTheCommands.Server;

/// <summary>The argument rules of /wombgifts and /hiveblood (BreachGiftsGatewayCommand.cs does the giving).</summary>
public static class BreachGifts
{
    /// <summary>The four Wombgifts of 3.29 (BrequelFruitTypes): command word, BaseItemTypes Id. The Growing Wombgift
    /// left the game in 3.27.0i, so it is not here.</summary>
    public static readonly IReadOnlyList<(string Word, string BaseId)> Kinds =
    [
        ("provisioning", "Metadata/Items/Chayula/EquipmentFruit"),
        ("lavish", "Metadata/Items/Chayula/CurrencyFruit"),
        ("ancient", "Metadata/Items/Chayula/UniqueItemFruit"),
        ("mysterious", "Metadata/Items/Chayula/MiscFruit"),
    ];

    public const int MaxCount = 60, DefaultCount = 1, MinLevel = 1, MaxLevel = 100, DefaultLevel = 83;

    public sealed record WombgiftOrder(IReadOnlyList<string> BaseIds, int Count, int Level);

    /// <summary>/wombgifts [kind | all] [count] [level]: each part optional but in this order; null when a part is wrong.</summary>
    public static WombgiftOrder? ParseWombgifts(IReadOnlyList<string> args)
    {
        int i = 0;
        List<string> ids = [.. AllIds()];
        if (i < args.Count && !IsNumber(args[i]))
        {
            string word = args[i++].Trim().ToLowerInvariant();
            if (word != "all")
            {
                ids.Clear();
                foreach (var (w, id) in Kinds) if (w == word) ids.Add(id);
                if (ids.Count == 0) return null;
            }
        }
        int count = DefaultCount, level = DefaultLevel;
        if (i < args.Count) { if (!TryInt(args[i++], 1, MaxCount, out count)) return null; }
        if (i < args.Count) { if (!TryInt(args[i++], MinLevel, MaxLevel, out level)) return null; }
        return i == args.Count ? new WombgiftOrder(ids, count, level) : null;
    }

    /// <summary>/hiveblood [amount | max]: how much to add (int.MaxValue for max, the default); null when wrong.</summary>
    public static int? ParseHiveblood(IReadOnlyList<string> args) => args switch
    {
        [] => int.MaxValue,
        [var a] when a.Trim().Equals("max", StringComparison.OrdinalIgnoreCase) => int.MaxValue,
        [var a] when TryInt(a, 1, int.MaxValue, out int n) => n,
        _ => null,
    };

    /// <summary>How much to award: the amount asked, but never past what the capacity leaves room for.</summary>
    public static int ToAward(int asked, int balance, int capacity) => Math.Max(0, Math.Min(asked, capacity - Math.Max(0, balance)));

    static IEnumerable<string> AllIds() { foreach (var (_, id) in Kinds) yield return id; }

    static bool IsNumber(string s) => int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out _);

    static bool TryInt(string s, int min, int max, out int value) =>
        int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value >= min && value <= max;
}
