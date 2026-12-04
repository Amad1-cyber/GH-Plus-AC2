"""The people the wiki quests name that the world has, but not where the guides put them (a person the game placed in a gathering near Arwic, say).
python -I misplaced.py [MIN_DISTANCE_IN_MAP_UNITS]"""
import json, math, os, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))
import inventory as inv  # noqa: E402

norm = inv.norm
wq = json.load(open(os.path.join(HERE, "wiki_quests.json"), encoding="utf-8"))
people = {}
for n in inv.npcs():
    people.setdefault(norm(n["name"]), []).append(n)
limit = float(sys.argv[1]) if len(sys.argv) > 1 else 3.0
seen = set()
for q in wq:
    name = q["starterName"]
    at = q["starterAt"]
    if not name or not at or norm(name) in seen:
        continue
    found = people.get(norm(name))
    if not found:
        continue
    seen.add(norm(name))
    best = min(found, key=lambda n: math.hypot(n["at"][0] - at[0], n["at"][1] - at[1]) if n["at"] else 1e9)
    d = math.hypot(best["at"][0] - at[0], best["at"][1] - at[1]) if best["at"] else 1e9
    if d > limit:
        print(f"{name:34s} guide {at[0]:6.1f},{at[1]:6.1f} | world {best['at'][0]:6.1f},{best['at'][1]:6.1f} ({d:5.1f} away; {len(found)} of that name; {best['origin'][:34]}) | {q['title']}")
