using System.Collections;
using System.Reflection;
using System.Text.Json;
using AC2RE.Definitions;

internal static class CraftingAudit
{
    internal static void Run(DatReader portal, string game, string output)
    {
        using var language = new DatReader(Path.Combine(game, "local_English.dat"));
        var strings = new Dictionary<uint, StringTable?>();
        string Text(StringInfo? info)
        {
            if (info is null) return "";
            if (info.literalValue is not null) return info.literalValue;
            if (!strings.TryGetValue(info.tableDid.id, out var table))
            {
                table = null;
                if (language.contains(info.tableDid))
                    try { using var reader = language.getFileReader(info.tableDid); table = new StringTable(reader); } catch { }
                strings[info.tableDid.id] = table;
            }
            return table?.strings.GetValueOrDefault(info.stringId)?.strings.FirstOrDefault() ?? "";
        }
        var read = Assembly.Load("MODAC2.Server").GetType("MODAC2.Server.WState")!.GetMethod("Read")!;
        using var libraryReader = portal.getFileReader(new DataId(0x56000005));
        var library = new WLib(libraryReader, SectionType.VTable, SectionType.Opcode);
        var names = library.byteStream.vTable.packageNameToType.GroupBy(p => (uint)p.Value).ToDictionary(g => g.Key, g => g.First().Key);
        File.WriteAllLines(output + ".names.txt", names.OrderBy(p => p.Key).Select(p => $"{p.Key:X4} {p.Value}"));
        object? Property(object member, string name) => member.GetType().GetProperty(name)!.GetValue(member);
        var records = new List<object>();
        var histogram = new Dictionary<uint, int>();
        foreach (var did in portal.dids.Where(d => d.id >> 24 == 0x70))
        {
            var bytes = portal.readFileBytes(did);
            if (bytes.Length < 16) continue;
            var count = BitConverter.ToUInt32(bytes, 8);
            var offset = 12L + count * 4L;
            if (offset + 12 > bytes.Length) continue;
            var package = did.id & 0xFFFF;
            var graph = read.Invoke(null, [bytes]) as IEnumerable;
            histogram[package] = histogram.GetValueOrDefault(package) + 1;
            var name = names.GetValueOrDefault(package, ((PackageType)package).ToString());
            if (!name.Contains("Recipe") && !name.Contains("Craft") && name != "Ingredient" && !name.StartsWith("Rcp")) continue;
            var members = graph;
            var nodes = members?.Cast<object>().Select(m => new { Id = (uint)Property(m, "Id")!, Flags = (uint)Property(m, "Flags")!,
                Extra = (uint)Property(m, "Extra")!, Fields = (uint[])Property(m, "Fields")!, Native = (uint[]?)Property(m, "Native"),
                Text = Text((StringInfo?)Property(m, "Text")), Hash = Property(m, "Hash"), Class = Property(m, "Package") }).ToArray();
            records.Add(new { Record = did.id, Package = package, Name = name, Bytes = bytes.Length, Nodes = nodes });
        }
        File.WriteAllText(output, JsonSerializer.Serialize(records, new JsonSerializerOptions { WriteIndented = true }));
        var items = new List<object>();
        foreach (var did in portal.dids.Where(d => d.id >> 24 == 0x81))
            try
            {
                using var itemReader = portal.getFileReader(did);
                var q = new CBaseQualities(itemReader);
                if (q.ints is null || !q.ints.Keys.Any(k => (uint)k is >= 800 and <= 807)) continue;
                items.Add(new { Entity = (did.id & 0xFFFFFF) | 0x47000000, Name = Text(q.weenieDesc?.name), Stats = q.ints });
            }
            catch { }
        File.WriteAllText(output + ".items.json", JsonSerializer.Serialize(items, new JsonSerializerOptions { WriteIndented = true }));
        foreach (var did in portal.dids.Where(d => d.id >> 24 == 0x23))
            try
            {
                using var enumReader = portal.getFileReader(did);
                var map = new EnumMapper(enumReader).idToString;
                if (map.Values.Any(v => v.Contains("Swordcraft") || v == "Toolmaking" || v == "TraitIron"))
                    Console.WriteLine($"CRAFT ENUM {did.id:X8} " + JsonSerializer.Serialize(map));
            }
            catch { }
        foreach (var pair in histogram.OrderByDescending(p => p.Value).Take(35)) Console.WriteLine($"PACKAGE {pair.Key:X4} {(PackageType)pair.Key}: {pair.Value}");
        Console.WriteLine($"Craft/recipe records: {records.Count}; decoded graphs: {output}");
    }
}
