# A larger, more readable window

**Why.** The window took about a third of the screen: names were cut, captions wrapped over their neighbours, and
near-black panels on a near-black window ran together.

**Approaches.** (A) only enlarge it: quick, still runs together. (B) enlarge and rearrange it: **chosen**. (C) a
step-by-step wizard: roomy, but more clicks and never the whole item in view.

**Design.**
- The window is 2400x1440 of the 1600-high UI space; on a screen too narrow for that (4:3, 5:4) it is 1960x1440.
  `WindowLayout` picks one each time the window opens and is the only place code takes widths from.
- The .ui files come from `tools/gen_ui.py`, one set per width. Tests hold them to `WindowLayout`.
- Rows are 36 high, alternately shaded; the selected one is bright. Panels, wells and the window differ in shade.
- Item Creator, left to right: 1 choose an item, 2 add modifiers, 3 edit modifiers, 4 preview and Generate. Presets
  and item codes are in the toolbar.
- GM Commands: a wide list, then the description, parameters and suggestions; Execute sits under the parameters.

**Non-goals.** No change to what any control does. Tabs of other mods keep the size of their own
layout, but the window says how much room they have (entry `"page"` of ExternalTabs.v1), which Smart Atlas 1.5.0 fills.
