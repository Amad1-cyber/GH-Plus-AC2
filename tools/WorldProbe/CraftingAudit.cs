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
        var recipeCount = 0; var decodedRecipes = 0;
        foreach (var did in portal.dids.Where(d => d.id >> 24 == 0x70))
        {
            var package = did.id & 0xFFFF;
            var name = names.GetValueOrDefault(package, ((PackageType)package).ToString());
            if (!name.Contains("Recipe") && !name.Contains("Craft") && name != "Ingredient" && !name.StartsWith("Rcp")) continue;
            var bytes = portal.readFileBytes(did);
            var graph = read.Invoke(null, [bytes]) as IEnumerable;
            if (name.StartsWith("Rcp_")) { recipeCount++; if (graph is not null) decodedRecipes++; }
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
        Console.WriteLine($"Recipe graphs decoded: {decodedRecipes}/{recipeCount}; item definitions with crafting traits: {items.Count}.");
        Console.WriteLine($"Craft/recipe records: {records.Count}; decoded graphs: {output}");
    }
}
