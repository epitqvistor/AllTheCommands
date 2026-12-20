# Item Creator custom sockets Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A free-mode Sockets box in the Item Creator, and up to 6 sockets on every base that can have sockets.

**Architecture:** The server already builds a free-mode spec's `Sockets` ("RRGB BB"); only its limit changes
(`FreeSockets`). The client gets a free-mode-only row under the item properties with a text box that sets
`FoulbornDraft.Sockets` the way item level and quality are set.

**Tech Stack:** C# / .NET 10, xUnit, LECE Client.Sdk (`ITextBox`), `tools/gen_ui.py` for the .ui files.

**Spec:** `docs/superpowers/specs/2026-12-20-item-creator-sockets-design.md`

## Global Constraints

- At most 6 sockets (`FreeSockets.Most`, LocalExile `SocketLayout.MaximumSockets = 6`).
- Socket letters: R G B W A D; letters in one word are linked, words are separated by spaces ("RRGB BB").
- Free mode only, so only with the server's `freeMode` setting on.
- Only APIs present in `build/` (LocalExile release, LECE). No new .ui attributes beyond what `gen_ui.py` already writes
  (no `max_length` on a TextBox: set `ITextBox.MaxLength` in code).
- Version 2.17.0 in `mod.json`, `mods.json` and README. English in all files. Commits `feat(all-the-commands): ...`.
- Branch `feat/item-creator-sockets`, PR into `main`.

## Review Focus

- Lower-case or extra spaces typed ("rrgb  bb ") → accepted as "RRGB BB" (Task 2 test).
- A dash-linked layout as `/sockets` takes it ("R-R-G-B") → read as the linked word "RRGB" (Task 2 test).
- Seven letters, or a letter outside R G B W A D → refused in the window with a clear line, nothing sent (Task 2 tests).
- Turning Free off with sockets typed → the box hides and the spec carries no sockets (Task 4 test on the draft).
- A held item edited with gems in sockets that change → the server's existing refusal still shows (unchanged code; checked
  by the existing EditCheck suite, run in Task 5).

---

### Task 1: Server limit: 6 sockets on every socketable base

**Files:**
- Modify: `src/Server/Foulborn/FreeSockets.cs`
- Modify: `src/Server/FoulbornGatewayHost.cs` (the comment over the `FreeSockets.Check` call only)
- Test: `tests/Server.Tests/FreeModeLimitsTests.cs`

**Interfaces:**
- Produces: `FreeSockets.Check(int wanted, string wantedLayout, int capacity, int madeCount, string? heldLayout) -> string?`
  (signature unchanged). Limit: `Most` (6) when `capacity > 0 || madeCount > 0`, else 0.

- [ ] **Step 1: Change the tests.** Replace the two asserts expecting "at most 4" / "at most 3" (gloves capacity 4, wand
  capacity 3) with `Assert.Null(FreeSockets.Check(6, "RRGGBB", capacity: 4, madeCount: 2, heldLayout: null))` and
  `Assert.Null(FreeSockets.Check(6, "RRGGBB", capacity: 3, madeCount: 1, heldLayout: null))`; rename the test to
  `Any_socketable_base_takes_six`. Add `Assert.Contains("at most 6", FreeSockets.Check(7, "RRGGBBW", capacity: 3, madeCount: 1, heldLayout: null))`.
  Keep the "cannot have sockets" (capacity 0, made 0) and held-layout tests as they are. The held-layout test line
  `Assert.NotNull(FreeSockets.Check(6, "RRGGBB", capacity: 4, madeCount: 2, heldLayout: "RRGG"))` becomes `Assert.Null`
  (6 is now within the limit) and a new line keeps its intent: `Assert.NotNull(FreeSockets.Check(7, "RRGGBBW", capacity: 4, madeCount: 2, heldLayout: "RRGG"))`.
- [ ] **Step 2: Run, expect FAIL** `dotnet test tests/Server.Tests -c Release --filter FreeModeLimitsTests`: the 6-socket asserts fail.
- [ ] **Step 3: Implement** `max = capacity > 0 || madeCount > 0 ? Most : 0`; update the class summary and the
  `FoulbornGatewayHost` comment (no longer "no more than the base can hold": "up to 6 on any base that has sockets").
- [ ] **Step 4: Run, expect PASS** (same command).
- [ ] **Step 5: Commit** `feat(all-the-commands): free-mode items take up to 6 sockets on any socketable base`.

### Task 2: Reading the typed sockets

**Files:**
- Create: `src/Client/Foulborn/SocketInput.cs`
- Test: `tests/Client.Tests/SocketInputTests.cs`

**Interfaces:**
- Produces: `public static class SocketInput { public const int MaxLength = 17; public static string? Read(string text, out string? error); }`
  Returns the normalised layout ("" for empty text = the base's own sockets) or null with `error` set.

- [ ] **Step 1: Write the tests** (`SocketInputTests`):
  - `Read("")` and `Read("   ")` → `""`, error null.
  - `Read("rrgb  bb ")` → `"RRGB BB"`.
  - `Read("R-R-G-B")` → `"RRGB"`; `Read("RRG-B B")` → `"RRGB B"`.
  - `Read("A D")` → `"A D"`.
  - `Read("RRGGBBW")` → null, error contains `"at most 6"`.
  - `Read("RRX")` → null, error contains `"'X'"` and `"R G B W A D"`.
- [ ] **Step 2: Run, expect FAIL** `dotnet test tests/Client.Tests -c Release --filter SocketInputTests` (type missing).
- [ ] **Step 3: Implement** `Read`: upper-case, drop `-`, split on whitespace, reject other letters, count letters against
  6, join the words with one space.
- [ ] **Step 4: Run, expect PASS.**
- [ ] **Step 5: Commit** `feat(all-the-commands): read a typed socket layout`.

### Task 3: The Sockets row in the layout

**Files:**
- Modify: `tools/gen_ui.py` (preview panel, next to `vestigial_button`)
- Modify: `src/Client/Foulborn/ItemCardFlow.cs`
- Regenerate: `client/Metadata/UI/Mods/all-the-commands/FoulbornTab.ui`, `FoulbornTabCompact.ui`
- Test: `tests/Client.Tests/WindowLayoutTests.cs`, `tests/Client.Tests/ItemCreatorLayoutTests.cs`

**Interfaces:**
- Produces: .ui ids `sockets_caption` (label, "Sockets"), `sockets_box` (textbox), `sockets_hint` (label, muted,
  "e.g. RRGB BB, empty for the base's own"), all `hidden=True`, siblings of `vestigial_button` in the preview panel.
- Produces: `ItemCardFlow.PropertiesTop(true) == 634f` (was 690: 56 up for the new row) and
  `public const float SocketsTop = 794f;` the row's top (free mode only).

- [ ] **Step 1: Write the tests.** In `WindowLayoutTests`, for both layouts: `sockets_box` exists, its Y is
  `ItemCardFlow.SocketsTop`, it ends above `vestigial_button`'s Y, and `PropertiesTop(true) + PropertiesHeight <= SocketsTop`.
  The existing `ItemCreatorLayoutTests` card test (CustomTop + CustomHeight ≤ PropertiesTop) must still hold for free.
- [ ] **Step 2: Run, expect FAIL** `dotnet test tests/Client.Tests -c Release --filter "WindowLayoutTests|ItemCreatorLayoutTests"`.
- [ ] **Step 3: Implement.** `gen_ui.py`: at y 794 (`24 +` panel x like the vestigial row): caption 0–146 wide,
  textbox at x 150, width 220, height 46, hint after it to the panel's right edge. `ItemCardFlow`: the two values above.
  Run `python -I tools/gen_ui.py` to rewrite both .ui files.
- [ ] **Step 4: Run, expect PASS.**
- [ ] **Step 5: Commit** `feat(all-the-commands): a Sockets row under the item properties`.

### Task 4: Wiring the box to the draft

**Files:**
- Modify: `src/Client/Foulborn/ItemPreviewPanel.cs`
- Modify: `src/Client/Foulborn/FoulbornCreatorTab.cs`
- Test: `tests/Client.Tests/FoulbornFreeDraftTests.cs`

**Interfaces:**
- Consumes: `SocketInput.Read` (Task 2), ids from Task 3.
- Produces: `ItemPreviewPanel.SocketsApplied` (`event Action<string>?`), raised with the normalised layout.

- [ ] **Step 1: Write the draft tests** (`FoulbornFreeDraftTests`): a free draft with `Sockets = "RRGB BB"` gives a spec
  whose `Sockets` is `"RRGB BB"`; the same draft with `Free = false` gives `Sockets == null`; `Reset` empties `Sockets`.
  (These pin today's behaviour, which the box relies on; if they already exist, skip to Step 3.)
- [ ] **Step 2: Run** `dotnet test tests/Client.Tests -c Release --filter FoulbornFreeDraftTests`, expect PASS.
- [ ] **Step 3: Implement the panel.** A `PolledTextBox` on `sockets_box` (`SocketInput.MaxLength`, delay 0.8f, like
  `_quality`); its `Settled` and the Apply button both read it through `SocketInput.Read`: an error goes to
  `Status(error, Theme.Error)`, a layout raises `SocketsApplied`. Where the draft is shown, write `draft.Sockets` into
  the box. `ShowFlags` also shows the three sockets controls when `_free && !_whole`. Unhook the event where the other
  events are cleared.
- [ ] **Step 4: Implement the tab.** Subscribe `SocketsApplied` next to `PropertiesApplied`: if the layout differs
  from `_draft.Sockets`, set it and call `DraftChanged()` (the preview then shows the server's answer or error).
- [ ] **Step 5: Build** `dotnet build AllTheCommands.slnx -c Release`: 0 errors, no new warnings.
- [ ] **Step 6: Commit** `feat(all-the-commands): set an item's sockets in the Item Creator`.

### Task 5: Version, docs and the full check

**Files:**
- Modify: `mod.json`, `mods.json` (version 2.17.0), `README.md`

- [ ] **Step 1: README.** Free-mode paragraph: the Sockets box (letters, linking, empty = base's own, up to 6 on any
  base that has sockets). Item codes paragraph: replace "sockets are limited to what the base holds" with "up to 6
  sockets on a base that has sockets". Add the 2.17.0 line wherever README lists versions.
- [ ] **Step 2: Full check.** `dotnet build AllTheCommands.slnx -c Release` then `dotnet test AllTheCommands.slnx -c Release --no-build`:
  all pass. `./scripts/deploy.ps1 -AuditOnly`: no errors. EditCheck (CONTRIBUTING.md) if a LocalExile Gateway build is
  available; say so if it is not.
- [ ] **Step 3: Commit** `feat(all-the-commands): custom sockets in the Item Creator (2.17.0)`.
- [ ] **Step 4: Hand over for the in-game test** (not done by the agent): a 6-link on gloves (2x2), a wand (1x3) and a
  body armour; the box hidden with Free off; a bad layout shows the error. If 6 sockets draw badly on narrow bases, the
  spec's fallback (limit = width x 3) is a follow-up.
