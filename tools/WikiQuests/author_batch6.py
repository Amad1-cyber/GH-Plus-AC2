"""Wiki quests, batch 6 (2 December 2026): Knorr (Greenstone's chest hunts, the Aerie, the Skyport, the journeys between the Expeditionary Force's posts), Wiggles' lucky charms in Shoushi,
and Verily's and Elder Jrick's errands in Drudgerton. Facts (givers, places, levels, experience, how often) are the old guides'; the words are Kingsland's own.
Creatures the 2002 data lacks are stood in for, and the quest says so; experience given as a percentage in the guides is taken at its capped figure."""

AERIE = (-38.7, 45.4)     # where Elite Legionary Otonku stands: the Aerie, in the Knorr Ramparts
GREENSTONE = (-49.5, 50.3)
STRATHELAR = (-51.4, 39.4)
XP_L60 = 95249732        # 2% of a level 60's step (the guides' figure for the Ramparts hunts)


QUESTS = [
    # ---- the Expeditionary Force's journeys --------------------------------------------------------------------------------------------------------------------
    dict(title="Journey to Greenstone", giver="Leftenant Dell", level=50, repeat="7 days", text="", rows=[
        {"key": "Journey to Greenstone", "title": "Journey to Greenstone", "type": "visit", "level": 50, "receiver": "Captain Trammel", "parcel": "Leftenant Dell's Knapsack", "xp": 2503673,
         "repeatMinutes": 10080, "text": "Leftenant Dell of Jethric's Outpost tells you to take a knapsack to Captain Trammel at Greenstone, in the Gardens: the last task of the Expeditionary Force in the Foundry."}],
         move=[dict(name="Captain Trammel", at=GREENSTONE)]),
    dict(title="Journey to the Aerie", giver="Captain Trammel", level=60, text="", rows=[
        {"key": "Journey to the Aerie", "title": "Journey to the Aerie", "type": "visit", "level": 60, "receiver": "Elite Legionary Otonku", "parcel": "Captain Trammel's Report", "xp": 47624866, "once": True,
         "text": "Captain Trammel of Greenstone sends you to Elite Legionary Otonku at the Aerie in the Ramparts (38.7S, 45.4E): the last task of the Expeditionary Force in the Gardens. "
                 "The run is dangerous near the minimum level."}]),
    dict(title="Journey to Fort Strathelar", giver="Elite Legionary Otonku", level=60, repeat="6 days", text="",
         people=[dict(name="Legionary Brigadier Maekarn", at=STRATHELAR, lines=["Legionary Brigadier Maekarn, of Fort Strathelar. Reports from the Aerie come to me."])], rows=[
        {"key": "Journey to Fort Strathelar", "title": "Journey to Fort Strathelar", "type": "visit", "level": 60, "receiver": "Legionary Brigadier Maekarn", "parcel": "Otonku's Report",
         "xp": 47624866, "repeatMinutes": 10080, "text": "Elite Legionary Otonku of the Aerie gives you his report to take to Legionary Brigadier Maekarn at Fort Strathelar: learn the way by one of the paths on the map."}]),
    # ---- Greenstone: five hunts of a named unique, each with its chest ------------------------------------------------------------------------------------------------
    dict(title="Kallikan of the Corn", giver="Urln Bestaad", level=52, xp=90000000, repeat="6 days", standIn=True, kills=[("Chip the Gnawer", 1)],
         text="Urln Bestaad of Greenstone wants Chip the Gnawer, a Kallikan of level 57 who holds a camp with three minions of level 53 on a ridge north of the sea (46.8S, 58.5E), destroyed. "
              "His reward is the key to Urln's chest."),
    dict(title="Lost Homestead", giver="Fiona Dyask", level=51, xp=80000000, repeat="6 days", standIn=True, kills=[("Bendit Stelzor", 1)],
         text="Fiona Dyask of Greenstone wants Bendit Stelzor, a Scraven of level 57 with three minions of level 53 in a small fort (41.0S, 50.8E), destroyed; you can often lure one or two of "
              "them away. Her reward is the key to Fiona's chest."),
    dict(title="Sulthis Scare", giver="Giranua", level=53, xp=100000000, repeat="6 days", standIn=True, kills=[("Slitharon Sulthis", 1)],
         text="Giranua of Greenstone wants the Slitharon Sulthis, a Spawn of level 56 with three minions of level 54 (54.4S, 57.1E), destroyed. Her reward is the key to Giranua's chest."),
    dict(title="Temple Chromast", giver="Elion Magnaron", level=54, xp=104000000, repeat="6 days", standIn=True, kills=[("Chromast Chromu", 1)],
         text="Elion Magnaron of Greenstone wants the Chromast Chromu, a Sclavus of level 59 with four minions of level 54 among the ruins (56.6S, 50.1E), destroyed. Approach from the south, "
              "unless you shoot from afar. His reward is the key to Elion's chest."),
    dict(title="The Revered One", giver="Shelara Volsaerion", level=55, xp=104000000, repeat="6 days", standIn=True, kills=[("Revered One", 1)],
         text="Shelara Volsaerion of Greenstone wants the Revered One, a Moarsman of level 60 with three minions of level 57 on top of a hill (62.3S, 48.1E), destroyed. The easier way up is "
              "from the west (62.5S, 47.8E). Her reward is the key to Shelara's chest."),
    dict(title="Release the Ryai Takeru", giver="Kyrin Sorelar", level=60, xp=146378824, repeat="20 hours", standIn=True, kills=[("Ryai Takeru", 15)],
         text="Kyrin Sorelar of Greenstone wants fifteen Ryai Takeru killed: Takeru of level 63 that spawn at random very far south of Greenstone. Best done as part of a group."),
    # ---- the Aerie, in the Ramparts: five hunts of a unique, with a chest key each --------------------------------------------------------------------------------------
    dict(title="A Fell Plot", giver="Shrill Angostara", level=60, xp=XP_L60, repeat="6 days", standIn=True, move=[dict(name="Shrill Angostara", at=(AERIE[0] + 0.1, AERIE[1] - 0.1))],
         kills=[("Benshii Felsister", 1)],
         text="Shrill Angostara of the Aerie wants the Benshii Felsister, a unique crone of the Ramparts (43.6S, 43.4E), killed. Her reward is a loot chest key."),
    dict(title="A Grievous Threat", giver="Valt Ondar", level=60, xp=XP_L60, repeat="6 days", standIn=True, move=[dict(name="Valt Ondar", at=(AERIE[0] - 0.1, AERIE[1] - 0.1))],
         kills=[("Spined Grievver", 1)],
         text="Valt Ondar of the Aerie wants the Spined Grievver, a unique grievver of the Ramparts (39.0S, 36.0E), killed. His reward is a loot chest key."),
    dict(title="Terminate the Swarm", giver="Daranua", level=60, xp=XP_L60, repeat="6 days", standIn=True, move=[dict(name="Daranua", at=(AERIE[0] - 0.2, AERIE[1] + 0.1))],
         kills=[("Swarm Gardener Nymphet", 1)],
         text="Daranua of the Aerie wants the Swarm Gardener Nymphet, a unique olthoi of the Ramparts (46.3S, 37.4E), killed. Her reward is a loot chest key."),
    dict(title="Smash the Sandstone Colossi", giver="Jasper Urleg", level=60, xp=XP_L60, repeat="6 days", standIn=True, move=[dict(name="Jasper Urleg", at=(AERIE[0] + 0.0, AERIE[1] + 0.2))],
         kills=[("Sandstone Colossus", 20)],
         text="Jasper Urleg of the Aerie wants twenty Sandstone Colossi killed: they spawn in the southern solo areas of the Ramparts, and at a camp round 50.2S, 36.2E."),
    # ---- the Wilds: the Skyport and Jethric's Outpost -------------------------------------------------------------------------------------------------------------------
    dict(title="Nevril's Revenge", giver="Nevril Stulteen", level=30, xp=750000, repeat="7 days", standIn=True, kills=[("Monouga Bruiser", 1)],
         text="Nevril Stulteen of the Caerlin Skyport was attacked by a Monouga Bruiser, and wants revenge: find it at 30.3S, 39.8E, with its two Monouga guards, and kill it. He gives you his "
              "key to the chest beside him."),
    dict(title="Destroy the Cunning Kallikan", giver="Gordon Merin", level=30, xp=250000, repeat="7 days", standIn=True, kills=[("Cunning Kallikan", 10)],
         text="Gordon Merin of the Caerlin Skyport wants ten Cunning Kallikan slain. A good spawn lives at the Zapball Fungus (32.5S, 37.9E)."),
    dict(title="Blood Feud", giver="Old Herrigar", level=45, xp=25000000, repeat="5 days, 23 hours", standIn=True, kills=[("Mu-miyah Bar Nobla", 1)],
         text="Old Herrigar, near Jethric's Outpost (31.5S, 54.9E), wants the Mu-miyah Bar Nobla, a fixed spawn at 29.8S, 55.6E that goes with a small group of Mu-miyah, killed. His reward is "
              "Herrigar's Key."),
    # ---- Shoushi: Wiggles' lucky charms ----------------------------------------------------------------------------------------------------------------------------------
    dict(title="Wiggles' Lucky Idol", giver="Wiggles", level=14, xp=1000, repeat="6 days", move=[dict(name="Wiggles", at=(10.0, 21.4))],
         collect=dict(kinds=["Relentless Lasher"], goal=1, item="Drudge Lucky Charm", chance=0.2),
         text="Wiggles of Shoushi wants a lucky charm from the Lasher Caves, northeast of the West Prosper Outpost (the Northwest Forest portal): in Kingsland a Relentless Lasher of the "
              "caves carries it. The hardest room has four of them together."),
    dict(title="Wiggle's Lucky Voodoo Doll", giver="Wiggles", level=16, xp=2000, repeat="6 days",
         collect=dict(kinds=["Drudge Mystic Mentor"], goal=1, item="Wiggle's Lucky Idol", chance=0.2),
         text="Wiggles of Shoushi wants a lucky idol from the Illuminated Drudge Cave, south of Shoushi, where you must fight two or three Drudges of level 16 to 19 at once: in Kingsland "
              "a Drudge Mystic Mentor carries it. Bring potions or a small fellowship."),
    dict(title="Wiggle's Lucky Juju", giver="Wiggles", level=18, xp=5000, repeat="6 days",
         collect=dict(kinds=["Cobalt Gloom Drudge"], goal=1, item="Wiggle's Lucky Voodoo Doll", chance=0.2),
         text="Wiggles of Shoushi wants a lucky voodoo doll from the Fiery Crypt, south of Shoushi, where rooms hold numerous Drudges: in Kingsland a Cobalt Gloom Drudge carries it. "
              "Bring potions or a small fellowship."),
    # ---- Drudgerton ----------------------------------------------------------------------------------------------------------------------------------------------------------------
    dict(title="Banderling Trounce (2)", giver="Verily", level=40, xp=8000000, repeat="6 days",
         collect=dict(kinds=["Banderling Bouncer"], goal=4, item="Banderling Bouncer Badge", chance=0.3),
         text="Verily of Drudgerton wants four Banderling Bouncer Badges, from the banderlings northeast of Linvak Tukal. (In the old guides this follows Banderling Trounce (1).)"),
    dict(title="Banderling Trounce (3)", giver="Verily", level=42, xp=10000000, repeat="6 days", kills=[("Banderling Slammer", 1)],
         text="Verily of Drudgerton wants Killjoy, a Banderling of level 47, found and defeated: a job for a group. In Kingsland a Banderling Slammer stands in for him. His reward in the "
              "2002 game was an Attuned Tessera."),
    dict(title="Drudgermancy", giver="Elder Jrick", at=(-12.7, -21.2), level=40, xp=4500000, repeat="6 days",
         giverLines=["Elder Jrick of Drudgerton. The Drudge arts want strange parts: the spike of a shark of the sand, the eyes of a shambler, the carapace of a fearsome beetle."],
         text="Elder Jrick of Drudgerton asks for the parts of three beasts, from the same ground northeast of Linvak Tukal as the banderlings: a Spikeshark Spike, two Eli Shambler Eyes and a "
              "Fearsome Beetle Carapace.",
         rows=[
             {"key": "Drudgermancy", "title": "Drudgermancy", "type": "story", "level": 40, "xp": 4500000, "repeatMinutes": 8640, "text": "Bring Elder Jrick of Drudgerton the parts of three beasts."},
             {"key": "drudger-spike", "title": "Drudgermancy: Spikeshark Spike", "type": "collect", "level": 40, "kinds": ["Spikeshark"], "goal": 1, "item": "Spikeshark Spike", "chance": 0.3,
              "xp": 1, "standIn": True, "after": "Drudgermancy", "text": "Take a Spikeshark Spike from a Spikeshark."},
             {"key": "drudger-eyes", "title": "Drudgermancy: Eli Shambler Eyes", "type": "collect", "level": 40, "kinds": ["Eli Shambler"], "goal": 2, "item": "Eli Shambler Eye", "chance": 0.3,
              "xp": 1, "after": "Drudgermancy", "text": "Take two Eli Shambler Eyes from the Eli Shamblers."},
             {"key": "drudger-carapace", "title": "Drudgermancy: Fearsome Beetle Carapace", "type": "collect", "level": 40, "kinds": ["Fearsome Beetle"], "goal": 1,
              "item": "Fearsome Beetle Carapace", "chance": 0.3, "xp": 1, "standIn": True, "after": "Drudgermancy", "text": "Take a Fearsome Beetle Carapace from a Fearsome Beetle."}]),
]
