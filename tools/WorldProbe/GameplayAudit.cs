using System.Collections;
using System.Reflection;
using System.Text.Json;
using AC2RE.Definitions;

internal static class GameplayAudit
{
    internal static void Run(DatReader portal, string game, string output)
    {
        using var language = new DatReader(Path.Combine(game, "local_English.dat"));
        var tables = new Dictionary<uint, StringTable?>();
        string Text(StringInfo? info)
        {
            if (info is null) return "";
            if (info.literalValue is not null) return info.literalValue;
            if (!tables.TryGetValue(info.tableDid.id, out var table))
            {
                table = null;
                if (language.contains(info.tableDid))
                    try { using var reader = language.getFileReader(info.tableDid); table = new StringTable(reader); } catch { }
                tables[info.tableDid.id] = table;
            }
            return table?.strings.GetValueOrDefault(info.stringId)?.strings.FirstOrDefault() ?? "";
        }
        var read = Assembly.Load("MODAC2.Server").GetType("MODAC2.Server.WState")!.GetMethod("Read")!;
        using var libraryReader = portal.getFileReader(new DataId(0x56000005));
        var library = new WLib(libraryReader, SectionType.VTable);
        var vt = library.byteStream.vTable;
        var names = vt.packageNameToType.GroupBy(p => (uint)p.Value).ToDictionary(g => g.Key, g => g.First().Key);
        File.WriteAllLines(output + ".packages.txt", names.OrderBy(p => p.Key).Select(p => $"{p.Key:X4} {vt.packageInfo[(int)p.Key].size} {p.Value}"));
        object? Property(object member, string name) => member.GetType().GetProperty(name)!.GetValue(member);
        var records = new List<object>();
        foreach (var did in portal.dids.Where(d => d.id >> 24 == 0x70))
        {
            var package = did.id & 0xFFFF;
            var name = names.GetValueOrDefault(package, ((PackageType)package).ToString());
            if (!name.Contains("Skill") && !name.Contains("Eff_") && !name.EndsWith("Effect") && !name.Contains("Profession") && !name.Contains("Emote") &&
                (package >= vt.packageInfo.Count || vt.packageInfo[(int)package].size is not (20 or 52))) continue;
            var graph = read.Invoke(null, [portal.readFileBytes(did)]) as IEnumerable;
            var nodes = graph?.Cast<object>().Select(m => new { Id = (uint)Property(m, "Id")!,
                Extra = (uint)Property(m, "Extra")!, Fields = (uint[])Property(m, "Fields")!, Native = (uint[]?)Property(m, "Native"),
                Text = Text((StringInfo?)Property(m, "Text")), Hash = Property(m, "Hash"), Class = Property(m, "Package") }).ToArray();
            records.Add(new { Record = did.id, Name = name, Nodes = nodes });
        }
        File.WriteAllText(output, JsonSerializer.Serialize(records));
        Console.WriteLine($"Gameplay graphs: {records.Count}; {output}");
    }
}
