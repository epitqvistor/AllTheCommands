#nullable enable
// /auto_doors: shut doors open as the character comes near. Compiled by LocalExile's ModHost against the live Gateway,
// like AllTheCommandsLocalExileEntry.cs.
//
// The Game module's CampaignDoors owns the ordinary doors and smashable barriers. What a click ends in
// (OpenDoorLocked, under the area's Gate) is private, and the public way (Use) walks the character to the door, so it is
// bound by reflection (CampaignDoorsBinding). Types are looked up by name: a renamed one fails the binding and the
// command says so, instead of failing this mod's compilation.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using DualMod.AllTheCommands.Server;
using DualMod.AllTheCommands.Shared;
using GameServer.Modding;

public sealed class AutoDoorsGatewayCommand : IDisposable
{
    public const string Usage = "/auto_doors [on | off] (dev: doors and smashable barriers open as you come near; no argument toggles; saved per character)";

    private readonly Action<string> _log;
    private readonly CampaignDoorsBinding? _doors;
    private readonly ToggleStore _on; // character names, saved (ToggleStore.AutoDoors)
    private readonly List<IDisposable> _hooks = [];

    private AutoDoorsGatewayCommand(Action<string> log, ToggleStore toggles)
    {
        _log = log;
        _on = toggles;
        _doors = CampaignDoorsBinding.TryCreate(out string? error);
        if (_doors is null) log($"[all-the-commands] /{AllTheCommandsProtocol.AutoDoorsCommand} is unavailable: {error}");
    }

    // The window's check (ServerAccess, Handler.AutoDoors) on the player's own chat command table.
    public static IDisposable Register(string owner, ServerAccess access, Action<string> log, ToggleStore toggles)
    {
        var command = new AutoDoorsGatewayCommand(log, toggles);
        command._hooks.Add(GameEvents.Command(owner, AllTheCommandsProtocol.AutoDoorsCommand, Usage, (player, args) =>
            player.Commands!.Reply(access.Refusal(() => Program.Commands(player).Usages.Select(c => c.Name), Handler.AutoDoors)
                ?? command.Set(player, args))));
        // One closure per area entry: it holds that area's doors and the time since the last look.
        if (command._doors is not null)
            command._hooks.Add(GameEvents.AreaTick.Add(owner, _ => new AreaDoors(command).TickAsync));
        return command;
    }

    public void Dispose()
    {
        foreach (var hook in _hooks) hook.Dispose();
        _hooks.Clear();
    }

    private string Set(Player player, string[] args)
    {
        if (_doors is null) return "Auto doors does not work with this LocalExile version; see the server log.";
        if (player.Character.Name is not { Length: > 0 } name) return "The character is not in game.";
        if (AutoDoors.Wanted(_on.Contains(ToggleStore.AutoDoors, name), args) is not { } on) return $"Usage: {Usage}";
        _on.Set(ToggleStore.AutoDoors, name, on);
        return on ? "Auto doors on: doors open as you come near. Saved for this character." : "Auto doors off. Saved for this character.";
    }

    private sealed class AreaDoors(AutoDoorsGatewayCommand command)
    {
        private double _since;
        private object? _plan;
        private IReadOnlyList<CampaignDoorsBinding.Door> _list = [];

        public async Task TickAsync(Player player, double seconds)
        {
            if (command._on.IsEmpty(ToggleStore.AutoDoors) || command._doors is not { } doors) return;
            if ((_since += seconds) < AutoDoors.CheckEvery) return;
            _since = 0;
            if (player.Character.Name is not { Length: > 0 } name || !command._on.Contains(ToggleStore.AutoDoors, name)) return;
            if (player.Closed || player.LeavingArea || player.PlayerLife == 0 || player.Instance is null) return;

            try
            {
                if (doors.AreaOf(player.Instance) is not { } area || doors.PlanOf(area) is not { } plan) return;
                if (!ReferenceEquals(plan, _plan)) (_list, _plan) = (doors.Read(plan), plan);

                var here = player.Walk.Position(Game.AreaTime(player));
                List<CampaignDoorsBinding.Door>? near = null;
                foreach (var door in _list)
                    if (AutoDoors.InReach(here, (door.X, door.Y)) && !player.Instance.Transitioned(door.Type, door.X, door.Y)
                        && doors.MayOpen(player, door))
                        (near ??= []).Add(door);
                if (near is null) return;

                // Never waited for: whoever holds it may itself wait for this frame. The next look tries again.
                SemaphoreSlim gate = doors.GateOf(area);
                if (!await gate.WaitAsync(0)) return;
                try
                {
                    foreach (var door in near) await doors.OpenAsync(player, area, door);
                }
                finally { gate.Release(); }
            }
            catch (Exception ex)
            {
                // Off for this character, or the same error would come ten times a second.
                command._on.Set(ToggleStore.AutoDoors, name, on: false);
                command._log($"[all-the-commands] auto doors failed for {name} and is off: {ex}");
                await (player.Commands ?? Program.Commands(player)).Reply("Auto doors failed and is off; see the server log.");
            }
        }
    }
}

/// <summary>The private parts of the Game module's CampaignDoors that /auto_doors needs.</summary>
public sealed class CampaignDoorsBinding
{
    public readonly record struct Door(object Source, string Type, int X, int Y);

    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    private readonly object _areas;
    private readonly MethodInfo _findArea, _open;
    private readonly FieldInfo _plan, _gate, _supported;
    private readonly PropertyInfo _type, _x, _y;
    private readonly Func<Player, bool> _gardenUnlocked;
    private readonly string _gardenDoor;

    private CampaignDoorsBinding(Assembly game)
    {
        Type doors = Need(game.GetType("CampaignDoors"), "CampaignDoors");
        Type area = Need(doors.GetNestedType("Area", Any), "Area"), door = Need(doors.GetNestedType("Door", Any), "Door");
        Type def = Need(doors.GetNestedType("DoorDef", Any), "DoorDef");
        Type garden = Need(game.GetType("PromenadeGarden"), "PromenadeGarden");

        _areas = Need(Need(doors.GetField("Areas", Any), "Areas").GetValue(null), "Areas");
        _findArea = Need(_areas.GetType().GetMethod("TryGetValue"), "Areas.TryGetValue");
        _plan = Field(area, "Doors", typeof(IEnumerable));
        _gate = Field(area, "Gate", typeof(SemaphoreSlim));
        _supported = Field(doors, "Supported", typeof(IDictionary));
        _type = Property(door, "Type", typeof(string));
        _x = Property(door, "X", typeof(int));
        _y = Property(door, "Y", typeof(int));
        _open = Need(doors.GetMethod("OpenDoorLocked", Any, [typeof(Player), area, door, def]), "OpenDoorLocked");
        if (_open.ReturnType != typeof(Task)) throw new MissingMemberException("OpenDoorLocked returns no Task");
        _gardenUnlocked = Need(garden.GetMethod("Unlocked", Any, [typeof(Player)]), "PromenadeGarden.Unlocked")
            .CreateDelegate<Func<Player, bool>>();
        _gardenDoor = Need(garden.GetField("Door", Any)?.GetValue(null) as string, "PromenadeGarden.Door");
    }

    /// <summary>Null, and what is missing, when this LocalExile's doors work another way.</summary>
    public static CampaignDoorsBinding? TryCreate(out string? error)
    {
        try
        {
            error = null;
            return new CampaignDoorsBinding(typeof(Game).Assembly);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }

    /// <summary>The instance's door state; null where the game places none (towns, maps, the Labyrinth).</summary>
    public object? AreaOf(object instance)
    {
        object?[] args = [instance, null];
        return _findArea.Invoke(_areas, args) is true ? args[1] : null;
    }

    public object? PlanOf(object area) => _plan.GetValue(area);

    public SemaphoreSlim GateOf(object area) => (SemaphoreSlim)_gate.GetValue(area)!;

    public IReadOnlyList<Door> Read(object plan) =>
        [.. ((IEnumerable)plan).Cast<object>().Select(d => new Door(d, (string)_type.GetValue(d)!, (int)_x.GetValue(d)!, (int)_y.GetValue(d)!))];

    /// <summary>False for the Act 8 golden door before its quest: trying it would only repeat the game's hint.</summary>
    public bool MayOpen(Player player, Door door) => door.Type != _gardenDoor || _gardenUnlocked(player);

    /// <summary>Opens the door for the whole instance, as a click does. The caller holds the area's gate.</summary>
    public Task OpenAsync(Player player, object area, Door door) =>
        ((IDictionary)_supported.GetValue(null)!)[door.Type] is { } def
            ? (Task)_open.Invoke(null, [player, area, door.Source, def])!
            : Task.CompletedTask;

    private static T Need<T>(T? found, string name) where T : class =>
        found ?? throw new MissingMemberException($"the Game module has no {name}");

    private static FieldInfo Field(Type owner, string name, Type type)
    {
        FieldInfo field = Need(owner.GetField(name, Any), $"{owner.Name}.{name}");
        return type.IsAssignableFrom(field.FieldType) ? field : throw new MissingMemberException($"{owner.Name}.{name} is a {field.FieldType}");
    }

    private static PropertyInfo Property(Type owner, string name, Type type)
    {
        PropertyInfo property = Need(owner.GetProperty(name, Any), $"{owner.Name}.{name}");
        return property.PropertyType == type ? property : throw new MissingMemberException($"{owner.Name}.{name} is a {property.PropertyType}");
    }
}
