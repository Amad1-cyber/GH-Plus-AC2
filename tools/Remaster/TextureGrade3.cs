using System.Numerics;

namespace MODAC2.Remaster;

/// <summary>
/// Remastery Grade 3: the same native 2x surfaces as Grade 2 (the same memory: Grade 2's crashes were memory in the 32-bit
/// game), made better at every step, for everything the game draws with these surfaces (creatures, people, props,
/// equipment, buildings, landscape and sky).
/// <list type="bullet">
/// <item>Enlargement with a Lanczos-3 filter (sharper than bicubic, no blur of fine detail), colours weighted by their alpha
/// so cut-out edges (leaves, fur, fences) do not gain dark fringes; mirrored at the edges as before.</item>
/// <item>Detail restored by content: the strength follows each spot's own contrast, so smooth gradients (sky, skin, fog-lit
/// stone) stay smooth and textured surfaces (bark, mail, rock) gain definition; every result stays within its neighbours'
/// range, so no halos.</item>
/// <item>Block compression fitted to each 4x4 block's main colour axis and refined by least squares (Grade 2 used the
/// brightest and darkest pixel), with the 2002 formats' own modes: DXT1 with cut-out transparency, DXT3, DXT5.</item>
/// </list>
/// New 3D models, rigs and shaders are a different kind of work (new art) and are not made here.
/// </summary>
internal static class TextureGrade3
{
    private static double Lanczos(double x)
    {
        x = Math.Abs(x);
        if (x < 1e-9) return 1;
        if (x >= 3) return 0;
        var px = Math.PI * x;
        return 3 * Math.Sin(px) * Math.Sin(px / 3) / (px * px);
    }

    private static int Mirror(int i, int n)
    {
        if (n == 1) return 0;
        var period = 2 * n;
        i = ((i % period) + period) % period;
        return i < n ? i : period - 1 - i;
    }

    /// <summary>Twice the size (BGRA, 4 bytes a pixel), Lanczos-3, colours weighted by alpha.</summary>
    internal static byte[] Enlarge(byte[] bgra, int width, int height)
    {
        int w2 = width * 2, h2 = height * 2;
        // Premultiplied, as floats: colour * alpha, alpha.
        var source = new float[width * height * 4];
        for (var i = 0; i < width * height; i++)
        {
            var a = bgra[i * 4 + 3] / 255f;
            source[i * 4] = bgra[i * 4] * a; source[i * 4 + 1] = bgra[i * 4 + 1] * a; source[i * 4 + 2] = bgra[i * 4 + 2] * a;
            source[i * 4 + 3] = bgra[i * 4 + 3];
        }
        // The filter's taps for an output coordinate (each output pixel's centre maps to (o + 0.5) / 2 - 0.5 in the source).
        (int[] Index, float[] Weight)[] Taps(int n, int n2)
        {
            var taps = new (int[] Index, float[] Weight)[n2];
            for (var o = 0; o < n2; o++)
            {
                var centre = (o + 0.5) / 2 - 0.5;
                var first = (int)Math.Floor(centre) - 2;
                var index = new int[6]; var weight = new float[6]; double sum = 0;
                for (var k = 0; k < 6; k++) { var w = Lanczos(centre - (first + k)); index[k] = Mirror(first + k, n); weight[k] = (float)w; sum += w; }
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
        var pixel = new float[4];
        for (var y = 0; y < h2; y++)
        {
            var (index, weight) = down[y];
            for (var x = 0; x < w2; x++)
            {
                // Anti-ringing: within the range of the four source pixels around this one, so hard edges gain no halo.
                int sx = Math.Clamp((int)Math.Floor((x + 0.5) / 2 - 0.5), 0, width - 1), sy = Math.Clamp((int)Math.Floor((y + 0.5) / 2 - 0.5), 0, height - 1);
                int sx1 = Math.Min(sx + 1, width - 1), sy1 = Math.Min(sy + 1, height - 1);
                for (var c = 0; c < 4; c++)
                {
                    float s = 0;
                    for (var k = 0; k < 6; k++) s += rows[(index[k] * w2 + x) * 4 + c] * weight[k];
                    float a = source[(sy * width + sx) * 4 + c], b = source[(sy * width + sx1) * 4 + c],
                          d = source[(sy1 * width + sx) * 4 + c], e = source[(sy1 * width + sx1) * 4 + c];
                    pixel[c] = Math.Clamp(s, MathF.Min(MathF.Min(a, b), MathF.Min(d, e)), MathF.Max(MathF.Max(a, b), MathF.Max(d, e)));
                }
                var alpha = Math.Clamp(pixel[3], 0, 255);
                var at = (y * w2 + x) * 4;
                result[at + 3] = (byte)MathF.Round(alpha);
                for (var c = 0; c < 3; c++)
                    result[at + c] = alpha < 0.5f ? (byte)0 : (byte)Math.Clamp(MathF.Round(pixel[c] / (alpha / 255f)), 0, 255);
            }
        }
        return result;
    }

    /// <summary>
    /// Restores detail by content: unsharp masking whose strength follows the spot's own contrast (none on smooth gradients),
    /// each result clamped to its 3x3 neighbours' range (no halos). Alpha is left as it is.
    /// </summary>
    internal static byte[] Detail(byte[] bgra, int width, int height, float strength = 0.6f)
    {
        var result = (byte[])bgra.Clone();
        float Luma(int x, int y) { var at = (Mirror(y, height) * width + Mirror(x, width)) * 4; return .0722f * bgra[at] + .7152f * bgra[at + 1] + .2126f * bgra[at + 2]; }
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                // The spot's contrast: the standard deviation of luma in its 3x3 neighbourhood.
                float sum = 0, squares = 0;
                for (var dy = -1; dy <= 1; dy++) for (var dx = -1; dx <= 1; dx++) { var l = Luma(x + dx, y + dy); sum += l; squares += l * l; }
                var mean = sum / 9; var deviation = MathF.Sqrt(MathF.Max(0, squares / 9 - mean * mean));
                // Below 2 levels: a gradient, left alone; full strength from 10 levels.
                var amount = strength * Math.Clamp((deviation - 2f) / 8f, 0f, 1f);
                if (amount <= 0) continue;
                var at = (y * width + x) * 4;
                for (var c = 0; c < 3; c++)
                {
                    float blur = 0, low = 255, high = 0;
                    for (var dy = -1; dy <= 1; dy++) for (var dx = -1; dx <= 1; dx++)
                    {
                        var v = bgra[(Mirror(y + dy, height) * width + Mirror(x + dx, width)) * 4 + c];
                        blur += v * (dx == 0 && dy == 0 ? 4 : dx == 0 || dy == 0 ? 2 : 1); low = MathF.Min(low, v); high = MathF.Max(high, v);
                    }
                    blur /= 16;
                    var centre = bgra[at + c];
                    result[at + c] = (byte)Math.Clamp(MathF.Round(centre + (centre - blur) * amount), low, high);
                }
            }
        return result;
    }

    private static ushort Pack(Vector3 c) => (ushort)(((int)MathF.Round(Math.Clamp(c.X, 0, 255) * 31 / 255) << 11) |
        ((int)MathF.Round(Math.Clamp(c.Y, 0, 255) * 63 / 255) << 5) | (int)MathF.Round(Math.Clamp(c.Z, 0, 255) * 31 / 255));

    private static Vector3 Unpack(ushort c) => new(((c >> 11) & 31) * 255f / 31, ((c >> 5) & 63) * 255f / 63, (c & 31) * 255f / 31);

    /// <summary>
    /// One 4x4 block's colour part (8 bytes: two 5:6:5 colours and 16 two-bit indices) fitted to its main colour axis, the
    /// end points refined by least squares. <paramref name="cutOut"/>: DXT1's three-colour mode, index 3 transparent.
    /// </summary>
    internal static void ColourBlock(Vector3[] colours, bool[] transparent, bool cutOut, Span<byte> output)
    {
        var used = Enumerable.Range(0, 16).Where(i => !transparent[i]).ToArray();
        Vector3 c0, c1;
        if (used.Length == 0) { c0 = c1 = Vector3.Zero; }
        else
        {
            var mean = used.Aggregate(Vector3.Zero, (s, i) => s + colours[i]) / used.Length;
            // The covariance's principal axis by power iteration (the colours' main direction of change).
            float xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            foreach (var i in used) { var d = colours[i] - mean; xx += d.X * d.X; xy += d.X * d.Y; xz += d.X * d.Z; yy += d.Y * d.Y; yz += d.Y * d.Z; zz += d.Z * d.Z; }
            var axis = new Vector3(1, 1, 1);
            for (var k = 0; k < 8; k++)
            {
                var next = new Vector3(xx * axis.X + xy * axis.Y + xz * axis.Z, xy * axis.X + yy * axis.Y + yz * axis.Z, xz * axis.X + yz * axis.Y + zz * axis.Z);
                if (next.LengthSquared() < 1e-6f) break;
                axis = Vector3.Normalize(next);
            }
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var i in used) { var t = Vector3.Dot(colours[i] - mean, axis); lo = MathF.Min(lo, t); hi = MathF.Max(hi, t); }
            c0 = mean + axis * hi; c1 = mean + axis * lo;
            // Least squares: with each colour given its nearest palette weight, the best end points (twice).
            var steps = cutOut ? new[] { 1f, 0f, .5f } : new[] { 1f, 0f, 2f / 3, 1f / 3 };
            for (var pass = 0; pass < 2; pass++)
            {
                float aa = 0, ab = 0, bb = 0; Vector3 ax = Vector3.Zero, bx = Vector3.Zero;
                foreach (var i in used)
                {
                    var best = 0; var distance = float.MaxValue;
                    for (var s = 0; s < steps.Length; s++)
                    {
                        var p = c0 * steps[s] + c1 * (1 - steps[s]);
                        var d = Vector3.DistanceSquared(p, colours[i]); if (d < distance) { distance = d; best = s; }
                    }
                    var a = steps[best]; var b = 1 - a;
                    aa += a * a; ab += a * b; bb += b * b; ax += colours[i] * a; bx += colours[i] * b;
                }
                var det = aa * bb - ab * ab;
                if (MathF.Abs(det) < 1e-6f) break;
                c0 = (ax * bb - bx * ab) / det; c1 = (bx * aa - ax * ab) / det;
            }
        }
        var e0 = Pack(c0); var e1 = Pack(c1);
        // The mode is the end points' order: four colours when the first is greater, three (and transparent) otherwise.
        if (cutOut) { if (e0 > e1) (e0, e1) = (e1, e0); }
        else
        {
            if (e0 < e1) (e0, e1) = (e1, e0);
            if (e0 == e1) { if (e0 < ushort.MaxValue) e0++; else e1--; }
        }
        var u0 = Unpack(e0); var u1 = Unpack(e1);
        var palette = cutOut || e0 <= e1
            ? new[] { u0, u1, (u0 + u1) / 2, Vector3.Zero }
            : new[] { u0, u1, (u0 * 2 + u1) / 3, (u0 + u1 * 2) / 3 };
        var choices = cutOut || e0 <= e1 ? 3 : 4;
        uint indices = 0;
        for (var n = 0; n < 16; n++)
        {
            var best = 0;
            if (cutOut && transparent[n]) best = 3;
            else
            {
                var distance = float.MaxValue;
                for (var i = 0; i < choices; i++) { var d = Vector3.DistanceSquared(palette[i], colours[n]); if (d < distance) { distance = d; best = i; } }
            }
            indices |= (uint)best << (n * 2);
        }
        BitConverter.TryWriteBytes(output, e0); BitConverter.TryWriteBytes(output[2..], e1); BitConverter.TryWriteBytes(output[4..], indices);
    }

    /// <summary>DXT5's alpha part: end points at the block's extremes, each pixel the nearest of the eight steps.</summary>
    internal static void AlphaBlock(int[] alpha, Span<byte> output)
    {
        int a0 = alpha.Max(), a1 = alpha.Min();
        var palette = new int[8]; palette[0] = a0; palette[1] = a1;
        if (a0 > a1) for (var i = 1; i < 7; i++) palette[i + 1] = ((7 - i) * a0 + i * a1) / 7;
        else { for (var i = 1; i < 5; i++) palette[i + 1] = ((5 - i) * a0 + i * a1) / 5; palette[6] = 0; palette[7] = 255; }
        output[0] = (byte)a0; output[1] = (byte)a1; ulong packed = 0;
        for (var n = 0; n < 16; n++)
            packed |= (ulong)Enumerable.Range(0, 8).MinBy(i => Math.Abs(palette[i] - alpha[n])) << (3 * n);
        for (var i = 0; i < 6; i++) output[2 + i] = (byte)(packed >> (8 * i));
    }
}
