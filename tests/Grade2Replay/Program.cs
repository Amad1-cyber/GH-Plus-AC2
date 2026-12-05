using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using AC2RE.Definitions;
using GameplayReplay;
using MODAC2.Server;
using MODAC2.WorldCraft;

var failures = 0;
void Check(bool ok, string text) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {text}"); if (!ok) failures++; }
SceneLifetimeChecks.Run(Check);
CharacterSaveChecks.Run(Check);
await TunnelFrameChecks.Run(Check);
var hostileList = new byte[24];
BitConverter.GetBytes((uint)NetPacket.Flag.NAK).CopyTo(hostileList, 4);
BitConverter.GetBytes((ushort)4).CopyTo(hostileList, 16);
BitConverter.GetBytes(1_000_000_000u).CopyTo(hostileList, 20);
try { PacketFraming.Validate(hostileList); Check(false, "hostile acknowledgement list rejected"); }
catch (InvalidDataException) { Check(true, "hostile acknowledgement counts are rejected before the packet parser allocates memory"); }
using (var bounded = new PacketReader(new MemoryStream(new byte[4])))
{
    try { bounded.ReadBytes(1_000_000_000); Check(false, "hostile byte-array length rejected"); }
    catch (InvalidDataException) { Check(true, "packet byte-array allocations cannot exceed the actual datagram"); }
}
var window = new ReceiveWindow();
window.Receive(2); window.Receive(4);
Check(window.Contiguous == 2 && window.Missing().SequenceEqual(new uint[] { 3 }), "a gap is requested and never acknowledged past");
window.Receive(3);
Check(window.Contiguous == 4 && window.Missing().Count == 0 && !window.Receive(3), "late delivery closes the gap; duplicate packets cannot repeat actions");
Check(!window.Receive(uint.MaxValue) && window.Contiguous == 4, "an out-of-window sequence cannot expand receive memory or jump the acknowledgement");
var queue = new BlobQueue();
NetBlobFrag Fragment(ulong sequence, ushort index = 0, ushort count = 1) => new() {
    blobId = new(NetBlobId.Flag.NONE, OrderingType.UNORDERED, 0, sequence), fragIndex = index, fragCount = count,
    queueId = NetQueue.EVENT, payload = [(byte)sequence] };
queue.Add(Fragment(1)); queue.Add(Fragment(1));
Check(!queue.TryDequeue(out _), "complete messages wait for a missing predecessor");
queue.Add(Fragment(0));
Check(queue.TryDequeue(out var zero) && zero.payload[0] == 0 && queue.TryDequeue(out var one) && one.payload[0] == 1 && !queue.TryDequeue(out _),
    "reordered messages are delivered once, in order");
try { queue.Add(Fragment(2, 5, 2)); Check(false, "invalid fragment index rejected"); }
catch (InvalidDataException) { Check(true, "invalid fragment index rejected before assembly"); }
queue.Add(Fragment(2, 0, 2));
try { queue.Add(Fragment(2, 1, 3)); Check(false, "conflicting fragments rejected"); }
catch (InvalidDataException) { Check(true, "a fragment cannot change a message's declared count"); }
var hero = new SavedCharacter { Level = 10 };
var enemy = new WorldActor { Type = 0x1004F, Level = 10, At = new(0x75B90031, 10, 10, 10, 0), SpawnAt = new(0x75B90031, 10, 10, 10, 0), Homesick = 8 };
var chance = CombatRules.PlayerHitChance(hero, enemy);
hero.Skills[7] = 20;
Check(CombatRules.PlayerHitChance(hero, enemy) > chance, "raising the matching attack rating improves hit chance at the same player level");
Check(CombatRules.PlayerHitChance(hero, enemy, 12, 13) == chance, "raising melee rating does not improve missile hit chance");
enemy.At = enemy.At with { X = 25 };
Check(CreatureAggression.BeyondLeash(enemy) && !CreatureAggression.AtHome(enemy), "leash and home checks use the creature's spawn position");
enemy.At = enemy.SpawnAt; enemy.Health = 100; enemy.Perception = 100;
Check(CreatureAggression.WouldAttack(enemy, hero, 30) && !CreatureAggression.WouldAttack(enemy, hero, 49),
    "alert creatures notice players beyond 24 metres but never beyond the 48 metre cap");
enemy.Perception = 15;
Check(!CreatureAggression.WouldAttack(enemy, hero, 16), "wider notice preserves a creature's shorter native perception");
// Kingsland's creature behaviour since 0.4.53: hostile on sight at any level, stalking further than the native leash, fleeing.
enemy.Level = 30;
Check(CreatureAggression.WouldAttack(enemy, new SavedCharacter { Level = 1 }, 10), "a creature turns hostile on sight whatever the levels (level 30 against level 1)");
enemy.At = enemy.SpawnAt with { X = 10 + 150 };
Check(CreatureAggression.BeyondLeash(enemy) && !CreatureAggression.BeyondStalk(enemy), "past its native 8 m leash, a creature still hunts 150 m from home");
enemy.At = enemy.SpawnAt with { X = 10 + 170 };
Check(CreatureAggression.BeyondStalk(enemy), "it gives up the hunt beyond 160 m from home");
enemy.At = enemy.SpawnAt; enemy.Maximum = 100; enemy.Health = 15;
Check(CreatureAggression.ShouldFlee(enemy), "at 15% of its health a creature flees");
enemy.Health = 16;
Check(!CreatureAggression.ShouldFlee(enemy), "at 16% it fights on");
enemy.Health = 10; enemy.Fled = true;
Check(!CreatureAggression.ShouldFlee(enemy), "it flees once a life");
enemy.Fled = false; enemy.WardenOf = "the Arwic Mines";
Check(!CreatureAggression.ShouldFlee(enemy), "a dungeon's warden never flees");
enemy.WardenOf = null; enemy.Temporary = true;
Check(!CreatureAggression.ShouldFlee(enemy), "nor does a world event's creature");
enemy.Temporary = false; enemy.At = enemy.SpawnAt with { Cell = 0x75B90105 };
Check(!CreatureAggression.ShouldFlee(enemy), "indoors (no walls known) it turns at bay instead");
var away = CreatureAggression.AwayFrom(new(0x75B90001, 10, 10, 0, 0), new(0x75B90001, 5, 10, 0, 0), 30);
Check(away.Cell == 0x75B90011 && MathF.Abs(away.X - 40) < 0.01f && MathF.Abs(away.Y - 10) < 0.01f,
    $"a fleeing creature runs straight away from its attacker, into the next cell (0x{away.Cell:X8} {away.X:0.0},{away.Y:0.0})");
var edge = CreatureAggression.AwayFrom(new(0x75B90039, 150, 10, 0, 0), new(0x75B90039, 140, 10, 0, 0), 30);
Check(edge.Cell == 0x76B90009 && MathF.Abs(edge.X - 20) < 0.01f, $"and across a landblock's edge (0x{edge.Cell:X8} {edge.X:0.0})");

using (var receiving = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
using (var sending = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
{
    receiving.Bind(new IPEndPoint(IPAddress.Loopback, 0)); receiving.ReceiveTimeout = 2000;
    var c = new Connection(1, 1, "test", (IPEndPoint)receiving.LocalEndPoint!); c.Connect();
    c.Send(Script2002.Chat("reliable-original")); c.Flush(sending, 100, .1f);
    var buffer = new byte[2048]; int length = receiving.Receive(buffer);
    var original = buffer[..length]; var sequence = BitConverter.ToUInt32(original);
    c.Flush(sending, 103, 3);
    length = receiving.Receive(buffer);
    Check(BitConverter.ToUInt32(buffer) == sequence && (BitConverter.ToUInt32(buffer, 4) & 1) != 0,
        "unacknowledged server traffic is resent after a timeout, retaining its packet sequence");
    c.Acknowledge(sequence); c.Flush(sending, 106, 6);
    var retransmitted = false;
    while (receiving.Available > 0) { receiving.Receive(buffer); retransmitted |= BitConverter.ToUInt32(buffer) == sequence && (BitConverter.ToUInt32(buffer, 4) & 1) != 0; }
    Check(!retransmitted, "acknowledging a packet ends its scheduled retransmissions");
}
// 0.4.53: a loot window that is open is closed before its container is destroyed. The 2002 game crashed (ac2client+0x3F72D)
// some seconds after an empty corpse whose window was still open left its view (a recall, a death and Resurrect).
{
    var looter = new Connection(2, 1, "looter", new IPEndPoint(IPAddress.Loopback, 9)); looter.Connect();
    const ulong corpseId = 0x8140DD0000001234;
    looter.Visible.Add(corpseId); // the game shows the corpse (a loot window is only ever about one it shows: 0.4.66, below)
    looter.Send(Script2002.OpenedLoot(corpseId, []));
    Check(looter.OpenLoot == corpseId, "the server follows the loot window it opens, also an empty one");
    looter.Send(new RawMessage(0x100C2, OrderingType.UNORDERED, [.. BitConverter.GetBytes(corpseId), 1, 0, 0, 0]));
    Check(looter.OpenLoot == 0, "destroying a corpse whose window is open closes the window first");
    looter.Send(Script2002.OpenedLoot(corpseId, [])); looter.Send(Script2002.ClosedLoot(corpseId));
    Check(looter.OpenLoot == 0, "a window the server closes is no longer followed");
    looter.Send(Script2002.OpenedLoot(corpseId, [])); looter.Send(new RawMessage(0x100C2, OrderingType.UNORDERED, [.. BitConverter.GetBytes(corpseId + 1), 1, 0, 0, 0]));
    Check(looter.OpenLoot == corpseId, "destroying another object leaves the window open");
    looter.ForgetScene();
    Check(looter.OpenLoot == 0 && looter.Visible.Count == 0, "a scene the game no longer has (world entry or exit) takes its open window with it");
}
// 0.4.66: a loot window call never names a container the game does not show. Its handler looks the container up and calls a method
// of it, and a corpse taken from the view a moment before is still found, freed: the game crashed (ac2client+0x3F72D, 30 November
// 12:54, an @tp after Resurrect closing the window of the player's own death corpse). Only the shown corpse's call goes out.
using (var receiving = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
using (var sending = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
{
    receiving.Bind(new IPEndPoint(IPAddress.Loopback, 0)); receiving.ReceiveTimeout = 500;
    var viewer = new Connection(3, 1, "viewer", (IPEndPoint)receiving.LocalEndPoint!); viewer.Connect();
    const ulong goneId = 0x8140DD0000005678, shownId = 0x8140DD000000ABCD;
    viewer.Visible.Add(shownId);
    viewer.Send(Script2002.ClosedLoot(goneId)); viewer.Send(Script2002.OpenedLoot(goneId, [])); viewer.Send(Script2002.ClosedLoot(shownId));
    viewer.Flush(sending, 100, .1f);
    var wire = new List<byte>(); var buffer = new byte[4096];
    try { while (true) { var length = receiving.Receive(buffer); wire.AddRange(buffer[..length]); } } catch (SocketException) { }
    var sent = wire.ToArray();
    Check(sent.AsSpan().IndexOf(BitConverter.GetBytes(shownId)) >= 0 && sent.AsSpan().IndexOf(BitConverter.GetBytes(goneId)) < 0 && viewer.OpenLoot == 0,
        $"a loot window call for a corpse the game does not show is not sent, and one for a shown corpse is ({sent.Length} bytes sent)");
}
// 0.4.55: the 2002 map's coordinates (east = (landblock x * 160 + x) / 204 - 100, north likewise from y), checked against the
// map's own "Ruins of Old Cragstone (30.5N, 5.6W)" (its map note's cell 963, 1331) and two quest-givers' recorded coordinates.
{
    // The map note's cell (963, 1331) is 19,260 m east and 26,620 m north: landblock 0x78A6 (120, 166), 60 m into each.
    var (cn, ce) = GameServer.MapCoordinates(new Placement(0x78A6001C, 60, 60, 0, 0));
    Check(GameServer.FormatMapCoordinates(cn, ce) == "30.5N, 5.6W", $"the map note of the Ruins of Old Cragstone is at 30.5N, 5.6W, as the map shows it ({GameServer.FormatMapCoordinates(cn, ce)})");
    var (dn, de) = GameServer.MapCoordinates(new Placement(0xb94d002e, 102.4f, 103.6f, 0, 0));
    var (tn, te) = GameServer.MapCoordinates(new Placement(0xc03f000c, 22.8f, 79.2f, 0, 0));
    Check(GameServer.FormatMapCoordinates(dn, de) == "39.1S, 45.6E" && GameServer.FormatMapCoordinates(tn, te) == "50.2S, 50.7E",
        $"two quest-givers stand at their recorded coordinates (Daranua {GameServer.FormatMapCoordinates(dn, de)}, Captain Trammel {GameServer.FormatMapCoordinates(tn, te)})");
    Check(GameServer.TryParseMapCoordinates("30.5N 5.6W", out var pn, out var pe) && pn == 30.5f && pe == -5.6f &&
          GameServer.TryParseMapCoordinates("5.6w, 30.5 n", out var qn, out var qe) && qn == 30.5f && qe == -5.6f &&
          GameServer.TryParseMapCoordinates("39.1S 45.6E", out var sn, out var se) && sn == -39.1f && se == 45.6f &&
          !GameServer.TryParseMapCoordinates("30N 5S", out _, out _) && !GameServer.TryParseMapCoordinates("Arwic", out _, out _),
        "map coordinates are read as the map writes them, in either order, and nothing else is taken for them");
    var spot = GameServer.FromMapCoordinates(30.5f, -5.6f);
    Check(spot is { Cell: 0x78A60014 } && MathF.Abs(spot.X - 57.6f) < 0.01f && MathF.Abs(spot.Y - 62) < 0.01f &&
          GameServer.FromMapCoordinates(150, 0) is null && GameServer.FromMapCoordinates(0, -101) is null,
        $"and turned into a place in the world (30.5N 5.6W: 0x{spot?.Cell:X8} {spot?.X:0.0},{spot?.Y:0.0}); beyond the world there is none");
}
var headgearEnabled = Environment.GetEnvironmentVariable("MODAC2_HELMETS") == "1";
foreach (var species in new[] { SpeciesType.Human, SpeciesType.Lugian, SpeciesType.Tumerok })
foreach (var sex in new[] { SexType.Male, SexType.Female })
{
    var crown = new SavedItem { Entity = HollowCrownAsset.BaseEntity, Name = HollowCrownAsset.Name, Authored = true, Equipped = 1 };
    var wearer = new SavedCharacter { Species = species, Sex = sex, Items = [crown] };
    var record = new DataId(HollowCrownAsset.AppearanceFor(Apparel.Key(species, sex)));
    bool WearsCrown()
    {
        using var reader = new AC2Reader(new MemoryStream(Appearance.VisualDesc(wearer)));
        return new VisualDesc(reader).globalAppearanceModifiers.appearanceInfos.TryGetValue(record, out var traits) &&
            traits.GetValueOrDefault(AppearanceKey.Worn) == 1f;
    }
    var equipped = WearsCrown();
    crown.Equipped = 0;
    var removed = !WearsCrown();
    crown.Equipped = 1; crown.Authored = false; crown.Name = "Toadfang Earring";
    Check(record.id != 0 && equipped == headgearEnabled && removed && !WearsCrown(), headgearEnabled
        ? $"the Hollow Crown appears only while worn on the {species} {sex} body when helmets are enabled"
        : $"the Hollow Crown stays hidden by default on the {species} {sex} body");
}
if (args.Length < 2) { Console.WriteLine("Supply <server.exe> <game directory> for game-data and integration checks."); return failures == 0 ? 0 : 1; }
var game = args[1];
var world = WorldPopulation.Load(game);
// 0.4.66 (your 30 November screenshots: "they appear both with sword and shield on one hand", "solve shield and weapons to be
// individual and not glued to each other"): a held item hangs at its primary location in the slot its definition prefers and at
// its secondary one in the other hand. The Hide Shield in the off hand goes to the left hand (its primary; its secondary is the
// right hand, where it had been drawn with the sword), a sword to the right hand in the main hand and to the left in the off hand,
// a bow to the left hand. The two hands never share a place: a left-handed weapon (the Monouga Club: primary the left hand) beside
// a shield takes the right hand, the shield staying on the left arm.
{
    SavedItem Held(uint entity, uint slot)
    {
        var template = world.ItemTemplates[entity];
        var item = new SavedItem { Entity = template.Entity, Mask = template.Mask, Hand = template.Hand, Name = template.Name, Equipped = slot };
        item.TakeDefinitionFrom(template); return item;
    }
    // Where an item hangs with the other items held beside it.
    uint At(SavedItem item, params SavedItem[] beside) => Script2002.HoldingLocation(new SavedCharacter { Items = [item, .. beside] }, item);
    var (sword, hide) = (Held(0x47000F1B, 0x40), Held(0x47000FFA, 0x80));
    var (shield, swordMain, swordOff, bow) = (At(hide, sword), At(sword, hide), At(Held(0x47000F1B, 0x80), Held(0x47000F1B, 0x40)), At(Held(0x470007ED, 0x40)));
    var club = Held(0x47001243, 0x40);
    var (clubAlone, clubBeside, shieldBeside) = (At(club), At(club, hide), At(hide, club));
    Check(shield == 2 && swordMain == 1 && swordOff == 2 && bow == 2 && clubAlone == 2 && clubBeside == 1 && shieldBeside == 2,
        $"held models hang where the data puts them, each in its own hand: the Hide Shield on the left ({shield}) and the Broadsword on the right ({swordMain}); " +
        $"a Broadsword in the off hand on the left ({swordOff}); the Sapling Bow on the left ({bow}); a Monouga Club on the left ({clubAlone}), " +
        $"but beside the shield on the right ({clubBeside}), the shield staying on the left ({shieldBeside})");
    // Every pair the hands may hold together (a main-hand definition that leaves the off hand free, and an off-hand one), by their
    // kinds of holding: never the same place, and a shield always on the left.
    var mains = world.ItemTemplates.Values.Where(t => (t.Mask & 0x40) != 0 && (t.Precluded & 0x80) == 0).DistinctBy(t => (t.Hand, t.Secondary, t.Preferred)).ToList();
    var offs = world.ItemTemplates.Values.Where(t => (t.Mask & 0x80) != 0).DistinctBy(t => (t.Hand, t.Secondary, t.Preferred, (t.Mask & 0x40) == 0)).ToList();
    var glued = (from m in mains from o in offs let main = Held(m.Entity, 0x40) let off = Held(o.Entity, 0x80)
                 where At(main, off) == At(off, main) || (o.Mask & 0x40) == 0 && At(off, main) != 2 select $"{m.Name} with {o.Name}").ToList();
    Check(mains.Count > 2 && offs.Count > 1 && glued.Count == 0,
        $"no main-hand item and off-hand item share a hand ({mains.Count} kinds of main-hand holding by {offs.Count} of off-hand), and a shield is always on the left" +
        (glued.Count > 0 ? ": " + string.Join(", ", glued.Take(8)) : ""));
}
// The map teleport's ground (0.4.55): a landblock nothing stands in is not kept after start-up, so it is read from cell_1.dat.
{
    var cragstone = world.Surfaces.LandscapeNear(GameServer.FromMapCoordinates(30.5f, -5.6f)!, game, out _);
    Check(cragstone is { } ground && ground.Cell >> 16 == 0x78A6 && MathF.Abs(ground.X - 57.6f) < 21 && float.IsFinite(ground.Z),
        $"a teleport to 30.5N 5.6W stands on the ground there ({cragstone})");
    using var cells = new DatReader(Path.Combine(game, "cell_1.dat"));
    var unknown = cells.dids.Select(d => d.id).Where(id => (id & 0xFFFF) == 0xFFFF).Select(id => id >> 16)
        .Where(b => !world.Surfaces.KnowsLandscape(b)).ToList();
    (uint Block, Placement Landing, int Read)? remote = null;
    foreach (var block in unknown.Take(40))
        if (world.Surfaces.LandscapeNear(new Placement(OutdoorGrid.CellAt(block, 80, 80), 80, 80, 0, 0), game, out var read) is { } landing)
        { remote = (block, landing, read); break; }
    Check(unknown.Count > 0 && remote is { Read: > 0 } r && r.Landing.Cell >> 16 == r.Block && world.Surfaces.KnowsLandscape(r.Block),
        $"a landblock no placement stands in ({unknown.Count} of them) is read for it: {remote?.Read} landblock(s), landing {remote?.Landing}");
    if (remote is { } again)
    {
        var second = world.Surfaces.LandscapeNear(new Placement(OutdoorGrid.CellAt(again.Block, 80, 80), 80, 80, 0, 0), game, out var reread);
        Check(reread == 0 && second == again.Landing, "and kept: the next teleport there reads nothing");
    }
}
foreach (var e in new uint[] { 0x470012FD, 0x4700131B })
    foreach (var n in world.Actors.Values.Where(a => a.Entity == e).Take(2)) Console.WriteLine($"Game-report NPC: {n.Name}, {n.At}");
Check(world.Skills.ContainsKey(10), "the reported Raise request names a real native skill");
using (var bytes = new MemoryStream())
{
    using (var writer = new AC2Writer(bytes)) QuestJournalWire.Write(writer, new SavedQuestJournal {
        Id = 42, Title = "Legacy quest", Text = "Still underway", Status = 0x10000001, Phase = 2 });
    using var reader = new AC2Reader(new MemoryStream(bytes.ToArray()));
    reader.ReadUInt32(); _ = new StringInfo(reader); reader.ReadUInt32();
    var status = reader.ReadUInt32(); var phase = reader.ReadUInt32();
    // Installed client 6330 at 0x59DE50 uses equality, not a high-bit mask.
    Check(status == 0x10000000 && phase == 2,
        "legacy quest status is normalized to the client's exact Underway value; phase stays separate");
}
var scratch = Path.Combine(Path.GetTempPath(), "modac2-grade2-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(scratch);
var file = Path.Combine(scratch, "characters.json");
hero = new SavedCharacter { Id = new InstanceId(InstanceId.IdType.Player, 1).id, Account = ReplayClient.Account, Name = "Grade Walker",
    Species = SpeciesType.Human, Sex = SexType.Male, Class = ClassType.Warrior, Implement = 2, Level = 20, Health = 500, MaxHealth = 620,
    Vigor = 670, MaxVigor = 670, Experience = PlayerProgression.ForNumber(20).Experience, AvailableExperience = 10000, SkillCredits = 20,
    Skills = new() { [10] = 1, [0xB0] = 1, [0xCF] = 1, [0x60] = 1, [0x343] = 1, [0x55] = 1 } };
File.WriteAllText(file, JsonSerializer.Serialize(new[] { hero }));
var saveStore = new CharacterStore(file);
saveStore.All.Single().Gold = 111; saveStore.Save();
using (var lockedTemporary = new FileStream(file + ".tmp", FileMode.Create, FileAccess.ReadWrite, FileShare.None))
{
    saveStore.All.Single().Gold = 222;
    try { saveStore.Save(); Check(false, "a locked temporary save leaves the last durable character file intact"); }
    catch (IOException) { Check(JsonSerializer.Deserialize<List<SavedCharacter>>(File.ReadAllText(file))!.Single().Gold == 111,
        "a locked temporary save leaves the last durable character file intact"); }
}
saveStore.Save();
Check(JsonSerializer.Deserialize<List<SavedCharacter>>(File.ReadAllText(file))!.Single().Gold == 222,
    "the save succeeds after the temporary lock is released");
using var server = new Process { StartInfo = new ProcessStartInfo(Path.GetFullPath(args[0])) {
    UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true } };
var port = args.Length > 2 ? int.Parse(args[2]) : 29910;
foreach (var a in new[] { "--bind", "127.0.0.1", "--port", port.ToString(), "--dats", game, "--data", file, "--dev", "--movecheck", "log", "--live-now", "2026-12-05 12:00",
                          "--address", "www.mod-ac2.net", "--title-seconds", "2" }) server.StartInfo.ArgumentList.Add(a);
server.Start(); var stdout = server.StandardOutput.ReadToEndAsync(); var stderr = server.StandardError.ReadToEndAsync();
try
{
    var limit = DateTime.UtcNow.AddSeconds(25);
    while (!server.HasExited && !System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(e => e.Port == port + 1) && DateTime.UtcNow < limit) Thread.Sleep(100);
    using var client = new ReplayClient(port);
    var titled = System.Diagnostics.Stopwatch.StartNew(); var connected = client.Connect(); titled.Stop();
    Check(connected is null && client.EnterWorld(new InstanceId(hero.Id)), "an existing saved character enters the upgraded server");
    // 0.4.66 (your "show a title "Kingsland" ... and then let the characters of the player appear in the next page"): the game's
    // loading screen, a Remastery copy's Kingsland title page, stays the server's --title-seconds (the background host gives 4)
    // before the character list; without the option (every other replay) it comes at once.
    Check(titled.Elapsed.TotalSeconds is >= 1.9 and < 4.5,
        $"with --title-seconds 2 the loading screen's title page stays {titled.Elapsed.TotalSeconds:0.0} s before the character list");
    client.SceneRenderingComplete(); client.Collect(1);
    bool Said(string s) => Wire.Chats(client.Inbox).Any(t => t.Contains(s, StringComparison.OrdinalIgnoreCase));
    void Say(string s) { client.Drain(); client.Script(Wire.SayRequest, Wire.Text(s)); }
    SavedCharacter Saved() => JsonSerializer.Deserialize<List<SavedCharacter>>(File.ReadAllText(file))!.Single();
    // 0.4.55: the game is told the server it is connected to (the background host gives --address www.mod-ac2.net).
    // (Any version: until 1.0.0 build 205 this read "MOD-AC2S 0.", which 1.0.0 no longer starts with.)
    Check(client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => System.Text.RegularExpressions.Regex.IsMatch(t,
            @"You are connected to Kingsland at www\.mod-ac2\.net \(MOD-AC2S \d+\.\d+\.\d+ build \d+\)")), 3),
        $"on arrival the game is told the server it is connected to ({Wire.Chats(client.Inbox).FirstOrDefault(t => t.Contains("connected to")) ?? "nothing"})");
    client.Drain(); client.Script(Wire.RaiseRequest, Wire.Integer(10));
    Check(client.WaitFor(() => Said("is now rank 2"), 3) && Saved().Skills[10] == 2 && Saved().AvailableExperience < 10000,
        "the exact real-game Raise request spends XP and saves the new skill rank");
    Check(client.WaitFor(() => Wire.SkillInfos(client.Inbox).Any(info => info.Skill == 10), 3),
        "raising a skill sends its native Skills window row update");
    var info = Wire.SkillInfos(client.Inbox).LastOrDefault(info => info.Skill == 10);
    var trained = Saved();
    var allocated = trained.SkillExperience.GetValueOrDefault(10u);
    Check(info.Skill == 10 && allocated > 0 && allocated != trained.Skills.GetValueOrDefault(10u) && info.AllocatedXp == allocated,
        "native SkillInfo field 2 carries allocated XP, from which the client calculates rank and the next Raise cost");
    client.DropNextMessageDatagram = true;
    client.Drain(); client.Script(Wire.SayRequest, Wire.Text("@skills"));
    client.Script(Wire.SayRequest, Wire.Text("@journal"));
    Check(client.WaitFor(() => Said("Your skills") && Said("Quest journal"), 5), "a dropped incoming action is NACKed, recovered, and followed by the queued action");
    bool RechargeInfo() => Wire.SkillInfos(client.Inbox).Any(info => info.Skill == 0x55 && (info.Flags & 32) != 0 && info.LastUsed >= 0);
    client.Drain(); client.Script(Wire.UseSkillRequest, Wire.UseSkill(1, 0x55, hero.Id));
    Check(client.WaitFor(RechargeInfo, 3), "a successful skill sends native recharge time and the last-used flag");
    Say($"@glyph {world.Glyphs.Vaults[0].Key}");
    Check(client.WaitFor(() => Wire.Calls(client.Inbox).Any(c => c.Function == Wire.InitializeCall) && RechargeInfo(), 3),
        "an inventory refresh restores active recharge metadata after replacing the repository");
    Say("@goto Thorsten Cragstone");
    Check(client.WaitFor(() => Said("You travel to"), 4), "the test finds the reported NPC interaction path");
    var travel = Wire.Chats(client.Inbox).FirstOrDefault(t => t.Contains("You travel to")) ?? "";
    var match = Regex.Match(travel, @"object 0x([0-9A-F]{16})");
    var npc = match.Success ? Convert.ToUInt64(match.Groups[1].Value, 16) : 0;
    client.Collect(5.2); client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(npc, hero.Id));
    Check(client.WaitFor(() => Said("Quest accepted: Mandibles"), 3), "double-clicking a nearby person grants their quest and responds");
    client.Collect(.3);
    Check(Said("@reply") && Wire.Calls(client.Inbox).Count(c => c.Function == Wire.UsedCall) == 1,
        "NPC interaction offers numbered choices and releases the pending use exactly once");
    var update = Wire.Calls(client.Inbox).LastOrDefault(c => c.Function == 0x82130024);
    var journalOk = false;
    if (update.Args is { Length: > 32 } a)
    {
        using var r = new AC2Reader(new MemoryStream(a));
        journalOk = r.ReadUInt32() == 1 && r.ReadUInt32() == 0;
        foreach (var word in new uint[] { 5, 1, 1, 0x44000100, 0, 0xFFFF00A0 }) journalOk &= r.ReadUInt32() == word;
        var qid = r.ReadUInt32(); var title = new StringInfo(r).literalValue;
        r.ReadUInt32(); var status = r.ReadUInt32(); r.ReadUInt32(); var text = new StringInfo(r).literalValue;
        r.ReadDouble(); r.ReadDouble(); r.ReadUInt32(); r.ReadDouble(); r.ReadDouble();
        journalOk &= r.ReadUInt32() == 0 && r.ReadUInt32() == 1 && r.ReadUInt32() == 0x10000000 && r.BaseStream.Position == a.Length &&
            title == "Mandibles for the Mason" && status == 0x10000000 && text!.Contains("0/4") && Saved().QuestJournal.ContainsKey(qid);
    }
    Check(journalOk, "quest acceptance uses the independently decoded 6330 journal format and persists its progress");
    Say("@reply 1"); Check(client.WaitFor(() => Said("Thorsten"), 3), "numbered conversation replies remain usable after the double-click");
    // 0.4.38 ("unclutter the journal"): one short line per quest, the giver by name and town instead of cell and coordinates.
    Say("@journal"); Check(client.WaitFor(() => Said("0/4") && Said("(Thorsten Cragstone") && !Said("Giver: "), 3),
        "the journal shows objective progress and who gave it, in one short line");
    Say("@quests abandon Mandibles for the Mason");
    Check(client.WaitFor(() => Said("You give up"), 3) && Saved().ActiveHunts.Count == 0 && Saved().QuestJournal.Count == 0 &&
        Wire.Calls(client.Inbox).Any(c => c.Function == 0x82130024), "abandoning removes the native and persisted journal entries together");
    using var malformed = new UdpClient(); malformed.Send(new byte[20], 20, new IPEndPoint(IPAddress.Loopback, port + 1));
    Say("@skills"); Check(client.WaitFor(() => Said("Your skills"), 3) && !server.HasExited, "malformed datagrams do not stop another player's session");
    ScriptLibrary.Audit(client.Transcript, game, Check);
    client.Logoff();
}
finally
{
    server.StandardInput.WriteLine("stop"); server.StandardInput.Flush();
    if (!server.WaitForExit(10000)) server.Kill(true);
    File.WriteAllText(Path.Combine(scratch, "server.log"), stdout.Result + stderr.Result);
    Console.WriteLine($"Evidence: {scratch}");
}
Check(ReplayClient.CrashRisks.Count == 0, "nothing the 2002 game would crash on was sent" + string.Concat(ReplayClient.CrashRisks.Distinct().Select(r => $"; {r}")));
Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
return failures == 0 ? 0 : 1;
