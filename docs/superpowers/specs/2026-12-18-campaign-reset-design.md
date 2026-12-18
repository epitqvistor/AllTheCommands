# Reset waypoints and quests to an act

## Why
A player activated every waypoint (`/waypoints all`). The server derives quest flags from activated waypoints and
visited areas (`Game.ClientHasQuestFlag`, `QuestFlagPresentation`), so the whole campaign looked done. gm-commands'
`/waypoints reset` keeps the towns of all ten acts, and nothing clears many quest flags at once.

## Commands (Custom commands section, need /item like the mod's other commands)
- `/waypoints_reset <1-10>`: keeps the activated waypoints, and the visited campaign areas, of acts up to the one given.
  The act is the WorldAreas `Act` column. A campaign area is a WorldAreas Id starting `1_<n>_` or `2_<n>_`; other visited
  areas (hideouts, maps) stay. Act 10 keeps the epilogue (act 11). Saved (`CharacterSaves.SetWaypoints/SetVisited`) and
  sent (`Game.SendWaypointList`).
- `/quests_reset <0-10>`: clears the character's saved campaign quest flags (`a<n>…`: `a1q1-KilledHillock`,
  `a2b-KilledStrBandit`, `a4-BeastShake1`, `a5ApproachLilly`) of acts after the one given; 0 clears every one. Other flags
  (Labyrinth, Atlas, league, endgame) stay. Through `Game.SetQuestFlags(..., on: false)`, which saves them and sends the
  flags and stats. Reports the quest passive points before and after: the server itself drops passives beyond the budget
  when the character next loads (`Game.TrimPassives` in `LoadProgress`).

## Approaches
- Act given by the player (picked): exact and predictable.
- Act guessed from the saved quest flags: easier, but side quests can point at the wrong act.
- Resetting quests and waypoints in one command: fewer steps, but the user asked for two.

## Left to the builder
Wording of the replies; the window's parameter controls.
