# Split Personality Values Implementation Plan

**Goal:** Value boxes for Split Personality in the roll editor.
**Spec:** `docs/superpowers/specs/2026-12-23-split-personality-values-design.md`

## Global Constraints
- No protocol change: `RollValue` already carries Min, Max and a start value.
- Limits: effect 0-1000, stats 0-10000. Out-of-game values need `/item_give`.

## Review Focus
- No `/item_give`: described with fixed values, and a crafted request is clamped to the game's (Task 2 test).
- A changed stat keeps its typed value, not the rolled stat's (Task 2 test).
- Numbers outside the limits are clamped by the server (Task 2 test).
- Untouched boxes make the ordinary jewel (Task 2 test).
- Any other unique keeps the game's ranges (Task 1 test).

## Tasks
- [x] **1. Rules.** `src/Shared/OwnValues.cs`: `Allowed(string unique)`, `Range(string stat)`. Tests in
  `tests/Server.Tests/OwnValuesTests.cs`.
- [x] **2. Server.** `IUniqueRollsHost.Describe/BuildAsync` take `bool ownValues`, which `AllTheCommandsServerMod` sets from
  `Handler.FbBuildFree`. `UniqueRollsGatewayHost` describes and builds through `ModsOf` and `WithRolls`, tested against
  LocalExile's data in `tools/EditCheck/SplitPersonalityTests.cs`.
- [x] **3. Window.** The rolls caption (`CommandDetailView.OnRollsReceived`), README, version 2.20.0.
- [x] **4. Check.** Solution tests, EntryCheck, EditCheck.
