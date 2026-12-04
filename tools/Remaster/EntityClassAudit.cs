using AC2RE.Definitions;

namespace MODAC2.Remaster;

/// <summary>
/// "audit-entity-classes" (1 December 2026, the +0x3F72D crash beside the communal forges): the script class each entity record names
/// (an EntityDesc: [flags][id if 1][kind if 2][runtime id x2 if 4][class if 8]) and that class's name in the game's script library
/// (portal.dat 0x56000005), with its base class chain's names where the constructor calls them. A class the game cannot run
/// (a developer's test object) crashes the game's script engine when its object stands in view. Reads only.
/// </summary>
internal static class EntityClassAudit
{
    internal static void Run(string game, IEnumerable<string> entities)
    {
        // "blocks:HEX,HEX": the indoor cells (0x100 and up) of cell_1.dat in each landblock (and its eight neighbours), and the nearest map notes.
        if (entities.FirstOrDefault() is { } first && first.StartsWith("blocks:", StringComparison.OrdinalIgnoreCase))
        {
            using var cells = new DatReader(Path.Combine(game, "cell_1.dat"));
            var perBlock = cells.dids.Where(d => (d.id & 0xFFFF) >= 0x100 && (d.id & 0xFFFF) < 0xFFFE).GroupBy(d => d.id >> 16).ToDictionary(g => g.Key, g => g.Count());
            foreach (var hex in first[7..].Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var block = Convert.ToUInt32(hex, 16);
                Console.WriteLine($"landblock 0x{block:X4}: {perBlock.GetValueOrDefault(block)} indoor cell(s); neighbours: " +
                    string.Join(", ", new[] { -1, 0, 1 }.SelectMany(dx => new[] { -1, 0, 1 }.Select(dy => (dx, dy))).Where(p => p != (0, 0))
                        .Select(p => $"0x{((block >> 8) + p.dx) & 0xFF:X2}{((block & 0xFF) + p.dy) & 0xFF:X2}={perBlock.GetValueOrDefault((uint)((((block >> 8) + p.dx) & 0xFF) << 8 | (((block & 0xFF) + p.dy) & 0xFF)))}")));
            }
            return;
        }
        using var portal = new DatReader(Path.Combine(game, "portal.dat"));
        using var reader = portal.getFileReader(new DataId(0x56000005));
        var lib = new WLib(reader, SectionType.Opcode, SectionType.VTable);
        var vt = lib.byteStream.vTable;
        var code = lib.byteStream.opcodeStream.opcodeBytes;
        var names = new Dictionary<uint, string>();
        foreach (var (name, type) in vt.packageNameToType) names.TryAdd((uint)type, name);
        foreach (var text in entities)
        {
            // "const:HEX": the script classes (and functions) whose code holds a word with that value (a record id, a flag): where a data record is used.
            if (text.StartsWith("const:", StringComparison.OrdinalIgnoreCase))
            {
                var wanted = Convert.ToUInt32(text[6..].Replace("0x", ""), 16);
                var starts = vt.vTable.SelectMany((table, package) => table.Select((offset, function) => (Offset: offset, Package: package, Function: function)))
                    .Where(f => f.Offset > 0 && f.Offset < code.Length).OrderBy(f => f.Offset).ToArray();
                var found = new List<string>();
                for (var wordAt = 0; wordAt + 4 <= code.Length; wordAt += 4)
                    if (BitConverter.ToUInt32(code, wordAt) == wanted)
                    {
                        var index = Array.FindLastIndex(starts, f => f.Offset <= wordAt);
                        var owner = index >= 0 ? starts[index] : default;
                        found.Add($"offset {wordAt}: class 0x{owner.Package:X} {(names.TryGetValue((uint)owner.Package, out var cn) ? cn : "?")} function {owner.Function}");
                    }
                Console.WriteLine($"0x{wanted:X8} appears {found.Count} time(s) in the script code:");
                foreach (var line in found.Take(30)) Console.WriteLine("   " + line);
                continue;
            }
            // "name:WORD": the script classes whose names hold the word, and the entity records (0x47...) that name each.
            if (text.StartsWith("name:", StringComparison.OrdinalIgnoreCase))
            {
                var word = text[5..];
                var wanted = names.Where(p => p.Value.Contains(word, StringComparison.OrdinalIgnoreCase)).ToDictionary(p => p.Key, p => p.Value);
                Console.WriteLine($"{wanted.Count} script classes hold '{word}': {string.Join(", ", wanted.Values.Take(60))}");
                foreach (var id in portal.dids.Where(d => d.id >> 24 == 0x47))
                {
                    var record = portal.readFileBytes(id);
                    uint W(int i) => i * 4 + 4 <= record.Length ? BitConverter.ToUInt32(record, i * 4) : 0;
                    var f = W(0); var k = 1;
                    if ((f & 1) != 0) k++;
                    if ((f & 2) != 0) k++;
                    if ((f & 4) != 0) k += 2;
                    if ((f & 8) != 0 && wanted.TryGetValue(W(k), out var className)) Console.WriteLine($"   entity {id.id:X8} -> {className}");
                }
                continue;
            }
            var entity = Convert.ToUInt32(text.Replace("0x", ""), 16);
            if (!portal.contains(new DataId(entity))) { Console.WriteLine($"{entity:X8}: not in portal.dat"); continue; }
            var bytes = portal.readFileBytes(new DataId(entity));
            uint Word(int i) => i * 4 + 4 <= bytes.Length ? BitConverter.ToUInt32(bytes, i * 4) : 0;
            var flags = Word(0); var at = 1;
            if ((flags & 1) != 0) at++;
            if ((flags & 2) != 0) at++;
            if ((flags & 4) != 0) at += 2;
            var package = (flags & 8) != 0 ? Word(at) : 0;
            var functions = package < vt.funcMapper.Count ? vt.funcMapper[(int)package].Count : 0;
            // The constructor's calls to base classes' initialisers (0x8000_0000 | package << 16 | function), as NpcClasses reads them.
            var bases = new List<string>();
            if (package < vt.funcMapper.Count && functions > 0)
            {
                var location = vt.funcMapper[(int)package][0];
                if (location.packageNum < vt.vTable.Count && location.funcNum < vt.vTable[location.packageNum].Count)
                {
                    var start = vt.vTable[location.packageNum][location.funcNum];
                    var starts = vt.vTable.SelectMany(t => t).Where(o => o > 0 && o < code.Length).Distinct().OrderBy(o => o).ToArray();
                    var index = Array.BinarySearch(starts, start);
                    var end = index >= 0 && index + 1 < starts.Length ? starts[index + 1] : (uint)code.Length;
                    for (var word = (int)start; start > 0 && start < code.Length && word + 4 <= end; word += 4)
                    {
                        var value = BitConverter.ToUInt32(code, word);
                        if ((value & 0x80000000) == 0) continue;
                        var called = (value >> 16) & 0x7FFF;
                        if (names.TryGetValue(called, out var baseName) && !bases.Contains(baseName) && bases.Count < 8) bases.Add(baseName);
                    }
                }
            }
            Console.WriteLine($"{entity:X8}: class 0x{package:X} {(names.TryGetValue(package, out var n) ? n : "(not in the script library)")}, {functions} functions; constructor calls: {string.Join(", ", bases)}");
        }
    }
}
