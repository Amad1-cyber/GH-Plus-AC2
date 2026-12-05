# Kingsland's rules: where the 2002 game files say nothing

The installed 2002 client and its data hold the world, the items and the skills, but not most of the server's formulas
(retail ran them on Turbine's servers). Each rule below is **Kingsland's own**, chosen for this world and named as such. The
source file holds the exact rule. Rules in `server/content/*.json` can be changed and take effect at the next server start.

## Hitting and missing

- **Ratings** (`server/CombatRules.cs`). A player's rating for a skill is level × 8 + the skill's rank × 4 + mastery
  (ranks of the three mastery skills × 2.4, 4.4 and 6.4) + profession mastery × 2.4, then any active effect on that skill.
  A creature's rating is its level × 8, then its effects.
- **Hit chance:** 75% + 50% × (attack − defence) / (attack + defence), held between 5% and 95%. Equal ratings hit three
  times in four. The examination panel quotes the same number the swing is rolled against.

## Damage

- **Player blows:** 8 + level × 2 + the attack skill's rank × 3, plus a crafted weapon's bonus. Then active effects, then the
  live world's balance factor for players (`content/updates.json`).
- **Off-hand blows** (`server/OffhandCombat.cs`): half of 8 + level × 2 + the off-hand weapon's bonus, rolled separately
  with the main blow.
- **Creature blows:** the creature's recovered damage, times the live world's balance factor for creatures: **0.75** since
  0.9.0 build 202 (update 1; 0.7 from update 2), by your answer of 4 December, after the real game showed a character losing to
  creatures of its own level (at level 10 about 33 a blow taken against 24 given).
- **Dungeon wardens** (`server/DungeonBossGameplay.cs`): each dungeon's strongest creature as an "Elder" one: 3 more levels,
  1.5 × damage, 4 × experience, back 10 minutes after its defeat, and **its creature's own health** since 1.0.3 (your "reduce
  the wardens health by 3/4th of subtraction", 4 December: the 4 × health it had, less three quarters).
- **Critical hits** (`server/CriticalHits.cs`): 5% of hits, or 15% for skills whose own description mentions critical
  strikes. A critical does 1.5 × the damage (rounded half up) and always at least 1 more than a normal hit.
- **Armour** (`server/content/combat.json`). Each piece worn on the body gives armour by the first word of its name found
  in the list (plate 14, scale 12, chain or mail 10, studded 8, bone or carapace 7, leather or hide 5, fur 4, robe or cloth
  2, …; anything else 3). A shield in the off hand adds by its name (fortress 12, grand or tower 10, kite, steel or stone
  8, …). A blow then does damage × 100 / (100 + armour), rounded down, at least 1. Authored items can set their own armour
  (the Hollow Crown's defence 2).

## Blocking, parrying and spells (0.4.47)

- **Blocks** (`server/CombatDefence.cs`). A creature's melee blow that would land is blocked by a shield in the off hand.
  The chance is 10% + 1% per point of the shield's armour, at most 25%.
- **Parries:** with no shield, a melee weapon in the main hand parries 8% of such blows. 30% of parries counter at once
  for half of 8 + level × 2.
- **Casters** (`server/content/creature-roles.json`). Creatures named Sorcerer, Shaman, Warlock, Mystic or Druid keep their
  distance and cast from up to 18 m when they can see their target. Armour stops half of a spell, and spells cannot be
  blocked or parried.

## Consumables (0.4.45)

Every vendor sells them (`server/content/consumables.json`):
- **Healing draughts:** 40, 100 or 240 health at once.
- **Vigor draught:** 90 vigor at once.
- **Healing kit:** 160 health, out of combat.
- **Traveller's ration:** 6 health and vigor every 2 seconds for 30 seconds, at rest.
- **Cabbage** and **Bread Loaf** (0.4.69): 3 and 4 health and vigor every 2 seconds for 20 and 24 seconds, at rest.

Each kind has its own wait before the next, and nothing is used up when it would do nothing.

## Health, vigor and regeneration

- Health, vigor and skill credits per level come from the installed level table (`server/PlayerProgression.cs`).
- **Regeneration** (`server/SceneGameplay.cs`), every 2 seconds:
  - vigor +5, in or out of combat;
  - health +2 out of combat only;
  - each modified by the character's active effects (combat and rest have separate effect hooks).

## Starting weapons (0.5.1 build 154)

New characters receive the installed 2002 item record itself and the item is bonded to its owner. Humans receive one of the
installed starter bow, sword or staff at random. The installed Lugian and Tumerok starter sets contain no bow or staff, so those
species receive their native starter sword. The custom Holy/Unholy vendor names and descriptions are not used for starter gear.
This changes item selection only; no retail combat formula is inferred or added.

## Death

- **Vitae** (`server/Vitae.cs`). Each death costs 5 points, down to at most 40 below full. Each point is 1% off maximum
  health and vigor. A point comes back for every 1% of the current level's experience span earned. Experience still counts
  in full. A death at another player's hands costs no vitae.
- **Dropped gear** (`server/DeathDropsGameplay.cs`): worn equipment goes into a corpse only its owner can open; the backpack
  and pyreal stay. A **Death Sigil** (vendors: 50 in stock, 30 pyreal each) is used up at death instead, and protects
  equipment and vitae.
- **Attuned gear** (0.4.53; starter kit selection updated in 0.5.1 build 154): a character's one selected starter weapon and the Hollow Crown are attuned to their owner. They stay
  worn at death (no corpse takes them) and cannot be given away, traded, dropped or sold (0.5.2 build 157: the ground and the
  money bag took them before). Once-only quest rewards are attuned too.
- **Every death leaves a corpse** (0.4.53). One that holds nothing (all worn gear attuned, or a Death Sigil spent) lies where
  its owner fell for 3 minutes and is not saved. Every corpse, a creature's too, opens its loot window, empty or not.

## Enemies

- **Noticing** (`server/CreatureAggression.cs`). A creature notices a player within its recovered perception, capped at
  48 m, whom it can see and reach, **whatever their levels** (0.4.53; until then only players at most 2 levels below it). It
  does so only from home: within 2 m of where it was placed.
- **Anger** (0.4.53): noticing someone, or struck by a blow, a skill or an effect, a calm creature takes its fighting stance
  at once and taunts where its model has the 2002 taunt.
- **Stalking** (0.4.53): it follows its prey at 4 m/s while it can see them within 80 m, past its recovered leash. Out of
  sight it goes where it last saw them; after 10 seconds without seeing them it gives up. It hunts no further than 160 m from
  home. A running player (10-14 m/s) gets away. It walks home at 3 m/s and, home again, heals fully.
- **Fleeing** (0.4.53): at 15% of its health a creature flees straight away from its attacker for 6 seconds, once a life,
  without striking. Wardens, world events' creatures and creatures indoors (the server knows no walls there) do not flee.
  When the flight ends, an attacker within 20 m has kept after it: it turns at bay and fights to the death. From one who let
  it go it retreats home, wounded; it recovers only after 30 seconds left alone, and found again it fights to the death.
- **Out of reach:** a player's auto-attack waits for a target that has gone out of reach and strikes again once it is back.
- **Reach** (0.4.54): every player attack reaches at least 4.5 m, a creature's melee reach (4 m) and a little for the lag of
  position reports; longer when the data says so (a staff's bolt 20 m, a Human's arrow 80 m). The weapon's own skill on the
  attack button is the weapon's basic attack.
- **No fight starts and no blow lands** while a player is arriving: the scene is being drawn, then for 10 seconds after.
- **Reach and sight:** a creature reaches only a player outdoors when it is outdoors, or in its own room or a room it sees.
  Outdoors, a wall, building or rock between them blocks noticing and blows.
- **Going round** (`server/CreaturePath.cs`, 0.4.51). Outdoors a creature's step may not pass through a wall, building,
  rock or tree (judged at eye height, as sight is). A blocked creature tries steps turned 35, 70 and 105 degrees to either
  side and keeps to the side it chose while it is still blocked. With no way round it takes the straight step. Indoors the
  step is straight: the server knows the rooms but not their walls.

## Escorts and world objectives (0.4.52)

- **Escorts** (`server/EscortGameplay.cs`). The giver follows 3 m behind the player at a walk (2 m every half second), round
  obstacles as creatures go. Within the quest's radius of its place (8 m for The Pilgrim's Road) the escort is done; the giver
  waits there for 60 seconds to be spoken to, then goes home. More than 60 m apart for 30 seconds, the player dead or out of
  the world: the giver goes home, and the quest can be set out on again. One escort per giver at a time.
- **World objectives** (`server/WorldObjectives.cs`). A kill of the objective's kind by anyone counts. Everyone is told at a
  quarter, a half and three quarters, and when it is met. Its reward (more experience for every kill, for some hours) is
  not added to an event's: the best of the two counts. After its repeat days it begins again from nothing.

## Magic (0.4.51)

- **A basic attack with a staff** is the race's own magic auto-attack from the installed data (Human, Lugian and Tumerok
  AutoAttackMissile 1 to 3, in turn). Its reach is the data's: 20 m. The damage is a player blow's (above).
- **What the game is told:** each spell's story carries the spell's own attack hooks with the roll's result, so the game
  draws the effects the data names for a hit, a critical or a miss. That is the data's, not Kingsland's; only the hit roll is
  Kingsland's (above).

## The game's own vitals, and the low-point curve that is off (0.4.93)

The 2002 game's level table gives a new character 100 health and 100 vigor, and creatures have their own health. Kingsland's
own **low-point curve** (0.4.59, `server/KingslandScale.cs`: 10 health and 25 vigor at level 1, creatures and blows scaled to
match, 3.62% more a level) is **off** since 0.4.93 (2 December 2026, "if the game world and players and creatures did not have
the current health system and vigor system at low points, disable it and re-enable the 2002 version of vitals"). Off:
- a character has the table's health and vigor (100 and 100 at level 1), a creature its own health, and a blow its own damage;
- the starting roll below does not alter health or vigor, and the starting weapon does what the 2002 weapon does (no fixed 1 to 2);
- a character saved on the curve is brought back to the game's units once, at its next entry (health divided by the curve at its
  level, vigor times 4, the rolled start and the starting weapon's fixed damage taken off).
The host can turn the curve back on with the environment setting `MODAC2_KINGSLAND_SCALE=1` (the replays do; so the tables
elsewhere in these notes, which are in the curve's units, hold for that setting).

## A new character (0.4.69; historical kit superseded in 0.5.1 build 154)

`server/StartingRoll.cs` and `server/StartingKitGameplay.cs`. Once, when the character is made:
- **Maximum health** 5 to 20 and **maximum vigor** 5 to 20, at random (**only with the curve on**, `MODAC2_KINGSLAND_SCALE=1`:
  by default a character has the level table's own start, 100 and 100). Each level after keeps the difference from the level
  table's own start.
- **20 to 100 experience** to spend on skills, and **35 to 75 pyreal gold**.
- **The kit** (the build-107 selection, replaced by the build-154 rules above):
  - the older Kingsland selection was a bow, dagger or wand and included custom Holy/Unholy naming. Build 154 instead gives
    the installed 2002 weapon record itself: Humans receive a Sapling Bow, Rusty Sword or Apprentice Staff at random;
    Lugians receive a Shortsword and Tumeroks a Hook Sword because their installed starter sets have no bow or staff. The
    selected weapon is bonded to its owner and uses the installed item data. No retail combat formula is inferred.
  - two Healing Draughts, two Vigor Draughts, a Cabbage, a Bread Loaf, a Death Sigil, a Torch, a Beginner's Manual, and an attuned Salvaging Kit (given once at entry);
  - a cloth hat, gloves, boots, tunic and pantaloons, worn and attuned (the species' own starter pieces under Kingsland's
    names; armour 2 each). The 2002 data has no hat model, so the hat shows nothing yet.
- `MODAC2_CLASSIC_START=1` keeps the start from before (10 and 25, the species' three weapons, the health potion); the replays
  use it.

**The armsmongers** (`server/content/holy-arms.json`; roster updated in 0.5.1 build 154): Moken in the Tumeroks' starting
hall and Azeen at the Lugian halls sell 15 weapons, each in a holy and an unholy make, for 5 gold, attuned to the buyer.
Amekin's Arwic placement and shop entry were removed in build 154. A bought weapon grows with its wielder; choosing a role
is buying its weapon.

## The deep places (0.4.80 and 0.4.81)

- **Dungeon floors** (`SurfacePlacement.RoomFloors`): a dungeon room's mesh also holds the outside of its rock block, so the
  largest upward polygon is the rock's top, not the cave's floor. A creature or an arrival stands on a floor with the room's own
  roof over it (the lowest large one), so everything is *in* the cave.
- **Restored dungeons** (`content/dungeon-restore.json`, `LiveWorld.AddRestoredDungeons`): 40 dungeons of the 2002 data with
  creatures of kinds the world already has, a warden, a chest, a portal in the hall and an exit back like every dungeon; the world
  tops each up with its own kin (`FillQuietInteriors`). `content/dungeons.json` names are guesses, as the data names no dungeon.
- **Torches** (`TorchGameplay.cs`, `DungeonProps.cs`): a dungeon is dark; arriving in one hands over the game's Torch (0x47001274)
  and holds it in a free hand, `@torch` anywhere, and every new character's kit has one. Two Standing Torches (the Torch's look
  on its item class, turned upright) stand beside each dungeon's way in and its warden's chest.
- **Gold for moccasins** (`LootGameplay.cs`): the Initiate Moccasins in the 2002 loot tables are pyreal gold, three a level of the
  creature (at least 5), paid to the killer.
- **Removed props** (`content/removed-props.json`): kinds of object taken out of named landblocks at start-up (Cragstone's).

## Attributes (0.4.69; off since 0.4.93)

**Off by default** (2 December 2026, "if the 2002 version did not have attributes, disable the attributes from the system"): the
2002 game's data and text name no Strength, Intellect, Wisdom or the rest, so none is given, none changes a blow, a health or a
vigor, the Examine panel shows no attributes line, and `@attributes` says so. A character's earlier points stay in its save,
unused. The host can turn them back on with `MODAC2_ATTRIBUTES=1` (the replays do). What follows is how they work when on.

`server/CharacterAttributes.cs`. Every character has eight, each 1 at the start. **Every level gives 5 points**, each to an
attribute drawn at random in proportion to what it already has, so the dominant ones grow most and the lesser ones now and
then. A character made before gets the points of every level it has. What a point above the first does:

| Attribute | Effect | Most |
|---|---|---|
| Strength | melee blows +0.4% | +60% |
| Coordination | missile blows +0.4% | +60% |
| Intellect | magic blows +0.4% | +60% |
| Endurance | maximum health +0.5 | none |
| Will | maximum vigor +0.5 | none |
| Speed | blows 0.2% quicker | a quarter |
| Focus | critical hits +0.1% | +10% |
| Wisdom | experience +0.2% | +25% |

A starting weapon's 1 to 2 is not changed by them. `@attributes` tells them; the Examine panel shows anyone's.





## The Messenger (0.4.95)

- **Accounts, not characters** (`server/Tunnel/MessengerStore.cs`, `MessengerHost.cs`, `social.json` beside `accounts.json`): each account has up to 50 friends (accounts of the world with a password) and up to 200 waiting messages. A message is 1 to 500 characters, at most 30 a minute from one account, to any account of the world; it waits until the receiver's Player confirms it. Adding a friend leaves them a note.
- **Presence:** offline, online (a Messenger session of the account is open on the bridge) or in the game (it is playing through the bridge).
- **Protocol** (`BridgeAuth.cs`): the greeting's bit 4; `MessengerAccount` (10) opens a session after the password proof; `MessengerRequest` (12), `MessengerReply` (13) and `MessengerPush` (14) carry JSON; requests `contacts`, `add`, `remove`, `send`, `waiting`, `ack`.

## The Arwic start, allegiance and quest titles (0.4.94)

- **The start area** (`server/StartArea.cs`, `content/start-area.json`): the 160 m round the first spawn at Arwic has none of Kingsland's own crafting objects: no Crafting Hall (four Hall Forges, the Acid Spring and Lumber Camp by them), no Communal Forge beside its vendors; the forges of the other towns and the mining stones beside the camps stay. `MODAC2_START_AREA_OBJECTS=1` builds them (the tests). The lifestone added there at 0.4.67 is removed (`content/lifestones.json` "removed": characters bound where it stood are bound beside the nearest one left); Mijeeko and her hunt are out of update 1.
- **@maxlevel** (GM mode only, `GameMasterGameplay.cs`): the maximum level, 50, with every level's skill credits and maximums.
- **Allegiance in the game's window** (`SocietyGameplay.cs`): SwearAllegiance, AcceptVassal, DeclineVassal and BreakAllegiance (0x8203000A, 0x8203001C, 0x82030029, 0x82030009) do what `@swear`, `@patron` and `@break` do; the patron's game is sent its Accept and Decline dialog (RequestVassal 0x8203002F), both games Patron_SwearDone (0x8203002D) and Vassal_SwearDone (0x82030033). An oath may be offered from 30 m.
- **Quest titles** (`server/QuestTitles.cs`): the Quest window's title line holds 11.9 ems of its type (Times Bold widths); the journal is sent each title shortened to fit (the "(in Kingsland: ...)" note, the small words after the first, what comes before a colon, then three dots), and the full title is the first line of the text.
- **Quest audit** (`server/QuestAudit.cs`): `MODAC2_QUEST_AUDIT=file.tsv` writes every quest, where its people and creatures stand, its journal title and what is wrong.

## Kingdoms (0.4.93)

A kingdom is joined from **level 10** again (`content/kingdoms.json` `shrineLevel`, 10; 0.4.75 had it, 0.4.79 lifted it to none, 0.4.93
restored it after the 2002 text was found: "You must be at least level ... to join a Kingdom", string table 0x2500000F). A stone or
shrine tells a lower character that text; `@pledge` refuses it the same; the shrine's skills, and taking or holding a territory,
are also for level 10 and more.

## Hunger and thirst (retired in build 145)

The custom 0.4.71 survival meters were removed to keep the world closer to the retail 2002 game. Characters no longer
accumulate hunger or thirst; there are no decay ticks, warnings, combat penalties, regeneration penalties, `@hunger` command,
or Examine-panel rows. Legacy values in saved character files are ignored. Healing and vigor consumables continue to work,
and meals retain their out-of-combat health and vigor recovery. The Water Flask, which only restored thirst, is no longer sold.

## Treasure chests (0.4.73)

`server/TreasureChestGameplay.cs`: the data's own Tier 1 to 8 Chests, one beside every dungeon warden (tier 1 + level/8, at most 8)
and every vault shard. A full chest gives its opener tier x (5 + level) pyreals and 2 + tier/3 pieces of treasure in its tier's
grade; it fills again 30 minutes after it is opened (one opener at a time).

## Crafting costs and salvage

- Installed and Armoury recipes spend one unit of each required ingredient. The equipment worked on by recipes such as dyes is
  retained. The forge's crafting bench and `@recipe` show the amounts that Kingsland spends.
- Double-click the Salvaging Kit, then within 20 seconds click a piece of equipment in your backpack to salvage it. The kit has unlimited uses.
  `@salvage NAME` previews the yield and `@salvage` within 10 seconds confirms it.

## The 2002 item properties and crafting mutations (0.5.3 build 158)

`server/RetailItemProperties.cs`, `server/LootGameplay.cs`, `server/CraftingGameplay.cs`, `server/Crafting.cs`. From the installed data:
- **The properties:** the treasure system's 20 `Eff_Tsys_Item_*` records, each with its own name and range. Armour: of Durability
  1-3%, of Hardening 3-5%, of Renitence 6-7%, of Impenetrability 7-9%, of Imperviousness 10-12%. Weapon damage: of Flesh-Ripping 1-3%,
  of Bone-Splitting 4-6%, of Bloodthirst 7-8%, of Spine Snapping 9-11%, of Soul-Rending 12-14%. Weapon speed: of Balance 1-2% up to
  of Alacrity 9-10%. Vigor savings: of Plate 1-2% up to of Ether 9-10%. The data gives armour and damage as multipliers (1.01 to 1.14)
  and speed and vigor cost as reductions (1 to 10); Kingsland applies each as that many percent on its own armour, damage, attack
  speed and vigor-cost rules. Examining an item names its property, the percent and the 2002 effect.
- **Treasure:** graded treasure (Sturdy and up) carries one property its kind can hold (a weapon's damage, speed or vigor cost; a
  shield's armour or vigor cost; armour's armour), named after it: "Fine Leather Jerkin of Durability". **Kingsland's own:** the tier
  each grade gives (Sturdy and Fine 1, Superior 2, Exquisite 3, Masterwork 4, Heroic and Legendary 5) and one property an item; the
  2002 treasure tables were the server's. Jewelry and authored pieces carry none.
- **Crafting:** 343 recipes carry a MutateRecipeAction whose BiasProfile names the properties it mutates (each weighted 1000) and a
  quality (50 to 500). Every successful craft of a weapon, shield or armour carries one of the named properties its item can hold, at
  the quality's tier (Kingsland's: 1-100 tier 1 up to 401 and above tier 5), anywhere in its range. A craft that comes out better
  than its recipe (Kingsland's roll) also gets the recipe's own superior outcome: its `Eff_Crafted*Mod` bonus (Fortification:
  armour, Bloodthirst: damage), that recipe's magnitude in percent, for the data's 302,400 seconds (3.5 days); 333 recipes have one.
  The replays' steady crafting takes the first property and the range's least.
- **Not supported:** the elemental and draining properties that act on a struck target (Fire, Ice, Lightning, Poison, Disease and
  the like) and the jewelry defences (Guardianship, Preservation, Shielding).

## Trophies, heads and body parts (0.4.73)

`server/TrophyGameplay.cs`, `server/BodyPartsGameplay.cs`.
- **Trophies:** the 18 creature trophies the game's own recipes call for (133 recipes). Every creature leaves one of its own kind's
  (the trophy's name without its last word, found in the creature's name) 15% of the time, besides its loot table.
  A trophy of a kind this world does not have falls from its kin sharing the kind's last word (0.5.3: Cloud Tyrant Blood from any
  Tyrant), and the Slithis Scale, whose creatures the 2002 world never placed, from Thornlings (Kingsland's stand-in), so every
  supported recipe can be made.
- **Heads:** every humanoid enemy (by name: Drudges, Burun, Banderlings, Sclavus, Crones, Revenants, Moarsmen, Monouga, undead,
  casters, bandits …) leaves its head. A townsperson who gives hunts pays half the kill's experience for it.
- **Parts:** a critical, or a blow of a fifth of its health, cuts off an arm, leg, hand or abdomen (at most 3 a creature).
- **Prices:** a head 2 + level/3 gold, a part 1 + level/5, a trophy 3. Parts roast (`@cook`) into Roasted Meat (food 30%).

## The backpack (0.4.69)

`server/Backpack.cs`: **250 items** (42 before). Loot, purchases, crafting, pickups and the development aids stop at 250; the
game is told the size at every login.

## Progression and rewards

- **The level cap is 50** (`PlayerProgression.MaximumLevel`), the 2002 content's highest level (recipes and treasure "Level
  50", the highest vault "Level 42+"), by your "level cap the game at level 50" of 4 December 2026 (0.9.0 build 203). From that
  morning until then it was 150, the last level of the table Kingsland uses (a later retail database's, through Pyrealium);
  experience earned past level 50 is kept, and the table's higher levels wait for the expansion's data.
  A quest, portal, recipe or item asking for more than 50 asks for 50 instead (`PlayerProgression.Reachable`, 1.0.0 build 205):
  42 quests from the guides and the world's hunts are written for levels 51 to 60, and none of them is locked for ever.
- Skill raising, credits and invested experience follow the installed tables. Untraining returns what was invested.
- **Quest windows and effects (build 200):** a quest's offer, its hand-in and a sign's words also open the 2002 game's own message
  window (DisplayMessage 0x82120024, an OK window; `@windows off` keeps them to chat), and the game's own quest effects play on the
  character: QuestBestow when it is given, QuestAdvance at each step, QuestComplete at the hand-in (the player body's effect table
  0x1E000057). The 2002 client has no general yes/no window, so choices stay in chat (`@reply`, double-clicks).
- **Quests:** at most 12 at once. Rewards are fixed per quest, and quests marked "given once" can be done once. Courier
  routes and incursions are Kingsland's own authored content, not recovered retail quests.
- **Loot:** creatures drop from the observed tables, plus graded items from the installed catalog (8 grades). The captured
  frequencies are not retail odds.
- **Gathering:** mining sites have four shared uses. Woodcutting with `@chop` has six shared uses per outdoor landblock.
  Both refill ten minutes after the last successful harvest. Each successful swing awards 10 Craft XP to Mining or
  Woodcutting. A swing that yields nothing leaves the remaining uses and experience unchanged. `@survey [NAME]` reports
  up to five sites within 250 metres, including their remaining uses or time until they refill.
- **Gathered material quality** (build 166). Mining and woodcutting roll one quality per harvest. The chance of improved
  quality is 10% with a lesser tool and no vocation levels. Each higher tool grade adds 3 percentage points, and the first
  20 vocation levels add 1 point each. The lowest quarter of the improvement rolls yield Choice material, and the lowest
  roll with a Greater tool yields Exceptional material. Fine, Choice and Exceptional add 1, 2 and 3 crafting rating per
  unit. Gathered quality stacks separately and adds to any purity earned through refining. The bonus applies to recipe
  requirements expressed as material rating.

## Buying and selling (build 174)

- **Buying:** what each vendor asks comes from the 2002 store records (in pyreals; Kingsland's chat says "gold"). Kingsland's
  own wares (consumables, death sigils, tools, the holy and unholy arms) have Kingsland's prices.
- **Selling:** the 2002 data holds no item value and no vendor rate (its 1,719 quality records have none: they were
  Turbine's server data), so a vendor pays, for each piece (`server/SaleRules.cs`, the same in the shop window and on the
  money bag): half what that vendor asks for the same item; otherwise a quarter of the lowest price any vendor of the world
  asks; otherwise, for gear, 3 and 2 more for each treasure grade; otherwise 1. Heads, body parts and trophies keep their own
  prices (below). No sale pays more than a vendor asks, so buying to sell back never gains. Attuned gear and quest items are
  not sold.
- **Trading between players:** the game's own trade window moves exactly what both accepted, once (both accepting at the same
  moment, or an accept sent again, trades nothing more). A trade ends, with nothing moved, when either player leaves the world, dies or
  walks off; since 0.9.0 build 201 the partner's window closes at once when the asker logs off (before, it stayed open until the
  partner acted). Attuned gear cannot be offered.

## Where retail behaviour is unavailable

These are not in the 2002 data, so Kingsland either uses the rules above or leaves them out:
- the retail hit, damage and defence formulas;
- retail loot odds and what vendors paid for items (see Buying and selling);
- armour values;
- the vitae rate;
- summoned pets (not part of this client's supported set);
- retail creature special-ability scripting and indoor navigation meshes (beyond Kingsland's line-of-sight and room-floor checks);
- later-era systems absent from the 2002 client (`0x23000112` mounts, Hero skills, Craft 2.0 Spellbinding/Trophy-to-Totem, lodestones).

## Harmful effects, curses and vulnerabilities (0.5.00 / 0.5.0 build 143)

- **Creature afflictions** (`server/CreatureAfflictions.cs`, `content/creature-roles.json` `afflicts`): a creature role naming an `afflicts` skill (`Warlock`: Flame Bolt `0x59`; `Sorcerer`: natural-armor curse `0x70`) applies that skill's harmful over-time, stun and modifier effects from the installed 2002 records at the creature's level when its spell lands.
- **Stacking and immunity** (`SkillEffects.cs` `StunRule`): an active effect with the same record or equivalence class and stats refreshes instead of stacking; player stuns are capped at **4 seconds** and grant **6 seconds** of stun immunity after ending so stuns cannot be chained; damage over time leaves health at 1 or more.
- **Skill scaling and vulnerabilities** (`SkillEffect.DamageFactor` / `VulnerabilityFactor`): `Combat_DamageMod` (`0x301F5`) scales skill damage multiplicatively (`1.0 + offset`), and `NaturalArmor` (`0x40125`) debuffs scale damage taken by afflicted creatures as well as players.
- **Movement effects** (build 166). The installed skill records provide separate velocity and acceleration scales by skill
  rank. Player skills such as Sprint send both scales to the game, and the server restores normal movement when the effect
  ends. A snared enemy takes shorter steps. A rooted enemy stays in place and can still strike a target in range.
- **Weapon speed, armour and vigor cost** (build 172), each read from its own installed record and lasting 60 seconds:
  **Leaden Weapon** multiplies the time between the target's blows by 1.2 at rank 1 to 2.0 at rank 50 (a creature's
  2-second blow, a player's weapon pace); **Tattercoat** multiplies the target's armour by 0.9 to 0.4 (a creature takes
  up to twice the damage, as with the natural-armour curse); **Imbalance** multiplies the target's skill vigor costs by
  1.2 to 2.1. Each factor is held between 0.2 and 5 (armour between 0.25 and 4).
- **Skill lists** (build 172): **Ataxia** and **Fling Sand** lower three skill ratings by 10 at rank 1 to 200 at rank 50
  (Ataxia 60 s, Fling Sand 30 s); the same reader now also applies three helpful lists the server had skipped: **Clear
  Minds** (+10 to +100 for 10 minutes), **Honed Control** (+20 to +200 for 2 minutes) and **Protecting the Flock** (the
  three defence ratings, +10 to +100 for 5 minutes).
- **What is left out, and why.** Of the 527 effects the 720 player-trainable skills put on a target, 176 harmful ones are
  applied. Most of the other harmful ones (Deep Wound, Cripple, Crush, Gore, Confuse, Daze, Blood Feast and 90 more) are,
  in the installed records, the effect class's default numbers and nothing else: 30 seconds, no stat, no magnitude. What
  they did was Turbine's server script, which the 2002 client's files do not hold, so Kingsland does not invent it; NpcTests
  counts the applied ones so a change shows.

## Day, night and weather (build 172)

- **The clock.** A game day is 7,347 seconds (about 2 h 2 min), from the 2002 calendar (GameTime 0x35000000). The game adds
  the calendar's zero time, 4,893 seconds, before it takes the hour, so server time 0 is 16:00; the server's log and World
  Craft's start hour count it (`WorldClock.ZeroTime`). The hour carries on across restarts, following the real clock.
- **Weather is the game's own.** Each day the 2002 game takes one sky from its list: in the installed data a day with a
  shower round noon (12:00 to 14:24, fog closing to 250 m) and a clear day, half each. Kingsland leaves that list as it is.
  A world author can give a Remastery copy more weather with World Craft (Climate > Dynamic weather): morning mist, a drizzly
  afternoon and a midday storm, with a weight for each kind of day. Players see it only with the same edited game copy; the
  server sends no weather.

## World Craft regions

- **Triggers, barriers and hazards** (build 167). Each region is a box. A trigger posts its message as a player enters,
  including when one position report crosses the whole box. A barrier returns the player to their last accepted position
  and lets a player already inside leave. A kill region uses the normal death rules, including Death Sigils.
- **PvP**. A Safe region permits agreed duels, including where it overlaps a Conflict region. Conflict regions use
  the host's existing PvP rules. Authored region boxes do not claim territory or place forts. Indoor regions apply to
  their named cell.

- **Grade 1 authoring (local build 171).** An authored hunt belongs to its selected NPC placement. It counts defeats of the chosen creature kind and uses the usual quest journal and hand-in. Authors may set a one-time reward of experience and a specific catalog item. Created people use their own dialogue and may be given merchant stock. Players must be alive and within four metres to read a sign or take a placed item.
- **Chosen loot (local build 171).** A creature's chosen items replace its ordinary loot roll. Glyph and quest drops still follow their own rules. Corpse loot belongs to the player with kill credit. An authored chest reserves its chosen items for its opener. Chests and placed items start stocked at server startup and replenish after 30 minutes. Placed items go through the usual pack capacity and save checks.
- **Terrain (local build 171).** World Craft saves terrain edits as a draft and exports a separate `cell_1.dat`. The host and its players use game copies with matching archives when testing that world. The installed archive supplies the available heights and materials.

## Kingsland 1.0.00 scope freeze

Kingsland `1.0.00` targets a complete, stable *Asheron's Call 2: Fallen Kings* world for the **installed 2002 client (`2.0.20.6330`)**:
- **In scope:** 2002 combat, skills, effects, loot, shops (`ShopWindowGameplay`), crafting bench (`CraftBenchWindow`, 1-unit recipe/imbuing costs and click-to-salvage kit), quests/retold & wiki quests, dungeons, kingdoms (from level 10), fellowships, allegiance (`Social > Allegiance` presence & XP up), Messenger & friends list (`Player`), LAN + Cloudflare tunnel hosting, World Craft editor (including terrain formations), and optional local Remastery (up to Grade 10 grass draw distance, Very High landscape, and even ground cover).
- **Explicitly deferred beyond `1.0.00`:** later-client systems (`mount` riding, Hero system, Craft 2.0 Spellbinding), rollout of a modified terrain archive on Kingsland, and multi-server scaling.
- **Decided on 4 December 2026 (your answers):** also after `1.0.00`, and out of the release checklist's count: summoned pets, 24/7 hosting without the host PC, the cloud image and its restore check, a later-compatible client path, Grade 3-style graphics and editor targets, more content after the stable core, and scaling. No code signing for `1.0.00`. **In `1.0.00`:** World Craft's land editing for Server Tool worlds (a separate `cell_1.dat` that the world's server and players share; Kingsland's own land unchanged) and **dynamic weather**, limited to what the 2002 client's sky, fog, rain and wind can show.
