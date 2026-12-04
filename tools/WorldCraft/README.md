# MOD-AC2 World Craft 1

The 3D world editor for Asheron's Call 2: Fallen Kings worlds: the landscape, and every prop, NPC, enemy, portal and lifestone on it.
It opens every kind of Fallen Kings world on this PC:

- **Kingsland**, from the MOD-AC2S launcher (the host install);
- every world made in the **MOD-AC2Server Tool** (its **World Craft…** button, or the list World Craft shows);
- any **server folder** of this project's engine (**Open folder…**);
- any **game folder** itself: the installed Asheron's Call 2, or a Remastery copy of it. Nobody has to host it first; its edits are
  kept in World Craft's own folder for that game folder (`%LOCALAPPDATA%\MOD-AC2 World Craft\Worlds`), and any server given that
  `world-craft.json` (`--world-craft FILE`) applies them.

## Opening a world

- What the editor shows is in the world's `editor-runtime` folder: the land (`terrain.bin`, from the world's `cell_1.dat`), every
  placement (`catalog.json`) and who is in the world (`players.json`). A running server keeps it up to date. For a world never started
  (or a game folder), World Craft reads it first with a server engine of build 161 or later beside it (`--craft-export`: about half a
  minute, on no network address); **Re-read world** reads it again. Whatever cannot be read, World Craft still opens with what the world
  has: its saved edits, climate and starts.
- **Who may edit:** Kingsland asks for its admin password, which only the MOD-AC2S host build knows (as a salted hash). Every other
  world has its own registry: the first time a world is opened, its host registers the world's admin account and password (3 to 32
  characters for the account, 8 to 64 for the password), kept beside the world as `world-admin.json` with the password only as a salted,
  slow PBKDF2-SHA256 hash; every later opening asks for them. World Craft 1 from the site and the one in the Server Tool never carry
  Kingsland's password.
- One editor at a time per world: a second one opens it read only and names who has it.
- **A game folder is no server's world.** Its edits stay in World Craft (`%LOCALAPPDATA%\MOD-AC2 World Craft\Worlds`) until **Send to world…**
  puts them into Kingsland or a Server Tool world: that world's password is asked, its templates checked, its previous version kept, and if it
  is running World Craft waits until it says the changes are live. World Craft 1 from the site does not open Kingsland's server folder: Kingsland
  is edited only with its host install's World Craft and its admin password.
- **Save** writes the world's World Craft document. A running server applies placements and regions within 2 seconds.
  Species starts apply to new characters, and the start hour applies at restart. Every save keeps the previous version in **History**.
- Kingsland is the live world: saving changes it for everyone on it.

## In the 3D view

**Game models** shows nearby placements using meshes and base textures from the world's local game folder. Zoom or focus on a
placement to inspect its shape at the saved scale and heading. Distant placements and assets without a usable mesh appear
as selectable markers. Uncheck **Game models** for the marker view. An older world cache picks up model references when
opened with the current engine or after **Re-read world**.

The **Grade 1 HUD** shows the camera mode, current landblock, local coordinates, edit state and server activity. The **Preview** tab chooses the installed game or Remastery source and auditions game sounds. **Grass** and **Ambience** control the preview while you edit.

| Action | Mouse and keys |
|---|---|
| Orbit | right-drag |
| Pan | middle-drag, or Shift + right-drag |
| Zoom | wheel |
| Fly | W A S D, Q down, E up; Shift for four times faster; **Speed** 1x, 4x, 16x |
| Top view (orthographic) | T or **Top view** |
| Select, add to selection | click, Ctrl + click |
| Move over the ground | **Move** (2), drag; hold X or Y for one axis, Z for height |
| Turn, size | **Rotate** (3), drag sideways; **Scale** (4), drag up or down |
| Snap | **Snap** with **Grid** 0.5 to 10 m (turns snap to 1/32 of a circle, sizes to 0.1) |
| Focus on the selection | F |
| Duplicate, remove, reset | Ctrl + D, Delete, **Reset** |
| Undo, redo, save | Ctrl + Z, Ctrl + Y, Ctrl + S |

Markers are coloured by kind: props silver, NPCs royal blue, enemies red, portals purple, lifestones cyan; each has a nose on its
front, so its heading shows. The selection glows gold and carries the move gizmo (east red, north green, up blue); edited
placements glow faintly. **View** sets how many landblocks (160 m each) are drawn round the focus; **Indoor too** adds the
dungeon and building placements of those landblocks; **Landblocks** draws the blocks' edges on the land; **Density** tints each block
by what it holds (creatures weigh most), from green (quiet) to red (crowded: where the server works hardest).

## Panels

- **Outliner**: everything in the world by kind and landblock, the edited placements and your groups; search by name or id;
  right-click to focus, hide, lock or group.
- **Assets**: every kind of prop, NPC, enemy, portal and lifestone the world has. **Place**, then click the ground for each one
  (Esc stops; **Random heading** turns each). **Prefabs**: save a selection as a reusable group and place it anywhere.
- **Inspector**: the selection's name, place, heading, size, combat (level, health, damage, experience), **Enemy AI**
  (perception: metres within which it attacks on sight, 0 passive; leash: the tether radius; respawn seconds) and **NPC**
  (examine text, conversation pages). With several selected, a change applies to all of them (all but where each stands).
- **Portal destination**: select one portal and enter the cell ID, X, Y, Z and heading in the **PortalDestination** field.
  The server checks for a standing surface in that cell within 3 metres of the chosen height. Clearing the field restores
  the template's route. The portal keeps its template's level and glyph requirements.
- **Edit merchant stock**: select one NPC. Pick items from the world's catalog and enter each item's pyreal price and quantity.
  Use `unlimited` for stock that never runs out. **Use template stock** restores the NPC's inherited offers. Finite stock
  replenishes at server startup or when the stock list changes.
- **Regions**: add a region at the selected placement or the last ground click. Set its type and half-dimensions in metres.
  A **Trigger** posts its message to the player on entry. A **Barrier** puts a player back if a move crosses it, and a **Kill**
  region uses the ordinary death rules. A **Safe** region permits agreed duels. A **Conflict** region follows the world's PvP
  rules. Safe regions take precedence when the two overlap. Indoor regions apply within the named room.
- **Tools**: the **Spawner** (copies of the selection round it: a camp, a herd, a grove, with size variation), **Clear an
  area** (every placement of a kind within a radius), **Groups**, **Hide and lock** (the editor's own; players see no change).
- **Climate**: the sky's fog, light, rain and wind and the start hour; **Apply climate to this PC's game** writes them into this
  PC's Remastery game copy (players need the same copy to see them).
- **Weather** (in Climate, 0.5.6): **Dynamic weather** and a weight for each kind of day: clear, the 2002 midday shower, morning mist,
  a grey afternoon of drizzle and a midday storm. The 2002 game chooses each day's sky from its own list (the shower and the clear
  day, half each); with Dynamic weather on, Apply climate writes the three new days (made from the copy's clear day) and the list
  with these weights into the game copy, and the game rotates them itself. `Remaster weather COPY CLEAR SHOWER MIST DRIZZLE STORM`
  does the same from the command line, and `Remaster audit-weather GAME` shows any game folder's list.
- **Starts**: where a new character of each species first appears.
- **History**: every saved version; restore one into the editor, then save.

## Grade 1 authoring

- **Create** places a person or sign using a local world template. Choose the appearance and enter the name and greeting or sign message, then click the ground. Edit the saved name and description in Inspector. Players double-click the person to talk or the sign to read it.
- **Quests** creates a hunt for a placed NPC. Choose the creature, number of defeats, minimum level, experience, optional item and repeat rule. Save or send the quest to a world with a Grade 1 server. Players accept and turn in the hunt at that NPC.
- **Items** searches the world's supported item definitions by name or hexadecimal ID. A current engine also exports the model and icon IDs, available base stats, species restrictions and description. The same definitions appear in merchant stock and quest rewards.
- **Place item** sets the selected database item on the ground for a nearby player to take. **Place chest** chooses a chest model and up to eight exact contents. Use **Edit loot** on a creature or chest to choose its contents or restore normal loot. A creature's chosen items appear on its corpse for the player with kill credit. Authored chests reserve contents for the first opener. Ground items and chests restock after 30 minutes in a running world and start stocked at server startup.
- **Connection** shows the activity reported by the world's server. For Server Tool worlds, choose the profile's LAN or WAN endpoint. **Check connection** resolves IPv4 and measures the game login reply from this PC. An internet player can use the same check from outside the host's network. The Kingsland editor also offers the site's public status check.

## Grade 1 terrain

**New world** creates an editable project over a rectangle of the chosen game's world, with a start location for each species. In **Land**, click the ground and apply a brush to raise, lower, level, smooth, paint or restore the terrain around the click. The texture chooser previews the base materials from the selected game source. Flat, hills and valley presets generate terrain across one to eight landblocks per side, with a blend into the surrounding land. The game archive's height table sets the available elevations.

Save the draft to keep the edited vertices. **Export cell archive** writes a new `cell_1.dat` and reopens it to verify its records. Use that archive in a separate game copy and point both the Server Tool world and its players at game copies with the same terrain. Reposition affected objects and starts as needed. Existing indoor records and scenery placements are carried over from the base archive.

## What World Craft can and cannot do in a 2002 game

The game client draws only what its own data files hold, so World Craft edits two things: the world the server runs (placements,
creatures, NPCs, rules: everything players meet) and, through the Remaster tool, records of a player's game copy (the sky).

| Feature | Status |
|---|---|
| 3D viewport: orbit, pan, zoom, fly, speed, top orthographic view | done (0.5.4) |
| Move, rotate and scale tools, axis locks, grid snapping, ground-following | done (0.5.4); rotation is the game's heading (turning about the vertical) |
| Outliner: search, kinds, landblocks, groups, hide, lock | done (0.5.4) |
| Asset browser and prefabs | done (0.5.4); the browser offers the kinds the world already places |
| Spawners with respawn timers and tether radii, aggression | done (0.5.4) |
| NPC conversation pages and examine text | done (0.5.4) |
| Player spawn points | done (species starts) |
| Sky, fog, rain, wind, start hour | done (one climate for the whole sky, applied to this PC's game copy) |
| Dynamic weather | the game's own day rotation: mist, drizzle and storm days beside the 2002 shower and clear days, weighted (0.5.6) |
| Collaborative safety: one editor per world, history of every save | done (0.5.4) |
| Terrain sculpting and painting | Grade 1 brushes, installed terrain materials, landform presets and `cell_1.dat` export |
| Trigger volumes, safe zones, PvP regions, kill zones, invisible walls | editable in **Regions** on server build 167 or later |
| Merchant stock and portal destinations | editable in the **Inspector** on server build 166 or later |
| Patrol paths and faction tags | next (server rules) |
| Density overlay (where the world is crowded and its server works hardest), landblock grid | done (0.5.4) |
| Every world type: Kingsland, Server Tool worlds, server folders, game folders and Remastery copies, never-started worlds read on opening | done (0.5.4) |
| Play-in-editor, a publish step for the client patch | next |
| Foliage and road tools | partly possible: the game grows its own scenery from terrain types, so painting a type changes it |
| New 3D geometry (grayboxing, CSG, modular dungeon kits), decals, light/reflection probes, volumetric clouds, spatial audio emitters, occlusion volumes, navmesh baking for the client | not possible: the 2002 client cannot load geometry or effects its data files do not hold |

## Updates

World Craft 1 downloaded from www.mod-ac2.net checks the site when it starts; **Check for updates** (in the world list and the toolbar)
asks again any time, and turns into **Update to …** when a newer one is published. The update is downloaded from the site and put in only if its size and SHA-256 are the published ones,
none of its paths leads outside the folder, and the program inside is the published version; the files it replaces are set aside first
and all put back if any step fails. Save your changes before updating. The World Craft inside the MOD-AC2Server Tool updates with the
tool, and the host install's with its build.

## Building

`build.cmd` builds the Mod-AC2 edition into `dist\worldcraft` (beside the launcher, which opens it on Kingsland);
`tools\Build-ServerTool.ps1` builds the open edition into `dist\server-tool\worldcraft`; `tools\Build-WorldCraft.ps1` builds World Craft 1's
own download (the open editor and engine) into `dist\world-craft`, and `tools\Make-WorldCraftPackage.ps1` packages it for the site. Open `tools\WorldCraft` in an IDE to
change the editor; it is plain C# (WPF, no XAML), with the world document in `shared\WorldCraft.cs` and the server side in
`server\WorldCraftGameplay.cs`.

`MOD-AC2 World Craft.exe --server DIR | --world DIR | --project DIR` opens a host, Server Tool world or editor project directly. Add `--game DIR` to choose game data. `--snapshot PNG [--tab NAME] [--top]` saves a read-only editor capture.
