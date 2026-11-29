// SPDX-License-Identifier: AGPL-3.0-only
// The landblock layout is the one TerrainGround reads (both record headers checked on the installed 2002 DATs).
using AC2RE.Definitions;

namespace MODAC2.Server;

/// <summary>
/// World Craft's land map (0.4.44, your "make the land of climate editing like ACME world editor AC1", the 1.0.00 list's
/// "World Craft's actual land/terrain map beneath placements"): every landblock's 17 x 17 heights and terrain types, read
/// from the installed cell_1.dat and written once to <c>editor-runtime\terrain.bin</c> for the editor to draw under the
/// placements. It is written again only when the world's data changes (its size or time).
/// </summary>
/// <remarks>
/// terrain.bin ("WCT2"): the lattice's 256 heights (float32, metres), a uint32 block count, then per block: uint16 key
/// (x &lt;&lt; 8 | y) and a byte: 0 for a uniform block (one height index and one terrain type follow), 1 for a full one
/// (289 height indices, then 289 terrain types). Vertex i = column * 17 + row, 10 m apart, row 0 to the south.
/// </remarks>
internal static class CraftTerrain
{
    public const int Vertices = 289;

    public static string Write(string gameDirectory, string runtimeFolder)
    {
        var cellPath = Path.Combine(gameDirectory, "cell_1.dat");
        var portalPath = Path.Combine(gameDirectory, "portal.dat");
        var target = Path.Combine(runtimeFolder, "terrain.bin");
        var stampPath = Path.Combine(runtimeFolder, "terrain.stamp");
        var cellInfo = new FileInfo(cellPath);
        if (!cellInfo.Exists || !File.Exists(portalPath)) return "World Craft land map: the world's cell_1.dat or portal.dat is missing; the map shows placements only.";
        var stamp = $"WCT2:{cellInfo.Length}:{cellInfo.LastWriteTimeUtc.Ticks}";
        if (File.Exists(target) && File.Exists(stampPath) && File.ReadAllText(stampPath) == stamp)
            return "World Craft land map: up to date.";

        using var portal = new DatReader(portalPath);
        using var cells = new DatReader(cellPath);
        var lattice = portal.readFileBytes(new DataId(0x36000000));
        if (lattice.Length != 1076 || BitConverter.ToUInt32(lattice, 0) != 0x36000000)
            return "World Craft land map: the landscape lattice has an unknown layout; the map shows placements only.";
        var bits = BitConverter.ToUInt32(lattice, 28);
        var mask = bits is 0 or > 32 ? 0xFFu : uint.MaxValue >> (32 - (int)bits);

        var blocks = cells.dids.Select(d => d.id).Where(id => (id & 0xFFFF) == 0xFFFF).Order().ToArray();
        var temporary = target + ".tmp";
        int full = 0, uniform = 0;
        var heights = new byte[Vertices]; var types = new byte[Vertices];
        using (var file = new BinaryWriter(File.Create(temporary)))
        {
            file.Write("WCT2"u8);
            for (var i = 0; i < 256; i++) file.Write(BitConverter.ToSingle(lattice, 52 + i * 4));
            file.Write(0u); // the block count, filled in below
            foreach (var id in blocks)
            {
                byte[] bytes;
                try { bytes = cells.readFileBytes(new DataId(id)); }
                catch (Exception ex) when (ex is IOException or ArgumentException or KeyNotFoundException) { continue; }
                if (bytes.Length != 1468 || BitConverter.ToUInt32(bytes, 0) != id || BitConverter.ToUInt32(bytes, 12) != Vertices ||
                    BitConverter.ToUInt32(bytes, 305) != Vertices) continue;
                Array.Copy(bytes, 16, heights, 0, Vertices);
                for (var i = 0; i < Vertices; i++) types[i] = (byte)Math.Min(255u, BitConverter.ToUInt32(bytes, 309 + i * 4) & mask);
                file.Write((ushort)(id >> 16));
                if (heights.All(h => h == heights[0]) && types.All(t => t == types[0]))
                { file.Write((byte)0); file.Write(heights[0]); file.Write(types[0]); uniform++; }
                else { file.Write((byte)1); file.Write(heights); file.Write(types); full++; }
            }
            file.Seek(4 + 256 * 4, SeekOrigin.Begin);
            file.Write((uint)(full + uniform));
        }
        File.Move(temporary, target, overwrite: true);
        File.WriteAllText(stampPath, stamp);
        return $"World Craft land map: {full + uniform} landblocks ({full} with relief, {uniform} uniform) written for the editor.";
    }
}
