using System.Diagnostics;
using System.Text.Json;
using AC2RE.Definitions;
using GameplayReplay;
using MODAC2.Server;

if (args.Length < 2) { Console.WriteLine("Usage: AdvancedReplay <server.exe> <game directory> [port]"); return 2; }
var port = args.Length > 2 ? int.Parse(args[2]) : 29980;
var scratch = Path.Combine(Path.GetTempPath(), "modac2-advanced-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(scratch);
var data = Path.Combine(scratch, "characters.json");
var failures = 0;
void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
var world = WorldPopulation.Load(args[1]);
Check(world.Emotes.Count == 41 && world.Emotes.Values.Any(e => e.Command == "wave" && e.Behavior == 0x41000117),
    "all 41 original emote commands and Wave's behavior are recovered from the installed table");
var requirements = new EquipmentRequirements { Stats = new() { [700] = 10, [708] = 1, [702] = 7, [704] = 5 } };
var wearer = new SavedCharacter { Species = SpeciesType.Human, Level = 9 };
Check(requirements.Refusal(wearer)?.Contains("level 10") == true, "native item minimum level is enforced");
wearer.Level = 10; wearer.Species = SpeciesType.Lugian;
Check(requirements.Refusal(wearer)?.Contains("species") == true, "native item species masks are enforced");
wearer.Species = SpeciesType.Human; wearer.Skills[7] = 4;
Check(requirements.Refusal(wearer)?.Contains("rank 5") == true, "native item skill-rating prerequisites are enforced");
wearer.Skills[7] = 5; Check(requirements.Refusal(wearer) is null, "meeting level, race and skill requirements permits use");
wearer.UntrainingSkill = 7; Check(requirements.Refusal(wearer) is not null, "a skill being untrained cannot qualify an item");
var aura = world.Skills[0xA1];
var auraEffect = aura.TargetEffects.Select(id => world.Effects.GetValueOrDefault(id)).OfType<SkillEffect>().Single(e => e.Kind == EffectKind.Modifier);
Check(auraEffect.Stats.Contains(0x800008u) && auraEffect.At(1) == 10 && auraEffect.At(50) == 100 && auraEffect.Duration == 120,
    "the installed Aura of Defense grants +10 to +100 melee defense for 120 seconds");
Check(world.Skills[0xA4].RequiredEffects.Contains(auraEffect.Record), "Begrudge names the exact Aura of Defense effect as a requirement");
Check(world.Skills[0xAF].RequiredEffects.SequenceEqual(world.Skills[0xA3].UserEffects), "Peripheral Blow requires Backstab's own opening record");
Check(world.Skills[0x57].AreaRadius == 20 && world.Skills[0x69].AreaRadius == 20 && aura.AreaRadius == 0,
    "native attack hooks distinguish Explosion, fellowship Alacrity and single-player Aura");
var enchanter = world.Skills[0x49]; var sorcerer = world.Skills[0x76]; var elementalist = world.Skills[0x101];
Check(enchanter.Profession == "Enchanter" && enchanter.NativeSpecies == 1 && enchanter.IsProfessionAdept &&
    elementalist.NativeSpecies == 2 && elementalist.Species == 0, "script identities recover the species missing from passive profession adepts");
Check(ProfessionRules.Refusal(1, [], elementalist) is not null && ProfessionRules.Refusal(2, [], enchanter) is not null &&
    ProfessionRules.Refusal(4, [], world.Skills[0x281]) is null, "profession species restrictions work for Human, Lugian and Tumerok");
Check(ProfessionRules.Refusal(1, [enchanter], sorcerer) is not null && ProfessionRules.Refusal(1, [], sorcerer) is null,
    "a second profession is refused and becomes available after the first profession is fully untrained");
ActiveEffect Active(SkillEffect effect, float magnitude) => new() { Effect = effect, Source = "test", Change = 0, Magnitude = magnitude, Caster = 1, EndsAt = 100 };
var unitPlayer = new SavedCharacter { Level = 10 };
var unitEnemy = new WorldActor { Type = 0x1004F, Level = 10 };
var chance = CombatRules.PlayerHitChance(unitPlayer, unitEnemy);
unitEnemy.Effects.Add(Active(auraEffect, 100));
Check(CombatRules.PlayerHitChance(unitPlayer, unitEnemy) < chance, "an actual defense modifier lowers the chance to hit");
unitEnemy.Effects.Clear(); unitPlayer.ProfessionMastery = 20;
Check(CombatRules.PlayerHitChance(unitPlayer, unitEnemy) > chance, "trained profession mastery contributes to combat hit resolution");
var cap = auraEffect with { Stats = [0x40107], Multiplicative = false };
unitPlayer.Effects.Add(Active(cap, 50));
Check(unitPlayer.HealthCap == 150, "maximum-health modifiers change the same cap used by healing and the client");
unitPlayer.Effects.Clear(); Check(unitPlayer.HealthCap == 100, "removing the modifier restores the original cap");
var multi = auraEffect with { Stats = [0x30129], Multiplicative = true };
Check(Math.Abs(SkillEffect.Modify([Active(multi, .7f)], 0x30129, 1) - .7) < .0001,
    "fractional attack-speed multipliers are retained without rounding to whole numbers");

var ironTemplate = world.Crafting.Materials.Values.Single(i => i.Name == "Iron");
SavedCharacter Seed(string name, ulong sequence) => new() { Id = new InstanceId(InstanceId.IdType.Player, sequence).id,
    Account = ReplayClient.Account, Name = name, Species = SpeciesType.Human, Sex = SexType.Male, Class = ClassType.Warrior,
    Implement = 2, Level = 50, Experience = PlayerProgression.ForNumber(50).Experience, SkillCredits = 200,
    Health = 500, MaxHealth = 500, Vigor = 500, MaxVigor = 500, NextItemSequence = 1000 };
var hero = Seed("Continuator", 1); hero.Skills = new() { [0xA1] = 1, [0xA4] = 1, [0xA3] = 1, [0xAF] = 1, [0x44] = 1, [0x57] = 1 };
hero.Items.Add(new SavedItem { Id = 0x818000000000FA01, Entity = ironTemplate.Entity, Visual = ironTemplate.Visual, Name = ironTemplate.Name, Mask = 0, Quantity = 8 });
hero.GroundItems.Add(new SavedGroundItem { Item = new SavedItem { Id = 0x818000000000FA02, Entity = ironTemplate.Entity,
    Visual = ironTemplate.Visual, Name = ironTemplate.Name, Mask = 0, Quantity = 2 }, Position = Appearance.Find(hero.Species, hero.Sex)!.Start });
var helper = Seed("Sorcerer", 2); helper.Skills[0x69] = 1;
File.WriteAllText(data, JsonSerializer.Serialize(new[] { hero, helper }));
using var server = new Process { StartInfo = new ProcessStartInfo(Path.GetFullPath(args[0])) {
    UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true } };
foreach (var arg in new[] { "--bind", "127.0.0.1", "--port", port.ToString(), "--dats", args[1], "--data", data, "--dev", "--movecheck", "log", "--live-now", "2026-11-01 12:00" }) server.StartInfo.ArgumentList.Add(arg);
server.Start();
var stdout = server.StandardOutput.ReadToEndAsync(); var stderr = server.StandardError.ReadToEndAsync();
try
{
    var deadline = DateTime.UtcNow.AddSeconds(20);
    while (!server.HasExited && !System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(p => p.Port == port + 1) && DateTime.UtcNow < deadline) Thread.Sleep(100);
    using var client = new ReplayClient(port); using var friend = new ReplayClient(port);
    Check(client.Connect() is null && client.EnterWorld(new InstanceId(hero.Id)), "the seeded Human enters a scratch world");
    client.SceneRenderingComplete(); client.Collect(1.5);
    Check(friend.Connect() is null && friend.EnterWorld(new InstanceId(helper.Id)), "the support character enters the same world");
    friend.SceneRenderingComplete(); friend.Collect(1.5); client.Collect(.5);
    void Say(ReplayClient c, string text) { c.Drain(); c.Script(Wire.SayRequest, Wire.Text(text)); }
    bool Said(ReplayClient c, string text) => Wire.Chats(c.Inbox).Any(t => t.Contains(text, StringComparison.OrdinalIgnoreCase));
    SavedCharacter Read() => JsonSerializer.Deserialize<List<SavedCharacter>>(File.ReadAllText(data))!.Single(c => c.Name == hero.Name);
    SavedCharacter ReadFriend() => JsonSerializer.Deserialize<List<SavedCharacter>>(File.ReadAllText(data))!.Single(c => c.Name == helper.Name);
    List<SavedItem> Bag() => Read().Items.Where(i => i.Equipped == 0).ToList();
    var wave = world.Emotes.Values.Single(e => e.Command == "wave");
    bool Emoted(ReplayClient c) => c.Inbox.Any(m => m.Length >= 24 && BitConverter.ToUInt32(m, 0) == 0x1007F &&
        BitConverter.ToUInt64(m, 4) == hero.Id && BitConverter.ToUInt32(m, 20) == wave.Behavior);
    client.Drain(); friend.Drain(); client.Script(0x8205000B, Wire.Integer(wave.Token));
    Check(client.WaitFor(() => Emoted(client), 3), "the native emote menu request plays the installed Wave animation");
    Check(friend.WaitFor(() => Emoted(friend), 3), "a nearby player sees the same emote with the current avatar identity");
    client.Drain(); client.Script(0x8205000B, Wire.Integer(wave.Token));
    Check(client.WaitFor(() => Said(client, "Wait a moment"), 3) && !Emoted(client), "emote spam is rate limited");
    client.Drain(); client.Script(0x8205000B, Wire.Integer(uint.MaxValue));
    Check(client.WaitFor(() => Said(client, "emote is unavailable"), 3), "an unknown emote token cannot request an arbitrary animation");
    void Skill(uint id, ulong target) { client.Drain(); client.Script(Wire.UseSkillRequest, Wire.UseSkill(id, id, target)); }
    Skill(0xA4, hero.Id);
    Check(client.WaitFor(() => Said(client, "requires its combat opening"), 3) && !Read().SkillCooldowns.ContainsKey(0xA4),
        "using Begrudge without its opening is refused before vigor or cooldown is spent");
    Skill(0xA1, hero.Id);
    Check(client.WaitFor(() => Said(client, "Aura of Defense affects Continuator"), 3), "the native skill request applies Aura of Defense");
    Say(client, "@effects"); Check(client.WaitFor(() => Said(client, "Active effects: Aura of Defense"), 3), "active enchantments are visible through @effects");
    Skill(0xA1, hero.Id); Check(client.WaitFor(() => Said(client, "recharging"), 3), "an enchantment respects its saved native cooldown");
    client.Drain(); client.Script(Wire.TrainRequest, Wire.Integer(0x101));
    Check(client.WaitFor(() => Said(client, "species cannot learn"), 3) && !Read().Skills.ContainsKey(0x101), "native training rejects another species' passive profession adept");
    client.Drain(); client.Script(Wire.TrainRequest, Wire.Integer(0x49));
    Check(client.WaitFor(() => Said(client, "trained Enchanter Adept"), 3) && Read().Skills.ContainsKey(0x49), "the matching profession adept can be trained normally");
    var credits = Read().SkillCredits; client.Drain(); client.Script(Wire.TrainRequest, Wire.Integer(0x76));
    Check(client.WaitFor(() => Said(client, "already follow Enchanter"), 3) && Read().SkillCredits == credits && !Read().Skills.ContainsKey(0x76),
        "a second profession is refused without losing skill credits");
    client.Drain(); client.Script(Wire.UntrainRequest, Wire.Integer(0x49));
    Check(client.WaitFor(() => Said(client, "is untrained"), 3) && Read().SkillCredits == credits + enchanter.Credits,
        "normal native untraining returns profession credits");

    byte[] Move(ulong item, uint source, uint target, uint quantity, ulong? owner = null)
    {
        var b = Wire.TakeCorpseItem(owner ?? hero.Id, owner ?? hero.Id, item, source, target);
        BitConverter.GetBytes(quantity).CopyTo(b, 28 + 21 * 4); return b;
    }
    bool Ack(uint error) => Wire.Calls(client.Inbox).Any(c => c.Function == 0x820E0055 && BitConverter.ToUInt32(c.Args, 28 + 33 * 4) == error);
    var original = Bag().First(i => i.Entity == ironTemplate.Entity); var index = (uint)Bag().FindIndex(i => i.Id == original.Id);
    client.Drain(); client.Script(0x820E0049, Move(original.Id, index, 42, original.Quantity));
    Check(client.WaitFor(() => Ack(0), 3) && Bag().Last().Id == original.Id, "native reorder clamps an empty trailing slot to the end of the dense pack");
    Check(!Wire.Calls(client.Inbox).Any(c => c.Function == Wire.InitializeCall), "a native reorder completes without rebuilding the entire inventory");
    index = (uint)Bag().FindIndex(i => i.Id == original.Id);
    var split = Move(original.Id, index, 0, 3); client.Drain(); client.Script(0x820E0049, split);
    Check(client.WaitFor(() => Ack(0), 3) && Bag().Where(i => i.Entity == ironTemplate.Entity).Sum(i => i.Quantity) == 8 &&
        Bag().First().Quantity == 3 && Bag().Single(i => i.Id == original.Id).Quantity == 5, "native splitting conserves all eight material units and inserts the new identity at the requested slot");
    var pack = JsonSerializer.Serialize(Bag()); client.Drain(); client.Script(0x820E0049, split);
    Check(client.WaitFor(() => Ack(1032), 3) && JsonSerializer.Serialize(Bag()) == pack, "replaying a stale split descriptor cannot duplicate items");
    index = (uint)Bag().FindIndex(i => i.Id == original.Id);
    client.Drain(); client.Script(0x820E0049, Move(original.Id, index, 0, 6));
    Check(client.WaitFor(() => Ack(1032), 3) && JsonSerializer.Serialize(Bag()) == pack, "requesting more units than a stack contains changes nothing");
    client.Drain(); client.Script(0x820E0049, Move(original.Id, index, 0, 1, helper.Id));
    Check(client.WaitFor(() => Ack(1032), 3) && JsonSerializer.Serialize(Bag()) == pack, "a forged owner cannot move another character's stack");
    var truncated = Enumerable.Range(0, split.Length).All(length => PackRequest.Read(0x820E0049, split[..length]) is null);
    Check(truncated, "every truncated 2002 pack descriptor is refused");
    var bad = (byte[])split.Clone(); bad[196 + 35] = 1;
    Check(PackRequest.Read(0x820E0049, bad) is null, "an item identity with an object-reference tag is refused");
    var restoredGround = hero.GroundItems.Single().Item.Id;
    Check(client.Transcript.Any(m => m.Length > 16 && BitConverter.ToUInt32(m, 0) == Wire.CreateObject && BitConverter.ToUInt64(m, 4) == restoredGround),
        "a saved ground stack is restored into the scene at server startup");
    friend.Drain(); friend.Script(Wire.UseRequest, Wire.UseObject(restoredGround, helper.Id));
    Check(friend.WaitFor(() => Said(friend, "Picked up Iron (2)"), 3) && Read().GroundItems.Count == 0 &&
        ReadFriend().Items.Where(i => i.Entity == ironTemplate.Entity).Sum(i => i.Quantity) == 2,
        "another player picks up the restored stack and both ownership records change in the same save");
    var dropItem = Bag().First(i => i.Entity == ironTemplate.Entity && i.Quantity == 3);
    var oldDropInstance = BitConverter.ToUInt16(client.Transcript.Last(m => m.Length > 28 && BitConverter.ToUInt32(m, 0) == Wire.CreateObject &&
        BitConverter.ToUInt64(m, 4) == dropItem.Id), 24);
    var dropBytes = Move(dropItem.Id, (uint)Bag().FindIndex(i => i.Id == dropItem.Id), 0, dropItem.Quantity);
    var block = Appearance.Find(hero.Species, hero.Sex)!.Start.Cell & 0xFFFF0000u;
    foreach (var word in new[] { 2, 7, 26 }) BitConverter.GetBytes((ulong)block).CopyTo(dropBytes, 28 + word * 4);
    client.Drain(); client.Script(0x820E0036, dropBytes);
    Check(client.WaitFor(() => Said(client, "Dropped Iron"), 3) && !Bag().Any(i => i.Id == dropItem.Id) && Read().GroundItems.Single().Item.Quantity == 3,
        "the native ground-drop request moves the entire stack from inventory into the atomic saved ground list");
    var dropCreate = client.Inbox.LastOrDefault(m => m.Length > 16 && BitConverter.ToUInt32(m, 0) == Wire.CreateObject && BitConverter.ToUInt64(m, 4) == dropItem.Id);
    Check(dropCreate is not null && BitConverter.ToUInt16(dropCreate, 24) == oldDropInstance + 1,
        "the dropped object uses a new lifetime so the client does not reuse its destroyed inventory instance");
    client.Drain(); client.Script(0x820E0036, dropBytes);
    Check(client.WaitFor(() => Wire.Calls(client.Inbox).Any(c => c.Function == 0x820E005E && BitConverter.ToUInt32(c.Args, 160) != 0), 3) && Read().GroundItems.Count == 1,
        "replaying a ground drop cannot create a second world item");
    friend.Collect(1.2); friend.Drain(); friend.Script(Wire.UseRequest, Wire.UseObject(dropItem.Id, helper.Id));
    Check(friend.WaitFor(() => Said(friend, "Picked up Iron (3)"), 3) && Read().GroundItems.Count == 0 &&
        ReadFriend().Items.Where(i => i.Entity == ironTemplate.Entity).Sum(i => i.Quantity) == 5 &&
        Bag().Where(i => i.Entity == ironTemplate.Entity).Sum(i => i.Quantity) == 5,
        "a nearby player picks up a new drop without duplicating or losing units");

    // Create and join a fellowship through the native 6330 request and chat acceptance, then cast the real fellowship aura.
    using var fellowshipBytes = new MemoryStream();
    using (var writer = new AC2Writer(fellowshipBytes))
    {
        foreach (var word in new uint[] { 1, 0, 5, 1, 0x3585, 0x44000100, 0, 0xFFFF0076 }) writer.Write(word);
        writer.Write("Continuance", System.Text.Encoding.Unicode); writer.Write(0u);
    }
    friend.Script(0x820C001B, fellowshipBytes.ToArray());
    Check(friend.WaitFor(() => Said(friend, "Invite others"), 3), "the support character creates a native fellowship");
    Say(friend, "@invite Continuator"); friend.Collect(.3); client.Collect(.3); Say(client, "@accept");
    Check(client.WaitFor(() => Said(client, "You join Continuance"), 3), "the other character accepts the fellowship invitation");
    friend.Drain(); friend.Script(Wire.UseSkillRequest, Wire.UseSkill(101, 0x69, helper.Id));
    Check(friend.WaitFor(() => Said(friend, "Alacrity affects Sorcerer"), 3), "the fellowship support skill applies to its caster");
    client.Collect(.5); Say(client, "@effects");
    Check(client.WaitFor(() => Said(client, "Alacrity"), 3), "the same native area skill applies its modifier to the nearby fellow");

    var cluster = world.Actors.Values.Where(a => a.IsCreature && !a.Temporary && OutdoorGrid.IsOutdoor(a.At.Cell) && a.Level <= 15 && a.Maximum is >= 250 and <= 600)
        .Select(a => (Primary: a, Others: world.Actors.Values.Where(b => b != a && b.IsCreature && !b.Temporary && b.Level <= 15 &&
            OutdoorGrid.IsOutdoor(b.At.Cell) && WorldPopulation.Distance(a.At, b.At) < 15).ToArray()))
        .FirstOrDefault(c => c.Others.Length >= 2);
    Check(cluster.Primary is not null, "the installed world supplies a creature cluster for a real area-combat replay");
    if (cluster.Primary is { } victim)
    {
        Say(client, "@crit never"); client.Collect(.2);
        client.SendPosition(victim.At.Cell, victim.At.X + 1, victim.At.Y, victim.At.Z); client.Collect(1.5);
        Skill(0xA4, victim.Id);
        Check(client.WaitFor(() => Said(client, "You hit") || Said(client, "attack misses"), 3) && !Said(client, "requires its combat opening"),
            "after Aura of Defense, the real Begrudge combo executes against a living creature");
        client.Collect(1.7); Skill(0xA3, victim.Id);
        Check(client.WaitFor(() => Said(client, "Backstab affects Continuator"), 3), "Backstab installs its own timed user opening, even though the record marks that linker harmful");
        // Since 0.4.53 every creature of the cluster hunts the character and its auto-attack keeps after its target: it stops
        // attacking and the creatures let it go for a while (@calm), so the cluster stays whole and the character alive for the
        // area attack below.
        client.Script(Wire.LeaveCombatRequest, []); Say(client, "@calm"); client.WaitFor(() => Said(client, "Calm:"), 2);
        client.Collect(5.2); Say(client, "@effects");
        Check(client.WaitFor(() => Said(client, "Active effects"), 3) && !Said(client, "Backstab"), "the five-second combat opening expires on the real server tick");
        var staff = Read().Items.Single(i => i.Entity == 0x470007E0);
        client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(staff.Id, hero.Id));
        Check(client.WaitFor(() => Said(client, "Equipped Apprentice Staff"), 3), "the area caster equips its native magic weapon");
        client.Collect(1.7);
        // The area attack's first target: the creature fought so far if it lives on, else another of the cluster.
        var primary = victim.Id;
        foreach (var candidate in new[] { victim }.Concat(cluster.Others))
        {
            client.Drain(); client.Script(Wire.SelectRequest, Wire.Identity(candidate.Id));
            if (client.WaitFor(() => Wire.Selections(client.Inbox).Any(s => s.Id == candidate.Id && s.Health > 0), 1.5)) { primary = candidate.Id; break; }
        }
        var areaHit = false;
        for (var attempt = 0; attempt < 4 && !areaHit; attempt++)
        {
            Skill(0x57, primary); client.Collect(1.7);
            areaHit = Wire.Chats(client.Inbox).Any(t => t.StartsWith("Your Explosion hurts"));
        }
        Check(areaHit, "native Explosion damages a second creature inside its recovered 20-meter radius" + (areaHit ? "" :
            " (told: " + string.Join(" | ", Wire.Chats(client.Inbox).Where(t => t.Contains("Explosion") || t.Contains("range") || t.Contains("flees") ||
                t.Contains("retreats") || t.Contains("at bay") || t.Contains("Select") || t.Contains("Wait")).Distinct().Take(8)) + ")"));
        Say(client, "@start"); client.WaitFor(() => Said(client, "return"), 2);
    }

    // (The creatures the area attack drew may have killed the character first: that was the same death sequence.)
    Say(client, "@die"); Check(client.WaitFor(() => Said(client, "You have died") || Said(client, "You are already dead"), 3),
        "death runs through the normal gameplay path" + (Said(client, "already dead") ? " (a creature's blow came first)" : ""));
    Say(client, "@effects"); Check(client.WaitFor(() => Said(client, "no active effects"), 3), "death clears all temporary enchantments");
    client.LeaveWorld(); client.Collect(.5); client.Drain(); Check(client.EnterWorld(new InstanceId(hero.Id)), "the character re-enters");
    client.SceneRenderingComplete(); client.Collect(.5);
    Check(Bag().Where(i => i.Entity == ironTemplate.Entity).Sum(i => i.Quantity) == 5 && Bag().Single(i => i.Entity == ironTemplate.Entity).Quantity == 5,
        "native stack quantities and reordered pack positions survive relogging");
    ScriptLibrary.Audit(client.Transcript.Concat(friend.Transcript), args[1], Check);
    client.LeaveWorld(); friend.LeaveWorld(); client.Collect(.3); friend.Collect(.3); client.Logoff(); friend.Logoff();
    server.StandardInput.WriteLine("stop"); server.StandardInput.Flush();
    Check(server.WaitForExit(5000) && server.ExitCode == 0, "the advanced gameplay world stops cleanly");
}
finally
{
    if (!server.HasExited) { server.Kill(); server.WaitForExit(); }
    File.WriteAllText(Path.Combine(scratch, "server.stdout.log"), stdout.GetAwaiter().GetResult());
    File.WriteAllText(Path.Combine(scratch, "server.stderr.log"), stderr.GetAwaiter().GetResult());
    Console.WriteLine($"Advanced gameplay evidence: {scratch}");
}
Check(stderr.Result.Length == 0 && !stdout.Result.Contains("WARNING") && !stdout.Result.Contains("Error while serving"), "advanced gameplay produces no server warnings or errors");
Console.WriteLine(failures == 0 ? "ALL ADVANCED GAMEPLAY CHECKS PASSED" : $"{failures} FAILED");
return failures;
