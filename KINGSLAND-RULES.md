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
- **Creature blows:** the creature's recovered damage, times the live world's balance factor for creatures.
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

Each kind has its own wait before the next, and nothing is used up when it would do nothing.

## Health, vigor and regeneration

- Health, vigor and skill credits per level come from the installed level table (`server/PlayerProgression.cs`).
- **Regeneration** (`server/SceneGameplay.cs`), every 2 seconds:
  - vigor +5, in or out of combat;
  - health +2 out of combat only;
  - each modified by the character's active effects (combat and rest have separate effect hooks).

## Death

- **Vitae** (`server/Vitae.cs`). Each death costs 5 points, down to at most 40 below full. Each point is 1% off maximum
  health and vigor. A point comes back for every 1% of the current level's experience span earned. Experience still counts
  in full. A death at another player's hands costs no vitae.
- **Dropped gear** (`server/DeathDropsGameplay.cs`): worn equipment goes into a corpse only its owner can open; the backpack
  and pyreal stay. A **Death Sigil** (vendors: 50 in stock, 30 pyreal each) is used up at death instead, and protects
  equipment and vitae.
- **Attuned gear** (0.4.53): the species' three starting weapons and the Hollow Crown are attuned to their owner. They stay
  worn at death (no corpse takes them) and cannot be given away. Once-only quest rewards are attuned too.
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

## Progression and rewards

- Skill raising, credits and invested experience follow the installed tables. Untraining returns what was invested.
- **Quests:** at most 12 at once. Rewards are fixed per quest, and quests marked "given once" can be done once. Courier
  routes and incursions are Kingsland's own authored content, not recovered retail quests.
- **Loot:** creatures drop from the observed tables, plus graded items from the installed catalog (8 grades). The captured
  frequencies are not retail odds.

## Where retail behaviour is unavailable

These are not in the 2002 data, so Kingsland either uses the rules above or leaves them out:
- the retail hit, damage and defence formulas;
- retail loot odds;
- armour values;
- the vitae rate;
- summoned pets (not part of this client's supported set).
