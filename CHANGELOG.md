# Patch notes

Every release's note, newest first: the notes the Player shows in its What's new window.
They name Mod-AC2's own world, Kingsland at www.mod-ac2.net; GH+ AC2 has the same server, tools and Player.

## Version 1.0.8, build 222 (published 2026-12-05)

**Game responsiveness, crafting and portal effects**

Version 1.0.8. Against the moments the game went "Not Responding" and came back while the PC was busy: the Player now starts it at above-normal priority, so a scan, a sync or other work on the PC waits for the game, not the other way round (on the hosting PC, Kingsland's own builds and tests now run below normal). And the sound pass, from the 2002 game's own effects: crafting now shows the game's craft effects on the crafter (a failure, a plain success, a better one with the recipe's mutation or a communal forge, the best when it comes out better than its recipe, and a crafting level reached), and players who see someone step through a portal see them go in the game's portal swirl and hear it. Combat hits, impacts and deaths already played the game's own sounds; the 2002 data has no loot or door sounds for a server to play.

## Version 1.0.7, build 220 (published 2026-12-05)

**Loot crash fix**

Version 1.0.7. Fixes the game crash after looting several corpses in a row (after a fight with a group of creatures). An item taken from a corpse now stays in the game for 30 seconds, and while you still have it selected or examined, so the game's late double-clicks on it are answered safely. A creature does not come back until then, an emptied death corpse leaves after its items, and a click that arrives after an item is gone is no longer answered in a way the game crashes on.

## Version 1.0.6, build 219 (published 2026-12-05)

**Crafting window and salvage kit**

Version 1.0.6. The Craft button in the game's own recipe window works: the game sends what you selected last ahead of the ingredients, and the server took only your character there, so every craft was refused with "One or more of your ingredients is invalid". A double-clicked Salvaging Kit now stays ready for 20 seconds; a later click only selects the item, so a weapon clicked minutes afterwards is no longer salvaged by surprise. When the game sends a backlog of double-clicks on one item after a stall, they count as one, so a weapon no longer equips and unequips by itself.

## Version 1.0.5, build 218 (published 2026-12-05)

**Skills window**

Skill ranks refresh immediately when you press Raise. Finishing an untrain removes the skill from the open Skills window.

## Version 1.0.5, build 217 (published 2026-12-05)

**Crafting and salvage**

Crafting and imbuing use one unit of each required ingredient. The forge bench and @recipe show the updated costs. Double-click the Salvaging Kit, then click a weapon, armour piece, shield or jewel in your backpack to salvage it. The kit has unlimited uses. @salvage still previews and confirms salvage through chat.

## Version 1.0.5, build 216 (published 2026-12-05)

**Skills window**

Version 1.0.5. The Skills window shows the new rank the moment you press Raise. The server now answers with the 2002 game's own single-skill update, which redraws that skill's row; until now it sent a message the game reads as a new skill list, so the window kept the old number until it was rebuilt. A skill you untrain leaves the window at once, and a skill's recharge after you use it reaches the game's own skill list.

## Version 1.0.4, build 215 (published 2026-12-04)

**Salvage, gold and alloys**

Version 1.0.4. Clicking an item three times quickly in a corpse's loot window no longer crashes the game: a taken item stays a moment longer for late clicks. Every character carries a Salvaging Kit: click a weapon, armour piece, shield or jewel in your pack, then double-click the kit to see what it gives back, and again to salvage it into crafting materials (or say @salvage). Creatures drop small amounts of pyreal gold instead of wooden daggers. The Heavy Plate and Royal Knight sets are also forged in six alloys, each in its own colours and with its forge recipe: bronze, brass, electrum, rose gold, blued steel and darksteel. The Broth quest names both places where Fierce Sandy Armoredillos roam.

## Version 1.0.3, build 213 (published 2026-12-04)

**Landscapes & World Craft**

Remastery terrain is upgraded to a 5 m grid (33x33 per landblock) with smoothed hills and rounded mounds, geological slope contours, and three-tier scree and cliff rock strata on steep slopes while keeping building foundations, roads, caves, and shorelines fixed. World Craft 1 adds all 26 geological hill and mountain formations with azimuth and slope strata painting, smoother brushing, 5 m terrain archive support, and a live Kingsland link and read-only land preview.

## Version 1.0.3, build 212 (published 2026-12-04)

**Wardens**

Version 1.0.3: dungeon wardens have a quarter of the health they had: their creature's own health instead of four times it. A warden still has three more levels than its kind, strikes half again as hard, gives four times the experience and returns ten minutes after its defeat. The Elder Drudge Keeper waits in the Arwic Mines' hub room east of Arwic (45.6N, 2.6W) for the Arwic Mines Overseer's quest.

## Version 1.0.2, build 211 (published 2026-12-04)

**Version 1.0.2**

Version 1.0.2: the fixes from playing 1.0.0, now live on Kingsland under one version. After a death, the gear your corpse takes leaves your paperdoll at once, so its slots no longer stay on 'Waiting for server...' hourglasses (take your gear back from your corpse). The warden of the New Arwic Mines, the Elder Drudge Keeper, waits inside the Arwic Mines east of Arwic (45.6N, 2.6W), in the hub room about 120 m in from the mouth, for the Arwic Mines Overseer's quest; the Arwic Mines keep their own warden, the Elder Drudge Taskmaster. Unequipping a weapon by double-click puts it back in your pack. Your Player, MOD-AC2Server Tool and MOD-AC2 World Craft 1 update to 1.0.2 on their own.

## Version 1.0.1, build 210 (published 2026-12-04)

**Examine, logout, and equipment**

Examine shows the readable names of treasure properties and says where weapons and shields are held. A living character plays the game's logout animation before returning to character selection. Unequipping with an automatic destination returns the weapon to the next backpack slot. Held models and equipment icons update in order. Recall and Resurrect release movement when you arrive, and nearby walkable ground is used for outdoor bindings saved slightly above it.

## Version 1.0.1, build 209 (published 2026-12-04)

**Fixes from play**

Fixes from playing 1.0.0. Gear a death leaves in your corpse now leaves your body and your Inventory at once: no armour drawn on you that you no longer have, and no hourglass left in its paperdoll slot. A corpse's loot window now closes before its items go, which fixes the crash when looting, and a new corpse lies beside one already there instead of on top of it. Humans who start with the staff now hold the Apprentice Staff that Mind Lash takes, so the attack is no longer under the quickslot bar's white grid (characters made before get that staff at their next login). 169 more kinds of items that showed the game's question mark now show a picture of what they are (the torch, the starter shirt and pants, every staff, scepter, wand, spear, instrument and tool), and quest items show theirs. The New Arwic Mines are sealed, since the 2002 game cannot draw them: their warden now waits inside the Arwic Mines east of Arwic (45.6N, 2.6W), and examining a warden says which dungeon it guards. Helmets and the Hollow Crown are no longer drawn on heads. Remastery Grade 10 draws the grasslands and the highland rock from photographed textures at twice the detail. A person's Examine panel says plainly how to talk to them. The Player, the Server Tool and World Craft 1 each have their own icon.

## Version 1.0.1, build 207 (published 2026-12-04)

**Player sign-in screen**

The Player's Welcome back screen redraws smoothly when the world status updates. The staff holder in the Player artwork now appears without a cape.

## Version 1.0.0, build 205 (published 2026-12-04)

**Kingsland 1.0.00**

Kingsland 1.0.0, the 1.0.00 release candidate: the world of Asheron's Call 2: Fallen Kings for the installed 2002 game, played online through www.mod-ac2.net. The last release checks (a four-hour soak with four players and one-click Play from a cold start) are under way; it is labelled 1.0.00 when they pass. Kingsland came back by itself after the host PC's Windows restart. In this release: levels up to 50 (the game's own content), and the 42 quests written for higher levels open at 50; creatures a quarter softer; Remastery Grade 10 with the grass and flowers drawn far out and even grassland; the Player's Remastery list (Off, or Grades 1 to 10); the game's own quest windows; all three forts; dynamic weather in World Craft; and Kingsland checked every five minutes from outside at www.mod-ac2.net/uptime. The monthly updates carry on from here, the next on 28 December.

## Version 0.9.0, build 203 (published 2026-12-04)

**Level cap 50**

The maximum level is now 50, the highest level of the game's own content (it was 150 since this morning). Experience you earn past level 50 is kept. A Game Master's @maxlevel brings a character to level 50.

## Version 0.9.0, build 202 (published 2026-12-04)

**Creatures strike a quarter softer**

In the real game a character lost to creatures of its own level (at level 10 about 33 a blow taken against 24 given). Kingsland's live balance now has creatures strike a quarter softer (0.75 of their damage, 0.7 from the update of 28 December), so a fair fight with a creature of your level is yours to win. Everything else is as in build 201.

## Version 0.9.0, build 201 (published 2026-12-04)

**Remastery Grade 10: grass to the horizon, no dark or yellow spots; Remastery on or off**

Remastery Grade 10. The game drew its blades of grass and its flowers only about 20 m around you, then flat ground: in a Grade 10 copy they now reach 7.5 times as far (the Options window's High grass distance and the game's own reach for it, in the copy's own program), and the landscape is drawn at Very High, the choice above High. The grass grounds (meadows, steppe, dry meadow, forest floor) are one even grass of the blades' own colour: no more dark green or yellow spots. The Player gets a Remastery list: Off plays your installed 2002 game itself, Grade 1 to 10 your Remastery copy at that grade (the graphics layer from Grade 6, the far grass at 10). A copy is brought to Grade 10 at your next Play. In the world: when the other player logs off with a trade open, your trade window now closes at once, and nothing changes hands.

## Version 0.8.0, build 200 (published 2026-12-04)

**Quest windows and sounds, all three forts, sturdier loot**

When a person gives you a quest, their words and the quest now open in the game's own message window, with the 2002 game's own quest sound and light; so does the reward when you hand it in, and a sign's words when you read it. Everything is still in the chat, and @windows off keeps it there. The holders of a contested territory keep earning their Kingdom Points every ten minutes, and all three forts (the Crownless Field, the Hallward Steppe and the Kingsway Crossing) can be taken and are kept across restarts. Taking loot into a full pack is refused cleanly and moves nothing, and two players reaching for the same dropped item at once can never both get it.

## Version 0.5.6, build 175 (published 2026-12-04)

**Remastery Grade 9 named in the game's Options, fairer selling, Hivekeepers fixed, dynamic weather in World Craft, the world's hour fixed, more skill debuffs**

The game's own Options window (Client > Graphics Options) now names Remastery Grade 9 on a Grade 9 copy; it still said the grade the copy was first made with. The Player puts that right at the next Play. World Craft can now give a world's game copy dynamic weather: beside the 2002 game's own midday shower and clear day it adds a morning of mist, a drizzly afternoon and a midday storm, and you choose how often each kind of day comes (Climate > Dynamic weather). The game itself picks each day's sky from that list, as it always did. The world's hour is now the hour the game shows: the 2002 calendar starts its day partway through, so the hour in the server's log and World Craft's start hour were 16 hours off (a world started at noon showed the night sky). In the world, five skills that did nothing to their target now work with the numbers in the game's own records: Leaden Weapon slows the target's blows (up to twice as slow), Tattercoat strips its armour (up to twice the damage gets through), Imbalance makes its skills cost more vigor, and Ataxia and Fling Sand lower three of its skill ratings. Three helpful skills that did nothing now work too: Clear Minds, Honed Control and Protecting the Flock raise their skill ratings for a while. Selling is fairer and the same everywhere: a vendor pays half its own price for something it sells, otherwise a quarter of the lowest price any vendor asks, otherwise 3 gold for gear and 2 more for each treasure grade (before, any gear sold on the money bag fetched 3 gold); no sale ever pays more than a vendor asks. A Tumerok Hivekeeper can now train the profession's skills beside the Hivekeeper Adept: the game's data spells the profession two ways, and the server took them for two professions.

## Version 0.5.6, build 171 (published 2026-12-04)

**World Craft Grade 1 (people, signs, quests, items, chests, land), skill movement effects, world regions**

World Craft is now Grade 1. Its 3D view draws the world's textured land, the game's own grass and scenery and its buildings, from the installed game or a Remastery copy, with the game's sounds and an ambience switch. Create places a person with a greeting or a sign with a message; players double-click to talk or read. Quests gives a placed person a hunt: the creature, how many, the minimum level, the experience, an optional item, and whether it can be repeated; it is handed in to that person. Items searches the world's item definitions by name or number, and Place item sets one on the ground for a nearby player to take. Place chest and Edit loot choose up to eight exact items for a chest (for its first opener) or for a creature's corpse (for the player who won it). Portals can be given new destinations, merchants their own stock, and areas of the world their own rules: a message on entry, an invisible wall, a safe zone, a deadly zone or a PvP area. New world and Land shape the ground: raise, lower, level, smooth, paint and restore, with the game's own terrain textures and flat, hill and valley presets, and Export cell archive writes the land to a separate copy of the game. Connection shows what the world's server is doing and checks a Server Tool world's LAN or WAN address. In the world: skills that slow, root or speed up now use the speed and acceleration values in the game's own skill records, and mining and woodcutting give materials of varying quality.

## Version 0.5.6, build 164 (published 2026-12-04)

**Inventory figure lit, Remastery Grade 9, the Server Tool's WAN check**

The figure in the Inventory window is lit again. Its six lights now each have their place in the scene and their brightness set the way the game's own lights have theirs; without that they lit nothing, and the figure was drawn black even in daylight. A Remastery copy is brought up to date at its next Play. Remastery is now Grade 9 in the Player (Get Grade 9…): the copy it makes holds the sharper textures and lighting, the rounder models and the grass and flowers on the ground, and a copy brought up to date says grade 9. The MOD-AC2Server Tool now checks a world's WAN address when the world starts, and again with Check WAN: it sends the game's own login there, as a player on the internet would, and says what the answer means: the exact router rule (the world's two UDP ports forwarded to the LAN address it listens on), whether the router offers automatic port forwarding, a PC on the network twice (wired and Wi-Fi), and that many home routers do not pass their own public address back inside, so the WAN test belongs outside the home; on the same PC or network, players join with Copy LAN. An error from an earlier attempt no longer stays on screen after a start that worked.

## Version 0.5.5, build 163 (published 2026-12-04)

**World Craft 1: Send to world, Kingsland kept to its admins**

World Craft 1 now has Send to world: the placement edits and species starts made in one world go into another, Kingsland or a world of the MOD-AC2Server Tool, after that world's own password; the same placements are replaced, new ones added, the target's own edits kept and its previous version saved, and when that world is running World Craft waits until it says the changes are live. A world opened straight from a game folder is now clearly one whose edits stay in World Craft: Update world says so and points to Send to world, since no server reads it. World Craft 1 from the site no longer opens Kingsland's server folder; Kingsland is edited only with its host install's World Craft and its admin password. World Craft 1 and the Server Tool installed from the site update to this version by themselves. The Player and the world are unchanged apart from the version.

## Version 0.5.4, build 162 (published 2026-12-03)

**World Craft 1 (3D world editor, also on the site), app updates, Server Tool address help**

World Craft is now its own program, MOD-AC2 World Craft 1, and a download of its own on this site: a 3D editor for every kind of Fallen Kings world on a PC: the worlds made in the MOD-AC2Server Tool (its new World Craft button), any server folder, and any game folder or Remastery copy, read from its own game data when nobody has hosted it yet. The world's own landscape is drawn in 3D round the camera with every prop, NPC, enemy, portal and lifestone standing on it: orbit, pan, zoom, fly with WASD or look straight down, and move, turn and size placements over the ground with grid snapping and axis locks. An outliner finds anything by kind, landblock or name and hides, locks or groups it; the asset browser places any kind the world has, and prefabs put down saved groups. Enemies get a respawn time beside their level, health, damage, aggression range and tether; NPCs get their own conversation pages; a spawner makes camps and herds, an area tool clears a place, and a density view shows where a world is crowded. Update world saves and waits until the running world says your changes are live. Each world has its own admin account and password, registered the first time it is opened; Kingsland is edited only by its admins. World Craft 1 and the Server Tool now update themselves from this site: Update appears when a newer one is published, and the download is checked before it replaces anything. The Server Tool also moves this PC's own network address from the WAN field to LAN IPv4 when it is typed there, cleans pasted hostnames and explains why a private, provider-shared or Cloudflare-proxied address cannot be used. The Player is unchanged apart from its version.

## Version 0.5.3, build 159 (published 2026-12-03)

**World and Player update (2002 item properties, crafting mutations, Cragstone cleared, Direct Servers)**

Treasure and crafting now use the 2002 game's own item properties, read from its data. Graded treasure (Sturdy and up) carries one property named in the game's words, such as a Fine Leather Jerkin of Durability (+1-3% armour) up to of Imperviousness (+10-12%); weapons get damage (of Flesh-Ripping up to of Soul-Rending, +12-14%), speed (of Balance up to of Alacrity) or vigor savings (of Plate up to of Ether). Every crafted weapon, shield and piece of armour now carries its 2002 recipe's own mutation at the recipe's quality, and a craft that comes out better also gets that recipe's Fortification or Bloodthirst bonus for three and a half days. Examining an item shows its property. Cragstone is cleared of the last junk props around the whole town (the Tyrant hearts, rings, talisman and fork lying on the ground, and one more Altar of Turmoil); its people, portals and obelisks stay. The retail hunt Wasp Bane is now offered, with Red Soldier Wasps standing in for the green wasps this world never had, and every recipe can be made: Cloud Tyrant Blood falls from any Tyrant and Slithis Scales from Thornlings. The Player gains Direct Servers: paste the address of a world someone hosts (such as 192.168.1.20:9000), give your game account name and select Join server; Save server keeps it in Saved servers on this PC. Such worlds are made with the new MOD-AC2Server Tool, a separate download for hosting your own Fallen Kings world on one PC, a LAN or the internet, with a guided Typical Creation or a one-page Moderate Creation, saved worlds and character backups. The world changes take effect after the live host is restarted onto this build.

## Version 0.5.2, build 157 (published 2026-12-03)

**World update (trade window amounts, attuned gear, full packs)**

The game's own trade window now trades what was offered: offer 4 of 10 Iron and 4 change hands while 6 stay with you (before, the whole stack went). Only stacks of materials can be offered in part, and if an offered stack shrinks before both accept, the trade is not made and nothing moves. Attuned gear (your starting weapon, the Hollow Crown and once-only quest rewards) can no longer be dropped on the ground or sold on the money bag; the money bag still sells anything else for 3 gold wherever you are. @take now refuses when your pack is full instead of overfilling it. Crafted items keep their maker, recipe and quality through the pack, the ground, a sale and a relog, and Death Sigils protect one death each after a relog; both were checked again. The world changes take effect after the live host is restarted onto this build.

## Version 0.5.1, build 156 (published 2026-12-03)

**World and Player update (gathering, survey and safe quest rewards)**

Woodcutting is now its own crafting vocation: @chop and the Lumber Camp give it 10 CXP for each successful swing, as mining gives Mining and butchery gives Butchery, all separate from combat experience and skill credits (@vocations shows them). The new @survey [NAME] lists the five nearest resource sites within 250 m with their material and the uses left; a used-up site refills ten minutes after its last harvest. When two players work a site's last use only one is rewarded, and a portal, recall, teleport, death or logout cancels a swing in progress. @extract keeps the item unless both kinds of mote fit in the pack. A quest hand-in now saves its reward, completion, journal entry, patron share and Kingdom Points at once, so it cannot pay twice after a disconnect or a server restart. Failed crafts (missing materials or gold, a full pack, a recipe sent after leaving the workbench, a repeated click) were checked again and leave the pack unchanged. These are Kingsland rules, not recovered retail formulas; the world changes take effect after the live host is restarted onto this build.

## Version 0.5.1, build 155 (published 2026-12-03)

**Player update (interrupted download cleanup)**

An interrupted Player update now removes its partial archive while leaving the working installation and saved account setup untouched. Build 155 was checked for interrupted downloads, bad package hashes, failed replacement rollback, saved-profile preservation and the windowed/update-button paths.

## Version 0.5.1, build 154 (published 2026-12-03)

**World and Player update (retail starter weapons and Arwic NPC cleanup)**

New characters receive one native installed 2002 starter weapon bonded to the owner: Humans receive a bow, sword or staff; Lugians and Tumeroks receive their installed starter sword. Kingsland's Holy/Unholy offer names are not used for starter gear. Amekin is removed from world placement and the armsmonger roster. No retail formula is inferred or added. These host-world changes take effect after the live host is restarted onto the new build.

## Version 0.5.1, build 152 (published 2026-12-03)

**World and Player update (version 0.5.1 and Grade 9 ground cover)**

The cumulative build number advances to 152 and the release version to 0.5.1 across the launcher, server, Player, Remaster tool and packages. The Grade 9 ground-cover remastery remains based on native 2002 terrain textures; its vegetation is visual texture work, not recovered retail formulas or new gameplay effects. A build-152 retail-client check is recorded with the release evidence.

## Version 0.5.0, build 151 (published 2026-12-03)

**Player and tool update (Remastery verification)**

Grade 5 Remastery builds now record the deliberate GUN-banner change in the archive manifest, so verification can distinguish the intended interface edit from unrelated retail archive records. Build 151 contains no new gameplay rules. Real-client Grade 4 and Grade 5 scenery and portal-hall checks are recorded in the 1.0.00 checklist; the longer visual-quality and frame-rate review remains open.

## Version 0.5.0, build 150 (published 2026-12-03)

**World and Player update (Arwic start and retail guidance)**

Removed the Kingsland-authored camp of three level-1 Drudge Outcasts from 140 metres northwest of Arwic's first spawn; the installed 2002 client confirmed no Drudges within 160 metres on the build 150 candidate. The NPC crafting lesson now distinguishes the installed retail Craft tab from Kingsland's forge bench and experience rules. The Player directs friends-list use to Messenger because the retail client has no native friends list.

## Version 0.5.0, build 146 (published 2026-12-03)

**World update (three-part story journal progress)**

Three-part story quests now advance the client journal through each phase and reach phase 3/3 after the final part. Emerald Obelisk hand-ins correctly show all three parts complete before the final return to the Explorer; duplicate story updates from shared givers are removed.

## Version 0.5.0, build 145 (published 2026-12-03)

**World update (retail-like level-up and no hunger or thirst system)**

The level-up burst, a minute of light motes and the victory cheer remain, and the extra victory dance is removed. Hunger and thirst decay, warnings, combat and regeneration penalties, the @hunger command and Examine rows are removed; old saved values are ignored. The Water Flask, which only restored thirst, is no longer sold. Healing and vigor consumables continue to work, and meals keep their out-of-combat recovery.

## Version 0.5.0, build 144 (published 2026-12-03)

**World update (vault shard approach and movement)**

Approaching a vault story shard no longer starts its cutscene automatically. The shard appears as you enter the room, and using it starts the vision; this prevents an arrival or movement from interrupting play with an unexpected scene. The first use still grants its story reward, and using it again does not grant a second reward.

## Version 0.5.0, build 143 (published 2026-12-03)

**World and Player update (0.5.00: harmful creature spells, curse vulnerabilities, rules freeze, and Player artwork)**

Version 0.5.00 (0.5.0 build 143): harmful effects from creature casters (Gurog Warlocks now apply Flame Bolt's burning over time when their spell lands, Sorcerers apply their natural-armor curse, capped against chained stuns with a 4-second maximum and 6 seconds of immunity, and refreshing instead of stacking). Fixed Combat_DamageMod (0x301F5) scaling on skills and applied NaturalArmor (0x40125) vulnerability debuffs to creatures. Documented Kingsland's 1.0.00 scope freeze and rules in KINGSLAND-RULES.md. Updated the MOD-AC2S Player header and background imagery to show a player raising a glowing staff into the light of Kingsland.

## Version 0.4.98, build 139 (published 2026-12-03)

**Player update (Remastery Grade 9: the ground cover)**

Remastery Grade 9, the ground cover (your "the far away area where there is invisible grass, populate these areas with grass and flowers that are already around the lands", "add flowers everywhere also, weeds, shrubs, dead grass, grain, vines, thorn bushes" and your list of fantasy grasses). The game draws its clumps of grass and flowers only within a short distance of you, and no setting or file moves that edge (the Frill Distance was already High; the game's frill options, its vegetation table and the terrain's colour distance were all tried and the edge stayed), so beyond it the ground showed a dark mossy texture: the bare patches at Arwic's slopes. The ground textures themselves are now repainted as the meadow that stands nearer: 25 of the world's ground textures, every mip level rebuilt (the far ground is drawn from the small ones), with blades, flowers, weeds, dead grass, grain, shrubs, vines and thorn bushes painted on them, so the grass carries on to the horizon. The fantasy grasses are the look of their own ground: Whisper-Reed, Copper-Mane, Slick-Blade and Ember-Tuft on the dry steppe; Lantern-Sedge, Shadow-Moss and Gloom-Fescue on the dark forest and glade ground; Iron-Bristle and Glass-Stalk on highland stone; Frost-Braid on snow; Leech-Grass, Cradle-Rush and Mire-Tangle on swamp ground; Chrono-Wheat and Mirror-Blade on the anomalous purple ground. Only how the ground looks: nothing whistles, slips, burns or lights the night, and the shrubs, vines and thorn bushes are painted flat, not standing plants (the standing ferns, flowers and bushes are the game's own, as before). A Remastery copy is brought up by the Player and the launcher at the next Play (the step's version is 8, about 10 seconds); MODAC2_NO_MEADOW=1 keeps the old ground. This is a Player update: the world needs no restart.

## Version 0.4.95, build 136 (2026-12-03)

**World and Player update (the Messenger and friends list)**

The Messenger and the friends list, in the Player (your "build the messenger and friends list", "like MSN Gaming Network"): the Player has a Messenger button, and its window lists your friends (other accounts of Kingsland) with whether each is offline, online (their Messenger is open) or in the game, lets you add a friend by account name and remove one, and sends messages to any account, in the game or not and signed in or not. A message sent to someone who is away waits on the host and arrives in their Messenger when they next open it; one for someone online arrives at once, the window's taskbar button flashes when it comes in behind another window, and what was said is kept in a file on your PC. You can use it before the game is started and while it is played. Friends and waiting messages are kept by the host per account (social.json), so they follow your account to any PC; the in-game @friends list of characters is separate. Not yet: blocking an account, and showing a message inside the game's own chat (it arrives in the Messenger window, which stays open beside the game). The world needs the restart (the bridge hosts the Messenger); the Player updates by itself.

## Version 0.4.97, build 138 (published 2026-12-03)

**Allegiance presence, XP up, and Player connection status**

Social > Allegiance shows saved relationships when the other player is offline. The panel updates as members sign in and out, and XP up tracks experience credited to the patron, including while the patron is offline. The Player displays the world status and online count before you sign in.

## Version 0.4.96, build 137 (published 2026-12-03)

**Loading, Allegiance, and Game Master support**

The host sends character selection as soon as the client is ready. The Launcher and Player stop scanning game archives during startup. Social > Allegiance shows your patron, monarch and vassals as soon as an oath is accepted and when you sign in again. Hover over Messenger for Game Master help. Send questions and reports to the Kingsland account Muda.

## Version 0.4.94, build 135 (published 2026-12-03)

**World and Player update (quest titles fit the Quest window; the Arwic start cleared; allegiance in the game's own window; the patch notes in the Player)**

Quest titles now fit the game's Quest window: it cut a title that was too wide from its left end ("stroy the Tanglefoot Vermin" for "Destroy the Tanglefoot Vermin"), so every quest's title is measured in the window's type and shortened to fit ("Destroy Tanglefoot Vermin": a stand-in note goes first, then the small words, then what comes before a colon, then three dots), and the full title is the first line of the quest's text. GM mode has @maxlevel, for Game Masters only: it brings the character to level 150, the retail maximum. The Arwic start area is left clear: Mijeeko and her Drudge Spellcurr quest are gone, the lifestone added down the slope is gone (characters bound there are bound beside the nearest one left), and the Crafting Hall's four Hall Forges, the Acid Spring and Lumber Camp by it, and the Communal Forge beside the start's vendors are not built, and the Gurog High Shaman, the Chief Mudlurk and eleven plain residents (Master, Foreman, Red, Vendor 20 and others) who stood about the first spawn are gone (content/start-area.json; the forges of the other towns and everyone who gives or takes a quest stay). Allegiance: the game's own Allegiance window now swears an oath, and the patron gets the game's own Accept and Decline dialog; accept, decline and break work from it as @swear, @patron and @break do (an oath may be offered from 30 m, not 10). The patch notes moved from the site to the Player: when a new Player version first runs, a "What's new" window lists the patches since the version that PC last saw, and writes them to patch-log.txt in the Player's data folder; the website's admin-only patch notes page and its sign-in are removed, and the site lists "What to do" (reach level 150, do quests, create your own server, soon). The Player's header carries a picture from the game, a male Human with a sword high above the mountains. The Player shows how many players are online beside the world's name (the site's status now carries the count from the host's bridge, and it asks again each minute). Also: a quest audit for the host (MODAC2_QUEST_AUDIT=file.tsv writes every quest with where its people and creatures stand and what is wrong with it). This is a world and Player update: the world needs the restart.

## Version 0.4.93, build 134 (published 2026-12-02)

**World and Player update (the 2002 game restored: vitals, no attributes, kingdoms from level 10; Remastery Grade 8: the models)**

Remastery Grade 8: the models. In a Remastery copy of the game, the smooth low-polygon models (about 1,400 of the game's creatures, people, rocks and trees) are cut once more, so a limb or a boulder is rounder against the sky and in the light; models that are flat or hard-edged (huts, walls, crates, the cards a tree's leaves are drawn on, helmets) are left as they were, no point of the old models moves, and a creature moves as before. Only the nearest level of detail is cut; distant models are as in 2002. The Player does it by itself at Play for a copy made earlier (the first time takes a minute: the copy's game data is written again and grows by about 120 MB); your installed game is never touched. Not changed: the ground, the mountains and the sky (the ground is the game's own mesh and must agree with the world) and no new creatures. The cloth hat of 0.4.92 is taken out again: the 2002 game has no hat model for it, so it is drawn as in 2002 (nothing on the head). The game is also brought back to 2002 where Kingsland had added to it (your "if the 2002 version did not have attributes, disable ..."): there are no attributes (the 2002 game has none), a character and a creature have the 2002 game's own health and vigor (100 and 100 at level 1) instead of Kingsland's low-point numbers (10 and 25), the starting weapon does what the 2002 weapon does, and a kingdom is joined from level 10 again (the 2002 text: "You must be at least level 10 to join a Kingdom"). A character saved with the old numbers is brought to the game's own once, when it next enters. The host can turn the attributes and the low-point curve back on (MODAC2_ATTRIBUTES=1, MODAC2_KINGSLAND_SCALE=1). This is a world and Player update: the world needs the restart to apply the vitals and to stop sending the hat.

## Version 0.4.92, build 132 (published 2026-12-02)

**World and Player update (visual polish)**

Visual polish. The starter Cloth Hat is now a headpiece of its own, so it shows on your head when worn (it showed nothing before): the Remastery copies get its model, and the Player adds it to your game copy by itself when you press Play, so a copy made by an earlier release is brought up to date without the launcher. A game copy without the headpiece is sent the body without a hat, never a crash. Item pictures: the gathering tools, crucibles, vials, axes, clubs, daggers, rings, kite shields and the game's plain armour no longer draw the game's question mark; each is lent the picture of an item that looks like it from the game's own data, and every piece of the armoury (helms, pauldrons, breastplates, leggings, boots, gauntlets, swords, shields) has the picture of its slot. The crafting window's six tabs have a picture each (a sword, a breastplate, a robe, a ring, a vial, a pickaxe). This is a world and Player update: the world needs the restart to offer the new pictures and the hat.

## Version 0.4.91, build 131 (published 2026-12-02)

**World and Player update (the crafting window)**

A crafting window. Double-click a forge (the Communal Forge beside each town vendor, or a forge in Arwic's Crafting Hall), or type @bench beside one, and the forge's recipes open in the game's square window, as a vendor's wares do: six tabs in the first two rows (Weapons, Armour, Tailoring, Jewelry, Alchemy, Tools), then the open tab's recipes that are open to your level, the ones you can make right now first, each with the picture of what it makes, its ingredients and its gold. Double-click a recipe to craft it (the same rolls, forge bonus and mastery as @craft, and the window is made again with what is left in your pack); double-click a tab to open it, and the open tab again to turn to its next page. Examining a place says more: the ingredients, what it produces, your chance to fail and your practice. The window closes when you walk away from the forge or travel. The forges are now containers to the game (a chest's kind, still drawn as a forge), because the game opens its square window only on containers. This is a world update: the world needs the restart to offer it.

## Version 0.4.90, build 130 (published 2026-12-02)

**Player update and Grade 7 layer pack (the world keeps running build 129; the site offers Player 0.4.90 build 130)**

Remastery Grade 7 from the Player. The Player has a Get Grade 7 button: it makes a Grade 7 copy of the player's own installed game on the player's PC (the textures enlarged, the lighting and the title page set, about 5 minutes and about 3 GB free), and points the Player at it. The site publishes only what may be given away: the Player, with the remastering tool beside it, and a small graphics layer pack (about 2 MB: the d3d8to9 wrapper, ReShade, the SweetFX/CAS shaders, the settings and the licences, each from its own licence) with its manifest grade7-layer.json. None of the game is on the site (about 1.8 GB of the Grade 7 folder is Microsoft's and Turbine's game data). The five qUINT shaders, UIMask.fx and ReShadeUI.fxh have no licence that allows giving them away, so the Player fetches those from their authors' own repositories at pinned commits, each checked against a pinned SHA-256, as ReShade's own installer does. The pack, every download and the finished copy are checked before anything is used or moved into place; a failed build leaves nothing behind, and the installed game is never touched. The world keeps running build 129.

## Version 0.4.89, build 129 (published 2026-12-02)

**Kingsland update: Networking grade 4 (other players' jumps are seen, zoning in steps) (the world restarts on build 129)**

Networking grade 4. Other players' jumps are seen. A jump a game reports (the position pack's jump flag and its velocity, which the world used to throw away: every other player was told "on the ground") is now told to every player who sees them, and the reports that follow in the air say so, so the other game draws the jump. This was found by recording what the real game sends when it jumps (Space, and W with Space: a pack at the jump with the velocity, then one every 200 ms along the arc) and playing those packs to a second real game, which draws the jump. The first jump a player makes after the other game was first shown them, or after a teleport in its view, used to be dropped: the other game's copy of them has to be told where it stands for a moment first, and a real game sends nothing while it stands. So a player just seen is now told where they stand six times in the first seconds (a quarter second apart); after that the first jump is drawn too. Emotes were already told to those who see them (the real game draws an emote's pose). Zoning: the scene is made nearest first, 16 objects at a time, a tenth of a second apart, and taken away in steps of 24, instead of up to 256 objects in one burst on arrival and as many destroyed in one burst five seconds later, which the game builds and takes down in one frame, the stall a slower PC feels as a freeze. The host's network command says what grade 4 does. For research, MODAC2_POSITION_TRACE=600 logs the position packs a game sends and MODAC2_SCENE_STEP=n sets the step.

## Version 0.4.88, build 128 (published 2026-12-02)

**Kingsland update: players see each other walk, the Player's Update button, the Obelisk Ancestor Heads (the world restarts on build 128)**

Players see each other walk. The two-laptop test of 2 December (both in Arwic, neither saw the other move) found the fault in the server: the steps of one player were told to the other's game with one and the same position stamp, and the game ignores a position that is not newer than the last it has for that player, so each stood, to the other, where they were first seen. Every move the server passes on now takes the next stamp (the host's teleports too), and the game's own "I do not have this object" request is answered in the world and logged. Checked in the real game: a second player walks past the first and is drawn running past, where build 127 drew them standing still. The MOD-AC2S Player has an Update button at the top right of its window: it asks www.mod-ac2.net for the newest Player when you ask, downloads it, checks its size, SHA-256 and version, puts it in place and starts it, or says that this is the newest; it never replaces the Player while the game plays through it. The Obelisk Ancestor Heads: the game's own map marks an "Obelisk Ancestor Head (Quest, Level 2+)" at 46.0N 7.9W in Arwic, 45.7N 14.7W in Esper and 44.1N 11.5E in Lost Wish, and the monument (whose own text says "Use this to receive a quest") had no place in the world. They stand there now, drawn in the real game, and give the three Obelisk Searches with the Explorers. The first step of each search now says where the Ruby Obelisk stands and how to get there: it is not in the town but at the outpost the ringway reaches (Arwic's portal at 45.5N 7.5W to the Northern Outpost, 46.9N 0.2W, about 50 metres west of the obelisk; Esper's from Millstone, Lost Wish's from Kehan). The host's launcher and this PC's Player now use the Grade 7 client.

## Version 0.4.87, build 127 (published 2026-12-02)

**Kingsland wiki-quests update, third round (the world restarts on build 127)**

Wiki quests, third round: 46 more quests (109 more journal entries) of the 2002 game restored from the old guides, in Kingsland's own words, so the wiki now adds 150 quests (304 journal entries), 55 people with words of their own, 51 objective points and 17 people moved to where the guides have them. The ruins of Baishi (the Restless Spirit, the basement and its Forsaken Chest) and Yanshi (the Burun High Shaman and his cache), the Sieve of Asshmak, Ero-Bal Purification at the Shrine of Ezheret, Stubby's Find My Idiot Son (a chain of hints across Linvak, from Ondekodo to Whitebay, Cragstone and Gurokora) and Dairy Heir (the three sick dillos of the farm). Hakata's Temple of Roots (Into the Depths, Deep Roots, Placate the Moarsmen), Rakani (the First Hivekeeper's Journal, the Exultant Sting, and Shenua the Cunning, who sends you to the Atolu Geyser, Shi Kahuawa and Subchieftain Gruu), Kanten's last three errands in Cavendo (Strike Up the Band, Dye Another Day, Stealth and Speed with the Drudge Recluse) and There's Something About Lahry. Knorr: Jethric's Outpost (Release Uncle Finiel, Save the Farm), the Aerie's Lost Ithkanda, Greenstone's Kill the Chromu Sclavus, the Skyport's Map Quest (five caches across Knorr) and Siege Stores (the seed, the dirt patch, Tretna Byer's windmill at Yaosenji), Yaosenji's hunts of Skyport Controllers and Iridescent Piercers (the givers of the village's hunts now stand in it), and the Realaidain Estate (Trace the Bounds with its six defense portals, Crypt Keys, Aldemon's Slaughterfest and Crypt Keys II). Then Arramora's Orulaan (Menaluc's Alms Giving, the Disciple's Sentience Lost and Torment) and Vargil's Sword of the Doomed Hero, Rashan's Last Word, the wandering folk's Rescue the Folk (three stranded wanderers in the far north) and Golden Bean, Stubby's Get Buzzed!, Mikaci's Skull and Skeleton Totems in Drudgerton, Komeua's Fetch Dried Flowers, and more of Knorr's settlements: Jethric's Outpost (In the Name of Science, Magma Golem Madness, Smash the Coral Golems, Investigate Vothardun), Fort Strathelar's Anguish Felsisters, the Aerie's Sorrow Thralls and Felsister Dora's Deadly Duffle. Two corrections: the starter courier route (Teltawa, Harald, Thorsten, then Orven and back) no longer ends at Polauri, whom build 125 had moved to Hakata with his quests, and Maera Torvaeya, who gives the first hunt For the Kingdoms' Peace near Arwic, stays there (her Knorr hunt is given where she stands). Experience the guides give as a percentage is that percentage of the 2002 level table's step at the quest's level (the guides' own caps agree with it). 58 of the hunts are for creatures the 2002 data lacks: a kind of similar level that the world has in numbers stands in, and the quest's title says so. Restored from the guides: 154 of 391; already in the world 78; the 159 left need crafting, mining, use-an-item or raid mechanics, creatures or people the 2002 data lacks, or have no walkthrough: tools\WikiQuests\COVERAGE.md says which and why.

## Version 0.4.86, build 126 (published 2026-12-02)

**Kingsland wiki-quests update, second round (the world restarts on build 126)**

Wiki quests, second round: 61 more quests (97 more journal entries) of the 2002 game restored from the old guides, in Kingsland's own words, so the wiki now adds 104 quests (195 journal entries), 38 people with words of their own, 21 objective points and 8 person moved to where the guides have them. The Olvidan Family Farm in the Stoneshadow Plains (Pumping Iron, Follow the Bouncing Ball, Green Thumb, Herd Rescue, Land Claim, White Wedding, Wild Hare, Dillo Rancher): errands among the family, the peddler and the clerk of Linvak Tukal, the toy ball, the blighted plant, the burnt bookshelf, the buried ring and the lop-eared rabbit on the farm. Drudgerton (To Drudgerton, Job Offer, Warding off Evil, the New Drudge Republic Gauntlet, Releasing the Cloudburst, Banderling Trounce (2) and (3), Drudgermancy, Slay Vuldor and the Gray Flayer). The ruins of the Tou-Tou (The Ruins of Hebian-To and of Lin, with their Restless Spirits and chests), Journey to Linvak, Shinoko's Fast Food, Mystic Rituals, the Moarsman Fin Soup and Wiggles' three lucky charms in Shoushi. Cavendo: Kanten's Glyph Swap (it pays the Prosper Glyph), Attack Preparation and You've Got to Be Kidding. Knorr: the journeys between the Expeditionary Force's posts (Jethric's Outpost, Greenstone, the Aerie, Fort Strathelar), Greenstone's five hunts of a unique with a chest each, the Aerie's hunts, the Skyport's Nevril's Revenge and Cunning Kallikan, Blood Feud and the Ramparts' and Gardens' hunts. Arramora's Slay quests (Rymeras, Uran the Black, Veran, the Demented Warath, the Shattered Golem). 31 of the hunts are for creatures the 2002 data lacks (olthoi swarms, takeru, golems, felsisters, grievvers and the like): a kind of similar level that the world has in numbers stands in, and the quest's title says so, as the game's own hunts without creatures have done since 0.4.41. A person who sends you on (Matto of the farm) now gives the next leg of a chain before another quest of his own. Every wiki quest keeps its id for good (a family's slot), so a later build never moves what a player has done. Restored from the guides: 104 of 391; already in the world 78; the 209 left need crafting, mining, use-an-item or raid mechanics, creatures or people the 2002 data lacks, or have no walkthrough: tools\WikiQuests\COVERAGE.md says which and why.

## Version 0.4.85, build 125 (published 2026-12-02)

**Kingsland wiki-quests update (the world restarts on build 125)**

Wiki quests: 43 more quests of the 2002 game (98 journal entries) restored from the old guides, in Kingsland's own words, with the people and objective points they need. Arwic's first hunts (Destroy the Tanglefoot Vermin, Exterminate the Green Phyntos Wasps, Put Down the Carrion Shreth) and Kanten's Beetle Hunt and Gambling Debt, an errand to Orven that comes round every two hours. The Drudge folk of Shoushi in the Prosper Marches stand where the guides put them (Jlorryen, Stretch, Deago, Gormery, Captain Corn, King Corn and his son, Top Secret Agent Rivet and his four agents, Scritch and Scratch) with their quests: A Calamity of Crones, Craven Scraven, Thornling Rumble, Reaper Madness, Holy Skyterror, The Mistress of Madness, Moonshiner's Hitch, The Bootlegger, Top Secret Drudge Reconnaissance and the Drudge Manifesto Delivery. The twelve tombs of Lake Artefon stand at the guides' coordinates for Tombs of Artefon and Sepulchurs of Artefon (each tomb shows the way to the next), and Vorgas of Millstone asks for Slay Thanos. In Omishan: Zu (Mimbu Negotiations, Purification by way of Ikeras and the Deru Tree, Ero-Bal Remains, Kill the Keerik, Revoke the Rea-Bal), Hakata (Burun Interdiction, Burun Orders, Moarsman Mania, Ancient Amulet, Rout the Serene Moarsmen, Release the Awaro-bal, Crush the Burun Immortals, Cull the Mucor), the burial mound of Unaro, the Sclavus Hierophant's Cabals, Akhri's egg hunts, and Rakani and Ankoro (Punish the Glissna Nefane, Who's the Bravest Warrior, Improve the Honey Crop, Ranger's Best Friend, Slay the Shrethwarden); in Drudgerton and the wilds of Knorr, Appeasing the Dead, Banderling Trounce and Slay the Banderling Berserkers. 22 people are added where the guides have them (each with words of their own), 14 objective points are placed, and Polauri is moved from the gathering at Arwic to Hakata. Each quest's level, experience and repeat time are the guides'; gold, recipes, mounts and buffs are not paid. Quests that need crafting, mining or raid mechanics, or creatures the 2002 data lacks, are listed with their reason in tools\WikiQuests\COVERAGE.md and follow in later builds. A chain of errands can now repeat when it has a repeat time, and a story of errands gives one leg at a time, so it does not fill the twelve places of the quest log.

## Version 0.4.84, build 124 (published 2026-12-02)

**Kingsland networking update, the Cauldron of Tanacha and Player build (the world restarts on build 124)**

Networking grade 3, Account grade 3, and the Cauldron of Tanacha. Players on the host's own network now join directly (the bridge listens on the local network and answers a broadcast) and no longer go out to Cloudflare and back, as every player did on 1 December, the host's own PC included. A player's moves reach the others as they arrive (a median of 43 ms before, 0.2 ms now in the replay: they waited for the server's 50 ms beat), acknowledgements go every half second (every two before), and what one player's turn queued for another leaves in the same beat. The latency to the world shows in the game window's caption (LAN 3 ms, or 34 ms through the site). A dropped connection (Wi-Fi, a restarted tunnel) comes back by itself within 30 seconds and the game goes on where it was, the first connection is tried three times, and up to 32 players can join through the bridge (8 before). A fellowship invitation opens the game's own Yes / No dialog, seen in the real game (it was only a line in the chat telling the invited player to type @accept). The host's new network command lists each connection, and tools\Allow-LanPlay.ps1 opens the firewall for the LAN players. A refused join now always says why: before, a lockout or a ban could show only "The host did not answer the sign-in" (34 of 40 refusals in a stress run), because the host closed the connection before the player had read the answer; now all 40 arrive. A player can now change their own password in the Player (Change password, with the PIN): the world checks the current password first and keeps only a check value of the new one; the host's Password reset stays for a forgotten password. The Cauldron of Tanacha stands at 29.9N, 20.2E, with the Mad Crone creatures of its valley (Eshek, the Barbed One, scraven, grutts, reedsharks, beetles, armoredillos, shreth). The Broth of Tanacha asks for one of each of the game's own ingredients (Shear Beetle Flesh, Carrion Shreth Blood, Reedshark Elder Tendon, Fierce Sandy Armoredillo Scale, Hamekh Scraven Oil) and its reward is a Broth of Tanacha to drink.

## Version 0.4.83, build 123 (published 2026-12-01)

**Kingsland quest content and Player build**

The regional quest update places 21 NPCs and objectives across Osteth, Omishan and Linvak and adds five local dungeon entrances in Osteth. The Warder chain includes vault glyph rewards, Rashan's Revenge awards the Drudgebane Sword, and the Shoushi shrines support The Three Doctrines. New Kingsland patrols and supply runs cover Omishan and Linvak.

## Version 0.4.82, build 122 (2026-12-02)

**Kingsland world update and Player download (the world restarts on build 122)**

Torches in the deep places and floors checked in the real game. Two Standing Torches burn beside every dungeon's way in and beside its warden's chest, drawn upright with their flame. Every dungeon's arrival and warden were put to the game's own physics (166 places): a body now settles where the data says in 159 of them, and the Drudge Hideout's arrival, six metres over its floor, is moved to where the game settles it. The Drudge Shrine of Transcendence is left out again because its rooms' floors in the data are far from the game's. 13 more dungeons carry the names of your places by theme (the Banderling Hold, the Frozen Ravine, the Heart of Cacophos, the Aun Tanua Fortress, the Water Temple, the Scraven Dungeon and more: these names are guesses), and the Mucor Mushroom Grotto, the Darkenfowl Pens, the Underground Tunnels, Lahry's Garden, the Isle of Tears Dungeon and others hold creatures. 82 dungeons now have a portal in the portal hall (43 before). The Beginner's Manual tells about the Torch each character carries.

## Version 0.4.81, build 121 (published 2026-12-01)

**Kingsland world update and Player download (the world runs build 121)**

The deep places restored: 40 of the 2002 dungeons the captures never filled get their creatures, wardens, portals and exits (Silent City, Mage Academy, Heart of Darkness and its four dungeons, the Artefon Catacombs, the Underground Drudge City, the Wasp Hive, the Crone Laboratories and more), twelve more are named for what lives in them (the Vermin Nest, the Cragstone Excavation, the Ossuary, the Toad Keep, the Burun Clutch...); the world now has 83 dungeons with a portal (was 43); the Hovel and the new dungeons' creatures and arrivals stand on the caves' real floors, not on the rock above. Dungeons are dark, so a dungeon hands over the game's own Torch and holds it in a free hand, @torch does it anywhere, and every new character starts with a Torch. Corpses no longer drop Initiate Moccasins: pyreal gold in their place. Cragstone is cleared of its Teaching Stones, Altars, mines and barrels. The game no longer crashes when it is closed (the craft registry message that caused it is no longer sent; the Craft tab is filled by the per-recipe messages). The inventory figure is lit by six lights of its own (applied at Play to a Remastery copy), the Player checks the graphics layer's files at each Play and says when Windows Defender took one, and Remastery Grade 7 (lighting and atmosphere: build-grade7 in the bundled tool) is here. Since 0.4.79: the communal forges no longer crash the game (the portal crash), Arwic's Crafting Hall and every craft in the Craft tab, metal variants of the heavy armour sets and armour grades, kingdom stones without a level, @tp kingdom.

## Version 0.4.78, build 115 (published 2026-12-01)

**Website update (the Player download stays 0.4.78 build 115)**

The page now says that the game has been restored, compiled and created with AI (Artificial Intelligence): a note under "What it is", in the credits, and in the page's description.

## Version 0.4.78, build 115 (published 2026-12-01)

**Player download and website update**

Remastery Grade 6 (the Remastery client copy is made on each player's own PC with the bundled tool: Remaster build-grade6). It holds Grade 5's mountain, rock and portal textures and the landscape's own relief maps at full size, and on a Grade 6 copy the Player switches on the game's own Anisotropic Filtering and Cloud Shadows at Play (only ever raised). The selector in the game's options reads Remastery Grade 6. Also: the graphics layer now uses d3d8to9 and ReShade, because Windows Defender quarantined the earlier layer's D3D8.dll and the game then stopped with Could not initialize Direct3D. This release updates the download only; it does not restart or upgrade the running Kingsland world.

## Version 0.4.77, build 113 (published 2026-12-01)

**Kingsland world update and Player download (the world restarts on build 113; the site offers Player 0.4.77 build 113)**

Armor-Ethics, Kingsland's armoury. Squire swords and knight shields of five metals, each better than the last: copper, iron, silver, steel and gold (a sword +2 to +6 damage a blow; a shield +2 to +6 armour over the kite shield, and it blocks more often). Five magical squire swords, Fire Elemental, Acid, Lightning, Icy and Poison: every blow also does a fifth more as its element, told in the chat. Hauberks of every material, cloth to gold platemail; Iron, Silver, Steel and Golden Coifs, a Leather Hat, Cotton and Cloth Hoodies, a Steel Full Helmet and Leather Boots; and fifty named sets of six pieces for human men and women (Sovereign's Gilded Regalia, Ironclad Juggernaut Plate, Silverwing Griffon Armor, Lionheart Crusader, Heraldic Tourney, Oathkeeper's Bronze, Shadowweave, Nightblade, Strider's, Swashbuckler's, Duneswalker and the rest), in the colours nearest their sheets. They come from creatures (15% a kill and more at higher levels, always from wardens), treasure chests, Adventurer's Caches by wilderness camps and in dungeons, and crafting (@recipes NAME). Examining one tells its metal, element or set, in white. A shield still goes on only beside a one-handed weapon. In a Remastery copy, MOD-AC2S adds the headgear at Play, fitted to each race's head, men's and women's, and lets more daylight onto your character's shaded side, so it is no longer dark with the sun behind it; the original install shows bare heads and keeps its own light.

## Version 0.4.76, build 112 (published 2026-12-01)

**Player download and website update**

The website and the Player's automatic updater now offer Player 0.4.76 build 112. This release updates the download only; it does not restart or upgrade the running Kingsland world.

## Version 0.4.74, build 110 (published 2026-12-01)

**Kingsland world update and Player download (the world restarts on build 110; the site offers Player 0.4.74 build 110)**

Shops open in a window: double-click a vendor and its wares appear in the square window with their icons, each named with its price ("Holy Sapling Bow - Price: 5"). Take one to buy it (drag it to your pack, or double-click it); drag one of yours into the window to sell it. The window's first places are its titles, Shop, Buy, Sell and Trade, each saying what to do when the pointer rests on it, and the vendor's own word; examine Sell to see what each thing in your pack fetches. The vendor speaks and bows when you buy, and nods when you sell. Armour is drawn in its own colours instead of your starting clothes' colours. Reaching a level is celebrated: the level-up burst and chime, light motes around you for a minute, a victory cheer, and a short dance once you stand still out of the fight. The lifestone by Mijeeko now stands down the slope toward the Drudge Outcasts of his hunt (if you were bound there, you still are). Trading has the game's own window: drag something from your pack onto another player (or say @tradewith NAME) and they are asked "... wishes to trade with you. Do you accept?"; with Yes the trade window opens for you both: drag things into it, and when you both Confirm Trade they change hands, and the window stays open for more until one of you closes it. Your game no longer turns away trade, fellowship and allegiance requests by itself (its accept options were off). Your friends and family can be listed in the Social panel: say @friends panel, then open Social > Allegiance (@friends panel again shows your allegiance). For Remastery copies: Grade 5, built with the Remaster tool's build-grade5, gives the mountains, rocks and outdoor scenery stronger detail and the travel portals a new swirl in their own colours. Fixed: selecting your own character crashed the game.

## Version 0.4.73, build 109 (published 2026-11-30)

**Kingsland world update and Player download (the world restarts on build 109; the site offers Player 0.4.73 build 109)**

Creature trophies for crafting: 133 of the game's own recipes call for one (a Mimbu Scarab for a Rune Bow, Reaper Horns for an Archmage Staff), and every creature now has a 15% chance to leave a trophy of its own kind, so the four that never dropped before (Crone's Bottle, Mimbu Scarab, Moarsman Claws, Nefane Shell) can be had; @trophies says which recipes yours serve. Humanoid enemies leave their head in their corpse: hand it to a townsperson who gives hunts for experience (double-click them, or @bounty beside them). Hit one hard (a critical, or a fifth of its health in one blow) and you cut off an arm, a leg, a hand or the abdomen. Sell heads, parts and trophies to any vendor (@sell parts with its shop open), or roast the parts into Roasted Meat that feeds you (@cook). Treasure chests: the game's own Tier 1 to Tier 8 chests now stand beside every dungeon's warden and every vault's shard (63 in all), their tier by the dungeon's level. Open one for pyreals and two to four pieces of treasure in its grade; it fills again 30 minutes after it is opened. The Examine panel's text is white on a bolder font now (it showed red); @examinestyle 1 to 4 tries the others.

## Version 0.4.72, build 108 (published 2026-11-30)

**Kingsland world update and Player download (the world restarts on build 108; the site offers Player 0.4.72 build 108)**

Fixed: a character wearing the Hollow Crown could not be drawn by a game made from the original install (not a Remastery copy): the selection screen showed a square where the character stands, and the world a wrong body. The crown's look now shows only when it is worn on the head, and a game that lacks its look is never sent it again (the server notices the first time the game asks for it, and sends the character list again at once). Fixed: with more than 42 items in your pack, courier parcels, quest rewards and taking off worn items were refused; the whole 250 now counts everywhere.

## Version 0.4.71, build 107 (published 2026-11-30)

**Kingsland world update and Player download (the world restarts on build 107; the site offers Player 0.4.71 build 107)**

Hunger and thirst: eat and drink every few hours of play (hunger lasts about 4 hours, thirst 3). Cabbages, Bread Loaves and Traveller's Rations feed you; a new Water Flask (1 gold) or any draught quenches thirst. Starving or parched, your blows are a quarter weaker and your health or vigor comes back slowly; @hunger tells you where you stand, and so does your Examine panel. Every starting item has its own icon in your pack: the Healing and Vigor Draughts, the Cabbage, the Bread Loaf and the Death Sigil no longer look the same, and neither do the other draughts, kits and rations at the vendors. The cloth hat, tunic, pantaloons, boots and gloves have their own too (the 2002 data gives all clothing one question mark, so they borrow the look of a helm, a vest, a cloth, a boot and a hand). Amekin at Arwic now opens his shop when you double-click him (he had been handed the game's own quests). And movement is freed again once your game has arrived after a respawn or a login, for the jammed movement some of you met.

## Version 0.4.70, build 106 (published 2026-11-30)

**Kingsland world update and Player download (the world restarts on build 106; the site offers Player 0.4.70 build 106)**

Play with an Xbox controller: plug it in by USB (or wirelessly) and, while the game's window is in front, the left stick walks and turns, the right stick moves the camera, the triggers step aside, A jumps, B uses, X auto-attacks, Y and LB pick foes, the D-pad fires your shortcuts (5-8 with RB held), Back opens your inventory and Start is Escape. Nothing is pressed while another window is in front. Friends and family: @family add NAME marks someone as family on your friends list, and two players who each have the other listed can speak by telepathy wherever they are (@telepathy NAME MESSAGE) and meet (@meet NAME: when the other accepts, you are drawn to their side). And everything from 0.4.69, which never went out on its own: a random start for new characters (5 to 20 maximum health and vigor, 20 to 100 experience for skills, 35 to 75 pyreal gold) with a kit (a holy or unholy bow, dagger or wand doing 1 to 2 damage, two Healing and two Vigor Draughts, a Cabbage, a Bread Loaf, a Death Sigil and a cloth outfit); the armsmongers Amekin, Moken and Azeen selling every weapon in a holy and an unholy make for 5 gold, attuned to you; eight attributes for every character, growing 5 points a level and shown when you examine someone; and a backpack that holds 250 items.

## Version 0.4.69, build 105 (2026-11-30)

**Kingsland world update and Player download (the world restarts on build 105; the site offers Player 0.4.69 build 105)**

A new start for every character made from now on: maximum health and vigor between 5 and 20 at random, 20 to 100 experience to spend on skills such as Melee Mastery, and 35 to 75 pyreal gold. Each starts with a kit: one weapon at random (a bow, a dagger or a wand for your species, in a holy or an unholy make, doing 1 to 2 damage, attuned and in hand), two Healing Draughts, two Vigor Draughts, a Cabbage, a Bread Loaf, a Death Sigil, and a cloth hat, gloves, boots, tunic and pantaloons, worn. Choose your role by buying its weapon: three armsmongers, Amekin (an old man at Arwic), Moken (in the Tumeroks' starting hall) and Azeen (at the Lugian halls), sell every kind of weapon in a holy and an unholy make for 5 gold, attuned to whoever buys it, and a bought weapon grows with you. Every character, old and new, now has eight attributes: Strength, Intellect, Wisdom, Coordination, Endurance, Speed, Will and Focus. All start at 1, and every level gives 5 points, most often to what is already your strongest. Strength, Coordination and Intellect make melee, missile and magic blows harder; Endurance and Will add health and vigor; Speed quickens your blows; Focus adds critical hits; Wisdom adds experience. Characters made before get the points of every level they have. Examine someone to see theirs, or say @attributes. Your backpack now holds 250 items (it held 42). Vendors sell Cabbages and Bread Loaves.

## Version 0.4.68, build 104 (2026-11-30)

**Kingsland world update and Player download (the world restarts on build 104; the site offers Player 0.4.68 build 104)**

Checked in the real game, end to end: the whole courier route (Teltawa, Harald, Thorsten, Polauri and back, the Courier's Token at the end), walking Wenna Thistlebrook to the slope by the Arwic Explorer, a character's whole journey (crafting boots at Harald's workbench, looting, dying with a sword and taking it back from the corpse, leaving the game and coming back), playing beside a second player (a fellowship, its chat, a trade and gold, and seeing them take up a sword and shield), every one of the 21 vault shards' visions, and a backup of the world restored and entered with a Lugian, a Tumerok and two Humans. A Remastery copy made before 0.4.66 now gets Kingsland's title page by itself when you press Play, and a creatures-only skill in the game's data can no longer be trained.

## Version 0.4.67, build 103 (published 2026-11-30)

**Kingsland world update and Player download (the world restarts on build 103; the site offers Player 0.4.67 build 103)**

Damage you can trust: the number a blow takes is the number the game tells and floats. The game's own combat lines used to say "for 0 points of damage" while your health went down; now they give the real number, the same as Kingsland's own line. And damage numbers now float over whoever is hit: the game's "show damage text" setting was never turned on by the server, so they never showed. Now it is on for everyone, and if you change it in the game's Options your choice is kept. A kill's experience is told with what you wear adds (the Hollow Crown's 5%). A new lifestone stands by Mijeeko's slope at the Arwic start, so new players have one close by. The launcher remembers the accounts you have used: pick one from Accounts, with its password saved or not. An enemy you target glows, so you can see it at night. And everything from 0.4.66, which never went out on its own: no more crash after a defeat: travelling soon after Resurrect (a teleport, a recall or a portal) while your corpse still held your gear crashed the game, and so could walking away from a creature you had looted before it came back. A shield is carried in the left hand again instead of in the sword hand, and the two hands never hold the same place. Every weapon hits within a real range, a whole number each blow (an average blow of 3 is 2-4), and examining it shows that range. And the game's loading screen after the Fallen Kings splash is now Kingsland's title page: Kingsland in gold beneath the emblem, a custom public server, made by A.S / O.C, for a few seconds before your characters appear (on a Remastery copy of the game).

## Version 0.4.65, build 97 (published 2026-11-30)

**Kingsland world update and Player download (the world restarts on build 97; the site offers Player 0.4.65 build 97)**

The Arwic Shard's vision is the game's own: Cragstone's Fall with its twelve painted pictures and its music, as the 2002 data keeps them, and its story told in subtitles the 2002 English text left empty; the same subtitles now show when the vision is replayed from the Story page. Remastery Grade 4's eye adaptation is gentler, so dark pictures stay dark instead of turning into green blotches.

## Version 0.4.64, build 96 (published 2026-11-30)

**Kingsland world update and Player download (the world restarts on build 96; the site offers Player 0.4.64 build 96)**

The vault shards' visions play in the game itself: using the Arwic Shard plays its Story scene, Cragstone's Fall, in the game's own scene player, and adds it to the Story page of the Quest panel (F8) with its circle checked, kept at every login. The shard no longer takes you to the Ruins of Old Cragstone and back.

## Version 0.4.63, build 95 (published 2026-11-30)

**Kingsland world update and Player download (the world restarts on build 95; the site offers Player 0.4.63 build 95)**

The Arwic Shard's vision appears: its light takes you, protected, to the Ruins of Old Cragstone, the city its story tells of, where the story of the rise of the Drudges and the fall of Cragstone is told; after half a minute the vision fades and you stand again before the shard.

## Version 0.4.62, build 94 (published 2026-11-30)

**Kingsland world update and Player download (the world restarts on build 94; the site offers Player 0.4.62 build 94)**

The Arwic Shard answers however you reach for it: double-click it, or attack it or use a skill on it, from up to 8 metres (the crystal is large and stands on a raised floor), or walk within 6. Your character kneels in prayer before it while its vision, Cragstone's Fall, is told in every chat tab.

## Version 0.4.61, build 93 (published 2026-11-30)

**Kingsland world update and Player download (the world restarts on build 93; the site offers Player 0.4.61 build 93)**

The Arwic Shard stands where the retail game had it: in the Arwic Vault's inner chamber beyond the Drudge Keeper, in the beam of light between the two flames. Coming near it or using it shows its vision, Cragstone's Fall, with a great reward of experience the first time. A creature on its last point of health now turns and flees, as one at 15% does.

## Version 0.4.60, build 92 (published 2026-11-30)

**Kingsland world update and Player download (the world restarts on build 92; the site offers Player 0.4.60 build 92)**

Damage is in whole numbers again: the number told, floated and taken off are the same, never less than 1. Weapons matter: each kind has its pace and damage range (a dagger quick and light, a two-handed scythe slow and heavy, bare hands half), every blow rolls within it, and examining a weapon shows its damage range and speed at your level. The world keeps a steady 50 ms beat. Game Masters do 500 damage with every attack. Each vault keeps its story shard at its far end: the Arwic Shard beyond the Arwic Vault's Elder shows Cragstone's Fall, with a great reward of experience the first time. Trained attack techniques go on the quickslot bar by themselves, and @quickslots puts back any missing. Remastery Grade 4 keeps game windows and their text sharp, and the desktop shortcut shows its insignia again.

## Version 0.4.59, build 91 (published 2026-11-30)

**Kingsland world update and Player download (the world restarts on build 91; the site offers Player 0.4.59 build 91)**

Kingsland's new power curve: a level 1 character has 10 health and 25 vigor and grows slowly, creatures follow the same curve at their level, and blows are counted to the hundredth, from 0.01 up to about 20,000 for the strongest; every blow and heal floats over its target. Admins' characters play in GM mode: ten times the health, 900 more armour, four times the defence and a million gold. The Compass is back in the top right of the screen. A Teleport window for the host: where to go, and every place teleported to saved with the named place nearest it. Guards stand outside every vault door, the Arwic Vault's included, and 615 more of retail's creatures are back. Remastery Grade 4: twice-sized relief maps, eye adaptation, a softened horizon, motion blur and colour grading, grass and flowers seen from afar, and room for the ambience. A simpler launcher that shows the server it is bound to, and a new MOD-AC2 insignia.

## Version 0.4.58, build 89 (published 2026-11-30)

**Kingsland world update and Player download (the world restarted on build 89; the site offers Player 0.4.58 build 89)**

Enemies everywhere: 3,700 more creatures camp across the open land, each of the kind and level living nearest; 845 more fill 34 quiet dungeons and vaults; the Arwic Vault, empty until now, holds 43 with an Elder warden; the Arwic Mines have their Drudge Outcasts back. The game no longer crashes after a portal, recall or resurrection taken in the middle of a fight, and after a crash you can enter again at once. Every item in the backpack shows its icon.

## Version 0.4.57, build 86-87 (published 2026-11-30)

**Kingsland world update (the world restarted on build 86, then on build 87 at 01:24)**

Creatures in dungeons now come for you through the doorways and up the stairs instead of through the walls, and never stand frozen while you fight them. Walking into a building or a cave mouth with a window open no longer crashes the game. Play no longer seems stuck at signing in. Remastery Grade 3: sharper, cleaner enlarged textures for creatures, people, props, buildings, landscape and sky, at the same memory as before. Kingsland is now hosted from its new official PC.

## Version 0.4.55 (2026-11-29)

Kingsland now runs around the clock: nothing but the host's own order stops it, and it comes back by itself within two minutes. The game now shows which server it is connected to: www.mod-ac2.net. The host can travel straight to any spot on the map by its coordinates.

## Version 0.4.54 (2026-11-29)

Creatures now visibly come at you, stalk you and run off: the game was never told their moves were new. The staff's attack button fires its 20 m bolt and the sword reaches as far as creatures strike. Kingsland is always public at www.mod-ac2.net.

## Version 0.4.53 (2026-11-29)

Creatures now hunt: they turn hostile when they see you, get angry when struck, stalk you, and flee at low health before fighting on or retreating. Every corpse opens its loot window, even an empty one. Your starting weapons and the Hollow Crown are attuned and stay with you when you die. A game crash after a recall or a resurrection is fixed.

## Version 0.4.52 (2026-11-29)

Every blow now carries its result: hits make you flinch, blocks and parries play your evade, arrows and boulders are fired. Escort quests. World objectives that all of Kingsland works on together.

## Version 0.4.51 (2026-11-29)

Equipping a weapon now puts it in your hand. Spells now carry their cast, bolt and hit effects. Resurrect frees your movement.

## Version 0.4.50 (2026-11-29)

A world audit for hosts: every town, portal and dungeon checked by the server. Three dungeon exits that led nowhere now lead back to the portal hall.

## Version 0.4.49 (2026-11-29)

No more freeze after death and Resurrect. Spells show their effect. The Drudge Spellcurr camp near Arwic is level 1.

## Version 0.4.48 (2026-11-29)

Play signs in by itself. The kill goes to whoever did the most damage, not the last hit.

## Version 0.4.47 (2026-11-29)

Casters fight from a distance. Shields block, weapons parry and counter. A friends list.

## Version 0.4.46 (2026-11-29)

The world keeps running after the host's launcher closes. The game window shows its version.

## Version 0.4.45 (2026-11-29)

Enemies cannot strike through walls or before you have arrived. Potions, kits and rations at every vendor. The world editor shows the land.

## Version 0.4.44 (2026-11-29)

Play joins through www.mod-ac2.net. The connection's progress shows in the main window. The world can stay online.

## Version 0.4.41 – 0.4.43 (2026-11-29)

Death leaves your worn gear in a corpse to recover, unless you carry a Death Sigil. Off-hand attacks. Courier quests and regional incursions.

## Version 0.4.40 (2026-11-29)

A first Kingsland quest in Arwic, Drudge Spellcurr, with its Hollow Crown. Double-click to take gear off.

## Version 0.4.39 (2026-11-29)

Play starts reliably again.

## Version 0.4.38 (2026-11-29)

Room to run the enhanced graphics. Portals named for where they lead. A tidier journal. Safer sign-ins.

## Version 0.4.35 – 0.4.37 (2026-11-29)

The World Craft editor. The game's own quest journal. Steadier networking. Optional higher-detail textures.

## Version 0.4.34 (2026-11-28)

Several quests from one person. The game's own quests. Thousands of kinds of graded loot.

## Version 0.4.33 (2026-11-28)

The level-up bar, raising skills, damage numbers, emotes, enchantments, pack moves and items on the ground.

## Version 0.4.32 (2026-11-28)

Arwic cleared up. The Player keeps itself up to date.

## Version 0.4.31 (2026-11-28)

Crafting, mastery and the game's materials.

## Version 0.4.30 (2026-11-28)

Quests of every kind, rules for fights between players, contested territory.

## Version 0.4.29 (2026-11-28)

Admins in game chat. An open edition anyone can host.

## Version 0.4.28 (2026-11-28)

A living world with monthly updates and community events. Kingsland online at www.mod-ac2.net.

## Version 0.4.27 (2026-11-28)

Attack animations and loot.

## Version 0.4.26 (2026-11-28)

The MOD-AC2S Player, the program players use to join.

## Version 0.4.25 (2026-11-28)

Vaults that open to the right glyph.

## Version 0.4.24 (2026-11-28)

Level and experience displays. The screen layout is kept. Nothing vanishes indoors.

## Version 0.4.23 (2026-11-28)

Skill effects, armour, fellowships, allegiances, trading, kingdoms, duels and dungeon wardens.

## Version 0.4.22 (2026-11-28)

Accounts with passwords, movement checks, host tools and a day-night clock.

## Version 0.4.21 (2026-11-28)

A crash on entering the world fixed.

## Version 0.4.20 (2026-11-28)

Townspeople at work (hunts, vendors, greetings) and portals into the dungeons.

## Version 0.4.19 (2026-11-28)

The game's own people placed in their towns.

## Version 0.4.18 (2026-11-28)

Clothing in every slot. Raids, roaming bosses and a storyline.

## Version 0.4.16 – 0.4.17 (2026-11-28)

Picking up loot from corpses.

## Version 0.4.15 (2026-11-28)

Vitae (the death penalty) and critical hits.

## Version 0.4.14 (2026-11-28)

Creatures chase you across the land.

## Version 0.4.13 (2026-11-28)

Fellowships and allegiances begin.

## Version 0.4.12 (2026-11-28)

Controls for the host: players, broadcasts, sending home.

## Version 0.4.11 (2026-11-28)

Lugian characters load into the world.

## Version 0.4.10 (2026-11-27)

Movement checks.

## Version 0.4.9 (2026-11-27)

Character backups, a package for other PCs, the player guide.

## Version 0.1 – 0.4.8 (2026-11-27)

The launcher and the server: logging in, creating characters, entering the world, moving, fighting, dying and returning, equipping weapons, portals, lifestones and enemies that attack.
