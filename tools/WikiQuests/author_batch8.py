"""Wiki quests, batch 8 (2 December 2026): the Temple of Roots chain (Hakata), Rakani's errands, Kanten's last three, the Realaidain Estate, Jethric's Outpost, the Skyport's Map Quest and
Siege Stores, Yaosenji's hunts, the Aerie's Lost Ithkanda and Greenstone's Chromu Sclavus. Facts (givers, places, levels, experience, how often) are the old guides'; the words are Kingsland's own.
Experience given as a percentage in the guides is that percentage of the 2002 level table's step at the quest's level (the guides' own caps agree with it): 2% of level 50 is 5,007,346."""

AERIE = (-38.7, 45.4)
YAOSENJI = (-36.1, 36.6)
MANSION = (-58.7, 58.8)
XP_L60 = 95249732          # 2% of a level 60's step


def off(base, north, east):
    """A place a few tenths of a map unit from another."""
    return (round(base[0] + north, 1), round(base[1] + east, 1))


def stone(name, at, line):
    return dict(name=name, at=at, look="Teaching Stone", text=line)


def chest(name, at, line):
    return dict(name=name, at=at, look="0x1F000029", text=line)


def chain(title, giver, level, legs, xp, repeat_minutes=8640, once=False):
    """Steps one after another: each is given by the one before (the first by the giver); only the last pays. A leg is (receiver, parcel, text) for an errand or ("kill", kind, count, text)
    for a hunt. A person or place met twice gets the step's number in its title, so the journal never shows two alike."""
    rows, previous, seen = [], None, {}
    for i, leg in enumerate(legs):
        last = i == len(legs) - 1
        row = {"key": f"{title}-{i}", "level": level, "xp": xp if last else 1, "repeatMinutes": 0 if once else (repeat_minutes if last else 1)}
        if leg[0] == "kill":
            row.update(type="kill", kinds=[leg[1]], goal=leg[2], text=leg[3], title=title if i == 0 else f"{title}: step {i + 1}")
        else:
            seen[leg[0]] = seen.get(leg[0], 0) + 1
            name = leg[0] if seen[leg[0]] == 1 else f"{leg[0]} ({seen[leg[0]]})"
            row.update(type="visit", receiver=leg[0], parcel=leg[1], text=leg[2], title=title if i == 0 else f"{title}: {name}")
        if once and last:
            row["once"] = True
        if i > 0:
            if previous is not None:  # a hunt came first: whoever gave the family gives this leg too
                row["giver"] = previous
            row["after"] = f"{title}-{i - 1}"
            row["afterDone"] = True
        rows.append(row)
        previous = leg[0] if leg[0] != "kill" else previous
    return dict(title=title, giver=giver, level=level, text="", rows=rows)


QUESTS = [
    # ---- Hakata: the Temple of Roots, after Temple Exploration (the Carved Menhir, 8.1N 77.4E) ---------------------------------------------------------------------------------
    dict(chain("Into the Depths", "Polauri", 25, [
        ("Chained Fetich Spawn", "Polauri's Token", "Polauri of Hakata (8.3N, 76.2E) wants the source of power where the Spawn gather in the Temple of Roots. In the old guides the way runs through the Burun halls "
                                                    "to a room of Slave Spawn round the Chained Fetich Spawn, a spawn who does not fight. In Kingsland the chained spawn stands by the Carved Menhir (8.1N, 77.4E): touch it."),
        ("Polauri", "Glowing Spawn Spore", "The chained spawn gives you a Glowing Spawn Spore. Take it back to Polauri.")], 140000, once=True),
         points=[stone("Chained Fetich Spawn", (8.0, 77.3), "A Fetich Spawn in chains, who does not fight. The Spawn of the Temple of Roots gather round it.")]),
    dict(chain("Deep Roots", "Polauri", 30, [
        ("kill", "Fetich Spawn", 12, "Polauri gives you a vial for the essence of the Slave Spawn: each one you kill fills a dram, and twelve fill it. In Kingsland the Fetich Spawn round the Temple of Roots "
                                     "(level 29) fill it."),
        ("Chained Fetich Spawn", "Fetich Fetish", "The vial is full: Polauri takes it and gives you the Fetich Fetish. Give it to the Chained Fetich Spawn by the Carved Menhir (8.1N, 77.4E): touch it.")],
        180000, once=True)),
    dict(title="Placate the Moarsmen", giver="Keranua", level=30, xp=200000, once=True, standIn=True, kills=[("Burun Marauder", 20)],
         text="Keranua of Hakata (8.6N, 76.2E) wants the Burun Marauders that infest the Temple of Roots (the Carved Menhir, 8.1N, 77.4E) put down: twenty melee Burun of level 34, about as strong as "
              "a Browerk, who keep to the right side of the temple. Their numbers settle the Moarsmen."),
    # ---- Rakani: Rekemeua and the Hivekeepers, Komluk and Shenua -----------------------------------------------------------------------------------------------------------------------
    dict(chain("The First Hivekeeper's Journal", "Rekemeua", 26, [
        ("Crumbled Sanctuary Chest", "Battered Key", "Rekemeua of Rakani (29.0N, 54.9E) gives you a Battered Key and sends you to the Crumbled Sanctuary (36.6N, 55.4E) in the Naderu Greenwood, mostly "
                                                      "niffis of level 21 to 26: keep straight on until a room with three niffis, then the first door on the left leads to the boss room, where a Nefane Broodmother of level 29 guards "
                                                      "the chest. She need not be killed. Unlock the chest."),
        ("Rekemeua", "Mysterious Book", "The chest held a Mysterious Book. Take it to Rekemeua in Rakani.")], 60000),
         at=(29.0, 54.9), giverLines=["Rekemeua of Rakani. The Hivekeepers kept journals; the first of them lies in the Crumbled Sanctuary."],
         points=[chest("Crumbled Sanctuary Chest", (36.6, 55.4), "A locked chest in the boss room of the Crumbled Sanctuary, in the Naderu Greenwood.")]),
    dict(title="The Exultant Sting", giver="Rekemeua", at=(29.0, 54.9), giverLines=["Rekemeua of Rakani. The Hivekeepers kept journals; the first of them lies in the Crumbled Sanctuary."],
         level=26, xp=60000, repeat="6 days", standIn=True, kills=[("Sentient Master Swarm", 1)],
         text="Rekemeua of Rakani wants the nest of the Exultant Sting from the island at 33.3N, 63.4E in the Isles of Contention, southwest of the Northeast Naderu Outpost: an island of Sentient Swarms "
              "(level 28) and one Sentient Master Swarm (level 29), a solo. Only the master drops the nest; you get it back."),
    dict(chain("Shenua the Cunning", "Komluk", 28, [
        ("Shenua", "Komluk's Word for Shenua", "Komluk of Rakani (27.2N, 55.4E) sends you to the tumerok Shenua, by the Shrine of the Leaf in the northwest of the Naderu Greenwood (33.8N, 51.1E), for his potion of "
                                               "super strength. He gives you an empty bucket."),
        ("Atolu Geyser", "Shenua's Empty Bucket", "Fill the bucket at the Atolu Geyser (22.5N, 48.3E), a short run or swim from the Northwest Ariaki River Basin: hand the bucket to the geyser."),
        ("Shenua", "Bucket of Geyser Water", "The bucket holds geyser water. Take it back to Shenua."),
        ("Shi Kahuawa", "Shenua's Request for Fang Dust", "Shenua wants a Bag of Fang Dust, which Shi Kahuawa of Rakani (27.5N, 55.4E) gives to those who have proved their bravery to him."),
        ("Shenua", "Bag of Fang Dust", "You have the dust. Take it to Shenua."),
        ("Subchieftain Gruu", "Shenua's Request for Spittle", "Shenua wants Asshmak Spittle, which Subchieftain Gruu gives to those who have helped him (34.7N, 47.8E, past the Shrine of the Leaf)."),
        ("Shenua", "Asshmak Spittle", "You have the spittle. Take it to Shenua: he is done with his potion and pays you with his thanks.")], 50000, repeat_minutes=9360),
         at=(27.2, 55.4), giverLines=["Komluk of Rakani. Shenua the tumerok brews a potion of strength, and wants the help of one who dares."],
         people=[dict(name="Shenua", at=(33.8, 51.1), lines=["Shenua the Cunning, a tumerok. The potion of super strength needs water from the geyser, fang dust and spittle."])],
         points=[stone("Atolu Geyser", (22.5, 48.3), "The Atolu Geyser, a spout of hot water in the north of the Naderu Greenwood.")]),
    # ---- Cavendo: Kanten's last three errands ------------------------------------------------------------------------------------------------------------------------------------
    dict(title="Strike Up the Band", giver="Kanten", level=10, xp=750, repeat="2 hours",
         collect=dict(kinds=["Drudge Cabalist", "Cobalt Murk Drudge", "Drudge Mystic"], goal=1, item="Pan Pipes", chance=0.15),
         text="Kanten of Cavendo wants a set of Pan Pipes, a chance find on the Drudges round the Citadel. (His five hundred coins are not paid in Kingsland.)"),
    dict(title="Dye Another Day", giver="Kanten", level=11, xp=500, repeat="2 hours", text="", rows=[
        {"key": "Dye Another Day", "title": "Dye Another Day", "type": "story", "level": 11, "xp": 500, "repeatMinutes": 120,
         "text": "Kanten of Cavendo wants two plants for the Dyer's Guild: a Siennan Plant and a Berimphur Plant."},
        {"key": "dye-siennan", "title": "Dye Another Day: Siennan Plant", "type": "collect", "level": 11, "kinds": ["Drudge Cabalist", "Cobalt Murk Drudge"], "goal": 1, "item": "Siennan Plant",
         "chance": 0.2, "xp": 1, "after": "Dye Another Day",
         "text": "Find a Siennan Plant: in the old guides it grows on the road between Cavendo and the Northeast Drudge Citadel Outpost, mainly beyond the bridge; in Kingsland the Drudges of the Citadel carry one."},
        {"key": "dye-berimphur", "title": "Dye Another Day: Berimphur Plant", "type": "collect", "level": 11, "kinds": ["Grief Crone", "Pain Crone", "Torment Crone", "Beldam Crone"], "goal": 1,
         "item": "Berimphur Plant", "chance": 0.2, "xp": 1, "after": "Dye Another Day",
         "text": "Find a Berimphur Plant: in the old guides it grows in the hilly maze round the Mad Crone Haven, in the Northeast Mad Crone Mountains, where you may stay on top of the hills; in Kingsland the Crones "
                 "carry one."}]),
    dict(title="Stealth and Speed", giver="Kanten", level=10, xp=3000, repeat="2 hours",
         people=[dict(name="Drudge Recluse", at=(20.4, 19.8), lines=["A Drudge Recluse, outside the dungeon portal of the Underground Drudge City. I keep out of everyone's way, and want to be left alone."])],
         text="", rows=[
             {"key": "Stealth and Speed", "title": "Stealth and Speed", "type": "visit", "level": 10, "receiver": "Drudge Recluse", "parcel": "Kanten's Letter", "xp": 3000, "repeatMinutes": 120,
              "text": "Kanten of Cavendo (16.2N, 28.4E) sends you to the Drudge Recluse at 20.4N, 19.8E, outside the dungeon portal of the Underground Drudge City: take the ringway to the Northwest Drudge Citadel "
                      "and follow the path north, then east. In the old guides you had thirty minutes and could kill no Drudge on the way; a mount helps you ride past them."}]),
    # ---- Cragstone: Lahry's rabbit ------------------------------------------------------------------------------------------------------------------------------------------------------------
    dict(title="There's Something About Lahry", giver="Lahry", level=30, xp=800000, repeat="6 days", standIn=True,
         collect=dict(kinds=["Beast Rabbit"], goal=1, item="Rabbit Head", chance=0.12),
         text="Lahry, east of Cragstone (29.6N, 7.8W), wants a Rabbit Head: in the old guides it drops of itself from one of the rabbits of the Lair of the Beast, solo rabbits of level 35 and more that "
              "flood out towards you, so go with a small group. In Kingsland a creature of that level stands in for the rabbits."),
    # ---- Knorr: Jethric's Outpost, the Aerie, Greenstone --------------------------------------------------------------------------------------------------------------------------------------
    dict(title="Release Uncle Finiel", giver="Gerald Maquail", level=45, xp=14000000, repeat="5 days, 23 hours", standIn=True, move=[dict(name="Gerald Maquail", at=(-32.8, 52.5))],
         kills=[("Uncle Finiel", 1)],
         text="Gerald Maquail of Jethric's Outpost (32.8S, 52.5E) wants his uncle Finiel, a skeleton who stands as a fixed spawn at 36.3S, 55.1E with a small group of undead, put to rest. His reward in the "
              "2002 game was Gerald's Key."),
    dict(title="Save the Farm", giver="Derrigos Elan", level=45, xp=28000000, repeat="5 days, 23 hours", standIn=True, kills=[("Tromp Wheran", 1)],
         text="Derrigos Elan of Jethric's Outpost (33.1S, 53.1E) wants the warath Tromp Wheran, a fixed spawn at 33.6S, 56.0E with two other waraths, killed: the trees nearby keep all three from hitting you at "
              "once with missiles. His reward in the 2002 game was Derrigos' Key."),
    dict(title="Lost Ithkanda", giver="Telemanua", level=60, xp=XP_L60, repeat="6 days, 18 hours", standIn=True, move=[dict(name="Telemanua", at=off(AERIE, 0.2, 0.1))],
         kills=[("Kaeru Akii", 1)],
         text="Telemanua of the Aerie wants the Kaeru Akii, a unique takeru of the Ramparts (48.3S, 35.4E), killed. Her reward is a loot chest key."),
    dict(title="Kill the Chromu Sclavus", giver="Yorikhe", at=(-50.0, 49.9), giverLines=["Yorikhe of Greenstone. The Chromu Sclavus have long arms, and a longer reach with missiles; I pay for each one that falls."],
         level=55, xp=44757025, repeat="20 hours", standIn=True, kills=[("Chromu Sclavus", 15)],
         text="Yorikhe of Greenstone (50.0S, 49.9E) wants fifteen Chromu Sclavus killed: Sclavus of level 59 that spawn at random east, southeast and south of Greenstone, with long-range missiles. "
              "Scout a wide ground, or ride between kills."),
    # ---- the Skyport: Latara Locke's map and Torgara's stores ----------------------------------------------------------------------------------------------------------------------------------
    dict(chain("Map Quest", "Latara Locke", 45, [
        ("Latara's First Cache", "Blank Parchment", "Latara Locke of the Skyport (30.9S, 33.8E) wants a map of Knorr drawn: she gives you a Blank Parchment and sends you to her caches. The first lies at 33.8S, 48.0E, "
                                                    "near Jethric's Outpost: open it, take the Qrill and Ink, and draw the Wilds."),
        ("Latara's Second Cache", "Incomplete Map of Knorr (Wilds)", "The second cache lies at 27.4S, 69.2E, ringed by Mu-miyah of level 60 and 62: draw the Foundry."),
        ("Latara's Third Cache", "Incomplete Map of Knorr (Foundry)", "The third cache lies at 68.4S, 51.9E, by way of Greenstone: draw the Gardens."),
        ("Latara's Fourth Cache", "Incomplete Map of Knorr (Gardens)", "The fourth cache lies at 46.2S, 25.9E, by way of the Aerie or Fort Strathelar: draw the Ramparts."),
        ("Latara's Fifth Cache", "Incomplete Map of Knorr (Ramparts)", "The fifth cache lies at 72.5S, 27.0E, by way of Fort Strathelar and the Shield Wall Gate: draw the Desolation."),
        ("Latara Locke", "Map of Knorr", "The map is whole. Take the Map of Knorr back to Latara Locke at the Skyport.")], 3176449, repeat_minutes=10080),
         points=[chest("Latara's First Cache", (-33.8, 48.0), "A cache of Latara Locke's, with a Qrill and Ink to draw the Wilds of Knorr."),
                 chest("Latara's Second Cache", (-27.4, 69.2), "A cache of Latara Locke's, ringed by Mu-miyah of level 60 and 62."),
                 chest("Latara's Third Cache", (-68.4, 51.9), "A cache of Latara Locke's, in the south of the Gardens."),
                 chest("Latara's Fourth Cache", (-46.2, 25.9), "A cache of Latara Locke's, in the Ramparts."),
                 chest("Latara's Fifth Cache", (-72.5, 27.0), "A cache of Latara Locke's, beyond the Shield Wall Gate.")]),
    dict(chain("Siege Stores", "Torgara", 30, [
        ("Seed Storage Cache", "Torgara's Seed Order", "Torgara of the Skyport (30.5S, 34.2E) wants seed to feed the siege. Go to the underground tunnels of an island west of the Skyport (29.6S, 25.8E): "
                                                         "Scraven of level 32 to 38 hold the Seed Storage caches, and respawn fast. Open a cache and take a Quatrid Seed Packet."),
        ("Quatrid Plot", "Quatrid Seed Packet", "Plant the seeds on the large patch of dirt at 33.0S, 36.0E: four Quatrid Plants grow, and monsters come out of the ground while they do; guard them."),
        ("Tretna Byer", "Quatrid Grain Sheafs", "The plants gave four Quatrid Grain Sheafs. Take them to Tretna Byer at Yaosenji (36.1S, 36.6E), by the windmill on the hill, south across the river."),
        ("Torgara", "Aluvian Flat Bread", "Tretna bakes four Aluvian Flat Breads. Take them to Torgara at the Skyport: the first completes the quest, the others are worth a little more each.")], 179072),
         people=[dict(name="Tretna Byer", at=YAOSENJI, lines=["Tretna Byer of Yaosenji, miller and baker. My windmill is on top of the hill: bring me grain, and I bring you bread."])],
         points=[chest("Seed Storage Cache", (-29.6, 25.8), "A Seed Storage cache in the tunnels of the island west of the Skyport."),
                 stone("Quatrid Plot", (-33.0, 36.0), "A large patch of dirt, where seeds of the Quatrid are planted.")]),
    # ---- Yaosenji: four hunts (the village is at 36.1S, 36.6E) ------------------------------------------------------------------------------------------------------------------------------
    # (Slay the Banderling Berserkers of Gwynna Stronghand and Slay the Banderling Maulers of Savorlin Gahntar are already in the world, from batch 6 and the plain hunts: their givers move to the village here.
    # Maera Torvaeya is NOT moved: she gives the game's own first hunt, For the Kingdoms' Peace (updates.json), to new arrivals near Arwic. The same holds for any person a gameplay file names: check
    # server/content/*.json for the name before a `move` -- Polauri's move in build 125 had stretched the starter courier route to Hakata.)
    dict(title="Eradicate the Skyport Controllers", giver="Maera Torvaeya", level=46, xp=4199902, repeat="6 days, 18 hours", standIn=True,
         move=[dict(name="Gwynna Stronghand", at=off(YAOSENJI, 0.1, 0.2)), dict(name="Savorlin Gahntar", at=off(YAOSENJI, -0.1, -0.2))], kills=[("Skyport Controller", 10)],
         text="Maera Torvaeya, who stands at Yaosenji (36.1S, 36.6E) in the old guides, wants ten Skyport Controllers of the Wilds of Knorr killed: group monsters often found far east of the Skyport. "
              "Not for a solo player at the minimum level."),
    dict(title="Exterminate the Iridescent Piercers", giver="Ivor Strongbow", at=off(YAOSENJI, -0.2, 0.1),
         giverLines=["Ivor Strongbow of Yaosenji. The Iridescent Piercers come in groups; a hunter who can take them is welcome."],
         level=45, xp=3900000, repeat="6 days, 18 hours", standIn=True, kills=[("Iridescent Piercer", 10)],
         text="Ivor Strongbow of Yaosenji wants ten Iridescent Piercers of the Wilds of Knorr killed: group monsters often found far east of the Skyport. Not for a solo player at the minimum level."),
    # ---- the Realaidain Estate, southeast of Greenstone (the mansion door at 58.7S 58.8E): Aldemon, Mallenos and Zroth ---------------------------------------------------------------------------------
    dict(chain("Trace the Bounds", "Mallenos", 50, [
        ("Defense Portal Primus", "Mallenos' Ward Order", "Mallenos, in his secret room behind the middle bookcase on the west wall of the Realaidain Estate's mansion (58.7S, 58.8E), wants six Dead Ward "
                                                         "Stones from six defense portals that ring the estate: the Primus at 57.7S, 58.8E. Five of the six are guarded by Falatacot. Inside is a dark room with a Ward Pedestal: use it."),
        ("Defense Portal Secundus", "Dead Ward Stone (Primus)", "Next the Secundus, at 57.8S, 59.8E."),
        ("Defense Portal Tertius", "Dead Ward Stone (Secundus)", "Next the Tertius, at 59.9S, 59.9E."),
        ("Defense Portal Quartus", "Dead Ward Stone (Tertius)", "Next the Quartus, at 60.6S, 58.7E."),
        ("Defense Portal Quintus", "Dead Ward Stone (Quartus)", "Next the Quintus, at 60.5S, 57.8E."),
        ("Defense Portal Sextus", "Dead Ward Stone (Quintus)", "Last the Sextus, at 59.1S, 57.6E."),
        ("Mallenos", "Six Dead Ward Stones", "You have the six Dead Ward Stones. Take them to Mallenos.")], 10014693, repeat_minutes=8640),
         move=[dict(name="Mallenos", at=off(MANSION, -0.1, 0.1))],
         points=[stone("Defense Portal Primus", (-57.7, 58.8), "A defense portal of the Realaidain Estate, the first of six."),
                 stone("Defense Portal Secundus", (-57.8, 59.8), "A defense portal of the Realaidain Estate, the second of six."),
                 stone("Defense Portal Tertius", (-59.9, 59.9), "A defense portal of the Realaidain Estate, the third of six."),
                 stone("Defense Portal Quartus", (-60.6, 58.7), "A defense portal of the Realaidain Estate, the fourth of six."),
                 stone("Defense Portal Quintus", (-60.5, 57.8), "A defense portal of the Realaidain Estate, the fifth of six."),
                 stone("Defense Portal Sextus", (-59.1, 57.6), "A defense portal of the Realaidain Estate, the last of six.")]),
    dict(chain("Crypt Keys", "Zroth", 50, [
        ("Aldemon", "Zroth's Word", "Zroth, near the Realaidain Estate (58.0S, 57.9E), sends you into the mansion (58.7S, 58.8E) to speak to Aldemon in the first room; the Manor Domestics will not hurt you if you leave them alone."),
        ("Mallenos", "Aldemon's Introduction", "Aldemon speaks to you several times, and sends you to Mallenos, who has a task of his own to be done first: Trace the Bounds."),
        ("Aldemon", "Mallenos' Word", "With the bounds traced, Aldemon gives you the Crypt Key."),
        ("Zroth", "The Crypt Key", "Take the Crypt Key to Zroth. Get onto a mount first: he portals you into a small group of Falatacot, from which you can ride away."),
        ("Aldemon", "Zroth's Answer", "Return to Aldemon: the crypt is open.")], 12518366, once=True),
         move=[dict(name="Aldemon", at=MANSION)]),
    dict(title="Aldemon's Slaughterfest", giver="Aldemon", level=50, xp=5007346, repeat="2 days", standIn=True, kills=[("Falatacot", 50)],
         text="Aldemon of the Realaidain Estate wants the Falatacot, the old enemy of the estate, slaughtered: in the old guides a hundred in three hours, Felsisters, Thrall, Urkhads and the rest, in the "
              "grounds or round Greenstone. In Kingsland the Falatacot never came, so half the number of another kind stands in."),
    dict(title="Crypt Keys II", giver="Aldemon", level=50, xp=12518366, once=True, standIn=True, kills=[("Falatacot", 50), ("Zroth", 1)],
         text="Aldemon of the Realaidain Estate, in atonement for his mistake, wants the Falatacot slaughtered (the Slaughterfest) and then the sorcerer Zroth (58.0S, 57.9E) slain: in the old guides he portals you "
              "into a room for a duel to the death, a spellcaster of level 65 with a reflect of one in five. In Kingsland a creature stands in for each."),
]
