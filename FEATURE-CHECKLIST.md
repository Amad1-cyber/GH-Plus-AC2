# Asheron's Call 2: Fallen Kings — every feature, and where Kingsland stands

**5 December 2026.** Live Kingsland, the published Player and GitHub run 1.0.8 build 222 (game priority, crafting effects, portal swirl), after 1.0.7 build 220's loot crash fix and 1.0.6 build 219 (labelled Kingsland 1.0.00), which makes the game's own Craft button work, refreshes skill ranks on Raise, charges one unit of each crafting ingredient, and lets players double-click the reusable Salvaging Kit then click gear in their backpack. The [release checklist](1.0.00-CHECKLIST.md) tracks acceptance of the work recorded below. See the [world rules](KINGSLAND-RULES.md) and [player guide](PLAYER-GUIDE.md).

Release **0.5.0 (build 146)**, 3 December 2026. Recent updates remove hunger/thirst penalties and the custom level-up dance, fix three-part quest journal phases, and complete the native Craft-tab feed for installed recipes. The historical feature inventory below began at **0.4.55 (build 83)** on 29 November: Kingsland around the clock, the host's map teleport and the connection address in the launcher, Player, game caption and chat. Earlier releases added creatures that hunt, combat feedback, escort quests, spells' own effects, trade, a background host, the World Craft map and editor. The World Craft editor, corrected native skill/journal fields, in-game Remastery options, graphics and remaining checks
are in [DEVELOPMENT-CHECKLIST.md](DEVELOPMENT-CHECKLIST.md). The inventory counts below retain the 0.4.34 baseline until
the real-game retests are completed. This is your feature list, item by item. It is updated with every build, together
with [COMPLETION-CHECKLIST.md](COMPLETION-CHECKLIST.md) (what to do next) and [CHECKLIST.md](CHECKLIST.md) (engineering detail).

| Mark | Meaning |
| --- | --- |
| ✅ | Seen working in the real game |
| 🧪 | Works in the server's packet replays against the installed game data; not yet seen in the real game |
| ◐ | Partly there (the note says which part) |
| ⛔ | Seen broken in the real game |
| 🎮 | The game program does this by itself (graphics, sound, camera, controls, movement); the server has nothing to add |
| ⬜ | Not done yet. The 2002 game's text mentions it, so this client can show it once the server supports it |
| ✖ | Not in the 2002 game at all: added to AC2 after this client was released, so this client cannot show it |

**How ⬜ and ✖ were decided.** The installed game's own text (15,125 strings in `local_English.dat`, decoded the way the
server reads item and skill names) was searched for each system. Fellowships, allegiance (monarch, patron, vassal), the three
kingdoms, vaults and glyphs, recipes and crafting (about 1,400 strings), vitae, trading, emotes and instruments, summoning,
treasure, the three continents and all 18 professions are there. Lodestones, spellbinding, a hero system and player-killer
rules are not.

**Why ⬜ items take time.** For each one the server must answer requests whose 2002 layout has to be learned first. A layout
copied from the reference projects (written for later clients) is how drag-equip and examine broke. The reliable way: you use
the feature in the game once, `server.log` records exactly what the game sent, and the server is built and tested against that.
The order of work is at the end.

**Summary (275 entries, counted from this file: 257 list entries and the 18 professions in the table):** ✅ 42 seen working ·
🧪 128 replay only · ◐ 41 partly · ⛔ 2 broken · 🎮 28 done by the game itself · ⬜ 27 not done yet · ✖ 7 not in the 2002 game.
(0.4.40: a quest from a new person (Mijeeko: Drudge Spellcurr, the Hollow Crown, an item of its own with defense and an
experience bonus); double-clicking a worn item takes it off; one placement per person; the arrival point cleared.)
(0.4.38: portals named for where they lead; a tidier quest journal; the Remastery copy may use 4 GB (grade 2: both crashes
of the 0.4.37 session were memory); the launcher waits for its world copy before starting the game; sign-ins limited per
address. Improvements to existing entries; the counts keep the 0.4.34 baseline.)
(0.4.34: your requests: several quests from one person, one per double-click (up to 12 at once, `@quests abandon`);
Asheron's Call 2's own quests, 45 of the 2002 data's 114 playable in their own words; loot of use, 3,992 kinds of graded
weapons, armour, shields and jewelry. Three entries added 🧪; randomly generated equipment ⬜ → ◐.)
(0.4.33: your reports from the game: the experience bar starts again from 0 at a level-up, `@raise`/`@skills` and the 32-bit
experience, damage numbers over whoever is hit, chat lines that no longer run together and combat in its own tab. From Codex:
emotes, equipment requirements, enchantments, combination attacks and openings, area attacks, group support, profession
rules, pack moves, splitting and dropping items on the ground. Eight entries ⬜ → 🧪, damage numbers added 🧪.)
(0.4.32: Arwic cleared (no portal hall there, and the 84 placeless installed objects no longer crowd it; the hall stands
beside the Lugian halls); MOD-AC2S Player updates itself from www.mod-ac2.net, added 🧪.)
(0.4.31: crafting from 456 recovered recipe graphs, 343 supported creations, 16 native materials, costs, saved mastery,
native successor unlocks, quality bonuses and trading. Thirteen entries → 🧪, five → ◐; native windows, gathering,
vocations and retail random mutations remain unfinished.)
(0.4.30: the quest system (collect, warden, storyline, kingdom and monthly quests, quest items, equipment rewards, @quests)
and Kingsland's PvP rules (safe zones, conflict zones, kingdom, free and full PvP, contested territories): 16 entries ⬜ → 🧪.)
(0.4.29: admins in game chat (`@host`, your Admin account) and GH+ AC2, the open edition, added 🧪.)
(0.4.28: the live world, monthly content updates with new camps, dungeons, quests, equipment, balancing and community
events: 8 entries ⬜ → 🧪; www.mod-ac2.net, the site and the world's address, added 🧪; the source public on GitHub.)
(0.4.26: MOD-AC2S Player, the program for people who only play: account, password and PIN, encrypted sign-in; added 🧪.)
(0.4.24, your reports: the level box and experience bar now get the level; the window/HUD layout is kept across logins, added
🧪; buildings no longer hide everything outside.)
(0.4.25: vault glyphs and glyph-based access → 🧪; vault dungeons → ◐, using labelled Kingsland routes into existing
dungeons. Original vault interiors, shards and progression remain open.)
(0.4.23: skills' effects from their own records (heals, damage, damage over time, magic combat), armour values and shields
by Kingsland's rule, weapons for one species only, fellowship invitations, leadership, shared experience and chat, trading,
allegiance with pass-up and chat, the three kingdoms with pledges and chat, dungeon bosses and boss encounters (each
dungeon's Elder warden), and agreed duels as Kingsland's player-versus-player rule: 27 entries ⬜/◐ → 🧪.)
(0.4.22: accounts and passwords ◐ → 🧪, movement checks ◐ → 🧪 (moves no runner could make are refused), the live online
test ⬜ → 🧪 (run through a real Cloudflare tunnel), host teleport, bans and resets added; the time of day carries on across
restarts; from Codex, world chat rooms, NPC conversation, chat panes that show text, and placements on the real ground.)
(0.4.21: fixes the game crash of your 0.4.20 session: eight 2002 NPC definitions whose class the game cannot run as an NPC
are no longer placed, and reconstructed NPCs use a Teaching Stone's class instead of the test class "My First NPC"; 635 NPCs.)
(0.4.20: NPC quests and repeatable quests ⬜ → 🧪; creature-killing objectives and experience rewards ◐ → 🧪; NPCs greet,
talk and sell, and a portal hall leads into every dungeon (since 0.4.32 the one beside the Lugian halls).)
(Since 0.4.17: creature loot ⛔ → ✅, pickup seen working; towns, equipment slots and the equipment panel ◐ → 🧪; armour
and jewelry ⬜ → ◐, they can be worn but have no effects yet; dynamic world events, the monthly storyline and live-world
events ⬜ → 🧪; episodic storytelling ⬜ → ◐. 0.4.19 expands NPC coverage to every known definition; the marks remain replay-only.)

## 1. World and exploration

- [x] ✅ Persistent world of Dereth: positions, bindings and items are saved, also across a server restart
- [x] 🎮 Osteth, Omishan and Linvak Massif: the landscape comes from the game's own files; the server places 7,332 objects
      (6,415 creatures, 643 NPCs, 152 portals, lifestones), with reference placements and authored NPC gathering areas. Real sessions reached Arwic, the
      Lugian start and the Tumerok tutorial; the rest still needs checking
- [x] 🎮 Seamless outdoor environments
- [ ] 🧪 Towns and settlements (0.4.19): **all 362 known NPC definitions are placed, in 643 locations** (291 before).
      Since 0.4.21: **354 definitions in 635 locations**; eight installed definitions whose class the game cannot run as an
      NPC are withheld (they crashed the game in 0.4.20), and reconstructions use a Teaching Stone's class.
      All 132 native NPC definitions were represented in 0.4.19. Missing NPCs, including Orven, Adaro and weapon vendors, use
      supported models or authored dressed bodies (259 reconstructions). The 154 definitions without usable positions
      gather beside Arwic and the Lugian halls, on sampled terrain (since 0.4.32 only the people and the Kingdom Stones: the
      84 installed objects with no recorded place, such as 66 Teaching Stones, are left out of Arwic). NPCs retain their names and answer with native text,
      recovered information or a greeting. `@npcs [name]` locates them. **Since 0.4.20 they are at work** (at your request,
      `server\content\npc-life.json`): people greet you by name when you walk up (one at a time, the same person not again for
      10 minutes), residents talk, the 22 hunt givers offer their 34 hunts, and the 11 vendors (27 placements) sell weapons,
      clothing, armour and jewelry the 2002 data can show, with `@shop` and `@buy`. The lines and the stock are Kingsland's own;
      the reconstructed appearances and gathering locations too, not recovered retail assets. **0.4.22 (Codex):** NPCs,
      creatures, portals and dungeon arrivals stand on the installed ground and floors (7,037 placements corrected from the
      2002 terrain and room collision meshes); selecting an NPC shows its health; `@talk NAME`, `@topics` and `@ask SUBJECT`
      give each NPC's own text page by page and advice on chat, quests, shops, skills, travel, combat and the rest
- [x] 🎮 Ancient ruins (part of the landscape)
- [ ] 🧪 Underground dungeons: 51 dungeons hold 270 creatures and 16 NPCs. No portal from the surface leads underground in
      the 2002 data, so **since 0.4.20 a portal hall holds a portal to each of the 41 dungeons with creatures** (since 0.4.32
      only the one beside the Lugian halls; Arwic has none) (`server\content\dungeons.json`), each with an exit back, and a level gate (the dungeon's
      typical creature level minus 3); `@dungeons` lists the ones that suit you. Since 0.4.18 a dungeon's rooms are
      one place to the server: creatures in other rooms are shown, notice you, chase you through the rooms they can see and
      attack, and the leash and the walk home work across rooms (the Arwic Mines lie under landblock 0x7CB9, about 1.1 km
      east of Arwic).
      Never visited in the real game
- [x] ✅ Magical portals: used in the real game (0.4.9 session, two portals, there and back); 152 load, 146 with checked destinations
- [x] ✅ Lifestones (binding)
- [ ] ⛔ Lifestone recall from the skills window; 🧪 `@recall` works
      The 2002 skills window has no use action. Drag Recall onto the quickslot bar and use it there: that path passes
      replays and awaits a real-game check (0.4.18).
- [x] 🎮 World map
- [x] 🎮 Minimap (the server turns on all five radar categories)
- [ ] 🧪 Dynamic world events (0.4.18, Kingsland's own; the 2002 files have none): **raids on towns** and **roaming
      bosses**, on separate timers (every 2 hours; the first raid 15 minutes after the server starts, the first boss after
      75). A raid: five of the weakest kind living near the town (Arwic, then the Lugian halls) gather 40-140 m out and walk
      in; the town is defended when the last falls, otherwise they withdraw after 20 minutes. A boss: a creature of the area
      as a "Dread" one, with 5x health and experience, 2x damage, 5 more levels and 1.5x size. It wanders, is announced with
      a rough place ("about 1.2 km north-east of Arwic") and vanishes after 30 minutes. Everyone in the world is told. They
      never come back once dead. Set in `server\content\events.json`. Never seen in the real game
- [ ] 🧪 Monthly storyline updates (0.4.18): the historical content ran on the live servers, so Kingsland's chapters are
      written, each with its start date, in `server\content\events.json`. The chapter in force is told to everyone entering
      the world and by `@news`. Chapter 1, *The Hollow Crowns*, starts 2026-11-28 (my example: change it freely). Add one a
      month

## 2. Character creation

- [x] ✅ Character naming (duplicate names refused)
- [ ] ◐ Appearance customization: ✅ human male seen; sliders and clothing for the other bodies 🧪
- [x] ✅ Human
- [x] ✅ Lugian world entry: Muga loaded on 0.4.11 at 00:28:59, used a portal, died, resurrected and moved again.
      The missing records were LIGHTINFO (0x40000059); the "not available" reply lets the client finish loading.
      Appearance details and female bodies still need visual checks
- [x] ✅ Tumerok creation and world entry: Tumy (male shaman) was created at 00:33:23, finished loading at 00:33:24
      and moved through the tutorial on 0.4.11. Appearance details and female bodies still need visual checks
- [ ] 🧪 Racial skill trees: 864 skills with their species rules come from the installed data
- [x] 🧪 Race-specific weapons (0.4.23): an item's own description names who can use it ("Missile weapon usable by
      Lugians"; 39 definitions say so); equipping it as another species is refused with that reason, and examining it says so
- [ ] ◐ Race-specific professions: chosen at creation and saved; the server does not yet grant the profession's skills

## 3. Character professions

The 18 professions and their skill groups (for example "Human Defender Skills") are all in the 2002 data.

| Human | Lugian | Tumerok |
| --- | --- | --- |
| ◐ Defender | ◐ Berserker | ◐ Feral Intendant |
| ◐ Bounty Hunter | ◐ Juggernaut | ◐ Zealot |
| ◐ Ranger | ◐ Raider | ◐ Claw Bearer |
| ◐ Alchemist | ◐ Tactician | ◐ Hive Keeper |
| ◐ Sorcerer | ◐ Elementalist | ◐ Invoker |
| ◐ Enchanter | ◐ Sage | ◐ Healer |

◐ for every one. In the 2002 data a profession is a **skill**: "Defender Adept", "Berserker Adept", "Zealot Adept" and so on
(plus three more, Vagabond, Titan and Bone Dancer Adept, at level 1). Each unlocks at **level 15 for 2 skill credits**, and the
server already lets a character train it 🧪 (checked against the installed records, 0.4.9). At creation the game only asks
for a path (warrior, archer or shaman), which is saved. What is missing: the profession's abilities have no effects, and the
skill records give no species limit and no "one profession only" rule, so those rules are somewhere else in the data and are
not enforced yet.

- [x] 🧪 Find and enforce which species may take which profession, and how many (0.4.33, Codex): the installed Hum/Lug/Tum
      script classes name each adept's species; another species' adept is refused, and a second profession is refused until
      the first is fully untrained (its credits come back)
- [ ] ⬜ Effects of the profession abilities

## 4. Character progression

- [x] ✅ Character levels (Hero reached level 2)
- [x] ✅ Experience points from kills
- [ ] 🧪 Skill credits
- [x] ✅ Skill training: Hero trained two skills (0xB2 and 0x59) in the real game and they were saved; the rules (level, species, credits, prerequisites, exclusions) come from the data
- [ ] 🧪 Skill advancement (raises at the installed table prices, up to the cap). The 2002 Skills window never sent a raise in
      your sessions (its Raise asks the game's own script, which refused), so since 0.4.33 `@raise NAME [TIMES]` raises by chat
      with the same rules, `@skills` lists ranks and prices, and the 32-bit experience values the 2002 game also keeps are sent
- [ ] 🧪 Skill untraining and respec
- [ ] 🧪 Skill prerequisites
- [ ] 🧪 Branching skill trees
- [ ] ◐ Melee skill tree: trainable 🧪; basic melee attacks ✅; special attacks hit and apply the effects their records name
      (damage, over time, stuns) 🧪 (0.4.23); buffs and the rest have no effect yet
- [ ] ◐ Missile skill tree: trainable 🧪; basic bow attacks 🧪; their effects as for melee 🧪 (0.4.23)
- [ ] ◐ Magic skill tree: trainable 🧪; spells apply the heals, damage, damage over time and stuns their 2002 records name
      🧪 (0.4.23: Flame Bolt burns, Ease Suffering heals); buffs, debuffs and summons not yet
- [ ] ◐ Specialized profession skill trees: trainable 🧪; no effects
- [ ] 🧪 Independent crafting progression: recipe practice and unlocks are saved separately from combat skills (0.4.31)

## 5. Combat system

- [x] ✅ Real-time combat
- [x] ✅ Target-based combat
- [x] ✅ Automatic attacks
- [x] 🧪 Activated combat abilities (0.4.23): the basic attack from the quickslot ✅; every skill's effects are read from its own
      2002 record (114 effect records the server applies, used by 131 skills: 44 instant, 61 over time, 9 stuns) at the
      skill's rank, on the line between the record's level-1 and level-50 values; skills that do no weapon damage (heals,
      curses, stuns) apply them on their own and cost nothing when nothing applies
- [x] ✅ Melee combat
- [ ] 🧪 Missile combat
- [x] 🧪 Magic combat (0.4.23): spells used with a magic weapon hit and add their records' effects (Flame Bolt burns for 1
      every 3 s for 30 s at rank 1, 4 at rank 50)
- [x] ✅ Health
- [ ] 🧪 Vigor (spent by skills, shown in the bar)
- [ ] 🧪 Health regeneration (authored rate: 2 every 2 s out of combat)
- [ ] 🧪 Vigor regeneration (authored rate: 5 every 2 s)
- [x] 🧪 Critical hits (0.4.15, your rule): 5% of hits, yours and creatures', do 1.5 times the damage; 15% for the three skills whose descriptions promise critical strikes (End Game, Critical Shot, Critical Throw)
- [x] 🧪 Combination attacks (0.4.33, Codex): a skill whose record names another's effect as its requirement works only after
      it (Begrudge after Aura of Defense), refused before any vigor or cooldown is spent
- [ ] ⬜ Reactive combat abilities
- [x] 🧪 Combat openings (0.4.33, Codex): Backstab installs its own timed opening, which Peripheral Blow requires
- [ ] Partial: dual wielding includes independent secondary strikes against creatures, duel opponents and permitted PvP targets (local 0.4.42+ replay). Armour and the one-health duel floor apply; actual animation timing and all body/weapon combinations remain unverified.
- [x] 🧪 Area-of-effect attacks (0.4.33, Codex): Explosion hurts every creature inside its recovered 20-metre radius
- [x] 🧪 **Damage numbers** (0.4.33, your "damage counter points"): each hit, blow and heal floats its number over the one
      hit, drawn by the 2002 game itself (a damage story in its own layout, read from its readers); the chat's combat lines
      moved to tab 2
- [x] 🧪 Damage-over-time effects (0.4.23): ticks at the record's interval for its duration; a death ends them, and a kill by
      them counts for the caster
- [x] 🧪 Healing abilities (0.4.23): Ease Suffering (skill 0x55 in 2002) heals by its record (25 at rank 1, 250 at rank 50),
      also aimed at another player in range; heals over time tick too. (Until 0.4.22 an authored heal was hooked to 0x37,
      which is Oubliette in 2002, so it never ran.)
- [x] 🧪 Beneficial enchantments (0.4.33, Codex): timed modifiers from the skills' own records (Aura of Defense +10 to +100
      melee defense for 120 s; maximum health; attack speed), shown by `@effects`, with saved cooldowns; death clears them
- [ ] ◐ Harmful enchantments: stuns from skills' records hold a creature still (0.4.23, built; no replay reaches a stun
      skill yet); stat curses not yet
- [ ] ⬜ Combat pets
- [ ] ⬜ Summoned creatures
- [x] ✅ Death
- [x] 🧪 Vitae penalties (0.4.15, your rule): 5 points a death, at most 40; each point is 1% off maximum health and vigor; earned back with experience; saved
- [x] ✅ Lifestone resurrection
- [ ] ⬜ Retail hit, damage and defense formulas (today: authored prototype values)

## 6. Creature system

- [x] ✅ Hostile creatures (277 kinds, 6,376 placements)
- [ ] ◐ Creature AI: attack on sight ✅; chase across cell lines, leash and walk home 🧪 (0.4.14: before it, a creature gave up as soon as the player stood in the next 20 m cell); chase through dungeon rooms 🧪 (0.4.18); casters at range 🧪 (0.4.47); 0.4.53 🧪: hostile on sight at any level, stance and taunt when struck, stalking past the leash with a 10 s lost-sight timer, fleeing at 15% health then turning at bay or retreating to recover (KINGSLAND-RULES.md); no special attacks yet
- [x] ✅ Creature spawning
- [ ] 🧪 Creature respawning (30 s)
- [x] ✅ Creature levels
- [x] ✅ Creature aggression (perception and leash from the data; the 10 s protection after arriving, 0.4.8, seen working)
- [ ] ⬜ Creature combat abilities (special attacks, spells)
- [x] ✅ Creature loot (107 observed loot tables): the window opens (0.4.16) and **pickup works in the real game** (0.4.17:
      Hero picked up Initiate Moccasins). Loot is what the captures saw drop, for any species: those moccasins are Tumerok
      footwear, which a Human cannot wear (0.4.18 says so)
- [x] 🧪 Loot of use (0.4.34, your request): every weapon, armour or clothing piece, shield and jewel the 2002 data can draw
      (499) in eight grades, +0 to +7 (Sturdy, Fine, Superior, Exquisite, Masterwork, Heroic, Legendary): 3,992 kinds, rolled
      on kills on top of the observed tables by the creature's level and mostly for the killer's species; wardens drop two,
      a grade better; examining shows the grade and its bonus
- [ ] ⬜ Creature trophies
- [x] 🧪 Dungeon bosses (0.4.23, Kingsland's own: the 2002 data marks none): each dungeon's strongest creature is its warden,
      an "Elder" one with 3 more levels, its creature's own health since 1.0.3 (4x before), 4x experience, 1.5x damage, a little larger; its defeat is told to everyone;
      it returns after 10 minutes; `@dungeons` names it
- [x] ✅ Solo hunting
- [ ] ⬜ Fellowship hunting

## 7. Quest system

Quest-giver appearances were restored in 0.4.19; since 0.4.20 the givers offer their hunts (at your request). The reference
content has 35 hunts; 34 have a giver placed. 13 hunt creatures the 2002 world has; for the other 21 (Olthoi, golems,
Arramora…) Kingsland gives a stand-in of similar level near the giver and the hunt's text says so plainly.

- [x] 🧪 Storyline quests (0.4.30): a quest can belong to a storyline chapter and is offered from that chapter on (the Master
      of the Hunt's *The Warden Below*, chapter 1)
- [ ] 🧪 NPC quests (0.4.20): 22 givers, 34 hunts, accepted by double-clicking the giver, counted kill by kill, rewarded with experience;
      since 0.4.30 also collect and warden quests, and `@quests` (the quests you are on, how far along, who gave each)
- [x] 🧪 Several quests from one person (0.4.34, your request): each double-click adds the giver's next quest ("…has another
      quest for you: double-click again."), hands in finished ones, or says how far along they are; up to 12 at once from
      anyone; older chains open their next quest once the one before is under way; courier chains require completion; `@quests abandon NAME`
- [x] 🧪 Asheron's Call 2's own quests (0.4.34, your request): 114 in the 2002 data (id, name, each phase's journal line); 45
      playable in their own words (3 hunts, 21 vault bosses, 21 vault shards), each from the townsperson nearest its creatures
      or vault; `@quests retail [WORD]`. The other 69 lack journal text or creatures in this data
- [ ] 🧪 Creature-killing objectives (0.4.20, see above)
- [x] 🧪 Item collection objectives (0.4.30): quest items a quest's creatures leave on their corpses for whoever is on it
      (Thorsten Cragstone's *Mandibles for the Mason*: four Cutter Beetle Mandibles), counted in the pack, taken at hand-in
- [x] 🧪 Dungeon objectives (0.4.30): defeat a dungeon's warden (*The Warden Below*: the Elder Carrion Shreth of the Sunken
      Cellars, 1,520 health: a fellowship's fight)
- [x] 🧪 Boss encounters: the roaming "Dread" bosses (0.4.18) and the dungeons' Elder wardens (0.4.23)
- [ ] 🧪 Repeatable quests: each hunt's repeat time from the reference content (0.4.20)
- [ ] 🧪 Experience rewards: a share of the level's experience span, capped, from the reference content (0.4.20)
- [x] 🧪 Equipment rewards (0.4.30): an item with the experience (Hard Leather Boots, Studded Gauntlets); a full pack waits
- [x] 🧪 Kingdom quests (0.4.30): only for those pledged to a kingdom, or one named kingdom (Maera Torvaeya's *For the
      Kingdoms' Peace*)
- [x] 🧪 Monthly episodic quests (0.4.30): each monthly update brings its own quests of every kind (`updates.json`)

- [x] Replay: delivery quests and completed-stage chains (local 0.4.43 candidate): Teltawa to Harald to Thorsten to Polauri
      and back to Teltawa. Four bound parcels, recipient checks, abandonment/restart handling, 375 XP and a wearable
      Courier's Token (+2% XP); `@couriers` lists the route. Escort objectives remain unfinished.
- [x] Replay: regional incursions (local 0.4.43 candidate): The Northern Watch, Raiders at the Halls and Thorns at the Refuge.
      Two waves then a named leader, intermissions, time limit, normal loot and cleanup; `@incursions` shows progress.

## 8. Vault system

Vaults and glyphs are in the 2002 data (for example "Kydi Inner Vault", "Kydi Glyph").

- [ ] ◐ Vault dungeons: 21 surface entrances use labelled Kingsland routes into existing inhabited dungeons; original
      vault interiors and destinations are not restored (0.4.25)
- [ ] 🧪 Vault glyphs: all 21 names, using the installed Test Glyph model/icon; 45 installed hoarder profiles assign
      glyphs to 1,148 creatures. Kingsland's drop chance is 10%, editable in `content/glyphs.json`; corpse pickup and
      keeping distinct glyph names after login pass packet replays (0.4.25)
- [ ] 🧪 Glyph-based dungeon access: a surface vault entrance consumes exactly one matching glyph; no glyph or another
      vault's glyph is refused. Level requirements still apply, destination exits work, and ordinary dungeon hall portals
      stay open. `@glyphs [NAME]` lists carried glyphs, entrances, routes and carriers (0.4.25)
- [ ] ⬜ Vault progression
- [ ] ⬜ Vault creatures
- [ ] ⬜ Vault bosses
- [ ] ⬜ Vault shards
- [ ] ⬜ Cinematic storyline sequences (the data has scene text, e.g. "Linvak Scene 8")
- [ ] ⬜ Fellowship vault encounters

## 9. Crafting system

The 2002 data supplies 456 decoded recipe graphs. Kingsland supports 343 base creations and other installed recipes, plus
991 Armoury recipes (metals and six alloys since build 215) whose custom definitions have no native Recipe objects. The game's Craft tab receives installed recipe
IDs; Kingsland additions appear in the forge bench. The real client responded after the native recipe stream and crafted
Leather Boots. Transformations with unsupported conditions remain withheld. Kingsland's custom mastery, vocation and
quality rules are documented separately from unverified retail random stat mutations and native Craft 2.0 curves.

- [x] ✅ Recipe-based crafting: `@recipes WORD`, `@recipe ID`, `@craft ID`; 456 installed recipe graphs and Kingsland Armoury recipes. Native recipe crafting is confirmed in the real-client report `artifacts/real-game-check-20261203-014008/report.md`.
- [ ] ◐ Recipe-specific experience: saved practice counts; native crafting experience curves remain open
- [ ] ◐ Crafting proficiency: five successes master a recipe; vocation ratings and restrictions remain open
- [ ] 🧪 Crafting progression: saved mastery, including across logins and character reset (0.4.31)
- [ ] 🧪 Unlockable recipes: 306 successors use the installed mastery grant actions (0.4.31)
- [ ] 🧪 Weapon crafting: native weapon models/icons, usable weapons, +1/2/3 damage by Kingsland quality (0.4.31)
- [ ] 🧪 Armor crafting: native clothing and body slots, +1/2/3 armour by Kingsland quality (0.4.31)
- [ ] 🧪 Raw crafting materials: 16 native types, bought by unit at a nearby vendor; quantities survive login (0.4.31); recipes and imbuing spend one unit per ingredient (build 217)
- [ ] ◐ Material quality: exact native traits distinguish common and rare materials; randomized quality remains open
- [ ] 🧪 Material requirements: reserve every input first; shortages, gold, level, unlock, combat and pack capacity are checked
- [ ] ◐ Creature trophy ingredients: native item whitelists are read; obtaining every trophy through ordinary loot remains open
- [ ] 🧪 Crafting gold costs: the recipe's own cost, plus Kingsland material prices; failed validations spend nothing (0.4.31)
- [ ] 🧪 Player-crafted equipment: maker, recipe and quality are kept across use, trade and login (0.4.31)

## 10. Inventory and equipment

- [x] ✅ Character inventory: icons and names at login; equipment swaps and refresh confirmed on 0.4.16 with style D.
      The game moves the items itself and double-clicks receive their usage completion. 🧪 Since 0.4.33 (Codex, from the
      installed 42-word move descriptor): moving an item within the pack (`0x820E0049`), splitting a material stack, and
      **dropping an item on the ground** (your "drop item on ground if not needed": the whole stack goes to the ground at your
      feet, is saved, comes back after a restart, and you or anyone nearby double-clicks it to pick it up)
- [ ] 🧪 Equipment slots: main and off hand ✅; head, chest, back, legs, feet, hands, two rings and neck 🧪 (0.4.18), each
      item where its own data allows, with what it keeps free (a robe, the legs)
- [ ] ◐ Melee weapons: equip and fight ✅
- [ ] ◐ Missile weapons: equip ✅, fight 🧪
- [ ] ◐ Magic weapons: equip ✅; spells with them apply their effects 🧪 (0.4.23); usable only by the species their text names 🧪
- [x] 🧪 Armor and clothing: the 82 pieces with a worn look can be worn by the species they are made for (the item's own
      table: Human boots, Tumerok moccasins…), and show on the body for you and everyone near 🧪 (0.4.18). **Armour values
      (0.4.23, Kingsland's rule: the 2002 items carry none):** each body piece gives the armour of a word in its name
      (`server\content\combat.json`: plate 14, chain 10, leather 5, cloth 2, else 3); a creature's blow does
      damage × 100 / (100 + armour), rounded down, at least 1; examine shows each piece's armour and your total
- [x] 🧪 Shields (0.4.23): the 2002 bucklers, targes and shields, carried in the off hand, give armour by Kingsland's shield
      table (`server\content\combat.json`: buckler 4 … fortress 12)
- [ ] ◐ Jewelry: rings, earrings and talismans can be worn 🧪 (0.4.18); no effects
- [ ] ⬜ Consumable items (the development potion is not in the 2002 data)
- [x] 🧪 Quest items (0.4.30): Kingsland's own, named for what they are, drawn with the glyphs' model; taken at hand-in
- [ ] ⬜ Creature trophies
- [ ] 🧪 Crafting materials: native appearances/icons and stack quantities; common units cost 1 gold, rare units 5 (0.4.31); Salvaging Kit (`1.0.4`/`1.0.5`) recovers materials from pack gear
- [ ] ◐ Randomly generated equipment: graded kinds of every item (0.4.34, 3,992); no random properties yet
- [ ] ⬜ Magical equipment properties
- [x] 🧪 Equipment requirements (0.4.33, Codex): the item's own minimum level, species mask and skill-rating prerequisites
- [x] ✅ Item examination
- [x] ✅ Item tooltips
- [ ] ⬜ Treasure chests (chests and "Level 10 treasure" text are in the data)

## 11. Economy

- [ ] 🧪 Gold currency: earned from kills, spent at the vendors (0.4.20: 11 vendors in 27 places, weapons 40 gold, clothing
      and armour 30, jewelry 60, set in `server\content\npc-life.json`)
- [x] 🧪 Direct player trading (0.4.23): items offered and taken, gold paid, between players within 10 m (see section 16)
- [ ] 🧪 Item-to-gold conversion (a fixed prototype price of 3 gold)
- [ ] ⬜ Player-driven economy
- [ ] 🧪 Crafted equipment trading: `@give` / `@take` preserve maker, recipe and quality (0.4.31)
- [ ] 🧪 Crafting material trading: the complete stack quantity is transferred (0.4.31)
- [ ] ⬜ Creature trophy trading

## 12. Fellowship system

All in the 2002 data's text.

- [x] ✅ Fellowship creation (0.4.13): the game's own request (Tumy's, recorded) is read, including its encrypted name, and answered with the 2002 six-word fellowship snapshot; leave and disband clear it; the name is freed when the last member leaves or logs out. **Seen in the real game** on 0.4.15: Hero created '123' (02:29:33) and you reported "fellowships turned on"; logging out dissolved it
- [x] 🧪 Fellowship invitations (0.4.23): `@invite NAME` (and the panel's recruit request, read like the other identity
      requests, not yet seen from the real game); the invited player answers `@accept` or `@decline` within a minute
- [x] 🧪 Fellowship membership (0.4.23): up to 9; every member is sent the fellowship with everyone in it (the 2002 member
      table, each member's Fellow, vitals and name), and their bars follow health and vigor every few seconds
- [x] 🧪 Fellowship leadership (0.4.23): the leader invites, `@dismiss NAME`, `@lead NAME` passes the lead; when the leader
      leaves, the next member leads; the leader's disband ends it for all
- [x] 🧪 Fellowship experience sharing (0.4.23, Kingsland's rule): a kill's experience is shared equally among the living fellows
      within 200 m, with 10% more for each fellow beyond the first
- [x] 🧪 Fellowship communication (0.4.23): `@f MESSAGE`; `@f` alone lists the members and the leader
- [x] 🧪 Cooperative combat: two players fight the same creature 🧪 (the corpse belongs to the killer; fellows share the experience)
- [ ] ◐ Group healing: a heal skill aimed at another player in range heals them (0.4.23, built; the replay heals the user only)
- [x] 🧪 Group support (0.4.33, Codex): a fellowship support skill applies its modifier to the caster and the fellows nearby
- [ ] ⬜ Group dungeon encounters

## 13. Allegiance system

All in the 2002 data's text. The game asks the server about allegiance at every login (`0x82030005`). Since 0.4.13 it is
answered "no allegiance": the 2002 five-word profile exactly as the game's own constructor builds it (decoded from its script
library). Not yet seen in the real game.

- [x] 🧪 The allegiance question at login is answered (unaffiliated), also for a visible player's profile (0.4.13)
- [x] 🧪 Swearing allegiance (0.4.23, by chat until the game's own oath request is recorded): `@swear NAME` offers it to a
      player within 10 m, who accepts with `@patron NAME` within a minute; `@break` leaves; saved with the character
- [x] 🧪 Monarchs: the top of a chain of patrons; `@allegiance` names it
- [x] 🧪 Patrons
- [x] 🧪 Vassals: `@allegiance` lists them
- [x] 🧪 Hierarchical allegiance structure: chains of any length (an oath that would make a loop is refused)
- [x] 🧪 Allegiance experience pass-up (Kingsland's rule): the patron receives 10% on top of the experience each vassal earns
      (the vassal loses nothing), also while the patron is away
- [x] 🧪 Allegiance communication: `@a MESSAGE` reaches everyone under the same monarch who is online. The game's allegiance
      panel still shows no allegiance: its 2002 profile is known only as the constructor builds it
- [ ] ⬜ Player mentorship

## 14. Kingdom system

Order of Dereth, Shadow and Dominion, kingdom stones and faction shrines are in the 2002 data. Since 0.4.18 the kingdom stones
the captures saw are placed and tell their kingdom's purpose when used ("This stone dispenses lore about the Dominion…").

- [x] 🧪 Order kingdom (0.4.23): pledge at one of its stones
- [x] 🧪 Shadow kingdom (0.4.23): pledge at one of its stones
- [x] 🧪 Dominion kingdom (0.4.23): pledge at one of its stones
- [x] 🧪 Kingdom membership (0.4.23): the kingdom stones are recognised from their own text ("…lore about the Dominion…":
      13 stones, 11 of them the Dominion's); `@kingdom` says yours and where each kingdom's nearest stone is, `@pledge` beside
      one joins its kingdom, `@renounce` leaves, `@k MESSAGE` speaks to its members; examine shows it; saved
- [x] 🧪 Kingdom versus Kingdom combat (0.4.30): members of different kingdoms fight inside the conflict zones (`content/pvp.json`, rule "kingdoms"); a kill is announced to everyone
- [x] 🧪 Kingdom objectives (0.4.30): take and hold the contested territories; taking one gives every member online a share of their level's experience
- [x] 🧪 Kingdom quests (0.4.30, see section 7)
- [x] 🧪 Contested territories (0.4.30): the Crownless Field, 450 m north of Arwic: a kingdom holding it alone for 60 s takes it, everyone hears; `@territories`

## 15. Player versus Player system

- [x] 🧪 Non-PvP server rules: players can only attack creatures, so Kingsland is non-PvP today
- [x] 🧪 Partial-PvP server rules (0.4.23, Kingsland's rule): duels both players agree to (`@duel NAME`, the same back to
      accept); the usual hit numbers, armour and critical hits; nobody dies: it ends at 1 health (a yield), after 3 minutes, or
      60 m apart. Outside duels players cannot attack each other
- [x] 🧪 Full-PvP server rules (0.4.30): rule "full" in `content/pvp.json`: anyone may attack anyone outside the safe zones
- [x] 🧪 PvP conflict zones (0.4.30): named zones around a point near a town (the Crownless Field); `@pvp` names them and where they lie
- [x] 🧪 Safe zones (0.4.30): the towns (Arwic, the Lugian halls, 120 m): players fight there only in agreed duels
- [x] 🧪 Free-for-all PvP (0.4.30): rule "free": anyone may attack anyone inside a conflict zone; a death at a player's hands costs no vitae
- [x] 🧪 Kingdom-based PvP (0.4.30): rule "kingdoms", Kingsland's choice: kingdom against kingdom in the conflict zones

(The 2002 text has no player-killer rules as such, only a "PK Switcheroo" potion, so the PvP rule set would be designed rather than restored.)

## 16. Social system

- [ ] 🧪 Local chat (180 m). Since 0.4.22 the 2002 options object gives all four chat panes their text categories (an empty
      filter map left them showing nothing; Codex, read from the 6330 decoder)
- [ ] 🧪 World chat rooms (0.4.22, Codex): `@general`, `@trade`, `@lfg MESSAGE` reach every player in the world who is in the
      room (everyone starts in all three); `@chat join|leave|who ROOM`. The 2002 game's own room panel used the retired GUN
      service and stays unconnected
- [ ] 🧪 Private messages
- [x] 🧪 Fellowship chat (0.4.23): `@f MESSAGE`
- [x] 🧪 Allegiance chat (0.4.23): `@a MESSAGE`; kingdom chat `@k MESSAGE`
- [x] 🧪 Player emotes (0.4.33, Codex): all 41 emotes of the installed table from the game's emote menu, seen by players
      nearby, rate-limited; an unknown one is refused
- [x] 🧪 Musical instruments: installed instrument modes and supported tunes (local 0.4.41 candidate; Lute replay; every body/instrument and actual sound still need checking)
- [x] 🧪 Player musical performances: `@music 1` through `@music 10`, `@music stop`, nearby playback, rate limit and automatic interruption (local candidate; real-game sound remains unverified)
- [x] 🧪 Player trading (0.4.23, by chat until the game's trade window requests are recorded): `@items`, `@give NAME N` (the
      other player takes it with `@take`), `@pay NAME N`
- [ ] 🧪 Cooperative adventuring (two players see each other, chat and fight together)

## 17. Transportation system

- [x] ✅ Character walking
- [x] ✅ Character running
- [x] 🎮 Character jumping (the server accepts the positions)
- [x] 🎮 Swimming (the server accepts the positions)
- [x] ✅ Magical portals (0.4.9 session); dungeon portals in the halls beside the towns 🧪 (0.4.20)
- [x] ✅ Lifestone binding
- [ ] ⛔ Lifestone recall (skill); 🧪 `@recall`
- [x] ✅ Resurrection transportation

## 18. User interface

The windows belong to the game; the server fills them.

- [ ] 🧪 Character panel (level, health, vigor, experience, species, profession). Since 0.4.24 the level box and the experience
      bar get the level (your report: Hero at level 5 showed 1 and the bar stopped at 100%): it is the object's own stat 0x12E.
      Since 0.4.33 (your "level up bar to reset to the next level"): the level update shares the character's one visual
      sequence and reaches the game after every level-up, and the experience is sent again after it, so the full bar starts
      again from 0 toward the next level
- [x] 🧪 Window and HUD layout kept across logins (0.4.24, your request): the game's layout upload is saved with the character and
      returned at the next login (the options profile's bit 0x10), so the windows come back where you left them
- [x] ✅ Inventory panel: equipment refresh confirmed on 0.4.16 (see section 10); pack moves, stack splitting and ground drops are implemented, with real-client edge-case verification still open
- [ ] 🧪 Equipment panel: hands ✅; head to feet, rings and neck 🧪 (0.4.18)
- [ ] 🧪 Skill panel (never used in the real game)
- [x] ✅ Crafting interface: the native Craft tab is populated with installed recipes; custom Armoury recipes use the forge bench. Native craft use passed in the real-client journey report above.
- [ ] ⬜ Fellowship interface
- [ ] ⬜ Allegiance interface
- [x] ✅ Action hotbars (the attack slot works; keeping changes over a re-login is 🧪)
- [x] ✅ Health bars
- [ ] 🧪 Vigor bars
- [x] ✅ Target selection
- [x] ✅ Chat window
- [x] 🎮 World map
- [x] 🎮 Minimap
- [x] 🎮 First-person camera
- [x] 🎮 Third-person camera
- [x] 🎮 Camera zoom
- [x] 🎮 Keyboard controls
- [x] 🎮 Mouse controls

## 19. Graphics and audio

All drawn and played by the installed game.

- [x] 🎮 Turbine Engine G2
- [x] 🎮 Fully 3D terrain
- [x] 🎮 Real-time lighting
- [x] 🎮 Dynamic shadows
- [x] 🎮 Reflective water
- [x] 🎮 Animated vegetation
- [x] 🎮 Environmental weather. 🧪 **Time of day (0.4.22):** the game draws day and night from the server time in every
      packet; it now follows the real clock's point in the 7,347-second game day (`server\WorldClock.cs`), so the hour carries
      on across restarts instead of starting over. The 2002 data has no weather records for a server to set
- [x] 🎮 Spell particle effects (shown when a spell is cast; no spells work yet)
- [x] 🎮 Character animations
- [x] 🎮 Creature animations
- [x] 🎮 Combat animations
- [x] 🎮 Environmental sound effects
- [x] 🎮 Combat sound effects
- [x] 🎮 Musical instrument sounds
- [ ] ⬜ Cinematic sequences (the game plays them; the server has to start them)

## 20. Live world system

The monthly updates were made by Turbine on the live servers and are not in the game files. Kingsland has its own (0.4.28,
your "add all of this as soon as possible"): `server\content\updates.json`, one dated update a month, applied when its date
comes (`--live-now` tries a date). Update 1, *The Hollow Crowns* (28 Nov 2026), and update 2, *Embers in the Deep*
(28 Dec 2026), are written. The `live` replay runs on 5 December 2026 and checks what players are told and a doubled kill.

- [x] 🧪 Monthly content updates: dated updates in `updates.json`, told on entering the world and by `@update` (what each
      brought, and when the next arrives); an update's content appears only from its date
- [ ] ◐ Episodic storytelling: chapters by date, told in the game 🧪 (0.4.18); each monthly update is an episode with its
      story text and its own quests 🧪 (0.4.28); no scenes tied to them
- [ ] 🧪 World events: raids on towns and roaming bosses (0.4.18, see section 1)
- [x] 🧪 World changes: each update can add creature camps at named places and open dungeons, and clear an area of a kind or
      of creatures above a level (clearing is supported but not used by updates 1 and 2)
- [x] 🧪 New quests: hunts from people already placed (Teltawa's *Beetles at the Door* and *Into the Sunken Cellars*, then
      *Embers in the Deep*), with experience rewards and repeat times
- [x] 🧪 New creatures: camps of kinds the 2002 data can draw (Cutter Beetles south of Arwic, Bold Vermin Pilferers east of
      the Lugian halls, then Reedshark Runts north of Arwic); the `live` replay defeats one of them
- [x] 🧪 New equipment: 2002 items the data can draw, sold by vendors (Harald the Trader: Hard Leather Boots, Studded
      Gauntlets, then a Buckler) or added to a kind's loot (Broadswords from Thornling Rogues)
- [x] 🧪 New dungeons: empty 2002 dungeon landblocks given creatures and a portal in the portal hall (the Sunken Cellars,
      then the Ember Vaults), each with its Elder warden like the others
- [x] 🧪 Skill balancing: players' and creatures' damage, experience, and single skills by name, the latest update's values
      holding (update 2: Flame Bolt x1.15, creatures' damage x0.95); told by `@update`
- [x] 🧪 Community events: dated windows with more experience or loot, or a boss near a place, announced as they start and
      end and listed by `@events` (Double Experience Weekend 4-6 Dec, the Crown Hunt 12 Dec, the Winter Gathering at New
      Year); a kill in the weekend is worth twice the experience and says so

## 21. Post-launch Fallen Kings features

- [ ] ✖ Hero progression system
- [ ] ✖ Hero skills
- [ ] ✖ Hero quests
- [ ] ✖ Advanced character progression
- [ ] ✖ Spellbinding
- [ ] ✖ Lodestones
- [ ] ✖ Expanded crafting systems (the 2002 recipes are partly supported in section 9)
- [ ] ◐ Additional high-level encounters: creatures up to the highest levels in the 2002 data load; nothing beyond it

## 22. Running Kingsland (not on your list, but needed to host it)

- [x] ✅ Launcher with version and build count, desktop shortcut, one-click Play
- [x] ✅ Kingsland world copy of the game data
- [x] ✅ Backups of the saved characters: at every server start (seen in your 0.4.9 log) and every 30 minutes, newest 20 kept
- [x] 🧪 A package for another PC, made by every build: `release\MOD-AC2S-<version>-build<count>.zip`, without this PC's
      characters, logs or settings (0.4.9)
- [x] ✅ Player guide (`PLAYER-GUIDE.md`, in the package)
- [x] ✅ `server.log` with every request the game sends
- [x] 🧪 **Accounts and passwords for online play (0.4.22).** The 2002 game cannot carry a password: three real logins
      (2026-11-28) showed its 76 login bytes are a Windows CryptoAPI key blob, an RC4 session key sealed with the 512-bit RSA
      key of the original servers, different on every login whatever `--ticket` says. So the host's bridge asks: a friend
      types a password next to the join link, and the first join with an account sets it (only a salt and a SCRAM-style stored
      key are kept, in `server\accounts.json`; the password never crosses the tunnel). An account that already has characters
      (the host's own too) cannot be claimed until the host uses **Password reset**; after the sign-in the game may only log in
      as that account and only address its own connection; five wrong passwords lock the account for five minutes. LAN players
      who connect directly still need no password
- [x] 🧪 **MOD-AC2S Player (0.4.26, your request):** the program for people who only play, with its own download
      (`release\MOD-AC2S-Player-<version>-build<count>.zip`): no server, no hosting, no host controls. A player chooses an
      account name, a password and a PIN; the first sign-in creates the account on the world; then PIN and Play. Since 0.4.28
      it joins only Kingsland at www.mod-ac2.net (nothing to paste). The password never travels; the saved sign-in is sealed
      with the PIN (AES-256-GCM, PBKDF2) and Windows' protection; 5 wrong PINs lock it, 10 forget the password. Tested
      through www.mod-ac2.net (below), not yet by a player
- [x] 🧪 **The Player updates itself (0.4.32, your request):** at each start it reads www.mod-ac2.net's `player-update.json`
      (written by `site\deploy.ps1` with each release); a newer Player is downloaded, taken only if its size, SHA-256 and
      version are the site's and no path in it leads out of its folder, put in place once nothing is going on (never while
      the game runs, all put back if a step fails) and started. Tested against a stand-in site on this PC (9 checks)
- [x] 🧪 **www.mod-ac2.net (0.4.28, your request):** the site (Mod-AC2, Modifier for Asheron's Call 2, Server: what it is,
      the Player download with its version and SHA-256, how to install it, the progress board, the credits, a light showing
      whether the world answers) on Cloudflare, up even when this PC is off; and the world's only address: Host online opens
      it through this PC's named tunnel "kingsland" (no more temporary addresses). Tested end to end over the internet: a
      Player sign-in and the game's login, character creation, entering, leaving and deleting, through the site; a wrong code
      is refused. The source is on GitHub under the AGPL-3.0: all of it private, the open edition public (below)
- [x] 🧪 **Admins in game chat (0.4.29, your "Admin" account):** accounts in `admins.json` use the host's commands from chat as
      `@host COMMAND`, answered in chat; only from this PC or through the online world (where the bridge checks the password),
      never from a direct LAN connection; host commands `admin`, `unadmin`, `admins`; `--set-password NAME --admin` sets an
      account's password (from `ACCOUNT_PASSWORD`, kept only as its salted check value)
- [x] 🧪 **GH+ AC2 (0.4.29, your request):** the open edition for players and developers, built from the same source with
      `Edition=Open`: Host online through a temporary Cloudflare address, a Player that joins any host's world link, its own
      README and Player guide; the public GitHub repository `GH-Plus-AC2`, without personal notes, names or site scripts
- [x] 🧪 **Movement refusal (0.4.22):** a move faster than anyone can run is refused: the player is put back where the server
      last accepted them (a forced move with new stamps), and told. The check is an allowance that fills at 25 m/s and holds
      2 s of it (50 m), overdrawn by at most 25 m: positions the network held up pass, short hops cannot add up, standing still
      saves nothing. The fastest real moves logged are 7.3 and 14.1 m/s. `--movecheck log` only logs (the 0.4.10 behaviour)
- [x] 🧪 **The live online test through Cloudflare (0.4.22, with your OK):** a scratch server, its own empty characters file,
      a random address and token, through a real quick tunnel: see CHECKLIST.md for the run
- [x] 🧪 Host controls (0.4.12): player list, broadcast, save-and-kick, and return a living character to its species' start;
      available in launcher Settings and the local server console, never through player chat. **0.4.22: teleport** (to
      another character, a town, a dungeon, home, or a cell and coordinates), **ban and unban** (with a reason; closes the
      account's connections; the game gets no answer and the bridge says why), **bans**, **reset character** (asks first,
      backs up, then level 1 with nothing) and **password reset**. The real-client display still needs checking

## Order of work

1. **Real-client checks:** crafting, quests, PvP/territories, glyph entrances, NPC interaction and equipment persistence.
   Use the detailed steps in COMPLETION-CHECKLIST.md. Lifestone Recall is used from a quickslot, not the skill window.
2. **Native inventory requests:** replay coverage exists for pack moves, splitting and dropping; finish real-client edge-case verification.
3. **Native NPC and quest UI:** dialog choices, the quest log and the remaining trade/allegiance window requests.
4. **Combat depth:** buffs, curses, summons, vulnerability/combination states, ranged and magical creature behavior.
5. **Remaining crafting:** vocation/rating curves, randomized material quality, all obtainable trophy sources and
   retail random item mutations. Base recipe execution and mastery are implemented in 0.4.31.
6. **Original vault content:** interiors, original destinations, shards and progression. Glyph access currently uses
   explicitly labelled Kingsland routes into existing dungeons.
7. **Profession rules and social UI:** remaining race/profession restrictions, friends, emotes, instruments and native panels.
8. **Further quests and kingdom content:** delivery/escort objectives, forts and persistent objectives; expand live updates.

The chat-based allegiance, fellowship, trading, kingdom and PvP services already work in replays; the open work above is
their remaining content, native UI and real-client verification.
