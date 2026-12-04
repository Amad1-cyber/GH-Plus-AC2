using System.Numerics;

namespace MODAC2.Remaster;

/// <summary>
/// Remastery Grade 4: the materials' own bump maps enlarged to match the colour textures Grade 3 doubled. The 2002 data has
/// 918 of them (BumpMap, BumpDetailMap, BumpMap2: 146 uncompressed, 24 DXT1, 742 DXT3) and no specular maps. Until now they
/// stayed at their old size under 2x colour, so the lighting's relief was coarser than the picture on top of it. A bump map is
/// data, not a picture, so it is never sharpened and never weighted by its alpha:
/// <list type="bullet">
/// <item>A normal map (its texels are directions: red and green across, blue up) is enlarged as vectors with the same Lanczos-3
/// filter, held within the four source texels round each new one, and every new texel is made unit length again, so the
/// lighting reads it exactly as it reads the original.</item>
/// <item>A height map (grey: the three channels alike) is enlarged as heights, the same filter, nothing else.</item>
/// <item>Alpha, whatever a material keeps in it, is enlarged on its own, the same way.</item>
/// </list>
/// Sources up to <see cref="LargestSource"/> px are enlarged (a 512 px map would become 1024 px: the memory Grade 2 ran out of).
/// </summary>
internal static class TextureGrade4
{
    internal const int LargestSource = 256;

    /// <summary>
    /// Grade 6: the relief maps of the landscape, outdoor scenery and portals (the mountains' and rocks' own surfaces) are enlarged up
    /// to this size, 512 px to 1024 px. The 294 other relief maps over <see cref="LargestSource"/> px stay as they are: all of them
    /// enlarged would add about 270 MiB to portal.dat, whose 1.8 GB the 2002 game reads with 32-bit offsets (2 GiB is the edge).
    /// </summary>
    internal const int LargestLandscapeSource = 512;

    /// <summary>How a bump map's texels are meant: directions (a normal map) or heights (grey).</summary>
    internal enum BumpKind { Normals, Heights }

    /// <summary>
    /// A normal map's texels lie near the unit sphere with blue (up) mostly high; a height map's channels are alike. Decided
    /// from the whole map (BGRA).
    /// </summary>
    internal static BumpKind Classify(byte[] bgra)
    {
        int count = bgra.Length / 4, grey = 0, unit = 0;
        for (var i = 0; i < count; i++)
        {
            int b = bgra[i * 4], g = bgra[i * 4 + 1], r = bgra[i * 4 + 2];
            if (Math.Abs(r - g) <= 6 && Math.Abs(g - b) <= 6) grey++;
            var v = new Vector3(r / 127.5f - 1, g / 127.5f - 1, b / 127.5f - 1);
            if (MathF.Abs(v.Length() - 1) < 0.2f && v.Z > 0) unit++;
        }
        return unit >= count * 0.7 && grey < count * 0.5 ? BumpKind.Normals : BumpKind.Heights;
    }

    private static double Lanczos(double x)
    {
        x = Math.Abs(x);
        if (x < 1e-9) return 1;
        if (x >= 3) return 0;
        var px = Math.PI * x;
        return 3 * Math.Sin(px) * Math.Sin(px / 3) / (px * px);
    }

    /// <summary>Wraps a coordinate: bump maps tile, so the far edge continues from the near one.</summary>
    private static int Wrap(int i, int n) => ((i % n) + n) % n;

    /// <summary>Twice the size (BGRA), each channel enlarged on its own; normals made unit length again.</summary>
    internal static byte[] Enlarge(byte[] bgra, int width, int height, BumpKind kind)
    {
        int w2 = width * 2, h2 = height * 2;
        var source = new float[width * height * 4];
        for (var i = 0; i < source.Length; i++) source[i] = bgra[i];
        (int[] Index, float[] Weight)[] Taps(int n, int n2)
        {
            var taps = new (int[] Index, float[] Weight)[n2];
            for (var o = 0; o < n2; o++)
            {
                var centre = (o + 0.5) / 2 - 0.5;
                var first = (int)Math.Floor(centre) - 2;
                var index = new int[6]; var weight = new float[6]; double sum = 0;
                for (var k = 0; k < 6; k++) { var w = Lanczos(centre - (first + k)); index[k] = Wrap(first + k, n); weight[k] = (float)w; sum += w; }
                for (var k = 0; k < 6; k++) weight[k] = (float)(weight[k] / sum);
                taps[o] = (index, weight);
            }
            return taps;
        }
        var across = Taps(width, w2); var down = Taps(height, h2);
        var rows = new float[height * w2 * 4];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < w2; x++)
            {
                var (index, weight) = across[x];
                for (var c = 0; c < 4; c++)
                {
                    float v = 0;
                    for (var k = 0; k < 6; k++) v += source[(y * width + index[k]) * 4 + c] * weight[k];
                    rows[(y * w2 + x) * 4 + c] = v;
                }
            }
        var result = new byte[w2 * h2 * 4];
        var texel = new float[4];
        for (var y = 0; y < h2; y++)
        {
            var (index, weight) = down[y];
            for (var x = 0; x < w2; x++)
            {
                // Held within the four source texels round this one (no ringing past the original's own values).
                int sx = Wrap((int)Math.Floor((x + 0.5) / 2 - 0.5), width), sy = Wrap((int)Math.Floor((y + 0.5) / 2 - 0.5), height);
                int sx1 = Wrap(sx + 1, width), sy1 = Wrap(sy + 1, height);
                for (var c = 0; c < 4; c++)
                {
                    float s = 0;
                    for (var k = 0; k < 6; k++) s += rows[(index[k] * w2 + x) * 4 + c] * weight[k];
                    float a = source[(sy * width + sx) * 4 + c], b = source[(sy * width + sx1) * 4 + c],
                          d = source[(sy1 * width + sx) * 4 + c], e = source[(sy1 * width + sx1) * 4 + c];
                    texel[c] = Math.Clamp(s, MathF.Min(MathF.Min(a, b), MathF.Min(d, e)), MathF.Max(MathF.Max(a, b), MathF.Max(d, e)));
                }
                var at = (y * w2 + x) * 4;
                if (kind == BumpKind.Normals)
                {
                    // BGRA: blue is the direction's z, green its y, red its x.
                    var n = new Vector3(texel[2] / 127.5f - 1, texel[1] / 127.5f - 1, texel[0] / 127.5f - 1);
                    n = n.LengthSquared() < 1e-8f ? Vector3.UnitZ : Vector3.Normalize(n);
                    result[at] = (byte)Math.Clamp(MathF.Round((n.Z + 1) * 127.5f), 0, 255);
                    result[at + 1] = (byte)Math.Clamp(MathF.Round((n.Y + 1) * 127.5f), 0, 255);
                    result[at + 2] = (byte)Math.Clamp(MathF.Round((n.X + 1) * 127.5f), 0, 255);
                }
                else
                    for (var c = 0; c < 3; c++) result[at + c] = (byte)Math.Clamp(MathF.Round(texel[c]), 0, 255);
                result[at + 3] = (byte)Math.Clamp(MathF.Round(texel[3]), 0, 255);
            }
        }
        return result;
    }
}
