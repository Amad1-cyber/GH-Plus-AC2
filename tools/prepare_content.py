"""Export reference metadata; the server separately validates assets against the 2002 DATs.

Adapted data is AGPL-3.0-only, from third_party/pyrealium (see its LICENSE).
Run with Python 3; no external packages or game asset copies are needed.
"""
import json
import hashlib
import re
import sqlite3
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
db = sqlite3.connect(":memory:")
db.row_factory = sqlite3.Row
db.executescript((ROOT / "third_party/pyrealium/src/Pyrealium-main/content/content.sql").read_text(encoding="utf-8"))

def rows(query):
    return [dict(row) for row in db.execute(query)]

def plain(name):
    return re.sub(r'\s*\[[A-Za-z]{1,4}\]', '', name or '').strip()

dialogue = json.loads(db.execute("SELECT body FROM content_document WHERE name='npc-dialogue-v1.json'").fetchone()[0])
catalog = {p['entity']: dict(entity=p['entity'], visual=p['visual'], name=p['name'], role=p['role'],
                          topics=[t['text'] for t in p['topics'] if t['kind']=='information_only'], source='npc-dialogue-v1')
           for p in dialogue['profiles']}
definitions = {int(r['entity'], 16): r for r in rows('SELECT * FROM definition')}
def npc(entity, name, source, role='scripted'):
    if entity in catalog:
        return
    definition = definitions.get(entity, {})
    visual = int(definition.get('visual') or '0', 16)
    catalog[entity] = dict(entity=entity, visual=visual, name=plain(name), role=role, topics=[], source=source)

# NPC identities also appear in vendor definitions, hunt givers and the archived placement hints.
# Do not treat every named non-combat object as a person (there are bushes, workshops and scenery).
for entity, definition in definitions.items():
    if re.search(r'\b(vendor|trainer|citizen)\b', plain(definition['label']), re.I):
        npc(entity, definition['label'], 'definition', 'vendor' if 'vendor' in definition['label'].lower() else 'scripted')
for hint in rows("SELECT * FROM placement_hint WHERE what='start NPC'"):
    if hint['entity']:
        npc(int(hint['entity'], 16), hint['name'], 'NPC placement hint')
audit_path = ROOT / 'third_party/pyrealium/src/Pyrealium-main/content/npc-dialogue-v1.audit.json'
for entry in json.loads(audit_path.read_text(encoding='utf-8'))['entries']:
    if not entry['entities']:
        # A server-only identity for a known name with no recovered definition. Never sent as a client entity.
        entity = 0x47F00000 | (int.from_bytes(hashlib.sha256(entry['name'].encode()).digest()[:4], 'little') & 0xFFFFF)
        if entity in catalog:
            raise ValueError('NPC identity collision: ' + entry['name'])
        npc(entity, entry['name'], 'unresolved archived NPC name')

data = {
    "source": "Pyrealium content.sql; AGPL-3.0-only; assets checked at runtime against installed DATs",
    "objects": rows("SELECT o.* FROM world_object o JOIN world_pack p ON p.name=o.pack "
                    "WHERE o.pack NOT IN ('training-world','human-shelter-world','capture-spawns','capture-spawns-upstream','bundled-world') "
                    "ORDER BY p.ord,o.ord"),
    "creatures": rows("SELECT * FROM creature_combat"),
    "skills": rows("SELECT * FROM skill WHERE file='7230/skills.tsv' AND record IS NOT NULL"),
    "skillAdvancement": rows("SELECT curve,fingerprint,digest,xp FROM skill_advancement "
                              "WHERE file='7230/skill-advancement.tsv' ORDER BY ord"),
    "npcDialogue": dialogue,
    "npcCatalog": [catalog[entity] for entity in sorted(catalog)],
    # Keep every reference placement for a known NPC; the server checks names, models and map cells before using it.
    "npcPlacements": [row for row in rows('SELECT o.* FROM world_object o JOIN world_pack p ON p.name=o.pack ORDER BY p.ord,o.ord')
                      if int(row['entity'], 16) in catalog],
    "huntQuests": [quest for name in ('hunting-content-v1.json', 'hunting-content-v2.json')
                   for quest in json.loads(db.execute("SELECT body FROM content_document WHERE name=?", (name,)).fetchone()[0]).get("quests", [])],
    "lootItems": rows("SELECT entity,visual,name FROM loot_item WHERE visual IS NOT NULL ORDER BY ord"),
    "lootBundles": rows("SELECT monster,observed_count,items FROM observed_loot ORDER BY monster,ord"),
    "routes": rows("SELECT * FROM portal_route WHERE dest_cell IS NOT NULL"),
    # Placements from the capture packs left out of "objects", for objects the 2002 game can have: an entity id in the
    # range the 2002 data uses (below 0x47001400; later content has higher ids) and no creature combat profile. The server
    # keeps only those the installed data confirms are NPC-type (teaching stones, kingdom stones, altars, shrines and the
    # few named NPCs the 2002 release has); they fill towns and landmarks that otherwise show no NPCs at all.
    "capturedObjects": [row for row in rows(
        "SELECT o.* FROM world_object o JOIN world_pack p ON p.name=o.pack "
        "WHERE o.pack IN ('training-world','human-shelter-world','capture-spawns','capture-spawns-upstream','bundled-world') "
        "AND lower(o.entity) NOT IN (SELECT lower(CASE WHEN entity LIKE '0x%' THEN entity ELSE '0x' || entity END) FROM creature_combat) "
        "ORDER BY p.ord,o.ord") if int(row["entity"], 16) < 0x47001400],
}
destination = ROOT / "server/content/world.json"
destination.parent.mkdir(exist_ok=True)
destination.write_text(json.dumps(data, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")
print(f"{len(data['objects'])} placements (and {len(data['capturedObjects'])} captured NPC candidates), {len(data['creatures'])} creature profiles, "
      f"{len(data['skills'])} skill references, {len(data['lootItems'])} loot items, "
      f"{len(data['lootBundles'])} observed loot bundles, {len(data['routes'])} portal routes -> {destination}")
print("Packs:", rows("SELECT name,kind FROM world_pack ORDER BY ord"))
print("Creature files:", rows("SELECT file,count(*) AS count FROM creature_combat GROUP BY file"))
print("Arwic:", rows("SELECT iid,entity,visual,cell,name,pack FROM world_object WHERE cell LIKE '0x75b9%' LIMIT 10"))
