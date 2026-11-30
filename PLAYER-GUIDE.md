> **GH+ AC2:** in this open edition the launcher hosts online through a temporary Cloudflare address and shows a join
> link; players paste it into the GH+ AC2 Player. The parts below about www.mod-ac2.net describe Mod-AC2's own world.

# MOD-AC2S player guide

MOD-AC2S runs your own Asheron's Call 2: Fallen Kings world, **Kingsland**, and starts the game for you. It works with the
original **2002 release** of the game (client version 2.0.20.6330) and is a work in progress: what already works and what
does not is listed in `FEATURE-CHECKLIST.md` in the project, and at the end of this guide.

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

Closing MOD-AC2S stops the server and saves everyone.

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
Windows account. Its own guide, `PLAYER-APP.md`, is in the zip. Since 0.4.32 it **updates itself**: at each start it asks
www.mod-ac2.net for the newest Player and, when a newer one is published, downloads it, checks it and starts it (never while
the game runs). (MOD-AC2S can join too: **Friend's link**
`wss://www.mod-ac2.net/b#kingsland-open-world-2026`, a **password**, **Join game**.) Friends on your home network who
connect directly need no password.

**Local 0.4.43 adventures:** `@couriers` lists the delivery route from Teltawa to Harald, Thorsten and Polauri, then back to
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
(and each heal) floats over whoever took it; if you see none, turn on the damage numbers in the game's Options. Emotes come
from the game's own emote menu, and you can drag an item from your pack onto the ground to drop it (double-click it to pick
it up again; others nearby can too).

Type these in the game's chat box:

| Command | What it does |
| --- | --- |
| `@help` | Lists the commands |
| `@resurrect` | When dead, returns you to your bound lifestone (the game's own Resurrect button works too) |
| `@recall` | Lifestone Recall: back to the lifestone you are bound to (30 s recharge) |
| `@music 1` through `@music 10` | With an instrument in the main hand, perform an installed tune for nearby players (local 0.4.41 candidate; sound needs real-game verification) |
| `@music stop` | End your current performance |
| `@news` | The storyline chapter, any raid or roaming boss under way, and when the next ones are due |
| `@update` | What Kingsland's latest monthly update brought (new camps, dungeons, quests, equipment, balancing) and when the next one comes |
| `@events` | Community events on now (more experience or loot, a boss) and the ones coming |
| `@quests` | The quests you are on (up to 12), how far along each is, and who to return to |
| `@quests abandon NAME` | Gives up a quest you are on; its giver can give it again (since 0.4.34) |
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
| `@accept`, `@decline` | Answers a fellowship invitation (within a minute) |
| `@f MESSAGE` | Speaks to your fellowship; `@f` alone lists its members and leader |
| `@lead NAME`, `@dismiss NAME` | The leader passes the lead, or dismisses a member |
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

- **Bind to a lifestone** (use one) as soon as you can: death and recall take you back to it.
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
  die and cannot be given away. Every corpse opens its loot window, even an empty one.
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
  the nearest are). Pledging is free and can be undone with `@renounce`.
- **Shields** in the off hand add armour (a buckler 4, a fortress shield 12).
- **Dungeon wardens** (0.4.23): each dungeon's strongest creature is an "Elder" boss, much tougher than the rest; everyone hears
  when one falls, and it is back after ten minutes. `@dungeons NAME` names a dungeon's warden.
- **Players fight each other only in duels** both agree to (`@duel`); nobody dies in one.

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
- **Vendors:** 11 vendors stand in 27 places (`@npcs Vendor`). Double-click one, then `@shop` to see the goods and prices and
  `@buy N` to buy. Weapons cost 40 gold, clothing and armour 30, jewelry 60; kills give gold. Clothing you buy can be worn at
  once. To sell, drag an item to your money bag (3 gold).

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
have a portal hall and the level margin. Restart the server after a change.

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

**Crafting (0.4.31, replay-tested):** double-click a nearby vendor to open its workbench. `@crafting` explains the rules;
`@recipes boots` finds recipes and `@recipe 33` shows Basic Leather Boots (level 5, 15 iron). Buy with `@material Iron 15`
(15 gold), then `@craft 33`. `@materials` lists all 16 materials and prices. The game has 343 supported creation recipes.
Five successes master a recipe and unlock its successors from the installed data. Quality boots, recipe 34, need 27 iron
and 27 stone. Materials stack, retain their quantities across logins and can be traded with `@give` / `@take`.
Trading transfers a whole stack; native splitting and pack rearrangement are still unfinished.
Crafted items keep their maker and quality through trading and relogging. Quality gives 1/2/3 extra weapon damage or armour
by Kingsland's rule; Basic Leather Boots give 6 armour, Quality boots 7. Failed validation spends no gold or ingredients.
Output is guaranteed base equipment; retail random mutations, vocation rules, gathering and the native recipe window are
not implemented yet. Do not expect a recipe in the native crafting window; use the chat commands for now.

**Not yet:** moving items within the pack and dropping them (the game's request has to be recorded in full once), potions,
buffs and curses (skills whose effects are not heals, damage or stuns), the game's own trade and allegiance windows (use the
chat commands), native crafting windows and vocations, gathering, original vault interiors, shards and vault progression.
