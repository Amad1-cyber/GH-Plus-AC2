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
// (On Kingsland's curve since 0.4.59: the game's 150 and 100 at level 10, KingslandScale.)
Check(unitPlayer.HealthCap == KingslandScale.Health(150, 10) && KingslandScale.Health(150, 10) > KingslandScale.Health(100, 10),
    $"maximum-health modifiers change the same cap used by healing and the client ({unitPlayer.HealthCap})");
unitPlayer.Effects.Clear(); Check(unitPlayer.HealthCap == KingslandScale.Health(100, 10), "removing the modifier restores the original cap");
// Kingsland's curve (0.4.59, your "starter level 1 of 10 HP ... vigor about 25" and "-0.01 to about +20,000"): 10 health and 25
// vigor at level 1, 3.62% more a level; the best blow at level 150 near 20,000. Since 0.4.60 (your "change the decimals back to
// normal numbers") every blow is whole points, at least 1: the number told, floated and taken off health.
var top = KingslandScale.Damage(CriticalHits.Damage((uint)Math.Round((8 + 150 * 2 + 50 * 3 + 10) * 1.5)), 150);
Check(KingslandScale.Health(PlayerProgression.ForNumber(1).Health, 1) == 10 && KingslandScale.Vigor(PlayerProgression.ForNumber(1).Vigor) == 25 &&
      KingslandScale.Damage(10, 1) == 1.00 && KingslandScale.Damage(0.05, 1) == 0.01 && top is > 15_000 and < 25_000,
    $"the curve: 10 health and 25 vigor at level 1, a level 1 blow of the game's 10 is 1.00, the least is 0.01, the best at level 150 {KingslandScale.Shown(top)}");
uint pool = 10;
var first = KingslandScale.Points(pool, 0.73); pool -= first; var second = KingslandScale.Points(pool, 2.5); pool -= second;
var last = KingslandScale.Points(pool, 1204.5);
Check(first == 1 && second == 3 && pool == 6 && last == 6 && KingslandScale.Whole(0.01) == 1 && KingslandScale.Whole(0) == 0 &&
      KingslandScale.Floating(0.73) == 1 && KingslandScale.Floating(2.5) == 3 && KingslandScale.Shown(1204.5) == "1,205" && KingslandScale.Shown(0.73) == "1",
    $"blows are whole points: 0.73 takes 1, 2.5 takes 3 (health {pool}), a blow larger than what is left takes the rest; told and floated as 1, 3 and 1,205");
// The 2002 vitals (0.4.93, your "if the game world and players and creatures did not have the current health system and vigor system at low points, disable it and
// re-enable the 2002 version of vitals"): this process runs with the curve ON (KingslandMode), so the shipped default is checked by converting a character saved on it
// back to the game's own units, and forward again: health divided by the curve at its level, vigor times 4, the rolled start and the starting weapon's 1 to 2 gone.
{
    var saved = new SavedCharacter { Level = 10, MaxHealth = 150, VitalsScale = 1, Health = KingslandScale.Health(150, 10), Vigor = KingslandScale.Vigor(100), StartHealth = 14, StartVigor = 11 };
    saved.Items.Add(new SavedItem { Name = "Sapling Bow", DamageLow = 1, DamageHigh = 2, Text = "A bow. A starting weapon: 1 to 2 damage a blow." });
    saved.Items.Add(new SavedItem { Name = "Iron Dagger", DamageLow = 0, DamageHigh = 0, Text = "A dagger." });
    var back = KingslandScale.Convert(saved, 0);
    Check(back && saved.VitalsScale == 0 && saved.Health is >= 148 and <= 154 && saved.Vigor == 100 && saved.StartHealth == 0 && saved.StartVigor == 0 &&
          saved.Items[0] is { DamageLow: 0, DamageHigh: 0, Text: "A bow." } && saved.Items[1].Text == "A dagger.",
        $"a character saved on the curve comes back to the game's own units: health {saved.Health} (the game's 150), vigor {saved.Vigor} (100), no rolled start, its starting bow at its own damage ({saved.Items[0].Text})");
    Check(!KingslandScale.Convert(saved, 0), "and a character already in them is left alone");
    var forward = KingslandScale.Convert(saved, 1);
    Check(forward && saved.VitalsScale == 1 && saved.Health is >= 20 and <= 22,
        $"and goes up onto the curve again when the host turns it on ({saved.Health} of the game's 152 at level 10)");
    var dead = new SavedCharacter { Level = 30, VitalsScale = 1, Health = 0, Vigor = 0 };
    KingslandScale.Convert(dead, 0);
    Check(dead.Health == 0 && dead.VitalsScale == 0, "a dead character stays dead through the change");
}
// Weapons (0.4.60, your "fix server load weapon speed" and "fix damage with weapons"): each kind its pace and average blow;
// over time every armed kind does what the standard 1.5-second blow did (within 2%), bare hands half; a GM's attack 500.
var kinds = new[] { Weapons.Quick, Weapons.OneHanded, Weapons.TwoHanded, Weapons.Steady };
Check(Weapons.Of(64u) == Weapons.Quick && Weapons.Of(2u) == Weapons.OneHanded && Weapons.Of(524288u) == Weapons.TwoHanded && Weapons.Of(4u) == Weapons.Steady &&
      Weapons.Of(0u) == Weapons.BareHands && kinds.All(k => Math.Abs(k.Average / k.Seconds * Weapons.Standard - 1) < 0.02) &&
      Math.Abs(Weapons.BareHands.Average - 0.5) < 1e-9 && GameMasterRules.Blow == 500,
    $"weapons: {string.Join("; ", kinds.Append(Weapons.BareHands).Select(k => $"{k.Name} {k.Average:0.###} of a standard blow every {k.Seconds:0.##} s"))}; a GM's attack {GameMasterRules.Blow}");
// 0.4.66 (your "weapons must damage range like 2-4 damage per hit and so on not 2 to 2"): a blow is whole points anywhere in its
// average's range, a third either way and at least a point: 3 is 2-4, 6 is 4-8, 30 is 20-40, 1.2 is 1-2; the least blow is 1, never 0.
var rolled = Enumerable.Range(0, 3000).Select(_ => Weapons.Roll(3.0)).ToList();
Check(Weapons.Range(3.0) == (2u, 4u) && Weapons.Range(6.0) == (4u, 8u) && Weapons.Range(30.0) == (20u, 40u) && Weapons.Range(1.2) == (1u, 2u) &&
      Weapons.Range(0.3) == (1u, 1u) && Weapons.Range(0) == (0u, 0u) && rolled.All(b => b is >= 2 and <= 4) && rolled.Distinct().Count() == 3 &&
      Math.Abs(rolled.Average(b => (double)b) - 3) < 0.1,
    $"a blow's range is its average a third either way, in whole points: 3 is {Weapons.Range(3.0)}, 6 {Weapons.Range(6.0)}, 30 {Weapons.Range(30.0)}, 1.2 {Weapons.Range(1.2)}; " +
    $"3,000 blows averaging 3 land on {string.Join(", ", rolled.Distinct().Order())}, {rolled.Average(b => (double)b):0.00} on average");
var multi = auraEffect with { Stats = [0x30129], Multiplicative = true };
Check(Math.Abs(SkillEffect.Modify([Active(multi, .7f)], 0x30129, 1) - .7) < .0001,
    "fractional attack-speed multipliers are retained without rounding to whole numbers");
// GM mode (0.4.59, your "a "GM" mode, high hp/defense/gold" for the Admin's characters): ten times the level's health in both
// maxima the game is told (vitae still takes its share), four times the defence against a creature's blow, a tenth of the blow.
var master = new SavedCharacter { Level = 10, MaxHealth = 100, Health = 100 };
var landsOnAnyone = CombatRules.CreatureHitChance(unitEnemy, master);
master.GameMaster = true;
Check(master.RawHealth == KingslandScale.Health(1000, 10) && master.HealthCap == KingslandScale.Health(1000, 10),
    $"GM mode: ten times the level's health ({master.RawHealth}, cap {master.HealthCap})");
master.VitaePenalty = 5;
Check(master.HealthCap == KingslandScale.Health(950, 10), $"and vitae still takes its share of it ({master.HealthCap})");
var landsOnMaster = CombatRules.CreatureHitChance(unitEnemy, master);
Check(Math.Abs(landsOnAnyone - 0.75) < 0.001 && Math.Abs(landsOnMaster - 0.45) < 0.001,
    $"a creature of the same level lands {landsOnAnyone:P0} of its blows on anyone, {landsOnMaster:P0} on a Game Master");
Check(ArmourRule.Percent(GameMasterRules.ArmourBonus) == 10 && ArmourRule.Reduce(200, GameMasterRules.ArmourBonus) == 20,
    $"GM armour lets a tenth of a blow through ({ArmourRule.Reduce(200, GameMasterRules.ArmourBonus)} of 200)");
master.GameMaster = false;
Check(master.RawHealth == KingslandScale.Health(100, 10) && master.HealthCap == KingslandScale.Health(95, 10) &&
      Math.Abs(CombatRules.CreatureHitChance(unitEnemy, master) - landsOnAnyone) < 0.001,
    "out of GM mode the same character is like anyone else");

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
// Group healing (build 201): the installed catalog's fellowship heals are the Lugian Sage's Bolster Life (0x124) and the Tumerok Healer's
// Restorative Zone (0x28A), area skills marked not harmful and not an attack (0x200) that restore health at once (Healing Area, 0x1E2, lacks
// that mark and is used as an attack). A third character, a Lugian Sage, casts Bolster Life. The catalog names no vigor cost for any skill
// (each record's is 0), so no skill use is refused for low vigor in Kingsland: with no vigor left the heal still works.
var groupHeal = world.Skills.Values.Where(s => s.AreaRadius > 0 && (s.ActiveFlags & 0x400) == 0 && (s.ActiveFlags & 0x200) != 0 && s.RequiredEffects.Length == 0 &&
        s.TargetEffects.Select(id => world.Effects.GetValueOrDefault(id)).OfType<SkillEffect>()
            .Any(e => e.Kind == EffectKind.InstantVital && e.Vital == 1 && !e.Harmful && e.At(1) > 0) &&
        ProfessionRules.Refusal(2, [], s) is null)
    .OrderBy(s => s.Id).FirstOrDefault();
var costly = world.Skills.Values.Count(s => KingslandScale.Vigor(s.Vigor) > 0);
Check(groupHeal is not null, $"the installed catalog has a fellowship heal a Lugian can train ({groupHeal?.Name} 0x{groupHeal?.Id:X}, {groupHeal?.AreaRadius} m)");
var sage = Seed("Sagewise", 3); sage.Species = SpeciesType.Lugian;
if (groupHeal is not null) sage.Skills[groupHeal.Id] = 1;
File.WriteAllText(data, JsonSerializer.Serialize(new[] { hero, helper, sage }));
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
    // The fellowship heal (build 201, the 1.0.00 list's "group healing, interruption and low-vigor refusals"): the Sage joins the fellowship;
    // stunned, its heal is interrupted (refused, nothing restored, no recharge started); then, with no vigor left, aimed at the hero, it
    // restores the hero and the Sage.
    if (groupHeal is not null)
    {
        using var sageClient = new ReplayClient(port);
        Check(sageClient.Connect() is null && sageClient.EnterWorld(new InstanceId(sage.Id)), "a Lugian Sage, a third character, enters the world");
        sageClient.SceneRenderingComplete(); sageClient.Collect(1.5);
        if (Read().Position is { } heroAt) sageClient.SendPosition(heroAt.Cell, heroAt.X + 1, heroAt.Y, heroAt.Z, exactCell: true);
        sageClient.Collect(5.4); client.Collect(0.3);
        Say(friend, "@invite Sagewise"); friend.Collect(.3); sageClient.Collect(.3); Say(sageClient, "@accept");
        Check(sageClient.WaitFor(() => Said(sageClient, "You join Continuance"), 3), "the Sage joins the fellowship");
        bool Restored(ReplayClient c) => Wire.Chats(c.Inbox).Any(t => t.Contains($"{groupHeal.Name} restores"));
        Say(sageClient, "@stun 3"); sageClient.WaitFor(() => Said(sageClient, "You are stunned for 3"), 2);
        client.Drain(); sageClient.Drain(); sageClient.Script(Wire.UseSkillRequest, Wire.UseSkill(103, groupHeal.Id, hero.Id));
        Check(sageClient.WaitFor(() => Said(sageClient, "You are stunned."), 3) && !Restored(sageClient) && !Restored(client),
            $"stunned, the Sage's {groupHeal.Name} is interrupted: refused, nothing restored");
        sageClient.Collect(3.2);
        Say(sageClient, "@vigor 0"); sageClient.WaitFor(() => Said(sageClient, "Your vigor is 0"), 2);
        Say(client, "@hurt 50"); client.WaitFor(() => Said(client, "You lose health"), 2);
        Say(sageClient, "@hurt 50"); sageClient.WaitFor(() => Said(sageClient, "You lose health"), 2);
        client.Drain(); sageClient.Drain(); sageClient.Script(Wire.UseSkillRequest, Wire.UseSkill(104, groupHeal.Id, hero.Id));
        bool Healed(ReplayClient c, string start) => Wire.Chats(c.Inbox).Any(t => t.StartsWith(start, StringComparison.Ordinal) && !t.Contains("restores 0 "));
        var both = sageClient.WaitFor(() => Healed(sageClient, $"Your {groupHeal.Name} restores") && Healed(sageClient, $"{groupHeal.Name} restores"), 3) &&
                   client.WaitFor(() => Healed(client, $"{sage.Name}'s {groupHeal.Name} restores"), 2);
        Check(both && costly == 0, $"once the stun is over, {groupHeal.Name} aimed at the hero restores the hero and the Sage, no recharge left by the refusal, " +
            $"with no vigor left ({costly} of {world.Skills.Count} skills name a vigor cost) ({string.Join(" | ", Wire.Chats(sageClient.Inbox).Take(3))})");
        Say(sageClient, "@vigor 100000"); sageClient.Collect(0.3);
        sageClient.LeaveWorld(); sageClient.Collect(0.4); sageClient.Logoff();
    }

    // The game's 250 to 600 health, on Kingsland's curve at the creature's level (0.4.59).
    var cluster = world.Actors.Values.Where(a => a.IsCreature && !a.Temporary && OutdoorGrid.IsOutdoor(a.At.Cell) && a.Level <= 15 &&
            a.Maximum >= KingslandScale.Health(250, a.Level) && a.Maximum <= KingslandScale.Health(600, a.Level))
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
        client.Collect(1.7);
        // On Kingsland's curve (0.4.59) a level 50 striker's blows weigh more against a level 15 creature: Begrudge may have felled
        // it, and since 0.4.66 (every blow within a third of its average) its area blows may fell the cluster too. Backstab then goes
        // to another living creature: of the cluster first, else any within 40 m, the character beside it.
        var opened = victim;
        var nearby = world.Actors.Values.Where(b => b != victim && !cluster.Others.Contains(b) && b.IsCreature && !b.Temporary && b.Level <= 15 &&
            OutdoorGrid.IsOutdoor(b.At.Cell) && WorldPopulation.Distance(victim.At, b.At) < 40).OrderBy(b => WorldPopulation.Distance(victim.At, b.At)).Take(6);
        foreach (var candidate in new[] { victim }.Concat(cluster.Others).Concat(nearby))
        {
            client.Drain(); client.Script(Wire.SelectRequest, Wire.Identity(candidate.Id));
            if (client.WaitFor(() => Wire.Selections(client.Inbox).Any(s => s.Id == candidate.Id && s.Health > 0), 1.5)) { opened = candidate; break; }
        }
        // The first target can have moved while the combo/selection completes, even when it is still alive.
        // Refresh our position for either target so Backstab tests its opening rule, not stale range.
        // Beside where it is now (its last position told to the game), not its spawn point: it may be on its way to the character (build 201).
        var openedNow = Wire.PositionsOf(client.Transcript, opened.Id).Select(p => ((uint, float, float, float)?)p).LastOrDefault() ?? (opened.At.Cell, opened.At.X, opened.At.Y, opened.At.Z);
        client.SendPosition(openedNow.Item1, openedNow.Item2 + 1, openedNow.Item3, openedNow.Item4); client.Collect(1.0);
        Skill(0xA3, opened.Id);
        Check(client.WaitFor(() => Said(client, "Backstab affects Continuator"), 3), "Backstab installs its own timed user opening, even though the record marks that linker harmful" +
            (Said(client, "Backstab affects Continuator") ? "" : $" (on {opened.Name}, level {opened.Level}{(opened == victim ? ", Begrudge's own target" : "")}; told: {string.Join(" | ", Wire.Chats(client.Inbox).Take(6))})"));
        // Since 0.4.53 every creature of the cluster hunts the character and its auto-attack keeps after its target: it stops
        // attacking and the creatures let it go for a while (@calm), so the cluster stays whole and the character alive for the
        // area attack below.
        client.Script(Wire.LeaveCombatRequest, []); Say(client, "@calm"); client.WaitFor(() => Said(client, "Calm:"), 2);
        client.Collect(5.2); Say(client, "@effects");
        Check(client.WaitFor(() => Said(client, "Active effects"), 3) && !Said(client, "Backstab"), "the five-second combat opening expires on the real server tick");
        var staff = Read().Items.Single(i => i.Entity is 0x47000F0A or 0x470007E0); // the stave since 1.0.1 (the orb before)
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
Check(ReplayClient.CrashRisks.Count == 0, "nothing the 2002 game would crash on was sent" + string.Concat(ReplayClient.CrashRisks.Distinct().Select(r => $"; {r}")));
Console.WriteLine(failures == 0 ? "ALL ADVANCED GAMEPLAY CHECKS PASSED" : $"{failures} FAILED");
return failures;
