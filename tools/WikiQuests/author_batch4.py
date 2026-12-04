"""Wiki quests, batch 4 (2 December 2026): Linvak Massif (Drudgerton and the Olvidan Family Farm) and Kanten's errands in Cavendo.
Facts (givers, places, levels, experience, how often) are the old guides'; the words are Kingsland's own.
The farm's quests are chains of errands among the family, the peddler, the clerk of Linvak Tukal and the places on the farm: the guides' use-an-item steps become the walk they stand for."""

FARM_XP = 6352899


def stone(name, at, line):
    return dict(name=name, at=at, look="Teaching Stone", text=line)


def chain(title, giver, level, legs, xp, repeat_minutes=8640, first_text=""):
    """Errands one after another: each leg is given by the one before (the first by the giver); only the last pays. legs: [(receiver, parcel, text)]."""
    rows = []
    for i, (receiver, parcel, text) in enumerate(legs):
        last = i == len(legs) - 1
        row = {"key": f"{title}-{i}", "title": title if i == 0 else f"{title}: {receiver}",
               "type": "visit", "level": level, "receiver": receiver, "parcel": parcel, "text": text, "xp": xp if last else 1, "repeatMinutes": repeat_minutes if last else 1}
        if i > 0:
            row["giver"] = legs[i - 1][0]
            row["after"] = f"{title}-{i - 1}"
            row["afterDone"] = True
        rows.append(row)
    return dict(title=title, giver=giver, level=level, repeat_minutes=repeat_minutes, text="", rows=rows)


QUESTS = [
    # ---- Drudgerton -------------------------------------------------------------------------------------------------------------------------------------------
    dict(title="To Drudgerton", giver="Jrent", level=40, repeat="6 days", move=[dict(name="Jellio", at=(-12.8, -21.1))], text="", rows=[
        {"key": "To Drudgerton", "title": "To Drudgerton", "type": "visit", "level": 40, "receiver": "Jellio", "parcel": "Jrent's Word for Jellio", "xp": 750000, "repeatMinutes": 8640,
         "text": "Jrent of Linvak Tukal asks you to go to Drudgerton and find Jellio (12.8S, 21.1W). Take the Thusik ringway; speak to Jellio to finish."}]),
    dict(title="Job Offer", giver="Thribble", at=(-12.8, -21.2), level=44, repeat="6 days",
         giverLines=["Thribble of Drudgerton. A job has gone begging, and the one it is meant for is far off in Ondekodo."],
         people=[dict(name="Drandy", at=(-19.5, -31.3), lines=["Drandy of Ondekodo. Thribble's offers come to me, and my answers go back to him."])],
         text="", rows=[
             {"key": "job-out", "title": "Job Offer", "type": "visit", "level": 44, "receiver": "Drandy", "parcel": "Thribble's Job Offer", "xp": 1,
              "text": "Thribble of Drudgerton (12.8S, 21.2W) gives you his Job Offer to take to Drandy in Ondekodo (19.5S, 31.3W), by way of Linvak Tukal."},
             {"key": "job-back", "title": "Job Offer: Drandy's Declination", "type": "visit", "level": 44, "giver": "Drandy", "receiver": "Thribble", "parcel": "Drandy's Declination", "after": "job-out",
              "afterDone": True, "xp": 1500000, "repeatMinutes": 8640, "text": "Drandy declines. Take Drandy's Declination back to Thribble."}]),
    dict(title="Warding off Evil", giver="Fraidy", level=40, xp=6000000, repeat="6 days",
         text="Fraidy of Drudgerton asks for the parts of revenants that trouble the dead: three Revenant Conscript Femurs and three Revenant Legionary Jawbones, from the revenants just east of "
              "Drudgerton. (The blue Thighbones are for another quest.)",
         rows=[
             {"key": "Warding off Evil", "title": "Warding off Evil", "type": "story", "level": 40, "xp": 6000000, "repeatMinutes": 8640,
              "text": "Collect Revenant parts for Fraidy of Drudgerton."},
             {"key": "ward-femurs", "title": "Warding off Evil: Revenant Conscript Femurs", "type": "collect", "level": 40, "kinds": ["Revenant Conscript"], "goal": 3,
              "item": "Revenant Conscript Femur", "chance": 0.3, "xp": 1, "after": "Warding off Evil", "text": "Take three Revenant Conscript Femurs from the Revenant Conscripts east of Drudgerton."},
             {"key": "ward-jawbones", "title": "Warding off Evil: Revenant Legionary Jawbones", "type": "collect", "level": 40, "kinds": ["Revenant Legionary"], "goal": 3,
              "item": "Revenant Legionary Jawbone", "chance": 0.3, "xp": 1, "after": "Warding off Evil", "text": "Take three Revenant Legionary Jawbones from the Revenant Legionaries east of Drudgerton."}]),
    dict(title="New Drudge Republic Gauntlet", giver="Drillmaster Kriech", at=(-12.5, -21.0), level=40, xp=6000000, repeat="6 days",
         giverLines=["Drillmaster Kriech of the New Drudge Republic. A recruit is only as good as the Gurog he has put down."],
         kills=[("Gurog Lackey", 12), ("Gurog Minion", 12), ("Gurog Grunt", 12)],
         text="Drillmaster Kriech of Drudgerton sets the New Drudge Republic's gauntlet: twelve Gurog of each of three ranks, in the Crystal Caves (7.4S, 30.7W) by way of Linvak Tukal. In the old "
              "guides they are Collaborators, Elders and Infiltrators; in Kingsland the Lackeys, Minions and Grunts of the Gurog stand in. A job for a good solo class or a small group."),
    dict(title="Releasing the Cloudburst", giver="Fraidy", level=42, xp=10000000, repeat="6 days", kills=[("Tempest Flayer", 1)],
         text="Fraidy of Drudgerton wants Cloudburst, a unique flayer of level 48 with twenty thousand health, killed in the Crystal Caves (7.4S, 30.7W). Cloudburst is guarded by Tempest Flayers; "
              "in Kingsland a Tempest Flayer of the caves stands in for it. A job for a group."),
    # ---- Cavendo: Kanten's errands --------------------------------------------------------------------------------------------------------------------
    dict(title="You've Got to Be Kidding", giver="Kanten", level=11, xp=3000, repeat="2 hours", standIn=True, kills=[("Savage Lasher", 1), ("Monouga", 1)],
         text="Kanten of Cavendo wants a Savage Lasher (there are some just outside the town) and a living Monouga, not an undead one, from the Prosper Marches near the Eastern Prosper Outpost, "
              "killed. (His thousand gold is not paid in Kingsland.)"),
    dict(title="Glyph Swap", giver="Kanten", level=11, xp=1000, repeat="2 hours",
         collect=dict(kinds=["Drudge Cabalist", "Cobalt Murk Drudge"], goal=1, item="Drudge Citadel Glyph", chance=0.2),
         text="Kanten of Cavendo wants a Drudge Citadel Glyph, found as loot on the corpses of Drudge Cabalists and Murk Drudges round the Drudge Citadel and the Prosper Marches. "
              "He swaps it for a glyph of the Prosper Marches."),
    dict(title="Attack Preparation", giver="Kanten", level=11, xp=1500, repeat="2 hours",
         collect=dict(kinds=["Undead Carrion Shreth"], goal=3, item="Antidote to the Curse of the Undead", chance=0.3),
         text="Kanten of Cavendo wants three doses of the Antidote to the Curse of the Undead, so that the citizens of Cavendo can fight back against the undead. In Kingsland the undead "
              "Carrion Shreth carry them."),
    # ---- the Olvidan Family Farm, west of Keidelur (18S, 18W) --------------------------------------------------------------------------------------------------
    chain("Pumping Iron", "Jomer Olvidan", 40, [
        ("Miller of Kehan", "Broken Pump Mechanism", "Jomer Olvidan of the Olvidan Family Farm gives you the Broken Pump Mechanism of the farm's well to take to the Miller of Kehan (42.5N, 11.2E)."),
        ("Jomer Olvidan", "Repaired Pump Mechanism", "The Miller has repaired it. Take the mechanism back to Jomer Olvidan to earn the family's trust.")], FARM_XP),
    dict(chain("Follow the Bouncing Ball", "Wimbul Olvidan", 40, [
        ("Matto Olvidan", "Wimbul's Question", "Wimbul Olvidan wants the toy ball that bounces round the farm. Ask Matto Olvidan nearby about it."),
        ("Traveling Peddler", "Matto's Gold for the Peddler", "Matto tells of the traveling peddler at the top of Linvak Tukal (10.3S, 31.3W), who sells a net for the ball. Take him Matto's gold."),
        ("Magic Toy Ball", "Peddler's Net", "The peddler gives you his net. Use it on the toy ball on the farm: double-click the ball."),
        ("Wimbul Olvidan", "Magic Toy Ball", "The ball is caught. Give the Magic Toy Ball back to Wimbul Olvidan.")], FARM_XP),
         people=[dict(name="Traveling Peddler", at=(-10.3, -31.3), lines=["A traveling peddler, at the top of Linvak Tukal. I sell nets, among other things."])],
         points=[stone("Magic Toy Ball", (-17.9, -18.0), "A toy ball that bounces about the Olvidan farm, out of anyone's reach.")]),
    dict(chain("Green Thumb", "Matto Olvidan", 40, [
        ("Adesar the Mushroom Collector", "Matto's Blighted Leaf", "Matto Olvidan tells of the black mucor blight on the crops. Take a blighted leaf to Adesar the Mushroom Collector in Ankoro (28.6N, 71.8E)."),
        ("Blighted Crop Plant", "Black Mucor Blight Cure", "Adesar makes a Black Mucor Blight Cure. Use it on one of the blighted plants on the farm: double-click the plant."),
        ("Matto Olvidan", "Cured Leaf", "The plant is cured. Take the cured leaf to Matto Olvidan.")], FARM_XP),
         points=[stone("Blighted Crop Plant", (-18.0, -17.9), "A crop plant on the Olvidan farm, black with mucor blight.")]),
    dict(title="Herd Rescue", giver="Ulafa Olvidan", level=40, xp=FARM_XP, repeat="6 days", kills=[("Banderling Raver", 1)],
         text="Ulafa Olvidan of the Olvidan Family Farm asks you to free the farm's dillo herd from the thieving Banderlings, who hold it in a dungeon at 18.8S, 17.2W. A Banderling Guard outside "
              "takes five thousand gold to let you by their small pack. Inside, a Banderling Herdkeeper of level 43 holds the exit key: in Kingsland a Banderling Raver stands in for it."),
    dict(chain("Land Claim", "Almahra Olvidan", 40, [
        ("Jormun Damuk", "Almahra's Question", "Almahra Olvidan needs an old land deed burnt to ash restored. Take her question to Jormun Damuk at the top of Linvak Tukal."),
        ("Burnt Bookshelf", "Jormun's Search Order", "Jormun sends you to the building near Linvak Tukal (8.8S, 28.4W) where the deed lay. Search the bookshelves there: double-click one."),
        ("Jormun Damuk", "Sodden Ashes", "You find the Sodden Ashes. Take them back to Jormun Damuk, who restores them to a Land Claim."),
        ("Almahra Olvidan", "Land Claim", "Take the Land Claim to Almahra Olvidan to prove the family's ownership.")], FARM_XP),
         people=[dict(name="Jormun Damuk", at=(-10.2, -31.1), lines=["Jormun Damuk, a clerk at the top of Linvak Tukal. Land and its claims are my trade."])],
         points=[stone("Burnt Bookshelf", (-8.8, -28.4), "A scorched bookshelf in a ruined building near Linvak Tukal. Atrocious beetles nest among the shelves.")]),
    dict(chain("White Wedding", "Silia Olvidan", 40, [
        ("Almahra Olvidan", "Silia's Plea", "Silia Olvidan has lost her wedding ring. Almahra Olvidan nearby has a dowsing rod for the search."),
        ("Buried Lugian Engagement Ring", "Dowsing Rod", "Almahra gives you the Dowsing Rod. Search the farm with it: the Lugian Engagement Ring lies buried near the stone you will find: double-click it."),
        ("Silia Olvidan", "Lugian Engagement Ring", "You have the ring. Return it to Silia Olvidan.")], FARM_XP),
         points=[stone("Buried Lugian Engagement Ring", (-18.2, -18.3), "A spot on the Olvidan farm where something glints in the earth.")]),
    dict(chain("Wild Hare", "Mayala Olvidan", 40, [
        ("Matto Olvidan", "Mayala's Question", "Mayala Olvidan has a pet rabbit among the farm's herd of brown ones. Ask Matto Olvidan nearby for carrots to catch it."),
        ("Lop-eared Brown Rabbit", "Carrots", "Matto gives you carrots. Find the rabbit with the lop ear and the mark on one eye, usually on the hill above the farmhouse: double-click it."),
        ("Mayala Olvidan", "Brown Rabbit", "You have caught the right rabbit. Bring it to Mayala Olvidan.")], FARM_XP),
         points=[stone("Lop-eared Brown Rabbit", (-17.8, -18.2), "A brown rabbit with a lop ear and a mark on one eye, on the hill above the Olvidan farmhouse.")]),
    chain("Dillo Rancher", "Odaba Olvidan", 40, [
        ("Eli Spinekeeper", "Odaba's Request", "Odaba Olvidan needs new dillo breeding stock for the farm: a Steppe Armoredillo Egg, the reward of the Dillo Rustlers quest of the Eli Spinekeeper in East Oriad."),
        ("Odaba Olvidan", "Steppe Armoredillo Egg", "The Eli Spinekeeper gives you the egg. Take it to Odaba Olvidan.")], FARM_XP),
]
