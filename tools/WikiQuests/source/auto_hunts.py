"""Candidates for plain hunts ("Eliminate 10 X for an experience reward"): the missing wiki quests whose walkthrough names one kind and a count, whose giver the world has
(or the guide places), with a level and an experience number. Prints them for review; with --write also writes ../author_hunts.py (standIn=True for creatures the world lacks).
python -I auto_hunts.py [--write]"""
import glob, importlib.util, json, os, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
sys.path.insert(0, ROOT)
import inventory as inv  # noqa: E402

norm = inv.norm
wq = json.load(open(os.path.join(HERE, "wiki_quests.json"), encoding="utf-8"))
npcs = {}
for n in inv.npcs():
    npcs.setdefault(norm(n["name"]), []).append(n)
existing = inv.existing()
kinds = inv.kinds()
kind_by_norm = {norm(k): k for k in kinds}
done = set()
for path in sorted(glob.glob(os.path.join(ROOT, "author_*.py"))):
    if path.endswith("author_hunts.py"):
        continue
    spec = importlib.util.spec_from_file_location(os.path.basename(path)[:-3], path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    for q in module.QUESTS:
        done.add(norm(q["title"]))

HUNT = re.compile(r"^(Dispatch|Eliminate|Exterminate|Fracture|Puncture|Rout|Perforate|Unravel|Vaporize|Destroy|Annihilate|Crush|Cull|Eradicate|Slay|Thin|Clear|Purge|Smite|Shatter|Scourge|Raze) ", re.I)
KILL = re.compile(r"\b(?:eliminate|kill|slay|destroy|defeat|exterminate)\s+(\d+)\s+((?:[A-Z][\w'’-]*\s*){1,4})", re.I)
NUM = re.compile(r"(\d[\d,]{3,})")


def singular(p):
    p = p.strip()
    for a, b in (("ies", "y"), ("oes", "o"), ("ves", "f"), ("ses", "s"), ("xes", "x"), ("ches", "ch"), ("shes", "sh"), ("men", "man"), ("s", "")):
        if p.lower().endswith(a) and len(p) > len(a) + 2:
            return p[: -len(a)] + b
    return p


def find_kind(phrase):
    words = phrase.strip().split()
    for n in range(len(words), 0, -1):
        cand = " ".join(words[:n])
        for v in (cand, singular(cand)):
            if norm(v) in kind_by_norm:
                return kind_by_norm[norm(v)]
    return None


def level_of(q):
    if q["level"]:
        return q["level"]
    m = re.search(r"@\s*L?v?\s*(\d{2})", q["xp"] or "")
    return int(m.group(1)) if m else 0


def xp_of(q):
    # "3% XP, capped at 15,455,108 @ 52", "2% (Cap: 192,409,110 @ L62)", "4,000,000", "From 3.5% (52,216,230 @ L55) to ..."
    s = q["xp"] or ""
    for m in NUM.finditer(s):
        v = int(m.group(1).replace(",", ""))
        if v >= 1000:
            return v
    return 0


rows = []
for q in wq:
    title = q["title"]
    if inv.has(existing, title) or norm(title) in done or not HUNT.match(title):
        continue
    walk = re.sub(r"\s+", " ", q["walkthrough"] + " " + q["overview"])
    m = KILL.search(walk)
    if not m:
        continue
    count = int(m.group(1))
    phrase = re.split(r"\s+(?:for|in|on|near|which|that|from|at|appear|spawn|found|are|can|these|those|of any kind|of any)\b", m.group(2).strip(), flags=re.I)[0].strip(" .,;")
    giver = q["starterName"]
    at = q["starterAt"]
    found = npcs.get(norm(giver)) if giver else None
    level, xp = level_of(q), xp_of(q)
    if not giver or count < 3 or not phrase or not found or not level or not xp or norm(title) in ("culldegeneratemucor", "culldevolvedmucor"):
        continue  # (only givers the world has; the culls of Hakata are written out in author_batch3)
    kind = find_kind(phrase)
    rows.append(dict(title=title, giver=giver, giver_in_world=bool(found), at=at, level=level, xp=xp, repeat=q["repeat"], count=count, phrase=phrase, kind=kind, region=q["region"],
                     start=q["start"], group=q["group"], type=q["type"]))
for r in rows:
    print(f"{r['title']:44s} | {r['region'][:9]:9s} | L{r['level']:<3d} | {r['giver'][:24]:24s} {'[W]' if r['giver_in_world'] else str(r['at']):>14s} | xp {r['xp']:>12,} | {r['count']:2d} {r['phrase']} -> {r['kind'] or 'STAND-IN'}")
print(len(rows), "candidates")
if "--write" in sys.argv:
    out = ['"""Wiki quests, plain hunts (2 December 2026): written by source/auto_hunts.py from the guides\' walkthroughs and reviewed by hand. A creature the 2002 data lacks is stood in for by a kind of\nsimilar level near the giver, and the title says so."""', "", "QUESTS = ["]
    for r in rows:
        kind = r["kind"] or r["phrase"]
        place = r["start"].strip() or r["region"]
        text = (f"{r['giver']} wants {r['count']} {kind if r['kind'] else r['phrase']} put down ({place}). Every kill counts; then go back to {r['giver']}.")
        entry = {"title": r["title"], "giver": r["giver"], "level": r["level"], "xp": r["xp"], "repeat": r["repeat"] or "6 days", "kills": [(kind, r["count"])], "text": text}
        if not r["kind"]:
            entry["standIn"] = True
        if not r["giver_in_world"]:
            entry["at"] = tuple(r["at"])
        out.append("    " + json.dumps(entry, ensure_ascii=False).replace('"kills": [["' + kind + '"', '"kills": [("' + kind + '"').replace(', ' + str(r["count"]) + ']]', ', ' + str(r["count"]) + ')]').replace("true", "True").replace("false", "False") + ",")
    out.append("]")
    open(os.path.join(ROOT, "author_hunts.py"), "w", encoding="utf-8", newline="\n").write("\n".join(out) + "\n")
    print("wrote author_hunts.py")
