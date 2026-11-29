using AC2RE.Definitions;
using System.Reflection;

internal static class ConnectionAudit
{
    internal static void Run(DatReader portal, string game)
    {
        using var language = new DatReader(Path.Combine(game, "local_English.dat"));
        foreach (var id in language.dids.Where(d => d.id >> 24 == 0x25))
        {
            try
            {
                var raw = language.readFileBytes(id);
                using var r = new AC2Reader(new MemoryStream(raw));
                var table = new StringTable(r);
                foreach (var entry in table.strings)
                    foreach (var value in entry.Value.strings)
                        if (value.Contains("Connecting", StringComparison.OrdinalIgnoreCase) || value.Contains("Fallen Kings") || value.Contains("Authenticating"))
                            Console.WriteLine($"TEXT {id.id:X8}:{entry.Key.id:X8}: {value.Replace('\n', ' ')}");
            }
            catch (Exception) { }
        }
        using var script = portal.getFileReader(new DataId(0x56000005));
        var lib = new WLib(script, SectionType.VTable);
        var names = lib.byteStream.vTable.packageNameToType.ToDictionary(p => (uint)p.Value, p => p.Key);
        foreach (var id in portal.dids.Where(d => d.id >> 24 == 0x47))
        {
            try
            {
                using var er = portal.getFileReader(id); var entity = new EntityDesc(er);
                if (names.GetValueOrDefault((uint)entity.packageType, "").Contains("Corpse", StringComparison.OrdinalIgnoreCase))
                {
                    using var qr = portal.getFileReader(new DataId(0x81000000 | (id.id & 0xFFFFFF)));
                    var q = new CBaseQualities(qr);
                    Console.WriteLine($"CORPSE {id.id:X8} {names[(uint)entity.packageType]} type={q.ints?.GetValueOrDefault((IntStat)0x14):X}");
                }
            }
            catch (Exception) { }
        }
        var assembly = Assembly.Load("MODAC2.Server");
        var world = assembly.GetType("MODAC2.Server.WorldPopulation")!.GetMethod("Load")!.Invoke(null, [game])!;
        var actors = (System.Collections.IDictionary)world.GetType().GetProperty("Actors")!.GetValue(world)!;
        var items = (System.Collections.IDictionary)world.GetType().GetProperty("ItemTemplates")!.GetValue(world)!;
        foreach (var item in items.Values.Cast<object>().Where(i => new[] { "Rusty Sword", "Drum", "Lute", "Flute", "Rebec" }
                     .Any(n => i.GetType().GetProperty("Name")!.GetValue(i)!.ToString()!.Contains(n))))
            Console.WriteLine("ITEM " + System.Text.Json.JsonSerializer.Serialize(item));
        var animations = world.GetType().GetProperty("Animations")!.GetValue(world)!;
        var supports = animations.GetType().GetMethod("Supports")!;
        foreach (uint visual in new uint[] { 0x1F000023, 0x1F000024, 0x1F000025, 0x1F000026, 0x1F000027, 0x1F000028 })
            foreach (uint mode in new uint[] { 0x4100000E, 0x40000001, 0x41000016, 0x41000017, 0x41000018, 0x41000019 })
                foreach (uint behavior in new uint[] { 0x41000089, 0x4100008A, 0x410000A6, 0x410000A7 })
                    if (supports.Invoke(animations, [visual, mode, behavior]) is true)
                        Console.WriteLine($"ANIMATION {visual:X8}/{mode:X8}/{behavior:X8}");
        object Field(object obj, string name) => obj.GetType().GetField(name)!.GetValue(obj)!;
        foreach (var actor in actors.Values.Cast<object>())
        {
            var at = Field(actor, "At"); var cell = (uint)at.GetType().GetProperty("Cell")!.GetValue(at)!;
            if (cell >> 16 is not (0x75B9 or 0x76B8 or 0x75B8)) continue;
            var entity = (uint)Field(actor, "Entity");
            using var r = portal.getFileReader(new DataId(entity));
            var desc = new EntityDesc(r);
            Console.WriteLine($"ACTOR {Field(actor, "Name")} entity={entity:X8} type={Field(actor, "Type"):X} class={names.GetValueOrDefault((uint)desc.packageType, "unknown")} ({(uint)desc.packageType:X}) cell={cell:X8}");
        }
    }
}
