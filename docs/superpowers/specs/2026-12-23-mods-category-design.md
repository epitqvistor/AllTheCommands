# Mods category: every command other mods add

**Why:** some mods add many commands, and today they are hard to find and partly unusable in the window. A command this
mod does not describe by hand lands under "Other", at the end of the GM Commands list. One that registers several forms
in one usage line shows only its first: Exciting Items registers

    /exciting (Exciting Items: the chances) | /exciting next implicit [1-3] | empowered | extra | all (the next ...)

and the window cuts the usage at the first " (", so it offers a bare `/exciting` and no way to run `next ...`.

**Goal:** a "Mods" category in GM Commands lists every command other mods add, every form of each, ready to run. A mod
installed later appears by itself, with nothing written for it here.

## What the player sees

    v Mods
        Exciting                             Exciting Items
      > Exciting Next Implicit               Exciting Items
        Exciting Next Empowered              Exciting Items
        ...
        Exciting: own arguments              Exciting Items
        Maxchar                              Max character

- Each form of a command is a row of its own. The rows are in order of mod, and each names its mod, as does the frame
  above the open command. The search finds the mod's name.
- A command also gets an "own arguments" row with one free-text box when its usage may have been misread: several forms,
  a choice, a number or fixed words. (Widened after review: Pet Loot's `[on|off|range|...]` takes more than those words.)

## Which command goes where

| Command | Category |
|---|---|
| Described by hand here, another mod's included (State Control, Zoom, PoB ...) | its own, as before |
| Another mod's, not described (`/exciting`, `/maxchar`, `/atlasimport`) | Mods (was Other) |
| Not described, from LocalExile, its modules, `gm-commands` or this mod | Other, as before |

## Approaches

Where the commands go:

1. **Picked by the user:** one "Mods" category in GM Commands. One list and one search for everything.
2. A tab of its own. Built and installed first (2.22.0); the user then preferred the category.
3. A category per mod: a longer category list.

How a command's forms are shown (proposed here, for the user to confirm with this document):

1. **Proposed:** a row per form. Everything a mod can do is visible at once, and the right side stays as it is.
2. One row per command with a "Variant" drop-down: a shorter list, but the forms are hidden until the command is opened,
   and the parameter editors must be rebuilt on each change.

## Parts

**Server: who added a command.** `CommandInfo` gets the mod's id and name, both empty for the Gateway and modules.
`GameEvents.CommandsBuilding.Subscribers(player)` gives each subscriber with its owner. Run them in order on one table
and compare it after each: a command that is new or changed belongs to that owner. The result only labels commands in
the full table (`Program.Commands`) with the same usage. `ModHost.LoadedModContent()` tells mods from modules, and the
name comes from the mod's `mod.json` (its id if unreadable). Done for the catalog request only, not on every access
check. If it fails, the error is logged and every command is listed as before.

**Client: reading usage lines.** A new pure class turns a usage into its forms:

- Cut at every `|` outside brackets; take each form's trailing "(explanation)" off separately.
- A piece starting with `/name` is a whole form. Any other replaces the previous form from its last fixed word on, so
  `next implicit [1-3] | empowered` gives `next empowered`; with no fixed word there, it stands alone
  (`/tp <x> <y> | <id>`).
- Fixed words are sent as they are. `<...>` is required, `[...]` optional; `1-3` in one is a bounded number, `a|b` a
  choice, anything else text.
- A form with nested brackets, or more than the window's six parameters, gets one free-text box.

Hand-written descriptions always win over this.

**Client: the category.** `CommandCatalog.Build` adds the rows of `ModCommands.Build`. Selection and Quick access use the
command's name plus its fixed words as their key; favourites already saved keep working. When a new catalog lacks the
open command (its mod was turned off), it closes. `gen_ui.py` makes the category list a row taller.

## Not covered

- Hand-written titles or descriptions for individual mods.
- Mods with no chat commands, and mods the server did not load.

## Checks

- Unit tests: the usage reader on the real lines of `/exciting`, `/maxchar`, `/atlasimport`, `/tp`, `/cosmetic` and
  `/entity`; which category each kind of command goes to; favourites from an old file.
- `tools/EntryCheck` compiles the server entry against the real Gateway; the layout tests cover both window sizes.
- In game: run `/exciting next implicit 2` from the category and see its reply; turn a mod off and see it leave the list.
