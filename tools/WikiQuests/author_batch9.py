"""Wiki quests, batch 9 (2 December 2026): Arramora's Orulaan (Menaluc and the Disciple) and Vargil's hunt, Osteth's Rashan's Last Word, the Wandering Folk's Rescue the Folk and Golden Bean, Stubby's wasp errand,
Mikaci's two totems in Drudgerton, Komeua's dried flowers, and the settlements of Knorr: Jethric's Outpost, Fort Strathelar, the Aerie. Facts (givers, places, levels, experience, how often) are the old guides';
the words are Kingsland's own. Experience the guides give as a percentage is that percentage of the 2002 level table's step at the quest's level; where a guide gives none, the figure is set near its neighbours'.
Creatures the 2002 data lacks are stood in for, and the quest says so."""

AERIE = (-38.7, 45.4)
STRATHELAR = (-51.4, 39.4)
JETHRIC = (-32.8, 52.5)
XP_L50_2 = 5007346           # 2% of a level 50's step
XP_L60 = 95249732            # 2% of a level 60's step


def off(base, north, east):
    """A place a few tenths of a map unit from another."""
    return (round(base[0] + north, 1), round(base[1] + east, 1))


def stone(name, at, line):
    return dict(name=name, at=at, look="Teaching Stone", text=line)


def chain(title, giver, level, legs, xp, repeat_minutes=8640, once=False):
    """Errands one after another: each is given by the one before (the first by the giver); only the last pays. A leg is (receiver, parcel, text)."""
    rows, previous, seen = [], None, {}
    for i, (receiver, parcel, text) in enumerate(legs):
        last = i == len(legs) - 1
        seen[receiver] = seen.get(receiver, 0) + 1
        name = receiver if seen[receiver] == 1 else f"{receiver} ({seen[receiver]})"
        row = {"key": f"{title}-{i}", "title": title if i == 0 else f"{title}: {name}", "type": "visit", "level": level, "receiver": receiver, "parcel": parcel, "text": text,
               "xp": xp if last else 1, "repeatMinutes": 0 if once else (repeat_minutes if last else 1)}
        if once and last:
            row["once"] = True
        if i > 0:
            row["giver"] = previous
            row["after"] = f"{title}-{i - 1}"
            row["afterDone"] = True
        rows.append(row)
        previous = receiver
    return dict(title=title, giver=giver, level=level, text="", rows=rows)


QUESTS = [
    # ---- Southern Arramora: the Disciple of Orulaan (13.9N 48.5W) and Menaluc (12.3N 49.3W) --------------------------------------------------------------------------------------------------
    dict(chain("Alms Giving", "Menaluc", 50, [
        ("Disciple of Orulaan", "Alms Bag", "Menaluc of Southern Arramora (12.3N, 49.3W) gives you an Alms Bag for the Disciple of Orulaan: go northeast to the ramp at 14.1N, 48.1W, follow it up, and hand the "
                                            "bag to the Disciple at 13.9N, 48.5W. He has more work for you after.")], 2503673),
         at=(12.3, -49.3), giverLines=["Menaluc of Southern Arramora. The Disciple of Orulaan lives up the ramp to the northeast, and needs alms."],
         people=[dict(name="Disciple of Orulaan", at=(13.9, -48.5), lines=["A Disciple of Orulaan, up the ramp. The gromnies of the old island trouble my master's dreams."])]),
    dict(title="Sentience Lost", giver="Disciple of Orulaan", level=50, xp=12518366, repeat="6 days", standIn=True, kills=[("Ivory Gromnie Nestling", 10), ("Amethyst Gromnie Nestling", 10)],
         text="The Disciple of Orulaan wants ten Ivory Gromnie Nestlings and ten Amethyst Gromnie Nestlings killed: in the old guides they live in clusters on the unmapped S.H.R.E.T.H. Secret Island, west of "
              "the Mysterious Portal (29.7S, 50.2W), by way of the Malthabbor Ringway to the Northwest Shelf."),
    dict(title="Torment", giver="Disciple of Orulaan", level=50, xp=25036732, repeat="6 days", text="", rows=[
        {"key": "Torment", "title": "Torment", "type": "story", "level": 50, "xp": 25036732, "repeatMinutes": 8640,
         "text": "The Disciple of Orulaan wants five Ivory Gromnie Teeth and five Amethyst Gromnie Teeth, from the grown gromnies (not the nestlings) of the S.H.R.E.T.H. Secret Island."},
        {"key": "torment-ivory", "title": "Torment: Ivory Gromnie Teeth", "type": "collect", "level": 50, "kinds": ["Ivory Gromnie"], "goal": 5, "item": "Ivory Gromnie Tooth", "chance": 0.5, "xp": 1,
         "standIn": True, "after": "Torment", "text": "Take five Ivory Gromnie Teeth from Ivory Gromnies."},
        {"key": "torment-amethyst", "title": "Torment: Amethyst Gromnie Teeth", "type": "collect", "level": 50, "kinds": ["Amethyst Gromnie"], "goal": 5, "item": "Amethyst Gromnie Tooth", "chance": 0.5,
         "xp": 1, "standIn": True, "after": "Torment", "text": "Take five Amethyst Gromnie Teeth from Amethyst Gromnies."}]),
    dict(title="Sword of the Doomed Hero", giver="Vargil Darkener", level=50, xp=10000000, repeat="2 days", standIn=True, kills=[("Empowered Warath", 1)],
         text="Vargil Darkener of Arramora (15.1N, 45.8W) wants his brother avenged on the Empowered Warath, the boss of the Sword of the Doomed Hero dungeon in the south-east dunes. In the old guides a "
              "swordbearer and a group did it together; in Kingsland a creature of that level stands in. His reward was the Hero's Sword."),
    # ---- Osteth: the Drudge Citadel, the gypsies' camp of the Arwic Outlands (42.7N 6.5W) ---------------------------------------------------------------------------------------------------------------------
    dict(chain("Rashan's Last Word", "Spectre of Rashan Twoblades", 50, [
        ("Drudge Hero Shrine", "Drudgebane Sword", "The Spectre of Rashan Twoblades (15.3N, 23.7E, west of Cavendo) wants the Drudges' Shrine of Transcendence desecrated: lay the Drudgebane sword on the Drudge "
                                                  "Hero Shrine, in the dungeon near the Drudge Citadel (19.7N, 22.0E). Hero Drudges stand outside and do not attack unless you do. In Kingsland the shrine stands outside, by the portal."),
        ("Spectre of Rashan Twoblades", "Rashan's Desecration", "The shrine is desecrated. Return to the Spectre of Rashan Twoblades.")], 2503673),
         points=[stone("Drudge Hero Shrine", (19.7, 22.0), "The Drudges' Hero Shrine, near the Drudge Citadel. Hero Drudges stand about it.")]),
    dict(chain("Rescue the Folk", "Araton", 46, [
        ("First Stranded Wanderer", "Wand of Rescue", "Araton of the wandering folk (42.7N, 6.5W) gives you a Wand of Rescue: use it on three of their people in the far north of Osteth, on the edge of the large "
                                                       "crater lake at 48.3N, 10.2W. None of the mountains near Arwic can be climbed, so start from the outpost to the east or the battlefield lifestone."),
        ("Second Stranded Wanderer", "Wand of Rescue (one used)", "The first is rescued. Use the wand on the second."),
        ("Third Stranded Wanderer", "Wand of Rescue (two used)", "The second is rescued. Use the wand on the third."),
        ("Araton", "Wand of Rescue (spent)", "All three are rescued. Return to Araton: the wandering folk will sell you lesser tarot cards for less.")], 4199902),
         points=[stone("First Stranded Wanderer", (48.3, -10.2), "A wanderer of the gypsy folk, stranded in the far north of Osteth."),
                 stone("Second Stranded Wanderer", (48.4, -10.1), "A wanderer of the gypsy folk, stranded in the far north of Osteth."),
                 stone("Third Stranded Wanderer", (48.2, -10.3), "A wanderer of the gypsy folk, stranded in the far north of Osteth.")]),
    dict(chain("Golden Bean", "Elenura", 46, [
        ("Garden Plot", "Magic Bean", "Elenura of the wandering folk (42.6N, 6.6W) sells a gypsy's Magic Bean, a Mulch Trowel and a Watering Can: plant the bean in the garden plot near the wagons, and tend it "
                                      "as it grows (water it when it yellows, feed it when it goes limp). In Kingsland the gold is not asked."),
        ("Elenura", "Golden Bean", "The bean has grown into a rare Golden Bean. Bring it to Elenura.")], 4199902),
         points=[stone("Garden Plot", (42.6, -6.7), "A garden plot by the gypsies' wagons, where a Magic Bean is planted.")]),
    # ---- Linvak: Stubby's wasp errand, Mikaci's totems in Drudgerton -------------------------------------------------------------------------------------------------------------------------------------------
    dict(title="Get Buzzed!", giver="Stubby", level=40, xp=302922, once=True, collect=dict(kinds=["Onyx Phyntos Wasp"], goal=1, item="Onyx Honeycomb", chance=0.3),
         text="Stubby, northeast of Gurokora (26.1S, 37.7W), wants an Onyx Honeycomb: in the old guides the Wasp Breeder, guarded by Onyx Phyntos Wasps of level 43, keeps one at the bottom of the Wasp Breeder's "
              "Hideout (13.0S, 5.5W), east of the Northern Oriad Outpost. In Kingsland an Onyx Phyntos Wasp carries it."),
    dict(chain("Skull Totem", "Mikaci", 40, [
        ("Totem of the Crystal Caves", "Mikaci's Seal", "Mikaci of Drudgerton (12.5S, 21.2W) wants the Skull Totem from the Crystal Caves (7.4S, 30.7W): go through the dungeon, left at the T, right across the "
                                                       "bridge, along the right wall to a large open room, and jump down: the totem is in the centre. In Kingsland the totem stands by the caves' entrance."),
        ("Mikaci", "The Skull Totem", "You have the Skull Totem. Bring it to Mikaci.")], 4500000),
         at=(-12.5, -21.2), giverLines=["Mikaci of Drudgerton. Two totems of the old Drudges lie in the caves: I pay for each that is brought."],
         points=[stone("Totem of the Crystal Caves", (-7.4, -30.7), "A Drudge Skull Totem, at the entrance to the Crystal Caves.")]),
    dict(chain("Skeleton Totem", "Mikaci", 40, [
        ("Totem of the Silent City", "Mikaci's Writ", "Mikaci of Drudgerton wants the Skeleton Totem from the Silent City (8.0S, 23.6W), north-north-west of Drudgerton: a strong group to fight through. "
                                                      "The totem is in the third gate on the right. In Kingsland it stands by the Silent City's entrance."),
        ("Mikaci", "The Skeleton Totem", "You have the Skeleton Totem. Bring it to Mikaci.")], 8000000),
         points=[stone("Totem of the Silent City", (-8.0, -23.6), "A Drudge Skeleton Totem, at the entrance to the Silent City.")]),
    # ---- Rakani: Komeua's dried flowers ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------
    dict(title="Fetch Dried Flowers", giver="Komeua", level=25, xp=43000, repeat="6 days",
         collect=dict(kinds=["Parfal Niffis", "Listris Niffis", "Glissna Niffis", "Opor Niffis"], goal=10, item="Withered Blossom", chance=0.4),
         text="Komeua of Rakani (29.2N, 54.9E) wants ten Withered Blossoms. In the old guides you click the Flowering Bushes that spring up round the Naderu Greenwood, one or several blossoms each; "
              "in Kingsland the niffis of the Greenwood carry them. They stack, and need no combat but for that."),
    # ---- Jethric's Outpost (32.8S 52.5E), Fort Strathelar, the Aerie ---------------------------------------------------------------------------------------------------------------------------------
    dict(title="In the Name of Science", giver="Adora Fellar", at=off(JETHRIC, 0.1, 0.1), giverLines=["Adora Fellar of Jethric's Outpost. Science wants the dead studied, and the undead of the Foundry are plenty."],
         level=50, xp=14000000, repeat="7 days", standIn=True, kills=[("Elos Kalar", 1)],
         text="Adora Fellar of Jethric's Outpost wants Elos Kalar, a fixed spawn at 33.4S, 67.0E found with a small group of undead, killed."),
    dict(title="Magma Golem Madness", giver="Adrienne Starael", at=off(JETHRIC, -0.1, 0.1), giverLines=["Adrienne Starael of Jethric's Outpost. The lava flows breed golems, and one has gone mad."],
         level=50, xp=14000000, repeat="7 days", standIn=True, kills=[("Magma Golem", 1)],
         text="Adrienne Starael of Jethric's Outpost wants a Magma Golem, a fixed spawn at 35.1S, 58.6E among several others, killed. Be careful on the approach: the lava flows are held by golems and undead "
              "of level 60 to 62."),
    dict(title="Smash the Coral Golems", giver="Endaren Brightstar", at=off(JETHRIC, 0.1, -0.1), giverLines=["Endaren Brightstar of Jethric's Outpost. The coral golems of the Foundry coast are a nuisance to every rider."],
         level=55, xp=28000000, repeat="7 days", standIn=True, kills=[("Coral Golem", 10)],
         text="Endaren Brightstar of Jethric's Outpost wants ten Coral Golems smashed: they are found along some of the Foundry coastlines, counter-clockwise from the outpost; after riding east a while there is "
              "an area that spawns golems and mounted skeletons."),
    dict(title="Investigate Vothardun", giver="Jethric", at=off(JETHRIC, -0.2, 0.0), giverLines=["Jethric, of the Expeditionary Force, who gave this outpost its name. The city of Vothardun in the magma crater is the first work of the Atlan Foundry."],
         level=45, xp=7000000, once=True, standIn=True, kills=[("Vothardun Undead", 10)],
         text="Jethric of the outpost that bears his name wants you to go to the city of Vothardun in the magma crater to the east, and kill ten undead there: there is a shortcut portal at 33.1S, 56.7E that "
              "sends you to a safe plateau, from which a second portal goes down. Stay round the outskirts near the level's minimum: the undead swarm and shoot from far."),
    dict(title="Destroy the Anguish Felsisters", giver="Sia Jorlon", at=off(STRATHELAR, -0.1, -0.2), giverLines=["Sia Jorlon of Fort Strathelar. The Felsisters of the Ramparts must be thinned, or the fort is lost."],
         level=65, xp=192409114, repeat="6 days, 18 hours", standIn=True, kills=[("Anguish Felsister", 20)],
         text="Sia Jorlon of Fort Strathelar wants twenty Anguish Felsisters killed, in the solo areas of the Ramparts. Then go back to the fort."),
    dict(title="Destroy the Sorrow Thralls", giver="Argen Jenis", at=off(AERIE, -0.2, -0.1), giverLines=["Argen Jenis of the Aerie. The Thralls of the Ramparts are many; every one that falls is a favour."],
         level=60, xp=XP_L60, repeat="6 days, 18 hours", standIn=True, kills=[("Sorrow Thrall", 20)],
         text="Argen Jenis of the Aerie wants twenty Sorrow Thralls killed, in the various solo areas of the Ramparts. Then go back to the Aerie."),
    dict(title="Dora's Deadly Duffle", giver="Felsister Dora", at=(-41.1, 22.2), giverLines=["Felsister Dora of the north-west Ramparts. My bags are evil; I would have them gone."],
         level=60, xp=190499469, repeat="6 days", text="", rows=[
             {"key": "Dora's Deadly Duffle", "title": "Dora's Deadly Duffle", "type": "story", "level": 60, "xp": 190499469, "repeatMinutes": 8640,
              "text": "Felsister Dora (41.1S, 22.2E, far north-west of the Ramparts, a group zone) sends you through the portal beside her into a dungeon full of Evil Bags. Their accuracy is low but they hit hard; "
                      "two boulders follow you and kill almost anyone at the minimum level. A portal near the bottom room takes you back to Dora."},
             {"key": "dora-moderate", "title": "Dora's Deadly Duffle: Moderately Evil Bags", "type": "kill", "level": 55, "kinds": ["Moderately Evil Bag"], "goal": 10, "xp": 1, "standIn": True,
              "after": "Dora's Deadly Duffle", "text": "Kill ten Moderately Evil Bags, level 55 solos."},
             {"key": "dora-reasonable", "title": "Dora's Deadly Duffle: Reasonably Evil Bags", "type": "kill", "level": 60, "kinds": ["Reasonably Evil Bag"], "goal": 5, "xp": 1, "standIn": True,
              "after": "dora-moderate", "text": "Kill five Reasonably Evil Bags, level 60 solos."},
             {"key": "dora-horrible", "title": "Dora's Deadly Duffle: Horribly Evil Bags", "type": "kill", "level": 68, "kinds": ["Horribly Evil Bag"], "goal": 2, "xp": 1, "standIn": True,
              "after": "dora-reasonable", "text": "Kill two Horribly Evil Bags, level 68 solos."},
             {"key": "dora-duffle", "title": "Dora's Deadly Duffle: the Duffle", "type": "kill", "level": 70, "kinds": ["Dora's Deadly Duffle"], "goal": 1, "xp": 1, "standIn": True,
              "after": "dora-horrible", "text": "Kill Dora's Deadly Duffle, a level 70 solo Bag in the middle of the bottom room, then go back to Dora."}]),
]
