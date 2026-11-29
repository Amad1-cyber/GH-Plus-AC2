using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace MODAC2;

/// <summary>
/// The land beneath World Craft's placements (0.4.44, your "make the land of climate editing like ACME world editor AC1"):
/// the heights and terrain types the server reads from the world's cell_1.dat into editor-runtime\terrain.bin (the server's
/// CraftTerrain), drawn as shaded relief. It is tinted by height, with each terrain type's own hue faintly over it. Uniform
/// blocks at the world's lowest height are drawn as water, and cave mouths are dark red. Close up, each landblock is a smoothly
/// scaled 17 x 17 tile; further out, a 256 x 256 overview (one pixel per landblock) is used.
/// </summary>
internal sealed class CraftLand : IDisposable
{
    private const int Side = 17, Vertices = Side * Side;
    private const byte CaveMouth = 0x1E;
    private readonly float[] _table;
    private readonly Dictionary<ushort, (byte[] Heights, byte[] Types)> _relief = new();
    private readonly Dictionary<ushort, (byte Height, byte Type)> _uniform = new();
    private readonly Dictionary<ushort, Bitmap> _tiles = new();
    private Bitmap? _overview;
    private readonly float _low, _high, _sea;

    public int Blocks => _relief.Count + _uniform.Count;
    public int ReliefBlocks => _relief.Count;

    private CraftLand(float[] table, BinaryReader r, uint count)
    {
        _table = table;
        for (var n = 0; n < count; n++)
        {
            var key = r.ReadUInt16();
            if (r.ReadByte() == 0) _uniform[key] = (r.ReadByte(), r.ReadByte());
            else _relief[key] = (r.ReadBytes(Vertices), r.ReadBytes(Vertices));
        }
        // The tint spans the heights that land actually uses; the sea is the commonest uniform height at the bottom of it.
        var used = _relief.Values.SelectMany(b => b.Heights).Concat(_uniform.Values.Select(u => u.Height)).Distinct().Select(i => _table[i]).ToArray();
        _low = used.Length > 0 ? used.Min() : 0; _high = used.Length > 0 ? used.Max() : 1;
        if (_high - _low < 1) _high = _low + 1;
        _sea = _uniform.Count > 0 ? _uniform.Values.GroupBy(u => u.Height).OrderByDescending(g => g.Count()).First().Key is var common &&
            _table[common] <= _low + (_high - _low) * 0.05f ? _table[common] : float.NegativeInfinity : float.NegativeInfinity;
    }

    /// <summary>Reads terrain.bin; null when it is missing or not the server's format (the map then shows placements only).</summary>
    public static CraftLand? Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var r = new BinaryReader(File.OpenRead(path));
            if (!r.ReadBytes(4).AsSpan().SequenceEqual("WCT2"u8)) return null;
            var table = new float[256];
            for (var i = 0; i < 256; i++) table[i] = r.ReadSingle();
            var count = r.ReadUInt32();
            return count > 65536 ? null : new CraftLand(table, r, count);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or EndOfStreamException) { return null; }
    }

    /// <summary>The colour of one vertex: height tint, the terrain type's hue, water and cave mouths, and light from the north-west.</summary>
    private Color Shade(float height, byte type, float slopeX, float slopeY)
    {
        if (type == CaveMouth) return Color.FromArgb(120, 30, 30);
        if (height <= _sea) return Color.FromArgb(24, 52, 84);
        var t = Math.Clamp((height - _low) / (_high - _low), 0, 1);
        // Low green, olive, brown, grey rock, white peaks.
        (float At, Color C)[] stops = [(0f, Color.FromArgb(46, 84, 44)), (0.3f, Color.FromArgb(104, 118, 58)), (0.55f, Color.FromArgb(122, 98, 66)),
            (0.8f, Color.FromArgb(150, 146, 140)), (1f, Color.FromArgb(232, 232, 236))];
        var i = 1; while (i < stops.Length - 1 && t > stops[i].At) i++;
        var f = (t - stops[i - 1].At) / (stops[i].At - stops[i - 1].At);
        float R = stops[i - 1].C.R + (stops[i].C.R - stops[i - 1].C.R) * f, G = stops[i - 1].C.G + (stops[i].C.G - stops[i - 1].C.G) * f,
              B = stops[i - 1].C.B + (stops[i].C.B - stops[i - 1].C.B) * f;
        // Each terrain type its own faint hue, so sand, grass and rock patches show.
        var hue = (uint)type * 2654435761u;
        R = R * 0.85f + ((hue >> 8) & 255) * 0.15f; G = G * 0.85f + ((hue >> 16) & 255) * 0.15f; B = B * 0.85f + ((hue >> 24) & 255) * 0.15f;
        var light = Math.Clamp(1f + (-slopeX + slopeY) * 0.035f, 0.55f, 1.35f);
        return Color.FromArgb(Math.Clamp((int)(R * light), 0, 255), Math.Clamp((int)(G * light), 0, 255), Math.Clamp((int)(B * light), 0, 255));
    }

    private Bitmap Tile(ushort key)
    {
        if (_tiles.TryGetValue(key, out var known)) return known;
        var tile = new Bitmap(Side, Side, PixelFormat.Format32bppRgb);
        if (_relief.TryGetValue(key, out var block))
        {
            // Heights past the edge come from the neighbouring landblock (they share their edge vertices), so the light is
            // continuous across block borders instead of flat along them.
            float H(int c, int row) => HeightAt(key >> 8, key & 255, c, row) ?? _table[block.Heights[Math.Clamp(c, 0, Side - 1) * Side + Math.Clamp(row, 0, Side - 1)]];
            for (var c = 0; c < Side; c++)
                for (var row = 0; row < Side; row++)
                    tile.SetPixel(c, Side - 1 - row, Shade(H(c, row), block.Types[c * Side + row], H(c + 1, row) - H(c - 1, row), H(c, row + 1) - H(c, row - 1)));
        }
        else if (_uniform.TryGetValue(key, out var flat))
        {
            using var g = Graphics.FromImage(tile);
            g.Clear(Shade(_table[flat.Height], flat.Type, 0, 0));
        }
        if (_tiles.Count > 4096) { foreach (var old in _tiles.Values) old.Dispose(); _tiles.Clear(); }
        return _tiles[key] = tile;
    }

    /// <summary>The height of vertex (column, row) of block (bx, by), looking into a neighbouring block past an edge; null if none.</summary>
    private float? HeightAt(int bx, int by, int column, int row)
    {
        while (column < 0 && bx > 0) { column += Side - 1; bx--; }
        while (column > Side - 1 && bx < 255) { column -= Side - 1; bx++; }
        while (row < 0 && by > 0) { row += Side - 1; by--; }
        while (row > Side - 1 && by < 255) { row -= Side - 1; by++; }
        if (column is < 0 or > Side - 1 || row is < 0 or > Side - 1) return null;
        var key = (ushort)(bx << 8 | by);
        if (_relief.TryGetValue(key, out var block)) return _table[block.Heights[column * Side + row]];
        return _uniform.TryGetValue(key, out var flat) ? _table[flat.Height] : null;
    }

    private Bitmap Overview()
    {
        if (_overview is not null) return _overview;
        var image = new Bitmap(256, 256, PixelFormat.Format32bppRgb);
        using (var g = Graphics.FromImage(image)) g.Clear(Palette.Ink);
        foreach (var (key, block) in _relief)
        {
            var middle = Side / 2 * Side + Side / 2;
            image.SetPixel(key >> 8, 255 - (key & 255), Shade(_table[block.Heights[middle]], block.Types[middle],
                _table[block.Heights[middle + Side]] - _table[block.Heights[middle - Side]], _table[block.Heights[middle + 1]] - _table[block.Heights[middle - 1]]));
        }
        foreach (var (key, flat) in _uniform) image.SetPixel(key >> 8, 255 - (key & 255), Shade(_table[flat.Height], flat.Type, 0, 0));
        return _overview = image;
    }

    /// <summary>Draws the land in view. World x, y in metres (landblock * 160 + local); <paramref name="zoom"/> pixels per metre.</summary>
    public void Draw(Graphics g, float centreX, float centreY, float zoom, Size area)
    {
        g.InterpolationMode = InterpolationMode.Bilinear;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        float ScreenX(float x) => area.Width / 2f + (x - centreX) * zoom;
        float ScreenY(float y) => area.Height / 2f - (y - centreY) * zoom;
        if (160 * zoom < 6)
        {
            // Far out: the overview, one pixel per landblock, its top edge the world's northern edge.
            g.DrawImage(Overview(), RectangleF.FromLTRB(ScreenX(0), ScreenY(256 * 160), ScreenX(256 * 160), ScreenY(0)));
            return;
        }
        int minX = Math.Max(0, (int)MathF.Floor((centreX - area.Width / 2f / zoom) / 160)), maxX = Math.Min(255, (int)MathF.Floor((centreX + area.Width / 2f / zoom) / 160));
        int minY = Math.Max(0, (int)MathF.Floor((centreY - area.Height / 2f / zoom) / 160)), maxY = Math.Min(255, (int)MathF.Floor((centreY + area.Height / 2f / zoom) / 160));
        for (var bx = minX; bx <= maxX; bx++)
            for (var by = minY; by <= maxY; by++)
            {
                var key = (ushort)(bx << 8 | by);
                if (!_relief.ContainsKey(key) && !_uniform.ContainsKey(key)) continue;
                // Pixel centres sit on the vertices, 10 m apart: the 17 pixels cover from 5 m before to 5 m past the block.
                g.DrawImage(Tile(key), RectangleF.FromLTRB(ScreenX(bx * 160 - 5), ScreenY(by * 160 + 165), ScreenX(bx * 160 + 165), ScreenY(by * 160 - 5)));
            }
    }

    public void Dispose()
    {
        foreach (var tile in _tiles.Values) tile.Dispose();
        _tiles.Clear();
        _overview?.Dispose();
    }
}
