"""Parse the archived AC2 wiki quest pages into one dataset (wiki_quests.json).

usage: python -I parse_wiki.py PAGES_DIR [PAGES_DIR2 ...] OUT.json
Each page's text (saved by wikifetch.py) gives the infobox fields, the overview and the walkthrough; the index page ("Quests") gives the
region and group of each quest by the header it stands under.
"""
import html, json, os, re, sys

dirs = sys.argv[1:-1]
out = sys.argv[-1]

FIELDS = ["Requirements", "Minimum Level", "Intended Level", "Type", "Start Location", "Quest Starter", "Time Limit", "Repeat Time",
          "XP Reward", "Other Rewards", "Related Quests"]
COORD = re.compile(r"(\d+(?:\.\d+)?)\s*([NS])\b[\s,x]*?(\d+(?:\.\d+)?)\s*([EW])\b", re.I)


def title_of(filename):
    t = filename[:-4] if filename.endswith(".txt") else filename
    t = t.rstrip("_")
    t = re.sub(r"_27", "'", t)
    t = re.sub(r"_28", "(", t)
    t = re.sub(r"_29", ")", t)
    t = t.replace("_", " ").strip()
    return t


def norm(s):
    return re.sub(r"[^a-z0-9]+", "", s.lower())


pages = {}
for d in dirs:
    for fn in sorted(os.listdir(d)):
        if not fn.endswith(".txt"):
            continue
        txt = open(os.path.join(d, fn), encoding="utf-8", errors="replace").read()
        if len(txt) < 80 or txt.startswith("ERROR"):
            continue
        pages[norm(title_of(fn))] = (title_of(fn), txt)

# ---- the index: region and group by header -------------------------------------------------------------------------------
region_of = {}
index = None
for key, (t, txt) in pages.items():
    if t in ("Quests",):
        index = txt
if index:
    region = group = ""
    for line in index.splitlines():
        s = line.strip()
        m = re.match(r"^(Global|Osteth|Omishan|Linvak Massif|Arramora|Knorr)\b.*\((\d+) Quests?\)", s)
        if m and not s[0].isdigit():
            region, group = m.group(1), ""
            continue
        m = re.match(r"^([A-Z][A-Za-z' ,&.-]+?)\s*\((\d+)(?: Quests?)?\)\s*(?:-.*)?$", s)
        if m and region:
            group = m.group(1).strip()
            continue
        k = norm(s)
        if k in pages and k not in region_of and region:
            region_of[k] = (region, group)


def coords(text):
    m = COORD.search(text or "")
    if not m:
        return None
    n = float(m.group(1)) * (1 if m.group(2).upper() == "N" else -1)
    e = float(m.group(3)) * (1 if m.group(4).upper() == "E" else -1)
    return [n, e]


rows = []
for key, (t, txt) in sorted(pages.items(), key=lambda kv: kv[1][0]):
    if t in ("Quests", "Quest List", "Osteth Quests", "Ringway"):
        continue
    lines = [ln.rstrip() for ln in txt.splitlines()]
    info = {}
    over = []
    walk = []
    mode = "pre"
    for ln in lines:
        s = ln.strip()
        if re.match(r"^Quest Overview\b", s):
            mode = "over"
            continue
        if re.match(r"^Walkthrough\b", s):
            mode = "walk"
            continue
        if re.match(r"^(Related Items|Maps|Lore & Dialog|Dialog|Rewards)\b", s) and mode == "walk":
            mode = "post"
            continue
        m = re.match(r"^(" + "|".join(FIELDS) + r")\s*:\s*(.*)$", s)
        if m and mode in ("over", "pre", "walk"):
            if m.group(1) not in info:
                info[m.group(1)] = m.group(2).strip()
            continue
        if mode == "over" and s:
            over.append(s)
        elif mode == "walk" and s:
            walk.append(s)
    if not info and not walk:
        continue
    starter = info.get("Quest Starter", "")
    name_only = re.sub(r"\s*[,(]?\s*\d+(?:\.\d+)?\s*[NS].*$", "", starter).strip(" ,.(")
    lvl = re.search(r"(\d+)", info.get("Requirements", "") + " " + info.get("Minimum Level", ""))
    rows.append({
        "title": t,
        "region": region_of.get(key, ("", ""))[0],
        "group": region_of.get(key, ("", ""))[1],
        "level": int(lvl.group(1)) if lvl else 0,
        "requirements": info.get("Requirements", info.get("Minimum Level", "")),
        "type": info.get("Type", ""),
        "start": info.get("Start Location", ""),
        "starter": starter,
        "starterName": name_only,
        "starterAt": coords(starter),
        "timeLimit": info.get("Time Limit", ""),
        "repeat": info.get("Repeat Time", ""),
        "xp": info.get("XP Reward", ""),
        "rewards": info.get("Other Rewards", ""),
        "related": info.get("Related Quests", ""),
        "overview": " ".join(over)[:600],
        "walkthrough": "\n".join(walk)[:6000],
    })

with open(out, "w", encoding="utf-8") as f:
    json.dump(rows, f, ensure_ascii=False, indent=1)
print(len(pages), "pages;", len(rows), "quests; in the index:", sum(1 for r in rows if r["region"]))
by = {}
for r in rows:
    by[r["region"] or "(none)"] = by.get(r["region"] or "(none)", 0) + 1
print(by)
