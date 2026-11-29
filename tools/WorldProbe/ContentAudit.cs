using System.Text.Json;
using AC2RE.Definitions;

internal static class ContentAudit
{
    internal static void Run(DatReader portal, string game)
    {
        using var language = new DatReader(Path.Combine(game, "local_English.dat"));
        var strings = new Dictionary<uint, StringTable?>();
        string Name(StringInfo? info)
        {
            if (info is null) return "";
            if (info.literalValue is not null) return info.literalValue;
            if (!strings.TryGetValue(info.tableDid.id, out var table))
            {
                table = null;
                if (language.contains(info.tableDid))
                    try { table = new StringTable(new AC2Reader(new MemoryStream(language.readFileBytes(info.tableDid)))); } catch { }
                strings[info.tableDid.id] = table;
            }
            return table?.strings.GetValueOrDefault(info.stringId)?.strings.FirstOrDefault() ?? "";
        }
        void Entity(uint id)
        {
            if (!portal.contains(new DataId(id))) { Console.WriteLine($"ENTITY {id:X8} absent"); return; }
            var bytes = portal.readFileBytes(new DataId(id));
            try
            {
                var e = new EntityDesc(new AC2Reader(new MemoryStream(bytes)));
                Console.WriteLine($"ENTITY {id:X8} flags={e.packFlags} type={e.type} data={e.dataId.id:X8} package={e.packageType} " +
                    $"properties=" + JsonSerializer.Serialize(e.properties, new JsonSerializerOptions { IncludeFields = true }));
                if (e.dataId.id >> 24 == 0x70 && portal.contains(e.dataId))
                {
                    var state = portal.readFileBytes(e.dataId);
                    Console.WriteLine($"STATE {e.dataId.id:X8} bytes={state.Length} hex={Convert.ToHexString(state.AsSpan(0, Math.Min(state.Length, 400)))}");
                }
            }
            catch (Exception ex) { Console.WriteLine($"ENTITY {id:X8} {ex.GetType().Name}: {Convert.ToHexString(bytes.AsSpan(0, Math.Min(bytes.Length, 120)))}"); }
        }
        var count = 0;
        foreach (var id in portal.dids.Where(d => d.id >> 24 == 0x81))
        {
            try
            {
                var q = new CBaseQualities(new AC2Reader(new MemoryStream(portal.readFileBytes(id))));
                var type = q.ints?.GetValueOrDefault((IntStat)0x14) ?? 0;
                if ((type & 0xFFFF) != 0x4F || (type & 0xFFFF0000) == 0x10000) continue;
                var entity = 0x47000000u | (id.id & 0xFFFFFF);
                Console.WriteLine($"NPC {entity:X8} type={type:X8} name={Name(q.weenieDesc?.name)} entityExists={portal.contains(new DataId(entity))}");
                if (count < 5) Entity(entity);
                count++;
            }
            catch { }
        }
        Console.WriteLine($"NPC definitions: {count}");
        foreach (var entity in new uint[] { 0x47001009, 0x470000CD, 0x470000CE }) Entity(entity);
        foreach (var id in new uint[] { 0x23000074 })
            if (portal.contains(new DataId(id)))
                Console.WriteLine("SLOTS " + JsonSerializer.Serialize(new EnumMapper(new AC2Reader(new MemoryStream(portal.readFileBytes(new DataId(id))))).idToString));
    }
}
