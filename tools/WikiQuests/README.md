# tools/WikiQuests

Restores quests of the 2002 game that the installed data does not tell (it holds names and ids; the words and tasks lived on Turbine's servers) from the old guides of the
Asheron's Call 2 wiki, in Kingsland's own words. It writes `server/content/wiki-quests.json` (quests, run by `RestoredQuestGameplay.cs` with ids from `0x4B800000`) and
`server/content/wiki-places.json` (the people and objective points they need, placed by `QuestPlaces.cs`). Nothing here ships: the two JSON files do.

## How it works

1. **The world's inventory** (`inventory/`): what `MODAC2_DIAG_AREA=quests`, `npcs:`, `kinds` and `items` print from a copy of the server *without* the wiki files (so the
   wiki's own quests do not count as already there). Rebuild it with a scratch server whenever the world changes (`dotnet publish server -o SCRATCH`, delete
   `SCRATCH/content/wiki-*.json`, run the server with the variable set and `--dats` the installed world copy; each mode prints and returns).
2. **The guides** (`source/wiki_quests.json`, 391 quests: giver, place, level, experience, repeat time, rewards, walkthrough; made from archived wiki pages by
   `source/parse_wiki.py`). `source/table.py REGION` lists what is not yet restored, `source/show.py TITLE...` reads a quest in full, `source/misplaced.py` lists
   people the world has away from where the guides put them.
3. **The authored batches** (`author_batchN.py`): one entry per quest with the facts from the guide (giver, place, level, experience, repeat time, creatures and counts)
   and Kingsland's own words. `generate.py` checks each against the inventory and writes the two JSON files (`--check` only reports). A quest is left out, with the reason
   printed, when a creature kind is not in the world (unless it says `standIn=True`: a kind of similar level near the giver stands in, and the title says so), when its giver is
   neither in the world nor given a place, or when its title is already a quest.
4. `coverage.py` writes `COVERAGE.md`: every quest of the guides' list, and whether the world has it or why not yet.

## What an entry may hold

| Field | Meaning |
| --- | --- |
| `title`, `giver`, `level`, `xp` (or `xpPercent`), `repeat` ("6 days", "2 hours", minutes), `text` | the quest |
| `kills=[(kind, count), ...]` | a hunt; several kinds make a story whose parts are the hunts |
| `collect=dict(kinds, goal, item, chance)` | a quest item some creatures' corpses hold |
| `visits=[dict(receiver, parcel, text)]`, `chain=True` | a story of errands to people or places (in any order, or one leg at a time) |
| `rows=[...]` | rows written out as `retail-restored.json` has them (chains, collect parts, `giver` and `after`/`afterDone` per row) |
| `at=(north, east)` | where the giver is added, when the world does not have them (the look of the nearest ordinary person is copied) |
| `giverLines`, `people`, `points`, `move` | the giver's own words; other people added; objective points (a stone to touch); a person the game put elsewhere, moved to the guide's place |
| `reward` | an item of the game's data by name (else experience only, said in the report) |
| `standIn=True` | creatures the 2002 data lacks: a kind of similar level near the giver stands in |

The quest log holds twelve (`QuestGameplay.MaxActiveQuests`), and a story takes one entry for itself and one for each part: a long story is made of legs, one at a time (`chain`).
Gold is not paid (Kingsland's gold is on a different scale from the guides'), nor are recipes, mounts or buffs: those rewards are left out and the experience is the guides'.

Rules learnt on the way (each cost a build):

* **Experience in percent** ("2% (Cap: 5,007,346 @ L50)") is that percentage of the 2002 level table's step at the quest's own level (`PlayerProgression`: the step of level 50 is
  250,367,320, so 2% is 5,007,346: the guides' caps agree). Use the figure for the quest's level, not the cap of a higher one; where a guide gives no experience, set it near its
  neighbours' (said in the batch's header).
* **A family's title is its id for good** (`slots.json`): two batches must not write the same quest (`generate.py` stops). A quest that already exists live and whose giver should
  stand elsewhere only needs a `move` on another quest of the batch.
* **A chain row** has the giver of the leg before it; when a hunt came first (no previous person) the row has no `giver` at all and the family's giver gives it: never `"giver": null`
  (ContentReplay reads that as a person who is not in the world). A leg that hands something to the same person who gave it is an errand to oneself: fold it into the next leg.
* **Two people of one name** (Araton stands at the gypsies' camp and in the Lugian halls): the quest goes to the one with the lowest actor id; check with `@goto NAME`.
* A creature of a kind the world has only indoors (`outdoors 0` in the inventory) is a real kind, so no stand-in is made for it; the hunt is in the dungeon.

## Checks

`tests/GameplayReplay wiki` plays these quests (a kill quest, a story with a placed giver, errands, a chain of tombs, a farm's chain, a chest as an objective point, hunts of moved and
added givers), and `tests/ContentReplay` checks that every person and point stands where the file puts it and every giver, receiver and creature is in the world. Run the replays
with `MODAC2_CLASSIC_START=1`.
