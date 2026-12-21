# Crucible modifiers in the Item Creator

Status: approved 2026-12-16. Goes to `AllTheCommands-Experimental` first, as 2.10.0.

**Why.** Players want the Crucible modifiers that old Standard items have (as poe.ninja shows them, in orange) on items
they make. Added to the lists that are there now, they would run together with everything else.

**Approaches.**
- (A) One more entry in the modifier pool list. Least work, but the modifiers mix with the others in Edit modifiers.
- (B) A switch `Modifiers | Crucible` over the middle column, one view at a time: **chosen**.
- (C) A pop-up with the Crucible tree. Closest to the league, but far more work, it covers the preview, and the item
  still ends up with five lines.

**What the game data has.** `WeaponPassiveSkills` lists 2632 nodes: each has a `Mod`, a `Tier` and the tree columns it
can be in (`NodeSpawnLocation`, 1-5). `WeaponPassiveTreeUniqueBaseTypes` names only weapons, shields and a fishing rod.
2627 of the modifiers have fixed values.

## The view

- The switch sits at the top of the middle column. `Modifiers` is today's steps 2 and 3, unchanged. `Crucible` uses the
  whole column. The switch counts the filled slots (`Crucible 3/5`), so a hidden view is never forgotten.
- Crucible has five slots, one row each, and under them a search box and the list for the selected slot. A click on a
  modifier puts it in the slot; a click on the chosen one takes it out.
- The preview shows the Crucible lines in orange, under the explicit modifiers.
- The switch shows only for weapons, shields and fishing rods, and always in Free mode. For any other item the window
  looks exactly as it does now.
- The list follows Pages | Scroll like the other long lists.

## Rules

| | Free off | Free on |
|---|---|---|
| Slots | 5, one modifier each | the same 5 |
| Column | only nodes of that column | any |
| Item | only nodes whose spawn tags fit the base | any |
| Item level | at least the modifier's level; only the best tier it allows is listed | any, every tier listed |
| Same node twice | no | yes |

- The server checks all of this again; the client is not trusted.
- Left out of both: nodes that only raise the vendor price, and the Ruthless versions of nodes.
- Crucible modifiers cannot be fractured or empowered, and take no prefix or suffix slot.
- Values stay inside the modifier's own range, in Free mode too. Free mode today refuses the magnitude stats (such as
  "15% increased Explicit Defence Modifier magnitudes", `FoulbornProtocol.IsScalingStat`), as a free value there could
  overflow the Gateway's totals. A Crucible modifier with its own value is let through, and its magnitude counts towards
  `MaxFreeEffectPercent`, so the total stays within what that limit was worked out for.
- Changing the item or its level empties the slots that no longer fit, and the footer says so.

## How it is stored

- A new role `crucible`, with the column in the choice's existing `Slot`. The server writes it to the item's scourge
  list (`ModSection.Scourge`), the one the client words in orange.
- Presets keep it. Presets saved before this load as they did.
- Item codes (Free mode) keep marking it as scourge, so codes still work in older versions. On Import and Edit, a scourge
  modifier that is a Crucible node goes to the first free slot of its column; any other one stays a scourge modifier.
- Pasted lines marked `{crucible}` go to the slots. Check Path of Building's source for the mark before building this.

## Modifiers that may do nothing

The server does not implement every Crucible stat. Two known cases: the Shield Crush / Spectral Shield Throw node, and the
keystone and notable nodes (`local_weapon_passive_tree_granted_passive_hash`), which nothing in the server reads.

A script in `tools/` writes the list of Crucible stats the server's code names. A modifier with a stat outside that list
stays available, with a muted "may not work" in its row and tooltip. The list is an estimate from a search of the
source, and the text must not claim more.

## Tests

- Server: each rule of the table, with Free off and on; the item's scourge list; a code exported and imported again.
- Client: when the switch shows, the slot count, emptied slots after a change of item, old presets.
- Layout: the new controls fit in both window widths.
- In game, by the user: the orange lines, saving and loading the character, and one modifier that changes a visible stat.

**Non-goals.** No working Crucible tree on the item, no Crucible experience, no fixes to modifiers the server does not
implement. No change to GM Commands or to the tabs of other mods.

## Settled while building

- The switch also stays while any slot is filled, so modifiers put in with Free on can be taken out after it is off.
- A code's Crucible modifier that finds its own columns full takes any free slot; past five it stays a scourge modifier.
- "May not work" also counts stats whose id the server's code puts together from parts as named: 822 of the 2463 modifiers
  are marked.
- The preview card takes the whole right column in the Crucible view (2.10.1, asked for after the first look in game): art,
  typed modifiers and item properties are hidden there. A refused item keeps its modifiers on the card, under the reasons.
