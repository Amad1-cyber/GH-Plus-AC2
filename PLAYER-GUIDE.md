> **GH+ AC2:** in this open edition the launcher hosts online through a temporary Cloudflare address and shows a join
> link; players paste it into the GH+ AC2 Player. The parts below about www.mod-ac2.net describe Mod-AC2's own world.

# MOD-AC2S player guide

MOD-AC2S runs your own Asheron's Call 2: Fallen Kings world, **Kingsland**, and starts the game for you. It works with the
original **2002 release** of the game (client version 2.0.20.6330). This guide covers the rules for Kingsland 1.0.00, including
the crafting and salvage changes of 1.0.6 build 219 (Kingsland 1.0.00) the loot crash fix of 1.0.7 build 220 and the game priority, crafting effects and portal swirl of 1.0.8 build 222, live and published on 5 December 2026. The [release checklist](1.0.00-CHECKLIST.md) tracks the
candidate and the [world rules](KINGSLAND-RULES.md) document the mechanics. Levels go to 50. A quest, portal, recipe or item
written for a higher level can be used at 50.

## What you need

- Windows 10 or 11.
- **Asheron's Call 2: Fallen Kings, the 2002 release**, installed. The usual folder is
  `C:\Program Files (x86)\Microsoft Games\Asheron's Call 2`.
- The **.NET 10 Desktop Runtime** from Microsoft (Windows asks for it the first time if it is missing).
- About 1.2 GB of free disk space for the Kingsland world copy.

## Installing

1. Unpack the zip into a folder of your own, for example `C:\Games\MOD-AC2S`. Not inside the game's folder, and not inside
   Program Files.
2. Open `MOD-AC2S.exe`.
3. If the window says **Game files missing**, press **Settings**, then **Browse...** next to *Game folder*, and choose the
   folder the game is installed in.
4. Press **Desktop shortcut** under Settings if you want one.

## Playing on your own PC

Press **Play**. MOD-AC2S starts the server, waits for it, then starts the game. The first time it also copies the game's world
data into its own Kingsland copy, which takes a minute or two. If the game shows its Configuration window, press OK.
Connecting takes about 30 seconds.

**Which server you are on.** Kingsland's own edition always connects the game to **www.mod-ac2.net**: the launcher's light
says *Game server: www.mod-ac2.net* (*Game connected to www.mod-ac2.net* while you play), the game window's title ends with
www.mod-ac2.net, and the game's chat says *You are connected to Kingsland at www.mod-ac2.net* when you enter the world.

**Accounts you have used (0.4.67).** Press **Accounts…** beside the account name to see every account used on this PC, when
each was last used, and whether its password is saved. Pick one and press **Use** (or **Play**); add an account with or without
saving its password, forget a saved password, or remove an account from the list. With **Ask at Play** ticked and two or more
accounts known, Play asks which one to use first. Saved passwords stay sealed on this PC, never in the list itself.

**Remastery copies (0.4.68).** A Remastery copy made before 0.4.66 gets Kingsland's title page on its loading screen by itself
the first time you press Play; nothing changes in a copy that already has it.

Closing MOD-AC2S stops the server and saves everyone. (In Kingsland's own edition the world runs around the clock in the
background instead: closing the launcher leaves it running, and only the host's ordered shutdown ends it.)

## Playing together

**On your home network:** the host presses **Play** and, under Settings, **Allow in firewall** (Windows must list the network
as Private). Friends set *Server address* under Settings to the host's address shown there, and press **Launch game**.

**Over the internet (www.mod-ac2.net, since 0.4.28):** the host presses **Host online**; Kingsland is then reachable at
www.mod-ac2.net, and the site's light turns green. Players need nothing else from the host.

**For everyone who plays: MOD-AC2S Player.** Download it from **https://www.mod-ac2.net** (the page has the install steps).
It is a small program that only plays (no server, no hosting) and joins only Kingsland at www.mod-ac2.net: choose an account
name, a password and a PIN, and press **Create account and sign in**; after that type the PIN and press **Play**. The first
sign-in with an account sets its password there; after that only that password works for it. Nobody can take over an
account that already has characters (the host's own, or one from before 0.4.22) until the host uses **Password reset** for
it in Host controls. The Player never sends the password itself, and keeps the sign-in sealed under the PIN and the player's
Windows account. Since 0.4.84 a player changes their own password in the Player (**Change password…**). Its own guide, `PLAYER-APP.md`, is in the zip. Since 0.4.32 it **updates itself**: at each start it asks
www.mod-ac2.net for the newest Player and, when a newer one is published, downloads it, checks it and starts it (never while
the game runs); since 0.4.88 the **Update** button at the top right of the window does it whenever you ask. (MOD-AC2S can join too: **Friend's link**
`wss://www.mod-ac2.net/b#kingsland-open-world-2026`, a **password**, **Join game**.) Friends on your home network who
connect directly need no password.

**Local 0.4.43 adventures:** `@couriers` lists the delivery route from Teltawa to Harald, Thorsten and Orven, then back to
Teltawa. Double-click each sender to accept a parcel and its named recipient to deliver it; use `@npcs NAME` for directions.
The next leg requires the previous delivery to be complete. Parcels remain bound to you; abandoning a leg removes its parcel.
All four legs give 375 XP in total and a Courier's Token, worn at the neck for 2% extra XP.

`@incursions` lists The Northern Watch near Arwic, Raiders at the Halls and Thorns at the Tumerok refuge. Each has two waves
then a leader. Defeat a wave to advance; there are 20 seconds between waves and 20 minutes to finish. Encounters rotate
while players are online, first after 30 minutes and then every 90 minutes after an encounter ends. Defeated creatures and
leaders give their normal loot; a timed-out incursion withdraws. These are authored Kingsland adventures; real-game checks
remain open.

## Chat commands

**The chat window (since 0.4.33):** each message is on its own line. Tab 1 shows everything except the blow-by-blow combat
lines, tab 2 is the combat log, tab 3 is conversation and the channels only, tab 4 shows everything. The damage of each hit
(and each heal) floats over whoever took it, the same number the chat tells, and the game's own line names it too ("hits you
with Melee Auto Attack for 12 points of damage"). Since 0.4.67 the damage numbers are on for everyone; if you turn them off in
the game's Options, that choice is kept for your next login. A kill's experience is told in the chat, with what you wear adds
(the Hollow Crown's 5%), and shows on the experience bar; the 2002 game floats only health, so experience does not float. Emotes come
from the game's own emote menu, and you can drag an item from your pack onto the ground to drop it (double-click it to pick
it up again; others nearby can too).

Type these in the game's chat box:

| Command | What it does |
| --- | --- |
| `@help` | Lists the commands |
| `@trophies` | The creature trophies you carry and the recipes that use them (0.4.73) |
| `@bounty` | Beside a hunt giver: your enemies' heads for experience (0.4.73) |
| `@sell parts` | With a vendor's shop open: sell every head, body part and trophy (0.4.73) |
| `@salvage`, `@salvage NAME` | The selected pack item (or one by name): what it gives back as crafting materials; say it again within 10 seconds to salvage it (1.0.4) |
| `@cook` | Roast cut-off parts into Roasted Meat (0.4.73) |
| `@friends`, `@family add NAME` | Your friends and family; `@telepathy NAME MESSAGE` and `@meet NAME` reach those who have you too (0.4.70) |
| `@friends panel` | Explains where to find account friends: MOD-AC2S Player > Messenger. The 2002 client has no native friends list. (0.5.0) |
| `@resurrect` | When dead, returns you to your bound lifestone (the game's own Resurrect button works too) |
| `@recall` | Lifestone Recall: back to the lifestone you are bound to (30 s recharge) |
| `@music 1` through `@music 10` | With an instrument in the main hand, perform an installed tune for nearby players (local 0.4.41 candidate; sound needs real-game verification) |
| `@music stop` | End your current performance |
| `@news` | The storyline chapter, any raid or roaming boss under way, and when the next ones are due |
| `@update` | What Kingsland's latest monthly update brought (new camps, dungeons, quests, equipment, balancing) and when the next one comes |
| `@events` | Community events on now (more experience or loot, a boss) and the ones coming |
| `@quests` | The quests you are on (up to 12), how far along each is, and who to return to |
| `@quests abandon NAME` | Gives up a quest you are on; its giver can give it again (since 0.4.34) |
| `@windows off` / `@windows on` | Whether a quest's offer, its reward and a sign's words also open the game's own message window (on unless you turn it off; since 0.8.0 build 200) |
| `@quests retail [WORD]` | Asheron's Call 2's own quests in Kingsland and who gives each (since 0.4.34) |
| `@couriers` | The four-stage courier route, senders, recipients and your completed/current legs (local 0.4.43 candidate) |
| `@incursions` | Regional encounters, the current wave, enemies remaining and the leader (local 0.4.43 candidate) |
| (double-click) | A worn item double-clicked goes back into the pack; double-clicked there, it is worn again (since 0.4.40) |
| `@journal` | One short line per quest you are on: progress, time left and who gave it (the game's Quest window has the full text) |
| `@pvp` | Where players may fight each other (towns are safe; kingdom against kingdom in the Crownless Field) and where you stand |
| `@territories` | Which kingdom holds the contested territories, and who is taking one |
| `@host COMMAND` | Admin accounts only: the host's commands (`@host players`, `@host broadcast MESSAGE`, `@host teleport NAME to PLACE`, `@host kick NAME`, `@host ban NAME`...; `@host` lists them). Through the online world or on the host's PC |
| `@npcs` | Lists up to six nearby NPCs, with distances and directions |
| `@npcs NAME` | Finds NPCs whose names contain NAME, including those in other areas |
| `@dungeons` | Lists the dungeons that suit your level and where their portals stand; `@dungeons NAME` searches them all. Every portal's name says where it leads (since 0.4.38) |
| `@shop` | Shows what the vendor you last double-clicked sells, with prices (`@shop 2` for the next page) |
| `@buy N` | Buys item number N from that vendor |
| `@equipstyle` | Says how the server answers an equip. `D` is the default (the game moves the items itself); `A` brings back 0.4.15's way if D misbehaves; `B` and `C` are older test variants |
| `@general`, `@trade`, `@lfg` | World chat rooms: `@general Hello` reaches everyone in the world who is in that room (everyone starts in all three) |
| `@chat` | Lists the rooms; `@chat leave trade`, `@chat join trade`, `@chat who general` |
| `@talk NAME` | Talks to a nearby NPC by name (as a double-click does) |
| `@topics`, `@ask SUBJECT` | With an NPC selected: what you can ask, then `@ask story` (its own text, page by page), `@ask about`, or a subject such as `@ask skills`, `@ask travel`, `@ask combat` |
| `@movecheck` | Tells you your fastest move so far. Moves faster than anyone can run are refused: the server puts you back where it last saw you |
| `@invite NAME` | Invites a player to your fellowship (you must lead it; create it in the game's Fellowship panel) |
| `@accept`, `@decline` | Answers a fellowship invitation (within a minute); the game's own Yes / No dialog opens too, and either answers it |
| `@f MESSAGE` | Speaks to your fellowship; `@f` alone lists its members and leader |
| `@lead NAME`, `@dismiss NAME` | The leader passes the lead, or dismisses a member |
| Drag onto a player, or `@tradewith NAME` | Asks a player within 10 m to trade (they answer Yes or No, or `@tradeyes` / `@tradeno`); with Yes the game's own trade window opens for both: drag things into it, and when you both press Confirm Trade they change hands (0.4.74). A stack of materials can be offered in part, and then only that many change hands (0.5.2 build 157). If either of you logs off, the window closes at once on the other's screen and nothing changes hands (0.9.0 build 201) |
| `@items`, `@give NAME N`, `@take` | Lists your pack; offers item N to a player within 10 m, who takes it with `@take` |
| `@pay NAME N` | Gives N gold to a player within 10 m |
| `@swear NAME`, `@patron NAME`, `@break` | Offers your allegiance to a player; they accept you with `@patron NAME`; `@break` leaves your patron |
| `@allegiance`, `@a MESSAGE` | Your patron, vassals and monarch; speaks to your whole allegiance |
| `@kingdom`, `@pledge`, `@renounce`, `@k MESSAGE` | Your kingdom and where each kingdom's nearest stone stands; beside a stone, `@pledge` joins its kingdom; `@k` speaks to its members |
| `@trainable [WORD]` | The skills you could train now and their cost (and what you will soon); a word searches them |
| `@skills [WORD]` | Your trained skills, their rank and what the next rank costs in experience (since 0.4.33) |
| `@raise NAME [TIMES]` | Raises a trained skill with your available experience, once or up to 50 times, by the Skills window's own rules (since 0.4.33) |
| `@effects` | The enchantments on you and how long they last (since 0.4.33) |
| `@duel NAME` | Challenges a player within 20 m to a duel; they accept with `@duel` and your name. Nobody dies: it ends when one is down to 1 health |

## Playing with an Xbox controller (0.4.70)

Plug an Xbox controller in by USB (or connect it wirelessly) and play: while the game's window is in front, MOD-AC2S and the
Player press the game's own keys for it. Nothing is pressed while another window is in front.

| Controller | In the game |
| --- | --- |
| Left stick | Walk forward and back, turn left and right (W S A D) |
| Right stick | Turn and tilt the camera (numpad 4 6 8 2) |
| LT / RT | Step left / right (Z / C) |
| A | Jump |
| B | Use the selected thing (F) |
| X | Auto-attack (`) |
| Y | Select the nearest foe (Backspace) |
| LB | Select the next foe (=) |
| D-pad | Shortcuts 1-4 on the quickslot bar; with RB held, 5-8 |
| RB + X / RB + Y | Shortcuts 9 / 0 |
| Left stick press | Run lock (Q) |
| Right stick press | Camera reset (numpad 5) |
| Back | Inventory (I); with RB held, the map (M) |
| Start | Escape; with RB held, the Skills window (F7) |

While you type in the chat box the stick types too, so leave the controller alone until you press Enter. To turn it off,
put a file named `controller.json` holding `{ "enabled": false }` beside the program.

## Host controls

The host can open **Settings → Host controls** while the bundled server is running. Choose an action and press **Send**:

| Action | What to enter | What it does |
| --- | --- | --- |
| Players | Leave blank | Lists online character names, locations and accounts in Activity |
| Broadcast | A message | Sends an announcement to everyone in the world |
| Send home | A character name | Saves and returns a living character to their species' starting place |
| Kick | A character name | Saves and disconnects that character; they may log in again |
| Teleport | `NAME to PLACE`, or `NAME CELL X Y Z` | Moves a living character to another online character, a town (`Arwic`), a dungeon (`the Arwic Mines`), `home`, or exact coordinates (`Hero 0x75B90031 131.1 13.5 126.6`) |
| Ban | `NAME`, or `NAME because REASON` | Bans the character's account (or an account name): disconnects it and refuses its logins; its characters are kept |
| Unban | An account or character name | Lets a banned account back in |
| Bans | Leave blank | Lists banned accounts and the reasons |
| Reset character | A character name | Asks first, backs up the saved characters, then starts the character again at level 1 with nothing (name and look kept) |
| Password reset | An account or character name | Removes the account's online password; the next friend who joins with it sets a new one |

Use the whole character name, including spaces. Send home and Teleport do not resurrect a dead character; use Resurrect first.
These actions are available to the person running the launcher. Typing them in game chat does not run them. In a server
console the same commands are typed as `teleport NAME to PLACE`, `ban NAME because REASON`, `reset NAME confirm`,
`password reset NAME` (type `help` for the list).

## Good to know

- **Your start (0.4.69, 0.4.93, 1.0.4):** a new character has the game's own 100 health and 100 vigor (0.4.93 brought back the 2002
  numbers; creatures have the 2002 health too), 20 to 100 experience to spend on skills (Melee Mastery and the like, in the
  Skills window) and 35 to 75 pyreal gold, the last two at random. Humans start with a Sapling Bow, Rusty Sword or Apprentice
  Staff at random; Lugians start with a Shortsword and Tumeroks with a Hook Sword (`0.5.1`), attuned, plus two Healing Draughts,
  two Vigor Draughts, a Cabbage, a Bread Loaf, a Death Sigil, a Torch, a Beginner's Manual, an attuned **Salvaging Kit** (given
  once at entry), and a cloth outfit (hat, gloves, boots, tunic, pantaloons; the 2002 game has no hat model, and helmets remain
  hidden by default).
  **Choose another weapon** from an armsmonger for 5 gold (attuned, scaling with level): Moken is in the Tumeroks' starting
  hall and Azeen is at the Lugian halls (Amekin was removed in `0.5.1`).
- **No attributes (0.4.93):** the 2002 game has none, so Kingsland's eight (Strength, Intellect and the rest, 0.4.69) are switched
  off: a character is its skills, health and vigor, as in 2002. (The host can turn them back on.)
- **Your backpack holds 250 items** (0.4.69).
- **Bind to a lifestone** (use one) as soon as you can: death and recall take you back to it. Use the installed lifestones in
  Arwic and the other towns (the temporary slope lifestone from `0.4.67` was removed in `0.4.94`).
- **Lifestone Recall:** drag it from the skills window onto the quickslot bar, then use that slot. The 2002 skills window
  only trains, raises and untrains skills. Recall from the bar passes replays and still needs a real-game check; `@recall`
  is available too.
- For the first 10 seconds after you arrive somewhere (logging in, resurrecting, recalling, a portal) no creature attacks you.
- **Creatures hunt (0.4.53):** a creature attacks when it sees you, whatever your level, and when you strike it. It follows
  you while it can see you and gives up about 10 seconds after losing you; you can outrun it. At low health it flees: keep
  after it and it turns and fights to the death, let it go and it limps home to recover. Several at once can be deadly.
- **Dying costs vitae:** 5% off your maximum health and vigor per death, down to at most 40% off. Earning experience brings
  it back (examine yourself to see where you are).
- **Candidate 0.4.41 death recovery:** worn equipment goes into your own recoverable corpse; backpack items and pyreal stay.
  Recover it alive through the corpse's loot window. Vendors stock 50 Death Sigils at 30 pyreal each, restocked at server
  start; carrying one consumes it on death to protect equipment and vitae. These changes pass replays and still need an
  actual-game check. Your three starting weapons and the Hollow Crown are **attuned** (0.4.53): they stay on you when you
  die and cannot be given away, traded, dropped or sold. Every corpse opens its loot window, even an empty one.
- About one hit in twenty is a **critical hit** for half again the damage, yours and the creatures'.
- Professions (Defender, Berserker, Zealot and the rest) are skills you can train from level 15.
- **Day and night** follow a world clock: a game day lasts about two hours, and since 0.4.22 the hour carries on when the
  server restarts (it used to start the same hour every time).
- **Skills do what their own records say** (0.4.23): heals (Ease Suffering heals 25 at rank 1), damage, damage over time
  (Flame Bolt burns a creature for a while after it hits) and stuns, growing with the skill's rank. Use them from the quickslot
  bar. Buffs and some other effects do nothing yet; such a skill says so and costs nothing.
- **Armour protects** (0.4.23, Kingsland's own rule, as the 2002 items carry no armour values): each piece worn on the body
  gives armour by what it is made of (plate 14, chain 10, leather 5, cloth 2, anything else 3), and a creature's blow does
  damage × 100 / (100 + armour). Examine a piece to see its armour, and yourself for your total. The table is
  `server\content\combat.json`.
- **Some weapons are for some species only**, as their own description says ("Missile weapon usable by Lugians"); examining a
  weapon tells you.
- **Fellowships** (0.4.23): invite with `@invite NAME`; fellows within 200 m share a kill's experience (10% more for each
  fellow beyond the first); `@f` speaks to them.
- **Allegiance** (0.4.23): a patron receives 10% on top of each vassal's experience, and the vassal loses nothing. The game's
  allegiance panel does not show it yet; `@allegiance` does.
- **Kingdoms** (0.4.23): the Order of Dereth, the Shadow and the Dominion each have stones in the world (`@kingdom` says where
  the nearest are). From level 10 (as in 2002: "You must be at least level 10 to join a Kingdom"), pledging is free and can be
  undone with `@renounce`.
- **Shields** in the off hand add armour (a buckler 4, a fortress shield 12).
- **Dungeon wardens** (0.4.23): each dungeon's strongest creature is an "Elder" boss, much tougher than the rest; everyone hears
  when one falls, and it is back after ten minutes. `@dungeons NAME` names a dungeon's warden.
- **Players fight each other only in duels** both agree to (`@duel`); nobody dies in one.

## Crafting, salvage, gold and alloys

- **Recipe costs (build 217).** Recipes use one unit of each listed ingredient. Check the forge's crafting bench or `@recipe NAME` for the list.
- **Salvaging Kit.** Double-click the kit, then within 20 seconds single-click the weapon, armour piece, shield or jewel in your pack
  to salvage it; after 20 seconds a click only selects the item. Double-click the kit again to cancel. The kit is attuned and never wears out or breaks. Salvage returns crafting materials based
  on the equipment's material, quality and treasure properties. Worn or held gear, attuned items, quest items and crafting materials
  are protected. Say `@salvage NAME` to preview the yield, then say `@salvage` within 10 seconds to confirm. The command can also
  replace a lost kit.
- **Gold.** Creatures drop small amounts of pyreal gold where they used to drop wooden daggers (and Initiate Moccasins): the chat
  says "You find N pyreal gold on ...'s corpse".
- **Alloys.** The Heavy Plate and Royal Knight sets are also forged in six alloys, each in its own colours: bronze and brass (worked
  from Stone, as copper is), electrum (Silver), rose gold (Pyreal Motes), blued steel (Iron) and darksteel (Dark Metal). They drop
  as loot and are made at the forge like the metal sets.

## NPCs (0.4.19)

Kingsland now has **643 NPC placements covering all 362 known definitions**, including the native teaching stones,
Orven, Adaro, weapon vendors and the archived names whose original definitions have not been recovered. Use `@npcs`
to find nearby people, or `@npcs Orven` to search by name. Double-click a nearby NPC to hear its text or greeting.

NPCs use their reference locations where possible. Those without usable locations gather beside the starting points
at **Arwic** and **the Lugian halls**; `@npcs NAME` identifies these gathering areas. Missing appearances are rebuilt
with compatible models and dressed bodies, so they may look different from the historical NPCs. NPC names and native
models are preserved where available.

**Since 0.4.20 they are at work:**

- **People greet you** by name when you walk up to them (one at a time; the same person not again for ten minutes), and
  residents talk when you double-click them, something new each time.
- **Hunts:** 22 people give hunts. Double-click one (for example `@npcs Karin Dirae`, level 17 and up): "Hunt accepted…" tells
  you what to defeat; each kill is counted in chat; double-click the giver again with the count done for your experience.
  Hunts written for creatures this world does not have name a stand-in instead, and roughly where the nearest are.
- **Vendors:** 11 vendors stand in 27 places (`@npcs Vendor`). Double-click one and its wares open in the square window, each with
  its icon and named with its price ("Holy Sapling Bow - Price: 5"). Take a ware to buy it (drag it to your pack, or
  double-click it); drag one of your things into the window to sell it. The window's first places are its titles: Shop, Buy,
  Sell and Trade say what to do when the pointer rests on them, and the vendor has a word for you; examine Sell to see what each
  thing in your pack fetches. The vendor speaks and bows when you buy, and nods when you sell. `@shop` and `@buy N` still list
  and buy every ware (the window shows the first 27). Weapons cost 40 gold, clothing and armour 30, jewelry 60; kills give
  gold. Clothing you buy can be worn at once. You can also sell by dragging an item onto your money bag (3 gold; not attuned gear).
- **Levels:** reaching a level plays the level-up burst, light motes around you for a minute and a victory cheer. The custom
  victory dance was removed in build 145 for a retail-like version. The custom hunger and thirst meters and penalties were
  also retired; healing consumables and meal recovery still work.

## Dungeons

The 2002 game has no portal from the surface into a dungeon, so Kingsland has a **portal hall** beside the Lugian halls, a
short walk east of where you arrive there (since 0.4.32 none stands at Arwic). It holds a portal to every dungeon (41 of them). Double-click
a portal to go in; an **Exit to the portal hall** stands where you arrive and takes you back. A portal asks for about the
level of the creatures inside (3 levels less); `@dungeons` lists the dungeons that suit you and where their portals are. The
Arwic Mines are a good first one.

## World events and the storyline

Kingsland has events of its own (the 2002 game files have none). Everyone in the world is told in chat when one starts and ends.

- **Raids:** every 2 hours (the first 15 minutes after the server starts), five creatures of the weakest kind living near a
  town gather 40 to 140 m outside it and walk in. The towns take turns: Arwic, then the Lugian halls. Kill the last raider
  and everyone hears the town has been defended; after 20 minutes the rest withdraw.
- **Roaming bosses:** every 2 hours on their own timer (the first after 75 minutes), a creature of the area grows into a
  "Dread" one: five times the health and experience, twice the damage, five levels higher and half again the size. It
  wanders, is announced with a rough place ("about 1.2 km north-east of Arwic"), and vanishes after 30 minutes.
- **The storyline:** each chapter is told to you when you enter the world, and again by `@news`. Chapter 1, *The Hollow
  Crowns*, starts on 28 November 2026.
- **Monthly updates (0.4.28):** each month Kingsland gets an update: new creature camps, dungeons, quests, equipment and
  balancing, told when you enter the world and by `@update`. Update 1, *The Hollow Crowns* (28 Nov 2026): Cutter Beetles
  75 m south of Arwic, Bold Vermin Pilferers 75 m east of the Lugian halls, the Sunken Cellars (a portal in the portal
  halls), Teltawa's hunts *Beetles at the Door* and *Into the Sunken Cellars*, Hard Leather Boots and Studded Gauntlets at
  Harald the Trader, Broadswords from Thornling Rogues. Update 2, *Embers in the Deep*, comes on 28 December.
- **Quests (0.4.30; several at once since 0.4.34):** people with work greet you; double-click one to take a quest. If they
  have more, they say so: double-click again for the next one (quest 1, then quest 2, …). Once you have them all, a
  double-click says how far along you are, and when a quest is done, a double-click hands it in. Up to 12 quests at once,
  from anyone. Asheron's Call 2's own quests are here too, in their original words (`@quests retail`). Some ask you to defeat creatures, some to bring items the creatures leave on their corpses
  for you (take them from the corpse's loot window), some to defeat a dungeon's warden; some pay with an item. Storyline quests
  come with their chapter, kingdom quests only to those pledged to a kingdom. `@quests` says where you are.
- **Quest windows (0.8.0 build 200):** when a person gives you a quest, their words and the quest open in the game's own message window
  (OK closes it), with the game's own quest sound and light; so does the reward when you hand it in, and the words of a sign you read.
  Everything is in the chat as well. `@windows off` keeps it to the chat.
- **Fights between players (0.4.30):** towns are safe (only agreed duels, `@duel NAME`); members of different kingdoms may
  fight in the Crownless Field, 450 m north of Arwic. A death at a player's hands costs no vitae. A kingdom whose members hold
  the field alone for a minute takes it, and its members gain experience; `@territories` says who holds it.
- **Community events:** the **Double Experience Weekend** (4 Dec 18:00 to 6 Dec 23:59: every kill is worth twice the
  experience), **the Crown Hunt** (12 Dec 20:00-21:30: a boss near Arwic, twice the loot) and the **Winter Gathering** at New
  Year. Everyone is told when one starts and ends; `@events` lists them.

**For the host:** the monthly updates and community events are in `server\content\updates.json` (its `about` line explains
each field; add one update a month with its `starts` date). Raids, bosses and the storyline are in
`server\content\events.json` in the MOD-AC2S folder: the towns, how often raids and
bosses come and how strong a boss is, and the chapters. To add next month's chapter, copy the chapter block, give it a new
`"starts"` date (`yyyy-mm-dd`), a title and a text, and restart the server. The chapter shown is the latest one whose date has
come. If the file has a mistake the server says which part it left out in `server\server.log`.

What the NPCs say and sell is in `server\content\npc-life.json`: greetings for each town and for anywhere else, the vendors'
and hunt givers' lines, what residents say, each vendor's stock (`weapons:Human`, `wearables:Tumerok`, `jewelry`,
`item:0x47000FDC` and so on) and the prices. The dungeons' names are in `server\content\dungeons.json`, with the towns that
have a portal hall and the level margin. The dungeons the 2002 captures never filled (the Silent City, Heart of Darkness, the
Artefon Catacombs and about thirty more) get their creatures from `server\content\dungeon-restore.json` (a landblock, a name
and the kinds and numbers of creatures; kinds the world already has), and `server\content\removed-props.json` lists the kinds
of object taken out of an area (Cragstone's Teaching Stones, Altars, mines and barrels). The 2002 data names no dungeon, so a
name in these files is a guess you can change. Restart the server after a change.

**Dark places (0.4.80).** A dungeon is dark. Entering one hands over a Torch (every new character starts with one) and holds it
in a free hand; `@torch` does the same anywhere, and double-clicking the Torch puts it out. Two Standing Torches burn beside every
dungeon's way in and beside its warden's chest.

## Your saved characters

The host's characters are saved in `server\characters.json` in the MOD-AC2S folder. A copy is made in `server\backups`
every time the server starts and every 30 minutes while it runs (the newest 20 are kept). To go back to one: close
MOD-AC2S, copy the backup over `server\characters.json`, and start again.

## If something does not work

Open **Show activity** in MOD-AC2S, or the file `server\server.log`. The log records every request the game sends,
including the ones the server does not understand yet. That file is the most useful thing to send with a problem report.

## What works and what does not yet (release 0.4.23)

**New in 0.4.23, to try:** skills' effects (Ease Suffering heals, Flame Bolt burns), armour and shields, weapons for one
species only, fellowship invitations with shared experience, trading (`@give`, `@pay`), allegiance (`@swear`), the kingdoms
(`@kingdom`, `@pledge`), `@trainable`, duels between players (`@duel`), and each dungeon's Elder warden.

**New in 0.4.22:** passwords when joining online (see *Playing together*); the host's Teleport, Ban, Unban, Bans,
Reset character and Password reset; moves faster than anyone can run are put back; day and night carry on across restarts;
world chat rooms (`@general`, `@trade`, `@lfg`) and NPC questions (`@talk`, `@topics`, `@ask`); chat panes that show text;
NPCs, creatures and portals standing on the real ground; selecting an NPC shows its health.

**0.4.21 fixed the game closing about 14 seconds after entering the world near Arwic in 0.4.20** (eight NPCs whose kind the
2002 game cannot run are no longer placed). Seen in the real game: a five-minute 0.4.21 session beside Arwic without a crash.

**Seen in the game:** character creation, world entry and movement (male Human, Lugian and Tumerok), binding to a lifestone,
melee fighting, gaining experience and levels, death and resurrecting, examining things, quickslot attacks, equipping
weapons, portals, creating a fellowship, and corpse loot: the window opens and items reach the pack. The Lugian loading
failure is confirmed fixed in the 0.4.11 session.

**New in 0.4.18, to try:**

- **Clothing, armour and jewelry** go in every slot (head, chest, back, legs, feet, hands, rings, neck), by dragging to the
  slot or double-clicking. Each piece fits only the species it is made for; examining it says which ("Made for Tumeroks."),
  and trying another says so in chat. Worn pieces show on your body, and other players see them. Human Leather Boots drop
  from the Brave Crawlspace Vermin near Arwic. Armour does not protect yet.
- **Towns and landmarks:** the 2002 game has no vendors, trainers or citizens, but it has teaching stones, kingdom stones,
  altars and shrines; they now stand where players once saw them, and double-clicking one tells you what it says.
- **Dungeons:** you walk into them (the Arwic Mines are under the hills about 1.1 km east of Arwic). Creatures in other
  rooms now see you, come for you and fight.
- **World events and the storyline** (see above): a raid on Arwic 15 minutes after the server starts, a roaming boss after
  75 minutes, and chapter 1 told when you enter the world. `@news` says what is under way and what comes next.

**New in 0.4.19, to try:** visit the NPC gathering areas, search with `@npcs NAME`, examine and double-click the new NPCs.
Their appearance and interaction pass replay checks; the real 2002 game's rendering still needs checking.

**New in 0.4.20, to try:** walk up to people beside Arwic (they greet you), buy from a vendor (`@shop`, `@buy N`), take a hunt
from Karin Dirae, and take the portal to the Arwic Mines from the portal hall (beside the Lugian halls since 0.4.32) and the
exit back (`@dungeons`).

**Passes replays; still needs real-game checks:** skill advancement/respec, two players, the online bridge (on this PC and,
since 0.4.22, through a real Cloudflare tunnel), host controls, leaving a fellowship, the allegiance panel showing you as
unaffiliated, and everything new in 0.4.18 to 0.4.22.
Skill training was seen working in the real game. Female bodies and individual slider details also need visual checks.

**Vault glyphs (0.4.25, replay-tested):** `@glyphs` lists your keys; `@glyphs Arwic` gives that entrance's cell, its
destination and which creatures carry its glyph. Hoarders sometimes leave a glyph on their corpse; pick it up like other
loot. Enter the vault's surface building and use its portal: you need its matching glyph and the required level. The portal
keeps one glyph. Original vault destinations are unavailable, so the advice identifies the Kingsland route into an existing
dungeon; its exit returns to a portal hall. Other hall portals still work without glyphs. Real-client rendering and use
still need confirmation. Hosts can edit the 10% drop chance in `server/content/glyphs.json`.

**Crafting:** double-click a nearby vendor to open its workbench, or use a Communal Forge. `@crafting` explains the rules;
`@recipes boots` finds recipes and `@recipe 33` shows Basic Leather Boots (level 5, 1 iron in Kingsland 1.0.5+). Buy with
`@material Iron 1` (1 gold), then `@craft 33`. `@materials` lists all 16 materials and prices. Kingsland supports 456 installed
recipe graphs (including 343 base creation recipes) plus 991 Armoury recipes across metals and six alloys (`1.0.4`).
Five successes master a recipe and unlock its successors from the installed data. Quality Leather Boots, recipe 34, need
1 iron and 1 stone. Materials stack, retain their quantities across logins and can be traded with `@give` / `@take` or offered
in part in the game's trade window (`0.5.2`); the pack also supports moving and splitting stacks and dropping items on the ground.
Crafted items keep their maker and quality through trading and relogging. Quality gives extra weapon damage or armour by
Kingsland's rule. Failed validation spends nothing; a failed crafting roll consumes half of each required material rounded up
(at least 1 unit) and makes no item. Double-click the reusable **Salvaging Kit**, then click eligible gear in your pack within 20 seconds (or say
`@salvage NAME`) to recover crafting materials. In the game's own recipe window, drag the material into the ingredient slot and
press Craft at a vendor's workbench or a forge; the window still shows the 2002 data's amount ("Iron rating 15"), while Kingsland
spends one unit.
Successful crafts may improve the output. Since 0.5.3 every crafted weapon, shield and piece of armour also carries one of the
2002 game's own item properties named by its recipe (armour "of Durability" up to "of Imperviousness", damage "of Flesh-Ripping"
up to "of Soul-Rending", speed or vigor savings), and graded treasure carries one in its name ("Fine Leather Jerkin of Durability");
examine an item to see its property and percent. `@vocations` shows automatically earned crafting experience (CXP), separate from
combat experience and skill credits. Successful mining, woodcutting and butchery each grant 10 CXP to their vocation.
Other crafting grants CXP according to the recipe and outcome. These are Kingsland's crafting progression rules.

`@extract N` breaks item N of `@items` (one with quality or a treasure grade, not attuned) into Pyreal Motes and one Relic
Mote (treasure) or Chorizite Mote (crafted quality). It refuses, and keeps the item, unless the pack has room for both kinds
of mote. At a forge, `@imbue N` spends 1 Pyreal Mote and 1 Relic or Chorizite Mote to raise another item's quality.

`@survey` shows up to five nearby resource sites, with directions and remaining uses. Add a site or material name to
filter the list, for example `@survey crystal`. Equip a gathering tool and double-click the site when you reach it.

`@recipes alchemy` lists the supported alchemy-vial recipes, and `@recipe ID` gives their ingredients. These are native
vial weapons, not verified potion recipes. `@recipe 134` is Blistering Vial (Basic); Quality and Advanced recipes require
their preceding recipes to be mastered. The native Craft tab reads ingredient text from the installed 2002 recipes. Use
the forge's crafting window or `@recipe ID` for Kingsland's reduced quantities and Armoury recipes.

**The crafting window (0.4.91):** stand at a forge (the Communal Forge beside each town vendor, or the Crafting Hall of Arwic's) and double-click it, or type `@bench` (`@bench Armour` opens that tab). The forge's square window opens with six tabs in its first two rows (Weapons, Armour, Tailoring, Jewelry, Alchemy, Tools) and the open tab's recipes after them, the ones you can make right now first, each with the picture of what it makes, its level, what it takes and whether you have it (READY, or what is missing). Double-click a recipe to craft it, a tab to open it, and the open tab again for its next page; examine a place for the ingredients, the product, your chance to fail and your practice. It crafts exactly as `@craft` does (a forge halves the chance to fail), and the window closes when you walk away from the forge. The chat commands still work.

**Rounder models (0.4.93, Remastery Grade 8):** in a Remastery copy, the game's creatures, rocks and trees are cut once more, so their outlines are rounder than in 2002. A copy made by an earlier release is brought up to date by itself when you press Play in the Player ("Client files" on the progress line); the first time takes about a minute, and the copy grows by about 120 MB. Your installed game is not changed. The ground, the mountains and the sky are the same as before. Armour, tools and weapons keep the pictures in your pack that 0.4.92 gave them.

**Back to 2002 (0.4.93):** attributes are gone (the 2002 game has none), a character has the game's own 100 health and 100 vigor and creatures their own health, and a kingdom is joined from level 10. A character made on the low numbers is brought to the game's own the next time it enters (its health and vigor grow to the game's figures).

**Quest titles, the start area, allegiance and the patch notes (0.4.94):** a quest's title now fits the Quest window (a long one is shortened there, and its full title is the first line of its text). The Arwic start is clear of the Crafting Hall, its forges and springs, Mijeeko and the extra lifestone; crafting is at the Communal Forges of the towns. The Allegiance window can swear an oath to the player you choose, who gets an Accept and Decline dialog (@swear NAME, @patron NAME and @break do the same). A Game Master can type @maxlevel to reach the maximum level, 50 (since 0.9.0 build 203). When the Player updates, a "What's new" window lists the patches you have not seen; they are also written to patch-log.txt in the Player's data folder.

**The Messenger and friends list (0.4.95):** the Player's Messenger button (under Update) opens a window with your friends, other accounts of Kingsland, shown offline, online (their Messenger is open) or in the game. Press Add friend and type their account name; choose a friend and press Remove to take one off. Choose a friend, type, and press Send (or Enter): it arrives at once if they are signed in to the Messenger, and waits for them if not, so you can write before the game is started or to someone who is not playing. The Messenger asks your PIN (the one you use for Play) and keeps working while the game runs; a new message flashes its taskbar button. Your conversations are kept on your PC (messenger-ACCOUNT.json in the Player's data folder). Your friends list is kept by Kingsland per account, so it is there on any PC you sign in from. The 2002 client's Social window has Fellowship and Allegiance, but no native friends list. `@friends` remains a separate character list for in-game telepathy and meeting requests; `@friends panel` directs players to the Messenger.

**Allegiance (0.4.96)** Open Social with F9 and choose **Allegiance** to see your patron, monarch and vassals. The tab refreshes when an oath is accepted or broken and shows saved relationships when you sign in again.

**Allegiance and connection status (0.4.97)** Select an allegiance member to see their profile, even while they are offline. **XP up** tracks experience passed to the patron since this update. Contributions still count when the patron is offline. The Player shows the world status and online count before you sign in.

**Grass and ground cover (0.4.98):** the game draws its clumps of grass and flowers only near you, so the hills farther off used to show bare dark ground. The ground itself is now painted as the same meadow, with flowers, weeds, dead grass, grain, shrubs, vines and thorn bushes, so the grass runs on to the horizon. Different ground has its own cover: dry steppe (tall pale reeds, copper-orange waves), forest glades (blue-tipped sedge, black moss), highland stone (steel needles, glassy stalks), snow (silver braids), swamps (red-flecked reeds, mats, tangles) and the purple anomalous ground (mirror blades and golden wheat). It changes how the ground looks, nothing else. The Player brings your Remastery copy up to date at the next Play (about ten seconds).

**Remastery Grade 10: grass to the horizon (0.9.0 build 201):** the game's blades of grass and its flowers used to stop about 20 m from you, with flat ground beyond. In a Grade 10 copy they reach 7.5 times as far, the landscape is drawn at Very High (the choice above High in the game's Options), and the grass grounds are one even grass of the blades' own colour, without the dark green or yellow spots. Your copy is brought to Grade 10 at your next Play, and the Options window then reads "Remastery Grade 10".

**Remastery on or off (0.9.0 build 201):** the Player's Play page has a **Remastery** list. *Off* plays your installed 2002 game itself; *Remastery Grade 1* to *10* play your Remastery copy at that grade (the graphics layer from Grade 6, the far grass and Very High landscape at Grade 10). The textures, models and ground the copy was made with stay as they are (the game's own Options still choose the original textures at their lower settings). The choice is kept with the copy.

**Game Master help** Hover over **Messenger** in the MOD-AC2S Player for the instructions. Open Messenger, use **Add friend** to find the account **Muda**, and send your question or report. The message waits if Muda is offline.

**Not yet:** full Craft 2.0's later-client progression and verified potion equations, buffs and curses beyond supported
effects, and original vault interiors, destinations and progression. Kingsland routes and the forge bench are labelled
replacements where the 2002 client data cannot supply those systems.
