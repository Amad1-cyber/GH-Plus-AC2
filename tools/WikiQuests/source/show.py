import os
"""python -I show.py CHARS TITLE [TITLE ...]: the wiki quest's fields and the start of its walkthrough."""
import json, re, sys

SP = os.path.dirname(os.path.abspath(__file__))
wq = {q["title"]: q for q in json.load(open(SP + r"\wiki_quests.json", encoding="utf-8"))}
chars = int(sys.argv[1])
for t in sys.argv[2:]:
    q = wq.get(t)
    if not q:
        hits = [k for k in wq if t.lower() in k.lower()]
        if not hits:
            print("## NOT FOUND:", t)
            continue
        q = wq[hits[0]]
    w = re.sub(r"\s+", " ", q["walkthrough"]).strip()
    o = re.sub(r"\s+", " ", q["overview"]).strip()
    print(f"## {q['title']} | {q['region']}/{q['group']} | L{q['level']} {q['type']} | starter: {q['starter']} | start: {q['start']} | tl {q['timeLimit']} | rep {q['repeat']} | xp {q['xp']} | rewards: {q['rewards']}")
    if o:
        print("   overview:", o[:240])
    print("   walk:", w[:chars])
