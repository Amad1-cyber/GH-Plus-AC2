using System.Diagnostics;
using System.Text.Json;
using AC2RE.Definitions;
using GameplayReplay;
using MODAC2.Server;

if (args is ["--hakata-temple", var dats]) return HakataTempleChecks.Run(dats);
if (args is ["--cloud-save"]) return CloudSaveChecks.Run();
if (args.Length < 2) { Console.WriteLine("Usage: ContentReplay <server.exe> <game folder> [port] | --hakata-temple <game folder> | --cloud-save"); return 2; }
var port = args.Length > 2 ? int.Parse(args[2]) : 32940;
var scratch = Path.Combine(Path.GetTempPath(), "modac2-content-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(scratch);
var data = Path.Combine(scratch, "characters.json");
var questAudit = Environment.GetEnvironmentVariable("MODAC2_QUEST_AUDIT") ?? Path.Combine(scratch, "quest-audit.tsv");
var failures = 0;
void Check(bool ok, string text) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {text}"); if (!ok) failures++; }
LiveWorld.SetNow(new DateTime(2026, 11, 1, 12, 0, 0));
var world = WorldPopulation.Load(args[1]); var appearance = Appearance.Find(SpeciesType.Human, SexType.Male)!;
// The Hollow Crown's look (0.4.72): named on the head only, and left out for a game without its records (the selection screen's square).
{
    static bool Names(byte[] bytes, uint value) { for (var i = 0; i + 4 <= bytes.Length; i++) if (BitConverter.ToUInt32(bytes, i) == value) return true; return false; }
    SavedCharacter Crowned(uint slot) => new() { Species = SpeciesType.Human, Sex = SexType.Male,
        Items = [new SavedItem { Entity = MODAC2.WorldCraft.HollowCrownAsset.BaseEntity, Name = MODAC2.WorldCraft.HollowCrownAsset.Name, Mask = 0x201, Equipped = slot, Authored = true }] };
    var look = MODAC2.WorldCraft.HollowCrownAsset.AppearanceFor(0x1001);
    // Nothing on heads is drawn since 1.0.1 (your "disable helmets also", "Hide the crown too"); MODAC2_HELMETS=1 draws it again.
    Check(Names(Appearance.VisualDesc(Crowned(0x1)), look) == Appearance.HelmetsShown,
        Appearance.HelmetsShown ? "the Hollow Crown worn on the head shows its look (MODAC2_HELMETS=1)" : "the Hollow Crown worn on the head is not drawn (heads are bare since 1.0.1)");
    Check(!Names(Appearance.VisualDesc(Crowned(0x200)), look), "worn on a finger it shows none (it had shown the helmet's look there)");
    Check(!Names(Appearance.VisualDesc(Crowned(0x1), crown: false), look), "and for a game without its records the look is left out");
    Check(Appearance.IsCrownRecord(look) && Appearance.IsCrownRecord(0x0608C100) && !Appearance.IsCrownRecord(0x25020A57), "the crown's own records are known (and only they)");
}
// A starting weapon's own damage (0.4.69, SavedItem.DamageLow/High): 1 to 2 at every level; a bought one grows with its wielder.
{
    var starter = new SavedItem { Implement = 2, DamageLow = 1, DamageHigh = 2 };
    var bought = new SavedItem { Implement = 2 };
    var blows = Enumerable.Range(0, 2000).Select(_ => Weapons.Roll(starter, 400, 60)).ToList();
    Check(blows.All(b => b is 1 or 2) && blows.Contains(1u) && blows.Contains(2u) && Weapons.Range(starter, 400, 60) == (1u, 2u),
        "a starting weapon does 1 to 2 a blow even at level 60, both reached");
    Check(Weapons.Range(bought, 400, 60).High > 2 && !Weapons.Fixed(bought) && Weapons.Fixed(starter),
        $"a bought weapon still grows with its wielder ({Weapons.Range(bought, 400, 60)} at level 60)");
    // The kit uses installed retail records, not the Kingsland-authored Holy/Unholy shop variants.
    var kit = new[] { (SpeciesType.Human, "Bow", 0x470007EDu), (SpeciesType.Human, "Sword", 0x470007EEu),
        (SpeciesType.Human, "Staff", 0x47000F0Au), (SpeciesType.Lugian, "Sword", 0x47000809u), (SpeciesType.Tumerok, "Sword", 0x470007F5u) }
        .Select(x => (x.Item1, x.Item2, Expected: x.Item3, Actual: GameServer.KitWeapon(x.Item1, x.Item2))).ToList();
    Check(kit.All(x => x.Actual == x.Expected && world.ItemTemplates.TryGetValue(x.Actual, out var t) &&
        !t.Name.StartsWith("Holy ", StringComparison.Ordinal) && !t.Name.StartsWith("Unholy ", StringComparison.Ordinal) &&
        (t.UsableBy.Length == 0 || t.UsableBy.Contains(x.Item1.ToString()))),
        "each new starter weapon is its species' installed retail bow, sword or staff record: " +
        string.Join(", ", kit.Select(x => $"{x.Item1} {x.Item2}: {(world.ItemTemplates.TryGetValue(x.Actual, out var t) ? t.Name : "?")}")));
    var update = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[0]))!, "content", "updates.json")));
    var people = new List<string?>();
    foreach (var entry in update.RootElement.GetProperty("updates").EnumerateArray())
        if (entry.TryGetProperty("people", out var group)) people.AddRange(group.EnumerateArray().Select(p => p.GetProperty("name").GetString()));
    var vendors = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[0]))!, "content", "holy-arms.json")))
        .RootElement.GetProperty("vendors").EnumerateArray().Select(v => v.GetString()).ToList();
    Check(!people.Contains("Amekin", StringComparer.OrdinalIgnoreCase) && !vendors.Contains("Amekin", StringComparer.OrdinalIgnoreCase),
        "Amekin is absent from world placements and the armsmonger roster");
}
// The restored dungeons and the removed props (2 December 2026, content/dungeon-restore.json and content/removed-props.json): every kind named is a creature
// the world has, none is a dungeon the first update already holds; Cragstone's clutter is found.
{
    var content = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[0]))!, "content");
    var kinds = world.Actors.Values.Where(a => a.IsCreature && !a.Temporary).Select(a => a.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
    var restored = JsonDocument.Parse(File.ReadAllText(Path.Combine(content, "dungeon-restore.json"))).RootElement.GetProperty("dungeons").EnumerateArray().ToList();
    var plan = restored.Select(d => (Block: Convert.ToUInt32(d.GetProperty("landblock").GetString()![2..], 16), Name: d.GetProperty("name").GetString()!,
        Kinds: d.GetProperty("creatures").EnumerateArray().Select(c => c.GetProperty("kind").GetString()!).ToList())).ToList();
    var missing = plan.SelectMany(d => d.Kinds.Where(k => !kinds.Contains(k)).Select(k => $"{k} ({d.Name})")).ToList();
    Check(plan.Count >= 39 && missing.Count == 0, $"the {plan.Count} restored dungeons name only creatures the world has" + (missing.Count > 0 ? ": missing " + string.Join(", ", missing) : ""));
    // (Whether each has rooms with a floor is checked by the server's start-up and the replays' @dungeons: the surfaces of a loaded world are frozen here.)
    var already = JsonDocument.Parse(File.ReadAllText(Path.Combine(content, "updates.json"))).RootElement.GetProperty("updates").EnumerateArray()
        .SelectMany(u => u.GetProperty("dungeons").EnumerateArray().Select(d => Convert.ToUInt32(d.GetProperty("landblock").GetString()![2..], 16))).ToHashSet();
    Check(plan.Select(d => d.Block).Distinct().Count() == plan.Count && plan.All(d => !already.Contains(d.Block)), "no landblock is given twice, or already a dungeon of the content updates");
    var areas = RemovedProps.Load(Path.Combine(content, "removed-props.json"));
    var gone = RemovedProps.Apply(world, areas);
    Check(gone.Any(g => g.Kind == "Teaching Stone") && gone.Any(g => g.Kind.EndsWith("Mine")) && gone.Sum(g => g.Count) >= 40,
        $"Cragstone's clutter is taken out: {string.Join(", ", gone.Select(g => $"{g.Count} {g.Kind}"))}");
    // 3 December 2026 (your "remove all junk items from the Cragstone props"): the whole town's twelve landblocks, the Tyrant hearts, rings,
    // talisman and fork lying on its ground too; nothing of the kinds named is left there, and its people, portals and obelisks stay.
    var cragstone = areas.Single(a => a.Name == "Cragstone");
    var left = world.Actors.Values.Where(a => !OutdoorGrid.IsIndoor(a.At.Cell) && cragstone.Landblocks.Contains(a.At.Cell >> 16)).ToList();
    Check(cragstone.Landblocks.Count == 12 && gone.Any(g => g.Kind == "Living Tyrant Heart" && g.Count >= 8) && gone.Any(g => g.Kind == "Gold Ring") &&
          gone.Sum(g => g.Count) >= 77 && !left.Any(a => cragstone.Kinds.Contains(NpcPopulation.Plain(a.Name))) &&
          left.Any(a => NpcPopulation.Plain(a.Name) == "Warder of Cragstone") && left.Any(a => NpcPopulation.Plain(a.Name) == "Emerald Obelisk") &&
          left.Count(a => NpcPopulation.Plain(a.Name) == "Portal") >= 5,
        $"all of Cragstone's junk props are gone ({gone.Sum(g => g.Count)} in its {cragstone.Landblocks.Count} landblocks); its people, obelisks and portals stay " +
        $"({string.Join(", ", left.GroupBy(a => NpcPopulation.Plain(a.Name)).Select(g => g.Count() > 1 ? $"{g.Key} x{g.Count()}" : g.Key))})");
}
// Every recipe can be made (0.5.3, the checklist's "every advertised recipe must have obtainable inputs"): each named ingredient of each supported
// recipe comes from somewhere in this world: a placed creature's loot, a vendor, another recipe, treasure, the materials on sale, or a trophy
// left by its kind, its kin (Cloud Tyrant Blood: any Tyrant) or Kingsland's stand-in (Slithis Scale: Thornlings). Several kinds (Mimbu, Nefane,
// Thornlings, Grutts) live in the camps and restored dungeons the first content update brought on 28 November, so the sources are counted in
// the world as it stands on 3 December 2026 (this replay's own world is the one of 1 November, before that update).
{
    LiveWorld.SetNow(new DateTime(2026, 12, 3, 12, 0, 0));
    var current = WorldPopulation.Load(args[1]);
    LiveWorld.SetNow(new DateTime(2026, 11, 1, 12, 0, 0));
    var placed = current.Actors.Values.Where(a => a.IsCreature).ToList();
    var placedEntities = placed.Select(a => a.Entity).ToHashSet();
    var sources = current.LootBundles.Where(p => placedEntities.Contains(p.Key)).SelectMany(p => p.Value).SelectMany(b => b.Items).Select(i => i.Entity)
        .Concat(current.Actors.Values.SelectMany(a => a.StoreOffers).Select(o => o.Definition))
        .Concat(current.Crafting.Recipes.Values.SelectMany(r => r.Products).Select(p => p.Entity))
        .Concat(current.Crafting.Materials.Values.Select(m => m.Entity))
        .Concat(current.Treasure.Weapons.Concat(current.Treasure.Armour).Concat(current.Treasure.Shields).Concat(current.Treasure.Jewelry).Select(i => i.Entity)).ToHashSet();
    var counted = new Dictionary<string, int>();
    int Of(string kind) => counted.TryGetValue(kind, out var n) ? n : counted[kind] = placed.Count(c =>
        System.Text.RegularExpressions.Regex.IsMatch(c.Name, $@"\b{System.Text.RegularExpressions.Regex.Escape(kind)}\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
    bool Obtainable(uint entity) => sources.Contains(entity) || current.ItemTemplates.TryGetValue(entity, out var template) && template.Mask == 0 &&
        template.CraftTrait == 0 && Of(GameServer.TrophySourceKind(entity, template.Name, Of)) > 0;
    var unobtainable = current.Crafting.Recipes.Values.SelectMany(r => r.Ingredients.Where(i => i.Trait == 0 && i.EquipmentClass == 0 && !i.Items.Any(Obtainable))
        .Select(i => $"{r.Id} {r.Name}: {i.Description}")).ToList();
    Check(current.Crafting.Recipes.Count >= 450 && unobtainable.Count == 0,
        $"every named ingredient of the {current.Crafting.Recipes.Count} supported recipes can be had in this world" + (unobtainable.Count > 0 ? ": not " + string.Join("; ", unobtainable.Take(6)) : ""));
    // ... and every creation makes something usable: an item of the game's own data that is worn or wielded, a material, or another recipe's
    // ingredient; none makes nothing or a dead end (3 December 2026: all 367 make something worn or wielded).
    var inputs = current.Crafting.Recipes.Values.SelectMany(r => r.Ingredients).SelectMany(i => i.Items).ToHashSet();
    var materials = current.Crafting.Materials.Values.Select(m => m.Entity).ToHashSet();
    var creations = current.Crafting.Recipes.Values.Where(r => r.Operation.Kind == CraftKind.Create).ToList();
    var deadEnds = creations.Where(r => !r.Products.Any()).Select(r => $"{r.Id} {r.Name}: no product")
        .Concat(creations.SelectMany(r => r.Products.Where(p => !current.ItemTemplates.TryGetValue(p.Entity, out var made) ||
            made.Mask == 0 && made.CraftTrait == 0 && !inputs.Contains(p.Entity) && !materials.Contains(p.Entity)).Select(p => $"{r.Id} {r.Name}: 0x{p.Entity:X8}"))).ToList();
    Check(creations.Count >= 340 && deadEnds.Count == 0,
        $"each of the {creations.Count} creations makes something usable (worn or wielded {creations.SelectMany(r => r.Products).Count(p => current.ItemTemplates.TryGetValue(p.Entity, out var made) && made.Mask != 0)}, " +
        $"materials or another recipe's ingredients the rest)" + (deadEnds.Count > 0 ? ": not " + string.Join("; ", deadEnds.Take(6)) : ""));
    var slithis = current.ItemTemplates.GetValueOrDefault(0x470011F8u); var cloud = current.ItemTemplates.GetValueOrDefault(0x47000F45u);
    Check(slithis is not null && cloud is not null && GameServer.TrophySourceKind(slithis.Entity, slithis.Name, Of) == "Thornling" && GameServer.TrophySourceKind(cloud.Entity, cloud.Name, Of) == "Tyrant",
        "the two trophies of kinds this world lacks have a source: Slithis Scale from Thornlings (Kingsland's stand-in), Cloud Tyrant Blood from any Tyrant (their kin)");
}
// The Cauldron of Tanacha (2 December 2026, your "restore quest Cauldron of Tanacha, add all 2002 FK content to the area of 29.9n 20.2e"): the game's own cauldron
// stands at 29.9N, 20.2E, the Broth's five ingredients are the game's own items, and every kind its valley's camps name is a creature the world has.
{
    var cauldron = world.Actors.Values.FirstOrDefault(a => a.IsNpc && NpcPopulation.Plain(a.Name) == "Cauldron of Tanacha");
    var (north, east) = cauldron is null ? (0f, 0f) : GameServer.MapCoordinates(cauldron.At);
    Check(cauldron is { Entity: 0x47000892 } && Math.Abs(north - 29.9f) < 0.1f && Math.Abs(east - 20.2f) < 0.1f,
        $"the Cauldron of Tanacha stands as the game's own object at 29.9N, 20.2E ({(cauldron is null ? "not placed" : GameServer.FormatMapCoordinates(north, east))})");
    string[] ingredients = ["Shear Beetle Flesh", "Carrion Shreth Blood", "Reedshark Elder Tendon", "Fierce Sandy Armoredillo Scale", "Hamekh Scraven Oil"];
    uint[] ingredientEntities = [0x47000F79, 0x47000F53, 0x47000F58, 0x4700109E, 0x47000F55];
    Check(ingredientEntities.Zip(ingredients).All(i => world.ItemTemplates.TryGetValue(i.First, out var t) && t.Name == i.Second),
        "the Broth's five ingredients are the game's own items (" + string.Join(", ", ingredients) + ")");
    var content = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[0]))!, "content");
    var camps = JsonDocument.Parse(File.ReadAllText(Path.Combine(content, "updates.json"))).RootElement.GetProperty("updates").EnumerateArray()
        .SelectMany(u => u.GetProperty("creatures").EnumerateArray()).Where(c => c.GetProperty("near").GetString() == "the Cauldron of Tanacha").ToList();
    var have = world.Actors.Values.Where(a => a.IsCreature && !a.Temporary).Select(a => a.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
    var lacking = camps.Select(c => c.TryGetProperty("as", out var body) ? body.GetString()! : c.GetProperty("kind").GetString()!).Where(k => !have.Contains(k)).ToList();
    Check(camps.Count >= 10 && lacking.Count == 0 && camps.Any(c => c.GetProperty("kind").GetString() == "Eshek, the Barbed One"),
        $"the valley's {camps.Count} camps name only creatures the world has, Eshek, the Barbed One among them" + (lacking.Count > 0 ? ": lacking " + string.Join(", ", lacking) : ""));
    var broth = JsonDocument.Parse(File.ReadAllText(Path.Combine(content, "retail-restored.json"))).RootElement.GetProperty("families").EnumerateArray()
        .First(f => f.GetProperty("family").GetString() == "The Broth of Tanacha");
    Check(broth.GetProperty("giver").GetString() == "Cauldron of Tanacha" && broth.GetProperty("quests").EnumerateArray().Count(q => q.TryGetProperty("itemEntity", out _)) == 5,
        "the Broth of Tanacha is given by the Cauldron, its five parts collecting the game's own items");
}
// The Obelisk Ancestor Heads (2 December 2026, your "the first obelisk doesnt appear in Arwic"): the game's own map marks "Obelisk Ancestor Head (Quest, Level 2+)" at 46.0N 7.9W (Arwic), 45.7N 14.7W (Esper)
// and 44.1N 11.5E (Lost Wish); the monument of each, whose text says "Use this to receive a quest", stands there and, with the Explorer, gives its region's Obelisk Search.
{
    (uint Entity, float North, float East, string Family)[] heads = [(0x47000871, 46.0f, -7.9f, "Obelisk Search (Arwic)"), (0x4700086A, 45.7f, -14.7f, "Obelisk Search (Esper)"), (0x47000882, 44.1f, 11.5f, "Obelisk Search (Lost Wish)")];
    var misplaced = heads.Where(h => !world.Actors.Values.Where(a => a.IsNpc && WorldPopulation.NpcIdentity(a) == h.Entity).Select(a => GameServer.MapCoordinates(a.At))
        .Any(m => MathF.Abs(m.Item1 - h.North) < 0.15f && MathF.Abs(m.Item2 - h.East) < 0.15f)).Select(h => $"0x{h.Entity:X8} not at {h.North}N {h.East}E").ToList();
    Check(misplaced.Count == 0, "the game's three Obelisk Ancestor Heads stand where its own map marks them" + (misplaced.Count > 0 ? ": " + string.Join("; ", misplaced) : ""));
    var restored = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[0]))!, "content", "retail-restored.json"))).RootElement.GetProperty("families").EnumerateArray().ToList();
    var second = heads.Where(h => restored.FirstOrDefault(f => f.GetProperty("family").GetString() == h.Family) is { } family &&
        family.TryGetProperty("alsoGiver", out var also) && also.GetString() == $"0x{h.Entity:X8}").Count();
    Check(second == 3, $"each Obelisk Search names its Ancestor as a second giver, with the Explorer ({second} of 3 do; GameplayReplay wiki plays the offer)");
}
// The wiki's quests (2 December 2026, content/wiki-quests.json and wiki-places.json, made by tools/WikiQuests): every person and objective point they add stands where the file says,
// each person added has an identity and words of their own, every giver and receiver a quest names is in the world, and every creature a hunt names (without a stand-in) is too.
{
    var content = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[0]))!, "content");
    var places = JsonDocument.Parse(File.ReadAllText(Path.Combine(content, "wiki-places.json"))).RootElement.GetProperty("places").EnumerateArray().ToList();
    var families = JsonDocument.Parse(File.ReadAllText(Path.Combine(content, "wiki-quests.json"))).RootElement.GetProperty("families").EnumerateArray().ToList();
    var people = world.Actors.Values.Where(a => a.IsNpc).ToList();
    var misplaced = new List<string>();
    foreach (var row in places)
    {
        var name = row.GetProperty("name").GetString()!;
        var there = people.Where(a => NpcPopulation.Plain(a.Name).Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (there.Count == 0) { misplaced.Add($"{name} (not placed)"); continue; }
        if (!row.TryGetProperty("north", out var wantNorth)) continue;
        var wanted = (north: wantNorth.GetSingle(), east: row.GetProperty("east").GetSingle());
        var nearest = there.Select(a => GameServer.MapCoordinates(a.At)).MinBy(c => MathF.Abs(c.Item1 - wanted.north) + MathF.Abs(c.Item2 - wanted.east));
        if (MathF.Abs(nearest.Item1 - wanted.north) > 0.15f || MathF.Abs(nearest.Item2 - wanted.east) > 0.15f)
            misplaced.Add($"{name} ({GameServer.FormatMapCoordinates(nearest.Item1, nearest.Item2)}, not {wanted.north}N {wanted.east}E)");
    }
    Check(places.Count > 0 && misplaced.Count == 0, $"the {places.Count} people and objective points of the wiki's quests stand where wiki-places.json puts them" + (misplaced.Count > 0 ? ": " + string.Join("; ", misplaced.Take(40)) : ""));
    var added = places.Where(r => r.TryGetProperty("copyOf", out _)).ToList();
    var identities = added.Select(r => r.GetProperty("identity").GetString()!).ToList();
    var addedNames = added.Select(r => r.GetProperty("name").GetString()!).ToHashSet(StringComparer.OrdinalIgnoreCase);
    var taken = people.Where(a => !addedNames.Contains(NpcPopulation.Plain(a.Name))).Select(a => $"0x{WorldPopulation.NpcIdentity(a):X8}").ToHashSet(StringComparer.OrdinalIgnoreCase);
    Check(identities.Distinct(StringComparer.OrdinalIgnoreCase).Count() == identities.Count && identities.All(i => !taken.Contains(i)),
        $"each of the {added.Count} people the wiki adds has an identity of their own, shared with no one the game has");
    Check(added.All(r => r.TryGetProperty("topics", out var own) && own.GetArrayLength() <= 1) &&
          added.All(r => people.Where(a => NpcPopulation.Plain(a.Name).Equals(r.GetProperty("name").GetString(), StringComparison.OrdinalIgnoreCase))
              .All(a => a.Topics.SequenceEqual(r.GetProperty("topics").EnumerateArray().Select(t => t.GetString()!)))),
        "and they speak their own words, not the look-alike's");
    var named = people.Select(a => NpcPopulation.Plain(a.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
    var creaturesHave = world.Actors.Values.Where(a => a.IsCreature && !a.Temporary).Select(a => a.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
    var missing = new List<string>();
    foreach (var family in families)
    {
        var familyGiver = family.GetProperty("giver").GetString()!;
        foreach (var quest in family.GetProperty("quests").EnumerateArray())
        {
            if (!named.Contains(quest.TryGetProperty("giver", out var g) ? g.GetString()! : familyGiver)) missing.Add($"{quest.GetProperty("title").GetString()}: giver");
            if (quest.TryGetProperty("receiver", out var r) && !named.Contains(r.GetString()!)) missing.Add($"{quest.GetProperty("title").GetString()}: receiver {r.GetString()}");
            var stands = quest.TryGetProperty("standIn", out var s) && s.GetBoolean();
            if (!stands && quest.TryGetProperty("kinds", out var kinds))
                foreach (var kind in kinds.EnumerateArray()) if (!creaturesHave.Contains(kind.GetString()!)) missing.Add($"{quest.GetProperty("title").GetString()}: {kind.GetString()}");
        }
    }
    Check(families.Count > 0 && missing.Count == 0, $"every giver, receiver and creature of the wiki's {families.Count} quests is in the world" + (missing.Count > 0 ? ": " + string.Join("; ", missing.Take(6)) : ""));
}
var plans = JsonSerializer.Deserialize<CourierPlan[]>(File.ReadAllText(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[0]))!, "content", "couriers.json")),
    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
var bow = world.ItemTemplates.Values.First(i => i.Name == "Sapling Bow"); var iron = world.Crafting.Materials.Values.First(i => i.Name == "Iron");
var hero = new SavedCharacter { Id = new InstanceId(InstanceId.IdType.Player, 1).id, Account = ReplayClient.Account, Name = "Courier",
    Species = SpeciesType.Human, Sex = SexType.Male, Class = ClassType.Warrior, Level = 50, Experience = PlayerProgression.ForNumber(50).Experience,
    Health = 10000, MaxHealth = 10000, Vigor = 10000, MaxVigor = 10000, Position = appearance.Start, StarterGearGranted = true, NextItemSequence = 1000 };
hero.Items.Add(new SavedItem { Id = 0x8180000000000101, Entity = bow.Entity, Visual = bow.Visual, Name = bow.Name, Mask = bow.Mask,
    Hand = bow.Hand, Implement = bow.Implement, CombatMode = bow.CombatMode, Equipped = 0x40 });
for (var i = 0; i < Backpack.Capacity; i++) hero.Items.Add(new SavedItem { Id = 0x8180000000001000UL + (uint)i, Entity = iron.Entity, Visual = iron.Visual, Name = iron.Name, Mask = 0 });
var friend = new SavedCharacter { Id = new InstanceId(InstanceId.IdType.Player, 2).id, Account = ReplayClient.Account, Name = "Helper",
    Species = SpeciesType.Human, Sex = SexType.Male, Class = ClassType.Warrior, Position = appearance.Start, StarterGearGranted = true };
File.WriteAllText(data, JsonSerializer.Serialize(new[] { hero, friend }));
SavedCharacter Saved() => JsonSerializer.Deserialize<SavedCharacter[]>(File.ReadAllText(data))!.Single(c => c.Name == hero.Name);
WorldActor Npc(string name) => world.Actors.Values.Where(a => a.IsNpc && NpcPopulation.Plain(a.Name).Equals(name, StringComparison.OrdinalIgnoreCase)).MinBy(a => a.Id)!;
Process? server = null; Task<string>? output = null, error = null; var run = 0;
void Start()
{
    server = new Process { StartInfo = new ProcessStartInfo(Path.GetFullPath(args[0])) { UseShellExecute = false, CreateNoWindow = true,
        RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true } };
    // The courier checks measure base quest XP and the token's bonus independently of the optional Wisdom rule.
    server.StartInfo.Environment["MODAC2_ATTRIBUTES"] = "0";
    server.StartInfo.Environment["MODAC2_QUEST_AUDIT"] = questAudit;
    foreach (var arg in new[] { "--bind", "127.0.0.1", "--port", port.ToString(), "--dats", args[1], "--data", data, "--dev", "--movecheck", "log", "--live-now", "2026-11-01 12:00" }) server.StartInfo.ArgumentList.Add(arg);
    server.Start(); output = server.StandardOutput.ReadToEndAsync(); error = server.StandardError.ReadToEndAsync();
    var until = DateTime.UtcNow.AddSeconds(30);
    while (!server.HasExited && !System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(e => e.Port == port + 1) && DateTime.UtcNow < until) Thread.Sleep(100);
}
void Stop()
{
    if (server is null) return;
    if (!server.HasExited) { server.StandardInput.WriteLine("stop"); server.StandardInput.Flush(); if (!server.WaitForExit(5000)) server.Kill(); }
    server.WaitForExit(); var text = output!.GetAwaiter().GetResult(); var err = error!.GetAwaiter().GetResult();
    File.WriteAllText(Path.Combine(scratch, $"server-{++run}.log"), text + err);
    Check(server.ExitCode == 0 && !text.Contains("WARNING") && !text.Contains("Error while serving") && err.Length == 0, "the content world stops without warnings or errors");
    server.Dispose(); server = null;
}
ReplayClient Login(SavedCharacter who)
{
    var c = new ReplayClient(port); if (c.Connect() is not null || !c.EnterWorld(new InstanceId(who.Id))) throw new IOException("Content character could not enter.");
    c.SceneRenderingComplete(); c.Collect(5.2); return c;
}
void Say(ReplayClient c, string text) { c.Drain(); c.Script(Wire.SayRequest, Wire.Text(text)); }
bool Said(ReplayClient c, string text) => Wire.Chats(c.Inbox).Any(t => t.Contains(text, StringComparison.OrdinalIgnoreCase));
void Approach(ReplayClient c, WorldActor npc) { c.SendPosition(npc.At.Cell, npc.At.X + 1, npc.At.Y, npc.At.Z); c.Collect(1.3); c.Drain(); }
void Use(ReplayClient c, WorldActor npc) { c.Drain(); c.Script(Wire.UseRequest, Wire.UseObject(npc.Id, hero.Id)); c.Collect(.4); }
void Exit(ReplayClient c) { c.LeaveWorld(); c.Collect(.3); c.Logoff(); }
try
{
    Check(plans.Length == 4 && plans.Zip(plans.Skip(1)).All(p => p.Second.After == p.First.Id), "the authored courier content defines four linked stages");
    Start();
    using (var c = Login(hero)) using (var helper = Login(friend))
    {
        var catalogPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[0]))!, "editor-runtime", "catalog.json");
        using var catalog = JsonDocument.Parse(File.ReadAllBytes(catalogPath));
        var shinokoObjectives = catalog.RootElement.EnumerateArray()
            .Where(a => a.GetProperty("Name").GetString() is "Shrine of Ezheret" or "Lumari Saddle Cache").ToArray();
        Check(shinokoObjectives.Length == 2 && shinokoObjectives.Select(a => a.GetProperty("Name").GetString()).Distinct().Count() == 2 &&
            shinokoObjectives.Select(a => a.GetProperty("X").GetSingle()).Distinct().Count() == 2,
            "the live world keeps both Shinoko objectives, with the Shrine of Ezheret separate from the saddle cache");
        var seal = File.ReadLines(questAudit).Select(line => line.Split('\t')).Single(row => row[1] == "Rytheran's Bane: the seal");
        var columns = GameServer.QuestAuditHeader.Split('\t');
        Check(seal[Array.IndexOf(columns, "receiver")] == "Shadow Kingdom Stone" &&
              int.TryParse(seal[Array.IndexOf(columns, "receiverPlaced")], out var placed) && placed > 0 &&
              seal[Array.IndexOf(columns, "problems")] == "",
            "Rytheran's seal points to the placed Shadow Kingdom Stone after the shrine move");
        var giver = Npc(plans[0].Giver); Approach(c, giver); Approach(helper, giver);
        for (var i = 0; i < 10 && !Said(c, "Make room in your backpack"); i++) Use(c, giver);
        Check(Said(c, "Make room in your backpack") && !Saved().ActiveHunts.ContainsKey(plans[0].Id) && !Saved().Items.Any(i => i.Quest == plans[0].Id),
            "a full pack prevents accepting the delivery without creating a quest or parcel");
        Say(c, "@give Helper 1"); c.Collect(.3); helper.Collect(.3); Say(helper, "@take");
        Check(helper.WaitFor(() => Said(helper, "You take Iron"), 3), "a normal material transfer frees one backpack slot");
        Use(c, giver);
        Check(Saved().ActiveHunts.ContainsKey(plans[0].Id) && Saved().Items.Count(i => i.Quest == plans[0].Id) == 1, "accepting the first courier stage grants exactly one bound parcel");
        var parcel = Saved().Items.Single(i => i.Quest == plans[0].Id);
        var bag = Saved().Items.Where(i => i.Equipped == 0).ToList();
        Say(c, "@give Helper " + (bag.FindIndex(i => i.Id == parcel.Id) + 1));
        Check(c.WaitFor(() => Said(c, "bound to their owner"), 3) && Saved().Items.Any(i => i.Id == parcel.Id), "the courier cannot trade the parcel to another character");
        var drop = Wire.TakeCorpseItem(hero.Id, hero.Id, parcel.Id, (uint)bag.FindIndex(i => i.Id == parcel.Id), 0);
        foreach (var word in new[] { 2, 7, 26 }) BitConverter.GetBytes((ulong)(giver.At.Cell & 0xFFFF0000)).CopyTo(drop, 28 + word * 4);
        c.Drain(); c.Script(0x820E0036, drop);
        Check(c.WaitFor(() => Said(c, "Quest items cannot be dropped"), 3) && Saved().GroundItems.Count == 0, "the native drop request refuses the parcel without creating a ground copy");
        Say(c, "@quests abandon " + plans[0].Title);
        Check(c.WaitFor(() => Said(c, "You give up"), 3) && !Saved().Items.Any(i => i.Quest == plans[0].Id) && !Saved().ActiveHunts.ContainsKey(plans[0].Id),
            "abandoning a delivery removes its parcel and active quest together");
        Use(c, giver); Check(Saved().Items.Count(i => i.Quest == plans[0].Id) == 1, "an abandoned delivery can be accepted again with one fresh parcel");
        Exit(c); Exit(helper);
    }
    Stop(); Start();
    ulong completedExperience;
    ulong courierTokenId;
    using (var c = Login(hero))
    {
        Check(Saved().Items.Single(i => i.Quest == plans[0].Id).Name == plans[0].Parcel && Saved().ActiveHunts.ContainsKey(plans[0].Id),
            "the carried parcel and current stage survive a server restart");
        var before = Saved().Experience;
        foreach (var plan in plans)
        {
            var giver = Npc(plan.Giver); Approach(c, giver);
            for (var i = 0; i < 10 && !Saved().ActiveHunts.ContainsKey(plan.Id); i++) Use(c, giver);
            Check(Saved().ActiveHunts.ContainsKey(plan.Id) && Saved().Items.Count(i => i.Quest == plan.Id) == 1, $"{plan.Title}: sender grants its parcel after the previous stage is complete");
            Say(c, "@journal"); Check(c.WaitFor(() => Said(c, plan.Receiver), 3), "the journal names the delivery recipient");
            var receiver = Npc(plan.Receiver);
            c.Drain(); c.Script(Wire.UseRequest, Wire.UseObject(receiver.Id, hero.Id)); c.Collect(.4);
            if (WorldPopulation.Distance(giver.At, receiver.At) > 8)
                Check(!Saved().HuntCompletions.ContainsKey(plan.Id), "a remote recipient cannot accept the parcel");
            Approach(c, receiver); Use(c, receiver);
            // The hand-in saves more than once (parcel, reward, experience), each flushed to disk; under load that outlasts the
            // use's 0.4 s, so the check waits for the saved state (up to 3 s) instead of reading it once (0.4.44 suite: a false failure).
            Check(c.WaitFor(() => Saved() is var s && s.HuntCompletions.ContainsKey(plan.Id) && !s.ActiveHunts.ContainsKey(plan.Id) && !s.Items.Any(i => i.Quest == plan.Id), 3),
                $"{plan.Title}: the named recipient consumes the parcel and completes the stage");
        }
        Check(Saved().Experience - before == (ulong)plans.Sum(p => p.Experience) && Saved().Items.Count(i => i.Name == "Courier's Token") == 1 &&
            Saved().Items.Single(i => i.Name == "Courier's Token").ExperienceBonus == 2 && Saved().Items.Count(i => i.Equipped == 0) == Backpack.Capacity,
            "the complete route awards exactly 375 XP and one 2% token, reusing the parcel slot in a full pack");
        var paid = Saved().Experience; Use(c, Npc(plans[^1].Receiver));
        Check(Saved().Experience == paid && Saved().Items.Count(i => i.Name == "Courier's Token") == 1, "repeating the final hand-in cannot duplicate XP or the reward");
        Say(c, "@couriers"); Check(c.WaitFor(() => Wire.Chats(c.Inbox).Count(t => t.Contains("(complete)")) == 4, 3), "the route overview marks all four stages complete");
        var token = Saved().Items.Single(i => i.Name == "Courier's Token");
        courierTokenId = token.Id;
        c.Drain(); c.Script(Wire.UseRequest, Wire.UseObject(token.Id, hero.Id));
        Check(c.WaitFor(() => Said(c, "Equipped Courier's Token"), 3) && Saved().Items.Single(i => i.Id == token.Id).Equipped == 0x400,
            "the courier reward can actually be worn in the neck slot");
        var xp = Saved().Experience; Say(c, "@xp 100");
        // The chat tells what was given, the token's 2% included (0.4.67, your "... floating experience gain": it said 100).
        Check(c.WaitFor(() => Said(c, "given 102 experience"), 3) && Saved().Experience - xp == 102, "the worn Courier's Token applies its advertised 2% experience bonus, and the chat says so");
        c.LeaveWorld(); c.Collect(.5); Check(c.EnterWorld(new InstanceId(hero.Id)), "the courier returns after relogging"); c.SceneRenderingComplete(); c.Collect(1.3);
        Check(Saved().Items.Single(i => i.Name == "Courier's Token").Equipped == 0x400 && Saved().Items.Single(i => i.Name == "Courier's Token").ExperienceBonus == 2,
            "the reward's authored name, equipment slot and bonus survive relogging");

        Say(c, "@start"); c.WaitFor(() => Said(c, "return"), 3); c.Collect(1.2);
        Say(c, "@incursions"); Check(c.WaitFor(() => Said(c, "The Northern Watch") && Said(c, "Raiders at the Halls") && Said(c, "Thorns at the Refuge"), 3), "three authored regional incursions are available");
        Say(c, "@incursion The Northern Watch"); Check(c.WaitFor(() => Said(c, "wave 1/3"), 3), "the Northern Watch begins with its first wave");
        var known = new HashSet<ulong>();
        for (var wave = 1; wave <= 3; wave++)
        {
            var expected = wave == 1 ? 3 : wave == 2 ? 4 : 1;
            ulong[] Fresh() => Wire.CreatedIds(c.Transcript, 0x8140).Where(id => (id & 0xFFFFFF0000000000UL) == 0x8140EE0000000000UL && !known.Contains(id)).Distinct().ToArray();
            Check(c.WaitFor(() => Fresh().Length == expected, 28), $"incursion wave {wave} creates exactly {expected} new enemies");
            var actors = Fresh(); foreach (var id in actors) known.Add(id);
            foreach (var id in actors)
            {
                var create = c.Transcript.Last(m => m.Length >= 48 && BitConverter.ToUInt32(m) == Wire.CreateObject && BitConverter.ToUInt64(m, 4) == id);
                var position = Wire.PositionsOf(c.Transcript, id).LastOrDefault();
                // Where its description puts it (a creature's carries the target light since 0.4.67: Wire.Description finds the place).
                if (position.Cell == 0 && Wire.Description(create) is { } described) position = (described.Cell, described.X, described.Y, described.Z);
                c.SendPosition(position.Cell, position.X + 1, position.Y, position.Z); c.Collect(.4); c.Drain(); c.Script(Wire.EnterCombatRequest, Wire.Identity(id));
                Check(c.WaitFor(() => Wire.ObjectStatValues(c.Inbox, id, 0x102).Contains(0u), 10), $"wave {wave}: a real attack defeats its encounter creature");
                c.Script(Wire.LeaveCombatRequest, []); c.Collect(.2);
            }
        }
        Check(c.WaitFor(() => Said(c, "has been repelled"), 3), "defeating the leader completes the incursion once");
        var leaderId = known.Max(); c.ApproachLastReport(leaderId); c.Drain(); c.Script(Wire.UseRequest, Wire.UseObject(leaderId, hero.Id));
        Check(c.WaitFor(() => Wire.Calls(c.Inbox).Any(call => call.Function == Wire.OpenedLootCall), 3), "the defeated leader retains its normal native loot window");
        foreach (var regional in new[] { (SpeciesType.Lugian, "Raiders at the Halls"), (SpeciesType.Tumerok, "Thorns at the Refuge") })
        {
            var start = Appearance.Find(regional.Item1, SexType.Male)!.Start;
            c.SendPosition(start.Cell, start.X, start.Y, start.Z); c.Collect(1.3);
            Say(c, "@incursion " + regional.Item2); Check(c.WaitFor(() => Said(c, regional.Item2 + " begins"), 3), regional.Item2 + " starts in its own region");
            ulong[] FreshRegional() => Wire.CreatedIds(c.Transcript, 0x8140).Where(id => (id & 0xFFFFFF0000000000UL) == 0x8140EE0000000000UL && !known.Contains(id)).Distinct().ToArray();
            Check(c.WaitFor(() => FreshRegional().Length == 3, 4), "the regional wave creates three compatible creatures");
            var regionalIds = FreshRegional(); foreach (var id in regionalIds) known.Add(id);
            Say(c, "@event end"); Check(c.WaitFor(() => Said(c, "withdraws") && regionalIds.All(id => Wire.DestroyedIds(c.Inbox).Contains(id)), 3),
                "ending an unfinished incursion removes every living encounter object");
            Say(c, "@incursions"); Check(c.WaitFor(() => Said(c, "No incursion is under way"), 3), "the ended event leaves no active wave or leader");
        }
        ScriptLibrary.Audit(c.Transcript, args[1], Check);
        completedExperience = Saved().Experience;
        Exit(c);
    }
    Stop(); Start();
    using (var c = Login(hero))
    {
        var receiver = Npc(plans[^1].Receiver);
        Approach(c, receiver);
        Use(c, receiver);
        var saved = Saved();
        Check(plans.All(p => saved.HuntCompletions.ContainsKey(p.Id)) &&
              saved.Items.Where(i => i.Name == "Courier's Token").Select(i => i.Id).SequenceEqual([courierTokenId]) &&
              saved.Experience == completedExperience,
            "a fresh session after restart keeps every courier completion and cannot collect its final reward again");
        Exit(c);
    }
    Stop();
}
finally { Stop(); Console.WriteLine("Content replay evidence: " + scratch); }
Check(ReplayClient.CrashRisks.Count == 0, "nothing the 2002 game would crash on was sent" + string.Concat(ReplayClient.CrashRisks.Distinct().Select(r => $"; {r}")));
Console.WriteLine(failures == 0 ? "ALL NEW CONTENT CHECKS PASSED" : $"{failures} FAILED");
return failures == 0 ? 0 : 1;
