// SPDX-License-Identifier: AGPL-3.0-only
// Lattice/triangle sampling adapted from Pyrealium's map_travel.rs; both record headers checked on the installed 2002 DATs.
using AC2RE.Definitions;

namespace MODAC2.Server;

/// <summary>Ground new NPC gathering positions on installed terrain, refusing cave mouths and slopes above 55 degrees.</summary>
internal sealed class TerrainGround
{
    private readonly DatReader _cells;
    private readonly float[] _heights;
    private readonly uint _mask;
    private readonly Dictionary<uint, byte[]> _blocks = new();
    private bool _frozen;

    internal TerrainGround(DatReader portal, DatReader cells)
    {
        _cells = cells;
        var bytes = portal.readFileBytes(new DataId(0x36000000));
        if (bytes.Length != 1076 || Word(bytes, 0) != 0x36000000 || BitConverter.ToSingle(bytes, 4) != 20 || Word(bytes, 8) != 8 || Word(bytes, 12) != 2)
            throw new InvalidDataException("Unsupported installed landscape lattice for NPC gathering places.");
        _heights = Enumerable.Range(0, 256).Select(i => BitConverter.ToSingle(bytes, 52 + i * 4)).ToArray();
        if (_heights.Any(h => !float.IsFinite(h) || MathF.Abs(h) > 100000)) throw new InvalidDataException("Invalid terrain heights.");
        var bits = Word(bytes, 28);
        if (bits is 0 or > 32) throw new InvalidDataException("Invalid terrain mask.");
        _mask = uint.MaxValue >> (32 - (int)bits);
    }

    internal float? At(uint cell, float x, float y)
    {
        if (!OutdoorGrid.IsOutdoor(cell)) return null;
        var block = (cell & 0xFFFF0000) | 0xFFFF;
        if (!_blocks.TryGetValue(block, out var bytes))
        {
            if (_frozen) return null;
            if (!_cells.contains(new DataId(block))) return null;
            _blocks[block] = bytes = _cells.readFileBytes(new DataId(block));
        }
        return Sample(bytes, block, _heights, _mask, x, y);
    }

    internal void Freeze() => _frozen = true;

    /// <summary>The world's lowest height: land there is water (World Craft draws it so).</summary>
    internal float SeaLevel => _heights.Min();

    /// <summary>Whether a landblock's landscape is known (read at start-up, or since by <see cref="Add"/>).</summary>
    internal bool Has(uint landblock) => _blocks.ContainsKey((landblock << 16) | 0xFFFF);

    /// <summary>A landblock's landscape record read after start-up (the map teleport, 0.4.55); used even after Freeze.</summary>
    internal void Add(uint landblock, byte[] bytes) => _blocks[(landblock << 16) | 0xFFFF] = bytes;

    private static uint Word(byte[] bytes, int at) => BitConverter.ToUInt32(bytes, at);

    internal static float? Sample(byte[] bytes, uint block, float[] heights, uint mask, float px, float py)
    {
        if (bytes.Length != 1468 || Word(bytes, 0) != block || Word(bytes, 12) != 289 || Word(bytes, 305) != 289 || heights.Length != 256 ||
            !float.IsFinite(px) || !float.IsFinite(py) || px is < 0 or >= 160 || py is < 0 or >= 160) return null;
        var x = (int)(px / 10); var y = (int)(py / 10);
        var first = x * 17 + y;
        int[] indices = [first, first + 17, first + 1, first + 18];
        if (indices.Any(i => (Word(bytes, 309 + i * 4) & mask) == 0x1E)) return null;
        var a = heights[bytes[16 + indices[0]]]; var b = heights[bytes[16 + indices[1]]];
        var c = heights[bytes[16 + indices[2]]]; var d = heights[bytes[16 + indices[3]]];
        var gx = (block >> 24) * 16 + (uint)x; var gy = ((block >> 16) & 255) * 16 + (uint)y;
        var seed = unchecked((gy * gx * gx * 0x39557FCF - 0x4A6506DB) * gy - gx * 0x6B3C5F11 + 0xAE226CEB);
        var u = px / 10 - x; var v = py / 10 - y;
        float height, dx, dy;
        if ((seed & 0x80000000) != 0)
        {
            if (u >= v) { height = a + (b - a) * u + (d - b) * v; dx = b - a; dy = d - b; }
            else { height = a + (d - c) * u + (c - a) * v; dx = d - c; dy = c - a; }
        }
        else if (u + v <= 1) { height = a + (b - a) * u + (c - a) * v; dx = b - a; dy = c - a; }
        else { height = d + (c - d) * (1 - u) + (b - d) * (1 - v); dx = d - c; dy = d - b; }
        return float.IsFinite(height) && dx * dx + dy * dy <= 100 * MathF.Pow(MathF.Tan(55 * MathF.PI / 180), 2) ? height : null;
    }
}
