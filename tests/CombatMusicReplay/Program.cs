using System.Diagnostics;
using System.Text.Json;
using AC2RE.Definitions;
using GameplayReplay;
using MODAC2.Server;

if (args.Length < 2) { Console.WriteLine("Usage: CombatMusicReplay <server.exe> <game folder> [port]"); return 2; }
var port = args.Length > 2 ? int.Parse(args[2]) : 29680;
var scratch = Path.Combine(Path.GetTempPath(), "modac2-combat-music-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(scratch);
var data = Path.Combine(scratch, "characters.json");
var failures = 0;
void Check(bool ok, string text) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {text}"); if (!ok) failures++; }
LiveWorld.SetNow(new DateTime(2026, 11, 1, 12, 0, 0));
var world = WorldPopulation.Load(args[1]);
var appearance = Appearance.Find(SpeciesType.Human, SexType.Male)!;
var instrument = world.ItemTemplates.Values.FirstOrDefault(i => GameServer.IsMusicInstrument(i) &&
    world.Animations.Supports(appearance.Visual, i.CombatMode, 0x410000A6));
Check(instrument is not null, "the installed catalog supplies a Human instrument and tune 1 animation");
if (instrument is null) return 1;
var sword = world.ItemTemplates[0x470007EE];
SavedItem Gear(SavedItem template, ulong sequence, uint slot) => new() { Id = 0x8180000000000000 | sequence,
    Entity = template.Entity, Visual = template.Visual, Name = template.Name, Mask = template.Mask,
    Hand = template.Hand, Implement = template.Implement, CombatMode = template.CombatMode, Equipped = slot };
var music = Gear(instrument, 101, 0x40); var main = Gear(sword, 102, 0); var off = Gear(sword, 103, 0x80);
var hero = new SavedCharacter { Id = new InstanceId(InstanceId.IdType.Player, 1).id, Account = ReplayClient.Account,
    Name = "Performer", Species = SpeciesType.Human, Sex = SexType.Male, Class = ClassType.Warrior,
    Level = 20, Health = 5000, MaxHealth = 5000, Vigor = 5000, MaxVigor = 5000, Position = appearance.Start,
    StarterGearGranted = true, Items = [music, main, off], NextItemSequence = 1000 };
var witness = new SavedCharacter { Id = new InstanceId(InstanceId.IdType.Player, 2).id, Account = ReplayClient.Account,
    Name = "Listener", Species = SpeciesType.Human, Sex = SexType.Male, Class = ClassType.Warrior,
    Health = 5000, MaxHealth = 5000, Position = appearance.Start, StarterGearGranted = true };
Check(GameServer.OffhandWeapon(hero) is null, "an instrument with an off-hand sword cannot make a secondary strike");
hero.Items[0].Equipped = 0; main.Equipped = 0x40;
Check(GameServer.OffhandWeapon(hero)?.Id == off.Id, "two one-handed melee weapons enable the secondary strike");
main.Equipped = 0; music.Equipped = 0x40;
Check(!GameServer.OneHandMelee(new SavedItem { Implement = 4, CombatMode = 0x41000010 }) &&
    !GameServer.OneHandMelee(new SavedItem { Implement = 0, CombatMode = 0 }), "bows and shields cannot become off-hand weapons");
File.WriteAllText(data, JsonSerializer.Serialize(new[] { hero, witness }));
using var server = new Process { StartInfo = new ProcessStartInfo(Path.GetFullPath(args[0])) {
    UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true } };
foreach (var arg in new[] { "--bind", "127.0.0.1", "--port", port.ToString(), "--dats", args[1], "--data", data,
    "--dev", "--movecheck", "log", "--live-now", "2026-11-01 12:00" }) server.StartInfo.ArgumentList.Add(arg);
server.Start(); var stdout = server.StandardOutput.ReadToEndAsync(); var stderr = server.StandardError.ReadToEndAsync();
try
{
    var deadline = DateTime.UtcNow.AddSeconds(30);
    while (!server.HasExited && !System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(p => p.Port == port + 1) && DateTime.UtcNow < deadline) Thread.Sleep(100);
    using var client = new ReplayClient(port); using var friend = new ReplayClient(port);
    Check(client.Connect() is null && client.EnterWorld(new InstanceId(hero.Id)), "the performer enters the scratch world");
    client.SceneRenderingComplete(); client.Collect(1.3);
    Check(friend.Connect() is null && friend.EnterWorld(new InstanceId(witness.Id)), "a nearby listener enters the same world");
    friend.SceneRenderingComplete(); friend.Collect(1.3); client.Collect(.3);
    void Say(string text) { client.Drain(); client.Script(Wire.SayRequest, Wire.Text(text)); }
    bool Said(string text) => Wire.Chats(client.Inbox).Any(t => t.Contains(text, StringComparison.OrdinalIgnoreCase));
    bool Behavior(ReplayClient c, uint opcode) => c.Inbox.Any(m => m.Length >= (opcode == 0x1007F ? 24 : 20) &&
        BitConverter.ToUInt32(m) == opcode && BitConverter.ToUInt64(m, 4) == hero.Id &&
        BitConverter.ToUInt32(m, opcode == 0x1007F ? 20 : 16) == 0x410000A6);
    Say("@music 11"); Check(client.WaitFor(() => Said("@music 1 through"), 3) && !Behavior(client, 0x1007F), "invalid tune numbers cannot start arbitrary behaviors");
    friend.Drain(); Say("@music 1");
    Check(client.WaitFor(() => Behavior(client, 0x1007F), 3), $"@music 1 starts the installed performance on {instrument.Name}");
    Check(friend.WaitFor(() => Behavior(friend, 0x1007F), 3), "a nearby player receives the same performance animation");
    Say("@music 1"); Check(client.WaitFor(() => Said("Wait a moment"), 3), "performance changes are rate limited");
    friend.Drain(); Say("@music stop");
    Check(client.WaitFor(() => Behavior(client, 0x10080), 3) && friend.WaitFor(() => Behavior(friend, 0x10080), 3), "stopping music ends the native behavior for performer and listener");
    client.Collect(1.1); Say("@music 1"); client.WaitFor(() => Behavior(client, 0x1007F), 3);
    client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(main.Id, hero.Id));
    Check(client.WaitFor(() => Said("Equipped Rusty Sword") && Behavior(client, 0x10080), 3), "swapping the instrument for a sword stops the active performance");
    client.Collect(1.1); Say("@music 1"); Check(client.WaitFor(() => Said("musical instrument in your main hand"), 3), "a sword cannot perform an instrument tune");

    var target = world.Actors.Values.First(a => a.IsCreature && !a.Temporary && OutdoorGrid.IsOutdoor(a.At.Cell) && a.Level <= 15 && a.Maximum >= 150);
    var at = OutdoorGrid.Offset(target.At.Cell, target.At.X, target.At.Y, 1, 0);
    client.SendPosition(at.Cell, at.X, at.Y, target.At.Z); friend.SendPosition(at.Cell, at.X, at.Y, target.At.Z);
    client.Collect(1.5); friend.Collect(.5); client.Drain(); friend.Drain();
    client.Script(Wire.EnterCombatRequest, Wire.Identity(target.Id));
    Check(client.WaitFor(() => Said("off-hand weapon hits") || Said("off-hand attack misses"), 8), "a basic dual-wield attack independently resolves the off-hand strike against a living creature");
    friend.Collect(.3);
    Check(friend.Inbox.Count(m => m.Length > 16 && BitConverter.ToUInt32(m) == 0x100A8 && BitConverter.ToUInt64(m, 4) == hero.Id) >= 2,
        "a nearby player receives both attack stories");
    client.Script(Wire.LeaveCombatRequest, []);
    ScriptLibrary.Audit(client.Transcript.Concat(friend.Transcript), args[1], Check);
    client.LeaveWorld(); friend.LeaveWorld(); client.Collect(.3); friend.Collect(.3); client.Logoff(); friend.Logoff();
    server.StandardInput.WriteLine("stop"); server.StandardInput.Flush();
    Check(server.WaitForExit(5000) && server.ExitCode == 0, "the combat/music server stops cleanly");
}
finally
{
    if (!server.HasExited) { server.Kill(); server.WaitForExit(); }
    File.WriteAllText(Path.Combine(scratch, "server.log"), stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult());
    Console.WriteLine($"Combat/music evidence: {scratch}");
}
Check(stderr.Result.Length == 0 && !stdout.Result.Contains("WARNING") && !stdout.Result.Contains("Error while serving"), "combat and music produce no server warnings or errors");
Check(ReplayClient.CrashRisks.Count == 0, "nothing the 2002 game would crash on was sent" + string.Concat(ReplayClient.CrashRisks.Distinct().Select(r => $"; {r}")));
Console.WriteLine(failures == 0 ? "ALL COMBAT/MUSIC CHECKS PASSED" : $"{failures} FAILED");
return failures == 0 ? 0 : 1;
