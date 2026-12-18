# /shroud_walker: turn off Headhunter's Shroud Walker

**Why:** with Headhunter, a stolen Shroud Walker ("Ambushes") teleports the character onto a nearby enemy every ~4 s
and leaves a smoke cloud. The player wants to keep Headhunter without that.

**Goal:** `/shroud_walker [on | off]` (no argument toggles), listed under "Custom commands" as "Headhunter Shroud
Walker". On by default, as in the game. Off: Headhunter still steals every modifier, but the stolen Shroud Walker
never teleports and leaves no smoke. Kept per character until the server (or this mod) restarts, like /auto_doors.
Needs `/item`, like the mod's other commands.

**Not covered:** a map's "Players have Shroud Walker" (`map_players_have_shroud_walker`) still teleports: it is the
map's challenge, not Headhunter's loot. Approved by the user.

## Approaches

1. **Picked:** clear the stolen Shroud Walker's timer (`StolenSpecialState.ShroudWalkerUntil`) in the UniqueBelts
   module's private `Specials` table, by reflection. Done on `GameEvents.Kill`, which runs after the module's own
   subscriber (modules rank before mods), so the timer is gone before the module's next `AreaTick`; and on every
   `AreaTick` (0.1 s) as a backstop.
2. Remove the affix before Headhunter steals it: no event lets a mod change a slain monster's affixes for one player.
3. A setting in LocalExile's UniqueBelts module: cleanest, but needs a pull request and a LocalExile release.

## Parts

- `src/Server/ShroudWalker.cs`: the argument rule, tested in CI (reuses `AutoDoors.Wanted`'s rule).
- `src/Server/ShroudWalkerGatewayCommand.cs`: the command, the Kill and AreaTick work, and `StolenShroudBinding`.
- The binding finds the newest loaded assembly with `UniqueBeltsFeature` (a module reload loads a new one; the old
  table is emptied and harmless) and rebinds on `AppDomain.AssemblyLoad`. If the members are gone, the command says it
  does not work with this LocalExile, and the rest of the mod loads.
- `tools/EditCheck`: the binding against the real `uniquebelts.dll`.
