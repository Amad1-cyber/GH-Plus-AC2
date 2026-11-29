using System.Collections;
using System.Reflection;
using System.Text.Json;
using AC2RE.Definitions;

var game = args.Length > 0 ? args[0] : @"C:\Program Files (x86)\Microsoft Games\Asheron's Call 2";
using var portal = new DatReader(Path.Combine(game, "portal.dat"));
if (args.Skip(1).Contains("connection-audit")) { ConnectionAudit.Run(portal, game); return; }
if (args.Length > 2 && args[1] == "gameplay-audit") { GameplayAudit.Run(portal, game, args[2]); return; }
if (args.Length > 2 && args[1] == "craft-audit") { CraftingAudit.Run(portal, game, args[2]); return; }
if (args.Skip(1).Contains("terrain-probe"))
{
    var landscape = portal.readFileBytes(new DataId(0x36000000));
    Console.WriteLine($"LANDSCAPE bytes={landscape.Length} prefix={Convert.ToHexString(landscape.AsSpan(0, 52))}");
    using var cells = new DatReader(Path.Combine(game, "cell_1.dat"));
    var groundType = Assembly.Load("MODAC2.Server").GetType("MODAC2.Server.TerrainGround")!;
    var ground = Activator.CreateInstance(groundType, BindingFlags.Instance | BindingFlags.NonPublic, null, [portal, cells], null)!;
    var sample = groundType.GetMethod("At", BindingFlags.Instance | BindingFlags.NonPublic)!;
    if (args.Length >= 5)
    {
        var atCell = Convert.ToUInt32(args[2].Replace("0x", "", StringComparison.OrdinalIgnoreCase), 16);
        var px = float.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture);
        var py = float.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture);
        Console.WriteLine($"REQUESTED GROUND {atCell:X8} {px} {py} = {sample.Invoke(ground, [atCell, px, py])}");
    }
    Console.WriteLine($"ARWIC GROUND {sample.Invoke(ground, [0x75B90031u, 131.13126f, 13.535009f])} (real start Z 126.6)");
    Console.WriteLine($"LUGIAN GROUND {sample.Invoke(ground, [0x58740039u, 147.74f, 15.13f])} (real start Z 161.75)");
    foreach (var id in new uint[] { 0x75B9FFFF, 0x5874FFFF })
    {
        using var reader = cells.getFileReader(new DataId(id));
        try { var land = new CLandBlockData(reader); Console.WriteLine($"{id:X8} heights={land.heights.Count} infos={land.cellInfos.Count} values={string.Join(',', land.heights.Take(81))}"); }
        catch (Exception ex) { Console.WriteLine($"{id:X8} {ex.Message} bytes={Convert.ToHexString(cells.readFileBytes(new DataId(id)).AsSpan(0, 64))}"); }
    }
    foreach (var id in portal.dids.Where(d => d.id >> 24 == 0x19 || d.id >> 24 == 0x7F)) Console.WriteLine($"REGION {id.id:X8}");
    return;
}
if (args.Skip(1).Contains("content-audit")) { ContentAudit.Run(portal, game); return; }
if (args.Skip(1).Contains("social-layouts"))
{
    using var reader = portal.getFileReader(new DataId(0x56000005));
    var lib = new WLib(reader, SectionType.Opcode, SectionType.VTable);
    var vt = lib.byteStream.vTable;
    var code = lib.byteStream.opcodeStream.opcodeBytes;
    File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory, "script-opcodes.bin"), code);
    foreach (var package in new[] { 0x1B5, 0x1B6, 0x1EE, 0x1EF, 0x1F0, 0x1F1, 0x203, 0x20C, 0x1AA4 })
    {
        Console.WriteLine($"PACKAGE {package:X4} words={vt.packageInfo[package].size} names=" +
            string.Join(",", vt.packageNameToType.Where(p => (uint)p.Value == package).Select(p => p.Key)));
        var functions = vt.funcMapper[package];
        for (var fn = 0; fn < functions.Count; fn++)
        {
            var location = functions[fn];
            if (location.packageNum >= vt.vTable.Count || location.funcNum >= vt.vTable[location.packageNum].Count) continue;
            var offset = vt.vTable[location.packageNum][location.funcNum];
            if (offset == 0 || offset >= code.Length) continue;
            var words = new List<string>();
            var next = vt.vTable.SelectMany(t => t).Where(o => o > offset && o < code.Length).DefaultIfEmpty((uint)code.Length).Min();
            for (var i = (int)offset; i + 4 <= Math.Min(code.Length, next) && words.Count < 300; i += 4)
            {
                var word = BitConverter.ToUInt32(code, i);
                if (word == 0x4C && words.Count > 0) break;
                words.Add(word.ToString("X8"));
            }
            Console.WriteLine($"FN {package:X4}:{fn:X4} @{offset:X} " + string.Join(" ", words));
        }
    }
    return;
}
if (args.Skip(1).Contains("scripts"))
{
    foreach (var id in portal.dids.Where(d => d.id >> 24 == 0x56))
    {
        using var reader = portal.getFileReader(id);
        var lib = new WLib(reader, SectionType.ExportTable, SectionType.Opcode, SectionType.VTable);
        Console.WriteLine($"LIB {id.id:X8} exports={lib.byteStream.exports.Count}: " + string.Join(", ", lib.byteStream.exports.Take(5).Select(p => $"{p.args.name}/{(uint)p.args.packageType:X8}")));
        var vt = lib.byteStream.vTable;
        Console.WriteLine($"COUNTS mapper={vt.funcMapper.Count} vtable={vt.vTable.Count} info={vt.packageInfo.Count} types={vt.packageTypeId.Count}");
        foreach (int pi in new[]{0x231,0x245})
        {
            Console.WriteLine($"DIRECT {pi:X} size={vt.packageInfo[pi].size} mapping="+string.Join(" ",vt.funcMapper[pi].Take(42).Select(v=>v.id.ToString("X8"))));
            var code = lib.byteStream.opcodeStream.opcodeBytes;
            for (int fn=0;fn<Math.Min(vt.funcMapper[pi].Count,35);fn++)
            {
                var loc=vt.funcMapper[pi][fn];
                if(loc.packageNum>=vt.vTable.Count || loc.funcNum>=vt.vTable[loc.packageNum].Count)continue;
                var at=vt.vTable[loc.packageNum][loc.funcNum]/4;
                if(at==0 || at>=code.Length/4) continue;
                Console.WriteLine($"DIRECTFN {pi:X}:{fn:X} @{at} "+string.Join(" ",Enumerable.Range((int)at,20).Where(i=>i*4+4<=code.Length).Select(i=>BitConverter.ToUInt32(code,i*4).ToString("X8"))));
            }
        }
        for (var index = 0; index < vt.packageTypeId.Count; index++)
        {
            var pkg = (uint)vt.packageTypeId[index];
            if (pkg is not (0x231 or 0x245 or 0x01C5 or 0xB6)) continue;
            Console.WriteLine($"VTABLE {pkg:X} index={index} size={vt.packageInfo[index].size}");
            var code = lib.byteStream.opcodeStream.opcodeBytes;
            for (var j = 0; j < Math.Min(vt.vTable[index].Count, 45); j++)
            {
                var at = vt.vTable[index][j];
                if (at >= code.Length / 4) continue;
                Console.WriteLine($"VT {j:X} @{at}: " + string.Join(" ", Enumerable.Range((int)at, 24).Where(i => i*4+4<=code.Length).Select(i=>BitConverter.ToUInt32(code,i*4).ToString("X8"))));
            }
        }
        foreach (var p in lib.byteStream.exports.Where(p => new[]{"SkillInfo", "UsageDesc", "ActiveSkill", "WM_Skill"}.Any(n => p.args.name.Contains(n, StringComparison.OrdinalIgnoreCase)) || ((uint)p.args.packageType & 0xFFFF) is 0x231 or 0x245 || ((uint)p.args.packageType >> 16) is 0x231 or 0x245))
        {
            Console.WriteLine($"PACKAGE {id.id:X8} {p.args.name} {(uint)p.args.packageType:X4} size={p.args.size}");
            Console.WriteLine(JsonSerializer.Serialize(p.args.checkpoints.Select(c => new { c.Key, c.Value.offset, c.Value.tag })));
            foreach (var f in p.funcs.Where(f => f.name.Contains("Trained") || f.name.Contains("Recall") || f.name.Contains("Use") || f.name.Contains("Info")))
            {
                var bytes = lib.byteStream.opcodeStream.opcodeBytes;
                Console.WriteLine($"FUNCTION {f.name} offset={f.offset} size={f.size} " +
                    string.Join(" ", Enumerable.Range((int)f.offset, (int)Math.Min(f.size, 35)).Where(i => i*4+4 <= bytes.Length)
                        .Select(i => BitConverter.ToUInt32(bytes, i*4).ToString("X8"))));
            }
        }
    }
    return;
}
var assembly = Assembly.Load("MODAC2.Server");
var world = assembly.GetType("MODAC2.Server.WorldData")!.GetMethod("Load")!.Invoke(null, [game])!;
var population = world.GetType().GetProperty("Population")!.GetValue(world)!;
var actors = (IDictionary)population.GetType().GetProperty("Actors")!.GetValue(population)!;
object Field(object obj, string name) => obj.GetType().GetField(name)!.GetValue(obj)!;
uint TypeOf(object a) => (uint)Field(a, "Type");
if (args.Skip(1).Contains("npc-roster"))
{
    var roster = actors.Values.Cast<object>().Where(a => (bool)a.GetType().GetProperty("IsNpc")!.GetValue(a)!)
        .Select(a => new { Id = $"0x{(ulong)Field(a, "Id"):X16}", Entity = $"0x{(uint)Field(a, "Entity"):X8}",
            SourceEntity = $"0x{(uint)Field(a, "NpcSourceEntity"):X8}", Visual = $"0x{(uint)Field(a, "Visual"):X8}",
            Name = (string)Field(a, "Name"), Origin = (string)Field(a, "NpcOrigin"), Role = (string)Field(a, "NpcRole"),
            Rebuilt = (bool)Field(a, "RebuiltNpc"), DressedBody = Field(a, "NpcVisual") is byte[], Position = Field(a, "At") })
        .OrderBy(a => a.Name).ThenBy(a => a.Id).ToArray();
    var output = args.Length > 2 ? args[2] : "npc-roster.json";
    File.WriteAllText(output, JsonSerializer.Serialize(new { Coverage = population.GetType().GetProperty("NpcCoverage")!.GetValue(population), Npcs = roster }, new JsonSerializerOptions { WriteIndented = true }));
    Console.WriteLine($"NPC roster: {roster.Length} placements, {roster.Select(a => a.SourceEntity).Distinct().Count()} source definitions -> {output}");
    return;
}
foreach (var type in actors.Values.Cast<object>().GroupBy(TypeOf).OrderBy(g => g.Key))
    Console.WriteLine($"ACTOR TYPE {type.Key:X}: {type.Count()}");
foreach (var a in actors.Values.Cast<object>().Where(a => TypeOf(a) == 0x50081).Take(3))
    Console.WriteLine($"LIFESTONE {Field(a,"Id"):X16} {Field(a,"Name")} {Field(a,"At")}");

void Visual(uint id, HashSet<uint>? seen = null)
{
    seen ??= [];
    if (id == 0 || !seen.Add(id) || !portal.contains(new DataId(id))) return;
    using var r = new AC2Reader(new MemoryStream(portal.readFileBytes(new DataId(id))));
    var visual = new VisualDesc(r);
    Console.WriteLine($"VISUAL {id:X8}: parent={visual.parentDid.id:X8} behavior={visual.behaviorTableDid.id:X8}");
    if (visual.behaviorTableDid.id != 0)
    {
        using var b = new AC2Reader(new MemoryStream(portal.readFileBytes(visual.behaviorTableDid)));
        var table = new BehaviorTable(b);
        var combos = table.comboLookup.Keys.Where(k => k.behaviorId is 0x41000077 or 0x41000089 or 0x410000B0 or 0x410000E2 or 0x4100001F or 0x410000D5)
            .Select(k => $"{k.elementId:X8}/{k.modeId:X8}/{k.behaviorId:X8}").ToArray();
        Console.WriteLine($"COMBOS {table.did.id:X8}: " + string.Join(", ", combos.Take(35)));
    }
    Visual(visual.parentDid.id, seen);
}
Visual(0x1F000023);
foreach (var a in actors.Values.Cast<object>().Where(a => (TypeOf(a) & 0xFFFF) == 0x4F).DistinctBy(a => Field(a,"Visual")).Take(4))
    Visual((uint)Field(a, "Visual"));
foreach (uint id in new uint[]{0x23000026,0x23000027})
{
    using var r = new AC2Reader(new MemoryStream(portal.readFileBytes(new DataId(id))));
    var map = new EnumMapper(r);
    Console.WriteLine($"ENUM {id:X8}: " + JsonSerializer.Serialize(map.idToString.Where(p => p.Value.Contains("Auto") || p.Value.Contains("Recall") || p.Value.Contains("combat"))));
}
