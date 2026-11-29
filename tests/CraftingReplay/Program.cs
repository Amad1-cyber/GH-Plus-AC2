using System.Diagnostics;
using System.Text.Json;
using AC2RE.Definitions;
using GameplayReplay;
using MODAC2.Server;

if (args.Length < 2) { Console.WriteLine("Usage: CraftingReplay <server.exe> <game directory> [port]"); return 2; }
var port = args.Length > 2 ? int.Parse(args[2]) : 29940;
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
    Say("@crafting"); Check(client.WaitFor(() => Said("343 recipes"), 3), "crafting lists the recovered supported recipes");
    Say("@craft 33"); Check(client.WaitFor(() => Said("nearby vendor"), 3), "crafting away from a workbench is refused");
    Say("@goto Harald the Trader"); Check(client.WaitFor(() => Said("You travel to Harald the Trader"), 3), "the crafter reaches Harald");
    client.Collect(5.2); OpenShop();
    var before = PackState();
    Say("@craft 33");
    Check(client.WaitFor(() => Said("requires level 5"), 3) && PackState() == before, "a level refusal spends no ingredients");
    Say($"@xp {PlayerProgression.ForNumber(5).Experience}"); client.WaitFor(() => Said("You reached level 5"), 3);
    Say("@craft 33"); Check(client.WaitFor(() => Said("15 more Iron"), 3) && PackState() == before, "missing ingredients are named and leave the pack unchanged");
    Say("@craft 34"); Check(client.WaitFor(() => Said("recipe is locked"), 3), "Quality boots cannot be made before Basic mastery");
    Say("@material Iron 40");
    Check(client.WaitFor(() => Said("need 40 gold"), 3) && Read().Gold == 0, "material purchase refuses insufficient gold");
    Say("@gold 10000"); client.WaitFor(() => Said("gold"), 3);
    Buy("Iron", 40);
    Check(Read().Gold == 9960 && Read().Items.Single(i => i.Entity == 0x470010F3).Quantity == 40,
        "the purchase charges every unit and saves one stack of 40");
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
    Check(WireQuantity(client.Inbox, raw.Id) == 40, "the native item description carries quantity 40 in its existing quantity field");
    var state = PackState(); var gold = Read().Gold;
    foreach (var invalid in new[] { "0", "-1", "501", "4294967295" })
    {
        Say("@material Iron " + invalid); client.WaitFor(() => Said("Use @material"), 3);
        Check(PackState() == state && Read().Gold == gold, $"invalid purchase quantity {invalid} changes no items or gold");
    }
    Say("@craft 33");
    Check(client.WaitFor(() => Said("Crafted Leather Boots (Basic)"), 3), "the recovered Basic boots recipe crafts successfully");
    Check(Read().Items.Single(i => i.Entity == 0x470010F3).Quantity == 25 && Read().CraftProgress.GetValueOrDefault(33u) == 1,
        "crafting consumes exactly 15 units and saves practice separately from combat skills");
    var made = Read().Items.Single(i => i.CraftedRecipe == 33);
    Check(made.Entity == 0x47000FDC && made.CraftQuality == 1 && made.CraftedBy == "Artisan", "the native boots retain their recipe, maker and quality bonus");
    state = PackState(); Say("@craft 33");
    Check(client.WaitFor(() => Said("Wait a moment"), 3) && PackState() == state, "rapid repeated crafting cannot consume another batch");
    client.Collect(2.2); Say("@craft 33"); client.WaitFor(() => Said("Crafted Leather Boots (Basic)"), 3);
    client.Collect(2.2); state = PackState(); Say("@craft 33");
    Check(client.WaitFor(() => Said("5 more Iron"), 3) && PackState() == state, "a partly funded attempt consumes none of its available 10 units");
    Buy("Iron", 35);
    Check(Read().Items.Single(i => i.Entity == 0x470010F3).Quantity == 45, "buying more materials merges into the existing stack");
    for (var n = 0; n < 3; n++) { client.Collect(2.2); Say("@craft 33"); Check(client.WaitFor(() => Said("Crafted Leather Boots (Basic)"), 3), "another successful craft advances practice"); }
    Check(client.WaitFor(() => Said("You mastered Leather Boots (Basic)"), 3) && Read().CraftProgress.GetValueOrDefault(33u) == 5 && Read().KnownRecipes.Contains(34),
        "five successful crafts master Basic boots and unlock the successor named by the native grant action");
    Check(!Read().Items.Any(i => i.Entity == 0x470010F3), "an exactly consumed material stack leaves no zero-quantity item");
    Buy("Iron", 27); Buy("Stone", 27);
    var consumed = Read().Items.Where(i => i.Entity is 0x470010F3 or 0x470010F4).Select(i => i.Id).ToHashSet();
    client.Collect(2.2); Say("@craft 34");
    Check(client.WaitFor(() => Said("Crafted Leather Boots (Quality)"), 3), "the unlocked Quality recipe consumes both materials");
    Check(!Read().Items.Any(i => i.Entity is 0x470010F3 or 0x470010F4), "all of both 27-unit inputs were consumed");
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
    Buy("Iron", 108); Buy("Stone", 108);
    for (var n = 0; n < 4; n++) { client.Collect(2.2); Say("@craft 34"); Check(client.WaitFor(() => Said("Crafted Leather Boots (Quality)"), 3), "Quality practice advances toward its next native grant"); }
    Check(Read().KnownRecipes.Contains(38), "Quality mastery unlocks Reinforced Boots (Basic) from the installed grant action");
    Buy("Iron", 200); Buy("Stone", 200);
    for (var n = 0; n < 5; n++) { client.Collect(2.2); Say("@craft 38"); Check(client.WaitFor(() => Said("Crafted Reinforced Boots (Basic)"), 3), "Reinforced practice advances toward the paid recipe"); }
    Check(Read().KnownRecipes.Contains(40), "Reinforced mastery unlocks its native Quality successor");
    Say($"@xp {PlayerProgression.ForNumber(10).Experience}"); client.WaitFor(() => Read().Level >= 10, 3);
    Buy("Iron", 52); Buy("Stone", 52); client.Collect(2.2);
    state = PackState(); gold = Read().Gold; Say("@craft 40");
    Check(client.WaitFor(() => Said("10 more Silver"), 3) && PackState() == state && Read().Gold == gold,
        "a missing rare ingredient spends neither the earlier reserved materials nor the recipe's gold");
    Buy("Silver", 10); gold = Read().Gold;
    Say("@craft 40");
    Check(client.WaitFor(() => Said("Crafted Reinforced Boots (Quality)"), 3) && Read().Gold == gold - 300 &&
        !Read().Items.Any(i => i.Entity is 0x470010F3 or 0x470010F4 or 0x470010FE),
        "the paid recipe spends its native 300 gold and all three exact material inputs");
    Buy("Iron", 24); client.Collect(2.2); Say("@craft 127");
    Check(client.WaitFor(() => Said("Crafted"), 3) && Read().Items.Any(i => i.CraftedRecipe == 127 && i.Entity == 0x47000F0F),
        "the recovered Peasant Sword recipe produces its native weapon");
    var sword = Read().Items.Single(i => i.CraftedRecipe == 127);
    Use(sword.Id); Check(client.WaitFor(() => Wire.EquipmentReplies(client.Inbox).Any(e => e.Error == 0), 3), "a crafted weapon can be equipped");
    var victim = world.Actors.Values.First(a => a.IsCreature && OutdoorGrid.IsOutdoor(a.At.Cell) && a.Maximum is >= 50 and <= 100 && a.Level <= 3);
    Say("@crit never"); client.Collect(0.3);
    client.SendPosition(victim.At.Cell, victim.At.X + 1, victim.At.Y, victim.At.Z); client.Collect(1.5); client.Drain();
    var expectedDamage = Math.Min(victim.Maximum, 8 + Read().Level * 2 + 1);
    client.Script(Wire.EnterCombatRequest, Wire.Identity(victim.Id));
    Check(client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.Contains($"You hit {victim.Name} for {expectedDamage} damage")), 12),
        $"a crafted weapon adds its one-point quality bonus to an actual combat blow ({expectedDamage})");
    client.Script(Wire.LeaveCombatRequest, []); Say("@goto Harald the Trader");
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
    Say("@recipe 34"); Check(client.WaitFor(() => Said("27 Iron; 27 Stone"), 3), "recipe advice names the recovered ingredient quantities");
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
    Check(Read("Apprentice").Items.Any(i => i.CraftedRecipe == 33 && i.CraftQuality == 1 && i.CraftedBy == "Artisan"),
        "crafted equipment trading preserves its maker, recipe and quality");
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
    while (Read("Apprentice").Items.Count(i => i.Equipped == 0) < 42)
    {
        FriendSay("@item 47000FDC");
        if (!friend.WaitFor(() => FriendSaid("put in your backpack"), 3)) throw new InvalidOperationException("Could not fill scratch backpack.");
    }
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
        Read("Apprentice").Items.Count(i => i.Equipped == 0) == 42 && Read("Apprentice").Items.Single(i => i.Entity == 0x470010F3).Quantity == 1,
        "one free output slot permits the craft while preserving the unused material unit");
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
Console.WriteLine(failures == 0 ? "ALL CRAFTING REPLAY CHECKS PASSED" : $"{failures} FAILED");
return failures;
