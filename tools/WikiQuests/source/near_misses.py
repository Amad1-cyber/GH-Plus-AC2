"""The kill phrases of the missing wiki quests that match no creature of the world, with the world's closest kind names (difflib) beside them.
python -I near_misses.py [MIN_QUESTS]   needs wiki_candidates.json (extract.py makes it)."""
import difflib, json, os, re, sys, collections

HERE = os.path.dirname(os.path.abspath(__file__))
INV = os.path.join(os.path.dirname(HERE), "inventory")
rows = json.load(open(os.path.join(HERE, "wiki_candidates.json"), encoding="utf-8"))
kinds = []
for ln in open(os.path.join(INV, "allkinds.log"), encoding="utf-8", errors="replace"):
    m = re.search(r"Kind diag: (.+?) L(\d+)-(\d+) x(\d+)", ln)
    if m:
        kinds.append(m.group(1))


def singular(p):
    for a, b in (("ies", "y"), ("oes", "o"), ("ves", "f"), ("ses", "s"), ("xes", "x"), ("ches", "ch"), ("shes", "sh"), ("s", "")):
        if p.lower().endswith(a) and len(p) > len(a) + 2:
            return p[: -len(a)] + b
    return p


counts = collections.Counter()
quests = collections.defaultdict(list)
for r in rows:
    if r["existing"]:
        continue
    for u in r["unmatchedKills"]:
        phrase = re.sub(r"^\d+\s+", "", u)
        phrase = re.sub(r"\s+(of any kind|These are.*|will appear.*|with \d.*)$", "", phrase)
        if len(phrase.split()) > 5 or phrase.lower() in ("health", "monster", "times", "group", "of each", "glyph used"):
            continue
        counts[phrase] += 1
        quests[phrase].append(r["title"])
lower = {k.lower(): k for k in kinds}
for phrase, n in counts.most_common():
    sing = singular(phrase)
    near = difflib.get_close_matches(sing.lower(), list(lower), n=3, cutoff=0.55)
    words = [k for k in kinds if sing.split()[-1].lower() in k.lower()][:4]
    print(f"{n:2d}  {phrase:40s} -> {', '.join(lower[x] for x in near) or '-':60s} | same last word: {', '.join(words) or '-'}  | {quests[phrase][0]}")
