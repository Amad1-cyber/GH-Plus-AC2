using System.Buffers.Binary;
using AC2RE.Definitions;
using MODAC2.Remaster;
using MODAC2.WorldCraft;

namespace MODAC2.WorldCraftApp;

internal static class TerrainArchive
{
    public static int Export(string game, string output, IReadOnlyDictionary<int, CraftLandVertex> edits)
    {
        if (edits.Count == 0) throw new InvalidDataException("Make a terrain edit before exporting.");
        if (File.Exists(output)) throw new IOException("Choose a new file. Terrain export requires an unused path.");
        var cellPath = Path.Combine(game, "cell_1.dat");
        using var source = new DatReader(cellPath);
        using var portal = new DatReader(Path.Combine(game, "portal.dat"));
        var lattice = portal.readFileBytes(new DataId(0x36000000));
        var subdiv = lattice.Length == 1076 ? (int)BinaryPrimitives.ReadUInt32LittleEndian(lattice.AsSpan(12)) : 0;
        var bits = lattice.Length == 1076 ? BinaryPrimitives.ReadUInt32LittleEndian(lattice.AsSpan(28)) : 0;
        if (subdiv is not (2 or 4) || bits is 0 or > 8) throw new InvalidDataException("This archive uses an unsupported terrain material layout.");
        var cells = 8 * subdiv;
        var side = cells + 1;
        var verts = side * side;
        var expectedLength = (16 + verts + 4 + verts * 4 + 3) & ~3;
        var infoOffset = 16 + verts + 4;
        var mask = (1u << (int)bits) - 1;
        var blocks = new Dictionary<DataId, byte[]>();
        foreach (var (key, edit) in edits)
        {
            var (x, y) = CraftLandVertex.Coordinates(key, subdiv);
            var written = false;
            for (var bx = Math.Max(0, (x - 1) / cells); bx <= Math.Min(255, x / cells); bx++)
                for (var by = Math.Max(0, (y - 1) / cells); by <= Math.Min(255, y / cells); by++)
                {
                    var id = new DataId((uint)(bx << 24 | by << 16 | 0xFFFF));
                    if (!source.contains(id)) continue;
                    if (!blocks.TryGetValue(id, out var record))
                    {
                        record = source.readFileBytes(id);
                        if (record.Length != expectedLength || BinaryPrimitives.ReadUInt32LittleEndian(record) != id.id ||
                            BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(12)) != verts ||
                            BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(16 + verts)) != verts)
                            throw new InvalidDataException($"Landblock {id.id >> 16:X4} uses an unsupported terrain record.");
                        blocks.Add(id, record);
                    }
                    var index = (x - cells * bx) * side + y - cells * by;
                    if (edit.Height is { } height) record[16 + index] = height;
                    if (edit.Material is { } type)
                    {
                        if (type > mask) throw new InvalidDataException($"Material {type} is outside the archive's terrain table.");
                        var field = record.AsSpan(infoOffset + index * 4, 4);
                        BinaryPrimitives.WriteUInt32LittleEndian(field, (BinaryPrimitives.ReadUInt32LittleEndian(field) & ~mask) | type);
                    }
                    written = true;
                }
            if (!written) throw new InvalidDataException($"The game's archive has no land at vertex {x}, {y}.");
        }

        var temporary = output + $".{Guid.NewGuid():N}.tmp";
        try
        {
            File.Copy(cellPath, temporary);
            using (var writer = new NativeDatWriter(temporary, source, append: true))
            {
                foreach (var id in source.dids)
                    if (blocks.TryGetValue(id, out var record)) writer.Add(id.id, record, source.getEntry(id).date);
                    else writer.AddExisting(source.getEntry(id));
                writer.Complete();
            }
            using (var readBack = new DatReader(temporary))
                if (readBack.dids.Count() != source.dids.Count() || source.dids.Any(id => !readBack.contains(id)) ||
                    blocks.Any(p => !readBack.readFileBytes(p.Key).AsSpan().SequenceEqual(p.Value)))
                    throw new InvalidDataException("The exported archive failed its terrain read-back check.");
            File.Move(temporary, output);
            return blocks.Count;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
