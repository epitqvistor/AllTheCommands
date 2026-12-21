# All The Commands

An in-game window that runs the chat commands (GM Commands, the server's own and other mods') from organised, searchable panels, and an Item Creator for Foulborn uniques and base items.

Works with LocalExile 0.7.3-beta (Path of Exile client 3.29.3c or 3.29.3d). Most of the GM Commands tab's commands come from the `gm-commands` mod. With Waypoint 0.26.0, install [Node.js](https://nodejs.org) 24 too: without it the mods' game data cannot be built and the window does not open.

After installing from Waypoint's Browse panel, install and enable **LECE** (LocalExile Client Extender) 1.6.11 or later (1.8.0 with a LocalExile newer than v0.8.0-beta) when Waypoint asks, approve **raw access**, then restart the game from Waypoint. In game, the HUD menu has an **All The Commands** row (it shows after a trip to character select if the mod was turned on in game), and **F8** opens the window (rebind it in the Pause Menu under Mods, in Options > Input, or in `Client/Mods/keybinds.json`).

This folder exists for Waypoint's Browse panel, which reads `mods/<id>/` for each entry in the repository's `mods.json`. The mod's source and full documentation are at the [repository root](../../README.md).
