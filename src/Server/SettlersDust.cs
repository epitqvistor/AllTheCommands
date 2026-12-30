#nullable enable
using System.Collections.Generic;
using System.Globalization;

namespace DualMod.AllTheCommands.Server;

/// <summary>The argument of /dust (SettlersDustGatewayCommand.cs gives it).</summary>
public static class SettlersDust
{
    public const int Max = 1_000_000_000;

    /// <summary>/dust &lt;amount&gt;: 1 to <see cref="Max"/>, or null.</summary>
    public static int? Parse(IReadOnlyList<string> args) =>
        args.Count == 1 && int.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out int amount) && amount is >= 1 and <= Max
            ? amount : null;
}
