using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using AC2RE.Definitions;

namespace MODAC2.Remaster;

internal static class TextureUpscale
{
    /// <summary>The original surface's pixels, BGRA (4 bytes each).</summary>
    internal static byte[] Pixels(RenderSurface s)
    {
        using var original = TextureClarity.Preview(s, s.sourceData);
        var locked = original.LockBits(new Rectangle(0, 0, original.Width, original.Height), ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var pixels = new byte[original.Width * original.Height * 4];
        try { for (var y = 0; y < original.Height; y++) Marshal.Copy(locked.Scan0 + y * locked.Stride, pixels, y * original.Width * 4, original.Width * 4); }
        finally { original.UnlockBits(locked); }
        return pixels;
    }

    /// <summary>Remastery Grade 3 (TextureGrade3): the native 2x surface, Lanczos-enlarged, detail restored by content, fitted compression.</summary>
    internal static byte[] Build(RenderSurface s, uint newId, float detailStrength = 0.6f)
    {
        int width = (int)s.width * 2, height = (int)s.height * 2;
        var enlarged = TextureGrade3.Detail(TextureGrade3.Enlarge(Pixels(s), (int)s.width, (int)s.height), width, height, detailStrength);
        var payload = Encode(enlarged, width, height, s.pixelFormat);
        var record = new byte[24 + payload.Length];
        foreach (var (at, value) in new[] { (0, newId), (4, s.unk1), (8, (uint)width), (12, (uint)height), (16, (uint)s.pixelFormat), (20, (uint)payload.Length) })
            BitConverter.GetBytes(value).CopyTo(record, at);
        payload.CopyTo(record, 24); return record;
    }

    /// <summary>
    /// Remastery Grade 4 (TextureGrade4): a material's bump map at twice its size, enlarged as data (normals made unit length
    /// again, heights as heights), never sharpened, in its own format.
    /// </summary>
    internal static byte[] BuildBump(RenderSurface s, uint newId, out TextureGrade4.BumpKind kind)
    {
        int width = (int)s.width * 2, height = (int)s.height * 2;
        var pixels = Pixels(s);
        kind = TextureGrade4.Classify(pixels);
        var payload = Encode(TextureGrade4.Enlarge(pixels, (int)s.width, (int)s.height, kind), width, height, s.pixelFormat);
        var record = new byte[24 + payload.Length];
        foreach (var (at, value) in new[] { (0, newId), (4, s.unk1), (8, (uint)width), (12, (uint)height), (16, (uint)s.pixelFormat), (20, (uint)payload.Length) })
            BitConverter.GetBytes(value).CopyTo(record, at);
        payload.CopyTo(record, 24); return record;
    }

    private static ushort Pack(int r, int g, int b) => (ushort)((Math.Clamp((r * 31 + 127) / 255, 0, 31) << 11) |
        (Math.Clamp((g * 63 + 127) / 255, 0, 63) << 5) | Math.Clamp((b * 31 + 127) / 255, 0, 31));
    private static (int R, int G, int B) Colour(ushort c) => (((c >> 11) & 31) * 255 / 31, ((c >> 5) & 63) * 255 / 63, (c & 31) * 255 / 31);

    internal static byte[] Encode(byte[] pixels, int width, int height, AC2RE.Definitions.PixelFormat format)
    {
        if (format is AC2RE.Definitions.PixelFormat.R8G8B8 or AC2RE.Definitions.PixelFormat.A8R8G8B8 or AC2RE.Definitions.PixelFormat.X8R8G8B8)
        {
            if (format != AC2RE.Definitions.PixelFormat.R8G8B8) return pixels;
            var rgb = new byte[width * height * 3];
            for (var i = 0; i < width * height; i++) Array.Copy(pixels, i * 4, rgb, i * 3, 3);
            return rgb;
        }
        var stride = format == AC2RE.Definitions.PixelFormat.DXT1 ? 8 : 16;
        var result = new byte[((width + 3) / 4) * ((height + 3) / 4) * stride]; var offset = 0;
        // Grade 3: each block fitted to its colours' main axis (TextureGrade3.ColourBlock); Grade 2's encoder below is kept
        // for comparison (EncodeGrade2) in the self-test.
        for (var by = 0; by < height; by += 4) for (var bx = 0; bx < width; bx += 4, offset += stride)
        {
            var colours = new System.Numerics.Vector3[16]; var alpha = new int[16]; var clear = new bool[16];
            for (var n = 0; n < 16; n++)
            {
                var at = (Math.Min(height - 1, by + n / 4) * width + Math.Min(width - 1, bx + n % 4)) * 4;
                colours[n] = new(pixels[at + 2], pixels[at + 1], pixels[at]); alpha[n] = pixels[at + 3];
            }
            var cutOut = format == AC2RE.Definitions.PixelFormat.DXT1 && alpha.Any(a => a < 128);
            for (var n = 0; n < 16; n++) clear[n] = cutOut && alpha[n] < 128;
            TextureGrade3.ColourBlock(colours, clear, cutOut, result.AsSpan(offset + (stride == 8 ? 0 : 8), 8));
            if (format == AC2RE.Definitions.PixelFormat.DXT3)
                for (var n = 0; n < 16; n++) result[offset + n / 2] |= (byte)(((alpha[n] * 15 + 127) / 255) << (4 * (n % 2)));
            if (format == AC2RE.Definitions.PixelFormat.DXT5) TextureGrade3.AlphaBlock(alpha, result.AsSpan(offset, 8));
        }
        return result;
    }

    /// <summary>Grade 2's block compression (the brightest and darkest pixel as end points), for comparison.</summary>
    internal static byte[] EncodeGrade2(byte[] pixels, int width, int height, AC2RE.Definitions.PixelFormat format)
    {
        var stride = format == AC2RE.Definitions.PixelFormat.DXT1 ? 8 : 16;
        var result = new byte[((width + 3) / 4) * ((height + 3) / 4) * stride]; var offset = 0;
        for (var by = 0; by < height; by += 4) for (var bx = 0; bx < width; bx += 4, offset += stride)
        {
            var block = new (int R, int G, int B, int A)[16];
            for (var n = 0; n < 16; n++)
            {
                var at = (Math.Min(height - 1, by + n / 4) * width + Math.Min(width - 1, bx + n % 4)) * 4;
                block[n] = (pixels[at + 2], pixels[at + 1], pixels[at], pixels[at + 3]);
            }
            var transparent = format == AC2RE.Definitions.PixelFormat.DXT1 && block.Any(p => p.A < 128);
            var opaque = block.Where(p => !transparent || p.A >= 128).ToArray();
            var bright = opaque.Length > 0 ? opaque.MaxBy(p => p.R * .2126 + p.G * .7152 + p.B * .0722) : default;
            var dark = opaque.Length > 0 ? opaque.MinBy(p => p.R * .2126 + p.G * .7152 + p.B * .0722) : default;
            var c0 = Pack(bright.R, bright.G, bright.B); var c1 = Pack(dark.R, dark.G, dark.B);
            if (transparent) { if (c0 > c1) (c0, c1) = (c1, c0); }
            else { if (c0 < c1) (c0, c1) = (c1, c0); if (c0 == c1) { if (c0 < ushort.MaxValue) c0++; else c1--; } }
            var palette = new[] { Colour(c0), Colour(c1), (0, 0, 0), (0, 0, 0) };
            (int, int, int) Mix(int a, int b, int d) => ((palette[0].Item1 * a + palette[1].Item1 * b) / d,
                (palette[0].Item2 * a + palette[1].Item2 * b) / d, (palette[0].Item3 * a + palette[1].Item3 * b) / d);
            palette[2] = transparent ? Mix(1, 1, 2) : Mix(2, 1, 3); palette[3] = transparent ? (0, 0, 0) : Mix(1, 2, 3);
            uint indices = 0;
            for (var n = 0; n < 16; n++)
            {
                var best = 0; var distance = double.MaxValue;
                if (transparent && block[n].A < 128) best = 3;
                else for (var i = 0; i < (transparent ? 3 : 4); i++)
                {
                    var p = palette[i]; var d = Math.Pow(p.Item1 - block[n].R, 2) + Math.Pow(p.Item2 - block[n].G, 2) + Math.Pow(p.Item3 - block[n].B, 2);
                    if (d < distance) { distance = d; best = i; }
                }
                indices |= (uint)best << (n * 2);
            }
            var colourAt = offset + (stride == 8 ? 0 : 8);
            BitConverter.GetBytes(c0).CopyTo(result, colourAt); BitConverter.GetBytes(c1).CopyTo(result, colourAt + 2); BitConverter.GetBytes(indices).CopyTo(result, colourAt + 4);
            if (format == AC2RE.Definitions.PixelFormat.DXT3)
                for (var n = 0; n < 16; n++) result[offset + n / 2] |= (byte)(((block[n].A * 15 + 127) / 255) << (4 * (n % 2)));
            if (format == AC2RE.Definitions.PixelFormat.DXT5)
            {
                var alpha = new int[8]; alpha[0] = block.Max(p => p.A); alpha[1] = block.Min(p => p.A);
                for (var i = 1; i < 7; i++) alpha[i + 1] = ((7 - i) * alpha[0] + i * alpha[1]) / 7;
                if (alpha[0] == alpha[1]) { alpha[6] = 0; alpha[7] = 255; }
                result[offset] = (byte)alpha[0]; result[offset + 1] = (byte)alpha[1]; ulong packed = 0;
                for (var n = 0; n < 16; n++) packed |= (ulong)Enumerable.Range(0, 8).MinBy(i => Math.Abs(alpha[i] - block[n].A)) << (3 * n);
                for (var i = 0; i < 6; i++) result[offset + 2 + i] = (byte)(packed >> (8 * i));
            }
        }
        return result;
    }
}
