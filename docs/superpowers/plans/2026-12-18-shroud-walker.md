# /shroud_walker Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** `/shroud_walker [on | off]` turns off the teleport and smoke of Headhunter's stolen Shroud Walker.

**Architecture:** A loose Gateway `.cs` file (compiled by ModHost) registers the command, a `GameEvents.Kill` and a
`GameEvents.AreaTick` subscriber. Both clear `ShroudWalkerUntil` in UniqueBelts' private `Specials` table, bound by
reflection (`StolenShroudBinding`).

**Tech Stack:** C# / .NET 10, LocalExile Gateway modding API, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-18-shroud-walker-design.md`

## Global Constraints

- Command name `shroud_walker`; title "Headhunter Shroud Walker"; category `CommandCatalog.Custom`.
- On by default; state per character name, in memory; `Handler.ShroudWalker` needs `item`.
- The map's own Shroud Walker is never touched.
- A missing member disables only this command, with one log line; the mod still loads.
- Version 2.12.0 (stable). Experimental gets the same files.

## Review Focus

- A module reload of UniqueBelts while the command is off: the new table is used (binding follows `AssemblyLoad`).
- Turning it back on: the next stolen Shroud Walker teleports again (nothing left behind).
- A character with no stolen modifiers: nothing is created in their table (`TryGetValue`, never `GetValue`).
- Another player's kill: only the off character's own state is cleared.
- A LocalExile without these members: the command answers that it does not work, and the rest of the mod works.

---

### Task 1: Command, binding and catalog

**Files:**
- Create: `src/Server/ShroudWalkerGatewayCommand.cs`, `tools/EditCheck/ShroudWalkerTests.cs`
- Modify: `src/Shared/AllTheCommandsMessages.cs` (`ShroudWalkerCommand = "shroud_walker"`), `src/Server/ServerAccess.cs`
  (`Handler.ShroudWalker` = `"item"`), `src/Server/AllTheCommandsLocalExileEntry.cs` (register/dispose),
  `src/Server/DualMod.AllTheCommands.Server.csproj`, `tools/EditCheck/EditCheck.csproj`, `tools/EntryCheck/EntryCheck.csproj`,
  `src/Client/GmCommands/CommandCatalog.cs`, `README.md`, `mod.json`, `mods.json`
- Test: `tests/Client.Tests/CommandCatalogTests.cs`, `tests/Server.Tests/HandlerCommandsTests.cs`

**Interfaces:**
- `StolenShroudBinding.TryCreate(out string? error)`; `bool Clear(Player player)`: true when a running timer was cleared.
- Argument rule: `AutoDoors.Wanted(bool current, IReadOnlyList<string> args)` (same toggle rule; current = "on").

- [ ] **Step 1:** Tests: `Shroud_walker_is_a_custom_toggle` (title "Headhunter Shroud Walker", one optional param);
  add `shroud_walker` to the Custom section list and `ModCommands`; add `Handler.ShroudWalker` to `Typed`.
  EditCheck `Binds_to_UniqueBelts_and_clears_a_stolen_timer`: a state with `ShroudWalkerUntil = 99` in `Specials` for a
  player is 0 after `Clear`, and `Clear` on a player without a state returns false and adds none.
- [ ] **Step 2:** Run the tests: the new ones fail.
- [ ] **Step 3:** Implement as the spec says, after `AutoDoorsGatewayCommand.cs`.
- [ ] **Step 4:** `bash atc-check.sh`: all pass.
- [ ] **Step 5:** Commit.

### Task 2: Experimental and in game

- [ ] Copy the same files into AllTheCommands-Experimental; run its checks.
- [ ] Install Experimental; `/shroud_walker off`, kill a rare with Shroud Walker wearing Headhunter: no teleport.
