using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using AC2RE.Definitions;
using GameplayReplay;
using MODAC2.Server;

var port = 32140;
if (args.Length is < 2 or > 3 || (args.Length == 3 && (!int.TryParse(args[2], out port) || port is < 1 or >= 65535)))
{ Console.WriteLine("Usage: PlayerCombatReplay <server.exe> <game folder> [port]"); return 2; }
var scratch = Path.Combine(Path.GetTempPath(), "modac2-player-combat-" + Guid.NewGuid().ToString("N"));
var data = Path.Combine(scratch, "characters.json");
var failures = 0;
void Check(bool ok, string text) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {text}"); if (!ok) failures++; }
SavedItem Gear(SavedItem template, ulong sequence, uint slot) => new() { Id = 0x8180000000000000 | sequence,
    Entity = template.Entity, Visual = template.Visual, Name = template.Name, Mask = template.Mask,
    Hand = template.Hand, Implement = template.Implement, CombatMode = template.CombatMode, Equipped = slot };
SavedCharacter Hero(string name, ulong sequence) => new() { Id = new InstanceId(InstanceId.IdType.Player, sequence).id,
    Account = ReplayClient.Account, Name = name, Species = SpeciesType.Human, Sex = SexType.Male, Class = ClassType.Warrior,
    Level = 20, Health = 300, MaxHealth = 300, Vigor = 670, MaxVigor = 670, Position = Appearance.Find(SpeciesType.Human, SexType.Male)!.Start,
    StarterGearGranted = true, NextItemSequence = 1000, Skills = new() { [0x343] = 1, [0xB0] = 1 } };
SavedCharacter Saved(string name) => JsonSerializer.Deserialize<SavedCharacter[]>(File.ReadAllText(data))!.Single(c => c.Name == name);
void Seed(params SavedCharacter[] characters) => File.WriteAllText(data, JsonSerializer.Serialize(characters));
Process? server = null; Task<string>? output = null, errors = null; var run = 0;
void Start()
{
    var launch = new ProcessStartInfo(Path.GetFullPath(args[0])) {
        UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
    foreach (var arg in new[] { "--bind", "127.0.0.1", "--port", port.ToString(), "--dats", args[1], "--data", data,
        "--dev", "--movecheck", "log", "--live-now", "2026-11-01 12:00" }) launch.ArgumentList.Add(arg);
    bool Listening() => System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(p => p.Port == port || p.Port == port + 1);
    if (Listening()) throw new IOException($"UDP ports {port}/{port + 1} are already in use.");
    server = Process.Start(launch) ?? throw new IOException("Could not start the combat server.");
    output = server.StandardOutput.ReadToEndAsync(); errors = server.StandardError.ReadToEndAsync();
    var deadline = DateTime.UtcNow.AddSeconds(30);
    while (!server.HasExited && !Listening() && DateTime.UtcNow < deadline) Thread.Sleep(100);
    if (server.HasExited || !Listening()) throw new IOException("Combat server did not become ready.");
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
    try
    {
        if (client.Connect() is { } problem) throw new IOException($"Login for {who.Name} failed: {problem}.");
        if (!client.EnterWorld(new InstanceId(who.Id))) throw new IOException($"{who.Name} timed out waiting for its avatar.");
        client.SceneRenderingComplete(); client.Collect(.8); return client;
    }
    catch { client.Dispose(); throw; }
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
bool AttackStory(byte[] m, ulong attacker) => m.Length >= 16 && BitConverter.ToUInt32(m) == 0x100A8 && BitConverter.ToUInt64(m, 4) == attacker;
void CheckSecondary(ReplayClient a, ReplayClient b, SavedCharacter attacker, SavedCharacter defender)
{
    // The game's 24 through 100 armour is 12, rolled within the off-hand weapon's damage range (0.4.60, Weapons), on Kingsland's
    // curve at the striker's level, in whole points.
    var kind = MODAC2.Server.Weapons.Of(MODAC2.Server.GameServer.OffhandWeapon(attacker));
    var offhand = MODAC2.Server.GameServer.OffhandWeapon(attacker);
    var savedAttacker = Saved(attacker.Name);
    var factor = Math.Max(1.0, MODAC2.Server.CharacterAttributes.BlowFactor(savedAttacker.Attributes, offhand?.CombatMode ?? 0));
    var (least, most) = MODAC2.Server.Weapons.Range(kind, 12, attacker.Level);
    var (_, buffedMost) = MODAC2.Server.Weapons.Range(kind, 12 * factor, attacker.Level);
    most = Math.Max(buffedMost, (uint)Math.Ceiling(most * factor) + 1);
    var hits = Wire.Chats(a.Inbox).Select(t => Regex.Match(t, @"Your off-hand weapon hits Rival for ([\d,]+) damage\.")).Where(m => m.Success)
        .Select(m => uint.Parse(m.Groups[1].Value, System.Globalization.NumberStyles.AllowThousands, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
    Check(hits.Length > 0 && hits.All(h => h > 0 && h <= most) && hits.Any(h => h >= least),
        $"secondary melee hits use the defender's 100 armour (the game's 24 becomes 12: {least}-{most} at level {attacker.Level} with a {kind.Name} weapon; {string.Join(", ", hits)})");
    Check(Wire.Chats(b.Inbox).Any(t => t.Contains("Dualist's off-hand weapon hits you")), "the victim receives the off-hand damage result too");
    Check(b.Inbox.Count(m => AttackStory(m, attacker.Id)) >= 2, "the opponent sees both main-hand and off-hand attack stories");
    // The number floats over the one hit: the defender's own damage story (the off-hand's strike), or, since 0.4.67, the attack
    // story's damage hook carrying it (StoryHookData 0x800).
    Check(b.Inbox.Any(m => m.Length >= 16 && BitConverter.ToUInt32(m) == 0x100A8 && BitConverter.ToUInt64(m, 4) == defender.Id) ||
          Wire.SkillStories(b.Inbox, attacker.Id).Any(st => st.Target == defender.Id && st.Hooks.Any(h => h.Health is < 0)),
        "player damage also floats its native number over the one hit");
}
void Exit(ReplayClient client) { client.LeaveWorld(); client.Collect(.3); client.Logoff(); }
try
{
    Directory.CreateDirectory(scratch);
    if (!File.Exists(args[0])) throw new FileNotFoundException($"Combat server does not exist at {args[0]}.");
    LiveWorld.SetNow(new DateTime(2026, 11, 1, 12, 0, 0));
    var world = WorldPopulation.Load(args[1]);
    var sword = world.ItemTemplates[0x470007EE];
    var boots = world.Wearables.Values.First(i => i.Name == "Leather Boots" && i.Worn?.ContainsKey(Apparel.Key(SpeciesType.Human, SexType.Male)) == true);
    var attacker = Hero("Dualist", 1);
    attacker.Items = [Gear(sword, 101, 0x40), Gear(sword, 102, 0x80)];
    var defender = Hero("Rival", 2);
    // Keep this fixture non-authored: the authored ArmouryCatalog Leather Boots definition would replace the test's armour override on login.
    var armour = Gear(boots, 201, 0x10); armour.ArmourOverride = 100;
    defender.Items = [armour];
    bool IsAttackStory(byte[] message) => AttackStory(message, attacker.Id);

    // A duel is the only permitted PvP in town, and its secondary blows must never kill.
    Seed(attacker, defender); Start();
    using (var a = Login(attacker)) using (var b = Login(defender))
    {
        Pump(a, b, .5); a.Drain(); b.Drain();
        a.Script(Wire.EnterCombatRequest, Wire.Identity(defender.Id));
        Check(Until(a, b, () => Said(a, "safe zone")) && !b.Inbox.Any(IsAttackStory), "dual wielding cannot bypass the town's safe-zone rule");
        Say(a, "@duel Rival"); Check(Until(a, b, () => Said(a, "You challenge Rival")), "a player explicitly challenges the duel opponent");
        Say(b, "@duel Dualist"); Check(Until(a, b, () => Said(a, "duel with Rival begins") && Said(b, "duel with Dualist begins")), "the opponent consents to the duel");
        Say(a, "@crit never"); Pump(a, b, .2); a.Drain(); b.Drain();
        a.Script(Wire.EnterCombatRequest, Wire.Identity(defender.Id));
        Check(Until(a, b, () => Said(a, "Rival yields") && Said(b, "Rival yields"), 45), "dual-wield duel combat ends in a yield");
        CheckSecondary(a, b, attacker, defender);
        var health = Wire.VitalValues(b.Inbox).Where(v => v.Key == 0x102).Select(v => v.Value).ToArray();
        Check(health.Length > 0 && health.Min() == 1 && health.All(h => h > 0) && !Said(b, "You have died"), "both duel strikes respect the one-health floor without a death notice");
        a.Drain(); b.Drain(); a.Script(Wire.EnterCombatRequest, Wire.Identity(defender.Id));
        Check(Until(a, b, () => Said(a, "safe zone")) && !b.Inbox.Any(IsAttackStory), "the ended duel cannot authorize a later off-hand attack");
        ScriptLibrary.Audit(a.Transcript.Concat(b.Transcript), args[1], Check); Exit(a); Exit(b);
    }
    Stop(); Check(Saved("Rival").Health > 0 && Saved("Rival").DeathCorpses.Count == 0, "a duel leaves no saved corpse or dead character");

    // The same implementation is lethal only where the configured kingdom PvP rules permit it.
    Seed(attacker, defender); Start();
    using (var a = Login(attacker)) using (var b = Login(defender))
    {
        Say(a, "@pledge Shadow"); Say(b, "@pledge Shadow"); Pump(a, b, .3);
        Say(a, "@goto Crownless"); Say(b, "@goto Crownless");
        // "@goto Crownless" takes one to the Crownless Field's fort stone (an object with that name, 0.4.75) or to the zone itself; either is the field.
        Check(Until(a, b, () => Said(a, "You travel to") && Said(a, "Crownless") && Said(b, "You travel to") && Said(b, "Crownless")), "both opponents travel to the configured PvP zone");
        Pump(a, b, 1.2); a.Drain(); b.Drain(); a.Script(Wire.EnterCombatRequest, Wire.Identity(defender.Id));
        Check(Until(a, b, () => Said(a, "own kingdom")) && !b.Inbox.Any(IsAttackStory), "an off-hand weapon cannot bypass same-kingdom protection");
        Say(b, "@pledge Dominion"); Check(Until(a, b, () => Said(b, "pledge yourself to the Dominion")), "the opponent joins a hostile kingdom");
        Say(a, "@crit never"); Pump(a, b, .2); a.Drain(); b.Drain(); a.Script(Wire.EnterCombatRequest, Wire.Identity(defender.Id));
        Check(Until(a, b, () => Said(a, "You have slain Rival") && Said(b, "You have died"), 45), "permitted dual-wield PvP resolves a lethal fight");
        CheckSecondary(a, b, attacker, defender); Pump(a, b, 2);
        var dead = Saved("Rival");
        Check(dead.Health == 0 && dead.VitaePenalty == 0 && dead.DeathCorpses.Count == 1 && dead.DeathCorpses.Single().Items.Count == 1,
            "PvP death is saved once, costs no vitae, and moves the worn item into exactly one corpse");
        a.Drain(); b.Drain(); a.Script(Wire.EnterCombatRequest, Wire.Identity(defender.Id));
        Check(Until(a, b, () => Said(a, "already down")) && !b.Inbox.Any(IsAttackStory) && Saved("Rival").DeathCorpses.Count == 1,
            "attacking the dead opponent emits no secondary strike or duplicate death corpse");
        ScriptLibrary.Audit(a.Transcript.Concat(b.Transcript), args[1], Check); Exit(a); Exit(b);
    }
    Stop();

    // Recall to almost the same place while already pursued: distance alone cannot hide this bug.
    // (The game's 500 health and more, on Kingsland's curve at the creature's level since 0.4.59.)
    var enemy = world.Actors.Values.First(c => c.IsCreature && !c.Temporary && OutdoorGrid.IsOutdoor(c.At.Cell) && c.Level <= 15 &&
        c.Maximum >= MODAC2.Server.KingslandScale.Health(500, c.Level) && c.Perception >= 8);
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
    var brute = world.Actors.Values.First(c => c.IsCreature && !c.Temporary && OutdoorGrid.IsOutdoor(c.At.Cell) && c.Level <= 15 && c.Maximum >= MODAC2.Server.KingslandScale.Health(500, c.Level) &&
        c.Perception >= 8 && !Regex.IsMatch(c.Name, "Sorcerer|Shaman|Warlock|Mystic|Druid"));
    var beside = OutdoorGrid.Offset(brute.At.Cell, brute.At.X, brute.At.Y, 1, 0);
    var guard = Hero("Guardian", 4); guard.Health = guard.MaxHealth = 10000;
    // Keep the attacker alive for all three defence phases, even when the guard lands several swings in a row.
    guard.Level = 1;
    guard.Position = new Placement(beside.Cell, beside.X, beside.Y, brute.At.Z, 0);
    var kite = Gear(world.ItemTemplates[0x47000FF2], 402, 0x80);
    var blade = Gear(sword, 401, 0x40);
    blade.Hand = 2; kite.Hand = 1; // An older save can carry stale holding locations.
    guard.Items = [blade, kite]; Seed(guard); Start();
    using (var client = Login(guard))
    {
        // 0.4.66 (your screenshots of 30 November: the shield and the sword "glued to each other" in one hand): on entering, the game
        // is sent each held item with its holding location (CreateObject with the physics 0xA2, the location at byte 56): the sword
        // in the right hand (1), the Kite Shield on the left (2). The shield had taken its secondary location, the right hand.
        uint? HeldAt(ulong item) => client.Transcript.LastOrDefault(p => p.Length >= 60 && BitConverter.ToUInt32(p, 0) == Wire.CreateObject &&
            BitConverter.ToUInt64(p, 4) == item && BitConverter.ToUInt32(p, 20) == 0xA2) is { } created ? BitConverter.ToUInt32(created, 56) : null;
        var guardSword = guard.Items[0].Id;
        Check(HeldAt(guardSword) == 1 && HeldAt(kite.Id) == 2,
            $"on entering, the sword hangs in the right hand ({HeldAt(guardSword)}) and the Kite Shield on the left ({HeldAt(kite.Id)}), each in its own hand");
        Say(client, "@defence always"); client.WaitFor(() => Said(client, "Blocks, parries and counters: always"), 3);
        client.Drain(); client.Script(Wire.EnterCombatRequest, Wire.Identity(brute.Id));
        Check(client.WaitFor(() => Said(client, $"You block {brute.Name}'s blow with your Kite Shield"), 12), $"a carried Kite Shield blocks {brute.Name}'s blow");
        Check(Wire.ModesOf(client.Inbox, guard.Id).LastOrDefault() == (uint)ModeId.combat_1h_shield,
            "a sword and shield use the native sword-and-shield stance in combat");
        // 0.4.52: each blow is told to the game with its result (the generic melee auto-attack 0x6, one damage hook on the
        // character), a blocked or parried one as evaded, so the game draws the character's evade instead of a flinch.
        bool Evaded() => Wire.SkillStories(client.Inbox, brute.Id, hooksOnly: true)
            .Any(s => s.WellFormed && s.Skill == 6 && s.Hooks.Count == 1 && s.Hooks[0].Target == guard.Id && s.Hooks[0].Result == 0x4000000B);
        Check(Evaded(), "the blocked blow is told to the game as evaded (0x4000000B)");
        client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(kite.Id, guard.Id));
        Check(client.WaitFor(() => Wire.ModesOf(client.Inbox, guard.Id).Contains((uint)ModeId.combat_1h), 3),
            "removing the shield mid-fight returns the character to the single-weapon stance");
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
        // Carried again (a double-click in the pack), the shield's model goes back to the left hand (Physics__Parent's location), not
        // the sword's.
        client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(kite.Id, guard.Id));
        Check(client.WaitFor(() => Wire.ModesOf(client.Inbox, guard.Id).Contains((uint)ModeId.combat_1h_shield), 3),
            "equipping the shield mid-fight restores the sword-and-shield stance");
        client.Collect(0.3);
        var shieldBack = Wire.Parentings(client.Inbox).Where(p => p.Attach && p.Item == kite.Id).ToList();
        Check(shieldBack.Count == 1 && shieldBack[0].WellFormed && shieldBack[0].Location == 2,
            $"carried again, the Kite Shield's model goes to the left hand (location {(shieldBack.Count > 0 ? shieldBack[0].Location : 0)}), not the sword's");
        Exit(client);
    }
    Stop();

    // Kill credit (0.4.48, Kingsland's rule): the player who did the most damage takes the kill, not the last blow.
    // The latecomer is level 1 and lands few blows: the prey is the kind it hits most often (since 0.4.60 every blow rolls within
    // its weapon's range, so the veteran may stop with all of the game's 80 still to take).
    var probe = Hero("Latecomer", 6); probe.Level = 1;
    var prey = world.Actors.Values.Where(c => c.IsCreature && !c.Temporary && OutdoorGrid.IsOutdoor(c.At.Cell) && c.Level <= 12 && c.Maximum >= MODAC2.Server.KingslandScale.Health(300, c.Level) && c.Maximum <= MODAC2.Server.KingslandScale.Health(2000, c.Level) &&
        !Regex.IsMatch(c.Name, "Sorcerer|Shaman|Warlock|Mystic|Druid") && c.Id != brute.Id)
        .OrderByDescending(c => MODAC2.Server.CombatRules.PlayerHitChance(probe, c)).ThenBy(c => c.Id).First();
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
        // Blows in whole points on Kingsland's curve (0.4.60); the latecomer (level 1, 1 a blow) is left the game's 80 (above the
        // 15% at which the creature would flee from the veteran).
        double dealt = 0;
        var margin = MODAC2.Server.KingslandScale.Health(80, prey.Level);
        var wearUntil = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < wearUntil && dealt + margin < prey.Maximum)
        {
            Pump(a, b, 0.5);
            dealt = Wire.Chats(a.Inbox).Select(t => Regex.Match(t, @"^(?:Critical hit! )?You hit .+ for ([\d,]+) damage\.$")).Where(m => m.Success)
                .Sum(m => double.Parse(m.Groups[1].Value, System.Globalization.NumberStyles.Float | System.Globalization.NumberStyles.AllowThousands, System.Globalization.CultureInfo.InvariantCulture));
        }
        Check(dealt + margin >= prey.Maximum, $"the veteran wears {prey.Name} down ({dealt:#,0} of {prey.Maximum})");
        // The veteran stops attacking (still beside it); the latecomer lands the last blows. (Until 0.4.51 the veteran stepped 15 m
        // back; since creatures go round obstacles, the creature now follows its attacker there, as it should.)
        a.Script(Wire.LeaveCombatRequest, []);
        Pump(a, b, 1.5); a.Drain(); b.Drain();
        b.Script(Wire.EnterCombatRequest, Wire.Identity(prey.Id));
        Check(Until(a, b, () => Said(b, "Veteran did the most damage") || Said(b, "You defeated"), 60) && Said(b, $"Veteran did the most damage to {prey.Name} and takes the kill"),
            $"the latecomer's last blow does not take the kill: the most damage does (latecomer: {MODAC2.Server.CombatRules.PlayerHitChance(probe, prey):P0} to hit, {Wire.Chats(b.Inbox).Count(t => t.StartsWith("You hit "))} hits, " +
            $"{Wire.Chats(b.Inbox).Count(t => t.StartsWith("Your attack misses"))} misses, {string.Join(" | ", Wire.Chats(b.Inbox).Where(t => !t.Contains(" hits you") && !t.StartsWith("You hit ") && !t.StartsWith("Your attack misses")).TakeLast(4))}; " +
            $"veteran: {string.Join(" | ", Wire.Chats(a.Inbox).TakeLast(3))})");
        Check(a.WaitFor(() => Said(a, $"You defeated {prey.Name}"), 3), "the veteran is told of the kill and its experience");
        Exit(a); Exit(b);
    }
    Stop();
}
catch (Exception ex) { Check(false, ex.Message); Console.WriteLine(ex); }
finally
{
    try { Stop(); }
    catch (Exception ex) { Check(false, $"Could not finish collecting server evidence: {ex.Message}"); }
    Console.WriteLine("Player combat evidence: " + scratch);
}
Check(ReplayClient.CrashRisks.Count == 0, "nothing the 2002 game would crash on was sent" + string.Concat(ReplayClient.CrashRisks.Distinct().Select(r => $"; {r}")));
Console.WriteLine(failures == 0 ? "ALL PLAYER COMBAT CHECKS PASSED" : $"{failures} FAILED");
return failures == 0 ? 0 : 1;
