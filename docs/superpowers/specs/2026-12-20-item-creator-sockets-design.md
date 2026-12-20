# Item Creator: custom sockets (design)

## Intent

In free mode the player can type an item's sockets in the Item Creator window and give any base that can have sockets
up to 6 of them, linked as they choose (a 6-link pair of gloves or wand). Today the server already accepts sockets in
a free-mode spec (`FoulbornSpec.Sockets`, "RRGB BB"), but only item codes, presets and Edit can set them, and
`FreeSockets` limits them to the base class's capacity (gloves and boots 4, a wand 3).

## Goals

- A **Sockets** text box in the preview's Item properties, shown only in free mode.
- Free-mode sockets limited to 6 on every base that can have sockets.
- Sockets loaded from a code, a preset or Edit show in the box.

## Non-goals

- More than 6 sockets: `SocketLayout.MaximumSockets` is 6 in LocalExile; it would need a LocalExile change.
- Sockets outside free mode, or on drops (the `sockets` mod in LocalExile-Mods does drops).
- Sockets on bases without any (rings, amulets, belts, jewels, flasks).

## Approaches

1. **Box only:** the window sets what the server already accepts, within the class's capacity. Small, client only.
2. **Box + limit 6 on every socketable base** (chosen): as 1, plus the server's free-mode limit becomes 6 whatever
   the class. LocalExile's own `/sockets` does the same with its dev flag `Game_SOCKET_CAPACITY`, so the game server
   takes such items.
3. **Over 6:** ruled out, needs LocalExile (`SocketLayout.MaximumSockets`), and the client's drawing is unknown.

## Design

### Client

- `tools/gen_ui.py`: a `sockets_box` text box with a "Sockets" caption in the preview's props group, under the item
  level / quality row; both .ui files (normal and compact) regenerated.
- `ItemPreviewPanel`: a `PolledTextBox` on `sockets_box`, settled after a pause or on Apply, like item level and
  quality; written from `FoulbornDraft.Sockets` whenever the draft is shown; hidden when free mode is off.
- Typed text is trimmed and upper-cased, then set on `FoulbornDraft.Sockets` and the preview refreshed. Empty means
  the base's own sockets. The client checks only the letters (R G B W A D and spaces); counts and bases are the
  server's to refuse, and its error shows in the status bar as other preview errors do.

### Server

- `FreeSockets.Check`: the limit is `Most` (6) when the base can have sockets (`capacity > 0` or the made item has
  sockets), 0 otherwise. The held-item rule stays (an edit keeping the held sockets is never refused).
- Still only in free mode, so only with the server's `freeMode` setting on.

### Release

- Version 2.17.0 (mod.json, mods.json, README; the repo has no CHANGELOG), README's free-mode paragraph and the "sockets are limited to what the base holds"
  line updated.
- Tests: `FreeSockets` cases (6 on gloves and on a wand accepted, 7 refused, a ring refused, held layout kept); a
  client layout test that `sockets_box` exists in both .ui files.

## Constraints

- Only APIs in `build/` (LocalExile release, LECE): `ITextBox`, `PolledTextBox`, `TextBoxText` as the tab already uses.
- Branch `feat/item-creator-sockets` from `main`, PR into `main` (protected).

## Risk, unverified

The game draws at most 3 sockets per column. How the client draws 6 sockets on a 1-wide wand or a 2x2 glove is
unknown until tested in game. If it draws badly or the client refuses the item, the limit becomes the base's grid
(width x 3, at most 6), as the `sockets` mod does for drops.

## Left to the builder

The box's exact position and width within the props group, and the status text wording.

## Update (2026-12-20): the popup replaces the text row

In game, the hover help on the row's caption never showed (the game reports no label under the mouse), and the user
preferred the clickable socket editor built in AllTheCommands-Experimental (`feat/socket-editor`, its design
`2026-12-20-socket-editor-design.md` there). Its client half (`SocketEditor`, `SocketPicker`, `sockets_button`,
`socket_popup`) and its server's `AbyssSocketGrant` were ported here in place of the Sockets text row, its Info button
and `SocketInput`. The item properties are back at 690 in free mode, so the card keeps its rows. The server's limit
(6 on any socketable base, a one-socket base keeps its one, a base without sockets keeps the made item's) stays as
designed above.
