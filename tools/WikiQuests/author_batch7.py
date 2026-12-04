"""Wiki quests, batch 7 (2 December 2026): the rest of the Tou-Tou ruins, the Sieve of Asshmak, Ero-Bal Purification, and Stubby's two errands across Linvak.
Facts (givers, places, levels, experience, how often) are the old guides'; the words are Kingsland's own."""

LOOK_CHEST = "0x1F000029"


def spirit(name, at, line):
    return dict(name=name, at=at, lines=[line])


def chest(name, at, line):
    return dict(name=name, at=at, look=LOOK_CHEST, text=line)


def stone(name, at, line):
    return dict(name=name, at=at, look="Teaching Stone", text=line)


def chain(title, giver, level, legs, xp, repeat_minutes=8640, once=False):
    """Steps one after another: each is given by the one before (the first by the giver); only the last pays. A leg is (receiver, parcel, text) for an errand
    or ("kill", kind, count, text) for a hunt."""
    rows, previous = [], None
    for i, leg in enumerate(legs):
        last = i == len(legs) - 1
        row = {"key": f"{title}-{i}", "level": level, "xp": xp if last else 1, "repeatMinutes": 0 if once else (repeat_minutes if last else 1)}
        if leg[0] == "kill":
            row.update(type="kill", kinds=[leg[1]], goal=leg[2], text=leg[3], title=title if i == 0 else f"{title}: step {i + 1}")
        else:
            row.update(type="visit", receiver=leg[0], parcel=leg[1], text=leg[2], title=title if i == 0 else f"{title}: {leg[0]}")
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
    # ---- Zu and the Tou-Tou: the ruins of Baishi and Yanshi, and the Sieve of Asshmak -----------------------------------------------------------------------------------
    dict(chain("The Ruins of Baishi", "Shi Lezawa", 30, [
        ("Restless Spirit of Baishi", "Shi Lezawa's Greeting", "Shi Lezawa of Zu asks you to explore the ruins of the ancient city of Baishi, southwest of Zu. Find the Restless Spirit at 13.6N, 66.6E and speak to it."),
        ("Baishi Forsaken Chest", "The Spirit's Warning", "The Spirit sends you into the basement mini-dungeon beside it, where Awaro-bal of level 31 come two at a time. At the end of the hall stands a Forsaken Chest: open it."),
        ("Shi Lezawa", "Lost Key", "The chest holds the Lost Key. Bring it to Shi Lezawa in Zu: she gives you the key back.")], 100000),
         move=[dict(name="Shi Lezawa", at=(16.1, 73.5))],
         people=[spirit("Restless Spirit of Baishi", (13.6, 66.6), "I was a citizen of Baishi. The key that opens my rest lies in the basement beside me.")],
         points=[chest("Baishi Forsaken Chest", (13.6, 66.8), "A Forsaken Chest at the end of the hall of the basement of Baishi.")], repeat="5 days, 23 hours"),
    dict(chain("The Ruins of Yanshi", "Shi Ehrietawa", 30, [
        ("kill", "Burun Rehir", 1, "Shi Ehrietawa of Zu asks you to explore the ruins of Yanshi, taken over by the Burun, where Blackmire was built (20.1N, 62.5E; the ringway goes to the Northwestern Tou-Tou "
                                   "Outpost). Kill the Burun High Shaman, a solo Burun of level 34 with two Kiree Burun and a Burun Keerik at his side. In Kingsland a Burun Rehir stands in for him."),
        ("High Shaman's Cache", "Ehrietawa's Seal", "The High Shaman is dead. Open his cache in the ruins and take the Aged Jade: double-click the cache."),
        ("Shi Ehrietawa", "Aged Jade", "Bring the Aged Jade to Shi Ehrietawa in Zu: she gives it back to you.")], 150000),
         people=[dict(name="Shi Ehrietawa", at=(16.5, 73.9), lines=["Shi Ehrietawa of Zu. Yanshi was a city before the Burun took it; I send hunters to see what they hold."])],
         points=[chest("High Shaman's Cache", (20.1, 62.4), "The cache of the Burun High Shaman, among the ruins of Yanshi.")], repeat="5 days, 23 hours"),
    dict(chain("The Sieve of Asshmak", "Subchieftain Gruu", 28, [
        ("Sieve of Asshmak", "Gruu's Story", "Subchieftain Gruu, exiled past the Shrine of the Leaf (34.7N, 47.8E), tells his story: he wants his chieftain's cooking tool, the Sieve of Asshmak, back. It lies on the ground "
                                              "in the Burun village of Blackmire (20.3N, 62.5E), near the Northwest Tou-Tou Outpost. No fighting is needed, but there are Fetich Spawns and groups of Burun about."),
        ("Subchieftain Gruu", "The Sieve of Asshmak", "You have the sieve. Return it to Subchieftain Gruu: his Asshmak Spittle is needed for Shenua the Cunning.")], 38000),
         move=[dict(name="Subchieftain Gruu", at=(34.7, 47.8))],
         points=[stone("Sieve of Asshmak", (20.3, 62.5), "A sieve lying on the ground in the Burun village of Blackmire.")], repeat="6 days, 12 hours"),
    # ---- Mayoi: Valentaua's purification ----------------------------------------------------------------------------------------------------------------------------------------------
    dict(title="Ero-Bal Purification", giver="Valentaua", level=24, xp=140000, repeat="20 hours",
         points=[stone("Shrine of Ezheret", (-7.2, 72.4), "The Shrine of Ezheret, southeast of Shinoko. Corrupted Spirit Eggs are laid upon it.")],
         text="", rows=[
             {"key": "Ero-Bal Purification", "title": "Ero-Bal Purification", "type": "story", "level": 24, "xp": 140000, "repeatMinutes": 1200,
              "text": "Valentaua of Mayoi (4.5S, 44.7E) asks you to purify the Ero-bal: twelve Corrupted Spirit Eggs from the Cursed Rea-bal east of the Southern Tou-Tou Outpost, laid on the Shrine of Ezheret "
                      "southeast of Shinoko (7.2S, 72.4E), and the Cursed Master Rea-bal beyond it. A job for a group."},
             {"key": "purify-eggs", "title": "Ero-Bal Purification: the Corrupted Spirit Eggs", "type": "collect", "level": 24, "kinds": ["Cursed Rea-bal"], "goal": 12, "item": "Corrupted Spirit Egg",
              "chance": 0.5, "xp": 1, "after": "Ero-Bal Purification", "text": "Collect twelve Corrupted Spirit Eggs from the Cursed Rea-bal of level 29. They do not stack: keep twelve places free."},
             {"key": "purify-shrine", "title": "Ero-Bal Purification: the Shrine of Ezheret", "type": "visit", "level": 24, "receiver": "Shrine of Ezheret", "parcel": "Valentaua's Offering", "xp": 1,
              "after": "purify-eggs", "afterDone": True, "text": "Lay the eggs on the Shrine of Ezheret (7.2S, 72.4E): double-click it."},
             {"key": "purify-master", "title": "Ero-Bal Purification: the Cursed Master Rea-bal", "type": "kill", "level": 24, "kinds": ["Cursed Rea-bal"], "goal": 1,
              "xp": 1, "after": "purify-shrine", "afterDone": True,
              "text": "The eggs are laid, and the shrine opens a dark room full of Cursed Rea-bal: Valentaua sends you in. Beyond them stands the Cursed Master Rea-bal of level 32: in Kingsland a Cursed Rea-bal "
                      "stands in for it. Lure them one at a time."}]),
    # ---- Linvak: Stubby's errands -----------------------------------------------------------------------------------------------------------------------------------------------------------------
    dict(chain("Find My Idiot Son", "Lord Stubbington III", 40, [
        ("Moose Rickenson", "Lord Stubbington's Query", "Lord Stubbington III, at the Eastern Gevoth Outpost (8.7S, 52.6W), asks you to find his idiot son Stubby. Begin at Ondekodo: speak to Moose Rickenson (19.7S, 31.2W)."),
        ("Gallus", "Moose's Hint", "Moose Rickenson sends you to Whitebay, to the grizzled war hero Gallus (21.4S, 4.8W), about Stubby."),
        ("Lahry", "Gallus's Hint", "Gallus sends you on to Lahry, east of Cragstone (29.6N, 7.8W). Do not mention rabbits."),
        ("Furs Turfna", "Lahry's Hint", "Lahry sends you to the entrepreneur Furs Turfna, southeast of Cragstone (31.9N, 11.8W)."),
        ("Stubby", "Furs's Hint", "Furs Turfna points you to Stubby, northeast of Gurokora (26.1S, 37.7W)."),
        ("Lord Stubbington III", "Stubby's Word", "You have found Stubby. Bring his word back to Lord Stubbington III.")], 151461, once=True),
         move=[dict(name="Lord Stubbington III", at=(-8.7, -52.6))],
         people=[dict(name="Moose Rickenson", at=(-19.7, -31.2), lines=["Moose Rickenson of Ondekodo. Half the lost sons of Linvak pass by my stall."]),
                 dict(name="Furs Turfna", at=(31.9, -11.8), lines=["Furs Turfna, entrepreneur, south-east of Cragstone. Furs are my trade, and gossip."])]),
    dict(chain("Dairy Heir", "Stubby", 40, [
        ("Moose Rickenson", "Stubby's Request", "Stubby, northeast of Gurokora (26.1S, 37.7W), has inherited a dillo herd that needs curing. Speak to Moose Rickenson in Ondekodo (19.7S, 31.2W); he wants a set of Reaper Horns "
                                                 "and gives a Dillobell."),
        ("Panthem the Dillo", "Moose's Dillobell", "Use the Dillobell on the three named dillos of the farm at 18S, 18.7W, in order: first Panthem."),
        ("Sahs the Dillo", "Dillobell (Panthem done)", "Next, Sahs."),
        ("Kijoma the Dillo", "Dillobell (Sahs done)", "Last, Kijoma."),
        ("Stubby", "The Used Dillobell", "The herd is cured. Hand the Dillobell back to Stubby.")], 302922, once=True),
         points=[stone("Panthem the Dillo", (-18.0, -18.7), "A dillo of the Olvidan farm, sick with its herd."),
                 stone("Sahs the Dillo", (-18.1, -18.6), "A dillo of the Olvidan farm, sick with its herd."),
                 stone("Kijoma the Dillo", (-18.2, -18.7), "A dillo of the Olvidan farm, sick with its herd.")]),
]
