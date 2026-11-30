using System.Diagnostics;
using System.Text.Json;
using AC2RE.Definitions;
using GameplayReplay;
using MODAC2.Server;

if (args.Length < 2) { Console.WriteLine("Usage: ContentReplay <server.exe> <game folder> [port]"); return 2; }
var port = args.Length > 2 ? int.Parse(args[2]) : 32940;
var scratch = Path.Combine(Path.GetTempPath(), "modac2-content-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(scratch);
var data = Path.Combine(scratch, "characters.json");
var failures = 0;
void Check(bool ok, string text) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {text}"); if (!ok) failures++; }
LiveWorld.SetNow(new DateTime(2026, 11, 1, 12, 0, 0));
var world = WorldPopulation.Load(args[1]); var appearance = Appearance.Find(SpeciesType.Human, SexType.Male)!;
var plans = JsonSerializer.Deserialize<CourierPlan[]>(File.ReadAllText(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[0]))!, "content", "couriers.json")),
    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
var bow = world.ItemTemplates.Values.First(i => i.Name == "Sapling Bow"); var iron = world.Crafting.Materials.Values.First(i => i.Name == "Iron");
var hero = new SavedCharacter { Id = new InstanceId(InstanceId.IdType.Player, 1).id, Account = ReplayClient.Account, Name = "Courier",
    Species = SpeciesType.Human, Sex = SexType.Male, Class = ClassType.Warrior, Level = 50, Experience = PlayerProgression.ForNumber(50).Experience,
    Health = 10000, MaxHealth = 10000, Vigor = 10000, MaxVigor = 10000, Position = appearance.Start, StarterGearGranted = true, NextItemSequence = 1000 };
hero.Items.Add(new SavedItem { Id = 0x8180000000000101, Entity = bow.Entity, Visual = bow.Visual, Name = bow.Name, Mask = bow.Mask,
    Hand = bow.Hand, Implement = bow.Implement, CombatMode = bow.CombatMode, Equipped = 0x40 });
for (var i = 0; i < 42; i++) hero.Items.Add(new SavedItem { Id = 0x8180000000001000UL + (uint)i, Entity = iron.Entity, Visual = iron.Visual, Name = iron.Name, Mask = 0 });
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
            Saved().Items.Single(i => i.Name == "Courier's Token").ExperienceBonus == 2 && Saved().Items.Count(i => i.Equipped == 0) == 42,
            "the complete route awards exactly 375 XP and one 2% token, reusing the parcel slot in a full pack");
        var paid = Saved().Experience; Use(c, Npc(plans[^1].Receiver));
        Check(Saved().Experience == paid && Saved().Items.Count(i => i.Name == "Courier's Token") == 1, "repeating the final hand-in cannot duplicate XP or the reward");
        Say(c, "@couriers"); Check(c.WaitFor(() => Wire.Chats(c.Inbox).Count(t => t.Contains("(complete)")) == 4, 3), "the route overview marks all four stages complete");
        var token = Saved().Items.Single(i => i.Name == "Courier's Token");
        c.Drain(); c.Script(Wire.UseRequest, Wire.UseObject(token.Id, hero.Id));
        Check(c.WaitFor(() => Said(c, "Equipped Courier's Token"), 3) && Saved().Items.Single(i => i.Id == token.Id).Equipped == 0x400,
            "the courier reward can actually be worn in the neck slot");
        var xp = Saved().Experience; Say(c, "@xp 100");
        Check(c.WaitFor(() => Said(c, "given 100 experience"), 3) && Saved().Experience - xp == 102, "the worn Courier's Token applies its advertised 2% experience bonus");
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
                if (position.Cell == 0) position = (BitConverter.ToUInt32(create, 32), BitConverter.ToSingle(create, 36), BitConverter.ToSingle(create, 40), BitConverter.ToSingle(create, 44));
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
        ScriptLibrary.Audit(c.Transcript, args[1], Check); Exit(c);
    }
    Stop();
}
finally { Stop(); Console.WriteLine("Content replay evidence: " + scratch); }
Console.WriteLine(failures == 0 ? "ALL NEW CONTENT CHECKS PASSED" : $"{failures} FAILED");
return failures == 0 ? 0 : 1;
