using System.Diagnostics;
using System.Text.Json;
using AC2RE.Definitions;
using GameplayReplay;
using MODAC2.Server;

if (args.Length > 0 && args[0] == "--progression")
    return ProgressionScenario.Run(args.Skip(1).ToArray());
if (args.Length > 0 && args[0] == "--salvage-craft")
    return SalvageCraftScenario.Run(args.Skip(1).ToArray());
if (args.Length < 2) { Console.WriteLine("Usage: CraftingReplay <server.exe> <game directory> [port]"); return 2; }
var port = args.Length > 2 ? int.Parse(args[2]) : 29940;
var correctedTreasureText = Version.Parse(FileVersionInfo.GetVersionInfo(Path.GetFullPath(args[0])).FileVersion!) >= new Version(1, 0, 1, 210);
var scratch = Path.Combine(Path.GetTempPath(), "modac2-crafting-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(scratch);
var data = Path.Combine(scratch, "characters.json");
var world = WorldPopulation.Load(args[1]);
var failures = 0;
void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
using var server = new Process { StartInfo = new ProcessStartInfo(Path.GetFullPath(args[0])) {
    UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true } };
foreach (var arg in new[] { "--bind", "127.0.0.1", "--port", port.ToString(), "--dats", args[1], "--data", data, "--dev", "--movecheck", "log", "--live-now", "2026-11-01 12:00" })
    server.StartInfo.ArgumentList.Add(arg);
server.Start();
var stdout = server.StandardOutput.ReadToEndAsync();
var stderr = server.StandardError.ReadToEndAsync();
try
{
    var deadline = DateTime.UtcNow.AddSeconds(20);
    while (!server.HasExited && !System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(p => p.Port == port + 1) && DateTime.UtcNow < deadline)
        Thread.Sleep(100);
    using var client = new ReplayClient(port);
    using var friend = new ReplayClient(port);
    Check(client.Connect() is null, "the crafting client logs in to its own scratch world");
    var id = client.CreateCharacter("Artisan");
    Check(id.id != 0 && client.EnterWorld(id), "a new crafter enters the world");
    client.SceneRenderingComplete(); client.Collect(1.5);
    void Say(string text) { client.Drain(); client.Script(Wire.SayRequest, Wire.Text(text)); }
    bool Said(string text) => Wire.Chats(client.Inbox).Any(t => t.Contains(text, StringComparison.OrdinalIgnoreCase));
    SavedCharacter Read(string name = "Artisan") => JsonSerializer.Deserialize<List<SavedCharacter>>(File.ReadAllText(data))!.Single(c => c.Name == name);
    string PackState(string name = "Artisan") => JsonSerializer.Serialize(Read(name).Items);
    void Use(ulong item) { client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(item, id.id)); }
    var vendor = world.Actors.Values.Single(a => a.IsNpc && a.Name == "Harald the Trader");
    void OpenShop()
    {
        client.Collect(2.2); Use(vendor.Id);
        Check(client.WaitFor(() => Said("@buy"), 3), "Harald opens the workbench/shop");
    }
    void Buy(string name, uint count)
    {
        Say($"@material {name} {count}");
        Check(client.WaitFor(() => Said($"Bought {count} {name}"), 3), $"the vendor sells {count} {name}");
    }
    var installedCount = world.Crafting.Recipes.Values.Count(r => r.Class.StartsWith("Rcp_", StringComparison.Ordinal));
    Check(world.Crafting.Recipes.Values.SelectMany(r => r.Ingredients).All(i => i.Amount == 1),
        $"all {installedCount} installed recipes require one unit of each listed component");
    var armouryCount = MODAC2.WorldCraft.ArmouryCatalog.All.Count;
    Say("@crafting"); Check(client.WaitFor(() => Said($"{installedCount + armouryCount} recipes"), 3),
        $"crafting lists all {installedCount} installed recipes and the armoury's {armouryCount} recipes");
    Say("@craft 33"); Check(client.WaitFor(() => Said("nearby vendor"), 3), "crafting away from a workbench is refused");
    Say("@goto Harald the Trader"); Check(client.WaitFor(() => Said("You travel to Harald the Trader"), 3), "the crafter reaches Harald");
    client.Collect(5.2); OpenShop();
    var before = PackState();
    Say("@craft 33");
    Check(client.WaitFor(() => Said("requires level 5"), 3) && PackState() == before, "a level refusal spends no ingredients");
    Say($"@xp {PlayerProgression.ForNumber(5).Experience}"); client.WaitFor(() => Said("You reached level 5"), 3);
    Say("@craft 33"); Check(client.WaitFor(() => Said("1 more Iron"), 3) && PackState() == before, "missing ingredients are named and leave the pack unchanged");
    Say("@craft 34"); Check(client.WaitFor(() => Said("recipe is locked"), 3), "Quality boots cannot be made before Basic mastery");
    Say("@material Iron 40");
    Check(client.WaitFor(() => Said("need 40 gold"), 3) && Read().Gold == 0, "material purchase refuses insufficient gold");
    Say("@gold 10000"); client.WaitFor(() => Said("gold"), 3);
    Buy("Iron", 3);
    Check(Read().Gold == 9997 && Read().Items.Single(i => i.Entity == 0x470010F3).Quantity == 3,
        "the purchase charges every unit and saves one stack of three");
    var raw = Read().Items.Single(i => i.Entity == 0x470010F3);
    uint? WireQuantity(IEnumerable<byte[]> messages, ulong item)
    {
        var message = messages.LastOrDefault(m => m.Length > 44 && BitConverter.ToUInt32(m, 0) == Wire.CreateObject && BitConverter.ToUInt64(m, 4) == item);
        if (message is null) return null;
        using var reader = new AC2Reader(new MemoryStream(message)); reader.BaseStream.Position = 36;
        var flags = reader.ReadUInt32(); reader.ReadUInt32(); _ = new StringInfo(reader);
        if ((flags & 0x10) != 0) reader.ReadUInt32();
        reader.ReadUInt64(); var quantity = reader.ReadUInt32();
        return reader.BaseStream.Position == reader.BaseStream.Length ? quantity : null;
    }
    Check(WireQuantity(client.Inbox, raw.Id) == 3, "the native item description carries quantity three in its existing quantity field");
    var state = PackState(); var gold = Read().Gold;
    foreach (var invalid in new[] { "0", "-1", "501", "4294967295" })
    {
        Say("@material Iron " + invalid); client.WaitFor(() => Said("Use @material"), 3);
        Check(PackState() == state && Read().Gold == gold, $"invalid purchase quantity {invalid} changes no items or gold");
    }
    bool CraftReply(uint function, uint errorAt, uint error) => client.Inbox.Any(m => m.Length >= errorAt + 4 &&
        BitConverter.ToUInt32(m, 4) == function && BitConverter.ToUInt32(m, (int)errorAt) == error);
    byte[] Slot(ulong item) => Script2002.Build(data =>
    {
        Script2002.Identity(data, item);
        Script2002.Integer(data, 1);
        Script2002.Integer(data, 33);
    });
    // The game's Craft button: its selection first (the ingredient it was dragged from, or nothing; the real game never sends the
    // player there, 5 December 2026), then the slot table and the recipe.
    byte[] Execute(ulong item, ulong? selected = null) => Script2002.Build(data =>
    {
        Script2002.Identity(data, selected ?? item);
        Script2002.Graph(data, Script2002.Native(8, 0x02000001, 1, (uint)item, (uint)(item >> 32)));
        Script2002.Integer(data, 33);
    });
    client.Drain();
    client.Script(0x82060006, Slot(raw.Id));
    Check(client.WaitFor(() => CraftReply(0x82060016, 16, 0), 3) && PackState() == state,
        "dropping an owned Iron stack into the native ingredient slot is acknowledged without spending it");
    Say("@start");
    Check(client.WaitFor(() => Said("You return to your starting place"), 3), "the crafter leaves the workbench with an ingredient selected");
    client.SceneRenderingComplete();
    client.Collect(1.0);
    client.Drain();
    client.Script(0x82060012, Execute(raw.Id, selected: 0));
    Check(client.WaitFor(() => CraftReply(0x8206001C, 24, (uint)ErrorType.Craft_ActionFailed), 3) &&
          PackState() == state && Read().Gold == gold && Read().CraftProgress.GetValueOrDefault(33u) == 0,
        "a pending native craft executed after leaving the workbench spends nothing and clears the client action");
    Say("@goto Harald the Trader");
    client.WaitFor(() => Said("You travel to Harald the Trader"), 3);
    client.SceneRenderingComplete();
    client.Collect(5.2);
    OpenShop();
    client.Drain();
    client.Script(0x82060012, Execute(raw.Id + 9999));
    Check(client.WaitFor(() => CraftReply(0x8206001C, 24, 40018), 3) && PackState() == state && Read().Gold == gold,
        "the native Craft button rejects a stale ingredient without changing the pack or gold");
    client.Drain();
    client.Script(0x82060012, Execute(raw.Id));
    Check(client.WaitFor(() => Said("Crafted Leather Boots (Basic)") && CraftReply(0x8206001C, 24, 0), 3),
        "the native Craft button crafts Basic boots and releases the pending UI action");
    Check(Read().Items.Single(i => i.Entity == 0x470010F3).Quantity == 2 && Read().CraftProgress.GetValueOrDefault(33u) == 1,
        "crafting consumes exactly one unit and saves practice separately from combat skills");
    var made = Read().Items.Single(i => i.CraftedRecipe == 33);
    Check(made.Entity == 0x47000FDC && made.CraftQuality == 1 && made.CraftedBy == "Artisan", "the native boots retain their recipe, maker and quality bonus");
    // 0.5.3: the 2002 treasure properties, read from the installed data (20: armour, damage, speed and vigor cost, five tiers each).
    var retail = world.ItemProperties.Kinds;
    Check(retail.Count == 20 && retail.GroupBy(k => k.Family).Count() == 4 && retail.GroupBy(k => k.Family).All(g => g.Select(k => k.Tier).OrderBy(t => t).SequenceEqual([1, 2, 3, 4, 5]) &&
              g.OrderBy(k => k.Tier).Zip(g.OrderBy(k => k.Tier).Skip(1)).All(pair => pair.First.MaxPercent <= pair.Second.MaxPercent)) &&
          retail.Single(k => k.Effect == "Eff_Tsys_Item_ArmorLevel_Durability") is { Tier: 1, Title: "of Durability", MinPercent: 1, MaxPercent: 3 } &&
          retail.Single(k => k.Effect == "Eff_Tsys_Item_ArmorLevel_Imperviousness") is { Tier: 5, Title: "of Imperviousness", MinPercent: 10, MaxPercent: 12 } &&
          retail.Single(k => k.Effect == "Eff_Tsys_Item_Damage_Soulrender") is { Tier: 5, Title: "of Soul-Rending", MinPercent: 12, MaxPercent: 14 } &&
          retail.Single(k => k.Effect == "Eff_Tsys_Item_Speed_Balanced") is { Tier: 1, Title: "of Balance", MinPercent: 1, MaxPercent: 2 },
        "the 2002 treasure properties are read from the installed data: 20 in four families of five tiers (Durability 1-3% ... Imperviousness 10-12% armour, Soul-Rending 12-14% damage)");
    // The 2002 recipe's own mutation: Basic boots' BiasProfile names armour among its properties; the boots carry it at the tier of the
    // profile's quality (steady crafting: the range's least), the craft says so, and the recipe's superior outcome holds its Fortification.
    var bootRecipe = world.Crafting.Recipes[33u];
    var bootKind = retail.FirstOrDefault(k => k.Family == PropertyFamily.ArmorLevel && k.Tier == RetailItemProperties.TierOfQuality(bootRecipe.MutationQuality));
    Check(world.Crafting.Recipes.Values.Count(r => r.MutationFamilies.Length > 0) >= 340 && bootRecipe.MutationFamilies.Contains(PropertyFamily.ArmorLevel) &&
          bootKind is not null && made.Property is { Stat: 0x40262 } bootProperty && bootProperty.Effect == bootKind.Effect && bootProperty.Percent == bootKind.MinPercent &&
          Said($"Its 2002 mutation: {bootKind.Title} +{bootKind.MinPercent:0.#}%"),
        $"the crafted boots carry their 2002 recipe's mutation ({made.Property?.Title} +{made.Property?.Percent}% armour, quality {bootRecipe.MutationQuality}); 2002 mutations on {world.Crafting.Recipes.Values.Count(r => r.MutationFamilies.Length > 0)} recipes");
    // The superior outcome's Fortification: the 2002 data gives one to the Quality boots (recipe 34) and none to the Basic boots, as to ten Basic recipes.
    var qualityBoots = world.Crafting.Recipes[34u];
    Check(bootRecipe.SuperiorEffects.Length == 0 && qualityBoots.SuperiorEffects is [{ Stat: 0x40262, Magnitude: > 0, Seconds: 302400 }] &&
          world.Crafting.Recipes.Values.Count(r => r.SuperiorEffects.Length > 0) >= 330,
        $"the Quality boots recipe's 2002 superior outcome holds its Fortification (+{qualityBoots.SuperiorEffects.FirstOrDefault()?.Magnitude}% armour for 302,400 s), given when a craft comes out better " +
        $"(the Basic boots' has none); superior bonuses on {world.Crafting.Recipes.Values.Count(r => r.SuperiorEffects.Length > 0)} recipes");
    state = PackState(); Say("@craft 33");
    Check(client.WaitFor(() => Said("Wait a moment"), 3) && PackState() == state, "rapid repeated crafting cannot consume another batch");
    client.Collect(2.2); Say("@craft 33"); client.WaitFor(() => Said("Crafted Leather Boots (Basic)"), 3);
    Buy("Iron", 2);
    Check(Read().Items.Single(i => i.Entity == 0x470010F3).Quantity == 3, "buying more materials merges into the existing stack");
    for (var n = 0; n < 3; n++) { client.Collect(2.2); Say("@craft 33"); Check(client.WaitFor(() => Said("Crafted Leather Boots (Basic)"), 3), "another successful craft advances practice"); }
    Check(client.WaitFor(() => Said("You mastered Leather Boots (Basic)"), 3) && Read().CraftProgress.GetValueOrDefault(33u) == 5 && Read().KnownRecipes.Contains(34),
        "five successful crafts master Basic boots and unlock the successor named by the native grant action");
    Check(!Read().Items.Any(i => i.Entity == 0x470010F3), "an exactly consumed material stack leaves no zero-quantity item");
    Buy("Iron", 1);
    client.Collect(2.2); state = PackState(); Say("@craft 34");
    Check(client.WaitFor(() => Said("1 more Stone"), 3) && PackState() == state, "a partly funded attempt preserves its available Iron");
    Buy("Stone", 1);
    var consumed = Read().Items.Where(i => i.Entity is 0x470010F3 or 0x470010F4).Select(i => i.Id).ToHashSet();
    client.Collect(2.2); Say("@craft 34");
    Check(client.WaitFor(() => Said("Crafted Leather Boots (Quality)"), 3), "the unlocked Quality recipe consumes both materials");
    Check(!Read().Items.Any(i => i.Entity is 0x470010F3 or 0x470010F4), "one of each required material was consumed");
    var better = Read().Items.Single(i => i.CraftedRecipe == 34);
    Check(!consumed.Contains(better.Id), "the crafted replacement never reuses a consumed stack's dead identity");
    bool CorrectDestroy(ulong item, IEnumerable<byte[]> messages)
    {
        var created = client.Transcript.LastOrDefault(m => m.Length > 28 && BitConverter.ToUInt32(m, 0) == Wire.CreateObject && BitConverter.ToUInt64(m, 4) == item);
        var destroyed = messages.LastOrDefault(m => m.Length >= 16 && BitConverter.ToUInt32(m, 0) == Wire.DestroyObject && BitConverter.ToUInt64(m, 4) == item);
        return created is not null && destroyed is not null && BitConverter.ToUInt16(created, 24) == BitConverter.ToUInt16(destroyed, 12);
    }
    Check(consumed.All(item => CorrectDestroy(item, client.Inbox)), "fully consumed stacks are destroyed with the exact lifetime stamps the client knew");
    Use(better.Id); Check(client.WaitFor(() => Wire.EquipmentReplies(client.Inbox).Any(e => e.Error == 0), 3), "the crafted Quality boots can be equipped");
    client.Drain(); client.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(id.id));
    Check(client.WaitFor(() => Wire.ExamineProfiles(client.Inbox).Any(p => p.Texts?.Contains("Armour 7: creatures' blows do 93% of their damage.") == true), 3),
        "crafted Quality boots provide leather's 5 armour plus their 2-point quality bonus");
    // Follow two more native mastery grants, then exercise a paid recipe with a rare ingredient.
    Buy("Iron", 4); Buy("Stone", 4);
    for (var n = 0; n < 4; n++) { client.Collect(2.2); Say("@craft 34"); Check(client.WaitFor(() => Said("Crafted Leather Boots (Quality)"), 3), "Quality practice advances toward its next native grant"); }
    Check(Read().KnownRecipes.Contains(38), "Quality mastery unlocks Reinforced Boots (Basic) from the installed grant action");
    Buy("Iron", 5); Buy("Stone", 5);
    for (var n = 0; n < 5; n++) { client.Collect(2.2); Say("@craft 38"); Check(client.WaitFor(() => Said("Crafted Reinforced Boots (Basic)"), 3), "Reinforced practice advances toward the paid recipe"); }
    Check(Read().KnownRecipes.Contains(40), "Reinforced mastery unlocks its native Quality successor");
    Say($"@xp {PlayerProgression.ForNumber(10).Experience}"); client.WaitFor(() => Read().Level >= 10, 3);
    Buy("Iron", 1); Buy("Stone", 1); client.Collect(2.2);
    state = PackState(); gold = Read().Gold; Say("@craft 40");
    Check(client.WaitFor(() => Said("1 more Silver"), 3) && PackState() == state && Read().Gold == gold,
        "a missing rare ingredient spends neither the earlier reserved materials nor the recipe's gold");
    Buy("Silver", 1); gold = Read().Gold;
    Say("@craft 40");
    Check(client.WaitFor(() => Said("Crafted Reinforced Boots (Quality)"), 3) && Read().Gold == gold - 300 &&
        !Read().Items.Any(i => i.Entity is 0x470010F3 or 0x470010F4 or 0x470010FE),
        "the paid recipe spends its native 300 gold and all three exact material inputs");
    Buy("Iron", 10); client.Collect(2.2); Say("@craft 127");
    Check(client.WaitFor(() => Said("Crafted"), 3) && Read().Items.Any(i => i.CraftedRecipe == 127 && i.Entity == 0x47000F0F),
        "the recovered Peasant Sword recipe produces its native weapon");
    var sword = Read().Items.Single(i => i.CraftedRecipe == 127);
    Use(sword.Id); Check(client.WaitFor(() => Wire.EquipmentReplies(client.Inbox).Any(e => e.Error == 0), 3), "a crafted weapon can be equipped");
    // (Health on Kingsland's curve since 0.4.59: the game's 50 to 100 at levels 1 to 3 are 5 to 11.)
    var victim = world.Actors.Values.First(a => a.IsCreature && OutdoorGrid.IsOutdoor(a.At.Cell) && a.Maximum is >= 5 and <= 11 && a.Level <= 3);
    Say("@crit never"); client.Collect(0.3);
    client.SendPosition(victim.At.Cell, victim.At.X + 1, victim.At.Y, victim.At.Z); client.Collect(1.5); client.Drain();
    // The blow with the weapon's one-point bonus, rolled within its kind's damage range (0.4.60, Weapons), on Kingsland's
    // curve at the crafter's level, in whole points.
    var kind = Weapons.Of(sword);
    var standard = 8 + Read().Level * 2 + 1;
    var (least, most) = Weapons.Range(kind, standard, Read().Level);
    uint? Blow() => Wire.Chats(client.Inbox).Select(t => System.Text.RegularExpressions.Regex.Match(t, $@"You hit {System.Text.RegularExpressions.Regex.Escape(victim.Name)} for ([\d,]+) damage"))
        .Where(m => m.Success).Select(m => (uint?)uint.Parse(m.Groups[1].Value, System.Globalization.NumberStyles.AllowThousands, System.Globalization.CultureInfo.InvariantCulture)).FirstOrDefault();
    client.Script(Wire.EnterCombatRequest, Wire.Identity(victim.Id));
    Check(client.WaitFor(() => Blow() is not null, 12) && Blow() is { } blow && blow >= least && blow <= most,
        $"a crafted {kind.Name} weapon's blow, with its one-point quality bonus, lands within its damage range (the game's {standard}: {least}-{most}; {Blow()})");
    client.Script(Wire.LeaveCombatRequest, []);
    // 0.4.66 (your "weapons must damage range like 2-4 damage per hit and so on not 2 to 2"): examining the weapon shows that same
    // range, a real one even at a low level.
    client.Collect(0.5); client.Drain(); client.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(sword.Id));
    client.WaitFor(() => Wire.ExamineProfiles(client.Inbox).Any(), 3);
    var swordLines = Wire.ExamineProfiles(client.Inbox).FirstOrDefault().Texts ?? [];
    Check(least < most && swordLines.Any(t => t is not null && t.StartsWith($"Damage: {least}-{most} a blow at your level {Read().Level} ({kind.Name};")),
        $"examining it shows its range at the crafter's level {Read().Level}, {least}-{most} ({swordLines.FirstOrDefault(t => t?.StartsWith("Damage:") == true)})");
    Say("@goto Harald the Trader");
    client.WaitFor(() => Said("You travel to Harald the Trader"), 3); client.Collect(5.2);
    client.Drain(); client.LeaveWorld(); Check(client.WaitFor(() => client.Has(0x10027), 3), "the crafter logs out cleanly");
    client.Collect(0.5); client.Drain(); Check(client.EnterWorld(id), "the crafter logs back in");
    client.SceneRenderingComplete(); client.Collect(5.2); OpenShop();
    Check(Read().KnownRecipes.Contains(34) && Read().CraftProgress.GetValueOrDefault(33u) == 5 &&
        Read().Items.Single(i => i.Id == better.Id) is { Equipped: 0x10, CraftQuality: 2, CraftedBy: "Artisan" } &&
        Read().Items.Single(i => i.Entity == 0x470010F3).Quantity == 9,
        "mastery, unlocked recipes, worn quality equipment and material quantities survive relogging");
    var ironAfterLogin = Read().Items.Single(i => i.Entity == 0x470010F3);
    Check(WireQuantity(client.Transcript, ironAfterLogin.Id) == 9, "the restored material stack is sent with its saved quantity");
    Say("@recipe 34"); Check(client.WaitFor(() => Said("1 Iron; 1 Stone"), 3), "recipe advice shows one of each ingredient");
    Check(friend.Connect() is null, "a second crafting client logs in");
    var friendId = friend.CreateCharacter("Apprentice"); Check(friend.EnterWorld(friendId), "the trading partner enters");
    friend.SceneRenderingComplete(); friend.Collect(1.2);
    friend.SendPosition(vendor.At.Cell, vendor.At.X + 1, vendor.At.Y, vendor.At.Z, exactCell: true); friend.Collect(1.5); client.Collect(1.0);
    void Trade(SavedItem item)
    {
        var index = Read().Items.Where(i => i.Equipped == 0).ToList().FindIndex(i => i.Id == item.Id) + 1;
        Say($"@give Apprentice {index}"); client.WaitFor(() => Said("You offer"), 3); friend.Collect(0.3);
        friend.Script(Wire.SayRequest, Wire.Text("@take"));
        Check(friend.WaitFor(() => Wire.Chats(friend.Inbox).Any(t => t.StartsWith("You take")), 3), "a nearby player accepts a crafting item");
        friend.Drain(); client.Collect(0.2);
        Check(CorrectDestroy(item.Id, client.Inbox), "the giver removes the traded item with its current lifetime stamp");
    }
    Trade(ironAfterLogin);
    Check(Read("Apprentice").Items.Single(i => i.Entity == 0x470010F3).Quantity == 9, "material trading preserves all nine units");
    Trade(Read().Items.First(i => i.CraftedRecipe == 33));
    Check(Read("Apprentice").Items.Any(i => i.CraftedRecipe == 33 && i.CraftQuality == 1 && i.CraftedBy == "Artisan" && i.Property == made.Property && i.Property is not null),
        "crafted equipment trading preserves its maker, recipe, quality and 2002 mutation");
    gold = Read().Gold; Say($"@pay Apprentice {gold - 299}");
    Check(client.WaitFor(() => Said("You pay"), 3) && Read().Gold == 299, "gold can be paid to the nearby crafting partner");
    state = PackState(); Say("@craft 40");
    Check(client.WaitFor(() => Said("requires 300 gold"), 3) && Read().Gold == 299 && PackState() == state,
        "insufficient recipe gold refuses the complete craft without consuming anything");

    // A nearly consumed stack still occupies its slot: verify the final pack size before spending anything.
    void FriendSay(string text) { friend.Drain(); friend.Script(Wire.SayRequest, Wire.Text(text)); }
    bool FriendSaid(string text) => Wire.Chats(friend.Inbox).Any(t => t.Contains(text, StringComparison.OrdinalIgnoreCase));
    FriendSay($"@xp {PlayerProgression.ForNumber(5).Experience}"); friend.WaitFor(() => Read("Apprentice").Level >= 5, 3);
    friend.Collect(5.2); friend.Drain(); friend.Script(Wire.UseRequest, Wire.UseObject(vendor.Id, friendId.id));
    Check(friend.WaitFor(() => FriendSaid("@buy"), 3), "the partner opens the same vendor's workbench");
    FriendSay("@material Iron 7"); Check(friend.WaitFor(() => FriendSaid("Bought 7 Iron"), 3), "the partner tops up the traded stack to 16 units");
    // The backpack filled to its 250 (Backpack.Capacity) with Leather Boots at once (@fill), not one @item at a time.
    FriendSay($"@fill {Backpack.Capacity} 47000FDC");
    if (!friend.WaitFor(() => FriendSaid($"Your backpack holds {Backpack.Capacity} of {Backpack.Capacity}"), 10) ||
        Read("Apprentice").Items.Count(i => i.Equipped == 0) != Backpack.Capacity) throw new InvalidOperationException("Could not fill scratch backpack.");
    state = PackState("Apprentice"); var friendGold = Read("Apprentice").Gold;
    FriendSay("@craft 33");
    Check(friend.WaitFor(() => FriendSaid("no room"), 3) && PackState("Apprentice") == state && Read("Apprentice").Gold == friendGold,
        "a full pack with a partially consumed input stack refuses the craft before spending anything");
    var filler = Read("Apprentice").Items.Last(i => i.Entity == 0x47000FDC && i.CraftedRecipe == 0 && i.Equipped == 0);
    var fillerIndex = Read("Apprentice").Items.Where(i => i.Equipped == 0).ToList().FindIndex(i => i.Id == filler.Id) + 1;
    FriendSay($"@give Artisan {fillerIndex}"); friend.WaitFor(() => FriendSaid("You offer"), 3); client.Collect(0.3);
    Say("@take"); Check(client.WaitFor(() => Said("You take"), 3), "one spare item can be moved out of the full pack");
    FriendSay("@craft 33");
    Check(friend.WaitFor(() => FriendSaid("Crafted Leather Boots (Basic)"), 3) &&
        Read("Apprentice").Items.Count(i => i.Equipped == 0) == Backpack.Capacity && Read("Apprentice").Items.Single(i => i.Entity == 0x470010F3).Quantity == 15,
        "one free output slot permits the craft while preserving the unused materials");
    // ---- Arwic's Crafting Hall (1 December 2026, your "add a crafting area at Arwic ... all sorts of crafts") ----
    Say("@goto hall"); Check(client.WaitFor(() => Said("Crafting Hall of Arwic"), 3), "@goto hall takes the crafter to Arwic's Crafting Hall");
    client.Collect(5.2);
    var stillLocked = world.Crafting.InitiallyLocked.Where(i => !Read().KnownRecipes.Contains(i) && world.Crafting.Recipes.ContainsKey(i)).OrderBy(i => i).First();
    Say($"@recipe {stillLocked}"); Check(client.WaitFor(() => Said("Open here at the Crafting Hall"), 3), $"recipe {stillLocked}, still locked by mastery elsewhere, is open at the Hall");
    var toolCount = world.Crafting.Recipes.Values.Count(r => r.Class.StartsWith("Rcp_Tool", StringComparison.Ordinal));
    Check(toolCount == 24, $"the tools of the 2002 forges are restored as recipes ({toolCount} of 24)");
    Say("@recipes toolmaking"); Check(client.WaitFor(() => Said($"{toolCount} matching recipes"), 3), "@recipes toolmaking lists them");
    Say("@recipes Copper Sun-Crested Paladin"); Check(client.WaitFor(() => Said("6 matching recipes"), 3), "the copper set of the Sun-Crested Paladin Plate has its six pieces to craft");
    var sabatons = MODAC2.WorldCraft.ArmouryCatalog.Find("Copper Sun-Crested Paladin Sabatons")!;
    Check(sabatons.Material == "Copper" && sabatons.Set == "Copper Sun-Crested Paladin Plate" && sabatons.Primary == 0xB87333, "its pieces are copper brown, of the copper set");
    // The armoury's recipes are added by the server at start-up (the replay's own copy of the world has the installed ones only): the id and
    // the ingredients come from the game's own replies.
    Say($"@recipes {sabatons.Name}"); Check(client.WaitFor(() => Said("1 matching recipes"), 3), "its sabatons have a recipe");
    var recipeLine = Wire.Chats(client.Inbox).FirstOrDefault(t => t.Contains($"{sabatons.Name}, level")) ?? "";
    var sabatonRecipeId = System.Text.RegularExpressions.Regex.Match(recipeLine, @"^(\d+):") is { Success: true } idMatch ? uint.Parse(idMatch.Groups[1].Value) : 0u;
    Check(sabatonRecipeId == 60000u + (uint)sabatons.Index, $"the sabatons' recipe is {sabatonRecipeId} (60000 + its place in the armoury)");
    Say($"@xp {PlayerProgression.ForNumber(sabatons.Level).Experience}"); client.WaitFor(() => Said("You reached level"), 3);
    Say("@gold 5000"); client.WaitFor(() => Said("gold"), 3);
    Say($"@recipe {sabatonRecipeId}"); client.WaitFor(() => Said("Ingredients:"), 3);
    var ingredientLine = Wire.Chats(client.Inbox).FirstOrDefault(t => t.StartsWith("Ingredients:")) ?? "";
    var needed = System.Text.RegularExpressions.Regex.Matches(ingredientLine, @"(\d+) ([^;.]+)").Select(m => (Amount: uint.Parse(m.Groups[1].Value), Name: m.Groups[2].Value.Trim())).ToList();
    Check(needed.All(n => n.Amount == 1) && needed.Any(n => n.Name == "Stone"), $"copper sabatons take one of each component, including stone ({ingredientLine})");
    foreach (var (amount, material) in needed) { Say($"@material {material} {amount}"); Check(client.WaitFor(() => Said($"Bought {amount} {material}"), 3), $"the Hall sells {amount} {material}"); }
    Say($"@craft {sabatonRecipeId}");
    Check(client.WaitFor(() => Said($"Crafted {sabatons.Name}"), 4) && Read().Items.Any(i => i.CraftedRecipe == sabatonRecipeId && i.Name == sabatons.Name && i.CraftedBy == "Artisan"),
        $"{sabatons.Name} is crafted at the Hall (recipe {sabatonRecipeId}) and is in the pack ({string.Join(" | ", Wire.Chats(client.Inbox).TakeLast(3))}; level {Read().Level} of {sabatons.Level})");
    foreach (var pigment in world.Crafting.Recipes[2].Ingredients.Skip(1)) Buy(pigment.Description, pigment.Amount);
    client.Collect(2.2);
    Say("@craft 2");
    Check(client.WaitFor(() => Said("Applied Dye Armor Bronze"), 3) &&
        Read().Items.Any(i => i.CraftColours is { Count: 3 }) &&
        !Read().Items.Any(i => i.Entity is 0x470010F1 or 0x470010F2),
        "armor dye changes the target in place and consumes only the pigments");
    client.Collect(2.2);
    Buy("Iron", 2);
    Say("@craft 302");
    Check(client.WaitFor(() => Said("Crafted Purify Iron"), 3) &&
        Read().Items.Any(i => i.Entity == 0x470010F3 && i.CraftedRecipe == 302 && i.MaterialPurity == 1),
        "Iron Management purifies one unit and preserves its increased rating in the save");
    client.Collect(2.2);
    Say("@craft 312");
    Check(client.WaitFor(() => Said("Crafted Distill Silver"), 3) && Read().Items.Any(i => i.Entity == 0x470010FE && i.CraftedRecipe == 312),
        "Iron Management distills iron into the installed silver item");
    var pyrealMote = world.Crafting.Materials[0x50070000];
    var choriziteMote = world.Crafting.Materials[0x50040000];
    Buy(pyrealMote.Name, 1); Buy(choriziteMote.Name, 1);
    var hallPack = Read().Items.Where(i => i.Equipped == 0).ToList();
    var sabatonIndex = hallPack.FindIndex(i => i.CraftedRecipe == sabatonRecipeId);
    var sabaton = hallPack[sabatonIndex];
    Say($"@imbue {sabatonIndex + 1}");
    Check(client.WaitFor(() => Said($"You imbue {sabaton.Name}"), 3) &&
        Read().Items.Any(i => i.Id == sabaton.Id && i.CraftQuality == sabaton.CraftQuality + 1) &&
        Read().Items.All(i => i.CraftTrait != pyrealMote.CraftTrait && i.CraftTrait != choriziteMote.CraftTrait),
        "forge imbuing consumes exactly one mote of each kind");
    // ---- The crafting bench window (0.4.91, your "create a GUI for crafting/selling/buying/trading"): a forge's loot window of tabs and recipes ----
    {
        Wire.OpenedLoot? LastWindow() => Wire.Calls(client.Inbox).Where(c => c.Function == Wire.OpenedLootCall)
            .Select(c => Wire.TryReadOpenedLoot(c.Args, out _)).LastOrDefault(w => w is not null);
        string[] Examined(ulong item)
        {
            client.Drain(); client.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(item));
            client.WaitFor(() => Wire.ExamineProfiles(client.Inbox).Any(), 3);
            return Wire.ExamineProfiles(client.Inbox).FirstOrDefault().Texts?.Where(t => t is not null).Select(t => t!).ToArray() ?? [];
        }
        client.Collect(2.2);
        Say("@bench"); var opened = client.WaitFor(() => LastWindow() is not null, 3);
        var window = LastWindow();
        Check(opened && window is { Items.Count: >= GameServer.BenchTitleCount and <= GameServer.BenchWindowSize },
            $"@bench at the Hall's forge opens a loot window of {window?.Items.Count} places: {GameServer.BenchTitleCount} tabs, then recipes (at most {GameServer.BenchWindowSize})");
        Check(client.WaitFor(() => Said("double-click a recipe to craft it"), 3), "opening the bench says in chat what to do");
        var forgeId = window?.Container ?? 0;
        Check(forgeId != 0 && world.Actors.ContainsKey(forgeId) == false && (forgeId >> 40) == 0x8140F8, "the window belongs to a forge (a Communal Forge's identity), not a vendor or a corpse");
        var places = window?.Items ?? new List<ulong>();
        var weaponsTabLine = places.Count > 0 ? Examined(places[0]) : [];
        Check(weaponsTabLine.Any(t => t.Contains("Weaponcraft") && t.Contains("recipes open to you")) && weaponsTabLine.Any(t => t.Contains("@recipes WORD")),
            $"examining the Weapons tab counts its open recipes and points to @recipes ({weaponsTabLine.FirstOrDefault()})");
        var tabLine = places.Count > 1 ? Examined(places[1]) : [];
        Check(tabLine.Any(t => t.Contains("Armorcraft") && t.Contains("recipes open to you")), $"examining the Armour tab counts its open recipes ({tabLine.FirstOrDefault()})");
        var recipeAt = places.Skip(GameServer.BenchTitleCount).FirstOrDefault();
        var recipeLines = recipeAt != 0 ? Examined(recipeAt) : [];
        Check(recipeLines.Any(t => t.StartsWith("Ingredients:")) && recipeLines.Any(t => t.StartsWith("Chance to fail:") && t.Contains("halved at the forge")),
            $"examining a recipe names its ingredients and the failure chance at the forge ({recipeLines.FirstOrDefault()})");
        // Peasant Sword (127) takes one Iron. The Weapons tab lists the recipes that are ready first.
        Buy("Iron", 1);
        Say("@bench Weapons"); client.WaitFor(() => LastWindow() is { } w && w.Items.Count > 0, 3); client.Collect(0.5);
        var madeBefore = Read().CraftProgress.Values.Sum(v => (long)v);
        Say("@benchtake 1");
        Check(client.WaitFor(() => Said("Crafted ") || Said("failed"), 4) && Read().CraftProgress.Values.Sum(v => (long)v) >= madeBefore,
            $"taking the first recipe of the Weapons tab crafts it ({Wire.Chats(client.Inbox).LastOrDefault(t => t.StartsWith("Crafted") || t.Contains("failed"))})");
        Check(client.WaitFor(() => LastWindow() is { } w && w.Items.Count > 0 && w.Container == forgeId, 3), "the window is made again after a craft, from what the pack holds now");
        // A recipe that is not ready: the last place of the window (ready ones come first); nothing is spent, the game is told the take failed.
        var spare = LastWindow();
        var notReadyAt = spare is null ? 0 : spare.Value.Items.Count - GameServer.BenchTitleCount;
        Check(notReadyAt > 0, $"the Weapons tab lists {notReadyAt} recipes in its window");
        var openTabLine = spare is { Items.Count: > 0 } ? Examined(spare.Value.Items[0]) : []; // the open tab says which page it is on
        var pageMatch = System.Text.RegularExpressions.Regex.Match(openTabLine.FirstOrDefault() ?? "", @"page (\d+) of (\d+)");
        Check(pageMatch.Success && pageMatch.Groups[1].Value == "1", $"the open Weapons tab says its page ({openTabLine.FirstOrDefault()})");
        var weaponPages = pageMatch.Success ? int.Parse(pageMatch.Groups[2].Value) : 1;
        var packNow = PackState(); var goldNow = Read().Gold;
        if (notReadyAt > 0)
        {
            client.Collect(2.2); Say($"@benchtake {notReadyAt}");
            Check(client.WaitFor(() => Said("Crafting needs") || Said("requires") || Said("Wait a moment") || Said("no room"), 4) && PackState() == packNow && Read().Gold == goldNow,
                $"taking the last recipe, which the pack cannot fill, spends nothing and says why ({Wire.Chats(client.Inbox).LastOrDefault()})");
        }
        // The pages: the open tab double-clicked again turns its page (the last page back to the first); another tab opens its own recipes.
        client.Collect(2.2); Say("@benchtab 1");
        if (weaponPages > 1)
        {
            Check(client.WaitFor(() => Said($"page 2 of {weaponPages}"), 3), $"double-clicking the open Weapons tab turns to page 2 of {weaponPages} ({Wire.Chats(client.Inbox).LastOrDefault(t => t.StartsWith("Weapons:"))})");
            Check(client.WaitFor(() => LastWindow() is { } w && w.Items.Count >= GameServer.BenchTitleCount + 1, 3), "the second page's window has its recipes after the tabs");
        }
        else Check(client.WaitFor(() => Said("Weapons:") && !Said("page 2"), 3), "double-clicking the only page of the Weapons tab stays on it");
        client.Collect(2.2); Say("@benchtab 6"); Check(client.WaitFor(() => Said("Tools:"), 3), $"double-clicking the Tools tab opens it ({Wire.Chats(client.Inbox).LastOrDefault(t => t.StartsWith("Tools:"))})");
        // Walking away closes it: the next take has no window to take from.
        Say("@goto Harald the Trader"); client.WaitFor(() => Said("You travel to Harald the Trader"), 3); client.Collect(5.2);
        Say("@benchtake 1"); Check(client.WaitFor(() => Said("Open a forge's bench first"), 3), "travelling closes the bench: there is nothing to take from");
        Say("@bench"); Check(client.WaitFor(() => Said("Stand at a forge"), 3) || LastWindow() is not null, "@bench away from a forge says to stand at one (or opens the Communal Forge beside the vendor)");
        Say("@goto hall"); client.WaitFor(() => Said("Crafting Hall of Arwic"), 3); client.Collect(5.2);
    }
    // The grades (1 December 2026, your "armors for enable craftmanship are higher armor grades, and discovering from enemy corpses/chests that are
    // lower armor grades"): found 75% of the forged armour, crafted the full armour and +2 quality.
    {
        var named = MODAC2.WorldCraft.ArmouryCatalog.Find("Sun-Crested Paladin Breastplate")!;
        var copper = MODAC2.WorldCraft.ArmouryCatalog.Find("Copper Sun-Crested Paladin Breastplate")!;
        var goldPiece = MODAC2.WorldCraft.ArmouryCatalog.Find("Gold Sun-Crested Paladin Breastplate")!;
        var steelSword = MODAC2.WorldCraft.ArmouryCatalog.Find("Steel Squire Sword")!;
        int Found(MODAC2.WorldCraft.ArmouryItem i) => GameServer.FoundArmour(i);
        int Crafted(MODAC2.WorldCraft.ArmouryItem i) => i.Armour + GameServer.CraftedQuality;
        Check(Found(named) == 17 && Found(named) < named.Armour && Found(steelSword) == 0, $"a found piece has 75% of the forged armour ({named.Armour} becomes {Found(named)}); a sword keeps its own");
        Check(Found(named) < Crafted(copper) && Crafted(copper) < Crafted(goldPiece), $"found {Found(named)} < crafted copper {Crafted(copper)} < crafted gold {Crafted(goldPiece)} (one set's breastplate: found, forged in copper, forged in gold)");
        var metalPieces = MODAC2.WorldCraft.ArmouryCatalog.All.Where(i => i.Set.Length > 0 && i.Material.Length > 0).ToArray();
        var variants = MODAC2.WorldCraft.ArmouryCatalog.SetMetals.Length + MODAC2.WorldCraft.ArmouryCatalog.SetAlloys.Length;
        Check(metalPieces.Select(i => i.Set).Distinct().Count() == MODAC2.WorldCraft.ArmouryCatalog.HeavySets * variants &&
              metalPieces.All(i => i.Bodies.SequenceEqual(MODAC2.WorldCraft.ArmouryCatalog.Humans)),
            $"the ten heavy sets are forged in each of the {variants} metals and alloys for human men and women");
        Check(Read().Items.Single(i => i.CraftedRecipe == sabatonRecipeId).CraftQuality >= GameServer.CraftedQuality && Read().Items.Single(i => i.CraftedRecipe == sabatonRecipeId).ArmourOverride == sabatons.Armour,
            $"the crafted sabatons have the full armour ({sabatons.Armour}) and {GameServer.CraftedQuality}+ quality");
        var craftedItem = Read().Items.Single(i => i.CraftedRecipe == sabatonRecipeId);
        var index = Read().Items.Where(i => i.Equipped == 0).ToList().FindIndex(i => i.Id == craftedItem.Id) + 1;
        client.Collect(0.4); client.Drain(); client.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(craftedItem.Id));
        client.WaitFor(() => Wire.ExamineProfiles(client.Inbox).Any(), 3);
        Check((Wire.ExamineProfiles(client.Inbox).FirstOrDefault().Texts ?? []).Any(t => t is not null && t.StartsWith("Crafted: the full armour of its kind")),
            "examined, a crafted piece says it is a higher grade than the same piece found");
    }
    // ---- Crafted and attuned items through the pack, the ground, a sale and a relog (build 157; the checklist's "craft, stack/split, equip,
    // trade, sell and relog with crafted items; preserve crafter/quality/properties": craft, equip, trade and a first relog are checked above) ----
    {
        bool Ack(uint error) => Wire.Calls(client.Inbox).Any(c => c.Function == 0x820E0055 && BitConverter.ToUInt32(c.Args, 28 + 33 * 4) == error);
        List<SavedItem> Bag() => Read().Items.Where(i => i.Equipped == 0).ToList();
        byte[] Move(ulong item, uint source, uint target, uint quantity)
        {
            var b = Wire.TakeCorpseItem(id.id, id.id, item, source, target);
            BitConverter.GetBytes(quantity).CopyTo(b, 28 + 21 * 4); return b;
        }
        byte[] Drop(SavedItem item, uint cell)
        {
            var b = Move(item.Id, (uint)Bag().FindIndex(i => i.Id == item.Id), 0, item.Quantity);
            foreach (var word in new[] { 2, 7, 26 }) BitConverter.GetBytes((ulong)(cell & 0xFFFF0000u)).CopyTo(b, 28 + word * 4);
            return b;
        }
        // The game's own Sell request (0x820F0002, MerchantGameplay.SellRequest): owner, bag position, quantity 1, item.
        byte[] Sale(SavedItem item)
        {
            var b = new byte[40];
            BitConverter.GetBytes(2u).CopyTo(b, 0); BitConverter.GetBytes(id.id).CopyTo(b, 4); BitConverter.GetBytes(1u).CopyTo(b, 12);
            BitConverter.GetBytes((uint)Bag().FindIndex(i => i.Id == item.Id)).CopyTo(b, 16); BitConverter.GetBytes(1u).CopyTo(b, 20);
            BitConverter.GetBytes(1u).CopyTo(b, 24); BitConverter.GetBytes(2u).CopyTo(b, 28); BitConverter.GetBytes(item.Id).CopyTo(b, 32);
            return b;
        }
        static string Crafted(SavedItem i) => $"{i.Name}|{i.CraftedRecipe}|{i.CraftedBy}|{i.CraftQuality}|{i.MaterialPurity}|{i.ArmourOverride}|{i.Property}";

        // The pack: a crafted piece moved to the front keeps its maker, recipe, quality and armour.
        var piece = Bag().Single(i => i.CraftedRecipe == sabatonRecipeId); var pieceState = Crafted(piece);
        client.Drain(); client.Script(0x820E0049, Move(piece.Id, (uint)Bag().FindIndex(i => i.Id == piece.Id), 0, 1));
        Check(client.WaitFor(() => Ack(0), 3) && Bag()[0].Id == piece.Id && Crafted(Bag()[0]) == pieceState,
            "a crafted piece moved in the pack keeps its maker, recipe, quality and armour");
        // Stacks: a crafted unit is its own item; bought iron never merges into the purified unit, which keeps its purity.
        client.Collect(2.2); Buy("Iron", 2); Say("@craft 302");
        Check(client.WaitFor(() => Said("Crafted Purify Iron"), 3), "a fresh unit of iron is purified at the Hall");
        var purified = Read().Items.Last(i => i.CraftedRecipe == 302); var purifiedState = Crafted(purified);
        client.Collect(2.2); Buy("Iron", 3);
        Check(Read().Items.Single(i => i.Id == purified.Id) is { Quantity: 1 } kept && Crafted(kept) == purifiedState &&
            Read().Items.Any(i => i.Entity == purified.Entity && i.CraftedRecipe == 0 && i.MaterialPurity == 0 && i.Quantity >= 3),
            "bought iron stacks apart from the purified unit, which keeps its purity and maker");
        // A split of a crafted single unit is not a split: asking for more than it holds changes nothing.
        var packNow = PackState(); client.Drain();
        client.Script(0x820E0049, Move(purified.Id, (uint)Bag().FindIndex(i => i.Id == purified.Id), 0, 2));
        Check(client.WaitFor(() => Ack(1032), 3) && PackState() == packNow, "splitting two units off a crafted single unit is refused and changes nothing");

        var boot = Bag().First(i => i.CraftedRecipe == 33); var bootState = Crafted(boot);

        // The ground, beside Harald: a crafted boot dropped and picked up again comes back with everything it had.
        Say("@goto Harald the Trader"); client.WaitFor(() => Said("You travel to Harald the Trader"), 3); client.Collect(5.2);
        client.SendPosition(vendor.At.Cell, vendor.At.X + 1, vendor.At.Y, vendor.At.Z, exactCell: true); client.Collect(1.0);
        var bootsBefore = Bag().Count(i => Crafted(i) == bootState);
        client.Drain(); client.Script(0x820E0036, Drop(boot, vendor.At.Cell));
        Check(client.WaitFor(() => Said("Dropped "), 3) && Read().GroundItems.Any(g => g.Item.Id == boot.Id && Crafted(g.Item) == bootState) &&
            Bag().Count(i => Crafted(i) == bootState) == bootsBefore - 1,
            "a crafted boot dropped on the ground keeps its maker, recipe and quality in the saved ground list");
        client.Collect(1.2); Use(boot.Id);
        Check(client.WaitFor(() => Said("Picked up "), 3) && !Read().GroundItems.Any(g => g.Item.Id == boot.Id) &&
            Bag().Count(i => Crafted(i) == bootState) == bootsBefore,
            "picked up again, the crafted boot comes back with its maker, recipe and quality");
        // Two players double-click the same dropped item in the same moment (build 200, the 1.0.00 list's "no duplicate items ... from
        // simultaneous requests"): exactly one gets it, and the two saved packs hold exactly one copy between them.
        Say("@item 47000F1B"); client.WaitFor(() => Said("Broadsword"), 3); client.Collect(0.5);
        var racedSword = Bag().Last(i => i.Entity == 0x47000F1B);
        client.Drain(); client.Script(0x820E0036, Drop(racedSword, vendor.At.Cell));
        Check(client.WaitFor(() => Said("Dropped "), 3) && Read().GroundItems.Any(g => g.Item.Id == racedSword.Id), "a Broadsword is dropped beside Harald");
        friend.SendPosition(vendor.At.Cell, vendor.At.X + 1.5f, vendor.At.Y, vendor.At.Z, exactCell: true); friend.Collect(1.2);
        int Swords(string? who = null) => (who is null ? Read() : Read(who)).Items.Count(i => i.Entity == 0x47000F1B);
        var mineBefore = Swords(); var theirsBefore = Swords("Apprentice");
        client.Collect(1.2); client.Drain(); friend.Drain();
        client.Script(Wire.UseRequest, Wire.UseObject(racedSword.Id, id.id));
        friend.Script(Wire.UseRequest, Wire.UseObject(racedSword.Id, friendId.id));
        client.Collect(1.5); friend.Collect(0.5);
        var winners = (Said("Picked up Broadsword") ? 1 : 0) + (FriendSaid("Picked up Broadsword") ? 1 : 0);
        Check(winners == 1 && Swords() + Swords("Apprentice") == mineBefore + theirsBefore + 1 && !Read().GroundItems.Any(g => g.Item.Id == racedSword.Id),
            $"two players reaching for the same dropped Broadsword at once: exactly one gets it, one copy in all ({(Said("Picked up Broadsword") ? "the crafter" : "the partner")} took it)");
        // Attuned gear (the starting weapons): never dropped for someone else to pick up (build 157).
        var attuned = Bag().First(i => i.Bonded);
        packNow = PackState(); client.Drain(); client.Script(0x820E0036, Drop(attuned, vendor.At.Cell));
        Check(client.WaitFor(() => Said("cannot be dropped"), 3) && PackState() == packNow && !Read().GroundItems.Any(g => g.Item.Id == attuned.Id),
            $"an attuned {attuned.Name} cannot be dropped for someone else to pick up");

        // The money bag (the game's own Sell request, 0x820F0002; it sells anywhere, 3 gold a piece of gear): paid once, and a stale
        // repeat pays nothing; an attuned weapon is refused (build 157: before, the buyback sold it).
        var sold = Bag().First(i => Crafted(i) == bootState); var sale = Sale(sold); var soldCount = Bag().Count;
        var goldNow = Read().Gold; client.Drain(); client.Script(0x820F0002, sale);
        Check(client.WaitFor(() => Said($"Sold {sold.Name} for"), 3) && Read().Gold > goldNow && !Read().Items.Any(i => i.Id == sold.Id) &&
            Bag().Count == soldCount - 1, "dragged onto the money bag, the crafted boots are sold once and paid for");
        goldNow = Read().Gold; packNow = PackState(); client.Drain(); client.Script(0x820F0002, sale);
        Check(client.WaitFor(() => Said("changed before it could be sold"), 3) && PackState() == packNow && Read().Gold == goldNow,
            "repeating the same Sell request sells nothing more and pays nothing");
        goldNow = Read().Gold; packNow = PackState(); client.Drain(); client.Script(0x820F0002, Sale(attuned));
        Check(client.WaitFor(() => Said("cannot be sold"), 3) && PackState() == packNow && Read().Gold == goldNow,
            $"the attuned {attuned.Name} cannot be sold on the money bag");

        // ---- The game's own trade window (TradeGameplay; the 2002 requests, not @give): the agreed part of a stack changes hands, not the
        // whole of it (build 157: the offered amount was shown but the whole stack moved); a stack that shrank after it was offered is not
        // traded; an offer closed before both accept moves nothing; attuned gear cannot be offered. ----
        // @take into a full pack is refused, and the item stays with its giver (build 157: it went past the pack's 250).
        FriendSay($"@fill {Backpack.Capacity} 47000FDC"); friend.WaitFor(() => FriendSaid($"Your backpack holds {Backpack.Capacity} of {Backpack.Capacity}"), 10);
        var spare = Bag().First(i => i.Entity == 0x470010F3 && i.CraftedRecipe == 0 && i.MaterialPurity == 0);
        Say($"@give Apprentice {Bag().FindIndex(i => i.Id == spare.Id) + 1}"); client.WaitFor(() => Said("You offer"), 3); friend.Collect(0.3);
        var mineNow = PackState(); var theirsFull = PackState("Apprentice");
        FriendSay("@take");
        Check(friend.WaitFor(() => FriendSaid("Your backpack is full"), 3) && PackState() == mineNow && PackState("Apprentice") == theirsFull &&
            Read("Apprentice").Items.Count(i => i.Equipped == 0) == Backpack.Capacity, "@take into a full pack is refused, and the item stays with its giver");
        FriendSay("@fill 40"); friend.WaitFor(() => FriendSaid("Your backpack holds"), 5);
        Buy("Iron", 10);
        var iron = Bag().First(i => i.Entity == 0x470010F3 && i.CraftedRecipe == 0 && i.MaterialPurity == 0);
        var ironBefore = iron.Quantity;
        long FriendIron() => Read("Apprentice").Items.Where(i => i.Entity == 0x470010F3 && i.CraftedRecipe == 0).Sum(i => (long)i.Quantity);
        var friendIronBefore = FriendIron();
        byte[] Offer(uint amount, ulong item) => [.. ReplayClient.Words(1, amount), .. Wire.Identity(item)];
        bool Opened(ReplayClient c) => Wire.Calls(c.Inbox).Any(call => call.Function == 0x8215004E);
        void OpenTradeWindow()
        {
            client.Drain(); friend.Drain();
            client.Script(0x8215002F, Wire.Identity(friendId.id)); friend.Collect(0.5);
            friend.Script(0x8215002F, Wire.Identity(id.id)); // the one asked answers Yes: the game sends the request back
            client.WaitFor(() => Opened(client), 3); friend.WaitFor(() => Opened(friend), 3);
        }
        void BothAccept() { client.Script(0x82150035, []); friend.Collect(0.3); friend.Script(0x82150035, []); client.Collect(1.0); }
        OpenTradeWindow();
        Check(Opened(client) && Opened(friend), "the game's own trade window opens on both screens");
        client.Script(0x82150015, Offer(4, iron.Id)); client.Collect(0.4);
        BothAccept();
        Check(Said("Trade made") && Read().Items.Single(i => i.Id == iron.Id).Quantity == ironBefore - 4 && FriendIron() == friendIronBefore + 4,
            $"offering 4 of {ironBefore} Iron in the trade window trades exactly 4; the rest stays with its owner");
        var left = Read().Items.Single(i => i.Id == iron.Id).Quantity;
        client.Drain(); client.Script(0x82150015, Offer(left, iron.Id)); client.Collect(0.4);
        client.Script(0x820E0049, Move(iron.Id, (uint)Bag().FindIndex(i => i.Id == iron.Id), 0, 1)); client.WaitFor(() => Ack(0), 3);
        mineNow = PackState(); var theirsNow = PackState("Apprentice");
        BothAccept();
        Check(Said("could not be made") && PackState() == mineNow && PackState("Apprentice") == theirsNow,
            "a stack split after all of it was offered is not traded, and nothing moves on either side");
        OpenTradeWindow();
        client.Script(0x82150015, Offer(1, iron.Id)); client.Collect(0.3);
        mineNow = PackState(); theirsNow = PackState("Apprentice");
        client.Script(0x82150035, []); client.Script(0x8215003E, []); friend.Collect(0.3); friend.Script(0x82150035, []); client.Collect(1.0);
        Check(PackState() == mineNow && PackState("Apprentice") == theirsNow && Wire.Calls(friend.Inbox).Any(c => c.Function == 0x82150053),
            "an offer closed before both accept moves nothing, and the partner's window closes");
        OpenTradeWindow();
        client.Script(0x82150015, Offer(1, attuned.Id)); client.Collect(0.4);
        mineNow = PackState(); theirsNow = PackState("Apprentice");
        BothAccept();
        Check(Said("cannot be traded") && PackState() == mineNow && PackState("Apprentice") == theirsNow, $"the attuned {attuned.Name} cannot be offered in a trade");
        client.Script(0x8215003E, []); client.Collect(0.4);

        // A relog keeps all of it.
        var bootsKept = Bag().Count(i => Crafted(i) == bootState);
        client.Drain(); client.LeaveWorld(); Check(client.WaitFor(() => client.Has(0x10027), 3), "the crafter logs out with the crafted items");
        client.Collect(0.5); client.Drain(); Check(client.EnterWorld(id), "and logs back in");
        client.SceneRenderingComplete(); client.Collect(5.2);
        Check(Crafted(Read().Items.Single(i => i.Id == piece.Id)) == pieceState && Crafted(Read().Items.Single(i => i.Id == purified.Id)) == purifiedState &&
            Read().Items.Count(i => i.Equipped == 0 && Crafted(i) == bootState) == bootsKept && Read().Items.Single(i => i.Id == attuned.Id).Bonded,
            "after relogging, the moved piece, the purified unit, the picked-up boots and the attuned weapon keep all they had");
        Say("@goto hall"); client.WaitFor(() => Said("Crafting Hall of Arwic"), 3); client.Collect(5.2);
    }
    // 0.5.3: treasure in a grade carries one 2002 treasure property its kind can hold, at the grade's tier, named after it (jewelry: none).
    SavedItem? graded = null;
    for (var tries = 0; tries < 12 && graded is null; tries++)
    {
        Say("@treasure 30 4"); client.WaitFor(() => Said("(treasure grade 4"), 3);
        graded = Read().Items.LastOrDefault(i => i.LootGrade == 4 && i.Property is not null);
    }
    var gradedKind = graded?.Property is { } gradedProperty ? retail.FirstOrDefault(k => k.Effect == gradedProperty.Effect) : null;
    Check(graded is not null && gradedKind is { Tier: 3 } && graded.Name.StartsWith("Exquisite ", StringComparison.Ordinal) && graded.Name.EndsWith(" " + gradedKind.Title, StringComparison.Ordinal) &&
          graded.Property!.Percent >= gradedKind.MinPercent && graded.Property.Percent <= gradedKind.MaxPercent,
        $"Exquisite treasure carries a tier-3 2002 property within its range and is named after it ({graded?.Name}: +{graded?.Property?.Percent}%)");
    if (graded is not null)
    {
        client.Collect(0.3); client.Drain(); client.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(graded.Id));
        Check(client.WaitFor(() => Wire.ExamineProfiles(client.Inbox).Any(p => p.Texts?.Any(t => t is not null &&
                  (correctedTreasureText ? t.Contains("(a 2002 treasure property).") && !t.Contains("Eff_Tsys_")
                    : t.Contains("(a 2002 treasure property:"))) == true), 3),
            "examining it names the property and its percent as a 2002 treasure property");
    }
    Say("@vocations"); Check(client.WaitFor(() => Said("Toolmaking level"), 3), "@vocations lists Toolmaking beside the other crafts");
    Say("@salvage"); client.WaitFor(() => Said("to preview its materials"), 3);
    var kit = Read().Items.Single(GameServer.IsSalvagingKit);
    void SelectPackItem(ulong item)
    {
        client.Drain(); client.Script(Wire.SelectRequest, Wire.Identity(item));
    }
    void ArmKit()
    {
        Use(kit.Id);
        Check(client.WaitFor(() => Said("Click a weapon, armour piece"), 3), "using the kit arms it for a pack click");
    }
    var testItems = new List<ulong>();
    for (var n = 0; n < 2; n++)
    {
        Say("@item 47000FDC"); client.WaitFor(() => Said("is put in your backpack"), 3);
        testItems.Add(Read().Items.Last(i => i.Entity == 0x47000FDC && i.CraftedRecipe == 0).Id);
    }
    SelectPackItem(testItems[0]); client.Collect(0.2);
    ArmKit();
    Check(testItems.All(item => Read().Items.Any(i => i.Id == item)), "arming the kit leaves previously selected gear intact");
    var protectedItem = Read().Items.First(i => i.Bonded && i.Id != kit.Id);
    state = PackState(); SelectPackItem(protectedItem.Id);
    Check(client.WaitFor(() => Said(protectedItem.Equipped == 0 ? "cannot be salvaged" : "Take off your"), 3) && PackState() == state,
        "a protected item is refused without changing the pack");
    var wood = world.Crafting.Materials.Values.Single(i => i.Name == "Wood").Entity;
    long WoodInPack() => Read().Items.Where(i => i.Entity == wood).Sum(i => (long)i.Quantity);
    var woodBefore = WoodInPack();
    foreach (var item in testItems)
    {
        client.Collect(0.2); ArmKit(); SelectPackItem(item);
        Check(client.WaitFor(() => Said("You salvage Leather Boots into 2 Wood"), 3) && Read().Items.All(i => i.Id != item),
            "one click salvages the targeted item while the kit is armed");
    }
    Check(WoodInPack() == woodBefore + 4 && Read().Items.Single(GameServer.IsSalvagingKit) is { Quantity: 1, Bonded: true } savedKit && savedKit.Id == kit.Id,
        "the same attuned kit salvages two items, returns every material, and is available again");
    Say("@die"); client.WaitFor(() => Said("You have died"), 3); state = PackState();
    Say("@craft 33"); Check(client.WaitFor(() => Said("must be alive"), 3) && PackState() == state, "dead characters cannot craft or consume inputs");
    ScriptLibrary.Audit(client.Transcript.Concat(friend.Transcript), args[1], Check);
    client.LeaveWorld(); friend.LeaveWorld(); client.Collect(0.5); friend.Collect(0.5); client.Logoff(); friend.Logoff();
    server.StandardInput.WriteLine("reset Artisan confirm"); server.StandardInput.Flush();
    var resetDeadline = DateTime.UtcNow.AddSeconds(3);
    while (Read().CraftProgress.Count > 0 && DateTime.UtcNow < resetDeadline) Thread.Sleep(100);
    Check(Read().CraftProgress.Count == 0 && Read().KnownRecipes.Count == 0 && Read().CraftReadyAt == default,
        "the host's character reset clears mastery, recipe unlocks and crafting cooldowns");
    server.StandardInput.WriteLine("stop"); server.StandardInput.Flush();
    Check(server.WaitForExit(5000) && server.ExitCode == 0, "the crafting world stops cleanly");
}
finally
{
    if (!server.HasExited) { server.Kill(); server.WaitForExit(); }
    File.WriteAllText(Path.Combine(scratch, "server.stdout.log"), stdout.GetAwaiter().GetResult());
    File.WriteAllText(Path.Combine(scratch, "server.stderr.log"), stderr.GetAwaiter().GetResult());
    Console.WriteLine($"Crafting evidence: {scratch}");
}
Check(stderr.Result.Length == 0 && !stdout.Result.Contains("WARNING") && !stdout.Result.Contains("Error while serving"), "crafting produces no server warnings or errors");
Check(ReplayClient.CrashRisks.Count == 0, "nothing the 2002 game would crash on was sent" + string.Concat(ReplayClient.CrashRisks.Distinct().Select(r => $"; {r}")));
Console.WriteLine(failures == 0 ? "ALL CRAFTING REPLAY CHECKS PASSED" : $"{failures} FAILED");
return failures;
