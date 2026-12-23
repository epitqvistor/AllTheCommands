# Own values for Split Personality in the roll editor

## Why
Split Personality's modifiers have one fixed value each (25% per passive, +5 or +40), so Jewels > Unique Jewel offers its
stats but no value to type. The player wants their own values there, without going through the Item Creator's free mode.

## Approaches (picked: 2)
1. Leave it to the Item Creator's free mode: nothing to build, but the stat is swapped by hand among every modifier.
2. **Picked by the user:** value boxes in the roll editor, beside the stat choice.
3. A button that opens the jewel in the Item Creator: smaller, but it still ends in the less direct editor.

## Design
- Only Split Personality; every other jewel is as before.
- The server describes its explicits with the ranges a player may type: 0-1000 for the effect per passive, 0-10000 for a
  stat. The start value stays the game's, so an untouched jewel is the ordinary one. The window already shows a box for
  any value with a range.
- The effect multiplies the stats, so the limits keep the sum of a long path far inside the Gateway's int totals.
- Values out of the game's ranges need `/item_give`, as in free mode. Without it the jewel is described and built with
  the game's values.
- The same stat twice stays refused. A server older than 0.9.0-beta has only Accuracy; its values can be changed too.
- An empty box is the start value; the caption says "empty = default" where that is not the maximum.
