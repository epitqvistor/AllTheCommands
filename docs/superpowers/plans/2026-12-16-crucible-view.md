# Crucible view Implementation Plan

**Goal:** Put Crucible modifiers on items in the Item Creator, behind a `Modifiers | Crucible` switch.

**Architecture:** A Crucible modifier is a normal `FbModInfo` with an optional `FbCrucible` (node, columns, doubtful). The
choice's `Slot` is its column. The server lists and checks the nodes; the Gateway file reads them from
`WeaponPassiveSkills` and writes them to the item's scourge list.

**Tech Stack:** C# / .NET 10, LECE SDK, xUnit; Python for the generated `.ui` files and the stat list.

**Spec:** `docs/superpowers/specs/2026-12-16-crucible-view-design.md`

## Global Constraints

- Five slots. Columns are 0-4 in code and 1-5 on screen.
- APIs only from `build/LocalExile` (0.7.3-beta) and LECE 1.6.11. No private reflection, no raw memory.
- `.ui` files come from `tools/gen_ui.py` only.
- The text about stats says "may not work", never more.
- Version 2.10.0 in `mod.json` and `mods.json`.

## Review Focus

- A preset or code saved before 2.10.0: loads as it did.
- Free off with Crucible modifiers on an item that cannot have them: the switch stays, so they can be taken out.
- A lower tier of a node already used in another slot: not listed and refused.
- A code with two nodes of one column, or a node at a value outside its range: imports, nothing is lost.
- "Clear", "Max all" and "Roll all" under Edit modifiers: leave the hidden Crucible slots alone.

## Task 1: Shared

`FoulbornMessages.cs`, `CrucibleItems.cs` (new), `FoulbornItemCode.cs`, `ModTextLines.cs`.

- [x] `FoulbornRole.Crucible`; `FoulbornPool.Crucible` (rules) and `AnyCrucible` (Free); `FbCrucible(Node, Columns, Doubtful)`
  on `FbModInfo`; `Slot` on `FbModsRequest`; on the detail requests the ids in the slots, on the answers those that fit.
- [x] `CrucibleItems`: `Slots`, `HasTree(classId)`, `Place(mods)`: own column first, then any free slot, else -1.
- [x] `FoulbornItemCode.ToSpec(mod lookup)` places scourge modifiers that are nodes. `{crucible}` is a line tag (Path of
  Building's `Item.lua` writes the same one).

## Task 2: Server

`CrucibleNodes.cs` (new), `FoulbornRules.cs`, `FoulbornServer.cs`, `ModTextMatcher.cs`, `FoulbornGatewayHost.cs`.

- [x] `CrucibleNodes.List(pool, slot, excludedIds, bestTierOnly)`.
- [x] `Check` and `CheckFree` take the role by the spec's table; magnitude stats count towards `MaxFreeEffectPercent`.
- [x] The Gateway reads the nodes, writes the scourge list and words the lines with kind `crucible`.
- [x] Tests: `CrucibleRulesTests.cs`.

## Task 3: "May not work"

- [x] `tools/gen_crucible_stats.py` writes `src/Server/Foulborn/crucible-stats.txt`, embedded in the server half.

## Task 4: Client

`FoulbornDraft.cs`, `CrucibleView.cs` (new), `FoulbornCreatorTab.cs`, `SelectedAffixEditor.cs`, `AffixBrowser.cs`,
`FoulbornClient.cs`, `WindowLayout.cs`, `tools/gen_ui.py`.

- [x] The switch sits in the title row of the middle column, so no panel moves and nothing changes where it is hidden.
- [x] Tests: `CrucibleDraftTests.cs`, additions to `WindowLayoutTests.cs`.

## Task 5: Verify and document

- [x] Build, tests, `EntryCheck`, `EditCheck`, `scripts/deploy.ps1 -AuditOnly`; version and README.
