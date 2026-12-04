"""Wiki quests, batch 1 (2 December 2026): the kill quests of Arwic, the Prosper Marches, Zu, Hakata, Rakani, Ankoro, Drudgerton and Knorr whose creatures the world has.
Facts (giver, place, level, experience, how often, what to kill and how many) are the old guides'; the words are Kingsland's own."""

QUESTS = [
    # ---- Arwic: the first hunts --------------------------------------------------------------------------------------
    dict(title="Destroy the Tanglefoot Vermin", giver="Grey Ondaros", level=1, xp=150, repeat="20 hours", kills=[("Tanglefoot Vermin", 5)],
         text="Grey Ondaros of Arwic pays for five Tanglefoot Vermin from the land north of the town. Defeat them and come back to him."),
    dict(title="Exterminate the Green Phyntos Wasps", giver="Krestovmik", level=2, xp=200, repeat="20 hours", kills=[("Green Phyntos Wasp", 5)],
         text="Krestovmik of Arwic wants the Green Phyntos Wasps south of the town cleared out: five of them, then back to him."),
    dict(title="Put Down the Carrion Shreth", giver="Oriona", level=2, xp=315, repeat="20 hours", kills=[("Carrion Shreth", 5)],
         text="Oriona of Arwic asks for five Carrion Shreth from the land northeast of the town. They go about in packs, so keep a friend close."),
    # ---- the Prosper Marches: Cavendo and Shoushi --------------------------------------------------------------------------------
    dict(title="Beetle Hunt", giver="Kanten", level=11, xp=1500, repeat="2 hours", kills=[("Poison Scythe Beetle", 1)],
         text="Kanten of Cavendo wants a Poison Scythe Beetle killed. They roam round the Prosper Fettermound, east of the West Prosper Outpost, and it is a job for a small group."),
    dict(title="A Calamity of Crones", giver="Jlorryen", giverLines=["I am Jlorryen of Shoushi. The crones round the East Prosper Outpost grow bolder every season; I pay hunters who thin them out."], at=(10.1, 21.0), level=20, xp=11000, repeat="6 days",
         kills=[("Pain Crone", 6), ("Torment Crone", 8), ("Beldam Crone", 9)],
         text="Jlorryen of Shoushi wants the crones near the East Prosper Outpost thinned out: the Pain Crones south of the outpost, the Beldam Crones near the King Toad Idol, and "
              "the Torment Crones in both places. Every kill counts; then go back to Jlorryen."),
    dict(title="Craven Scraven", giver="Stretch", giverLines=["Stretch, of Shoushi. The scraven north of the Western Prosper Outpost have crept up to our fences. Hunters who clear them have my thanks."], at=(9.6, 21.8), level=13, xp=1500, repeat="6 days",
         kills=[("Hamekh Scraven", 4), ("Rukh Scraven", 4), ("Suzerain Rukh Scraven", 5)],
         text="Stretch of Shoushi has had enough of the scraven north of the Western Prosper Outpost and round the Lasher Caves. The Hamekh and the Rukh hunt alone; the Suzerain "
              "are for a group."),
    # ---- Omishan: Zu, Hakata, Ankoro, Rakani ---------------------------------------------------------------------------------------
    dict(title="Kill the Keerik", giver="Akkilea", level=20, xp=20000, repeat="2 hours", kills=[("Burun Keerik", 1)],
         text="Akkilea of Zu names a strong Burun: the Burun Keerik, a hunter of level 30 found along the Tou-Tou ringway, above all at its northeast outpost. Kill one and the deed "
              "is done; it is hard at your first levels, so bring help or potions."),
    dict(title="Revoke the Rea-Bal", giver="Shi Jepauri", giverLines=["I am Shi Jepauri of Zu. The Rea-bal haunt the Tou-Tou Peninsula southwest of the town, and putting them to rest falls to hunters."], near="Akkilea", offset=(-0.1, -0.1), level=23, xp=15000, repeat="6 days", kills=[("Rea-bal", 10)],
         text="Shi Jepauri of Zu wants ten Rea-bal destroyed. They gather on the Tou-Tou Peninsula, southwest of the town."),
    dict(title="Rout the Serene Moarsmen", giver="Emil Stiles", level=33, xp=450000, repeat=1199, kills=[("Serene Moarsman", 10)],
         text="Emil Stiles of Hakata wants ten Serene Moarsmen routed. The best place is southeast of Hakata: by the lifestone on the eastern beach, three stand on separate hills "
              "and come back quickly."),
    dict(title="Release the Awaro-bal", giver="Xamita", level=31, xp=100000, repeat="6 days, 17 hours", kills=[("Awaro-bal", 10)],
         text="Xamita of Hakata asks you to release ten Awaro-bal from their torment. They are found all round Hakata."),
    dict(title="Crush the Burun Immortals", giver="Cedric", level=38, xp=760000, repeat="6 days", kills=[("Burun Immortal", 10)],
         text="Cedric of the Drudge camp at Hakata wants ten Burun Immortals crushed. Go by Ankoro to the Southeast Farali Outpost and look about The Choker, at 23.6N, 82.3E."),
    dict(family="Cull the Mucor", title="Cull the Mucor", giver="Shimatar", kills=[("Degenerate Mucor", 0), ("Devolved Mucor", 0)], rows=[
        {"key": "Cull the Degenerate Mucor", "title": "Cull the Degenerate Mucor", "type": "kill", "level": 32, "kinds": ["Degenerate Mucor"], "goal": 10, "xp": 140000,
         "repeatMinutes": 8640, "text": "Shimatar of Hakata wants ten Degenerate Mucor culled. Go by Ankoro to the Northeast Farali Outpost; each kill counts."},
        {"key": "Cull the Devolved Mucor", "title": "Cull the Devolved Mucor", "type": "kill", "level": 34, "kinds": ["Devolved Mucor"], "goal": 10, "xp": 250000,
         "repeatMinutes": 8640, "after": "Cull the Degenerate Mucor", "afterDone": True,
         "text": "With the Degenerate Mucor culled, Shimatar wants ten Devolved Mucor as well, from the same land by the Northeast Farali Outpost."}]),
    dict(title="Punish the Glissna Nefane", giver="Sanduto", giverLines=["Sanduto of Rakani. The Glissna Nefane drift through the Naderu Greenwood in numbers; I pay for each pack that is put down."], at=(28.9, 55.7), level=27, xp=44000, repeat="6 days, 12 hours", kills=[("Glissna Nefane", 10)],
         text="Sanduto of Rakani wants ten Glissna Nefane of the Naderu Greenwood punished. A good place is outside the Crumbling Sanctuary, where they mix with the niffis."),
    dict(title="Who's the Bravest Warrior 3F", giver="Shi Kahuawa", giverLines=["I am Shi Kahuawa of Rakani. I judge a hunter by the marsh armoredillos they bring down, and by how they stand afterwards."], at=(27.5, 55.4), level=28, xp=37500, repeat="6 days, 12 hours", kills=[("Marsh Armoredillo", 10)],
         text="Shi Kahuawa of Rakani wants to see how brave you are: kill ten Marsh Armoredillos. They are common through the Naderu Greenwood, above all between the northwest "
              "outpost and the Shrine of the Leaf."),
    dict(title="Ranger's Best Friend", aliases=["Ranger's Best Friend - Lasher Treats", "Ranger's Best Friend - Lasher's Collar", "Ranger's Best Friend - Missing"],
         giver="Bartholis", giverLines=["Bartholis of Ankoro. A ranger is only as good as the beasts at their side, and the mucor of the Farali Wastes try every one of us."], at=(28.6, 72.4), level=30, xp=200000, repeat="6 days", reward="Lasher Collar",
         kills=[("Degenerate Mucor", 0), ("Devolved Mucor", 0)], rows=[
        {"key": "Ranger's Best Friend", "title": "Ranger's Best Friend", "type": "story", "level": 30, "xp": 200000, "repeatMinutes": 8640,
         "text": "Bartholis of Ankoro wants the mucor of the Farali Wastes held back: first six Mucor Claws from Degenerate Mucor, then fifteen Devolved Mucor. Both are found south "
                 "and east of the Northeast Farali Outpost."},
        {"key": "Ranger's Best Friend: Mucor Claws", "title": "Ranger's Best Friend: Mucor Claws", "type": "collect", "level": 30, "kinds": ["Degenerate Mucor"], "goal": 6,
         "item": "Mucor Claw", "chance": 0.7, "xp": 1, "after": "Ranger's Best Friend", "text": "Take six Mucor Claws from Degenerate Mucor and bring them to Bartholis."},
        {"key": "Ranger's Best Friend: Devolved Mucor", "title": "Ranger's Best Friend: Devolved Mucor", "type": "kill", "level": 30, "kinds": ["Devolved Mucor"], "goal": 15, "xp": 1,
         "after": "Ranger's Best Friend: Mucor Claws", "afterDone": True, "text": "Defeat fifteen Devolved Mucor for Bartholis."}]),
    # ---- Linvak Massif: Drudgerton -------------------------------------------------------------------------------------------------
    dict(title="Appeasing the Dead", giver="Fraidy", giverLines=["I am Fraidy of Drudgerton. The flayers northeast of Linvak Tukal trouble the dead of this place, and I would see them quieted."], at=(-12.5, -21.1), level=40, xp=4000000, repeat="6 days", kills=[("Wind Flayer", 10), ("Drift Flayer", 10)],
         text="Fraidy of Drudgerton asks you to quiet the flayers that trouble the dead: ten Wind Flayers and ten Drift Flayers, found northeast of Linvak Tukal near the ringway portal."),
    dict(title="Banderling Trounce (1)", giver="Verily", giverLines=["Verily of Drudgerton. The banderlings northeast of Linvak Tukal have grown too many to ignore."], at=(-12.6, -21.0), level=40, xp=6000000, repeat="6 days", kills=[("Banderling Thrasher", 10), ("Banderling Crasher", 10)],
         text="Verily of Drudgerton wants the banderlings northeast of Linvak Tukal trounced: ten Thrashers and ten Crashers, west and south of the Altar of the Ancients."),
    # ---- Knorr ---------------------------------------------------------------------------------------------------------------------
    dict(title="Slay the Banderling Berserkers", giver="Gwynna Stronghand", level=48, xp=7287438, repeat="6 days, 18 hours", kills=[("Banderling Berserker", 10)],
         text="Gwynna Stronghand asks for ten Banderling Berserkers from the wilds of Knorr. They fight in groups; do not go alone."),
]
