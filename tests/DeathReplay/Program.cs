using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using AC2RE.Definitions;
using GameplayReplay;
using MODAC2.Server;

if (args.Length < 2) { Console.WriteLine("Usage: DeathReplay <server.exe> <game folder> [port]"); return 2; }
var port = args.Length > 2 ? int.Parse(args[2]) : 29520;
var scratch = Path.Combine(Path.GetTempPath(), "modac2-death-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(scratch);
var data = Path.Combine(scratch, "characters.json");
LiveWorld.SetNow(new DateTime(2026, 11, 1, 12, 0, 0));
var world = WorldPopulation.Load(args[1]);
var start = Appearance.Find(SpeciesType.Human, SexType.Male)!.Start;
var sword = world.ItemTemplates[0x470007EE];
var gear = new SavedItem { Id = 0x8180000000000101, Entity = sword.Entity, Visual = sword.Visual, Mask = sword.Mask,
    Hand = sword.Hand, Name = "Recovery Blade", Equipped = 0x40, Authored = true, ArmourOverride = 3, ExperienceBonus = 5 };
gear.TakeDefinitionFrom(sword);
var hero = new SavedCharacter { Id = new InstanceId(InstanceId.IdType.Player, 1).id, Name = "Deathwalker", Account = ReplayClient.Account,
    Species = SpeciesType.Human, Sex = SexType.Male, Class = ClassType.Warrior, Implement = 2, Level = 20, Gold = 2000,
    MaxHealth = 620, Health = 620, MaxVigor = 670, Vigor = 670, Position = start, Binding = start,
    Skills = new() { [0x343] = 1 }, Items = [gear], StarterGearGranted = true };
// A character made before attunement (0.4.53): its starting weapon, a plain copy saved without the flag, and the Hollow Crown.
var starterWeapon = world.Weapons[SpeciesType.Human].First();
var keptWeapon = new SavedItem { Id = 0x8180000000000201, Entity = starterWeapon.Entity, Visual = starterWeapon.Visual, Implement = starterWeapon.Implement,
    Mask = starterWeapon.Mask, Hand = starterWeapon.Hand, Name = starterWeapon.Name, CombatMode = starterWeapon.CombatMode, Equipped = 0x40 };
keptWeapon.TakeDefinitionFrom(starterWeapon);
var crownTemplate = world.ItemTemplates.GetValueOrDefault(0x470011B8u);
var attunedItems = new List<SavedItem> { keptWeapon };
if (crownTemplate is not null)
{
    var crown = new SavedItem { Id = 0x8180000000000202, Entity = crownTemplate.Entity, Visual = crownTemplate.Visual, Mask = crownTemplate.Mask,
        Hand = crownTemplate.Hand, Name = "Hollow Crown", Authored = true, Equipped = 0x1, ExperienceBonus = 5 };
    crown.TakeDefinitionFrom(crownTemplate);
    attunedItems.Add(crown);
}
var attuned = new SavedCharacter { Id = new InstanceId(InstanceId.IdType.Player, 2).id, Name = "Attunedone", Account = ReplayClient.Account,
    Species = SpeciesType.Human, Sex = SexType.Male, Class = ClassType.Warrior, Implement = starterWeapon.Implement, Level = 5,
    MaxHealth = 300, Health = 300, MaxVigor = 300, Vigor = 300, Position = start, Binding = start,
    Skills = new() { [0x343] = 1 }, Items = attunedItems, StarterGearGranted = true };
// A character carrying two Death Sigils as one stack (Quantity 2; a bought sigil is an item of its own): each death spends one of it.
var sigilTemplate = world.ItemTemplates.Values.First(t => t.Entity == VaultGlyphs.GlyphEntity);
var stackBlade = new SavedItem { Id = 0x8180000000000301, Entity = sword.Entity, Visual = sword.Visual, Mask = sword.Mask,
    Hand = sword.Hand, Name = "Stack Blade", Equipped = 0x40, Authored = true };
stackBlade.TakeDefinitionFrom(sword);
var stackedSigil = new SavedItem { Id = 0x8180000000000302, Entity = sigilTemplate.Entity, Visual = sigilTemplate.Visual, Mask = 0, Hand = 1,
    Name = "Death Sigil", Authored = true, Quantity = 2, Text = "Carry this sigil in your pack. One is consumed on death, preserving your equipment and vitae." };
stackedSigil.TakeDefinitionFrom(sigilTemplate);
var keeper = new SavedCharacter { Id = new InstanceId(InstanceId.IdType.Player, 3).id, Name = "Sigilkeeper", Account = ReplayClient.Account,
    Species = SpeciesType.Human, Sex = SexType.Male, Class = ClassType.Warrior, Implement = 2, Level = 10,
    MaxHealth = 300, Health = 300, MaxVigor = 300, Vigor = 300, Position = start, Binding = start,
    Skills = new() { [0x343] = 1 }, Items = [stackBlade, stackedSigil], StarterGearGranted = true };
File.WriteAllText(data, JsonSerializer.Serialize(new[] { hero, attuned, keeper }));
SavedCharacter Saved() => SavedNamed(hero.Name);
SavedCharacter SavedNamed(string name) => JsonSerializer.Deserialize<SavedCharacter[]>(File.ReadAllText(data))!.Single(c => c.Name == name);
var failures = 0;
void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
Process? process = null; Task<string>? output = null, errors = null; var run = 0;
void Start()
{
    process = new Process { StartInfo = new ProcessStartInfo(Path.GetFullPath(args[0])) { UseShellExecute = false, CreateNoWindow = true,
        RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true } };
    foreach (var arg in new[] { "--port", port.ToString(), "--dats", args[1], "--data", data, "--dev", "--movecheck", "log", "--live-now", "2026-11-01 12:00" }) process.StartInfo.ArgumentList.Add(arg);
    process.Start(); output = process.StandardOutput.ReadToEndAsync(); errors = process.StandardError.ReadToEndAsync();
    var until = DateTime.UtcNow.AddSeconds(30);
    while (!process.HasExited && !System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(p => p.Port == port + 1) && DateTime.UtcNow < until) Thread.Sleep(100);
}
void Stop()
{
    if (process is null) return;
    if (!process.HasExited) { process.StandardInput.WriteLine("stop"); process.StandardInput.Flush(); if (!process.WaitForExit(5000)) process.Kill(); }
    process.WaitForExit();
    var log = output!.GetAwaiter().GetResult(); var err = errors!.GetAwaiter().GetResult();
    File.WriteAllText(Path.Combine(scratch, $"server-{++run}.log"), log + err);
    Check(process.ExitCode == 0 && !log.Contains("WARNING") && err.Length == 0, "death-recovery server stops without errors");
    process.Dispose(); process = null;
}
ReplayClient Login()
{
    var client = new ReplayClient(port);
    Check(client.Connect() is null && client.EnterWorld(new InstanceId(hero.Id)), "death-recovery character enters the world");
    client.SceneRenderingComplete(); client.Collect(1.3); return client;
}
void Say(ReplayClient client, string text) { client.Drain(); client.Script(Wire.SayRequest, Wire.Text(text)); }
bool Said(ReplayClient client, string text) => Wire.Chats(client.Inbox).Any(t => t.Contains(text, StringComparison.OrdinalIgnoreCase));
void Approach(ReplayClient client, Placement at) { client.SendPosition(at.Cell, at.X, at.Y, at.Z, exactCell: true); client.Collect(1.4); client.Drain(); }
try
{
    Start();
    using (var client = Login())
    {
        Say(client, "@die"); Check(client.WaitFor(() => Said(client, "worn item(s) remain"), 3), "death announces a recoverable equipment corpse");
        var dead = Saved();
        Check(dead.Items.Count == 0 && dead.DeathCorpses.Count == 1 && dead.DeathCorpses[0].Items.Single().Name == "Recovery Blade" && dead.Gold == 2000,
            "death atomically moves worn gear to a saved corpse and preserves pyreal");
        var corpse = dead.DeathCorpses.Single();
        client.Script(Wire.UseRequest, Wire.UseObject(corpse.Id, hero.Id));
        Check(client.WaitFor(() => Said(client, "must be alive"), 3), "dead players cannot take their corpse contents");
        client.LeaveWorld(); client.Collect(0.4); client.Logoff();
    }
    Stop(); Start();
    using (var client = Login())
    {
        Check(Saved().DeathCorpses.Single().Items.Single().Name == "Recovery Blade", "unclaimed death equipment survives a server restart");
        Say(client, "@resurrect"); Check(client.WaitFor(() => Wire.PositionsOf(client.Inbox, hero.Id).Any(), 3), "resurrection still returns the owner to its binding");
        client.SceneRenderingComplete(); client.Collect(5.2);
        // Your 30 November report, "the game crashed after defeat near Lost Wish vault": an @tp a few seconds after Resurrect, once
        // the death corpse had left the view, closed that corpse's loot window (it held the player's gear), and the game crashed on
        // the gone corpse (ac2client.exe+0x3F72D). Away until the corpse leaves the view, then home: no loot window call names it
        // while the game does not have it (ReplayClient.CrashRisks checks every message of the run as well).
        var fallen = Saved().DeathCorpses.Single();
        File.WriteAllText(Path.Combine(scratch, "teleporters.json"), JsonSerializer.Serialize(new[] { $"{ReplayClient.Account}/*" }));
        Say(client, "@tp 30.5N 5.6W");
        Check(client.WaitFor(() => Said(client, "You teleport to 30.5N, 5.6W,"), 5), "the owner teleports far from its corpse");
        client.SceneRenderingComplete();
        Check(client.WaitFor(() => Wire.DestroyedIds(client.Inbox).Contains(fallen.Id), 10), "the corpse leaves the game's view a few seconds later");
        var goneAt = client.Transcript.Count;
        Say(client, "@tp home");
        bool Shown(byte[] p) => p.Length >= 12 && BitConverter.ToUInt32(p, 0) == Wire.CreateObject && BitConverter.ToUInt64(p, 4) == fallen.Id;
        Check(client.WaitFor(() => client.Transcript.Skip(goneAt).Any(Shown), 5), "teleporting home shows the corpse again");
        var whileGone = client.Transcript.Skip(goneAt).TakeWhile(p => !Shown(p)).ToList();
        Check(!whileGone.Any(p => p.Length >= 24 && BitConverter.ToUInt32(p, 0) == 0x10066 && BitConverter.ToUInt32(p, 4) is Wire.ClosedLootCall or Wire.OpenedLootCall &&
                                  BitConverter.ToUInt64(p, p.Length - 8) == fallen.Id),
            $"no loot window call names the corpse while the game does not have it ({whileGone.Count} message(s) before it is shown again)");
        Check(ReplayClient.CrashRisks.Count == 0, "nothing the 2002 game would crash on was sent" + string.Concat(ReplayClient.CrashRisks.Select(r => $"; {r}")));
        client.SceneRenderingComplete(); client.Collect(1.3);
        var corpse = Saved().DeathCorpses.Single(); Approach(client, corpse.Position);
        client.Script(Wire.UseRequest, Wire.UseObject(corpse.Id, hero.Id));
        Check(client.WaitFor(() => Wire.Calls(client.Inbox).Any(c => c.Function == Wire.OpenedLootCall), 3), "the restored corpse opens through the native loot window");
        var item = corpse.Items.Single(); client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(item.Id, hero.Id));
        Check(client.WaitFor(() => Said(client, "Loot collected."), 3), "worn equipment is recovered by the real double-click pickup request");
        var recovered = Saved();
        Check(recovered.DeathCorpses.Count == 0 && recovered.Items.Single().Name == "Recovery Blade" && recovered.Items.Single().ExperienceBonus == 5 && recovered.Items.Single().ArmourOverride == 3,
            "recovery removes the corpse and preserves unique equipment properties exactly once");
        client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(item.Id, hero.Id));
        Check(client.WaitFor(() => Said(client, "no longer available"), 3) && Saved().Items.Count == 1, "a repeated recovery request cannot duplicate the item");
        // Build 220 (your crash at 13:41 on 5 December, ac2client.exe+0x3F72D after looting four items from a gang of Cutter Beetles): the
        // game queues double-clicks while busy and sends them late, and a use answered by name for an object it has freed crashes it. The
        // corpse's copy of a taken item stays 30 s (1.0.4 to 1.0.6: 3 s), the emptied corpse goes after it, and a use that comes after
        // the copy is gone is not answered by name.
        Check(client.WaitFor(() => Wire.ItemUses(client.Inbox).Any(u => u.WellFormed && u.Item == item.Id), 3) &&
              !Wire.DestroyedIds(client.Inbox).Contains(item.Id),
            "the late click is answered by name, with the item still in the game");
        var mark = client.Transcript.Count;
        var copyKept = DateTime.UtcNow;
        bool GoneSince(ulong id) => client.Transcript.Skip(mark).Any(p => p.Length >= 12 && BitConverter.ToUInt32(p, 0) == Wire.DestroyObject && BitConverter.ToUInt64(p, 4) == id);
        while (!GoneSince(corpse.Id) && DateTime.UtcNow < copyKept.AddSeconds(45))
        { client.Collect(2); client.SendPosition(corpse.Position.Cell, corpse.Position.X, corpse.Position.Y, corpse.Position.Z, exactCell: true); }
        var sinceTake = client.Transcript.Skip(mark).ToList();
        int GoneAt(ulong id) => sinceTake.FindIndex(p => p.Length >= 12 && BitConverter.ToUInt32(p, 0) == Wire.DestroyObject && BitConverter.ToUInt64(p, 4) == id);
        var waited = (DateTime.UtcNow - copyKept).TotalSeconds;
        Check(GoneAt(item.Id) >= 0 && GoneAt(corpse.Id) > GoneAt(item.Id) && waited >= 20,
            $"the item's corpse copy goes about 30 s after the take, and its emptied corpse after it ({waited:0} s; messages {GoneAt(item.Id)}, {GoneAt(corpse.Id)})");
        client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(item.Id, hero.Id));
        Check(client.WaitFor(() => Said(client, "no longer available"), 3) && !Wire.ItemUses(client.Inbox).Any(u => u.Item == item.Id) && Saved().Items.Count == 1,
            "a use that comes after the copy is gone is refused without naming it");
        Check(ReplayClient.CrashRisks.Count == 0, "nothing the 2002 game would crash on was sent" + string.Concat(ReplayClient.CrashRisks.Select(r => $"; {r}")));
        var owned = recovered.Items.Single(); client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(owned.Id, hero.Id));
        Check(client.WaitFor(() => Said(client, "Equipped"), 3), "recovered equipment can be worn again");
        var vendor = world.Actors.Values.First(a => a.IsNpc && a.Name == "Human Weapon Vendor");
        Approach(client, vendor.At); client.Collect(5.2); client.Script(Wire.UseRequest, Wire.UseObject(vendor.Id, hero.Id)); client.Collect(0.5);
        var selected = 0; var pageFound = 0;
        for (var page = 1; page <= 20 && selected == 0; page++)
        {
            Say(client, "@shop " + page); client.Collect(0.3);
            var text = string.Join(" ", Wire.Chats(client.Inbox));
            var match = Regex.Match(text, @"(\d+)\. Death Sigil");
            if (match.Success) { selected = int.Parse(match.Groups[1].Value); pageFound = page; Check(text.Contains("50 in stock"), "vendors stock 50 Death Sigils"); }
        }
        Check(selected > 0, "the sigil is offered in an actual vendor's shop");
        Say(client, "@buy " + selected);
        Check(client.WaitFor(() => Said(client, "Bought Death Sigil for 30"), 3) && Saved().Gold == 1970, "a Death Sigil costs exactly 30 pyreal");
        Say(client, "@shop " + pageFound); Check(client.WaitFor(() => Said(client, "49 in stock"), 3), "buying decrements the vendor's finite stock");
        var penalty = Saved().VitaePenalty; Say(client, "@die");
        Check(client.WaitFor(() => Said(client, "equipment and vitae are protected"), 3), "a carried Death Sigil protects the next death automatically");
        var protectedHero = Saved();
        Check(protectedHero.Items.Count == 1 && protectedHero.Items[0].Equipped == 0x40 && protectedHero.DeathCorpses.Count == 0 && protectedHero.VitaePenalty == penalty,
            "exactly one sigil is consumed; equipment and vitae remain, with no duplicate corpse");

        // Kingsland's consumables (0.4.45): sold by the same vendor, used by double-click, each kind with its own wait.
        Say(client, "@resurrect"); client.WaitFor(() => Saved().Health > 0, 3); client.Collect(5.2);
        // Resurrect unlocks the interface and releases movement before updating the inventory. Relocation can send its own
        // movement release before the unlock, and arrival can send another after the inventory update.
        var revival = Wire.Calls(client.Inbox).ToList();
        static bool ClearsFlag(Wire.Call call) => call.Args.Length == 8 &&
            BitConverter.ToUInt32(call.Args, 0) == 1 && BitConverter.ToUInt32(call.Args, 4) == 0;
        var unlockAt = revival.FindIndex(c => c.Function == Wire.DeathLockCall && ClearsFlag(c));
        var freedAt = revival.FindIndex(unlockAt + 1, c => c.Function == 0x82120021 && ClearsFlag(c));
        var removedAt = revival.FindIndex(c => c.Function == 0x820E0058);
        Check(unlockAt >= 0 && freedAt > unlockAt && removedAt > freedAt &&
              revival.Skip(unlockAt + 1).Take(removedAt - unlockAt - 1).Count(c => c.Function == 0x82120021) == 1,
            $"Resurrect unlocks the interface, releases movement, then removes the consumed sigil (calls at {unlockAt}, {freedAt}, {removedAt})");
        Approach(client, vendor.At); client.Collect(1.2); client.Script(Wire.UseRequest, Wire.UseObject(vendor.Id, hero.Id)); client.Collect(0.5);
        int Offer(string name)
        {
            for (var page = 1; page <= 20; page++)
            {
                Say(client, "@shop " + page); client.Collect(0.3);
                var found = Regex.Match(string.Join(" ", Wire.Chats(client.Inbox)), @"(\d+)\. " + Regex.Escape(name) + @"\b");
                if (found.Success) return int.Parse(found.Groups[1].Value);
            }
            return 0;
        }
        var draughtOffer = Offer("Minor Healing Draught"); var rationOffer = Offer("Traveller's Ration");
        Check(draughtOffer > 0 && rationOffer > 0, "an actual vendor sells Kingsland's consumables (a healing draught and a ration)");
        var goldBefore = Saved().Gold;
        Say(client, "@buy " + draughtOffer); client.WaitFor(() => Said(client, "Bought Minor Healing Draught"), 3);
        Say(client, "@buy " + draughtOffer); client.WaitFor(() => Said(client, "Bought Minor Healing Draught"), 3);
        Say(client, "@buy " + rationOffer);
        Check(client.WaitFor(() => Said(client, "Bought Traveller's Ration"), 3) && Saved().Gold == goldBefore - 12 - 12 - 6 &&
              Saved().Items.Count(i => i.Name == "Minor Healing Draught") == 2 && Saved().Items.Count(i => i.Name == "Traveller's Ration") == 1,
            "two draughts (12 pyreal each) and a ration (6) are bought and carried");
        var draughts = Saved().Items.Where(i => i.Name == "Minor Healing Draught").ToArray();
        client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(draughts[0].Id, hero.Id));
        Check(client.WaitFor(() => Said(client, "already full"), 3) && Saved().Items.Count(i => i.Name == "Minor Healing Draught") == 2,
            "at full health a draught is refused and kept");
        // On Kingsland's curve (0.4.59) at the hero's level 20: the game's 60 is 12 points of its 122, a draught's 40 is 8.
        var hurt = KingslandScale.Health(60, hero.Level); var draught = KingslandScale.Health(40, hero.Level);
        Say(client, $"@hurt {hurt}"); client.WaitFor(() => Said(client, "You lose health"), 3);
        Thread.Sleep(300); // the server ignores a repeated use of one item within 0.1 s (the real client's duplicates): the first use above was moments ago
        client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(draughts[0].Id, hero.Id));
        // 12 lost, 8 back (a rest tick may fall in between); the use saves at once.
        Check(client.WaitFor(() => Said(client, $"You recover {draught} health"), 3) && Saved() is var healed &&
              healed.HealthCap - healed.Health <= hurt - draught && healed.HealthCap - healed.Health + 2 >= hurt - draught &&
              healed.Items.Count(i => i.Name == "Minor Healing Draught") == 1, $"a draught restores its 40 health ({draught} at level 20) at once and is used up" +
              $" (told: {string.Join(" | ", Wire.Chats(client.Inbox).TakeLast(4))}; health {Saved().Health} of {Saved().HealthCap})");
        client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(draughts[1].Id, hero.Id));
        Check(client.WaitFor(() => Said(client, "before using another health draught"), 3) && Saved().Items.Count(i => i.Name == "Minor Healing Draught") == 1,
            "a second draught at once waits for the first's cooldown, and is kept");
        var ration = Saved().Items.Single(i => i.Name == "Traveller's Ration"); var beforeMeal = Saved().Health;
        client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(ration.Id, hero.Id));
        Check(client.WaitFor(() => Said(client, "You eat Traveller's Ration"), 3) && !Saved().Items.Any(i => i.Name == "Traveller's Ration"),
            "a ration is eaten and used up");
        // A few points short of full: the meal (the game's 6 every 2 s) with ordinary rest (2) fills it within about 6 s, saved
        // every 5 s; rest alone would take 20 s.
        Check(Saved() is var fed && fed.HealthCap - fed.Health <= hurt - draught && client.WaitFor(() => Saved() is var s && s.Health == s.HealthCap, 11.5),
            "the meal restores health over the next seconds, faster than resting alone");
        // ---- Death Sigils (the checklist's "sigil purchase, stock depletion, exactly one consumed per death, multiple sigils/stacks,
        // protection after relogging and correct native inventory refresh"): two carried through a relog, two deaths, one each; then
        // the vendor's stock bought out. ----
        {
            int SigilCount() => Saved().Items.Where(DeathSigilOf).Sum(i => (int)i.Quantity);
            static bool DeathSigilOf(SavedItem i) => i.Authored && i.Name == "Death Sigil" && i.Equipped == 0;
            uint? Stock()
            {
                for (var page = 1; page <= 20; page++)
                {
                    Say(client, "@shop " + page); client.Collect(0.3);
                    var found = Regex.Match(string.Join(" ", Wire.Chats(client.Inbox)), @"\d+\. Death Sigil [^|(]*\((\d+) in stock");
                    if (found.Success) return uint.Parse(found.Groups[1].Value);
                }
                return null;
            }
            Approach(client, vendor.At); client.Collect(1.2); client.Script(Wire.UseRequest, Wire.UseObject(vendor.Id, hero.Id)); client.Collect(0.5);
            var sigilOffer = Offer("Death Sigil"); var stockBefore = Stock() ?? 0; var sigilsBefore = SigilCount(); var goldBeforeSigils = Saved().Gold;
            client.Drain();
            Say(client, "@buy " + sigilOffer); client.WaitFor(() => Said(client, "Bought Death Sigil"), 3);
            Say(client, "@buy " + sigilOffer); client.WaitFor(() => Said(client, "Bought Death Sigil"), 3);
            Check(SigilCount() == sigilsBefore + 2 && Saved().Gold == goldBeforeSigils - 60 && Stock() == stockBefore - 2,
                $"two more Death Sigils are bought (30 pyreal each) and the vendor's stock falls by two ({stockBefore} -> {stockBefore - 2})");
            // A relog: both are still carried, and both still protect.
            client.Drain(); client.LeaveWorld(); client.WaitFor(() => client.Has(0x10027), 3); client.Collect(0.5); client.Drain();
            Check(client.EnterWorld(new InstanceId(hero.Id)), "the hero relogs with the sigils");
            client.SceneRenderingComplete(); client.Collect(2.0);
            Check(SigilCount() == sigilsBefore + 2, "after relogging, both sigils are still in the pack");
            for (var death = 1; death <= 2; death++)
            {
                var before = Saved(); var sigils = SigilCount();
                client.Drain(); Say(client, "@die");
                Check(client.WaitFor(() => Said(client, "A Death Sigil was consumed"), 3) && Saved() is var after &&
                      SigilCount() == sigils - 1 && after.DeathCorpses.Count == before.DeathCorpses.Count && after.VitaePenalty == before.VitaePenalty &&
                      after.Items.Count(i => i.Equipped != 0) == before.Items.Count(i => i.Equipped != 0),
                    $"death {death} after the relog consumes exactly one sigil ({sigils} -> {SigilCount()}); worn gear and vitae stay");
                client.Drain(); Say(client, "@resurrect"); client.WaitFor(() => Saved().Health > 0, 3); client.Collect(5.2);
                // The pack hears of the consumed one after the resurrection (0x820E0058 removal, or the stack's new count).
                Check(Wire.Calls(client.Inbox).Any(c => c.Function == 0x820E0058),
                    $"after death {death}, the resurrection tells the game's pack the spent sigil is gone (0x820E0058)");
            }
            Check(SigilCount() == sigilsBefore, "the two sigils bought for it were spent, one a death");
            // Stock depletion: the vendor's last sigils bought, then none.
            Approach(client, vendor.At); client.Collect(1.2); client.Script(Wire.UseRequest, Wire.UseObject(vendor.Id, hero.Id)); client.Collect(0.5);
            var left = Stock() ?? 0; Say(client, $"@gold {left * 30 + 100}"); client.Collect(0.3);
            var boughtOut = 0;
            for (var n = 0; n < left; n++)
            {
                Say(client, "@buy " + sigilOffer);
                if (client.WaitFor(() => Said(client, "Bought Death Sigil"), 3)) boughtOut++;
            }
            var goldOut = Saved().Gold; var packOut = Saved().Items.Count;
            Say(client, "@buy " + sigilOffer);
            Check(boughtOut == left && client.WaitFor(() => Said(client, "sold out"), 3) && Saved().Gold == goldOut && Saved().Items.Count == packOut && Stock() == 0,
                $"the vendor's remaining {left} sigils can be bought, then it is sold out and the next request takes nothing");
        }
        ScriptLibrary.Audit(client.Transcript, args[1], Check);
        client.LeaveWorld(); client.Collect(0.4); client.Logoff();
    }
    // 0.4.53 (your "the first 3 weapons started with, and the Hollow Crown, attuned, so they cannot drop on death; corpses even
    // with 0 loot must be able to show a square loot window"): an older character's starting weapon and Hollow Crown are attuned
    // when it enters, stay worn when it dies, and the death still leaves a corpse, which opens an empty loot window.
    using (var client = new ReplayClient(port))
    {
        Check(client.Connect() is null && client.EnterWorld(new InstanceId(attuned.Id)),
            $"a character wearing its starting weapon{(crownTemplate is null ? "" : " and the Hollow Crown")} enters the world");
        client.SceneRenderingComplete(); client.Collect(1.3);
        Check(SavedNamed(attuned.Name).Items.Count(i => i.Bonded) == attunedItems.Count, $"entering attunes them ({attunedItems.Count} item(s))");
        Say(client, "@die");
        Check(client.WaitFor(() => Said(client, "Your attuned equipment stays with you."), 3), "its death says its attuned equipment stays with it");
        var kept = SavedNamed(attuned.Name);
        Check(kept.Items.Count(i => i.Equipped != 0 && i.Bonded) == attunedItems.Count && kept.DeathCorpses.Count == 0,
            "the attuned equipment is still worn and saved, and no corpse holds it");
        Say(client, "@resurrect"); client.WaitFor(() => SavedNamed(attuned.Name).Health > 0, 3);
        client.SceneRenderingComplete(); client.Collect(5.2);
        Approach(client, start);
        var emptyCorpse = Wire.CreatedIds(client.Transcript, 0x8140).LastOrDefault(id => id >> 40 == 0x8140DD);
        Check(emptyCorpse != 0, "the death still leaves its corpse where it fell");
        client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(emptyCorpse, attuned.Id));
        var window = client.WaitFor(() => Wire.Calls(client.Inbox).Any(c => c.Function == Wire.OpenedLootCall), 3)
            ? Wire.TryReadOpenedLoot(Wire.Calls(client.Inbox).First(c => c.Function == Wire.OpenedLootCall).Args, out _) : null;
        Check(window is { } empty && empty.Container == emptyCorpse && empty.Items.Count == 0 && Said(client, "This corpse has no items left."),
            "using it opens its (empty) loot window");
        client.Drain(); client.Script(Wire.OpenLootRequest, Wire.Identity(emptyCorpse));
        Check(client.WaitFor(() => Wire.Calls(client.Inbox).Any(c => c.Function == Wire.OpenedLootCall), 3), "and so does the game's own open request");
        client.LeaveWorld(); client.Collect(0.4); client.Logoff();
    }
    // A stack of two Death Sigils (one item, Quantity 2): the first death spends one and the stack of one stays in the pack, sent
    // again after the resurrection; the second spends the last and the pack is told the stack is gone.
    using (var client = new ReplayClient(port))
    {
        Check(client.Connect() is null && client.EnterWorld(new InstanceId(keeper.Id)), "a character carrying a stack of two Death Sigils enters");
        client.SceneRenderingComplete(); client.Collect(1.3);
        SavedCharacter Keeper() => SavedNamed(keeper.Name);
        Check(Keeper().Items.Single(i => i.Id == stackedSigil.Id).Quantity == 2, "its pack holds the two sigils as one stack");
        Say(client, "@die");
        Check(client.WaitFor(() => Said(client, "A Death Sigil was consumed"), 3) && Keeper() is var once &&
              once.Items.SingleOrDefault(i => i.Id == stackedSigil.Id)?.Quantity == 1 && once.DeathCorpses.Count == 0 &&
              once.Items.Single(i => i.Id == stackBlade.Id).Equipped == 0x40,
            "the first death spends one sigil of the stack, which stays in the pack with one; the blade stays worn and no corpse takes it");
        Say(client, "@resurrect"); client.WaitFor(() => Keeper().Health > 0, 3); client.Collect(5.2);
        Check(Wire.CreatedIds(client.Inbox, 0x8180).Contains(stackedSigil.Id),
            "after the resurrection the game's pack is sent the stack of one again");
        Say(client, "@die");
        Check(client.WaitFor(() => Said(client, "A Death Sigil was consumed"), 3) && Keeper() is var twice &&
              !twice.Items.Any(i => i.Id == stackedSigil.Id) && twice.DeathCorpses.Count == 0 && twice.Items.Single(i => i.Id == stackBlade.Id).Equipped == 0x40,
            "the second death spends the last of the stack, and the stack leaves the pack");
        Say(client, "@resurrect"); client.WaitFor(() => Keeper().Health > 0, 3); client.Collect(5.2);
        Check(Wire.Calls(client.Inbox).Any(c => c.Function == 0x820E0058) && !Wire.CreatedIds(client.Inbox, 0x8180).Contains(stackedSigil.Id),
            "after the second resurrection the game's pack is told the stack is gone (0x820E0058), and it is not sent again");
        client.LeaveWorld(); client.Collect(0.4); client.Logoff();
    }
    Stop();
    // Restore an actual startup backup into a separate world, including unclaimed equipment.
    // The source world and backup must remain unchanged throughout the drill.
    var originalData = data;
    var originalBytes = File.ReadAllBytes(originalData);
    var corpseBackup = CharacterBackups.List(originalData).LastOrDefault(path =>
        JsonSerializer.Deserialize<SavedCharacter[]>(File.ReadAllText(path))!.Single(c => c.Name == hero.Name).DeathCorpses.Count == 1);
    Check(corpseBackup is not null, "a real server-start backup retains the unclaimed death corpse");
    if (corpseBackup is not null)
    {
        var backupBytes = File.ReadAllBytes(corpseBackup);
        var restoreTime = Stopwatch.StartNew();
        var restoredFolder = Path.Combine(scratch, "restored-world"); Directory.CreateDirectory(restoredFolder);
        data = Path.Combine(restoredFolder, "characters.json"); File.Copy(corpseBackup, data);
        Check(File.ReadAllBytes(data).AsSpan().SequenceEqual(backupBytes), "the separate world's initial save is byte-for-byte the chosen backup");
        Start();
        using (var client = Login())
        {
            var restored = Saved();
            Check(restored.Health == 0 && restored.Gold == 2000 && restored.DeathCorpses.Count == 1 && restored.DeathCorpses[0].Items.Single().Name == "Recovery Blade",
                "the restored world loads the character, money and unclaimed equipment instead of the later live state");
            Say(client, "@resurrect");
            Check(client.WaitFor(() => Wire.PositionsOf(client.Inbox, hero.Id).Any(), 3), "the restored character resurrects through the normal request");
            client.Collect(5.2); var corpse = Saved().DeathCorpses.Single(); Approach(client, corpse.Position);
            client.Script(Wire.UseRequest, Wire.UseObject(corpse.Id, hero.Id));
            Check(client.WaitFor(() => Wire.Calls(client.Inbox).Any(c => c.Function == Wire.OpenedLootCall), 3), "the restored corpse opens with the native loot message");
            client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(corpse.Items.Single().Id, hero.Id));
            Check(client.WaitFor(() => Said(client, "Loot collected."), 3) && Saved().DeathCorpses.Count == 0 &&
                Saved().Items.Single().ArmourOverride == 3 && Saved().Items.Single().ExperienceBonus == 5,
                "backup recovery preserves unique equipment properties and removes the corpse exactly once");
            ScriptLibrary.Audit(client.Transcript, args[1], Check);
            client.LeaveWorld(); client.Collect(.4); client.Logoff();
        }
        Stop();
        Check(File.ReadAllBytes(originalData).AsSpan().SequenceEqual(originalBytes) && File.ReadAllBytes(corpseBackup).AsSpan().SequenceEqual(backupBytes),
            "the recovery drill changes neither the source world nor its backup");
        Console.WriteLine($"RESTORE DRILL: {restoreTime.Elapsed.TotalSeconds:0.0} seconds, separate scratch world; replay verification only.");
    }
}
finally { Stop(); Console.WriteLine("Death replay evidence: " + scratch); }
Check(ReplayClient.CrashRisks.Count == 0, "in the whole run, nothing the 2002 game would crash on was sent" + string.Concat(ReplayClient.CrashRisks.Distinct().Select(r => $"; {r}")));
Console.WriteLine(failures == 0 ? "ALL DEATH REPLAY CHECKS PASSED" : $"{failures} FAILED");
return failures;
