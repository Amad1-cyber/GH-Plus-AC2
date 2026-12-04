using System.Text.Json;
using AC2RE.Definitions;
using MODAC2.Server;
using StartArea = MODAC2.Server.StartArea;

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
var actual = npcs.Where(n => n.NpcOrigin != QuestPlaces.Origin || n.NpcSourceEntity >> 16 != 0x4CF2)
    .Select(n => n.NpcSourceEntity).ToHashSet();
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
// Walls (0.4.44): a creature neither notices nor strikes through them. The segment test, the reach rule, then a real wall of
// Arwic's landblock with a point on each side.
var wall = new SurfacePlacement.Triangle(new(0, -5, 0), new(0, 5, 0), new(0, 0, 10));
Check(SurfacePlacement.Crosses(wall, new(-2, 0, 2), new(2, 0, 2)) && !SurfacePlacement.Crosses(wall, new(-2, 8, 2), new(2, 8, 2)) &&
      !SurfacePlacement.Crosses(wall, new(-2, 0, 2), new(-0.02f, 0, 2)), "a line through a wall is blocked; one beside it, or one ending against it, is not");
Check(CreatureAggression.Reachable(0x75B9001A, 0x75B90022, (_, _) => false) && !CreatureAggression.Reachable(0x75B9001A, 0x75B90105, (_, _) => true) &&
      !CreatureAggression.Reachable(0x75B90105, 0x75B9001A, (_, _) => true) && CreatureAggression.Reachable(0x75B90105, 0x75B90105, (_, _) => false) &&
      CreatureAggression.Reachable(0x75B90105, 0x75B90107, (_, _) => true) && !CreatureAggression.Reachable(0x75B90105, 0x75B90107, (_, _) => false) &&
      !CreatureAggression.Reachable(0x75B90105, 0x75B80105, (_, _) => true),
    "a creature reaches a player only outdoors-to-outdoors, in its own room or a room it sees; never across the landscape/room wall");
// A model's frame: the 2002 origin and quaternion, not a matrix (a 45-degree turn about the vertical and a move to 110, 17, 122).
var turned = SurfacePlacement.Frame(new System.Numerics.Matrix4x4(109.89166f, 16.592793f, 122.03432f, 0.9238795f, 0, 0, 0.38268355f, 0.7071066f,
    0.70710695f, 0, -0.70710695f, 0.7071066f, 0, 0, 0, 1));
var moved = System.Numerics.Vector3.Transform(new System.Numerics.Vector3(1, 0, 0), turned);
Check(MathF.Abs(moved.X - (109.89166f + 0.7071f)) < 0.01f && MathF.Abs(moved.Y - (16.592793f + 0.7071f)) < 0.01f && MathF.Abs(moved.Z - 122.03432f) < 0.01f,
    "a landscape model's frame is its origin and quaternion (a point 1 m east turns 45 degrees and moves with it)");
var arwicModels = world.Surfaces.LandTriangles(0x75B9);
Check(arwicModels.Length > 0 && arwicModels.All(t => t.A.X is > -80 and < 240 && t.A.Y is > -80 and < 240),
    $"Arwic's landscape models stand within reach of their landblock ({arwicModels.Length} polygons)");
// The largest near-vertical polygon of the landblock's models, away from its edges.
var arwicWall = world.Surfaces.LandTriangles(0x75B9).Select(t => (t, n: System.Numerics.Vector3.Cross(t.B - t.A, t.C - t.A)))
    .Where(x => x.n.Length() > 0.1f && MathF.Abs(x.n.Z) / x.n.Length() < 0.1f)
    .Select(x => (x.t, c: (x.t.A + x.t.B + x.t.C) / 3, n: System.Numerics.Vector3.Normalize(x.n with { Z = 0 }), area: x.n.Length() / 2))
    .Where(x => x.c.X is > 3 and < 157 && x.c.Y is > 3 and < 157)
    .OrderByDescending(x => x.area).FirstOrDefault();
if (arwicWall.n == default)
{
    var steep = world.Surfaces.LandTriangles(0x75B9).Select(t => (t, n: System.Numerics.Vector3.Cross(t.B - t.A, t.C - t.A)))
        .Where(x => x.n.Length() > 0.0001f && MathF.Abs(x.n.Z) / x.n.Length() < 0.1f).Take(5)
        .Select(x => $"({x.t.A.X:0.0},{x.t.A.Y:0.0},{x.t.A.Z:0.0}) area {x.n.Length() / 2:0.000}");
    Check(false, $"Arwic's landblock has a wall to test sight against ({world.Surfaces.LandTriangles(0x75B9).Length} model polygons; steep: {string.Join("; ", steep)})");
}
else
{
    Placement Side(float sign, float up = 0)
    {
        var p = arwicWall.c + arwicWall.n * 1.5f * sign;
        return new Placement(OutdoorGrid.CellAt(0x75B9, p.X, p.Y), p.X, p.Y, arwicWall.c.Z - SurfacePlacement.EyeHeight + up, 0);
    }
    Check(!world.Surfaces.OutdoorSight(Side(-1), Side(1)) && world.Surfaces.OutdoorSight(Side(-1, 400), Side(1, 400)),
        "a real wall in Arwic blocks sight between its two sides; far above it, the line is open");
}
// 0.4.51: creatures go round what stands in their way (CreaturePath). A real wall of Arwic's models with standing ground on both
// sides, about level, whose straight line between them (at eye height) it blocks.
var walls = world.Surfaces.LandTriangles(0x75B9).Select(t => (t, n: System.Numerics.Vector3.Cross(t.B - t.A, t.C - t.A)))
    .Where(x => x.n.Length() > 0.1f && MathF.Abs(x.n.Z) / x.n.Length() < 0.1f)
    .Select(x => (x.t, c: (x.t.A + x.t.B + x.t.C) / 3, n: System.Numerics.Vector3.Normalize(x.n with { Z = 0 }), area: x.n.Length() / 2))
    .Where(x => x.c.X is > 6 and < 154 && x.c.Y is > 6 and < 154).OrderByDescending(x => x.area).Take(400);
(Placement From, Placement To)? crossing = null;
foreach (var w in walls)
{
    var low = MathF.Min(w.t.A.Z, MathF.Min(w.t.B.Z, w.t.C.Z));
    Placement? Grounded(float sign)
    {
        var p = w.c + w.n * 1.2f * sign;
        return world.Surfaces.Ground(new Placement(OutdoorGrid.CellAt(0x75B9, p.X, p.Y), p.X, p.Y, low, 0));
    }
    if (Grounded(-1) is not { } a || Grounded(1) is not { } b || MathF.Abs(a.Z - b.Z) > 0.6f || MathF.Abs(a.Z - low) > 1.5f) continue;
    if (world.Surfaces.OutdoorSight(a, b)) continue;
    crossing = (a, b); break;
}
if (crossing is not { } path)
    Check(false, "Arwic's models have a wall with standing ground on both sides to walk round");
else
{
    var side = 0;
    var first = CreaturePath.Step(world.Surfaces, world.Dungeons, path.From, path.To, 1.25f, ref side);
    var straight = CreaturePath.HeadingOf(path.To.X - path.From.X, path.To.Y - path.From.Y);
    Check(first is { } s && world.Surfaces.OutdoorSight(path.From, s.At) && s.Heading != straight && side != 0,
        $"a creature walking into a real Arwic wall turns aside (side {side}) instead of stepping through it");
    // It keeps to the side it chose while still blocked, so it follows the wall instead of swinging back and forth.
    var chosen = side;
    var second = first is { } begun ? CreaturePath.Step(world.Surfaces, world.Dungeons, begun.At, path.To, 1.25f, ref side) : null;
    Check(second is null || side == chosen || side == 0, $"the next step keeps to the same side ({chosen} then {side})");
}
var groundedCrossings = 0;
var heldPositions = 0;
var crossedObstacles = 0;
foreach (var w in walls)
{
    var low = MathF.Min(w.t.A.Z, MathF.Min(w.t.B.Z, w.t.C.Z));
    foreach (var direction in new[] { -1, 1 })
    {
        var a = w.c + w.n * (direction * 0.35f);
        var b = w.c - w.n * (direction * 0.90f);
        if (world.Surfaces.Ground(new Placement(OutdoorGrid.CellAt(0x75B9, a.X, a.Y), a.X, a.Y, low, 0)) is not { } from ||
            world.Surfaces.Ground(new Placement(OutdoorGrid.CellAt(0x75B9, b.X, b.Y), b.X, b.Y, low, 0)) is not { } to ||
            !OutdoorGrid.IsOutdoor(from.Cell) || !OutdoorGrid.IsOutdoor(to.Cell) || world.Surfaces.OutdoorSight(from, to)) continue;
        groundedCrossings++;
        var side = 0;
        var step = CreaturePath.Step(world.Surfaces, world.Dungeons, from, to, 1.25f, ref side);
        if (step is null) heldPositions++;
        else if (!world.Surfaces.OutdoorSight(from, step.Value.At)) crossedObstacles++;
    }
}
Check(groundedCrossings > 0 && heldPositions > 0 && crossedObstacles == 0,
    $"creatures take a clear step or hold position at Arwic's walls ({groundedCrossings} crossings, {heldPositions} held, {crossedObstacles} walked through)");
var indoorWall = world.Actors.Values.Select(a => a.At.Cell).Where(DungeonCells.IsIndoor).Distinct()
    .SelectMany(cell => world.Surfaces.RoomTriangles(cell).Select(t => (Cell: cell, Triangle: t,
        Normal: System.Numerics.Vector3.Cross(t.B - t.A, t.C - t.A))))
    .FirstOrDefault(w => w.Normal.Length() > 1 && MathF.Abs(w.Normal.Z) / w.Normal.Length() < 0.1f);
if (indoorWall.Cell == 0) Check(false, "an occupied room has a vertical collision wall");
else
{
    var wallCentre = (indoorWall.Triangle.A + indoorWall.Triangle.B + indoorWall.Triangle.C) / 3;
    var normal = System.Numerics.Vector3.Normalize(indoorWall.Normal with { Z = 0 });
    Placement Indoors(float sign, float up) => new(indoorWall.Cell, wallCentre.X + normal.X * sign,
        wallCentre.Y + normal.Y * sign, wallCentre.Z - SurfacePlacement.EyeHeight + up, 0);
    Check(!world.Surfaces.CreatureSight(Indoors(-1, 0), Indoors(1, 0)) &&
        world.Surfaces.CreatureSight(Indoors(-1, 400), Indoors(1, 400)),
        $"a collision wall inside room 0x{indoorWall.Cell:X8} blocks creature sight within the same room");
}
// Indoors (1.0.00): a creature reaches another room through the doorways on the way. The doorways are where the two rooms'
// portal polygons meet; a way through also needs both rooms' floors near the portal's sill (not a shaft). The walks start
// where real dungeon creatures stand and end on another room's floor within 30 m, 1-4 doorways away (a chase).
static System.Numerics.Vector3 PortalMiddle(System.Numerics.Vector3[] polygon) => polygon.Aggregate(System.Numerics.Vector3.Zero, (s, v) => s + v) / polygon.Length;
var neighbourPairs = 0; var pairedPortals = 0; var walkablePassages = 0;
foreach (var cell in world.Actors.Values.Where(a => a.IsCreature).Select(a => a.At.Cell).Where(DungeonCells.IsIndoor).Distinct())
    if (world.Dungeons[cell] is { } occupied)
        foreach (var other in occupied.Doorways.Where(o => world.Dungeons[o] is not null))
        {
            neighbourPairs++;
            if (world.Surfaces.RoomDoorways(cell).Any(a => world.Surfaces.RoomDoorways(other).Any(b => System.Numerics.Vector3.Distance(PortalMiddle(a), PortalMiddle(b)) < 1))) pairedPortals++;
            if (world.Surfaces.Doorway(cell, other) is not null) walkablePassages++;
        }
Check(neighbourPairs > 0 && pairedPortals * 100 >= neighbourPairs * 99 && walkablePassages > 0,
    $"the doorways between occupied rooms and their neighbours are found where their portal polygons meet ({pairedPortals} of {neighbourPairs}; " +
    $"{walkablePassages} with floor at the sill on both sides, the rest shafts or openings onto a drop)");
int Hops(uint from, uint to)
{
    var hops = 0;
    for (var room = from; room != to; hops++)
        if (hops > 64 || world.Dungeons.NextRoom(room, to) is not { } next) return -1; else room = next;
    return hops;
}
var floorsByBlock = new Dictionary<uint, List<Placement>>();
var chases = new List<(WorldActor Creature, Placement Goal)>();
foreach (var creature in world.Actors.Values.Where(a => a.IsCreature && DungeonCells.IsIndoor(a.At.Cell)).OrderBy(a => a.Id))
{
    if (chases.Count >= 120) break;
    var block = creature.At.Cell >> 16;
    if (!floorsByBlock.TryGetValue(block, out var floors)) floorsByBlock[block] = floors = world.Surfaces.RoomFloors(block);
    if (floors.FirstOrDefault(f => f.Cell != creature.At.Cell && WorldPopulation.Distance(creature.At, f) <= 30 && Hops(creature.At.Cell, f.Cell) is >= 1 and <= 4) is { } goal)
        chases.Add((creature, goal));
}
(int Arrived, int WallCrossings, int Longest) Walk(bool straightIndoors, List<(WorldActor Creature, Placement Goal)> which)
{
    int arrived = 0, crossings = 0, longest = 0;
    foreach (var (creature, goal) in which)
    {
        var at = creature.At; var side = 0; var progress = new CreaturePath.Progress();
        for (var i = 0; i < 400 && at.Cell != goal.Cell; i++)
        {
            if (CreaturePath.Step(world.Surfaces, world.Dungeons, at, goal, 1.25f, ref side, straightIndoors ? progress : null) is not { } s) break;
            if (s.At.Cell != at.Cell && !world.Dungeons.SharesDoorway(at.Cell, s.At.Cell)) crossings++;
            at = s.At;
            if (at.Cell == goal.Cell) { arrived++; longest = Math.Max(longest, i + 1); }
        }
        if (at.Cell != goal.Cell && straightIndoors && Environment.GetEnvironmentVariable("MODAC2_DIAG_WALKS") == "1")
            Console.WriteLine($"DIAG chase {creature.Name} 0x{creature.At.Cell:X8} -> 0x{goal.Cell:X8} ({goal.X:0.0},{goal.Y:0.0},{goal.Z:0.0}) ended 0x{at.Cell:X8} " +
                $"({at.X:0.0},{at.Y:0.0},{at.Z:0.0}) stalled {progress.Stalled} nearest {progress.Nearest:0.0}; straight step " +
                $"{(OutdoorGrid.Step(at.Cell, at.X, at.Y, at.Z, goal.Cell, goal.X, goal.Y, goal.Z, 1.25f) is { } r ? $"to 0x{r.Cell:X8} ground {world.Surfaces.Ground(at with { Cell = r.Cell, X = r.X, Y = r.Y, Z = r.Z })}" : "none")}");
    }
    return (arrived, crossings, longest);
}
var strict = Walk(false, chases);
Check(chases.Count >= 20 && strict.WallCrossings == 0 && strict.Arrived * 100 >= chases.Count * 75,
    $"dungeon creatures walk 1-4 doorways to another room's floor within 30 m through the doorways on the way, never through a wall " +
    $"({strict.Arrived} of {chases.Count} arrive, {strict.WallCrossings} room changes without a doorway, longest {strict.Longest} steps)");
// A chase only goes on towards a room its room sees (SceneGameplay.MoveCreature): those must all be reached.
var seenChases = chases.Where(c => world.Dungeons.Sees(c.Creature.At.Cell, c.Goal.Cell)).ToList();
var chasing = Walk(true, seenChases);
// Before 1.0.00 a chase indoors was the straight step, grounded, through walls: the chase now must arrive at least as often.
var before = 0;
foreach (var (creature, goal) in seenChases)
{
    var at = creature.At;
    for (var i = 0; i < 400 && at.Cell != goal.Cell; i++)
        if (OutdoorGrid.Step(at.Cell, at.X, at.Y, at.Z, goal.Cell, goal.X, goal.Y, goal.Z, 1.25f) is { } r &&
            world.Surfaces.Ground(at with { Cell = r.Cell, X = r.X, Y = r.Y, Z = r.Z }) is { } stood) at = stood;
        else break;
    if (at.Cell == goal.Cell) before++;
}
Check(seenChases.Count >= 10 && chasing.Arrived * 100 >= before * 95 && chasing.Arrived >= strict.Arrived * seenChases.Count / chases.Count,
    $"in a chase, where the rooms' polygons give no way (shafts, floors stacked a metre apart) the creature still comes straight on: " +
    $"{chasing.Arrived} of the {seenChases.Count} whose goal its room sees arrive, the straight walk of earlier builds {before}");
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_ROOM") is { Length: > 0 } roomHex)
{
    var roomId = Convert.ToUInt32(roomHex, 16);
    var raw = cells.readFileBytes(new DataId(roomId));
    var flags = BitConverter.ToUInt32(raw, 32); var env = BitConverter.ToUInt32(raw, 36); var n = BitConverter.ToUInt32(raw, 40);
    Console.WriteLine($"DIAGROOM 0x{roomId:X8} flags 0x{flags:X} environment 0x{env:X8} doorways {n}");
    for (var i = 0; i < n && 44 + i * 8 + 8 <= raw.Length; i++)
        Console.WriteLine($"DIAGROOM   [{i}] 0x{BitConverter.ToUInt32(raw, 44 + i * 8):X8} 0x{BitConverter.ToUInt32(raw, 48 + i * 8):X8}");
}
// 30 November 01:11: walking from the street into room 0x7CB90125 took everything outside from view (its landblock also has a
// dungeon) and crashed the game under an open examine panel. A room one walks into from outdoors sees the street.
var walkInRooms = world.Dungeons.OpenToOutdoors();
var street = new Placement(0x7CB90005, 13.8f, 95.1f, 87.8f, 0);
var inRoom = new Placement(0x7CB90125, 61.3f, 130.1f, 90.9f, 0);
// A dungeon reached only by portal stays sealed: one of its creatures does not see its landblock's street.
var sealedRoom = world.Actors.Values.Where(a => a.IsCreature && DungeonCells.IsIndoor(a.At.Cell) && WorldPopulation.DungeonLandblocks.Contains(a.At.Cell >> 16) &&
        !walkInRooms.Contains(a.At.Cell)).Select(a => a.At).FirstOrDefault();
Check(walkInRooms.Contains(0x7CB90125) && WorldPopulation.SightDistance(inRoom, street) < 100 && sealedRoom is not null &&
      float.IsPositiveInfinity(WorldPopulation.SightDistance(sealedRoom, new Placement((sealedRoom.Cell & 0xFFFF0000) | 0x1C, 80, 80, 0, 0))),
    $"a room one walks into from the street sees it (0x7CB90125: {WorldPopulation.SightDistance(inRoom, street):0} m to the creature outside), with every room " +
    $"its doorways lead on to ({walkInRooms.Count} rooms in the dungeons' landblocks); a dungeon reached only by portal (0x{sealedRoom?.Cell:X8}) stays sealed");
// Enemies (30 November): captured creatures restored by name, quiet dungeons and vaults filled; the Arwic Vault and Mines.
var vaultCreatures = world.Actors.Values.Where(a => a.IsCreature && a.At.Cell >> 16 == 0x00DE && DungeonCells.IsIndoor(a.At.Cell)).ToList();
var mines = world.Actors.Values.Where(a => a.At.Cell >> 16 == 0x7CB9).ToList();
var minesCreatures = mines.Where(a => a.IsCreature).ToList();
var minesDrudges = minesCreatures.Count(a => a.Name.StartsWith("Drudge", StringComparison.Ordinal));
var minesRooms = world.Surfaces.RoomFloors(0x7CB9).Where(r => world.Dungeons[r.Cell] is not null).ToList();
var minesProps = mines.Where(a => !a.IsCreature && !a.IsNpc && !a.IsPortal).ToList();
var minesPropKinds = string.Join(", ", minesProps.GroupBy(a => a.Name).OrderBy(g => g.Key).Select(g => $"{g.Count()} {g.Key}"));
var minesKinds = string.Join(", ", minesCreatures.GroupBy(a => a.Name).OrderBy(g => g.Key)
    .Select(g => $"{g.Count()} {g.Key} in {string.Join("/", g.Select(a => $"0x{a.At.Cell:X8}").Distinct().Order())}"));
var minesSourceIds = json.RootElement.GetProperty("objects").EnumerateArray()
    .Where(r => r.TryGetProperty("cell", out var cell) && cell.GetString()?.StartsWith("0x7CB9", StringComparison.OrdinalIgnoreCase) == true)
    .Select(r => Convert.ToUInt64(r.GetProperty("iid").GetString()![2..], 16)).ToList();
var minesMissingSource = minesSourceIds.Where(id => !world.Actors.ContainsKey(id)).ToList();
const ulong capturedTaskmasterId = 0x8140F0F91F22D2F0;
var capturedTaskmaster = world.Actors.GetValueOrDefault(capturedTaskmasterId);
Check(minesCreatures.Count == 19 && minesDrudges == 13 && minesRooms.Count == 52 && minesMissingSource.Count == 0 &&
      minesCreatures.All(a => !world.SurfaceUnresolved.Contains(a.Id)) &&
      minesCreatures.Where(a => DungeonCells.IsIndoor(a.At.Cell)).All(a => world.Dungeons[a.At.Cell] is not null) &&
      capturedTaskmaster is { Name: "Drudge Taskmaster", Generated: true, Entity: 0x47000FBD } &&
      cells.contains(new DataId(capturedTaskmaster.At.Cell)) && world.Dungeons[capturedTaskmaster.At.Cell] is not null &&
      mines.Count(a => a.IsNpc) == 0 && mines.Count(a => a.IsPortal) == 2,
    $"Arwic Mines: {minesCreatures.Count} enemies across {minesRooms.Count} retail rooms ({minesKinds}); " +
    $"{minesMissingSource.Count} of {minesSourceIds.Count} captured placements missing; {minesProps.Count} props ({minesPropKinds}); " +
    $"{mines.Count(a => a.IsNpc)} retail NPCs and {mines.Count(a => a.IsPortal)} portals in the mine; " +
    $"captured Taskmaster restored as a native Drudge Outcast at 0x{capturedTaskmaster?.At.Cell:X8}");
var crowdedArrival = world.Filled.Keys.Sum(block => world.Actors.Values.Count(a => a.Id >> 32 == 0x8140F600 && a.At.Cell >> 16 == block &&
    world.Actors.Values.Any(p => p.IsPortal && (p.Destination is { } d && d.Cell >> 16 == block && WorldPopulation.Distance(d, a.At) <= WorldPopulation.ArrivalClear ||
                                                p.At.Cell >> 16 == block && WorldPopulation.Distance(p.At, a.At) <= WorldPopulation.ArrivalClear))));
Check(world.RestoredByName > 0 && minesDrudges >= 4 && vaultCreatures.Count >= WorldPopulation.MinimumCreatures &&
      vaultCreatures.Any(a => a.Name.StartsWith("Elder ", StringComparison.Ordinal)) && crowdedArrival == 0,
    $"enemies: {world.RestoredByName} captured creatures restored by a 2002 creature's name ({minesDrudges} Drudges in the Arwic Mines); " +
    $"{world.Filled.Values.Sum()} added to {world.Filled.Count} quiet dungeons and vaults; the Arwic Vault holds {vaultCreatures.Count} " +
    $"({string.Join(", ", vaultCreatures.GroupBy(a => a.Name).Select(g => $"{g.Count()} {g.Key}"))}); none within {WorldPopulation.ArrivalClear} m of a way in");
// The wilderness (30 November): camps of the nearest kind on open dry land, never in a town or beside one.
var campers = world.Actors.Values.Where(a => a.Id >> 32 == 0x8140F500).ToList();
var townBlocks = world.Actors.Values.Where(a => (a.IsNpc || a.IsLifestone || a.IsPortal) && OutdoorGrid.IsOutdoor(a.At.Cell) && a.Id >> 32 != 0x8140F500)
    .Select(a => a.At.Cell >> 16).ToHashSet();
var inTown = campers.Count(c => townBlocks.Any(t => Math.Abs((int)(t >> 8) - (int)(c.At.Cell >> 24)) <= 1 && Math.Abs((int)(t & 255) - (int)((c.At.Cell >> 16) & 255)) <= 1));
var offLand = campers.Count(c => world.Surfaces.Ground(c.At) is not { } g || MathF.Abs(g.Z - c.At.Z) > 0.1f);
Check(world.WildAdded > 1000 && campers.Count == world.WildAdded && inTown == 0 && offLand == 0,
    $"the wilderness: {world.WildAdded} creatures in camps of the nearest kind on open dry land ({campers.Select(c => c.Name).Distinct().Count()} kinds, " +
    $"levels {campers.Min(c => c.Level)}-{campers.Max(c => c.Level)}); {inTown} in or beside a town, {offLand} off the ground" +
    (inTown == 0 ? "" : ": beside " + string.Join(", ", campers.SelectMany(c => world.Actors.Values.Where(a => (a.IsNpc || a.IsLifestone || a.IsPortal) &&
        OutdoorGrid.IsOutdoor(a.At.Cell) && Math.Abs((int)(a.At.Cell >> 24) - (int)(c.At.Cell >> 24)) <= 1 && Math.Abs((int)((a.At.Cell >> 16) & 255) - (int)((c.At.Cell >> 16) & 255)) <= 1))
        .Select(a => $"{a.Name} 0x{a.Id:X16} at 0x{a.At.Cell:X8}").Distinct().Take(6)) + "; campers at " +
        string.Join(", ", campers.Where(c => townBlocks.Any(t => Math.Abs((int)(t >> 8) - (int)(c.At.Cell >> 24)) <= 1 && Math.Abs((int)(t & 255) - (int)((c.At.Cell >> 16) & 255)) <= 1))
            .Take(6).Select(c => $"{c.Name} 0x{c.Id:X16} at 0x{c.At.Cell:X8}"))));
// Vault doors (0.4.59, your "refresh enemies outside of the Arwic vault restore"): guards of the vault's own glyph carriers round
// every lonely door, never by a lifestone; and captured creatures the 2002 data lacks restored as their kin (the Dank Vermin Watcher).
var doorGuards = world.Actors.Values.Where(a => a.Id >> 32 == 0x8140F700).ToList();
int AroundDoor(Placement door) => world.Actors.Values.Count(a => a.IsCreature && !a.Temporary && OutdoorGrid.IsOutdoor(a.At.Cell) &&
    WorldPopulation.GroundDistance(door, a.At) <= WorldPopulation.GuardFar);
var arwicDoor = world.Glyphs!.Vaults.First(v => v.Key == "Arwic").Entrance!.At;
var arwicGuards = world.Actors.Values.Where(a => a.IsCreature && !a.Temporary && OutdoorGrid.IsOutdoor(a.At.Cell) && WorldPopulation.GroundDistance(arwicDoor, a.At) <= WorldPopulation.GuardFar).ToList();
var lonelyDoors = world.Glyphs.Vaults.Where(v => v.Entrance is { } e && AroundDoor(e.At) < WorldPopulation.VaultGuards).Select(v => $"{v.Key} {AroundDoor(v.Entrance!.At)}").ToList();
var byLifestone = doorGuards.Count(g => world.Actors.Values.Any(l => l.IsLifestone && WorldPopulation.FrameDistance(l.At, g.At) < WorldPopulation.GuardClearOfLifestone));
var guardsOffLand = doorGuards.Count(c => world.Surfaces.Ground(c.At) is not { } g || MathF.Abs(g.Z - c.At.Z) > 0.1f);
Check(lonelyDoors.Count == 0 && byLifestone == 0 && guardsOffLand == 0 &&
      world.RestoredByKin.Any(k => k.Name == "Dank Vermin Watcher" && k.Kin == "Dank Vermin"),
    $"vault doors: {doorGuards.Count} guards outside {world.Guarded.Count} doors; the Arwic Vault's door has {arwicGuards.Count} creatures within " +
    $"{WorldPopulation.GuardFar} m ({string.Join(", ", arwicGuards.GroupBy(a => a.Name).Select(g => $"{g.Count()} {g.Key} level {g.First().Level}"))}); " +
    $"{byLifestone} by a lifestone, {guardsOffLand} off the ground; doors with fewer than {WorldPopulation.VaultGuards}: " +
    $"{(lonelyDoors.Count == 0 ? "none" : string.Join(", ", lonelyDoors))}; {world.RestoredByKin.Count} captured creatures restored as their kin " +
    $"({string.Join(", ", world.RestoredByKin.Take(8).Select(k => $"{k.Name} as {k.Kin}"))})");
// Item icons: every item the world can hand out names an icon the 2002 data has (without one the pack shows an hourglass).
var iconless = world.ItemTemplates.Values.Where(t => t.Icon == 0 || !portal.contains(new DataId(t.Icon))).ToList();
Check(iconless.Count == 0, $"every one of the {world.ItemTemplates.Count} item definitions the world hands out has an installed icon" +
    (iconless.Count == 0 ? "" : $": {iconless.Count} lack one ({string.Join(", ", iconless.Take(12).Select(t => $"{t.Name} 0x{t.Entity:X8} icon 0x{t.Icon:X8}"))})"));
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_ICONS") is { Length: > 0 } otherDats)
    foreach (var other in otherDats.Split(';'))
    {
        using var copy = new DatReader(other);
        var icons = world.ItemTemplates.Values.Select(t => t.Icon).Where(i => i != 0).Distinct().ToList();
        var absent = icons.Count(i => !copy.contains(new DataId(i)));
        var changed = icons.Where(i => copy.contains(new DataId(i)) && !copy.readFileBytes(new DataId(i)).SequenceEqual(portal.readFileBytes(new DataId(i)))).ToList();
        Console.WriteLine($"DIAGICONS {other}: {icons.Count} item icons, {absent} absent, {changed.Count} changed{(changed.Count > 0 ? ": " + string.Join(", ", changed.Take(8).Select(i => $"0x{i:X8}")) : "")}");
    }
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_BLOCK") is { Length: > 0 } blockHex)
{
    var block = Convert.ToUInt32(blockHex, 16);
    var roomIds = cells.dids.Select(d => d.id).Where(id => id >> 16 == block && DungeonCells.IsIndoor(id)).ToList();
    var here = world.Actors.Values.Where(a => a.At.Cell >> 16 == block).ToList();
    Console.WriteLine($"DIAGBLOCK 0x{block:X4}: {roomIds.Count} rooms in cell_1.dat, {world.Surfaces.RoomFloors(block).Count} with a floor; " +
        $"{here.Count(a => a.IsCreature)} creatures, {here.Count(a => a.IsNpc)} NPCs, {here.Count(a => a.IsPortal)} portals, {here.Count(a => !a.IsCreature && !a.IsNpc && !a.IsPortal)} other objects; " +
        $"dungeon list: {world.DungeonList.FirstOrDefault(d => d.Landblock == block)?.Name ?? "-"}");
    foreach (var p in here.Where(a => a.IsPortal))
        Console.WriteLine($"DIAGBLOCK   portal {p.Name} 0x{p.Id:X16} at 0x{p.At.Cell:X8} -> {(p.Destination is { } d ? $"0x{d.Cell:X8} ({d.X:0.0},{d.Y:0.0},{d.Z:0.0})" : "nowhere")}{(p.RequiredGlyph is { } g0 ? $", needs {g0}" : "")}");
    foreach (var g in here.GroupBy(a => a.Name).OrderByDescending(g => g.Count()).Take(15))
        Console.WriteLine($"DIAGBLOCK   {g.Count()} x {g.Key} (level {g.First().Level}{(g.First().IsCreature ? ", creature" : "")})");
    var blockRows = json.RootElement.GetProperty("objects").EnumerateArray().Concat(json.RootElement.GetProperty("capturedObjects").EnumerateArray())
        .Where(r => r.TryGetProperty("cell", out var c) && Convert.ToUInt32(c.GetString()!, 16) >> 16 == block).ToList();
    foreach (var p in world.Actors.Values.Where(a => a.IsPortal && a.Destination is { } d && d.Cell >> 16 == block && a.At.Cell >> 16 != block))
        Console.WriteLine($"DIAGBLOCK   way in: portal {p.Name} 0x{p.Id:X16} at 0x{p.At.Cell:X8} -> 0x{p.Destination!.Cell:X8} ({p.Destination.X:0.0},{p.Destination.Y:0.0},{p.Destination.Z:0.0}); words: {p.Description}");
    foreach (var r in blockRows.Take(40))
        Console.WriteLine($"DIAGBLOCK   captured {(r.TryGetProperty("name", out var nm) ? nm.GetString() : "?")} entity {r.GetProperty("entity").GetString()} at {r.GetProperty("cell").GetString()} " +
            $"({(r.TryGetProperty("x", out var x) ? x.ToString() : "?")}, {(r.TryGetProperty("y", out var y) ? y.ToString() : "?")}, {(r.TryGetProperty("z", out var z) ? z.ToString() : "?")})" +
            $"{(r.TryGetProperty("visual", out var vis) ? " visual " + vis : "")}{(r.TryGetProperty("iid", out var iid) ? " iid " + iid : "")}");
    foreach (var id in roomIds.Take(30))
        if (world.Dungeons[id] is { } room)
            Console.WriteLine($"DIAGBLOCK   room 0x{id:X8} origin ({room.X:0.0},{room.Y:0.0},{room.Z:0.0}) doorways {string.Join(",", room.Doorways.Select(d => $"{d & 0xFFFF:X}"))} floor {(world.Surfaces.RoomFloors(block).FirstOrDefault(f => f.Cell == id) is { } f ? $"({f.X:0.0},{f.Y:0.0},{f.Z:0.0})" : "-")}");
    Console.WriteLine($"DIAGBLOCK   capture rows there: {blockRows.Count}; their entities absent from 2002 data: " +
        $"{blockRows.Count(r => !portal.contains(new DataId(Convert.ToUInt32(r.GetProperty("entity").GetString()!, 16))))}; names: " +
        string.Join(", ", blockRows.Select(r => r.TryGetProperty("name", out var n) ? n.GetString() : "?").GroupBy(n => n).OrderByDescending(g => g.Count()).Take(12).Select(g => $"{g.Count()}x {g.Key}")));
}
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_SHARDS") == "1")
{
    foreach (var q in world.RetailQuests.Where(q => q.Kind == RetailQuestKind.Shard || q.Name.Contains("Arwic", StringComparison.OrdinalIgnoreCase)))
        Console.WriteLine($"DIAGSHARD quest 0x{q.Id:X8} {q.Class} \"{q.Name}\" [{q.Kind} {q.Target}] desc: {q.Description.Replace("\n", " ")} | journal: {string.Join(" || ", q.Journal.Select(j => j.Replace("\n", " ")))}");
    foreach (var a in world.Actors.Values.Where(a => System.Text.RegularExpressions.Regex.IsMatch(a.Name, "(?i)shard|crystal|menhir")).GroupBy(a => a.Name))
        Console.WriteLine($"DIAGSHARD actor {g(a)}");
    static string g(IGrouping<string, WorldActor> grp) => $"{grp.Count()} x \"{grp.Key}\" entity 0x{grp.First().Entity:X8} visual 0x{grp.First().Visual:X8} type 0x{grp.First().Type:X} at 0x{grp.First().At.Cell:X8}";
    foreach (var t in world.ItemTemplates.Values.Where(t => System.Text.RegularExpressions.Regex.IsMatch(t.Name, "(?i)shard|crystal")).Take(20))
        Console.WriteLine($"DIAGSHARD item 0x{t.Entity:X8} visual 0x{t.Visual:X8} \"{t.Name}\"");
    // The vaults' story shards (0.4.60): where each stands, how far one walks to it, and where its interior's warden stands.
    foreach (var s in world.Shards.All)
    {
        var walk = world.Dungeons.WalkingDistances(s.Inside.Cell);
        var warden = world.Actors.Values.FirstOrDefault(a => a.IsCreature && a.WardenOf is not null && a.At.Cell >> 16 == s.Actor.At.Cell >> 16);
        Console.WriteLine($"DIAGSHARD placed {s.Name} {s.Where}{(s.Retail ? " (retail spot)" : "")}: room 0x{s.Actor.At.Cell:X8}, a {walk.GetValueOrDefault(s.Actor.At.Cell):0} m walk " +
            $"(furthest {walk.Values.DefaultIfEmpty(0).Max():0} m of {walk.Count} rooms), {WorldPopulation.Distance(s.Inside, s.Actor.At):0} m straight from the arrival 0x{s.Inside.Cell:X8}; " +
            $"warden {warden?.Name ?? "none"}{(warden is null ? "" : $" in 0x{warden.At.Cell:X8}, {walk.GetValueOrDefault(warden.At.Cell):0} m walk, {WorldPopulation.Distance(warden.At, s.Actor.At):0} m from the shard")}");
    }
}
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_WEAPONS") == "1")
{
    // The weapons' own speed (IntStat 601 Weapon_Speed) and damage (600), offence (605), combat delay (611), variance (float 1000).
    var seen = 0;
    foreach (var t in world.ItemTemplates.Values.Where(t => t.Implement != 0).OrderBy(t => t.Name))
    {
        try
        {
            using var reader = new AC2RE.Definitions.AC2Reader(new MemoryStream(portal.readFileBytes(new AC2RE.Definitions.DataId(0x81000000 | (t.Entity & 0xFFFFFF)))));
            var q = new CBaseQualities(reader);
            string I(uint k) => q.ints?.TryGetValue((IntStat)k, out var v) == true ? v.ToString() : "-";
            string F(uint k) => q.floats?.TryGetValue((FloatStat)k, out var v) == true ? v.ToString("0.###") : "-";
            if (seen++ < 60)
                Console.WriteLine($"DIAGWEAPON {t.Name,-28} implement {t.Implement,5} speed {I(601),4} damage {I(600),4} offence {I(605),4} delay {I(611),4} variance {F(1000),5} stance {I(602)}");
        }
        catch (Exception) { }
    }
    Console.WriteLine($"DIAGWEAPON {seen} weapon templates");
}
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_HELD") is { Length: > 0 } heldWords)
{
    // Hand-held templates (slots 0x40/0x80) whose name holds one of the words: their holding locations as the data gives them
    // (IntStat 0x114 primary, 0x115 secondary, 0x11A preferred, 283 precluded) and every other int in 0x110-0x11F.
    var words = heldWords.Split(',', StringSplitOptions.RemoveEmptyEntries);
    foreach (var t in world.ItemTemplates.Values.Where(t => (t.Mask & 0xC0) != 0 && (words.Contains("*") || words.Any(w => t.Name.Contains(w, StringComparison.OrdinalIgnoreCase)))).OrderBy(t => t.Name).Take(80))
    {
        try
        {
            using var reader = new AC2RE.Definitions.AC2Reader(new MemoryStream(portal.readFileBytes(new AC2RE.Definitions.DataId(0x81000000 | (t.Entity & 0xFFFFFF)))));
            var q = new CBaseQualities(reader);
            var ints = (q.ints ?? new()).Where(p => (uint)p.Key is >= 0x110 and <= 0x11F or 283 or 602 or 4000).OrderBy(p => (uint)p.Key).Select(p => $"{(uint)p.Key:X}={p.Value}");
            Console.WriteLine($"DIAGHELD {t.Name,-30} entity 0x{t.Entity:X8} mask 0x{t.Mask:X} hand {t.Hand} secondary {t.Secondary} preferred {t.Preferred} | {string.Join(" ", ints)}");
        }
        catch (Exception e) { Console.WriteLine($"DIAGHELD {t.Name}: {e.Message}"); }
    }
}
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_ENUMS") is { Length: > 0 } enumWords)
{
    // Every name in the data's enumeration tables (0x23...) holding one of the words (comma-separated), with its table and value.
    var wanted = enumWords.Split(',', StringSplitOptions.RemoveEmptyEntries);
    foreach (var id in portal.dids.Where(d => d.id >> 24 == 0x23))
    {
        try
        {
            using var reader = new AC2RE.Definitions.AC2Reader(new MemoryStream(portal.readFileBytes(id)));
            foreach (var (value, name) in new AC2RE.Definitions.EnumMapper(reader).idToString)
                if (wanted.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase)))
                    Console.WriteLine($"DIAGENUM 0x{id.id:X8} 0x{value:X8} {name}");
        }
        catch (Exception) { }
    }
}
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_QUESTROOT") is { Length: > 0 } questWords)
{
    // The quest classes' data records (0x70000000 | type): the root's words and each member they name.
    using var library = portal.getFileReader(new AC2RE.Definitions.DataId(0x56000005));
    var questClasses = new AC2RE.Definitions.WLib(library, AC2RE.Definitions.SectionType.VTable).byteStream.vTable.packageNameToType;
    foreach (var (name, type) in questClasses.Where(p => p.Key.StartsWith("Quest") && questWords.Split(',').Any(w => p.Key.Contains(w, StringComparison.OrdinalIgnoreCase))).OrderBy(p => p.Key).Take(12))
    {
        var did = new AC2RE.Definitions.DataId(0x70000000u | (uint)type);
        if (!portal.contains(did)) { Console.WriteLine($"DIAGQUEST {name}: no record 0x{did.id:X8}"); continue; }
        var members = MODAC2.Server.WState.Read(portal.readFileBytes(did));
        if (members is null || members.Count == 0) continue;
        Console.WriteLine($"DIAGQUEST {name} 0x{did.id:X8}: root {string.Join(" ", members[0].Fields.Select(f => $"{f:X8}"))}");
        foreach (var m in members.Skip(1).Take(14))
            Console.WriteLine($"DIAGQUEST    member {m.Id:X8}: pkg {m.Package:X} flags {m.Flags:X8} fields [{string.Join(" ", (m.Fields ?? []).Take(12).Select(f => $"{f:X8}"))}] native [{string.Join(" ", (m.Native ?? []).Take(12).Select(f => $"{f:X8}"))}] hash {(m.Hash is null ? "-" : string.Join(",", m.Hash.Take(6).Select(h => $"{h.Key:X}->{h.Value:X}")))} extra {m.Extra:X8} text {(m.Text is null ? "-" : $"{m.Text.tableDid.id:X8}/{m.Text.stringId.id:X8}")}");
    }
}
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_RECORD") is { Length: > 0 } recordHex)
    foreach (var hex in recordHex.Split(','))
    {
        var did = new AC2RE.Definitions.DataId(Convert.ToUInt32(hex, 16));
        if (!portal.contains(did)) { Console.WriteLine($"DIAGRECORD 0x{did.id:X8}: absent"); continue; }
        var recordBytes = portal.readFileBytes(did);
        var members = MODAC2.Server.WState.Read(recordBytes);
        Console.WriteLine($"DIAGRECORD 0x{did.id:X8}: {recordBytes.Length} bytes, {(members is null ? "not a WState record" : $"{members.Count} members")}; first words {string.Join(" ", Enumerable.Range(0, Math.Min(16, recordBytes.Length / 4)).Select(i => $"{BitConverter.ToUInt32(recordBytes, i * 4):X8}"))}");
        foreach (var m in (members ?? []).Take(40))
            Console.WriteLine($"DIAGRECORD    member {m.Id:X8}: pkg {m.Package:X} flags {m.Flags:X8} extra {m.Extra:X8} fields [{string.Join(" ", m.Fields.Take(16).Select(f => $"{f:X8}"))}] native [{string.Join(" ", (m.Native ?? []).Take(16).Select(f => $"{f:X8}"))}] hash {(m.Hash is null ? "-" : string.Join(",", m.Hash.Take(8).Select(h => $"{h.Key:X}->{h.Value:X}")))} text {(m.Text is null ? "-" : $"{m.Text.tableDid.id:X8}/{m.Text.stringId.id:X8}")}");
    }
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_PACKAGES") is { Length: > 0 } packageWords)
{
    // The script library's class names by package type: those named, and those whose name holds a word.
    using var lib = portal.getFileReader(new AC2RE.Definitions.DataId(0x56000005));
    var types = new AC2RE.Definitions.WLib(lib, AC2RE.Definitions.SectionType.VTable).byteStream.vTable.packageNameToType;
    foreach (var (name, type) in types.OrderBy(p => (uint)p.Value))
        if (packageWords.Split(',').Any(w => w.StartsWith("0x") ? (uint)type == Convert.ToUInt32(w, 16) : name.Contains(w, StringComparison.OrdinalIgnoreCase)))
            Console.WriteLine($"DIAGPACKAGE 0x{(uint)type:X4} {name}");
}
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_LOCAL") == "1")
{
    // What local_English.dat holds: records by kind (top 12 bits), with their count and size, and the largest of each kind.
    using var local = new DatReader(Path.Combine(directory, "local_English.dat"));
    foreach (var g in local.dids.GroupBy(d => d.id >> 20).OrderBy(g => g.Key))
    {
        var sizes = g.Select(d => (Id: d.id, Size: local.readFileBytes(d).Length)).OrderByDescending(x => x.Size).ToList();
        if (g.Key == 0x610)
            foreach (var x in sizes.OrderBy(x => x.Id))
            {
                var head = local.readFileBytes(new AC2RE.Definitions.DataId(x.Id));
                Console.WriteLine($"DIAGLOCAL    0x{x.Id:X8} {x.Size} bytes: {string.Join(" ", head.Take(48).Select(b => $"{b:X2}"))} | {new string(head.Take(64).Select(b => b is >= 32 and < 127 ? (char)b : '.').ToArray())}");
            }
        Console.WriteLine($"DIAGLOCAL 0x{g.Key:X3}xxxxx: {sizes.Count} records, {sizes.Sum(x => (long)x.Size) / 1024} KB; largest {string.Join(", ", sizes.Take(6).Select(x => $"0x{x.Id:X8} {x.Size / 1024} KB"))}");
    }
}
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_LIFESTONES") == "1")
{
    // The world's lifestones nearest a starting place (Arwic's by default): entity, model, place and turn.
    var from = new Placement(0x75B90031, 131.13126f, 13.535009f, 126.6f, 0);
    foreach (var stone in world.Actors.Values.Where(a => a.IsLifestone).OrderBy(a => WorldPopulation.Distance(from, a.At) is var d && float.IsFinite(d) ? d : float.MaxValue).Take(8))
        Console.WriteLine($"DIAGLIFESTONE {WorldPopulation.Distance(from, stone.At),7:0} m  {stone.Name} id 0x{stone.Id:X16} entity 0x{stone.Entity:X8} visual 0x{stone.Visual:X8} " +
                          $"cell 0x{stone.At.Cell:X8} ({stone.At.X:0.0}, {stone.At.Y:0.0}, {stone.At.Z:0.0}) turn [{string.Join(", ", stone.Orientation.Select(v => v.ToString("0.###")))}] scale {stone.Scale}");
    Console.WriteLine($"DIAGLIFESTONE {world.Actors.Values.Count(a => a.IsLifestone)} lifestones in the world");
}
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_TEXT") is { Length: > 0 } textWords)
{
    // Every string of local_English.dat's string tables (0x25...) holding one of the words (comma-separated): table, key, text.
    var wanted = textWords.Split(',', StringSplitOptions.RemoveEmptyEntries);
    using var localDat = new DatReader(Path.Combine(directory, "local_English.dat"));
    foreach (var id in localDat.dids.Where(d => d.id >> 24 == 0x25))
    {
        try
        {
            using var reader = new AC2RE.Definitions.AC2Reader(new MemoryStream(localDat.readFileBytes(id)));
            var table = new AC2RE.Definitions.StringTable(reader);
            foreach (var (key, entry) in table.strings)
                foreach (var text in entry.strings)
                    if (wanted.Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase)))
                        Console.WriteLine($"DIAGTEXT 0x{id.id:X8} key 0x{key.id:X8} ({entry.strings.Count} string(s)): {text.Replace("\n", "\\n")}");
        }
        catch (Exception) { }
    }
}
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_FINDWORD") is { Length: > 0 } wordList)
{
    // Every record of portal.dat (and local_English.dat) holding one of the words, and where in it.
    var words = wordList.Split(',').Select(w => Convert.ToUInt32(w, 16)).ToHashSet();
    using var localDat = new DatReader(Path.Combine(directory, "local_English.dat"));
    foreach (var (dat, label) in new[] { (portal, "portal"), (localDat, "local") })
        foreach (var id in dat.dids)
        {
            if (id.id >> 24 is 0x61 or 0x41 or 0x0C or 0x01 or 0x02 or 0x0D) continue; // sounds, surfaces, models: not tables
            byte[] b; try { b = dat.readFileBytes(id); } catch { continue; }
            for (var i = 0; i + 4 <= b.Length; i += 4)
                if (words.Contains(BitConverter.ToUInt32(b, i)))
                { Console.WriteLine($"DIAGFIND {label} 0x{id.id:X8} ({b.Length} bytes) holds 0x{BitConverter.ToUInt32(b, i):X8} at {i}"); }
        }
}
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_WORDS") is { Length: > 0 } wordsOf)
{
    // A record's raw words (portal.dat, else local_English.dat), 8 to a line with their offsets and as text.
    using var localWords = new DatReader(Path.Combine(directory, "local_English.dat"));
    foreach (var hex in wordsOf.Split(','))
    {
        var did = new AC2RE.Definitions.DataId(Convert.ToUInt32(hex.Split(':')[0], 16));
        var from = hex.Contains(':') ? Convert.ToInt32(hex.Split(':')[1]) : 0; var count = hex.Split(':').Length > 2 ? Convert.ToInt32(hex.Split(':')[2]) : 512;
        var dat = portal.contains(did) ? portal : localWords;
        var raw = dat.readFileBytes(did);
        Console.WriteLine($"DIAGWORDS 0x{did.id:X8} {raw.Length} bytes");
        for (var i = from; i < Math.Min(raw.Length, from + count); i += 32)
            Console.WriteLine($"DIAGWORDS   {i,5}: {string.Join(" ", Enumerable.Range(0, Math.Min(8, (raw.Length - i) / 4)).Select(k => $"{BitConverter.ToUInt32(raw, i + k * 4):X8}"))}  {new string(raw.Skip(i).Take(32).Select(b => b is >= 32 and < 127 ? (char)b : '.').ToArray())}");
    }
}
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_ACT") is { Length: > 0 } actHex)
{
    // An act's scenes as the data keeps them (ActOsteth 0x70001A86 ...): each gmSceneInfo native's words, whole.
    var record = MODAC2.Server.WState.Read(portal.readFileBytes(new AC2RE.Definitions.DataId(Convert.ToUInt32(actHex, 16))))!;
    foreach (var m in record.Where(m => m.Native is { Length: > 8 }))
        Console.WriteLine($"DIAGACT member {m.Id:X}: {m.Native!.Length} words: {string.Join(" ", m.Native.Select(w => $"{w:X8}"))}");
}
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_EMOTES") == "1")
    foreach (var e in world.Emotes.Values.OrderBy(e => e.Command))
        Console.WriteLine($"DIAGEMOTE {e.Command} token 0x{e.Token:X} behavior 0x{e.Behavior:X8} self \"{e.SelfText}\"");
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_PROPS") == "1")
{
    var objects = world.Actors.Values.Where(a => !a.IsCreature && !a.IsNpc && !a.IsPortal && !a.IsLifestone).ToList();
    Console.WriteLine($"DIAGPROP {objects.Count} other objects, {objects.Select(a => a.Entity).Distinct().Count()} kinds");
    foreach (var g in objects.GroupBy(a => a.Entity).OrderByDescending(g => g.Count()).Take(45))
        Console.WriteLine($"DIAGPROP {g.Count(),5} x 0x{g.Key:X8} type 0x{g.First().Type:X} visual 0x{g.First().Visual:X8} \"{g.First().Name}\"");
}
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_SKILLS") == "1")
{
    foreach (var s in world.Skills.Values.OrderBy(s => s.Level).ThenBy(s => s.Vigor))
        Console.WriteLine($"DIAGSKILL level {s.Level,2} vigor {s.Vigor,4} species {s.Species} 0x{s.Id:X3} {s.Name} behavior 0x{s.Behavior:X} active 0x{s.ActiveFlags:X} hidden {s.Hidden}");
    Console.WriteLine($"DIAGSKILL starters: {string.Join(", ", new[] { AC2RE.Definitions.SpeciesType.Human, AC2RE.Definitions.SpeciesType.Tumerok, AC2RE.Definitions.SpeciesType.Lugian }.SelectMany(sp => Script2002.StarterSkills(sp)).Distinct().Select(id => world.Skills.TryGetValue(id, out var s) ? $"{s.Name} {s.Vigor}" : $"0x{id:X}"))}");
}
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_KIN") == "1")
{
    static string[] Words(string name) => name.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries)
        .Where(w => w.Length >= 4 && !w.Equals("Elder", StringComparison.OrdinalIgnoreCase)).Select(w => w.ToLowerInvariant()).ToArray();
    foreach (var g in world.RestoredByKin.GroupBy(k => (k.Name, k.Kin)).OrderByDescending(g => g.Count()))
        Console.WriteLine($"DIAGKIN {g.Count(),4} x {g.Key.Name} as {g.Key.Kin} (shared {Words(g.Key.Kin).Count(Words(g.Key.Name).Contains)})");
}
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_VAULTS") is { Length: > 0 } vaultWord)
    foreach (var vault in (world.Glyphs?.Vaults ?? []).Where(v => vaultWord == "1" || v.Key.Contains(vaultWord, StringComparison.OrdinalIgnoreCase)))
    {
        var door = vault.Entrance?.At ?? new Placement(vault.EntranceCell, 0, 0, 0, 0);
        var outside = world.Actors.Values.Where(a => a.IsCreature && !a.Temporary && OutdoorGrid.IsOutdoor(a.At.Cell))
            .Select(a => (Actor: a, Far: WorldPopulation.FrameDistance(door, a.At))).Where(x => x.Far <= 400).OrderBy(x => x.Far).ToList();
        var townish = world.Actors.Values.Where(a => (a.IsNpc || a.IsLifestone || a.IsPortal) && WorldPopulation.FrameDistance(door, a.At) <= 250)
            .GroupBy(a => a.IsNpc ? "NPC" : a.IsLifestone ? "lifestone" : "portal").Select(g => $"{g.Count()} {g.Key}(s)");
        Console.WriteLine($"DIAGVAULT {vault.PortalName} [{vault.Key}] glyph {vault.Glyph}: entrance room 0x{vault.EntranceCell:X8}, door at {door}; " +
            $"outdoor creatures within 100/200/400 m: {outside.Count(x => x.Far <= 100)}/{outside.Count(x => x.Far <= 200)}/{outside.Count}; " +
            $"within 250 m: {string.Join(", ", townish)}");
        foreach (var g in outside.GroupBy(x => x.Actor.Name).OrderBy(g => g.Min(x => x.Far)).Take(6))
            Console.WriteLine($"DIAGVAULT   {g.Count()} x {g.Key} (level {g.First().Actor.Level}), nearest {g.Min(x => x.Far):0} m{(g.Any(x => x.Actor.Generated) ? ", generated" : "")}");
        if (vaultWord == "1") continue;
        foreach (var person in world.Actors.Values.Where(a => (a.IsNpc || a.IsLifestone || a.IsPortal) && WorldPopulation.FrameDistance(door, a.At) <= 250))
            Console.WriteLine($"DIAGVAULT   {(person.IsNpc ? "NPC" : person.IsLifestone ? "lifestone" : "portal")} {person.Name} at {WorldPopulation.FrameDistance(door, person.At):0} m (0x{person.At.Cell:X8})");
        foreach (var g in world.Actors.Values.Where(a => a.IsCreature && !a.Temporary && a.Glyph == vault.Glyph).GroupBy(a => a.Name).OrderByDescending(g => g.Count()))
            Console.WriteLine($"DIAGVAULT   hoarder {g.Count()} x {g.Key} (levels {g.Min(a => a.Level)}-{g.Max(a => a.Level)}), {g.Count(a => OutdoorGrid.IsOutdoor(a.At.Cell))} outdoors");
        // What the captures saw round the door (every row within 300 m), and whether this world has it.
        static float Number(JsonElement row, string key) => row.TryGetProperty(key, out var v) &&
            float.TryParse(v.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : float.NaN;
        var near = json.RootElement.GetProperty("objects").EnumerateArray().Concat(json.RootElement.GetProperty("capturedObjects").EnumerateArray())
            .Select(r => (Row: r, At: r.TryGetProperty("cell", out var c) && float.IsFinite(Number(r, "x")) && float.IsFinite(Number(r, "y"))
                ? new Placement(Convert.ToUInt32(c.ToString().Replace("0x", ""), 16), Number(r, "x"), Number(r, "y"), Number(r, "z"), 0) : null))
            .Where(p => p.At is not null && WorldPopulation.FrameDistance(door, p.At) <= 300).ToList();
        foreach (var g in near.GroupBy(p => p.Row.TryGetProperty("name", out var n) ? n.GetString() : "?").OrderBy(g => g.Min(p => WorldPopulation.FrameDistance(door, p.At!))))
        {
            var first = g.First();
            var entity = first.Row.TryGetProperty("entity", out var e) ? e.GetString() : "?";
            var iid = first.Row.TryGetProperty("iid", out var i) ? i.GetString() : "?";
            var inWorld = g.Count(p => p.Row.TryGetProperty("iid", out var id) && ulong.TryParse(id.GetString()!.Replace("0x", ""), System.Globalization.NumberStyles.HexNumber, null, out var v) && world.Actors.ContainsKey(v));
            Console.WriteLine($"DIAGVAULT   captured {g.Count()} x {g.Key} (entity {entity}, first iid {iid}, {(OutdoorGrid.IsOutdoor(first.At!.Cell) ? "outdoors" : "indoors")}), " +
                $"nearest {g.Min(p => WorldPopulation.FrameDistance(door, p.At!)):0} m; {inWorld} in this world; entity in 2002 data: {portal.contains(new DataId(Convert.ToUInt32(entity!, 16)))}");
        }
    }
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_SAVES") is { Length: > 0 } savesPath)
{
    using var saves = JsonDocument.Parse(File.ReadAllText(savesPath));
    foreach (var c in saves.RootElement.EnumerateArray())
    {
        var items = c.TryGetProperty("Items", out var list) ? list.EnumerateArray().ToList() : [];
        var missing = items.Where(i => !world.ItemTemplates.ContainsKey(i.GetProperty("Entity").GetUInt32())).ToList();
        Console.WriteLine($"DIAGSAVE {c.GetProperty("Name").GetString()}: {items.Count} items, {missing.Count} without a definition the world knows: " +
            string.Join(", ", missing.Take(15).Select(i => $"{i.GetProperty("Name").GetString()} 0x{i.GetProperty("Entity").GetUInt32():X8}")));
    }
}
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_ITEMS") == "1")
    foreach (var t in world.ItemTemplates.Values.Where(t => System.Text.RegularExpressions.Regex.IsMatch(t.Name,
                 "(?i)potion|elixir|draught|tonic|kit|bandage|food|bread|apple|meat|fish|stew|pie|cheese|ration|drink|ale|wine|mead|herb|salve|scroll|gem|cake|berry|fruit|egg|jerky|honey"))
                 .OrderBy(t => t.Name).Take(120))
        Console.WriteLine($"DIAG item {t.Entity:X8} {t.Name} mask {t.Mask:X} visual {t.Visual:X8}");
if (Environment.GetEnvironmentVariable("MODAC2_DIAG_SIGHT") is { Length: > 0 } sightArgs)
{
    // creature iid hex, cell hex, x, y, z
    var a = sightArgs.Split(',');
    var who = world.Actors[Convert.ToUInt64(a[0], 16)];
    var spot = new Placement(Convert.ToUInt32(a[1], 16), float.Parse(a[2], System.Globalization.CultureInfo.InvariantCulture),
        float.Parse(a[3], System.Globalization.CultureInfo.InvariantCulture), float.Parse(a[4], System.Globalization.CultureInfo.InvariantCulture), 0);
    Console.WriteLine($"DIAGSIGHT {who.Name} at {who.At}; spot {spot}; ground under spot {world.Surfaces.Ground(spot)}; sees room {world.Dungeons.Sees(who.At.Cell, spot.Cell)}; " +
        $"sight {world.Surfaces.CreatureSight(who.At, spot)}; distance {WorldPopulation.Distance(who.At, spot):0.0}; route walkable {CreaturePath.Walkable(world.Surfaces, world.Dungeons, who.At.Cell, spot.Cell)}; " +
        $"next 0x{world.Dungeons.NextRoom(who.At.Cell, spot.Cell) ?? 0:X8}");
    var at = who.At; var side = 0; var chase = new CreaturePath.Progress();
    for (var i = 0; i < 60 && WorldPopulation.Distance(at, spot) > 4; i++)
        if (CreaturePath.Step(world.Surfaces, world.Dungeons, at, spot, 2f, ref side, chase) is { } s) at = s.At; else { Console.WriteLine($"DIAGSIGHT step {i}: none at {at}"); break; }
    Console.WriteLine($"DIAGSIGHT walk ends {at}, {WorldPopulation.Distance(at, spot):0.0} m away");
}
GlyphChecks.Run(world, portal, Check);
CraftingChecks.Run(world, portal, Check);
HarmfulEffectChecks.Run(world, Check);
ProfessionChecks.Run(world, Check);
// Scene refresh uses the spatial index, so removing the Arwic crowd must clear both views of the population.
StartArea.Load(Path.Combine(AppContext.BaseDirectory, "content", "start-area.json"));
var atStart = world.Near(StartArea.Spawn, StartArea.Metres, sight: true).ToList();
var crowd = atStart.Where(a => a.IsNpc && StartArea.RemovedPeople.Contains(NpcPopulation.Plain(a.Name)) && StartArea.Near(a.At))
    .Select(a => a.Id).ToHashSet();
var removed = StartArea.RemovePeople(world);
var visibleAfterRemoval = world.Near(StartArea.Spawn, StartArea.Metres, sight: true).Select(a => a.Id).ToHashSet();
Check(crowd.Count > 0 && removed == crowd.Count && crowd.All(id => !world.Actors.ContainsKey(id)) &&
    visibleAfterRemoval.SetEquals(atStart.Select(a => a.Id).Except(crowd)),
    $"disabled all {removed} Arwic crowd actors in the population and scene index, leaving the other actors visible");
Console.WriteLine(failures == 0 ? "ALL NPC CHECKS PASSED" : $"{failures} FAILED");
return failures;
