# /auto_doors: doors open on approach

**Why:** clicking every door in campaign areas is slow. The player wants doors to open by themselves.

**Goal:** `/auto_doors [on|off]` (no argument toggles), listed in the GM Commands tab under "Custom commands" as "Auto Open Doors". While it is
on, a shut door within 30 cells of the character opens, without stopping the character or its action. It is kept per
character across areas until turned off or the server (or this mod) restarts. An open door is open for everyone in the
instance, as after a click.

**Covered:** what LocalExile's `CampaignDoors` places: ordinary doors and grates, and smashable barriers. The Act 8
golden door only once its quest flags are set.

**Not covered:** Labyrinth and Trial doors, boss arenas, Heist, Incursion, and quest doors (the Belly of the Beast side
doors). Opening them past their mechanic could break a fight or a puzzle. LocalExile places no such doors in maps.

## Approaches

1. **Picked:** call `CampaignDoors.OpenDoorLocked`, what a click ends in. It is private, so it is bound by reflection:
   if a LocalExile update changes it, the command says so and the rest of the mod still loads.
2. Send a click (`CampaignDoors.Use`): public, but it walks the character to the door and breaks off its action.
3. Add a public API to LocalExile: cleanest, but needs a pull request and a LocalExile release first.

## Parts

- `src/Server/AutoDoors.cs`: the pure rules (argument, range), tested in CI.
- `src/Server/AutoDoorsGatewayCommand.cs`: the command, its `AreaTick` work (ten times a second) and the binding.
- `ServerAccess`: needs `/item`, as this mod's other commands.
- The door gate is never waited for inside the tick: a busy gate is tried again next time.
