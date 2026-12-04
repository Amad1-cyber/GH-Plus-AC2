import os
"""Reads each wiki quest's walkthrough for what the game's quest engine can run: kill lists (count + kind), collect lists, the giver; joins them with the world.
Writes wiki_candidates.json and prints how many quests are convertible as they are."""
import json, re, collections

SP = os.path.dirname(os.path.abspath(__file__))
wq = json.load(open(SP + r"\wiki_quests.json", encoding="utf-8"))
INV = os.path.join(os.path.dirname(SP), "inventory")


def norm(s):
    return re.sub(r"[^a-z0-9]+", "", s.lower())


kinds = []
for ln in open(os.path.join(INV, "allkinds.log"), encoding="utf-8", errors="replace"):
    m = re.search(r"Kind diag: (.+?) L(\d+)-(\d+) x(\d+)", ln)
    if m:
        kinds.append(m.group(1))
kind_by_norm = {norm(k): k for k in kinds}
existing = set()
for ln in open(os.path.join(INV, "quests.log"), encoding="utf-8", errors="replace"):
    m = re.search(r"Quest diag: (?:written )?0x\w+ (?:Quest\w+ )?'(.+?)'", ln)
    if m:
        existing.add(norm(m.group(1)))
npcs = collections.defaultdict(list)
for ln in open(os.path.join(INV, "allnpcs.log"), encoding="utf-8", errors="replace"):
    m = re.search(r"Npc diag: (.+?) \| entity 0x(\w+) source 0x(\w+) \| id 0x(\w+) \| cell 0x(\w+) \(([-\d.]+), ([-\d.]+), ([-\d.]+)\) \| map (.+?) \| (.*)$", ln)
    if m:
        npcs[norm(m.group(1))].append({"name": m.group(1), "entity": m.group(3), "map": m.group(9)})

NUMBERS = {"a": 1, "an": 1, "one": 1, "two": 2, "three": 3, "four": 4, "five": 5, "six": 6, "seven": 7, "eight": 8, "nine": 9, "ten": 10, "twelve": 12, "fifteen": 15,
           "twenty": 20, "thirty": 30, "fifty": 50}


def variants(phrase):
    p = phrase.strip(" .,;:)'\"")
    p = re.sub(r"^(?:the|a|an|any|some|of)\s+", "", p, flags=re.I)
    out = [p]
    # plural forms
    for a, b in (("ies", "y"), ("oes", "o"), ("ves", "f"), ("ses", "s"), ("xes", "x"), ("ches", "ch"), ("shes", "sh"), ("s", "")):
        if p.lower().endswith(a) and len(p) > len(a) + 2:
            out.append(p[: -len(a)] + b)
    out.append(re.sub(r"es$", "", p))
    # "Sandy Armoredilloes" -> "Sandy Armoredillo"; "Drudge Outcasts" -> "Drudge Outcast"; drop a leading/trailing class word
    out.append(re.sub(r"\s+(?:Group|Solo)$", "", p, flags=re.I))
    return out


def find_kind(phrase):
    for v in variants(phrase):
        if norm(v) in kind_by_norm:
            return kind_by_norm[norm(v)]
    # a trailing/leading word dropped ("Hamekh Scraven near the outpost" -> by prefix of words)
    words = phrase.strip(" .,;:)").split()
    for n in range(len(words), 0, -1):
        for v in variants(" ".join(words[:n])):
            if norm(v) in kind_by_norm:
                return kind_by_norm[norm(v)]
    return None


VERB = re.compile(r"\b(?:kill|slay|defeat|destroy|exterminate|cull|hunt|eliminate|vanquish|dispatch|take down|killing|slaying|defeating)\b", re.I)
CHUNK = re.compile(r"^(?:at least |about |roughly |a total of |a minimum of |another |more )?(\d+|a|an|one|two|three|four|five|six|seven|eight|nine|ten|twelve|fifteen|twenty|thirty|fifty)\s+(?:level\s+\d+(?:-\d+)?\s+|solo\s+|group\s+|elite\s+|of the\s+|more\s+)*(.+)$", re.I)


def kill_lists(text):
    """Every kill sentence: the (count, phrase) chunks after the verb."""
    out = []
    for sentence in re.split(r"(?<=[.!?])\s+|\n+", text):
        v = VERB.search(sentence)
        if not v:
            continue
        rest = sentence[v.end():]
        rest = re.split(r"\b(?:found|located|near|around|in the|in |at |from |which|that|these|those|east|west|north|south|south|to complete|for the|for this|you will|you'll)\b", rest, maxsplit=1)[0] if False else rest
        chunks = re.split(r",\s*(?:and\s+)?|\s+and\s+|;", rest)
        for ch in chunks:
            ch = ch.strip()
            m = CHUNK.match(ch)
            if not m:
                continue
            n = m.group(1).lower()
            count = int(n) if n.isdigit() else NUMBERS.get(n, 0)
            phrase = re.split(r"\s+(?:found|located|near|around|which|that|from|at|in|on|to|for|within|east|west|north|south)\b", m.group(2), maxsplit=1)[0]
            if count and phrase:
                out.append((count, phrase.strip(" .,;:)'\"")))
    return out


rows = []
stats = collections.Counter()
for q in wq:
    key = norm(q["title"])
    walk = (q["walkthrough"] + " " + q["overview"]).replace("\n", " ")
    kills = []
    unmatched = []
    seen = set()
    for count, phrase in kill_lists(walk):
        k = find_kind(phrase)
        if k:
            if k not in seen:
                kills.append({"kind": k, "count": count}); seen.add(k)
        else:
            unmatched.append(f"{count} {phrase}")
    giver = q["starterName"]
    giver_in_world = bool(giver) and norm(giver) in npcs
    row = {"title": q["title"], "region": q["region"], "group": q["group"], "level": q["level"], "giver": giver, "giverAt": q["starterAt"], "giverInWorld": giver_in_world,
           "existing": key in existing, "kills": kills, "unmatchedKills": unmatched[:6], "xp": q["xp"], "rewards": q["rewards"], "repeat": q["repeat"], "type": q["type"]}
    rows.append(row)
    stats["total"] += 1
    stats["existing"] += row["existing"]
    if not row["existing"]:
        stats["missing"] += 1
        stats["missing + giver in world"] += giver_in_world
        stats["missing + kills matched"] += bool(kills)
        stats["missing + kills matched + giver in world"] += bool(kills) and giver_in_world
        stats["missing + kills matched + giver has coordinates"] += bool(kills) and bool(q["starterAt"])
        stats["missing + unmatched kill phrases only"] += (not kills) and bool(unmatched)
json.dump(rows, open(os.path.join(SP, "wiki_candidates.json"), "w", encoding="utf-8"), indent=1, ensure_ascii=False)
for k, v in stats.items():
    print(f"{k:50s} {v}")
