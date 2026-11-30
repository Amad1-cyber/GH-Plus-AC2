using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using AC2RE.Definitions;
using GameplayReplay;
using MODAC2.Server;

if (args.Length < 2) { Console.WriteLine("Usage: PlayerCombatReplay <server.exe> <game folder> [port]"); return 2; }
var port = args.Length > 2 ? int.Parse(args[2]) : 32140;
var scratch = Path.Combine(Path.GetTempPath(), "modac2-player-combat-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(scratch);
var data = Path.Combine(scratch, "characters.json");
var failures = 0;
void Check(bool ok, string text) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {text}"); if (!ok) failures++; }
LiveWorld.SetNow(new DateTime(2026, 11, 1, 12, 0, 0));
var world = WorldPopulation.Load(args[1]);
var appearance = Appearance.Find(SpeciesType.Human, SexType.Male)!;
var sword = world.ItemTemplates[0x470007EE];
var boots = world.Wearables.Values.First(i => i.Name == "Leather Boots" && i.Worn?.ContainsKey(Apparel.Key(SpeciesType.Human, SexType.Male)) == true);
SavedItem Gear(SavedItem template, ulong sequence, uint slot) => new() { Id = 0x8180000000000000 | sequence,
    Entity = template.Entity, Visual = template.Visual, Name = template.Name, Mask = template.Mask,
    Hand = template.Hand, Implement = template.Implement, CombatMode = template.CombatMode, Equipped = slot };
SavedCharacter Hero(string name, ulong sequence) => new() { Id = new InstanceId(InstanceId.IdType.Player, sequence).id,
    Account = ReplayClient.Account, Name = name, Species = SpeciesType.Human, Sex = SexType.Male, Class = ClassType.Warrior,
    Level = 20, Health = 300, MaxHealth = 300, Vigor = 670, MaxVigor = 670, Position = appearance.Start,
    StarterGearGranted = true, NextItemSequence = 1000, Skills = new() { [0x343] = 1, [0xB0] = 1 } };
var attacker = Hero("Dualist", 1);
attacker.Items = [Gear(sword, 101, 0x40), Gear(sword, 102, 0x80)];
var defender = Hero("Rival", 2);
var armour = Gear(boots, 201, 0x10); armour.Authored = true; armour.ArmourOverride = 100;
defender.Items = [armour];
SavedCharacter Saved(string name) => JsonSerializer.Deserialize<SavedCharacter[]>(File.ReadAllText(data))!.Single(c => c.Name == name);
void Seed(params SavedCharacter[] characters) => File.WriteAllText(data, JsonSerializer.Serialize(characters));
Process? server = null; Task<string>? output = null, errors = null; var run = 0;
void Start()
{
    server = new Process { StartInfo = new ProcessStartInfo(Path.GetFullPath(args[0])) {
        UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true } };
    foreach (var arg in new[] { "--bind", "127.0.0.1", "--port", port.ToString(), "--dats", args[1], "--data", data,
        "--dev", "--movecheck", "log", "--live-now", "2026-11-01 12:00" }) server.StartInfo.ArgumentList.Add(arg);
    server.Start(); output = server.StandardOutput.ReadToEndAsync(); errors = server.StandardError.ReadToEndAsync();
    var deadline = DateTime.UtcNow.AddSeconds(30);
    while (!server.HasExited && !System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(p => p.Port == port + 1) && DateTime.UtcNow < deadline) Thread.Sleep(100);
    if (server.HasExited) throw new IOException("Combat server exited before becoming ready.");
}
void Stop()
{
    if (server is null) return;
    if (!server.HasExited) { server.StandardInput.WriteLine("stop"); server.StandardInput.Flush(); if (!server.WaitForExit(5000)) server.Kill(); }
    server.WaitForExit(); var log = output!.GetAwaiter().GetResult(); var err = errors!.GetAwaiter().GetResult();
    File.WriteAllText(Path.Combine(scratch, $"server-{++run}.log"), log + err);
    Check(server.ExitCode == 0 && !log.Contains("WARNING") && !log.Contains("Error while serving") && err.Length == 0, "combat server stops without warnings or errors");
    server.Dispose(); server = null;
}
ReplayClient Login(SavedCharacter who)
{
    var client = new ReplayClient(port);
    if (client.Connect() is { } problem || !client.EnterWorld(new InstanceId(who.Id))) throw new IOException("Combat character could not enter the world.");
    client.SceneRenderingComplete(); client.Collect(.8); return client;
}
void Say(ReplayClient client, string text) { client.Drain(); client.Script(Wire.SayRequest, Wire.Text(text)); }
bool Said(ReplayClient client, string text) => Wire.Chats(client.Inbox).Any(t => t.Contains(text, StringComparison.OrdinalIgnoreCase));
void Pump(ReplayClient a, ReplayClient b, double seconds)
{
    var until = Stopwatch.GetTimestamp() + seconds * Stopwatch.Frequency;
    while (Stopwatch.GetTimestamp() < until) { a.Collect(.03); b.Collect(.03); }
}
bool Until(ReplayClient a, ReplayClient b, Func<bool> condition, double seconds = 5)
{
    var until = Stopwatch.GetTimestamp() + seconds * Stopwatch.Frequency;
    while (!condition() && Stopwatch.GetTimestamp() < until) Pump(a, b, .05);
    return condition();
}
bool AttackStory(byte[] m) => m.Length >= 16 && BitConverter.ToUInt32(m) == 0x100A8 && BitConverter.ToUInt64(m, 4) == attacker.Id;
void CheckSecondary(ReplayClient a, ReplayClient b)
{
    var hits = Wire.Chats(a.Inbox).Select(t => Regex.Match(t, @"Your off-hand weapon hits Rival for (\d+) damage\.")).Where(m => m.Success).ToArray();
    Check(hits.Length > 0 && hits.Any(m => uint.Parse(m.Groups[1].Value) == 12) && hits.All(m => uint.Parse(m.Groups[1].Value) <= 12),
        "secondary melee hits use the defender's 100 armour (24 raw damage becomes 12; the final blow is capped)");
    Check(Wire.Chats(b.Inbox).Any(t => t.Contains("Dualist's off-hand weapon hits you")), "the victim receives the off-hand damage result too");
    Check(b.Inbox.Count(AttackStory) >= 2, "the opponent sees both main-hand and off-hand attack stories");
    Check(b.Inbox.Any(m => m.Length >= 16 && BitConverter.ToUInt32(m) == 0x100A8 && BitConverter.ToUInt64(m, 4) == defender.Id),
        "player damage also emits the native floating damage story");
}
void Exit(ReplayClient client) { client.LeaveWorld(); client.Collect(.3); client.Logoff(); }
try
{
    // A duel is the only permitted PvP in town, and its secondary blows must never kill.
    Seed(attacker, defender); Start();
    using (var a = Login(attacker)) using (var b = Login(defender))
    {
        Pump(a, b, .5); a.Drain(); b.Drain();
        a.Script(Wire.EnterCombatRequest, Wire.Identity(defender.Id));
        Check(Until(a, b, () => Said(a, "safe zone")) && !b.Inbox.Any(AttackStory), "dual wielding cannot bypass the town's safe-zone rule");
        Say(a, "@duel Rival"); Check(Until(a, b, () => Said(a, "You challenge Rival")), "a player explicitly challenges the duel opponent");
        Say(b, "@duel Dualist"); Check(Until(a, b, () => Said(a, "duel with Rival begins") && Said(b, "duel with Dualist begins")), "the opponent consents to the duel");
        Say(a, "@crit never"); Pump(a, b, .2); a.Drain(); b.Drain();
        a.Script(Wire.EnterCombatRequest, Wire.Identity(defender.Id));
        Check(Until(a, b, () => Said(a, "Rival yields") && Said(b, "Rival yields"), 45), "dual-wield duel combat ends in a yield");
        CheckSecondary(a, b);
        var health = Wire.VitalValues(b.Inbox).Where(v => v.Key == 0x102).Select(v => v.Value).ToArray();
        Check(health.Length > 0 && health.Min() == 1 && health.All(h => h > 0) && !Said(b, "You have died"), "both duel strikes respect the one-health floor without a death notice");
        a.Drain(); b.Drain(); a.Script(Wire.EnterCombatRequest, Wire.Identity(defender.Id));
        Check(Until(a, b, () => Said(a, "safe zone")) && !b.Inbox.Any(AttackStory), "the ended duel cannot authorize a later off-hand attack");
        ScriptLibrary.Audit(a.Transcript.Concat(b.Transcript), args[1], Check); Exit(a); Exit(b);
    }
    Stop(); Check(Saved("Rival").Health > 0 && Saved("Rival").DeathCorpses.Count == 0, "a duel leaves no saved corpse or dead character");

    // The same implementation is lethal only where the configured kingdom PvP rules permit it.
    Seed(attacker, defender); Start();
    using (var a = Login(attacker)) using (var b = Login(defender))
    {
        Say(a, "@pledge Shadow"); Say(b, "@pledge Shadow"); Pump(a, b, .3);
        Say(a, "@goto Crownless"); Say(b, "@goto Crownless");
        Check(Until(a, b, () => Said(a, "You travel to the Crownless Field") && Said(b, "You travel to the Crownless Field")), "both opponents travel to the configured PvP zone");
        Pump(a, b, 1.2); a.Drain(); b.Drain(); a.Script(Wire.EnterCombatRequest, Wire.Identity(defender.Id));
        Check(Until(a, b, () => Said(a, "own kingdom")) && !b.Inbox.Any(AttackStory), "an off-hand weapon cannot bypass same-kingdom protection");
        Say(b, "@pledge Dominion"); Check(Until(a, b, () => Said(b, "pledge yourself to the Dominion")), "the opponent joins a hostile kingdom");
        Say(a, "@crit never"); Pump(a, b, .2); a.Drain(); b.Drain(); a.Script(Wire.EnterCombatRequest, Wire.Identity(defender.Id));
        Check(Until(a, b, () => Said(a, "You have slain Rival") && Said(b, "You have died"), 45), "permitted dual-wield PvP resolves a lethal fight");
        CheckSecondary(a, b); Pump(a, b, 2);
        var dead = Saved("Rival");
        Check(dead.Health == 0 && dead.VitaePenalty == 0 && dead.DeathCorpses.Count == 1 && dead.DeathCorpses.Single().Items.Count == 1,
            "PvP death is saved once, costs no vitae, and moves the worn item into exactly one corpse");
        a.Drain(); b.Drain(); a.Script(Wire.EnterCombatRequest, Wire.Identity(defender.Id));
        Check(Until(a, b, () => Said(a, "already down")) && !b.Inbox.Any(AttackStory) && Saved("Rival").DeathCorpses.Count == 1,
            "attacking the dead opponent emits no secondary strike or duplicate death corpse");
        ScriptLibrary.Audit(a.Transcript.Concat(b.Transcript), args[1], Check); Exit(a); Exit(b);
    }
    Stop();

    // Recall to almost the same place while already pursued: distance alone cannot hide this bug.
    var enemy = world.Actors.Values.First(c => c.IsCreature && !c.Temporary && OutdoorGrid.IsOutdoor(c.At.Cell) && c.Level <= 15 && c.Maximum >= 500 && c.Perception >= 8);
    var approach = OutdoorGrid.Offset(enemy.At.Cell, enemy.At.X, enemy.At.Y, 1, 0);
    var returning = Hero("Returner", 3); returning.Health = returning.MaxHealth = 10000;
    returning.Position = returning.Binding = new Placement(approach.Cell, approach.X, approach.Y, enemy.At.Z, 0);
    returning.Items = [Gear(sword, 301, 0x40)]; Seed(returning); Start();
    using (var client = Login(returning))
    {
        client.Drain(); client.Script(Wire.EnterCombatRequest, Wire.Identity(enemy.Id));
        Check(client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.Contains("hits you") || t.Contains("misses you")), 10), "a creature is already engaged with the recall test character");
        Say(client, "@recall");
        Check(client.WaitFor(() => Said(client, "returned you to your bound lifestone"), 3), "recall returns within melee range of the existing pursuer");
        client.Drain(); client.Collect(8);
        Check(!Wire.Chats(client.Inbox).Any(t => t.Contains("hits you") || t.Contains("misses you")), "the old pursuer cannot attack through recall's arrival protection");
        Check(client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.Contains("hits you") || t.Contains("misses you")), 6), "creatures may acquire the character again once arrival protection expires");
        ScriptLibrary.Audit(client.Transcript, args[1], Check); Exit(client);
    }
    Stop();

    // Blocks, parries and counters (0.4.47, Kingsland's rule): a shield blocks a creature's melee blow, a melee weapon parries
    // it and may counter. Forced with @defence so the test does not wait on chance.
    var brute = world.Actors.Values.First(c => c.IsCreature && !c.Temporary && OutdoorGrid.IsOutdoor(c.At.Cell) && c.Level <= 15 && c.Maximum >= 500 &&
        c.Perception >= 8 && !Regex.IsMatch(c.Name, "Sorcerer|Shaman|Warlock|Mystic|Druid"));
    var beside = OutdoorGrid.Offset(brute.At.Cell, brute.At.X, brute.At.Y, 1, 0);
    var guard = Hero("Guardian", 4); guard.Health = guard.MaxHealth = 10000;
    guard.Position = new Placement(beside.Cell, beside.X, beside.Y, brute.At.Z, 0);
    var kite = Gear(world.ItemTemplates[0x47000FF2], 402, 0x80);
    guard.Items = [Gear(sword, 401, 0x40), kite]; Seed(guard); Start();
    using (var client = Login(guard))
    {
        Say(client, "@defence always"); client.WaitFor(() => Said(client, "Blocks, parries and counters: always"), 3);
        client.Drain(); client.Script(Wire.EnterCombatRequest, Wire.Identity(brute.Id));
        Check(client.WaitFor(() => Said(client, $"You block {brute.Name}'s blow with your Kite Shield"), 12), $"a carried Kite Shield blocks {brute.Name}'s blow");
        // 0.4.52: each blow is told to the game with its result (the generic melee auto-attack 0x6, one damage hook on the
        // character), a blocked or parried one as evaded, so the game draws the character's evade instead of a flinch.
        bool Evaded() => Wire.SkillStories(client.Inbox, brute.Id, hooksOnly: true)
            .Any(s => s.WellFormed && s.Skill == 6 && s.Hooks.Count == 1 && s.Hooks[0].Target == guard.Id && s.Hooks[0].Result == 0x4000000B);
        Check(Evaded(), "the blocked blow is told to the game as evaded (0x4000000B)");
        client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(kite.Id, guard.Id));
        client.WaitFor(() => Said(client, "Unequipped"), 3);
        client.Drain(); client.Script(Wire.EnterCombatRequest, Wire.Identity(brute.Id));
        Check(client.WaitFor(() => Said(client, $"You parry {brute.Name}'s blow") && Said(client, "and counter"), 10),
            "without the shield, the sword parries the blow and counters");
        Check(Evaded(), "the parried blow is told to the game as evaded too");
        Say(client, "@defence never"); client.WaitFor(() => Said(client, "Blocks, parries and counters: never"), 3);
        client.Drain();
        Check(client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.Contains("hits you") || t.Contains("misses you")), 10), "with no defence the blows land again");
        // (A passer-by may land the next blow rather than the brute: every creature's blow at the guard counts.)
        var strikers = client.Inbox.Where(p => p.Length >= 20 && BitConverter.ToUInt32(p, 0) == 0x100A8 && BitConverter.ToUInt32(p, 16) == 0x12)
            .Select(p => BitConverter.ToUInt64(p, 4)).Distinct().ToList();
        var told = strikers.SelectMany(s => Wire.SkillStories(client.Inbox, s, hooksOnly: true)).Where(s => s.Hooks.Count > 0 && s.Hooks[0].Target == guard.Id).ToList();
        var landedLines = Wire.Chats(client.Inbox).Where(t => t.Contains("hits you") || t.Contains("misses you")).ToList();
        Check(told.Count > 0 && told.All(s => s.Hooks.Count == 1 && s.Hooks[0].Result is 0x40000007 or 0x40000008 or 0x40000009),
            $"and are told as hits or misses, none evaded ({string.Join(", ", told.Select(s => $"0x{s.Hooks.FirstOrDefault().Result:X}"))}; " +
            $"lines: {string.Join(" | ", landedLines.Take(3))}; stories in view: {client.Inbox.Count(p => p.Length >= 20 && BitConverter.ToUInt32(p, 0) == 0x100A8 && BitConverter.ToUInt32(p, 16) == 0x12)})");
        Exit(client);
    }
    Stop();

    // Kill credit (0.4.48, Kingsland's rule): the player who did the most damage takes the kill, not the last blow.
    var prey = world.Actors.Values.First(c => c.IsCreature && !c.Temporary && OutdoorGrid.IsOutdoor(c.At.Cell) && c.Level <= 12 && c.Maximum is >= 300 and <= 2000 &&
        !Regex.IsMatch(c.Name, "Sorcerer|Shaman|Warlock|Mystic|Druid") && c.Id != brute.Id);
    var near = OutdoorGrid.Offset(prey.At.Cell, prey.At.X, prey.At.Y, 1, 0);
    var veteran = Hero("Veteran", 5); veteran.Health = veteran.MaxHealth = 10000;
    var latecomer = Hero("Latecomer", 6); latecomer.Health = latecomer.MaxHealth = 10000; latecomer.Level = 1;
    veteran.Position = latecomer.Position = new Placement(near.Cell, near.X, near.Y, prey.At.Z, 0);
    veteran.Items = [Gear(sword, 501, 0x40)]; latecomer.Items = [Gear(sword, 601, 0x40)];
    Seed(veteran, latecomer); Start();
    using (var a = Login(veteran)) using (var b = Login(latecomer))
    {
        Pump(a, b, 10.5); // both arrival graces end
        a.Drain(); b.Drain();
        a.Script(Wire.EnterCombatRequest, Wire.Identity(prey.Id));
        uint dealt = 0;
        var wearUntil = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < wearUntil && dealt + 40 < prey.Maximum)
        {
            Pump(a, b, 0.5);
            dealt = (uint)Wire.Chats(a.Inbox).Select(t => Regex.Match(t, @"^(?:Critical hit! )?You hit .+ for (\d+) damage\.$")).Where(m => m.Success).Sum(m => long.Parse(m.Groups[1].Value));
        }
        Check(dealt + 40 >= prey.Maximum, $"the veteran wears {prey.Name} down ({dealt} of {prey.Maximum})");
        // The veteran stops attacking (still beside it); the latecomer lands the last blows. (Until 0.4.51 the veteran stepped 15 m
        // back; since creatures go round obstacles, the creature now follows its attacker there, as it should.)
        a.Script(Wire.LeaveCombatRequest, []);
        Pump(a, b, 1.5); a.Drain(); b.Drain();
        b.Script(Wire.EnterCombatRequest, Wire.Identity(prey.Id));
        Check(Until(a, b, () => Said(b, "Veteran did the most damage") || Said(b, "You defeated"), 40) && Said(b, $"Veteran did the most damage to {prey.Name} and takes the kill"),
            "the latecomer's last blow does not take the kill: the most damage does");
        Check(a.WaitFor(() => Said(a, $"You defeated {prey.Name}"), 3), "the veteran is told of the kill and its experience");
        Exit(a); Exit(b);
    }
    Stop();
}
finally { Stop(); Console.WriteLine("Player combat evidence: " + scratch); }
Console.WriteLine(failures == 0 ? "ALL PLAYER COMBAT CHECKS PASSED" : $"{failures} FAILED");
return failures == 0 ? 0 : 1;
