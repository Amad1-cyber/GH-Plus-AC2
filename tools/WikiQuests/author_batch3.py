"""Wiki quests, batch 3 (2 December 2026): Omishan. Zu and the Tou-Tou, Hakata and the Vesayen Isles, Ikeras, Rakani and Ankoro.
Facts (givers, places, levels, experience, how often) are the old guides'; the words are Kingsland's own."""


def stone(name, at, line):
    return dict(name=name, at=at, look="Teaching Stone", text=line)


QUESTS = [
    # ---- Zu: Akkilea's errands ---------------------------------------------------------------------------------------------------------------
    dict(title="Mimbu Negotiations", giver="Akkilea", level=20, repeat="2 hours", text="", rows=[
        {"key": "mimbu-out", "title": "Mimbu Negotiations", "type": "visit", "level": 20, "receiver": "Sachem Mimbu", "parcel": "Akkilea's Message of Peace", "xp": 1, "repeatMinutes": 1,
         "text": "Akkilea of Zu wants a message of peace taken to the Mimbu, against a common enemy. Speak to the Sachem Mimbu in the Kydi Delta (0.3S, 40.8E), and do not kill any Mimbu on the way: that would fail the errand."},
        {"key": "mimbu-back", "title": "Mimbu Negotiations: the answer", "type": "visit", "level": 20, "giver": "Sachem Mimbu", "receiver": "Akkilea", "parcel": "The Sachem's Answer",
         "after": "mimbu-out", "afterDone": True, "xp": 25000, "repeatMinutes": 120, "text": "The Sachem has answered. Take his word back to Akkilea in Zu."}]),
    dict(title="Purification", giver="Akkilea", level=24, repeat="2 hours", text="",
         points=[stone("Great Deru Shrine", (27.9, 54.7), "The Great Deru Shrine, at the top of the Deru Tree in Rakani.")], rows=[
        {"key": "pure-1", "title": "Purification", "type": "visit", "level": 24, "receiver": "The Mistress Of Shadows", "parcel": "Akkilea's Talisman", "xp": 1, "repeatMinutes": 1,
         "text": "Akkilea of Zu asks you to purify his talisman. The first to try is the Mistress of Shadows in Ikeras (10.8N, 62.2E). Hand it to her."},
        {"key": "pure-2", "title": "Purification: the Servant of the Empire", "type": "visit", "level": 24, "giver": "The Mistress Of Shadows", "receiver": "The Servant Of The Empire",
         "parcel": "Akkilea's Talisman (from the Mistress)", "after": "pure-1", "afterDone": True, "xp": 1, "repeatMinutes": 1,
         "text": "She cannot cleanse it. Try the Servant of the Empire (9.5N, 63.1E)."},
        {"key": "pure-3", "title": "Purification: the Hand of Asheron", "type": "visit", "level": 24, "giver": "The Servant Of The Empire", "receiver": "The Hand of Asheron",
         "parcel": "Akkilea's Talisman (from the Servant)", "after": "pure-2", "afterDone": True, "xp": 1, "repeatMinutes": 1,
         "text": "Nor can he. Try the Hand of Asheron (10.1N, 62.0E)."},
        {"key": "pure-4", "title": "Purification: the Great Deru Shrine", "type": "visit", "level": 24, "giver": "The Hand of Asheron", "receiver": "Great Deru Shrine",
         "parcel": "Akkilea's Talisman (from the Hand)", "after": "pure-3", "afterDone": True, "xp": 1, "repeatMinutes": 1,
         "text": "Even the Hand of Asheron will not take it: a greater power must cleanse it. The Great Deru Shrine stands at the top of the Deru Tree in Rakani (27.9N, 54.7E)."},
        {"key": "pure-5", "title": "Purification: the cleansed talisman", "type": "visit", "level": 24, "giver": "Great Deru Shrine", "receiver": "Akkilea",
         "parcel": "Cleansed Talisman", "after": "pure-4", "afterDone": True, "xp": 25000, "repeatMinutes": 120,
         "text": "The shrine has cleansed the talisman. Take it back to Akkilea in Zu."}]),
    dict(title="Cleanse the Burial Mound", giver="Spirit of Hakemi", level=25, xp=75000, repeat="2 days", reward="Staff of Unaro",
         text="The Spirit of Hakemi, at Unaro's burial mound southeast of Ikeras (6.7N, 66.8E), asks you to purify the mound with the rare ichor of the niffis and nefane: one from a "
              "Glissna Niffis, one from a Listris Niffis and one from an Opor Niffis, then one from an Opor Nefane. Ichors are rare; the Crumbled Sanctuary in the Naderu Greenwood is a good place to "
              "look. Take them to the Spirit. Your reward is a weapon of Unaro (the staff, in Kingsland).",
         rows=[
             {"key": "Cleanse the Burial Mound", "title": "Cleanse the Burial Mound", "type": "story", "level": 25, "xp": 75000, "repeatMinutes": 2880, "reward": "Staff of Unaro",
              "text": "Purify Unaro's burial mound by hunting niffis and nefane for their rare ichor, and bring the four ichors to the Spirit of Hakemi."},
             {"key": "ichor-glissna", "title": "Cleanse the Burial Mound: Glissna ichor", "type": "collect", "level": 25, "kinds": ["Glissna Niffis"], "goal": 1, "item": "Glissna Ichor",
              "chance": 0.15, "xp": 1, "after": "Cleanse the Burial Mound", "text": "Take a Glissna Ichor from a Glissna Niffis."},
             {"key": "ichor-listris", "title": "Cleanse the Burial Mound: Listris ichor", "type": "collect", "level": 25, "kinds": ["Listris Niffis"], "goal": 1, "item": "Listris Ichor",
              "chance": 0.15, "xp": 1, "after": "Cleanse the Burial Mound", "text": "Take a Listris Ichor from a Listris Niffis."},
             {"key": "ichor-opor", "title": "Cleanse the Burial Mound: Opor ichor", "type": "collect", "level": 25, "kinds": ["Opor Niffis"], "goal": 1, "item": "Opor Ichor",
              "chance": 0.15, "xp": 1, "after": "Cleanse the Burial Mound", "text": "Take an Opor Ichor from an Opor Niffis."},
             {"key": "ichor-nefane", "title": "Cleanse the Burial Mound: Nefane ichor", "type": "collect", "level": 30, "kinds": ["Opor Nefane"], "goal": 1, "item": "Opor Nefane Ichor",
              "chance": 0.2, "xp": 1, "after": "Cleanse the Burial Mound", "text": "The Spirit asks last for an ichor of an Opor Nefane: a solo hunter of level 30, found all through the Naderu."}]),
    dict(title="Ero-Bal Remains", giver="Shi Andauri", at=(16.5, 74.0), level=22, xp=15000, repeat="6 days",
         giverLines=["Shi Andauri of Zu. The Rea-bal on the Tou-Tou Peninsula were Tumerok once, and their remains should be laid to rest."],
         collect=dict(kinds=["Rea-bal"], goal=5, item="Ero-bal Remains", chance=0.25),
         text="Shi Andauri of Zu asks for five Ero-bal Remains, a fairly rare drop of the Rea-bal on the Tou-Tou Peninsula southwest of the town, to be laid to rest in a Tumerok grave."),
    # ---- Hakata and the Vesayen Isles -------------------------------------------------------------------------------------------------------------
    dict(title="Burun Interdiction", giver="Keranua", level=25, xp=180000, kills=[("Browerk Burun Patrol", 20)],
         text="Keranua of Hakata wants twenty of the Burun scouts about the town destroyed before the short time is up: the patrols of the Browerk Burun, level 34, hunt alone. "
              "Fetch potions before you ask."),
    dict(title="Burun Orders", giver="Keranua", level=25, text="", rows=[
        {"key": "orders-1", "title": "Burun Orders", "type": "collect", "level": 25, "kinds": ["Browerk Burun Patrol"], "goal": 1, "item": "Burun Orders", "chance": 0.1, "xp": 1,
         "text": "Burun Orders have a small chance to fall from the scouts near Hakata. Find a copy and hand it to Keranua."},
        {"key": "orders-2", "title": "Burun Orders: Akkilea", "type": "visit", "level": 25, "receiver": "Akkilea", "parcel": "Burun Orders (to be translated)", "after": "orders-1", "afterDone": True, "xp": 1,
         "text": "Keranua cannot read them. Take the orders to Akkilea in Zu to be translated."},
        {"key": "orders-3", "title": "Burun Orders: Keranua", "type": "visit", "level": 25, "giver": "Akkilea", "receiver": "Keranua", "parcel": "Translated Burun Orders", "after": "orders-2",
         "afterDone": True, "xp": 1, "text": "Akkilea has translated them. Take the Translated Burun Orders back to Keranua."},
        {"key": "orders-4", "title": "Burun Orders: Ariatah", "type": "visit", "level": 25, "giver": "Keranua", "receiver": "Ariatah", "parcel": "Translated Burun Orders (for Ariatah)", "after": "orders-3",
         "afterDone": True, "xp": 35000, "text": "Last, take the translated orders to Ariatah, also in Hakata (8.6N, 75.8E)."}]),
    dict(title="Moarsman Mania", giver="Polauri", move=[dict(name="Polauri", at=(8.3, 76.2))], level=25, xp=100000, repeat="6 days",
         points=[stone("Moarsman Shrine", (6.2, 79.0), "A mysterious Moarsman shrine above the Temple of Roots. Several Moarsmen of levels 31 to 36 stand round it.")],
         text="Polauri of Hakata sends you to the Moarsman Shrine above the Temple of Roots (6.2N, 79.0E): run in, touch the shrine, and run out. Touching it calls a Moarsman Deacon "
              "of level 35; kill it and take its Ancient Temple Amulet. In Kingsland a Foul Moarsman of the shrine carries the amulet. Bring it to Polauri.",
         rows=[
             {"key": "Moarsman Mania", "title": "Moarsman Mania", "type": "story", "level": 25, "xp": 100000, "repeatMinutes": 8640,
              "text": "Explore a mysterious Moarsman shrine above the Temple of Roots, and bring Polauri the Ancient Temple Amulet."},
             {"key": "mania-shrine", "title": "Moarsman Mania: the Moarsman Shrine", "type": "visit", "level": 25, "receiver": "Moarsman Shrine", "parcel": "Polauri's Shrine Offering", "xp": 1,
              "after": "Moarsman Mania", "text": "Touch the Moarsman Shrine (6.2N, 79.0E): double-click it."},
             {"key": "mania-amulet", "title": "Moarsman Mania: the Ancient Temple Amulet", "type": "collect", "level": 25, "kinds": ["Foul Moarsman"], "goal": 1, "item": "Ancient Temple Amulet",
              "chance": 0.25, "xp": 1, "after": "mania-shrine", "afterDone": True, "text": "Kill the Moarsman the shrine calls and loot its Ancient Temple Amulet."}]),
    dict(title="Ancient Amulet", giver="Polauri", level=25, repeat="6 days", text="", rows=[
        {"key": "amulet-1", "title": "Ancient Amulet", "type": "visit", "level": 25, "receiver": "Tuamoa", "parcel": "Ancient Temple Amulet (for Tuamoa)", "xp": 1, "repeatMinutes": 1,
         "text": "Polauri of Hakata wants the purpose of the Ancient Temple Amulet found. Take it to Tuamoa near Sanctuary (8.1S, 87.1E): the ringway goes there."},
        {"key": "amulet-2", "title": "Ancient Amulet: the Great Deru Shrine", "type": "visit", "level": 25, "giver": "Tuamoa", "receiver": "Great Deru Shrine", "parcel": "Ancient Temple Amulet (from Tuamoa)",
         "after": "amulet-1", "afterDone": True, "xp": 1, "repeatMinutes": 1, "text": "Tuamoa sends you on to the Great Deru Shrine at the top of the Deru Tree in Rakani (28.0N, 54.8E)."},
        {"key": "amulet-3", "title": "Ancient Amulet: Tuamoa again", "type": "visit", "level": 25, "giver": "Great Deru Shrine", "receiver": "Tuamoa", "parcel": "Shiny Temple Amulet",
         "after": "amulet-2", "afterDone": True, "xp": 1, "repeatMinutes": 1, "text": "The shrine gives back a Shiny Temple Amulet. Return to Tuamoa at Sanctuary."},
        {"key": "amulet-4", "title": "Ancient Amulet: Polauri", "type": "visit", "level": 25, "giver": "Tuamoa", "receiver": "Polauri", "parcel": "Shiny Temple Amulet (for Polauri)",
         "after": "amulet-3", "afterDone": True, "xp": 28000, "repeatMinutes": 8640, "text": "Last, take the amulet back to Polauri in Hakata."}]),
    # ---- Rakani, Ankoro, Ikeras -------------------------------------------------------------------------------------------------------------------------
    dict(title="Improve the Honey Crop", giver="Komeua", at=(29.2, 54.9), level=25, xp=43000, repeat="6 days", kills=[("Ulu Sclavus", 10)],
         giverLines=["Komeua of Rakani. The Sclavus raid my hives every night, and the honey is all I have."],
         text="Komeua of Rakani keeps hives that the Ulu Sclavus raid: ten of them to be killed. They spawn in many places, southwest of Rakani, near Zu and in the northeast of Lumari."),
    dict(title="Slay the Shrethwarden", giver="Kiral", level=30, xp=40000, repeat="2 days", standIn=True, kills=[("Burun Shrethwarden", 1)],
         text="Kiral of Rakani wants the Burun Shrethwarden slain in the Shreth Spawning Pit (31.3N, 59.3E) in the Naderu Greenwood. The way runs past Hunter Shreth to a Burun Doorkeeper "
              "and its key; the warden itself spawns with a couple of Shreth. Bring a small group."),
    dict(title="The Sclavus Hierophant's Cabals", giver="Seskri the Sclavus Scholar", level=22, xp=115000, repeat="3 days",
         text="Seskri the Sclavus Scholar of Ikeras asks for the talisman the Faisi Sclavus Hierophant stole from her, and for the four temple talismans that open his way: one from each "
              "Sclavus camp (the Aste at 11.0N 54.8E, the Essa at 6.5N 58.1E, the Sata at 11.0S 69.5E and the Ulu at 2.5S 77.5E), then the Hierophant's own, from the Faisi Sclavus at "
              "the temple (8.8N, 67.9E). Bring a group.",
         rows=[
             {"key": "The Sclavus Hierophant's Cabals", "title": "The Sclavus Hierophant's Cabals", "type": "story", "level": 22, "xp": 115000, "repeatMinutes": 4320,
              "text": "Recover the talisman the Faisi Sclavus Hierophant stole from Seskri, by way of the four Sclavus temples."},
             {"key": "cabal-aste", "title": "The Sclavus Hierophant's Cabals: Aste talisman", "type": "collect", "level": 22, "kinds": ["Aste Sclavus"], "goal": 1, "item": "Aste Sclavus Talisman",
              "chance": 0.12, "xp": 1, "after": "The Sclavus Hierophant's Cabals", "text": "Loot an Aste talisman from the Aste Sclavus camp (11.0N, 54.8E)."},
             {"key": "cabal-essa", "title": "The Sclavus Hierophant's Cabals: Essa talisman", "type": "collect", "level": 22, "kinds": ["Essa Sclavus"], "goal": 1, "item": "Essa Sclavus Talisman",
              "chance": 0.12, "xp": 1, "after": "The Sclavus Hierophant's Cabals", "text": "Loot an Essa talisman from the Essa Sclavus camp (6.5N, 58.1E)."},
             {"key": "cabal-sata", "title": "The Sclavus Hierophant's Cabals: Sata talisman", "type": "collect", "level": 22, "kinds": ["Sata Sclavus"], "goal": 1, "item": "Sata Sclavus Talisman",
              "chance": 0.12, "xp": 1, "after": "The Sclavus Hierophant's Cabals", "text": "Loot a Sata talisman from the Sata Sclavus camp (11.0S, 69.5E)."},
             {"key": "cabal-ulu", "title": "The Sclavus Hierophant's Cabals: Ulu talisman", "type": "collect", "level": 22, "kinds": ["Ulu Sclavus"], "goal": 1, "item": "Ulu Sclavus Talisman",
              "chance": 0.12, "xp": 1, "after": "The Sclavus Hierophant's Cabals", "text": "Loot an Ulu talisman from the Ulu Sclavus camp (2.5S, 77.5E)."},
             {"key": "cabal-faisi", "title": "The Sclavus Hierophant's Cabals: the Hierophant's talisman", "type": "collect", "level": 24, "kinds": ["Faisi Sclavus Fangchief"], "goal": 1,
              "item": "Hierophant Talisman", "chance": 0.6, "xp": 1, "after": "The Sclavus Hierophant's Cabals",
              "text": "Slay the Faisi Sclavus Hierophant at the temple (8.8N, 67.9E): in Kingsland a Faisi Sclavus Fangchief carries his talisman."}]),
    dict(title="Deep Darkenfowl Egg Hunt", giver="Akhri the Egg Collector", level=20, xp=18000,
         collect=dict(kinds=["Darkenfowl Hen", "Darkenfowl Stray"], goal=1, item="Deep Darkenfowl Egg", chance=0.12),
         text="Akhri the Egg Collector, in the Kydi Delta, wants an egg from the Deep Darkenfowl Roosts (7.2N, 47.9E): kill darkenfowl there until one drops a Deep Darkenfowl Egg, and bring it to him."),
    dict(title="Chthonic Darkenfowl Egg Hunt", giver="Akhri the Egg Collector", level=20, xp=36000,
         collect=dict(kinds=["Darkenfowl Hen"], goal=1, item="Chthonic Darkenfowl Egg", chance=0.06),
         text="Akhri the Egg Collector wants the rarer egg of the chthonic darkenfowl from the Deep Darkenfowl Roosts (7.2N, 47.9E): a job for a small group. In Kingsland the Darkenfowl Hens "
              "of the roosts carry it."),
]
