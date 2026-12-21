#nullable enable
// /shroud_walker: Headhunter's stolen Shroud Walker without its ambush. Compiled by LocalExile's ModHost against the
// live Gateway, like AllTheCommandsLocalExileEntry.cs.
//
// The UniqueBelts module keeps what Headhunter steals per player in a private table (UniqueBeltsFeature.Specials). A
// stolen Shroud Walker sets its state's ShroudWalkerUntil, and while that lies ahead the module's AreaTick teleports the
// character onto a nearby enemy every ~4 s and leaves a smoke cloud. For a character with the command off this clears
// that timer: on the kill that stole it (modules' Kill subscribers run before mods', so the module has written it by
// then) and on every area tick. A map's "Players have Shroud Walker" is the module's other condition and is left alone.
// The members are bound by reflection (StolenShroudBinding): a renamed one fails the binding and the command says so.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using DualMod.AllTheCommands.Server;
using DualMod.AllTheCommands.Shared;
using GameServer.Modding;

public sealed class ShroudWalkerGatewayCommand : IDisposable
{
    public const string Usage = "/shroud_walker [on | off] (dev: off stops the teleport and smoke of Headhunter's stolen Shroud Walker; no argument toggles; saved per character)";

    private readonly Action<string> _log;
    private readonly ToggleStore _off; // character names, saved (ToggleStore.ShroudWalkerOff)
    private readonly List<IDisposable> _hooks = [];
    private volatile StolenShroudBinding? _binding;
    private string? _error;

    private ShroudWalkerGatewayCommand(Action<string> log, ToggleStore toggles)
    {
        _log = log;
        _off = toggles;
        _binding = StolenShroudBinding.TryCreate(out _error);
        if (_binding is null) log($"[all-the-commands] /{AllTheCommandsProtocol.ShroudWalkerCommand} is unavailable: {_error}");
        AppDomain.CurrentDomain.AssemblyLoad += Rebind;
    }

    // The window's check (ServerAccess, Handler.ShroudWalker) on the player's own chat command table.
    public static IDisposable Register(string owner, ServerAccess access, Action<string> log, ToggleStore toggles)
    {
        var command = new ShroudWalkerGatewayCommand(log, toggles);
        command._hooks.Add(GameEvents.Command(owner, AllTheCommandsProtocol.ShroudWalkerCommand, Usage, (player, args) =>
            player.Commands!.Reply(access.Refusal(() => Program.Commands(player).Usages.Select(c => c.Name), Handler.ShroudWalker)
                ?? command.Set(player, args))));
        command._hooks.Add(GameEvents.Kill.Add(owner, kill => command.Clear(kill.Player)));
        command._hooks.Add(GameEvents.AreaTick.Add(owner, _ => (player, _) =>
        {
            command.Clear(player);
            return Task.CompletedTask;
        }));
        return command;
    }

    public void Dispose()
    {
        AppDomain.CurrentDomain.AssemblyLoad -= Rebind;
        foreach (var hook in _hooks) hook.Dispose();
        _hooks.Clear();
    }

    // A reload of the module loads a new assembly with tables of its own; the old one's are emptied.
    private void Rebind(object? sender, AssemblyLoadEventArgs e)
    {
        if (e.LoadedAssembly.GetType(StolenShroudBinding.FeatureType) is null) return;
        if (StolenShroudBinding.TryCreate(e.LoadedAssembly, out string? error) is { } binding)
            (_binding, _error) = (binding, null);
        else
        {
            (_binding, _error) = (null, error);
            _log($"[all-the-commands] /{AllTheCommandsProtocol.ShroudWalkerCommand} is unavailable after a UniqueBelts reload: {error}");
        }
    }

    private string Set(Player player, string[] args)
    {
        if (_binding is null) return "Shroud Walker does not work with this LocalExile version; see the server log.";
        if (player.Character.Name is not { Length: > 0 } name) return "The character is not in game.";
        if (AutoDoors.Wanted(!_off.Contains(ToggleStore.ShroudWalkerOff, name), args) is not { } on) return $"Usage: {Usage}";
        _off.Set(ToggleStore.ShroudWalkerOff, name, !on);
        return on ? "Headhunter's Shroud Walker on, as in the game. Saved for this character." : "Headhunter's Shroud Walker off: no teleport, no smoke. Every other stolen modifier still works. Saved for this character.";
    }

    private void Clear(Player player)
    {
        if (_off.IsEmpty(ToggleStore.ShroudWalkerOff) || _binding is not { } binding) return;
        if (player.Character.Name is not { Length: > 0 } name || !_off.Contains(ToggleStore.ShroudWalkerOff, name)) return;
        try
        {
            binding.Clear(player);
        }
        catch (Exception ex)
        {
            // Off for everyone, or the same error would come ten times a second.
            _binding = null;
            _log($"[all-the-commands] /{AllTheCommandsProtocol.ShroudWalkerCommand} failed and is unavailable: {ex}");
        }
    }
}

/// <summary>The private parts of the UniqueBelts module that /shroud_walker needs.</summary>
public sealed class StolenShroudBinding
{
    public const string FeatureType = "UniqueBeltsFeature";

    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    private readonly object _specials;
    private readonly MethodInfo _find;
    private readonly FieldInfo _until;

    private StolenShroudBinding(Assembly belts)
    {
        Type feature = Need(belts.GetType(FeatureType), FeatureType);
        Type state = Need(feature.GetNestedType("StolenSpecialState", Any), "StolenSpecialState");
        _specials = Need(Need(feature.GetField("Specials", Any), "Specials").GetValue(null), "Specials");
        _find = Need(_specials.GetType().GetMethod("TryGetValue"), "Specials.TryGetValue");
        if (_find.GetParameters() is not [{ } key, _] || key.ParameterType != typeof(Player))
            throw new MissingMemberException("Specials is not kept per Player");
        _until = Need(state.GetField("ShroudWalkerUntil", Any), "StolenSpecialState.ShroudWalkerUntil");
        if (_until.FieldType != typeof(double)) throw new MissingMemberException($"ShroudWalkerUntil is a {_until.FieldType}");
    }

    /// <summary>The newest loaded UniqueBelts module; null, and what is missing, when there is none or it works another way.</summary>
    public static StolenShroudBinding? TryCreate(out string? error) =>
        AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(a => a.GetType(FeatureType) is not null) is { } belts
            ? TryCreate(belts, out error)
            : Fail("the UniqueBelts module is not loaded", out error);

    public static StolenShroudBinding? TryCreate(Assembly belts, out string? error)
    {
        try
        {
            error = null;
            return new StolenShroudBinding(belts);
        }
        catch (Exception ex)
        {
            return Fail(ex.Message, out error);
        }
    }

    /// <summary>Ends the player's stolen Shroud Walker; true when one was running. Creates no state.</summary>
    public bool Clear(Player player)
    {
        object?[] args = [player, null];
        if (_find.Invoke(_specials, args) is not true || args[1] is not { } state || (double)_until.GetValue(state)! <= 0) return false;
        _until.SetValue(state, 0.0);
        return true;
    }

    private static StolenShroudBinding? Fail(string why, out string? error)
    {
        error = why;
        return null;
    }

    private static T Need<T>(T? found, string name) where T : class =>
        found ?? throw new MissingMemberException($"the UniqueBelts module has no {name}");
}
