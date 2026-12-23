# AllTheCommands

A mod for **LocalExile** (Path of Exile 3.29), built on **LECE** (LocalExile Client Extender) as a dual-side mod (Tier 2: server + client). It adds an in-game window that runs LocalExile commands with one click, and an Item Creator for Foulborn uniques and base items.

## Installing (players)

You need LocalExile 0.7.3-beta (Path of Exile client 3.29.3c or 3.29.3d) and, for most of the GM Commands tab, the `gm-commands` mod. With Waypoint 0.26.0 you also need [Node.js](https://nodejs.org) 24 installed (with "Add to PATH" on).

1. In Waypoint open **Mods → Browse**, add the repository `epitqvistor/AllTheCommands` and install **All The Commands**.

   Or install from a folder: download `all-the-commands-<version>.zip` from the [latest release](https://github.com/epitqvistor/AllTheCommands/releases/latest), unzip it, then in Waypoint open **Mods → My Mods**, click **⋮ More** next to the search box and choose **Install from folder**. Pick the unzipped folder, the one with `mod.json` in it.
2. When Waypoint asks, install and enable **LECE** (LocalExile Client Extender) and approve **raw access**. If LECE is off, turn on **Settings → Enable LECE client extender**. Without LECE only the server half runs and no window appears.
3. Close the game completely and start it again from Waypoint.

In game, the HUD menu (the menu holding Options and Social) has an **All The Commands** row, and **F8** opens the window. If neither shows up, check that LECE is enabled and look in `logs\nativemods-shim.log`. To use another key, rebind "Toggle All The Commands" in the Pause Menu under Mods, in Options > Input, or in `Client/Mods/keybinds.json`; the menu row and the window's footer show the key bound now. The mod needs LECE 1.6.11 or later (HUD menu entries). A LocalExile newer than v0.8.0-beta needs LECE 1.8.0 and Waypoint 0.26.0: with an older LECE it disconnects with "missing LECE handshake".

**"The mods' game data is missing"** (2.11.1; before that, F8 drew a broken window and the HUD disappeared): LECE builds the mods' images and data with Node.js, and Waypoint 0.26.0 no longer offers it the one that comes with LocalExile. Install Node.js 24, close Waypoint completely, open it again and start the game from it. If the window then asks to restart the game once, do that: the data was built while the game was starting. Waypoint's Mods page shows the reason when the data cannot be built.

You don't need to copy the `Metadata/UI` files by hand: the installer puts them in `Client/Mods/all-the-commands/`.

## Requirements (building)

- .NET 10 SDK
- A clone of [LECE](https://github.com/LocalExile/LocalExile-ClientExtender) 1.8.0 next to this repository: `..\LocalExile-ClientExtender`. Pass a different path with `-p:LeceRoot=...`.
- LocalExile with client 3.29.3c or 3.29.3d and LECE enabled in Waypoint; without it the client does not load the mod's client half.

## Layout

```text
mod.json, settings.json   Waypoint manifest + settings
src/Shared/               protocol (message records, constants)
src/Server/               server half -> all-the-commands.dll (ServerBridge)
src/Client/               client half -> all-the-commands.Client.dll (Client.Sdk)
client/                   .ui files (written by tools/gen_ui.py) and the window's texture, loaded into the client
art-src/ui-atlas.png      the texture's source, drawn by tools/gen_ui_art.py
tools/Installer/          installer (WaypointModInstaller from LECE)
scripts/deploy.ps1        build + validation + install
```

## Building and installing

```powershell
./scripts/deploy.ps1 -AuditOnly   # build and validate only, no changes to the game
./scripts/deploy.ps1              # install into D:\LocalExile-src (the LECE-enabled install, asks before granting raw access) + restart its game
./scripts/deploy.ps1 -NoRestart   # install without closing the game
./scripts/deploy.ps1 -AllowRawAccess   # same, without the raw-access question (unattended runs)
```

The server reloads the mod by itself (hot reload), so the script only restarts the client (`Game.patched.exe`) with the same `--patching-server` as the running game.

In game, open the window from the HUD menu (**All The Commands** row) or with its key (**F8** unless rebound). Insert is not used: LECE 1.5.0 reserves it for its own overlay.

## Look

- The whole window is black and red: black panels, dark red borders, red-orange headings and a red accent for the main action of each tab (Execute, Generate item) and for what is selected. The tabs are the window's own (2.6.0), as the game's tabs are always bronze; it shows at most 10. Item text keeps the game's own colours.
- The window has its own images (2.2.0): a frame with a red gem in each corner, a dark grained surface, buttons that light up under the mouse and sink when pressed, fading red rules and gems on the panel titles. `tools/gen_ui_art.py` draws them and lists them in `mod.json` (`spritePatches`), which the installer merges into the game's sprite list; its header says how to encode the texture.
- Long lists turn pages with numbered buttons (`< 1 2 3 ... 9 >`) instead of a scrollbar, and each page holds exactly the rows that fit, so no row is ever cut off.
- **Lists: Pages | Scroll** (2.9.0), left of the close button, gives the long lists a scrollbar and the mouse wheel instead of pages: the commands, the suggestions, the uniques and bases, and the modifiers to add. The last two come from the server, so they scroll 50 entries at a time and keep their page numbers for the rest. The choice is kept in `%LOCALAPPDATA%\LocalExile\all-the-commands\lists.json`; tabs of other mods (Smart Atlas, Vaalforged Drop) have lists of their own and do not follow it.
- Choices of two or three options are switches (Free `Off | On`, `Unique items | Item bases`, a GM parameter with 2-3 values).
- GM Commands: the usage line is coloured (command red, required parts gold, optional parts muted), required parameters have a red `*`, each command in the list shows its `/name`, and a finished command shows in a green or red bar.
- Borders and lines (2.8.0) are two units thick: a line of one unit is under a pixel at most resolutions, and some were not drawn. Drop-downs are the mod's own and open with every choice in view.
- Texts (2.8.1, small capitals 2.8.2) are measured letter by letter with weights fitted to screenshots, so a line of wide letters (m, w) is broken or cut before the game wraps it over the next one.
- Item Creator (2.7.0): a toolbar and three columns, as GM Commands. Items are listed with their inventory art, which the preview shows too (read from the game's ItemVisualIdentity table). The item's own modifiers show their chosen values in the text and the range at the right. The preview is a card like the game's item tooltip beside the item's art, as tall as the item needs. The steps' badges get a green tick as the item is chosen and given modifiers, boxes count its prefixes, suffixes, fractured and Foulborn modifiers, and Generate ends in a green or red bar. A modifier too long for its row is cut, and hovering it shows all of it.
- Known limits: a long wrapped suggestion can split across two pages.

## GM Commands tab

- The command list comes from the server: every chat command the character can type, from the `gm-commands` mod, the server's own modules (Atlas, Pantheon, Tattoos, Delve, vendors, the player commands such as `/played`), the Gateway's (`/mod`, `/reload` ...) and other mods (State Control, Zoom, PoB, Expanded Currencies, LE.trade, Vaalforged Scarabs). Clicking runs a command the same way as typing it in chat, and the reply shows in the window, in chat and as a notification.
- **Custom commands**, the first section, holds the commands this mod itself adds: `/atlas_all`, `/auto_doors`, `/shroud_walker`, `/waypoints_reset`, `/quests_reset`, `/recipes_unlock`, `/wombgifts`, `/hiveblood`, `/stash_upgrade` and `/voidstones`, and `/alllabs` where the All Labyrinths script mod is installed.
- **Mods**, near the end, holds every command another mod adds that is not described here (2.20.0), with the mod's name on the row. The search finds them by that name too. A mod installed later appears by itself; one that is off has no commands to list.
  - Each form in the usage line a mod registered gets a row: Exciting Items' `/exciting ... | /exciting next implicit [1-3] | empowered | extra | all` gives **Exciting**, **Exciting Next Implicit** (with a box for 1-3), **Exciting Next Empowered** and so on.
  - A usage line is written for people, so it can be misread. A command with several forms, a choice, a number or fixed words therefore also has an **own arguments** row that sends whatever you type.
- Commands are listed under their categories, with search, a category filter and hover tooltips. A click on a category closes or opens it.
- Three columns: the commands, the chosen command, and the suggestions for its parameter. A command without suggestions shows Quick access there: your own list. **Add to Quick access** on an open command puts it there, **Remove from Quick access** takes it out; a click opens a command, it does not run it. The list is kept in `%LOCALAPPDATA%\LocalExile\all-the-commands\quick-access.json`.
- Item suggestions (2.4.0) show the item's inventory art, with uniques in their own colour, and can be narrowed to uniques or base items.
- Preview shows exactly what Execute will send, or what is still missing, and the result shows in a green or red bar right under it. Hover a result too long for the bar to read all of it; the full reply is also in chat.
- **Server replies** (2.6.0) fills the space between the result and Execute: the commands run from the window with what the server answered, newest first. It gives way to a command that needs the room.
- Parameters are set in text boxes, switches and dropdowns. Item, monster, area, gem, stat, NPC and quest flag fields suggest values from the server's catalogues.
- Unique and radius jewels have a roll editor for choosing each modifier's value.
- **Auto Open Doors** (`/auto_doors [on | off]`): doors, grates and smashable barriers of campaign areas open as the character comes within 30 cells, for everyone in the instance. It stays on until turned off, saved per character (2.15.0). Labyrinth and Trial, boss arena, Heist, Incursion and quest doors still open their own way.
- **Headhunter Shroud Walker** (`/shroud_walker [on | off]`, 2.12.0): off, a Shroud Walker stolen with Headhunter no longer teleports the character onto enemies and leaves no smoke; Headhunter's other stolen modifiers still work. On by default, as in the game, and saved per character (2.15.0). A map's "Players have Shroud Walker" is not changed.
- **Reset Waypoints to Act** (`/waypoints_reset <1-10>`, 2.13.0): keeps only the activated waypoints, and the visited campaign areas, of the acts up to the one given; the quests the server derived from the others go with them (an undo for gm-commands' `/waypoints all`). Hideouts, maps and other visited areas stay. Act 10 keeps the epilogue. Saved; change area afterwards.
- **Reset Quests to Act** (`/quests_reset <0-10>`, 2.13.0): clears the character's campaign quest flags (`a1q1-…`, `a2b-…`) of the acts after the one given, 0 every one; Labyrinth, Atlas, league and endgame flags stay. Their rewards go with them, Kitava's resistance penalty included; quest passive points are counted again, and passives beyond the new budget are taken back when the character next loads. Saved; change area afterwards.
- **Unlock Crafting Recipes** (`/recipes_unlock [campaign | all]`, 2.14.0): unlocks the crafting bench recipes a character finds on its plaques in the campaign (44, acts 2-10 and the epilogue), for when the acts were skipped with commands; `all` also the Labyrinth and map ones (130 in all). The same league quest flags the plaques set, saved for the account in the league and shared by its characters; refused where a Hardcore character cannot gain league progress.
- **Give Wombgifts** (`/wombgifts [provisioning | lavish | ancient | mysterious | all] [count] [item level]`, 2.16.0): puts Wombgifts for the Genesis Tree into the inventory, 1-60 of the kind (or of each kind with `all`, the default), at item level 1-100 (83 by default), made by the Breach module's own factory as a drop is. When the inventory fills it says how many did not fit.
- **Give Hiveblood** (`/hiveblood [amount | max]`, 2.16.0): adds Hiveblood through the Breach module, saved for the account in the league and never past its capacity (100,000); with no amount it fills it to the top.
- **Upgrade Stash Tabs** (`/stash_upgrade [premium | quad] [tab name | all]`, 2.19.0): turns the tabs of a name in the personal stash, or all of them, into premium tabs (the default; from normal ones), which can be renamed, recoloured and made public, or into quad tabs (from normal and premium ones; near an open stash it waits until you step away). Name, colour, place and items stay, in a quad tab in its top left quarter; other tab kinds are left alone. It cannot be undone.
- Destructive commands (passive reset, kill, despawn, etc.) need a second click.
- How commands look and what parameters they take is described in [CommandCatalog.cs](src/Client/GmCommands/CommandCatalog.cs). A command missing from it still shows up, under "Mods" or, when no other mod added it, "Other".

## Item Creator tab

- **Unique** mode starts from a unique (optionally only those with a Foulborn version); **Base** mode starts from an item base.
- The unique list's toggle also shows **legacy versions**: how a unique was before a patch changed it, with its old modifiers and roll ranges (for example "The Anvil (Pre 2.6.0)"). They come from [Path of Building Community](https://github.com/PathOfBuildingCommunity/PathOfBuilding)'s export data (MIT; item data © Grinding Gear Games), shipped in [legacy-uniques.tsv](src/Server/Foulborn/legacy-uniques.tsv). `python -I tools/gen_legacy_uniques.py --mods-db <LocalExile>/data/client.db` rewrites that table. The server offers only the versions this game's data can make, and it logs how many those are when the Creator first loads. Uniques whose versions depend on more than one choice (such as Eyes of the Greatwolf) and versions with a modifier the game no longer has are left out.
- **Legacy Foulborn modifiers**: a Foulborn modifier a patch made weaker is also listed with its old values, marked "(legacy, before 3.28.0)" (for example Choir of the Storm's "Mana is increased by 50% of Overcapped Lightning Resistance" or Deidbell's (25-50)% increased Warcry Buff Effect). They come from the PoE Wiki's unique pages, shipped in [foulborn-legacy-values.tsv](src/Server/Foulborn/foulborn-legacy-values.tsv).
- Offers only the modifiers the item can really have: Foulborn mutations, up to 3 unique implicits and affixes. Each value can be set by hand, at its minimum, maximum or at random, and one modifier can be empowered past its range.
- More pools in the modifier browser: **Essence mods** (the modifier each essence forces on the base's item class, any item level; they count as prefixes and suffixes), **Eldritch implicits** (Searing Exarch and Eater of Worlds, tiers 1-6, one of each, on normal, magic and rare helmets, body armours, gloves and boots) and **Corruption implicits** (the base's Vaal implicits at the item level, up to 2, only while the item is corrupted). The item keeps its own implicits next to them.
- A text cut to fit its place shows in full when hovered.
- Item level, quality, rarity, corruption and a Volatile Vaal toggle; presets can be saved and loaded.
- **Crucible** (2.11.0): weapons, shields and fishing rods have a `Modifiers | Crucible` switch over the middle column (with Free on, every item has it). The Crucible view has the five slots of the old passive trees and, under them, the modifiers the selected slot can have; a click puts one in, a click on the one that is in takes it out. With Free off the server lists and checks what the tree allowed: the slot's column, the base, the item level, each passive once and at its best tier. With Free on any Crucible modifier goes in any slot of any item, at its own values; magnitude modifiers count towards the 100% limit below. The Ruthless versions and the passives that only raise the vendor price are left out.
  - In the Crucible view the preview card takes the whole right column down to Reset, so a full item's modifiers show together; the art, the typed modifiers and the item properties are back in the Modifiers view. An item the server refuses keeps its modifiers on the card, under the reasons (both views).
  - The modifiers are in orange on the item, take no prefix or suffix place, and are kept in presets. An item code marks them as scourge modifiers, so older versions read it too; Import and Edit put them back in slots. With Free on, a pasted line marked `{crucible}` (as Path of Building writes it) goes in a slot.
  - There is no working passive tree and no Crucible experience: LocalExile has neither. "May not work" marks a modifier with a stat the server's code does not name. That is an estimate made by `tools/gen_crucible_stats.py` from the LocalExile 0.7.3-beta source: a modifier without the mark is not proven to work.
- **Free mode** (the **Free** `Off | On` switch, off by default) is for testing and theorycrafting items the game's rules would refuse. It adds **ALL mods** pools (every modifier of the game data, as an explicit, an implicit or an enchantment, Foulborn ones included, and the scourge modifiers as scourge: LocalExile has no Blacksmith's Anvil) and lifts the limits on how many modifiers, families, duplicates and values. The item's own modifiers can be removed, any explicit can be fractured, quality goes up to 255, a base can be made unique, and the **Vestigial** and **Foulborn** flags are set by hand. **Sockets** (2.17.0, the socket editor of AllTheCommands-Experimental): the **Sockets** button, next to Vestigial and Foulborn, shows the layout and opens a popup with the game's own socket and link images (2.17.1): click a socket to change its colour (R, G, B, W, then A for abyssal), click the gap between two to link them, or type the layout as item codes write it (`RRGB BB` is a 4-link and a 2-link, `A A` two abyssal sockets; D for delve) and press Enter or **Use text**. Abyssal sockets are never linked, and the item gets the "Has N Abyssal Sockets" implicit that grants them (raised if it already has one): the game lets a character equip an item only with that modifier. **Base default** gives the base's own sockets. Any base that can have sockets takes up to 6, whatever its class (a 6-link pair of gloves or wand); a base without any (a belt, a ring) or with one fixed socket (an Unset Ring) keeps only the sockets the game gives it, and the preview says so. The server still checks that the item and every modifier exist, and keeps each value within ±500,000 and the item's modifier-effect stats (explicit, prefix, suffix, unveiled) to 100% together, so stats summed over many items cannot overflow. The server only builds free-mode items, item codes included, when its **Allow Item Creator free mode** setting (`freeMode`, off by default) is on. With free mode off nothing changes.
- `/auto_doors` and `/shroud_walker` keep each character's choice in the server's `data/mods/all-the-commands/toggles.json`, written only on a change; it outlives a server restart, a reload of the mod and an update. A file that cannot be read is logged and every character starts at the defaults (doors off, Shroud Walker on).
- The window does only what the player could type in chat: each server request needs a chat command in the player's own table (`src/Server/ServerAccess.cs`, one table for every request). Making items and reading the Item Creator's and unique rolls' data need `/item`; free-mode items and item codes need `/item_give`; the command list and values need only to be in game, and a command runs only if it is in the player's table. This mod's own chat commands, `/voidstones`, `/atlas_all`, `/auto_doors`, `/shroud_walker`, `/waypoints_reset`, `/quests_reset`, `/recipes_unlock`, `/wombgifts`, `/hiveblood` and `/stash_upgrade`, typed or run from the window, also need `/item`. A request without an entry, or a table the server cannot build, is refused.
- **Modifiers as text** (free mode): type one under the preview as the item words it (`+90 to maximum Life`) and press **Add** or Enter, or **Paste** several lines, or a whole item copied from Path of Building or the game (24 modifier lines at a time; a sentence over two lines that is switched off or an implicit in Path of Building is only read right by Import). What was not added is listed over the preview with the closest wordings, and clicking one puts it in the box. Click a modifier of the preview to change its text in the box and **Save** it (click it again, or empty the box, to cancel).
- **Any stat as text** (free mode): a line no modifier of the game has, such as `Recover 10% of Life when you Block`, is read against the game's stat descriptions and carried on a Mods row with that stat. For stats no stock row has, the client half appends 2,940 rows (`client/patches/all-the-commands.datpatch.json`, written by `tools/gen_custom_stat_rows.py`); the client always gets them, free mode on or not, and nothing rolls them. A stat still does something only if the server implements it.
  - Saved items name their modifiers by HASH16, so each row sets its own, kept when the generator runs again. The values avoid stock rows and the rows of every mod installed when the generator ran, and the patch depends on nothing, so it merges first and other mods' rows keep their hashes. A row another mod adds later can still land on one of these values; its hash then moves by one, which changes that mod's modifier on items saved without AllTheCommands installed.
  - The rows name stats by `Stats.datc64` row index, as Waypoint before 0.25.0 reads no `$lookup:`. Run the generator again (`py tools/gen_custom_stat_rows.py --localexile <install>`) after a client update; a stock row taking one of the hashes would otherwise fail the merge.
- **Gems up to level 40 and 100% quality** (2.18.0): `/gem Fireball 40 100`, **Create Gem** in the window, or a gem code (`{"gem":"Fireball","level":40,"quality":100}`). Where GM Commands' `/gem` exists, this mod's takes its place, with the same arguments. A gem above its cap (20 for most) is corrupted and gains no experience. The skill, its damage and its costs are those of the level given. The level goes up to the last one the skill has data for: 40 for most, 10 for Empower or Portal. The client would work a gem's level out by itself and stop at the cap, so the client half hooks the two functions that do it (2.18.1, `src/Client/GemLevelHooks.cs`); a player without the client half sees level 20 on the item. The character needs the level the skill's tables ask for: 72 at gem level 21, 90 at 30 and 100 at 40 for most skills. Level 21 gems and every other gem are unchanged; without this mod on the server, a gem above level 21 works as one at its cap.
- **Item codes** (free mode): **Export** copies the item as a text code (`ATC:{json}`: the unique or base, rarity, level, quality, flags, states, sockets and every enchantment, implicit and explicit by its Mods.dat id and values). **Import** reads one code onto the item, or many (one per line, for example a whole character) straight into the inventory; gem codes (`{"gem":"Precision","level":21,"quality":20}`, with `"corrupted":true` for a corrupted one) and plain items work too, and slash commands pasted with them are listed first and run, after the items, only once Import is clicked again (**Confirm**). An item copied in game (Ctrl+C, or the advanced copy) or from Path of Building (your build's item list; its unique database copies no item text) can be imported as it is, one at a time: its unique or base, rarity, level, quality, sockets, states and modifiers are read from the text, and lines that are no modifier the game has are listed over the preview. So are values that are not read in full (scaled by a catalyst or a corruption, in a text that gives them without it), and modifiers whose number stands for a name (the passive of an Impossible Escape or a Forbidden Flame, the gem of a Replica Dragonfang's Flight, a cluster jewel's small passives): add those from the lists. A map's tier is not read, and of a modifier of the item's own that the text has only in part the rest is at its best roll (both are listed). Items that do not fit wait for the next Import. With nothing usable on the clipboard, Import reads `import.txt` next to the presets (`%LOCALAPPDATA%\LocalExile\all-the-commands\`). **Edit** loads the item held on the cursor; Generate then replaces it (only after the new item is in the inventory, starting from the held item so that everything a code does not carry is kept, such as scourge modifiers, the defence roll, a catalyst quality or socketed gems; the preview lists what is kept). An item with a modifier that has no Mods.dat id cannot be edited, and a base takes at most 6 sockets (none past its own if it has no sockets).
- The server's **Enable All The Commands** setting (`enabled`) off makes the server refuse every request of the window; the window shows why.
- The server checks every item against LocalExile's data and rules and builds it with the game's own code, so the preview and the generated item are the same.

## Adding a tab

Implement `ITabPage` ([src/Client/Ui/ITabPage.cs](src/Client/Ui/ITabPage.cs)) and add its factory to `TabFactories` in [AllTheCommandsClientMod.cs](src/Client/AllTheCommandsClientMod.cs).

## Tabs from other mods

Another client mod can add its own tab to the window without referencing this mod's assembly (every client mod loads in its own AssemblyLoadContext). The contract, `AllTheCommands.ExternalTabs.v1`, uses only BCL and LocalExile.Client.Sdk types ([src/Client/Ui/ExternalTabs.cs](src/Client/Ui/ExternalTabs.cs)):

- `AppDomain.CurrentDomain.GetData("AllTheCommands.ExternalTabs.v1")` is a `ConcurrentDictionary<string, object>`. Whoever comes first creates it under `lock (AppDomain.CurrentDomain)` and sets it with `SetData`; it is never removed.
- Entry `"tabs"` is a `ConcurrentDictionary<string, object>` from your mod id to `(string Title, Action<IUiControl> Build, Action Shown, Action<float> Frame, Action Closed)`. Add it in `Load`, remove it in `Unload`.
- Entry `"host"` is an `Action<string>` that shows a line in the window's footer. It is there while All The Commands is loaded.
- Entry `"page"` is a `(float Width, float Height)`: the room your layout has, in `.ui` units (2.0.0 and later; 1390 x 756 before). Read it in `Build`; it depends on the screen.
- Entry `"text"` is a `(Func<ITextBox, string> Read, Action<ITextBox, string> Write)` for the text of your `.ui` text boxes, which LECE does not reach on 3.29.3d (2.5.0 and later). A box raises no event when the player types, so read it in `Frame`. Take it in `Build` and let go of it in `Closed`.

The window reads the tabs each time it opens and puts them after its own, ordered by mod id. `Build` gets the tab's content container the first time the tab is selected (so a window opens without building every tab); `Shown` runs when the tab is selected, `Frame` once per game frame while the window is open and the tab has been built, and `Closed` when the window closes (only for a tab that was built). If a call throws, the error is logged, the tab shows "This tab failed: …" and the rest of the window keeps working. Put `"all-the-commands"` in your `nativeClient.depends` so your mod loads after this one.

## Debugging .ui files

When the game fails to load a layout, `logs\nativemods-shim.log` only shows `0xE06D7363`, with no line number. Then:

1. Split the file into pieces in `client/Metadata/UI/Mods/all-the-commands/probe/<name>.ui`. Each piece needs its own root id.
2. Install: `./scripts/deploy.ps1 -NoRestart`.
3. Start the game with the environment variable `ATC_UI_PROBE=<name1>,<name2>`. On the login screen the mod loads each piece and logs `[probe] OK/FAIL`.

Known 3.29 pitfalls: `max_length` on a `TextBox` breaks the parser, so set the limit in code with `ITextBox.MaxLength`. Declare text boxes as in the LECE examples: `font = Fonts[ "TextBox" ].Normal;` and `caret_colour = Colours.White;`.

## Contributing and license

Pull requests are welcome. [CONTRIBUTING.md](CONTRIBUTING.md) explains how to prepare one. The project is licensed under [MIT](LICENSE).
