using System.Text.Json;
using AC2RE.Definitions;
using MODAC2.Server;

var directory = args.Length > 0 ? args[0]
    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MOD-AC2S", "Worlds", "Kingsland");
var failures = 0;
void Check(bool ok, string message) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {message}"); if (!ok) failures++; }
using var portal = new DatReader(Path.Combine(directory, "portal.dat"));
using var cells = new DatReader(Path.Combine(directory, "cell_1.dat"));
using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "world.json")));
// The live world follows the date (content/updates.json): these checks run on a fixed one, before the first update.
LiveWorld.SetNow(new DateTime(2026, 11, 1, 12, 0, 0));
var world = WorldPopulation.Load(directory);
var npcs = world.Actors.Values.Where(a => a.IsNpc).ToArray();
if (args.Length > 1)
{
    File.WriteAllText(args[1], JsonSerializer.Serialize(world.Actors.Values.Where(a => world.SurfaceUnresolved.Contains(a.Id))
        .Select(a => new { a.Id, a.Name, a.Entity, a.IsNpc, a.IsCreature, a.At }), new JsonSerializerOptions { WriteIndented = true }));
}
var native = new HashSet<uint>();
foreach (var id in portal.dids.Where(id => id.id >> 24 == 0x81))
{
    try
    {
        using var r = portal.getFileReader(id);
        var q = new CBaseQualities(r);
        var type = q.ints?.GetValueOrDefault((IntStat)0x14) ?? 0;
        if ((type & 0xFFFF) == 0x4F && (type & 0xFFFF0000) != 0x10000 && portal.contains(new DataId(0x47000000 | (id.id & 0xFFFFFF))))
            native.Add(0x47000000 | (id.id & 0xFFFFFF));
    }
    catch (Exception) { }
}
var catalog = json.RootElement.GetProperty("npcCatalog").EnumerateArray().ToArray();
// 0.4.20: definitions whose class the game cannot run as an NPC are withheld (the game crashed with them in view).
var withheld = world.NpcCoverage.Withheld.Select(w => w.Entity).ToHashSet();
var classes = NpcClasses.Load(portal);
var unsafeNative = native.Where(e => classes.Verdict(portal, e) is not null).ToHashSet();
Check(withheld.SetEquals(unsafeNative) && withheld.Count == 8,
    $"exactly the {withheld.Count} installed definitions whose class is not a finished immobile NPC class are withheld " +
    $"({string.Join(", ", world.NpcCoverage.Withheld.Select(w => NpcPopulation.Plain(w.Name)))})");
Check(classes.Verdict(portal, NpcPopulation.CompatibleEntity) is null && classes.Verdict(portal, 0x470012FF) is not null,
    "reconstructions use an immobile NPC class (a Teaching Stone), not the test class 'My First NPC'");
Check(npcs.All(n => !withheld.Contains(n.Entity)), "no withheld class stands anywhere in the world, also where the captures had one");
// 0.4.32 (your report on Arwic): installed NPC-type objects the captures never placed (teaching stones, statues, shrines…) are
// left out rather than crowded on a town's gathering grid; the kingdoms' stones stay, as pledging needs them.
var unplaced = world.NpcCoverage.Unplaced.Select(u => u.Entity).ToHashSet();
var expected = native.Where(e => !withheld.Contains(e) && !unplaced.Contains(e))
    .Concat(catalog.Select(p => p.GetProperty("entity").GetUInt32()).Where(e => !unplaced.Contains(e))).ToHashSet();
var actual = npcs.Select(n => n.NpcSourceEntity).ToHashSet();
Check(native.Count == 132, "the installed 2002 data still supplies 132 NPC definitions");
Check(expected.SetEquals(actual), $"every catalog NPC definition and every installed one with a recorded place is in the world ({actual.Count}/{expected.Count}); none is lost or invented");
Check(world.NpcCoverage.Definitions == expected.Count + unplaced.Count && world.NpcCoverage.Represented == expected.Count,
    "reported coverage agrees with the independent catalog/DAT enumeration");
Check(unplaced.Count > 0 && unplaced.All(native.Contains) && npcs.All(n => !unplaced.Contains(n.NpcSourceEntity)) &&
      world.NpcCoverage.Unplaced.All(u => !u.Name.Equals("Kingdom Stone", StringComparison.OrdinalIgnoreCase)),
    $"the {unplaced.Count} installed objects with no recorded place stand nowhere, and no Kingdom Stone is among them");
Check(npcs.Where(n => n.NpcOrigin.StartsWith("authored gathering")).All(n => n.RebuiltNpc || n.Name == "Kingdom Stone"),
    "only people and the kingdoms' stones stand on the towns' gathering grids (no teaching stones, statues or shrines)");
Check(npcs.Length > 291, $"the population grows beyond build 37's 291 NPC placements ({npcs.Length})");
Check(catalog.Where(p => !unplaced.Contains(p.GetProperty("entity").GetUInt32()))
        .All(p => npcs.Any(n => n.NpcSourceEntity == p.GetProperty("entity").GetUInt32() && n.Name == p.GetProperty("name").GetString())),
    "all reference NPC names are retained (but the left-out installed objects, such as the Ancestors), including names without recovered definitions");
foreach (var name in new[] { "Orven", "Adaro, Warder Pioneer", "Human Weapon Vendor", "Lugian Weapon Vendor", "Tumerok Weapon Vendor", "Cedar", "Trader Stix" })
    Check(npcs.Any(n => n.Name == name), $"{name} is placed and interactable");
Check(npcs.All(n => portal.contains(new DataId(n.Entity)) && portal.contains(new DataId(n.Visual))),
    "every NPC's wire entity and model exist in the 2002 portal.dat, including all reconstructions");
Check(npcs.Where(n => n.RebuiltNpc).All(n => n.Entity != n.NpcSourceEntity && !n.IsCreature && n.Attacker == 0 && n.StoreOffers.Count == 0 && n.StoreTemplate == 0),
    "reconstructions remain noncombat NPCs without fabricated trading inventories");
Check(npcs.Any(n => n.NpcVisual is not null) && npcs.Where(n => n.NpcVisual is not null).All(n => n.RebuiltNpc),
    "missing humanoid models use dressed bodies, while existing native appearances are retained");

var packetProblems = new List<string>();
foreach (var actor in npcs)
{
    try
    {
        using var buffer = new MemoryStream();
        using (var w = new AC2Writer(buffer)) actor.Create().write(w);
        using var r = new AC2Reader(new MemoryStream(buffer.ToArray()));
        if (r.ReadUInt64() != actor.Id) throw new InvalidDataException("id");
        var visual = new VisualDesc(r);
        if (visual.parentDid.id != actor.Visual) throw new InvalidDataException("visual");
        if (r.ReadUInt32() != 0x8080) throw new InvalidDataException("physics");
        r.ReadUInt16(); r.ReadUInt16(); r.ReadUInt32();
        if (r.ReadUInt32() != actor.At.Cell) throw new InvalidDataException("cell");
        r.ReadSingle(); r.ReadSingle(); r.ReadSingle();
        for (var i = 0; i < 4; i++) r.ReadSingle();
        r.ReadUInt64();
        if (r.ReadUInt32() != 0x02000086 || r.ReadUInt32() != actor.Entity || r.ReadUInt32() != 2) throw new InvalidDataException("NPC description");
        var name = new AC2RE.Definitions.StringInfo(r);
        if (actor.RebuiltNpc && name.literalValue != actor.Name) throw new InvalidDataException("literal name");
        if (MathF.Abs(r.ReadSingle() - actor.Scale) > 0.0001 || r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException("packet tail");
    }
    catch (Exception ex) { packetProblems.Add($"{actor.Name} ({actor.Id:X16}): {ex.Message}"); }
}
Check(packetProblems.Count == 0, $"all {npcs.Length} NPC CreateObject messages decode completely, including dressed models and literal names" +
    (packetProblems.Count == 0 ? "" : ": " + string.Join("; ", packetProblems.Take(3))));

var gathered = npcs.Where(n => n.NpcOrigin.StartsWith("authored gathering")).ToArray();
var ground = new TerrainGround(portal, cells);
Check(gathered.Length == world.NpcCoverage.Gathered && gathered.Length > 0, $"all {gathered.Length} authored gathering locations are explicitly marked");
Check(gathered.All(n => OutdoorGrid.CellAt(n.At.Cell >> 16, n.At.X, n.At.Y) == n.At.Cell &&
    ground.At(n.At.Cell, n.At.X, n.At.Y) is { } z && MathF.Abs(n.At.Z - z - 0.05f) < 0.001f),
    "gathered NPCs use the correct cells and actual terrain heights, outside cave openings and steep slopes");
Check(gathered.All(a => !npcs.Any(b => a.Id != b.Id && WorldPopulation.Distance(a.At, b.At) < 2.5)),
    "town gathering NPCs have at least 2.5 metres of space from every other NPC");
var recorded = npcs.Where(n => n.NpcOrigin.StartsWith("recorded (") && n.RebuiltNpc).ToArray();
var rows = json.RootElement.GetProperty("npcPlacements").EnumerateArray().ToLookup(
    p => Convert.ToUInt64(p.GetProperty("iid").GetString()![2..], 16));
Check(recorded.Length > 0 && recorded.All(n => rows[n.Id].Any(row =>
    n.At.Cell >> 16 == Convert.ToUInt32(row.GetProperty("cell").GetString()![2..], 16) >> 16)),
    $"all {recorded.Length} reconstructed NPCs with recorded positions remain in their original landblock, on verified surfaces");
Check(world.NpcCoverage.Conflicts > 0, "conflicting names/models from reused later entity numbers are withheld");
var ungrounded = world.Actors.Values.Where(a => world.Surfaces.Ground(a.At) is not { } floor ||
    floor.Cell != a.At.Cell || MathF.Abs(floor.Z - a.At.Z) > 0.01f).ToArray();
Check(world.SurfaceUnresolved.Count == 0 && ungrounded.Length == 0,
    $"all {world.Actors.Count} world actors, including all NPCs, stand on verified terrain or collision floors after the DAT readers close" +
    (ungrounded.Length == 0 ? "" : ": " + string.Join(", ", ungrounded.Take(5).Select(a => $"{a.Name} {a.At} -> {world.Surfaces.Ground(a.At)}"))));
Check(world.Actors.Values.All(a => a.At == a.SpawnAt), "respawn locations use the corrected surfaces too");
Check(world.Surfaces.DecodedMeshes > 100 && world.Surfaces.UnsupportedMeshes == 0, "installed room collision meshes decode completely; static scenery supplies the generic rooms' floors");
var floorTriangle = new SurfacePlacement.Triangle(new(0, 0, 2), new(10, 0, 3), new(0, 10, 2));
Check(floorTriangle.Height(5, 2) is { } slope && MathF.Abs(slope - 2.5f) < 0.001f,
    "floor projection interpolates inside a sloped collision triangle");
Check(floorTriangle.Height(8, 8) is null && floorTriangle.Nearest(8, 8) is { } nearest &&
    floorTriangle.Height(nearest.X, nearest.Y) is not null,
    "a point outside a floor is refused; the nearest standing point lies inside the polygon");
Check(new SurfacePlacement.Triangle(new(0, 0, 3), new(0, 10, 3), new(10, 0, 3)).Height(1, 1) is null &&
    new SurfacePlacement.Triangle(new(0, 0, 0), new(0, 0, 10), new(10, 0, 0)).Height(1, 0) is null,
    "ceilings and walls cannot be selected as standing surfaces");
Check(SurfacePlacement.ReadMesh(new byte[8], 0x01000001) is null, "truncated collision data is refused");

// Grounding regression: a flat synthetic block, a sloped triangle, cave-mouth refusal and invalid coordinates.
var bytes = new byte[1468];
void Word(int at, uint value) => BitConverter.GetBytes(value).CopyTo(bytes, at);
Word(0, 0x75B9FFFF); Word(12, 289); Word(305, 289);
var heights = Enumerable.Range(0, 256).Select(i => (float)i).ToArray();
Array.Fill(bytes, (byte)100, 16, 289);
Check(TerrainGround.Sample(bytes, 0x75B9FFFF, heights, 127, 131.1f, 13.5f) == 100, "flat terrain gives the actual height rather than a fixed town Z");
Word(309 + (13 * 17 + 1) * 4, 0x1E);
Check(TerrainGround.Sample(bytes, 0x75B9FFFF, heights, 127, 131.1f, 13.5f) is null, "a cave-mouth gathering point is refused");
Word(309 + (13 * 17 + 1) * 4, 0);
bytes[16 + 14 * 17 + 1] = 255;
bytes[16 + 14 * 17 + 2] = 255;
Check(TerrainGround.Sample(bytes, 0x75B9FFFF, heights, 127, 131.1f, 13.5f) is null, "a cliff gathering point is refused");
Check(TerrainGround.Sample(bytes, 0x75B9FFFF, heights, 127, float.NaN, 1) is null &&
      TerrainGround.Sample(bytes, 0x75B9FFFF, heights, 127, 160, 1) is null &&
      TerrainGround.Sample(new byte[10], 0x75B9FFFF, heights, 127, 1, 1) is null, "invalid and truncated terrain inputs are refused");
GlyphChecks.Run(world, portal, Check);
CraftingChecks.Run(world, portal, Check);
Console.WriteLine(failures == 0 ? "ALL NPC CHECKS PASSED" : $"{failures} FAILED");
return failures;
