import os
"""Print compact briefs of wiki quests for authoring: python -I brief.py REGION [GROUP-substring] [offset] [count] [chars]"""
import json, re, sys

SP = os.path.dirname(os.path.abspath(__file__))
wq = json.load(open(SP + r"\wiki_quests.json", encoding="utf-8"))
an = {e["title"]: e for e in json.load(open(SP + r"\wiki_analysis.json", encoding="utf-8"))}
region = sys.argv[1]
group = sys.argv[2] if len(sys.argv) > 2 and sys.argv[2] != "-" else ""
offset = int(sys.argv[3]) if len(sys.argv) > 3 else 0
count = int(sys.argv[4]) if len(sys.argv) > 4 else 20
chars = int(sys.argv[5]) if len(sys.argv) > 5 else 520
rows = [q for q in wq if (q["region"] == region or (region == "none" and not q["region"])) and group.lower() in (q["group"] or "").lower() and not an.get(q["title"], {}).get("existing")]
print(len(rows), "quests match (not already in the world)")
for q in rows[offset: offset + count]:
    w = re.sub(r"\s+", " ", q["walkthrough"]).strip()
    o = re.sub(r"\s+", " ", q["overview"]).strip()
    print(f"## {q['title']} | {q['group']} | L{q['level']} {q['type']} | starter: {q['starter']} | start: {q['start']} | tl {q['timeLimit']} | rep {q['repeat']} | xp {q['xp']} | rewards: {q['rewards']} | related: {q['related']}")
    print(f"   overview: {o[:200]}")
    print(f"   walk: {w[:chars]}")
