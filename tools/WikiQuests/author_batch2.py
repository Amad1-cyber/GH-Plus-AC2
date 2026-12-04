"""Wiki quests, batch 2 (2 December 2026): Osteth. The Drudge town of Shoushi and its neighbours, the Artefon tombs, Kanten's errand, Millstone's renegade.
Facts (givers, places, levels, experience, how often) are the old guides'; the words are Kingsland's own."""


def tomb(name, at, line):
    return dict(name=name, at=at, look="Teaching Stone", text=line)


QUESTS = [
    # ---- Shoushi, the Prosper Marches' Drudge town -------------------------------------------------------------------------------
    dict(title="Thornling Rumble", giver="Deago", at=(9.0, 22.2), level=16, xp=3000, repeat="6 days",
         giverLines=["Deago of Shoushi. The thornlings of the Prosper Fettermounds have become a plague; I pay hunters who thin out the Worriers, the Harrowers and the Rankle."],
         kills=[("Thornling Worrier", 5), ("Thornling Harrower", 7), ("Rankle Thornling", 7)],
         text="Deago of Shoushi wants the thornlings of the Prosper Fettermounds (round the South and West Prosper Outposts) thinned out: five Worriers, seven Harrowers and seven "
              "Rankle. Every kill counts; then go back to Deago."),
    dict(title="Reaper Madness", giver="Gormery", at=(9.5, 22.2), level=18, xp=4200, repeat="6 days",
         giverLines=["Gormery, of Shoushi. The Grim Reapers round the town have gone mad, and their horns are what I need to understand why."],
         collect=dict(kinds=["Grim Reaper"], goal=5, item="Grim Reaper Horn", chance=0.3),
         text="Gormery of Shoushi wants five Grim Reaper Horns from the Grim Reapers that roam the Prosper Marches, more thickly south and southwest of the South Prosper Outpost. "
              "The horns are an uncommon drop, so expect to hunt for a while. (In the 2002 game this followed Thornling Rumble.)"),
    dict(title="Moonshiner's Hitch", giver="King Corn Jr.", at=(10.6, 5.7), level=16, xp=1000, repeat="6 days", kills=[("Relentless Lasher", 1)],
         giverLines=["King Corn Jr., at the family still. Something big has taken to the Lasher Caves, and it is bad for business."],
         text="King Corn Jr., by the Lasher Caves of the northwest Prosper Marches, wants the Fleshfeast Lasher, a unique lasher of level 18, killed. The old guides name it; in Kingsland a "
              "Relentless Lasher of the caves stands in for it. It is a job for a small group."),
    dict(title="The Bootlegger", giver="King Corn", at=(10.6, 5.6), level=18, xp=15000, repeat="6 days", kills=[("Drudge Conscript", 1)],
         giverLines=["King Corn, of the Prosper Marches. A Drudge captain named Sneer has been running my cask to the Fiery Crypt."],
         text="King Corn wants Captain Sneer, a level 24 Drudge captain who holds the Fiery Crypt, southeast of the Western Prosper Outpost (5.6N, 16.7E), killed. "
              "The way in is linear, but the Drudges come in numbers: bring a group. (In Kingsland a Drudge Conscript, of the same level, stands in for the captain.)"),
    dict(title="Holy Skyterror", giver="Stretch", level=14, xp=2500, repeat="6 days",
         collect=dict(kinds=["Suzerain Rukh Scraven"], goal=1, item="Skyterror's Feather", chance=0.2),
         text="Stretch of Shoushi wants a feather of Skyterror, a unique level 15 scraven that comes with the lashers and scraven north of the West Prosper Outpost. It is a rare "
              "spawn, and its corpse holds several feathers: each of you takes one. (In Kingsland the Suzerain Rukh Scraven, whose stats Skyterror shares, carry the feathers.)"),
    dict(title="The Mistress of Madness", giver="Captain Corn", at=(9.6, 21.0), level=20, xp=18000, repeat="6 days", kills=[("Sorrow Crone", 1)],
         giverLines=["Captain Corn of Shoushi. The crones' laboratories in the northwest are a nest of madness, and their mistress rules it."],
         text="Captain Corn of Shoushi wants the Mistress of Madness, the mightiest of the crones, put down. Her halls are the Crone Laboratories (18.7N, 14.9E), reached from the "
              "Northwest Drudge Citadel: in the main room, take the north passage. Bring a group. (In Kingsland a Sorrow Crone, the strongest of the crones, stands in for the Mistress.)"),
    dict(title="Top Secret Drudge Reconnaissance", giver="Top Secret Agent Rivet", at=(8.5, 22.6), level=16, xp=6500, repeat="6 days",
         giverLines=["Top Secret Agent Rivet. I keep watch from this hill, and my agents keep watch for me. Ask me about the reconnaissance."],
         text="Top Secret Agent Rivet, on his hill above Shoushi, sends you to the four Secret Agents who watch the Drudge Citadel and the Prosper Marches. Find each, and Rivet "
              "will have their word. Come back to him when all four are done.",
         people=[dict(name="Secret Agent Stapeltin", at=(19.2, 14.8), lines=["Secret Agent Stapeltin. East of the Northwest Drudge Citadel, I watch and I wait."]),
                 dict(name="Secret Agent Dowel", at=(4.8, 6.2), lines=["Secret Agent Dowel. East of the Western Prosper Outpost, nothing escapes me."]),
                 dict(name="Secret Agent Tackety", at=(-1.7, 18.3), lines=["Secret Agent Tackety. Southwest of the Eastern Prosper Outpost, I report what I see."]),
                 dict(name="Secret Agent Bradlor", at=(3.6, 23.3), lines=["Secret Agent Bradlor. Northeast of the Eastern Prosper Outpost, I note who comes and goes."])],
         visits=[dict(receiver="Secret Agent Stapeltin", parcel="Rivet's Query for Stapeltin", text="Find Secret Agent Stapeltin, east of the Northwest Drudge Citadel (19.2N, 14.8E)."),
                 dict(receiver="Secret Agent Dowel", parcel="Rivet's Query for Dowel", text="Find Secret Agent Dowel, east of the Western Prosper Outpost (4.8N, 6.2E)."),
                 dict(receiver="Secret Agent Tackety", parcel="Rivet's Query for Tackety", text="Find Secret Agent Tackety, southwest of the Eastern Prosper Outpost (1.7S, 18.3E)."),
                 dict(receiver="Secret Agent Bradlor", parcel="Rivet's Query for Bradlor", text="Find Secret Agent Bradlor, northeast of the Eastern Prosper Outpost (3.6N, 23.3E).")]),
    dict(title="Drudge Manifesto Delivery", giver="Scritch", at=(9.7, 21.9), level=18, repeat="6 days",
         giverLines=["Scritch of Shoushi. A message must go to Scratch, far across the sea in Mayoi, and an answer must come back."],
         people=[dict(name="Scratch", at=(-5.8, 44.7), lines=["Scratch, of Mayoi in the Kydi Delta. Scritch's manifests come to me, and mine go back to him."])],
         text="", rows=[
             {"key": "manifest-out", "title": "Drudge Manifesto Delivery", "type": "visit", "level": 18, "receiver": "Scratch", "parcel": "Drudge Manifesto Paper Scrap", "xp": 1,
              "text": "Scritch of Shoushi gives you a Paper Scrap to carry to Scratch at 5.8S, 44.7E in Mayoi, on the continent of Omishan."},
             {"key": "manifest-back", "title": "Drudge Manifesto Delivery: the Tattered Note", "type": "visit", "level": 18, "giver": "Scratch", "receiver": "Scritch",
              "parcel": "Tattered Note", "after": "manifest-out", "afterDone": True, "xp": 1500, "repeatMinutes": 8640,
              "text": "In return Scratch gives you a Tattered Note. Take it back to Scritch in Shoushi to complete the errand."}]),
    # ---- Arwic and Cavendo ------------------------------------------------------------------------------------------------------------------
    dict(title="Gambling Debt", giver="Kanten", level=11, repeat="2 hours", text="", rows=[
        {"key": "Gambling Debt", "title": "Gambling Debt", "type": "visit", "level": 11, "receiver": "Orven", "parcel": "Kanten's Bag", "xp": 1000, "repeatMinutes": 120,
         "text": "Kanten of Cavendo is in a bind, and hands you a bag with the payoff to deliver to Orven near the drop in Arwic (44.9N, 7.1W). Hand him the bag to settle the debt."}]),
    # ---- the tombs of Lake Artefon -------------------------------------------------------------------------------------------------------------
    dict(title="Tombs of Artefon", giver="Tima Drokh", level=20, xpPercent=35, repeat="7 days", chain=True,
         text="Tima Drokh, just outside Molwirth, asks you to touch the six ancient tombs on the west side of the bed of Lake Artefon, in any order; each is held by six to eight "
              "undead. Unique undead such as the Knight of the Dragon wander among them. Each tomb shows the way to the next; when all six are touched, come back to Tima Drokh.",
         points=[tomb("Tomb of a Knight of the Dragon", (16.4, 4.8), "An ancient tomb in the bed of Lake Artefon: a Knight of the Dragon lies here."),
                 tomb("Tomb of a Knight of the Flame", (17.7, 6.4), "An ancient tomb in the bed of Lake Artefon: a Knight of the Flame lies here."),
                 tomb("Tomb of a Knight of the Shield", (19.4, 4.9), "An ancient tomb in the bed of Lake Artefon: a Knight of the Shield lies here."),
                 tomb("Tomb of a Prophet of Blades", (19.6, 6.4), "An ancient tomb in the bed of Lake Artefon: a Prophet of Blades lies here."),
                 tomb("Tomb of a Knight of the Unicorn", (20.4, 5.3), "An ancient tomb in the bed of Lake Artefon: a Knight of the Unicorn lies here."),
                 tomb("Tomb of a Zharalim", (20.5, 6.9), "An ancient tomb in the bed of Lake Artefon: a Zharalim lies here.")],
         visits=[dict(receiver=n, text=f"Touch the {n} (double-click it).") for n in
                 ("Tomb of a Knight of the Dragon", "Tomb of a Knight of the Flame", "Tomb of a Knight of the Shield", "Tomb of a Prophet of Blades",
                  "Tomb of a Knight of the Unicorn", "Tomb of a Zharalim")]),
    dict(title="Sepulchurs of Artefon", giver="Minauri", level=30, xpPercent=35, repeat="7 days", chain=True,
         text="Minauri, just outside Rithwic, asks you to touch the six ancient tombs on the east side of the bed of Lake Artefon, in any order; each is held by six to eight undead. "
              "Unique undead such as Ralirea and Master Smith Ulkas wander among them. Each tomb shows the way to the next; when all six are touched, come back to Minauri.",
         points=[tomb("Lord Aleval's Tomb", (22.1, 10.0), "An ancient tomb on the east side of the bed of Lake Artefon."),
                 tomb("Tomb of Aurutis", (21.8, 8.1), "An ancient tomb on the east side of the bed of Lake Artefon."),
                 tomb("Aun Ralirea's Tomb", (19.5, 9.7), "An ancient tomb on the east side of the bed of Lake Artefon."),
                 tomb("Shoyanen's Tomb", (17.7, 10.1), "An ancient tomb on the east side of the bed of Lake Artefon."),
                 tomb("Aun Tikauri's Tomb", (15.9, 10.3), "An ancient tomb on the east side of the bed of Lake Artefon."),
                 tomb("Master Smith Ulkas' Tomb", (15.0, 10.6), "An ancient tomb on the east side of the bed of Lake Artefon.")],
         visits=[dict(receiver=n, text=f"Touch {n} (double-click it).") for n in
                 ("Lord Aleval's Tomb", "Tomb of Aurutis", "Aun Ralirea's Tomb", "Shoyanen's Tomb", "Aun Tikauri's Tomb", "Master Smith Ulkas' Tomb")]),
    # ---- Millstone -----------------------------------------------------------------------------------------------------------------------------------
    dict(title="Slay Thanos", giver="Vorgas", level=46, xp=3000000, repeat="24 hours", kills=[("Shadow Soldier", 1)],
         text="Vorgas, outside Millstone at the bottom of the hill, wants Thanos, a renegade Shadow of level 53 with four thousand health and no accomplices, found and slain. "
              "Thanos shows himself in a few fixed places; Vorgas can say where he was last seen. (In Kingsland a Shadow Soldier of the same ground stands in for him.)"),
]
