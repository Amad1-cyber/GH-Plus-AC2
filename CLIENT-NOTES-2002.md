# What the 2002 client (6330) really expects — verified notes

The installed game is **ac2client.exe 2.0.20.6330 (2002)**. The reference projects in `third_party` (AC2RE = 2017, Pyrealium =
build 7148/7230) describe **later** clients, and several layouts differ. Every layout below was checked against either a request
the real game sent (recorded in `dist\server\server.log`) or the client's own code. Anything not listed here is still only
"taken from a reference project" and may be wrong the same way.

## Vault glyph continuation (0.4.25)

The installed key-name enum is `0x230000B4`; creature hoarder profile names come from `0x23000106` (45 names matching
`GP_<creature><place>_GlyphDropperHoard`). The only usable glyph item recovered here is Test Glyph, entity `0x47001335`,
with model `0x1F0001CF` and icon `0x41003418`. Kingsland gives it each vault's literal name and preserves that name in saves.
The 21 captured vault names identify **surface entrance buildings**, not the inhabited underground dungeons. The loaded
route table supplies no usable destination for these entrances. Kingsland labels its replacements as authored routes into
existing inhabited dungeons; this does not recover the original vault interiors or progression. Entry consumes one glyph,
using the existing inventory destroy/initialization and portal movement messages; creature drops use the already verified
corpse loot and pickup messages. Packet replays verify the outgoing script objects against the 2002 library. None of this
establishes real-client rendering or interaction; those checks remain open.

## Crafting records and material quantities (0.4.31)

The installed library names 456 `Rcp_` records; all their graphs decode. The common Recipe base has 27 words, Ingredient
12, CraftCheckEntry 3, CraftRandomEntry 3, ProduceRecipeAction 3 and PlayerEffectRecipeAction 2. Each WState node's
package half-word identifies its action; field-count matching alone cannot distinguish production from unrelated actions.
Recipe words 3/4/5 name the ingredient list/name/description, 9 is the minimum level, 25 the fixed gold cost, 2 the outcome
hash and 7 the mastery actions. The ordinary successful check is the hash's 1.0 key. Produce fields are ordinal/entity/count.
For mastery PlayerEffect actions referencing Eff_GrantRecipe, the float parameter is the successor recipe ID.

Ingredient word 1 is the trait, word 3 the required amount, word 7 an explicit allowed-item hash, word 9 the item quantity
and word 10 an item-class hash. This implementation withholds recipes needing unsupported class restrictions or derived
conditions. Native material qualities use stats 800/801 for trait/amount: Iron is entity `0x470010F3`, trait `0x10030000`,
one unit; Silver is `0x470010FE`, trait `0x10030001`. All 16 resource types have usable installed models/icons.

The existing inventory object description already has a quantity flag (`0x800`) and final quantity word; it previously
always carried 1. Material stacks now use that field. A changed stack is destroyed with its current lifetime stamp and
created with a newer one. A consumed stack's replacement gets a fresh identity, including after login. Retail random
stat mutations and the native recipe window remain unimplemented; guaranteed base output, five-success mastery,
material prices and quality bonuses are explicitly Kingsland rules. These are packet-replay findings, awaiting a real
client check. Audit: `WorldProbe GAME craft-audit OUTPUT.json`.

### The native Craft button, from the real game (1.0.6, build 219)

The live log of 5 December 2026 holds the first real-game Craft requests (`0x82060012`). Their first argument is the game's
selection, not the player: an empty identity with nothing selected (01:32, 06:49), the item clicked last otherwise (06:55, the Iron
stack that had just been dragged into the slot). Then come the slot table (graph type 5, one `0xFFFF0008` native: ordinal, item
identity, a closing 0) and the recipe. Until build 218 the server took only the player's identity first, so every native craft was
refused as `Craft_InvalidIngredients` ("One or more of your ingredients is invalid"). The ingredient-slot request `0x82060006`
(item, ordinal, recipe) was read correctly. The game's window still shows the recipe's own requirement from its data ("Iron rating
15" for Peasant's Sword (Basic)); the server's one-unit rule (1.0.5) is not known to the game. `CraftingReplay --salvage-craft`
replays these requests.

The same session shows the game sending a backlog of double-clicks after a stall: 57 uses of one sword in three bursts over 1.4
seconds (07:11:16). From build 219, from the third identical use in a burst, the item's uses count as one until two quiet seconds pass.

### Late uses of taken corpse items (1.0.7, build 220)

The game crashed at 13:41:06 on 5 December (Windows Error Reporting: `ac2client.exe+0x3F72D`, the script engine calling a method
of an object it has freed) after a fight with six Cutter Beetles and four items taken from their corpses (the save shows them; the
server log has nothing after the takes, so the game itself fell over). The same address as the Reedshark Runt triple-click of
4 December. A use is finished by name (`ItemUsed`, 0x82160021, naming the item); answering a use of a corpse item the game has
already freed is that crash. 1.0.4 kept a taken corpse item 3 s; the game queues double-clicks while it is busy and sends them
on late (13 s at 07:11 that day), so 3 s was not enough. Since build 220 a taken corpse item stays 30 s and while it is the
game's selection or examined object; its corpse does not respawn before, an emptied death corpse leaves after it, and a use of
one that the game was told is gone is refused in chat without `ItemUsed`. Unconfirmed in the real game.

### The sound pass: what the 2002 effect tables offer a server (1.0.8, build 221)

Every player body names effect table `0x1E000057` (205 keys). A server plays one of its effects with `Physics__DoFX` (0x100A0) on the
body. What it holds for the moments a server decides, read from the installed portal.dat (212 effect tables in all):

- **Combat**: `Hit_A_sound`/`Hit_B_sound`, `HitCrit_*`, `HitArrow*` (0x810002C8-0x810002D6), with nine to eleven sounds each. The
  attack hooks of each blow's story already play them; you heard them on 4 December. Nothing to add.
- **Crafting**: `craft_fail` 0x4100051C, `craft_success_low/mid/high` 0x4100051D-0x4100051F and `craftlevelup` 0x41000499. They are
  light effects only, with no sound list. `craft_activate` 0x4100051B is left out because a craft is instant here. Played since build 221.
- **Portals**: `Portal_Use` 0x410004FA (a swirl with sound 0x2A00069A). Since build 221 it plays for those who see a traveller go;
  the traveller is not sent it, because the game answers the portal's use itself.
- **Equip and unequip**: `equip` 0x810002DD and `unequip` 0x81000313 are in table `0x1E000027` (sounds 0x2A000597/8). The game plays
  the equip sound itself on `EquipItem_Done`.
- **Loot and doors**: no table has a pick-up, coin, chest-opening or door sound (`BlockDoorSound` and the `Craft_*` gathering
  effects of AC2RE's list are not in the 2002 data). The game's own windows make their interface sounds.

## Verified layouts

| What | 2002 layout | How it was verified |
| --- | --- | --- |
| **Equip / unequip request** `0x820E004F` / `0x820E0015` | Two-object graph, 172 bytes: `InvEquipDesc` of **18** words (package 0x1F6) and `EquipItemProfile` of **6** (0x1F5). Words: 3-4 item id, 5 pack position (unequip), 6 slot, 7-8 and 9-10 owner, 11 state, 12 error, 13 slots taken, 14 slot, 15-16 blocking item, 17 pack position (equip). AC2RE's 2017 desc has 19: it has an extra "precluded slots" word at 5 | Recorded from the real game (`Wire.RecordedEquipRequest`, reproduced byte for byte by the tests) |
| **Equip / unequip acknowledgement** `0x820E0051` / `0x820E0056` | Same 18/6 layout. State word 0xCE main hand, 0x8E off hand, 0x9E unworn. The profile is sent as six zeros (which of the later seven words is missing is not known). **Word 17** is the pack position the game's scripts use: an unequip inserts the item there, an equip must name where the game has the item (see below) | Layout of the recorded request; state words from Pyrealium captures; word 17 from the 2002 scripts (0.4.16) |
| **Loot window** `0x820E005D` (OpenContainer_Done) | Four arguments and nothing else: `[1][status]`, the packs list, the items list, `[2][container id]`. Each list is a one-object graph of the native id list 0x3B: `[5][1][1][0x44000100][0][0xFFFF003B][count][count ids][0]`, the closing 0 being the field count every native payload ends with (the backpack list in Initialize is the same). **Until 0.4.16 each list carried one extra 0**, which the game read as the start of the next argument: it could not unpack the reply and never opened the window | The 2002 handler (WM_Inventory 0x5D → CPlayer 0x8C → CInventorySystem fn 0xF) takes (int, ref, ref, long); Pyrealium's retail captures; the replays now read the call strictly and fail on the old layout |
| **Examine request** `0x820A0007` | `[kind][object id lo][object id hi]` (no admin word, no trailing word); clear is `[0]` | Recorded from the real game |
| **Examine profile** `0x820A0009` | `[request (inline)][count][nodes]` and nothing after. **Every node** is `[type][order][appearance]` then its value; a break/tab has no value but still has the appearance word. The appearance word is the node's **colour** (RGBAColor, read at 0x5BC7A0 → 0x45C180: alpha, red, green, blue from the high byte; 0xFFFFFFFF opaque white), not a text-style key. String nodes carry a StringInfo | Read from the client's code: `ExaminationProfile` method at 0x59B6D0, `ExaminationDataNode` at 0x59B720, `ExaminationRequest` at 0x59C840. (The 2017/Pyrealium break node has no appearance word; sending it that way made the game keep "Waiting for response from server") |
| **Gameplay options object** (native 0x9B) in the login data | A 64-bit mask, then parts in bit order: 0x01 value, **0x02 the quickslot array**, **0x04 number of quickslot rows** (default 0), 0x08 damage range (float, default -1), 0x10 UI layout part, **0x20 radar categories**, 0x40 value, 0x80 value | Read from the client's code, `GameplayOptionsProfile` at 0x594CF0 |
| **Quickslot array** | `[count]` then one `ShortcutInfo` per slot, read inline: `0` empty, `0x40000001` + skill id, `0x40000002` + item id (2 words), `0x40000003` + text, `0x40000004` + value | Client code: array at 0x428A40, `ShortcutInfo` at 0x59B450 |
| **SetShortcut** `0x82120018` | A `ShortcutInfo` graph (native 0xAC), a zero field count, then the slot as an integer | Pyrealium, consistent with the client's `ShortcutInfo` reader. **The 2002 game has not yet been recorded sending one** |
| **Use object** `0x82160016` | 160 bytes, a 20-word object (package 0x245) | Recorded from the real game |
| **Death** | Server sends the death notice `0x8207002B` and the interface lock `0x82070033` (1 on death, 0 on resurrection); the client's Resurrect button sends `0x8207000E` with no arguments | Real game: resurrect works since 0.4.4 |
| **Native type ids** | 0x99 ExaminationProfile, 0x9A ExaminationRequest, 0x9B GameplayOptionsProfile, 0xAB SelectionInfo, 0xAC ShortcutInfo (same as later clients) | Client's class-name table (switch at 0x44CFCC) |
| **Interface layout upload** `0x8212000E` | Native object 0x6F (UISaveLocations), uploaded at every login in six growing pieces and when a window opens, closes or moves: `[5][1][stamp][0x44000100][0][0xFFFF006F]`, then `[0x02000000 \| layouts]`, per layout its key and `[0x02000000 \| windows]`, per window its key and five words (four position values, then 1 when open), each table in the order of its 47 buckets (key % 47), then `[0]` | Recorded. Since 0.4.24 kept with the character and returned in the options profile, bit 0x10 (see below) |
| `0x82030005` | Allegiance profile query (one identity word) | AC2RE name; seen at login |
| **Data request** `CLIDAT_REQUEST_DATA_EVENT` 0x10034 | `[type][record id]`: the game asks for a data record its own files lack, and waits for it. Answered since 0.4.11 with `CLIDAT_ERROR_EVENT` 0x10036 `[type][record id][error 1]`, as AC2RE's server does | Confirmed in the real 0.4.11 Lugian session (2026-11-28): LIGHTINFO type 0x40000059, records 0x5177FFFC, 0x566BFFFC and 0x637AFFFC. After the first reply Muga finished drawing at 00:28:59.668; later portal travel and resurrection also completed. Regression request: `3400010059000040FCFF7751` (opcode included) |
| `0x820E0049` | Inventory DirectiveReorganizeContents (moving an item within the pack): 240 bytes, one object of package 0x1F8 with 42 words | AC2RE name; the first 128 bytes recorded (0.4.9 session); the whole request is logged from 0.4.11 |
| `0x820C001B` | Fellowship CreateFellowship, 44 bytes: an integer, then a one-object graph holding native 0x76 (the fellowship's name) | AC2RE name; recorded three times (0.4.9 session) |
| Login ticket | The 2002 game sends 76 bytes of ticket ("crypto data") even when started without `--ticket`. **They are a Windows CryptoAPI SIMPLEBLOB**: `01 02 00 00` (blob type 1, version 2), `01 68 00 00` (CALG_RC4 0x6801), `00 A4 00 00` (CALG_RSA_KEYX 0xA400), then 64 bytes: an RC4 session key sealed with a 512-bit RSA public key built into the game. The 64 bytes differ on every login, with the same `--ticket` too, and the login packet's size does not change with the ticket. Without the original servers' private key the server cannot read a password from it, so since 0.4.22 passwords are checked by the online bridge | Three logins captured from the real game on this PC (2026-11-28, `--ticket alpha12345` twice, `--ticket bravo67890`) |
| Account name in the login | AC2's string cipher: a two-byte length, then the letters with their nibbles swapped and XORed with a fixed key over the string's own bytes (AC2RE `AC2Crypto`); the same in the create request | The replay tests now re-encode a captured login for another account name and check the captured one reads "modactest" |
| **Time sync** (packet header) | A double: the server time. The game draws day and night from it with its GameTime record (portal.dat 0x35000000: a day is 7,347 s). Since 0.4.22 it is the real clock's point in the game day plus the server's uptime, so the hour carries on across restarts and stays small (the game keeps some times in single precision) | Replay check in the `movement` phase |
| **Chat panes** (GameplayOptionsProfile) | The 6330 decoder at 0x594E3E reads a FILTER_HASH into the profile (+0x5C); an empty map left all four panes with no text categories. Since 0.4.22 the options object ends with `[4]` and, for panes 0 to 3, `[pane][0xFFFFFFFF]` | Codex, from the 6330 client code; `chat-npcs` replay |

## The 2002 script library: every package's layout, from the game's own data

The game's scripts live in `portal.dat` record **0x56000005** ("WLib": `[0x56000005][0x1A015342][15]`, then sections
`[kind][size][bytes]`). Section **kind 6** starts with two nested lists (each a count of `[n][n words]` entries), then a count
of packages and, per package, two words: **the first is how many words an object of that package has**. Four of these are
confirmed by requests recorded from the real 2002 game, so the table is trustworthy for the rest:

| Package | 2002 words | Later client (reference projects) | How known |
| --- | --- | --- | --- |
| 0x1F6 InvEquipDesc | **18** | 19 | recorded request, and the library |
| 0x1F5 EquipItemProfile | **6** | 7 | recorded request, and the library |
| 0x1F8 InvMoveDesc (pack moves, drops) | **42** | 51 | recorded request, and the library |
| 0x245 use-object | **20** | 20 | recorded request, and the library |
| 0x1F0 Fellowship | **6** | 8 | the library |
| 0x1EE Fellow | **5** | 5 | the library |
| 0x1EF (fellowship) | **4** | 7 | the library |
| 0x1B5 AllegianceProfile | **5** | 13 | the library |
| 0x1D2 / 0x1D9 (crafting) | **2 / 9** | 7 / 12 | the library |

So the reference projects' fellowship, allegiance and crafting objects cannot be copied: their field lists are for longer
objects. The library gives the counts, not what each word means; a recorded request (or the scripts' own code) still has to
tell that. **Every script object the server sends is checked against this table by the replays** (`ScriptLibrary.Audit` in
the equipment, travel and skills scenarios; all nine packages the server builds match).

## Outdoor positions and cells

A landblock (the top 16 bits of a cell id, `0xXXYY`) is **160 m** square and split into **8 × 8 outdoor cells of 20 m**.
An outdoor position's x and y are metres from the landblock's corner, and the cell number is
`floor(x/20)·8 + floor(y/20) + 1` (1–64). Checked against all 16 outdoor positions in a real session's log and 11,272 of
the 11,275 outdoor placements in the world data. The real game reports a player in the cell that contains it, so walking
20 m usually changes the cell, and 160 m the landblock. Cells above 64 are indoor rooms; their positions are only
comparable within the same room. (Until 0.4.14 creatures could only move within one cell, so in the real game a creature
would notice a player in the next cell, give up at once, and notice again every second; the replays had always reported
the creature's own cell and so never saw it. `server\OutdoorGrid.cs`; the replay client now reports real cells.)

## Health and vigor maxima, and vitae

The int stats the server sends (`Qualities__UpdateInt_Private` 0x10069, and in the login description): **0x100/0x101
Health_RawLevel / Vigor_RawLevel** (the level's maximum), **0x102/0x103** the current values, **0x107/0x108
Health_CachedMax / Vigor_CachedMax** (the maximum after modifiers). Names from AC2RE's IntStat; the numbers work in the real
2002 game (the health bar). Since 0.4.15 vitae lowers only the cached maxima, so the level's own maximum stays visible.
AC2RE also lists a float stat **CurrentVitae (286)** and a 64-bit **XPToRaiseVitae (316)**, which the game's own vitae text
("Your Vitae is at …", "In order to regain … you must earn … XP") presumably reads; they are **not sent**, because whether
CurrentVitae is 0.95 or 95 for 95% is unknown and a wrong scale would show a wrong number. Vitae is announced in chat instead.

## The level the game shows, the HUD layout, and what a player sees (0.4.24)

- **Level is the object's own stat 0x12E (302).** Creature records carry it (the Tanglefoot Vermin's 0x81000F81 holds
  0x12E = 6), the player record 0x8100110F does not. The private copy (the login description's int table and 0x10069) did not
  reach the target panel or the experience bar: a level 5 Hero showed 1, and the bar, measured against level 1's 0-40 span,
  stood at 100%. Sent as the object's **visual** stat (`Qualities__UpdateInt_Visual` 0x1006A: id, instance, the object's next
  visual stamp, key, value) at entry, when the scene is drawn, on a level-up and to everyone who sees the player. No 2002 script
  pushes 302, 300 or 301 as a constant: the game reads these natively. (AC2RE marks IntStat 300/301 "OBSOLETE_" because the
  experience moved to 64-bit stats; 0x100D4 with 64-bit 300/301 is what the bar's experience comes from, and it works.)
- **The HUD layout lives in the options profile, bit 0x10.** The 2002 reader (ac2client.exe 0x594CF0) reads the 64-bit mask,
  then each part in bit order: 0x01 aliases, 0x02 quickslots (+0x20), 0x04 rows (+0x30), 0x08 damage range (+0x34),
  **0x10 UISaveLocations (+0x38)**, 0x20 radar (+0x58), 0x40 chat filters (+0x5C), 0x80 flags (+0x78); no version word. The
  server returns the layout the game uploaded (above) there, so windows come back where the player left them.
- **What a player sees:** a building's rooms are indoor cells of their town's landblock and share its frame (x, y from the
  landblock's corner), unlike a dungeon's rooms in their own landblock. Until 0.4.24 the server treated every indoor cell as
  infinitely far from the outdoors, so stepping into a building at Arwic took away 122 of 252 nearby objects.

## Social objects (allegiance, fellowship) in 2002

`artifacts/social-layouts-2002.log` dumps, for each social package, the script library's functions as raw bytecode words
(from the library's opcode stream and its per-package function table; AC2RE's `WLib` reader with the Opcode and VTable
sections). From it:

- **AllegianceProfile (0x1B5, 5 words):** its constructor (function 0x10) stores a null reference in fields 0–3 and the
  integer 0 in field 4. The server's "no allegiance" answer (`0x8203002E`) is exactly that object; the social replay compares
  the constructor's bytecode in the installed library word for word before trusting it.
- **Fellowship (0x1F0, 6 words):** flags (bit 0 = social), chat-room id, reference to the member table (native 0x40),
  the leader's id (two words), reference to the name (native 0x76, a WPString). **Fellow (0x1EE, 5):** join time (a double,
  two words), level, reference to its vitals, reference to its name (native 0x6A StringInfo). **FellowVitals (0x1EF, 4):**
  health, maximum health, vigor, maximum vigor (the later client's seven words add cell and PvP fields). These meanings come
  from the packages' accessor functions, so they are less certain than the allegiance constructor default.
- **CreateFellowship `0x820C001B`:** `[integer: social flag 0/1]` then a one-object graph holding the name as native 0x76:
  a 16-bit length and the UTF-16 text, **encrypted** with the game's string cipher (AC2RE `AC2Crypto`); Tumy's recorded
  request decrypts to "123". **Leave `0x820C001C` / disband `0x820C0003`:** no arguments; answered with `0x820C0028`, also
  without arguments.

## Equip, unequip and use answers, from the 2002 scripts (0.4.16)

Disassembled from the installed script library with the scratch `script-probe` (AC2RE's `WLib` reader and its opcode
table). Function ids are `(package << 16) | function`; `CInventorySystem` is 0x1AB4, `InventorySystem` 0x1FC,
`CUsageSystem` 0x1AB7.

- **EquipItem_Done** (`0x820E0051` → CPlayer 0xC8 → CInventorySystem fn 0xC) reads the item (words 3-4), the actual slot
  (14), the error (12), the container (9-10), the pack position (17) and the slots taken (13). On error 0 it **moves the item
  itself**: adds it to the worn list (`Inventory` fn 0x8 → InventorySystem fn 0xA, which keys it by id *and by hand*, and
  does not record it, "item already in by-loc table!", when the hand is still held), takes it out of the pack list
  (InventorySystem fn 0x26 `RemoveFromContents`, which stores the index it found) and **refuses the equip with error 1050
  ("Client and server contents lists out of synch") when that index is not word 17**. Then it updates the paperdoll and the
  pack window (`CM_Inventory` fn 0x1 / 0x2) and plays the equip sound.
- **UnEquipItem_Done** (`0x820E0056` → CPlayer 0x7B → CInventorySystem fn 0x14) takes the item off the worn list by hand
  (word 6) and inserts it into the pack list at word 17 (`InvMoveDesc` fn 0x5 copies word 17 into the move's slot,
  InventorySystem fn 0x1F `AddToContents` inserts there, or appends past the end).
- So the right answer is **no destroy or re-create at all**, the weapon leaving the hand first, its unequip naming where it
  goes, then the equip naming where the incoming item is *by then* (one further on when the other weapon was put in front
  of it). This is equip style **D**, the default since 0.4.16. Styles A/B (destroy, re-create, acknowledge) made the game
  load both items again, which is what "items don't refresh fast enough" was; they also always sent word 17 = 0 for the
  equip, which the game's check refuses unless the item is first in the pack.
- **Use** (`0x82160016`, a double-click): the game marks the used item busy, an **hourglass** over its icon
  (CUsageSystem fn 0x4, state 0x40000005), and only the usage reply **`0x82160021`** clears it (CPlayer fn 0x7D →
  CUsageSystem fn 0xA, for the item in UsageDesc words 2-3 and the target in 9-10; word 11 is the error, word 17 & 0x80
  means "no message", word 0 is the message). The server never sent it for pack items until 0.4.16; style D sends it after
  every pack-item use, with the game's own descriptor and flags 0x13C | 0x80.
- UI states the scripts pass to the pack window and paperdoll: 0x40000002 added, 0x40000003 removed, 0x40000004 normal,
  0x40000005 busy.

## Corpse pickup and move completion (0.4.17)

The 0.4.16 session confirms equipment works and the corpse window opens, but pickup does nothing. Hero's requests at
03:25:34.841, 03:25:54.296 and 03:26:11.554 are `0x820E0036`, **240 bytes**: a one-object graph, package 0x1F8,
**42 words**. The previous reader looked for the source at the later client's offset and required 51 words (284 bytes),
so it logged the request as an unhandled drop. `Wire.RecordedCorpseTake` retains the first request verbatim.

The installed script library's InvMoveDesc dump function (0x2E) names its fields. Its accessors, constructor and
`CInventorySystem::MoveItem_Done` were decoded with `tools/ScriptProbe`; evidence is in `artifacts/move-handler-2002.log`,
`artifacts/move-accessors-2002.log` and `artifacts/move-dispatch-2002.log`.

| Word(s) | 2002 meaning |
| --- | --- |
| 1 / 32 | Actual source ordinal / requested source ordinal |
| 2–3 / 7–8 | Target id / actual target container (the player) |
| 9 / 19 | Requested pack slot / actual pack slot |
| 10 | Move type (0x24 in the recorded corpse-to-pack request) |
| 12 | Target weenie type (0x1F in that request) |
| 13–14 / 29–30 | Source id / actual source container (the corpse) |
| 17 / 31 | Split item's entity id / item visual description id |
| 18 | All item units taken |
| 20 / 21 | Quantity left to contain / quantity |
| 23–24 | Split item id (the destination item) |
| 33 | Error/status (0 succeeds) |
| 35–36 | Original item id |
| 38 / 39 / 41 | Do-contain flag / split quantity / merge slot |

`WM_Inventory` 0x5E dispatches to CPlayer fn 0xE5, then CInventorySystem fn 2. On success it removes the original item
from the source contents when word 18 is set, and adds the nonzero splitItemID at word 19 when it is not already in the
destination. So the server creates the new saved backpack object first, sends the **42-word MoveItem_Done**, and only then
destroys the original corpse object and refreshes/closes the corpse window. No full inventory reinitialisation is needed.
The completion must also be sent with an error when a readable request is refused, to finish the client's pending action.

The real client also sends `0x82160016` when a corpse item is double-clicked. Those items are not world actors; the server
now resolves them in the corpse's contents, runs the same ownership/distance/capacity checks and transfer, and sends
UseDone after MoveItem_Done but before destroying the original object. Expired items still receive UseDone.

The tests check the acknowledgement against a model of these client lists and against the saved pack. Real-game pickup
is confirmed on 0.4.17 (Hero collected Initiate Moccasins at 03:46:08). Take-all and transmute retain reference layouts pending real 2002 captures; they do not prove that
the native buttons work.

## Other objects' positions need newer stamps (0.4.54)

- A position update for another object (0x10086: sender, time, cell, x/y/z, heading and motion word, flags, then the position,
  forced-position and teleport stamps, padded to 56 bytes) is applied only when its position stamp is newer than the last one
  the game has for that object (AC2RE's server: `posStamp = ++physics.timestamps[POSITION]` on every broadcast). The server
  sent every creature and NPC move with stamp 0 (and 8 extra bytes) from 0.4.14 to 0.4.53, so the game never moved them: seen
  in the real game on build 80, where weapons in the hand worked but creatures did not visibly approach or chase.
- Running motion: AC2RE's server walks creatures with `MoveTo` (0x10083, MovementParameters: flags MOVE/AWAY/OBJECT, desired
  velocity, distances, target), which lets the game play the run itself. Its 2002 layout is not checked yet, so 0.4.54 sends
  positions only (creatures glide).
- The 2002 game's map is not in its script library (no map package; `RadarControl` 0xA9 is the radar) and no request from a map
  click has ever reached the server.

## The map's coordinates (0.4.55)

- The map writes a place as "30.5N, 5.6W". In world terms: **east = (landblock x · 160 + x) / 204 − 100** and **north =
  (landblock y · 160 + y) / 204 − 100** (landblock x and y are the cell id's top two bytes; x and y metres from its corner).
  One map unit is 204 m; the world's 256 × 160 m runs from 100.0S/W to 100.7N/E.
- Fitted to the 21 quest-givers whose map coordinates and world cells are both recorded (Pyrealium's placement hints): every
  one is reproduced to the tenth. It also gives the map note "Ruins of Old Cragstone (Point of Interest)" (portal.dat
  0x5900F000-range map notes; its x, y 963, 1331 are 20 m cells: 19,260 m, 26,620 m) exactly as the map shows it: 30.5N, 5.6W.
- `@tp 30.5N 5.6W` (the host's teleport) uses it, landing on the landscape there (`SurfacePlacement.LandscapeNear`).

## The loot window, empty lists and the 0x3F72D/0x3F74B crashes (0.4.53)

- `WM_Inventory` 0x5D → `CPlayer` fn 0x8C → `CInventorySystem` fn 0xF (0x9AB4000F, 243 words at 0x564430; `tools/ScriptProbe`).
  It finds the container object (`Interface` fn 0xA); with status 0 it calls `CContainer` fn 8 (`CContainer::Open_Done`: stores
  both lists, then fn 5 `ContentsBookkeeping`) and the native `CM_Inventory` fns 3 and 2, **whatever the lists hold**. A non-zero
  status picks one of ten error strings instead. So an empty item list opens the window; the server now sends one for every
  corpse in reach (nothing dropped, all taken, someone else's loot, a death that drops nothing).
- The two script-VM crashes on 2026-11-29 (`+0x3F74B` at 02:30:03, `+0x3F72D` at 18:24:15) each followed a corpse window the
  server had opened (02:29:22 an open request, then a recall at 02:29:32; a death at 18:23:34, then Resurrect at 18:23:57):
  the corpse then left the game's view while its window was still open, because the server closed, on a journey, only windows
  of corpses that held the player's loot. `Connection.OpenLoot` now follows the last window opened (`0x820E005D`, cleared by
  `0x820E0060`), and a destroy (`0x100C2`) of that container is always preceded by the close. Unconfirmed in the real game.

## Clothing and armour (0.4.18)

- **Slots** are the InvLoc bits (enum record 0x23000074): 0x1 head, 0x2 chest, 0x4 back, 0x8 legs, 0x10 feet, 0x20 hands,
  0x40 main hand, 0x80 off hand, 0x100 / 0x200 rings, 0x400 neck. An item's own qualities say where it may go (int stat
  275, ValidInventoryLocations), where it prefers (282) and what it keeps free (283, PrecludedInventoryLocations: robes the
  legs, the toga 0x38).
- **Who can wear it** is in the item's weenie state, record **0x71 + the entity's low 24 bits**: the Clothing package's
  worn-appearance table, an AAHash (native type 1) from PhysiqueSpeciesSexId (sex 0x1000/0x2000 | species 1 Human, 2 Lugian,
  4 Tumerok) to an appearance record (0x20xxxxxx). The 2002 data has 108 items worn outside the hands; 82 have a table, each
  for one species (`MoccasinsTumerokInitiate` → Tumerok only, `BootsHumanLeather` → Human only); rings and talismans have
  none. The record holds an AppliedAppearanceKey (native type 0x10, 8 bytes) that AC2RE's heap reader rejects, so the
  server reads these records with its own strict reader (`server\Apparel.cs`).
- **The starter clothes are these items' worn records**: ShirtHumanStarter 0x20000016, PantsHumanStarter 0x20000014,
  BootsHumanStarter 0x20000019 (and the Lugian and Tumerok starters) are exactly the records `Appearance.cs` shows as worn.
- **The 2002 game does not dress the body by itself**: EquipItem_Done builds the worn entry with no visual (its InventProfile's
  visual argument is null; `Item` fn 0x2D only reads stat 4000, the implement type). So the server shows worn clothing as
  appearance records on the body (worn key 0x10 = 1; the starter record of a covered slot 0) and sends the body again,
  `Physics__UpdateVisualDesc` **0x1009F** `[object][lifetime stamp][visual stamp][VisualDesc]`, to the owner and everyone
  who sees them. Worn clothing gets no hand-parenting physics (a held item's 0xA2 block would draw it in the hand its
  location word names) and is not sent to other players as an object of its own.

## Townsfolk in the 2002 data (0.4.18)

The 2002 release has **1,719 entities with qualities, 132 of them NPC-type, with 37 distinct names and no store**: teaching
stones (77 entities), kingdom stones, statues of remembrance, obelisks, altars, shrines, idols, spirits, Lodrog the
Forsaken, Frostbound One, Mimbu Flocktender and two developer entries ("My First NPC", "My First Vendor"). The later
client's vendors, trainers and citizens (Orven, Adaro, the weapon vendors…) have later definitions and models unavailable
in the 2002 files; compatible reconstructions are described below. Those 2002 NPCs the captures saw were placed in 0.4.18 (267, from `capturedObjects`, the capture packs
`tools/prepare_content.py` used to leave out), each where it was captured; the later client often drew them with models
the 2002 data lacks, so they are drawn with their own installed look (stat 1, PhysObj). Their own text (string stat 258,
Description) is what they say: a teaching stone's lesson ("The Ancestor head near this stone will give you a quest…"), a
kingdom stone's purpose ("This stone dispenses lore about the Dominion…"). Some stones only have the developers' placeholder
"DUMMY TEXT. THIS WILL BE REPLACED WHEN NEWB FLOW IS FINALIZED.", which is not repeated.

## Dungeons (0.4.18)

- A dungeon is the indoor cells (0x100 and up) of one landblock, and **their positions share the landblock's frame**: the
  359 indoor placements lie a median 21 m from their own room's origin and 120 m from the frame's, at coordinates such as
  (−235.5) next to an origin of (−236.8). So rooms of one dungeon can be measured against each other.
- The 2002 room record (cell_1.dat, the room's own id) is `[id][origin x y z][rotation w x y z][flags][environment][n
  doorways: [polygon][other room | other doorway << 16]][n visible rooms: u16 each, aligned][n shared rooms: u16 each,
  aligned]`, then its static objects (flag 2) and properties (flag 4). AC2RE's CEnvCell reader does not fit it.
- **No portal from the surface leads underground**: of 146 usable routes, the 3 into indoor cells start inside other
  dungeons. As in the real game, dungeons are walked into (cave mouths, building doors); the game then reports the indoor
  cell itself. 51 landblocks have something placed underground (270 creatures, 15 NPCs).
- Since 0.4.18 the server shows a dungeon's objects to a player anywhere in it, a creature notices a player in another room
  only if its room's visible-rooms list names that room, a chase crosses rooms it can see (the server has no walls, so the
  creature keeps its room until it ends within 4.5 m of the player and then takes the player's), and the leash and the walk
  home work across rooms. In the 2002 data every room within a creature's perception is visible from its own, so the sight
  rule does not change anything yet.

## Using skills: only from the quickslot bar (0.4.18)

The only sender of the use-skill request `0x8204000B` is `WM_Combat` fn 0x17, called only by `CCombatSystem` fn 0x7, which is
called only by `CPlayer` fn 0x115 (use the shortcut in a quickslot: a skill shortcut goes to the combat system, an item
shortcut to `CUsageSystem` fn 0x9) and the admin package. The skills package `WM_Skill` (0x214) sends just four requests:
train `0x82140002`, raise `0x8214000C`, untrain `0x82140007` and cancel untraining `0x82140001`. So the 2002 game has no way
to use a skill from the skills window: **Lifestone Recall is used from the quickslot bar** (drag it there from the skills
window), which the travel replay has always exercised, and which the real sessions never tried; the binding message now
says so.

## Skill effects, from the skills' own records (0.4.23)

A 52-word active skill root names its effects in lists: word 45 the effects on the target, 31 on the user (27 the ones that
bar it, 24 those it needs). A list member is a native RList (0x65) whose raw words are `[count][member ids]`; each member is a
reference to an effect record, whose first member's words are the Effect:

- word 3: `0x10 | vital` for an instant change (38 words), `0x80 | vital` for a change over time (44 words); vital 1 health,
  2 vigor; word 10 & 0x02000000: harmful; word 32: the class (0x37 stun, 0x30 fire, 0x2F bleed, 7 healing);
- **word 28, the seconds between ticks, is a whole number** (`00000003` for Flame Bolt's burn), while word 30, the duration,
  is a float (30.0): reading word 28 as a float gives a denormal near zero;
- the magnitude is two (value, level) points: instant (word 36 at the level in 33) and (37 at 34), over time (40 at 34) and
  (41 at 36); in the data the levels are 50 and 1 (Ease Suffering: 250 and 25; Flame Bolt's burn: −4 and −1).

The script functions that applied them are DEAD_CODE in the client's library, so the server reads the value at the skill's
rank on the straight line between the two points. 114 effect records are of these kinds (44 instant, 61 over time, 9 stuns),
used by 131 skills. **Ease Suffering is skill 0x55 in 2002**; 0x37, which an earlier authored hook used, is Oubliette.

## Items: who can use them, and armour (0.4.23)

A weapon's description (string stat 258) says who can use it: "Missile weapon usable by Lugians. May be used by itself or with
another hammer." (the Chuck), "Magic weapon usable by Humans and Lugians." (the Scepter, the Apprentice Staff), "Melee weapon
usable by any race." 39 item definitions name species this way. No item carries an armour value, so armour is Kingsland's
rule (`content/combat.json`). The 2002 loot includes shields (Buckler, Targe, Kite, Grand, Stone, Steel, Fortress Shield…).

## Several fellows, kingdom stones (0.4.23)

The fellowship graph for n members: the Fellowship (6 words), its LRHash (`[entries][capacity]`, then per member the identity
in two words and its Fellow's reference), then per member its Fellow (5 words), FellowVitals (4 words) and name (native 0x6A),
then the fellowship's name (native 0x76): 3 + 3n objects, exactly the replayed one-member layout when n = 1. The script-library
audit accepts the 9-object graph of two members. The 13 kingdom stones (Order of Dereth 1, Shadow 1, Dominion 11) are all
named "Kingdom Stone"; their description says which kingdom ("This stone dispenses lore about the Dominion…").

## The 0.4.20 crash: NPC classes the game cannot run (fixed in 0.4.21)

Your first 0.4.20 session (Hero, 07:21:52) crashed 14 s after the scene was drawn beside Arwic: Windows logged an access
violation in `ac2client.exe` at offset 0x3F72D. That code (0x43F6F0) is the script interpreter's function lookup: it splits a
function id into package and function number and indexes the package's function table, and the two callers at 0x63300A and
0x634FA7 are the interpreter's own call instructions; for an id without the top bit, the package is the object's own class.
So a script called a method that the object's class does not have. Every function id the server itself sends exists in the
2002 library (checked one by one), so the object was the problem.

Every NPC definition's entity record (`[flags][id if 1][kind if 2][runtime id ×2 if 4][class if 8]`) names its script class.
In the 2002 data, 124 of the 132 NPC definitions have a finished immobile NPC class (their constructor calls
`NPCImmobileTemplate`); four use the moving template `NPCTemplate` (Tame Darkenfowl, Mimbu Flocktender, and the developers'
"My First NPC" = `TownCrier` and "My First Vendor" = `VendorSimple`); three "Amethyst Obelisk" definitions have classes that
are not NPC classes (`ThornlingWorrier`, `ThornlingCrippler`, `TyrantCloud`); one is the unnamed abstract
`TeachingStoneTemplate`. 0.4.19 placed all 132 (the odd ones in the gathering areas beside the towns) and drew all 259
reconstructed NPCs as "My First NPC". Your earlier sessions only ever had immobile landmark NPCs in view, and never crashed.

Since 0.4.21 the server reads each definition's class from the script library (`server\NpcClasses.cs`) and places only
finished immobile NPC classes; the eight others are withheld everywhere (also where the captures had one), and
reconstructions use a Teaching Stone (0x4700083B, `TeachingStoneTraining`) with their dressed bodies. Moving NPC classes come
back once one has been seen working in the game.

## NPC speech and dungeon portals (0.4.20)

No new message is needed for either. NPC speech is a chat line of type 0x10, the type player speech uses, in the same form
("Sabine the Trader says, \"…\""), sent to the one player concerned. Dungeon portals are ordinary objects of the 2002 portal
type (0x70081) drawn with the 2002 portal model most of the world's portals use (visual 0x1F000D09, entity 0x47001454); using
one is the same use request and the same server-made move as any portal, into an indoor cell. The 2002 data puts its own exit
portals where people came into some dungeons ("Exit from Fiery Crypt"); those spots are where travellers arrive.

## World events (0.4.18)

Raiders and roaming bosses need no message the game does not already get for its own creatures: a CreateObject (entity,
selectable flags, name and scale, the scale being the last field), creature positions (`0x10086`), DestroyObject when an event
ends or 30 s after one dies, and chat lines of type 8 for the announcements. A raider keeps its kind's own name (the data's
string reference); a boss gets a literal name ("Dread Tanglefoot Vermin"), written as a StringInfo with its literal flag. Like
every string the game reads, the literal's UTF-16 bytes are encrypted on the wire (`AC2Crypto`), so a byte search for the name
finds nothing: read it back with `StringInfo`. Event creatures have ids `0x8140EE…`, a namespace the world content never
uses, and the scene lists them before its other objects, so a crowded town cannot leave them out of its 256.

## How to read the client when a reference project is not enough

`python -P` with the installed `pefile` and `capstone` (the `-P` flag keeps the current folder out of the import path) can
disassemble `ac2client.exe` directly. The useful entry points:

1. **Native class table.** `0x44CFCC` is a switch over native type ids that pushes each class's name; `0x44D480` is the factory
   that builds the object for a type id (jump table 0x44D7A0, byte map 0x44D80C), and each constructor stores the class's
   vtable in its first instruction block.
2. **Vtable slot 5 (`+0x14`)** of a class is its stream method: one function used to read and to write, taking the stream
   mode (0 size, 1 write, 2 read) and calling small helpers: `0x498D00` a 32-bit word, `0x4C8180` a 64-bit word,
   `0x430D30` an instance id, `0x60FB70` a nested object read in place (no header word).
3. In a stream method, `lea eax,[reg-0x40000001]` + `cmp` + `jmp [table]` is the switch on a request/node/shortcut type; each
   case shows which helper reads the type's value.

Use this to settle any layout before building on it, then record the real request in the tests (see
`Wire.RecordedEquipRequest` and `Wire.RecordedExamineOfItem`).

## Complete NPC coverage and compatible reconstructions (0.4.19)

`tools/prepare_content.py` now exports `npcCatalog` and `npcPlacements` in `world.json`, using the archived NPC dialogue
catalog, vendor definitions, explicit NPC placement hints and unresolved archived names. Runtime loading also enumerates
every installed NPC-type quality record. The union is **362 definitions**, represented by **643 NPC placements**.

`NpcPopulation.Add` preserves native definitions and usable reference positions. An explicitly named row must agree with
the catalog name; an unnamed row for a missing definition must also match its catalog visual. This withholds 562 conflicting
rows where later data reuses an entity number. Repeated snapshots are merged by original NPC identity and position.
All 362 definitions remain represented, even when a row is withheld.

For the **259 compatible reconstructions**, the original definition stays in `WorldActor.NpcSourceEntity` on the server.
The client is sent the installed NPC-type entity **0x470012FF** (My First NPC), a supported visual, and the correct literal
name as an encrypted `StringInfo`. No absent entity is sent to the client. Missing humanoid visuals use the same dressed
`Appearance.VisualDesc` path that works for players; the body's presence changes the offsets of the following physics and
description fields, so all 643 messages are decoded to their ends by `tests/NpcTests`. Species, sex and clothing chosen for
these missing looks are authored approximations. An original native definition keeps its own wire identity and appearance.

For **154 definitions** without usable positions, stable ids in namespace `0x8140ED...` place them in authored gathering
areas beside Arwic and the Lugian halls. `TerrainGround` reads LandscapeDefs **0x36000000** and each **0xXXXXFFFF** block:
the 2002 files match the checked 1076-byte landscape header (256 float heights at offset 52) and 1468-byte block (17x17
height indices and terrain words). Ground is interpolated on the same selected triangle as Pyrealium's `map_travel.rs`,
with cave openings and slopes above 55 degrees refused. New NPCs stand 0.05 m above ground and avoid other actors by 2.5 m.
Source locations and reconstruction status are exported by `WorldProbe ... npc-roster OUTPUT.json`.

`@npcs [name]` provides ordinary players with nearby NPCs or a global name search. Crowded scenes retain event creatures
first, then NPCs, portals and lifestones, ordered by distance. Reconstruction grants no missing quest or shop services:
native service lookup still uses the actual compatible entity, and new actors have no fabricated stock or rewards.

## What the installed data can and cannot supply

Of the 12,048 placements packaged in `server\content\world.json` (from a later client's database), **6,688 exist in the 2002
data and are loaded**. The other 5,241 name **880 creature/NPC types that are not in the 2002 `portal.dat`** (they were added in
later versions), 41 lack an appearance, and 78 lack a map cell. `cell_2.dat` adds none. These are limits on direct restoration
with the original definitions. Since 0.4.19 all known NPCs are also represented using compatible reconstructions as described
above; their unavailable original assets and native services are not thereby recovered. Quests, shops and crafting still
need compatible service data or content written for Kingsland.

**The 2002 game's own text** (15,125 strings in `local_English.dat`, decoded with AC2RE's `StringTable`, 3,717 of 3,763
files) mentions fellowships, allegiance (monarch, patron, vassal), the three kingdoms (Order of Dereth, Shadow, Dominion),
vaults and glyphs, about 978 recipe and 420 crafting strings, vitae, trading, emotes and instruments, summoning, treasure,
the three continents and all 18 professions. So these systems existed in this client and can be built for it; crafting
recipes may be recoverable from the data. It has no lodestones, spellbinding, hero system or player-killer rules: those are
later additions this client cannot show. (A plain byte search of the .dat files finds none of these words, not even "Arwic":
the text has to be decoded.)

## Grade 2 protocol continuation (0.4.35, build 55)

The 0.4.34 log at 23:07:32–34 contains six actual Raise requests, `0x8214000C`, argument
`010000000A000000` (integer skill 10). The earlier statement that the window never sent Raise applies to the earlier
sessions. The saved character already held the raised rank. `0x82140011` (read here as `WM_Skill::UpdateInfo`; it is UpdateRepository, see *Skills window messages* below) calls `CAgent::2`, which
updates the native character/examination UI; this update is now sent alongside the full repository, including last-used
time and flag 0x20 for recharging skills. Inventory initialization also gets this metadata refreshed.

The actual 6330 quest layout was read from `ac2client.exe`: native 0xA0 factory constructor `0x59DEF0`, vtable `0x95E088`,
stream method `0x59E000`. Its wire order is quest ID, name StringInfo, icon DID, status, phase, journal StringInfo,
two doubles (bestowal/done), expiry word, remaining-time double, retry-time double. It has **two StringInfos** and none of
the later description/challenge-level/maxed/FX fields. Native 0xA1 is the list of those entries. `0x82130024` takes error
integer, native 0xA0 graph, update-type integer; its handler reaches `CQuestSystem::5` and the native quest UI. The client's
quest-update script also requests its own quest effects. Real-client rendering and sound remain to be confirmed.

`Grade2Replay` reads this exact wire sequence back independently, checks the final argument boundary and saved journal,
and exercises acceptance/removal. The existing quest scenario covers collection, bosses, kingdom gates, multiple quests,
abandonment, and a retail hunt. See `DEVELOPMENT-CHECKLIST.md` for the distinction between packet checks and game checks.

Transport continuation: cumulative ACKs now stop at a receive gap; NACKs request the missing sequence, and outgoing packets
are resent on a timer with their original sequence/ISAAC value. The two replay clients now acknowledge and deduplicate
traffic too. This is necessary once retransmission exists: treating every retry as a new character-list reply caused the
older protocol replay to consume stale replies. The loopback bridge and Player checks pass after the replay correction.

## Native UI contract corrections (0.4.36, build 56)

The follow-up real-game report showed that the previous tests accepted two incorrect field values.
SkillInfo package 0x231 field 2 is **allocated experience**, not rank. Its getter (function 0x1D) is used by
SkillSystem package 0x234's diagnostic text followed by the literal ` xp `. The installed advancement table calculates
the displayed rank and the next Raise price. Both the full repository and the incremental info (0x8214000D since build 216) now send saved
SkillExperience. Older rank-only saves receive their table-derived investment before the login profile is serialized.
The replay decoder now calculates rank from XP and also asserts the raw investment independently of rank.

Native gmQuestInfo at **0x59DE50** compares status by equality with 0x10000000, 0x20000000 and 0x30000000.
The previous 0x10000001 could trigger acceptance effects while failing the journal's Underway filter.
The active status is now exactly 0x10000000; phase is its separate word. Output masks legacy saved status low bits,
including initial profiles. A regression constructs a legacy 0x10000001 entry and checks status and phase separately.
These native contracts are confirmed from the installed client; on-screen behavior still requires an actual session.

The native English graphics table **0x250007C6** names Texture Detail at string **0xFD1738CF**, with its tooltip at
**0xA08A4689**. The generated client changes these to Remastery and the Grade 1 tooltip. The control remains the native
texture-detail selector: new highest colour surface levels are 2x the first available originals, and lower levels retain
their exact original bytes. Some retail chains reserve their first slot for an absent highres.dat; the builder fills
that slot. Other chains receive an extra first level. This changes no executable, native control code or model geometry.

## Skills window messages (1.0.5, build 216)

Read from the installed client with `tools/ScriptProbe` (portal.dat 0x56000005), correcting the 0.4.35 reading above. The
6330 WM_Skill handlers each hand their argument to the player's CAgent:

| Message | Argument | CAgent | What the client does |
| --- | --- | --- | --- |
| `0x8214000E` UpdateEverything | SkillRepository | fn 3 | The repository replaces the agent's (Agent fn 0x6C, register 23); CM_Character fn 5 refreshes the character window as a whole. |
| `0x8214000D` UpdateInfo | SkillInfo | fn 7 | SkillRepository fn 9 puts the info into the table (ARHash fn 2, keyed by SkillInfo fn 0xF, register 9 = skill id); CM_Character fn 6(skill) redraws that skill's row in the Skills window; CExaminationSystem fn 6 its examine text. |
| `0x82140011` UpdateRepository | SkillRepository | fn 2 | Only the header (credits, untraining): SkillRepository fn 0x13 gives the new repository the **old** table, then it replaces the agent's; CM_Character fn 5. |
| `0x82140014` RemoveInfo | skill id (integer) | fn 1 | SkillRepository fn 0x14 removes it from the table (ARHash fn 3); CM_Character fn 6(skill) redraws its row. |

Builds 55 to 215 sent each skill's SkillInfo to `0x82140011`. The client took the SkillInfo as its whole repository (with
the old table moved into its register 3) and never redrew the skill's row, so the Skills window kept the old rank after
Raise until it was rebuilt. Build 216 sends `0x8214000D` for every skill change (raise, train, recharge after use) and
`0x82140014` for a skill the character no longer has. AC2RE's later ids agree (`Skill__UpdateInfo = 0x8214000D`,
`Skill__UpdateRepository = 0x82140011`). The window itself still needs your check in the game.
