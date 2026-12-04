"""What the world has, read from the logs of MODAC2_DIAG_AREA (see README.md): creature kinds, people, items and quests."""
import math, os, re

HERE = os.path.dirname(os.path.abspath(__file__))
INV = os.path.join(HERE, "inventory")


def norm(s):
    return re.sub(r"[^a-z0-9]+", "", s.lower())


def lines(name):
    return open(os.path.join(INV, name), encoding="utf-8", errors="replace").read().splitlines()


def coords(text):
    m = re.search(r"([\d.]+)([NS]),\s*([\d.]+)([EW])", text)
    if not m:
        return None
    return (float(m.group(1)) * (1 if m.group(2) == "N" else -1), float(m.group(3)) * (1 if m.group(4) == "E" else -1))


def kinds():
    """{kind name: {low, high, count, outdoors}} of the creatures the world has."""
    out = {}
    for ln in lines("allkinds.log"):
        m = re.search(r"Kind diag: (.+?) L(\d+)-(\d+) x(\d+) \(outdoors (\d+)\)", ln)
        if m:
            out[m.group(1)] = {"low": int(m.group(2)), "high": int(m.group(3)), "count": int(m.group(4)), "outdoors": int(m.group(5))}
    return out


def npcs():
    """A list of {name, identity, at, origin, role, stores, person} for every person or thing of the world that can be spoken to."""
    out = []
    for ln in lines("allnpcs.log"):
        m = re.search(r"Npc diag: (.+?) \| entity 0x(\w+) source 0x(\w+) \| id 0x(\w+) \| cell 0x(\w+) \(.*?\) \| map (.+?) \| (.*?) \| role (\S*) \| stores (\d+) \| person (\d) \| identity 0x(\w+)(?: \| visual 0x(\w+) scale ([\d.]+))?", ln)
        if m:
            out.append({"name": m.group(1), "identity": m.group(11), "at": coords(m.group(6)), "origin": m.group(7), "role": m.group(8), "stores": int(m.group(9)),
                        "person": m.group(10) == "1", "visual": m.group(12) or "", "scale": float(m.group(13) or 1)})
    return out


def items():
    """{normalised name: name} of the items the world can give."""
    out = {}
    for ln in lines("allitems.log"):
        m = re.search(r"Item diag: (.+?) \| entity 0x(\w+)", ln)
        if m:
            out.setdefault(norm(m.group(1)), m.group(1))
    return out


def existing():
    """The normalised titles of every quest the world already offers: the game's own names, the titles they are offered as, and the quests written for it."""
    out = set()
    for ln in lines("quests.log"):
        m = re.search(r"Quest diag: (?:written )?0x\w+ (?:Quest\w+ )?'(.*?)' [A-Z][A-Za-z]+ (?:L|x)\d", ln)
        if m:
            out.add(norm(m.group(1)))
        m = re.search(r"offered as title '(.*)'\s*$", ln)
        if m:
            out.add(norm(m.group(1)))
    return out


ALIASES = {  # the guides' title -> the title the world offers it under (restored under the game's own ids)
    "Arwic Obelisk Search": "Obelisk Search: Arwic", "Esper Obelisk Search": "Obelisk Search: Esper", "Lost Wish Obelisk Search": "Obelisk Search: Lost Wish",
    "Miller of Kehan Quest": "Find the Miller of Kehan", "Cragstone Excavation (Quest)": "Old Cragstone Excavation",
}


def has(existing_titles, title):
    """Whether the world offers a quest by this title: as it stands, under another name (ALIASES), or with the " (in Kingsland: ...)" a stand-in adds."""
    key = norm(title)
    if title in ALIASES and norm(ALIASES[title]) in existing_titles:
        return True
    return key in existing_titles or any(e.startswith(key + "inkingsland") for e in existing_titles)