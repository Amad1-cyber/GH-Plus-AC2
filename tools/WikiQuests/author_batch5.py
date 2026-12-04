"""Wiki quests, batch 5 (2 December 2026): the ruins of the Tou-Tou, Shinoko's Fast Food, Mystic Rituals, the Moarsman Fin Soup, Journey to Linvak and the hunts of named uniques
(Arramora's Slay quests, Linvak's Slay Vuldor and the Gray Flayer). Facts are the old guides'; the words are Kingsland's own."""

LOOK_CHEST = "0x1F000029"


def spirit(name, at, line):
    return dict(name=name, at=at, lines=[line])


def chest(name, at, line):
    return dict(name=name, at=at, look=LOOK_CHEST, text=line)


def chain(title, giver, level, legs, xp, repeat_minutes=8640):
    """Steps one after another: each is given by the one before (the first by the giver); only the last pays. A leg is (receiver, parcel, text) for an errand
    or ("kill", kind, count, text) for a hunt given by the one before."""
    rows, previous = [], None
    for i, leg in enumerate(legs):
        last = i == len(legs) - 1
        row = {"key": f"{title}-{i}", "title": title if i == 0 else f"{title}: step {i + 1}", "level": level, "xp": xp if last else 1, "repeatMinutes": repeat_minutes if last else 1}
        if leg[0] == "kill":
            row.update(type="kill", kinds=[leg[1]], goal=leg[2], text=leg[3])
        else:
            row.update(type="visit", receiver=leg[0], parcel=leg[1], text=leg[2])
            row["title"] = title if i == 0 else f"{title}: {leg[0]}"
        if i > 0:
            row["giver"] = previous
            row["after"] = f"{title}-{i - 1}"
            row["afterDone"] = True
        rows.append(row)
        previous = leg[0] if leg[0] != "kill" else previous
    return dict(title=title, giver=giver, level=level, text="", rows=rows)


QUESTS = [
    # ---- Zu: the ruins of the ancient cities ----------------------------------------------------------------------------------------------------------------------
    dict(chain("The Ruins of Hebian-To", "Shi Seunawa", 23, [
        ("Restless Spirit of Hebian-To", "Shi Seunawa's Greeting", "Shi Seunawa of Zu asks you to explore the ruins of the ancient city of Hebian-To. Find the Restless Spirit at 13.8N, 69.1E and speak to it."),
        ("Hebian-To Chest", "The Spirit's Key", "The Spirit points the way to a chest at 14.0N, 68.4E. Open it: double-click it."),
        ("Shi Seunawa", "Rusty Blade", "The chest holds a Rusty Blade. Hand it to Shi Seunawa in Zu to finish.")], 43000),
         people=[dict(name="Shi Seunawa", at=(16.4, 73.8), lines=["Shi Seunawa of Zu. The ruins of the old cities hold what the Tumerok have forgotten; I send hunters to find it."]),
                 spirit("Restless Spirit of Hebian-To", (13.8, 69.1), "I was a citizen of Hebian-To. The ruins keep my rest from me.")],
         points=[chest("Hebian-To Chest", (14.0, 68.4), "A chest among the ruins of Hebian-To.")], repeat="6 days"),
    dict(chain("The Ruins of Lin", "Shi Burigawa", 23, [
        ("Restless Spirit of Lin", "The Rusty Blade", "Shi Burigawa of Zu takes the Rusty Blade of Hebian-To and sends you on to the ruins of Lin. Find the Restless Spirit at 11.9N, 68.2E and speak to it."),
        ("kill", "Listris Nefane", 4, "The Spirit asks you to destroy four Listris Nefane, which spawn about the ruins. Solo hunters: each kill counts."),
        ("Lin Tower Chest", "The Spirit's Thanks", "Return to the Spirit, and it points you to the tower of the ruins: a chest at 11.5N, 68.6E. Open it."),
        ("Shi Burigawa", "Muddy Wheel", "The chest holds a Muddy Wheel. Take it to Shi Burigawa in Zu to finish.")], 43000),
         people=[dict(name="Shi Burigawa", at=(16.5, 73.7), lines=["Shi Burigawa of Zu. The ruins of Lin hold their own spirits; mine is the errand of the Muddy Wheel."]),
                 spirit("Restless Spirit of Lin", (11.9, 68.2), "I was a citizen of Lin. Lay the nefane of the ruins to rest and I shall tell you where the wheel lies.")],
         points=[chest("Lin Tower Chest", (11.5, 68.6), "A chest in the tower of the ruins of Lin.")], repeat="6 days"),
    dict(chain("Journey to Linvak", "Akkilea", 30, [
        ("Pelloran", "Akkilea's Message to Pelloran", "Akkilea of Zu asks you to journey to Linvak and help form a plan against the Nemesis races. Go to Whitebay in the Rings of Oriad and speak to Pelloran (21.6S, 4.6W). The "
                                                       "portal to Linvak is in the Vesayen Islands; from the drop, walk west to the outpost and take the ringway to Whitebay."),
        ("Kanten", "Pelloran's Message to Kanten", "Pelloran sends you to Cavendo. Speak with Kanten (16.2N, 28.4E)."),
        ("Akkilea", "Kanten's Report", "Kanten has his part. Return to Akkilea in Zu for your reward.")], 25000, 120),
         people=[dict(name="Pelloran", at=(-21.6, -4.6), lines=["Pelloran of Whitebay. News from Omishan comes to me, and plans for the Nemesis races go from here."])], repeat="2 hours"),
    # ---- Shinoko: a meal carried round the islands ------------------------------------------------------------------------------------------------------------
    dict(chain("Fast Food", "Huavala", 20, [
        ("Marashi", "Slithis Shake", "Huavala of Shinoko gives you a Slithis Shake to bring to Marashi (5.9S, 70.8E), on the same island, round the mountains. No fighting is needed, but the way is not safe."),
        ("Ngala", "Cragstone Farms Sampler", "Marashi gives you the Cragstone Farms Sampler for Ngala, inside the rubble of the Hebian-To Ruins (14.0N, 69.7E)."),
        ("Grandule", "Gruttburger", "Ngala gives you a Gruttburger for Grandule, in a tree at the outpost at 1.0S, 55.6E."),
        ("Huavala", "Moarsman Fin Soup", "Grandule gives you the Moarsman Fin Soup Huavala wanted. Bring it back to Huavala in Shinoko.")], 1000, 1440),
         people=[dict(name="Huavala", at=(-7.0, 72.0), lines=["Huavala of Shinoko. A family of Tumerok scattered through the Lumari and the Tou-Tou depends on my cooking."]),
                 dict(name="Marashi", at=(-5.9, 70.8), lines=["Marashi, on the island of Shinoko, round the mountains."]),
                 dict(name="Ngala", at=(14.0, 69.7), lines=["Ngala, among the rubble of the Hebian-To Ruins."]),
                 dict(name="Grandule", at=(-1.0, 55.6), lines=["Grandule, in a tree at the outpost."])], repeat="24 hours"),
    dict(title="Moarsman Fin Soup", giver="Lupe", level=30, xp=60000, aliases=["Moarsman Fin Soup (Quest)"],
         collect=dict(kinds=["Fetid Moarsman", "Foul Moarsman", "Rank Moarsman", "Putrid Moarsman", "Serene Moarsman"], goal=3, item="Moarsman Fin", chance=0.3),
         text="Lupe of Hakata wants three Moarsman Fins for her soup. Every Moarsman has a chance to drop a fin."),
    # ---- Shoushi: Daggle's rituals ---------------------------------------------------------------------------------------------------------------------------
    dict(title="Mystic Rituals", giver="Daggle", at=(10.2, 21.5), level=20, repeat="6 days", aliases=["Mystic Rituals (1)", "Mystic Rituals (2)"],
         giverLines=["Daggle of Shoushi. The Drudge mystics' rituals want strange things: stingers of wasps, knuckles of beasts."], text="", standIn=True, rows=[
             {"key": "ritual-1", "title": "Mystic Rituals", "type": "collect", "level": 20, "kinds": ["Mire Phyntos Wasp"], "goal": 3, "item": "Mire Wasp Stinger", "chance": 0.3, "xp": 10000,
              "repeatMinutes": 8640, "text": "Daggle of Shoushi wants three Mire Wasp Stingers from the Mire Phyntos Wasps, level 20 hunters of the East Prosper Outpost."},
             {"key": "ritual-2", "title": "Mystic Rituals: the Knuckle", "type": "collect", "level": 20, "kinds": ["Eater of Bones"], "goal": 1, "item": "Eater of Bones' Knuckle", "chance": 0.5,
              "after": "ritual-1", "afterDone": True, "standIn": True, "xp": 16000, "repeatMinutes": 8640,
              "text": "Daggle wants the Eater of Bones, a rare Monouga of level 23 found in most of the Prosper Marches, most often in the Fettermounds and on the road to the Slavetaker area: its "
                      "knuckle. A job for a small group."}]),
    # ---- the hunts of named uniques -------------------------------------------------------------------------------------------------------------------------------
    dict(title="Slay Rymeras", giver="Voice of the Singularity", level=46, xp=4000000, repeat="24 hours", kills=[("Revenant Praetor", 1)],
         text="The Voice of the Singularity, south of the Star Beacon on Southern Arramora (11.8N, 49.1W), asks you to find and slay Rymeras, a Revenant of level 54 with four thousand health "
              "who moves between a few fixed places. In Kingsland a Revenant Praetor stands in for him. For those aligned to the Dominion."),
    dict(title="Slay Uran the Black", giver="Venedeta's Servant", level=46, xp=3000000, repeat="24 hours", kills=[("Shadow Soldier", 1)],
         text="Venedeta's Servant, west of the Star Beacon on Southern Arramora (12.1N, 49.4W), asks you to find and slay Uran the Black, a renegade Shadow of level 53 who stole arcana from Lord "
              "Venedeta. In Kingsland a Shadow Soldier stands in for him. For those aligned to the Shadow."),
    dict(title="Slay Veran", giver="Mara Sereda", level=46, xp=3000000, repeat="24 hours", standIn=True, kills=[("Veran", 1)],
         text="Mara Sereda, southwest of the Star Beacon on Southern Arramora (11.6N, 49.5W), asks you to find and slay Veran, a renegade Virindi of level 53 with four thousand health. For those "
              "aligned to the Order."),
    dict(title="Slay the Demented Warath", giver="Vere Anthor", level=46, xp=7000000, repeat="24 hours", standIn=True, kills=[("Demented Warath", 1)],
         text="Vere Anthor, on the Central Arramora Plateau (23.0N, 48.3W), asks you to find and slay the Demented Warath, a Warath of level 50 with a powerful knockback that reflects "
              "damage. A job for a small group."),
    dict(title="Slay the Shattered Golem", giver="Randon Fordes", level=46, xp=5000000, repeat="24 hours", standIn=True, kills=[("Shattered Golem", 1)],
         text="Randon Fordes, in Eastern Arramora (13.4N, 41.4W), asks you to find and slay the Shattered Golem, a solo monster of level 52 with 3,850 health that is known to spawn in "
              "varied places."),
    dict(title="Slay Vuldor", giver="Iridar Vel'Kaid", level=46, xp=5000000, repeat="24 hours", kills=[("Gurog Warlord", 1)], aliases=[],
         text="Iridar Vel'Kaid, east of Linvak Tukal (10.2S, 30.1W), asks you to slay Gurog Vuldor, who has been found by the Eastern Thusik Outpost, the Northeast Winterhollows Outpost, "
              "Keidelur and southwest of Ondekodo, and moves his base. In Kingsland a Gurog Warlord stands in for him."),
    dict(title="Slay the Gray Flayer", giver="Portus", level=46, xp=3000000, repeat="24 hours", kills=[("Tempest Flayer", 1)], aliases=["Slay the Grey Flayer"],
         text="Portus, east of Linvak Tukal (10.1S, 30.2W), asks you to find and slay the Gray Flayer, a solo flayer of level 53 with four thousand health and no accomplices, who spawns in "
              "varied places. In Kingsland a Tempest Flayer stands in for it."),
]
