"""Turns the authored wiki quests (author_*.py) into content/wiki-quests.json and content/wiki-places.json, checking each against the world.

usage: python -I generate.py [--check]        (see README.md)
  inputs : inventory/{allnpcs.log, allkinds.log, allitems.log, quests.log}  what MODAC2_DIAG_AREA=npcs: / kinds / items / quests print
           author_*.py                                                      the facts and words of each quest: giver, kinds, counts, level, xp, repeat, text
  outputs: ../../server/content/wiki-quests.json and wiki-places.json (set WIKIGEN_CONTENT to write elsewhere), identities.json
A quest is left out, with the reason printed, when a creature kind is not in the world, a giver is neither in the world nor given a place, or its title is already a quest.
"""
import glob, importlib.util, json, math, os, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))
INV = os.path.join(HERE, "inventory")
CONTENT = os.environ.get("WIKIGEN_CONTENT", os.path.normpath(os.path.join(HERE, "..", "..", "server", "content")))
IDENTITIES = os.path.join(HERE, "identities.json")
FIRST_IDENTITY = 0x4CF21001


sys.path.insert(0, HERE)
import inventory as inv  # noqa: E402

norm, coords = inv.norm, inv.coords

# ---- the world as it is -----------------------------------------------------------------------------------------------
kinds = inv.kinds()
npcs = inv.npcs()
npc_names = {}
for n in npcs:
    npc_names.setdefault(norm(n["name"]), []).append(n)
identity_count = {}
for n in npcs:
    identity_count[n["identity"]] = identity_count.get(n["identity"], 0) + 1
items = inv.items()
existing = inv.existing()
# ---- the identities of the people added (stable from one run to the next) ---------------------------------------------
identities = json.load(open(IDENTITIES, encoding="utf-8")) if os.path.exists(IDENTITIES) else {}


def identity_of(name):
    if name not in identities:
        used = {int(v, 16) for v in identities.values()}
        n = FIRST_IDENTITY
        while n in used:
            n += 1
        identities[name] = "0x%08X" % n
    return identities[name]


# ---- authored quests ----------------------------------------------------------------------------------------------------
def load_authored():
    quests = []
    for path in sorted(glob.glob(os.path.join(HERE, "author_*.py"))):
        spec = importlib.util.spec_from_file_location(os.path.basename(path)[:-3], path)
        module = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(module)
        quests.extend(module.QUESTS)
    return quests


INVARIANT = ("Scraven", "Mucor", "Vermin", "Shreth", "Keerik", "Awaro-bal", "Rea-bal", "Nefane", "Niffis")


def plural(kind):
    k = kind
    if k.endswith(INVARIANT):
        return k
    if k.endswith("y") and not k.endswith(("ay", "ey", "oy", "uy")):
        return k[:-1] + "ies"
    if k.endswith(("x", "ch", "sh", "ss")):
        return k + "es"
    if k.endswith("s"):
        return k
    if k.endswith("man"):
        return k[:-3] + "men"
    return k + "s"


used_models = set()
moved = set()


def nearest_person(at):
    """The nearest ordinary person (no shop, a name of their own, one body of that look, not yet a model of another added person) to a place: their look is copied."""
    best = None
    for n in npcs:
        # role "scripted" with one of the two looks of the ordinary people (1F000023, 1F000024): a "native" one is an installed object-person (a spectre, a spirit, a stone), and the rest are golems, shadows and the like
        if not n["person"] or n["role"] != "scripted" or n["stores"] != 0 or n["at"] is None or identity_count.get(n["identity"], 0) != 1 or n["identity"] in used_models \
                or n["visual"] not in ("1F000023", "1F000024") or n["scale"] != 1:
            continue
        d = math.hypot(n["at"][0] - at[0], n["at"][1] - at[1])
        if best is None or d < best[0]:
            best = (d, n)
    return best


def repeat_minutes(spec):
    if isinstance(spec, int):
        return spec
    total = 0
    for n, unit in re.findall(r"(\d+)\s*(day|hour|minute)", spec.lower()):
        total += int(n) * {"day": 1440, "hour": 60, "minute": 1}[unit]
    return min(total, 7 * 24 * 60)


quests = load_authored()
families, places, report, placed_names = [], [], [], {}
seen_titles = set()
for q in quests:
    title = q["title"]
    why = []
    if title in seen_titles:  # two batches wrote the same quest: the family's slot (its quest ids) is by title, so the second would take the first's ids
        raise SystemExit(f"{title}: written twice in author_*.py; keep one (and move its givers with `move` from the other quest)")
    seen_titles.add(title)
    if inv.has(existing, title) or any(inv.has(existing, r["title"]) for r in q.get("rows", [])):
        why.append("its title is already a quest")
    kills = q.get("kills", [])
    wanted = [k for k, _ in kills] + [k for r in q.get("rows", []) if not r.get("standIn") for k in r.get("kinds", [])]
    stand = q.get("standIn", False)  # a kind of similar level near the giver stands in for creatures the world lacks (the quest says so)
    for kind in dict.fromkeys(wanted):
        if kind not in kinds and not stand:
            why.append(f"no {kind} in the world")
    giver = q["giver"]
    # a giver the quest adds itself ("people") counts as placed
    giver_in_world = bool(npc_names.get(norm(giver))) or giver in placed_names or any(person["name"] == giver for person in q.get("people", []))
    place = None
    if not giver_in_world:
        at = q.get("at")
        if at is None and q.get("near"):
            ref = npc_names.get(norm(q["near"]))
            if ref and ref[0]["at"]:
                dn, de = q.get("offset", (0.1, 0.1))
                at = (round(ref[0]["at"][0] + dn, 1), round(ref[0]["at"][1] + de, 1))
        if at is None:
            why.append(f"{giver} is not in the world and has no place")
        else:
            place = at
    reward = q.get("reward", "")
    if reward and norm(reward) not in items:
        report.append(f"  note: {title}: the game has no '{reward}', experience only")
        reward = ""
    elif reward:
        reward = items[norm(reward)]
    for r in q.get("rows", []):
        if r.get("reward") and norm(r["reward"]) not in items:
            report.append(f"  note: {title}: the game has no '{r['reward']}', experience only")
            r.pop("reward")
    if why:
        report.append(f"LEFT OUT {title}: {'; '.join(why)}")
        continue
    # the giver, once
    if place is not None and giver not in placed_names:
        source = nearest_person(place)
        if source is None:
            report.append(f"LEFT OUT {title}: nobody in the world to copy {giver}'s look from")
            continue
        used_models.add(source[1]["identity"])
        row = {"name": giver, "copyOf": "0x" + source[1]["identity"], "identity": identity_of(giver), "north": place[0], "east": place[1],
               "topics": q.get("giverLines", [])}
        if q.get("giverText"):
            row["text"] = q["giverText"]
        places.append(row)
        placed_names[giver] = (place, source[1]["name"], round(source[0], 1))
    # people the world has but the game put elsewhere (a gathering near Arwic): moved to where the guide has them
    for mv in q.get("move", []):
        if mv["name"] not in moved:
            places.append({"name": mv["name"], "move": True, "north": mv["at"][0], "east": mv["at"][1]})
            moved.add(mv["name"])
    # the other people and the objective points of the quest, placed where the guide has them
    for person in q.get("people", []):
        if person["name"] in placed_names or npc_names.get(norm(person["name"])):
            continue
        source = nearest_person(person["at"])
        if source is None:
            report.append(f"  note: {title}: nobody to copy {person['name']}'s look from, so they are left out")
            continue
        used_models.add(source[1]["identity"])
        places.append({"name": person["name"], "copyOf": "0x" + source[1]["identity"], "identity": identity_of(person["name"]), "north": person["at"][0], "east": person["at"][1],
                       "topics": person.get("lines", [])})
        placed_names[person["name"]] = (person["at"], source[1]["name"], round(source[0], 1))
    for point in q.get("points", []):
        row = {"name": point["name"], "look": point.get("look", "Teaching Stone"), "north": point["at"][0], "east": point["at"][1], "text": point.get("text", "")}
        places.append(row)
    level = q.get("level", 0)
    xp = q.get("xp", 0)
    repeat = repeat_minutes(q.get("repeat", 0))
    once = q.get("once", False)
    story_xp = {"xpPercent": q["xpPercent"]} if q.get("xpPercent") else {"xp": xp}
    if "rows" in q:  # hand-written rows (collect parts and the like): used as given
        rows = [dict(r) for r in q["rows"]]
    elif "collect" in q:  # one collect row: kinds, goal, item, chance
        c = q["collect"]
        rows = [{"key": title, "title": title, "type": "collect", "level": level, "kinds": c["kinds"], "goal": c["goal"], "item": c["item"], "chance": c.get("chance", 0.5),
                 "text": q["text"], "repeatMinutes": repeat, "once": once, **story_xp}]
        if stand and not any(k in kinds for k in c["kinds"]):
            rows[0]["standIn"] = True
    elif "visits" in q:  # a story whose parts are errands: each to a person or a place, in any order
        rows = [{"key": title, "title": title, "type": "story", "level": level, "text": q["text"], "repeatMinutes": repeat, "once": once, **story_xp}]
        previous = None
        for v in q["visits"]:
            part = {"key": f"{title}: {v['receiver']}", "title": f"{title}: {v['receiver']}", "type": "visit", "receiver": v["receiver"], "level": level, "xp": 1, "after": title,
                    "text": v.get("text", f"Take it to {v['receiver']}.")}
            if v.get("parcel"):
                part["parcel"] = v["parcel"]
            # "chain": one leg at a time, each place giving the way to the next (the quest log holds only twelve, and a story of six tombs would take seven of them)
            if q.get("chain") and previous is not None:
                part["giver"] = previous["receiver"]; part["after"] = previous["key"]; part["afterDone"] = True
            rows.append(part)
            previous = part
    elif len(kills) == 1:
        kind, count = kills[0]
        rows = [{"key": title, "title": title, "type": "kill", "level": level, "kinds": [kind], "goal": count, "text": q["text"], "xp": xp, "repeatMinutes": repeat, "once": once}]
        if stand and kind not in kinds:
            rows[0]["standIn"] = True
    else:
        rows = [{"key": title, "title": title, "type": "story", "level": level, "text": q["text"], "repeatMinutes": repeat, "once": once, **story_xp}]
        for kind, count in kills:
            part = {"key": f"{title}: {kind}", "title": f"{title}: {kind}", "type": "kill", "level": level, "kinds": [kind], "goal": count,
                    "text": f"Defeat {count} {plural(kind)} for {giver}.", "xp": 1, "after": title}
            if stand and kind not in kinds:
                part["standIn"] = True
            rows.append(part)
    if reward:
        rows[0]["reward"] = reward
        if q.get("rewardText"):
            rows[0]["rewardText"] = q["rewardText"]
    families.append({"family": title, "giver": giver, "quests": rows})
    report.append(f"ok  {title} ({len(rows)} row{'s' if len(rows) != 1 else ''}) given by {giver}{' (placed)' if place is not None else ''}")

# ---- the family slots: a quest's id is its family's slot and its row, kept for good (what players have done is saved under it) --------------------------------
SLOTS = os.path.join(HERE, "slots.json")
slots = json.load(open(SLOTS, encoding="utf-8")) if os.path.exists(SLOTS) else {}
for family in families:
    if family["family"] not in slots:
        slots[family["family"]] = max(slots.values(), default=-1) + 1
    family["slot"] = slots[family["family"]]
# ---- write ------------------------------------------------------------------------------------------------------------
about_q = ("Quests of the 2002 game that the old guides describe, in Kingsland's words: who gives each, what it asks, its level, experience and how often it comes round. "
           "Same rows as retail-restored.json (type kill, collect, visit, escort, story); each family is one giver's quest. Generated by tools/WikiQuests; a person who is not in "
           "the installed data is added in wiki-places.json at the place the guides give.")
about_p = ("The people the wiki quests need that the installed data never placed, set at the map places the old guides give (the look of the nearest ordinary person is copied, "
           "the words are Kingsland's own). Same rows as quest-places.json. Generated by tools/WikiQuests.")
if "--check" not in sys.argv:
    os.makedirs(CONTENT, exist_ok=True)
    json.dump({"about": about_q, "families": families}, open(os.path.join(CONTENT, "wiki-quests.json"), "w", encoding="utf-8", newline="\n"), indent=1, ensure_ascii=False)
    json.dump({"about": about_p, "places": places}, open(os.path.join(CONTENT, "wiki-places.json"), "w", encoding="utf-8", newline="\n"), indent=1, ensure_ascii=False)
    json.dump(identities, open(IDENTITIES, "w", encoding="utf-8", newline="\n"), indent=1)
    json.dump(slots, open(SLOTS, "w", encoding="utf-8", newline="\n"), indent=1)
print("\n".join(report))
print(f"{len(families)} families, {sum(len(f['quests']) for f in families)} quest rows, {len(places)} people placed")
for name, (at, model, dist) in placed_names.items():
    print(f"  placed {name} at {at[0]}N/E {at[1]}, looking like {model} ({dist} map units away)")
