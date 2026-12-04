"""A compact table of the wiki quests that are not yet in the world: python -I table.py REGION [OFFSET] [COUNT] [CHARS] [GROUPSUBSTRING]
REGION is Osteth, Omishan, "Linvak Massif", Arramora, Knorr or none. Marks the giver [W] when a person of that name is in the world."""
import json, os, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))
INV = os.path.join(os.path.dirname(HERE), "inventory")


sys.path.insert(0, os.path.dirname(HERE))
import inventory as inv  # noqa: E402

norm = inv.norm
wq = json.load(open(os.path.join(HERE, "wiki_quests.json"), encoding="utf-8"))
npcs = {norm(n["name"]) for n in inv.npcs()}
existing = inv.existing()
# what the authored batches already cover
done = set()
import glob, importlib.util
for path in sorted(glob.glob(os.path.join(os.path.dirname(HERE), "author_*.py"))):
    spec = importlib.util.spec_from_file_location(os.path.basename(path)[:-3], path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    for q in module.QUESTS:
        done.add(norm(q["title"]))
        for alias in q.get("aliases", []):
            done.add(norm(alias))
        for r in q.get("rows", []):
            done.add(norm(r["title"]))
region = sys.argv[1]
offset = int(sys.argv[2]) if len(sys.argv) > 2 else 0
count = int(sys.argv[3]) if len(sys.argv) > 3 else 25
chars = int(sys.argv[4]) if len(sys.argv) > 4 else 300
group = sys.argv[5].lower() if len(sys.argv) > 5 else ""
rows = [q for q in wq if (q["region"] == region or (region == "none" and not q["region"])) and not inv.has(existing, q["title"]) and norm(q["title"]) not in done
        and group in (q["group"] or "").lower()]
print(len(rows), "quests left in", region)
for q in rows[offset: offset + count]:
    w = re.sub(r"\s+", " ", q["walkthrough"]).strip()
    o = re.sub(r"\s+", " ", q["overview"]).strip()
    giver = q["starterName"] or q["starter"]
    mark = "[W]" if q["starterName"] and norm(q["starterName"]) in npcs else "[-]"
    print(f"## {q['title']} | {q['group']} | L{q['level']} {q['type']} | {giver} {mark} {q['starterAt'] or ''} | rep {q['repeat']} | xp {q['xp']} | rew {q['rewards']}")
    print(f"   {(o + ' || ' if o else '')}{w[:chars]}")
