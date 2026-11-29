using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using AC2RE.Definitions;
using PixelFormat = AC2RE.Definitions.PixelFormat;

namespace MODAC2.Remaster;

internal static class TextureClarity
{
    private static (int R, int G, int B) Rgb(ushort value) => (((value >> 11) & 31) * 255 / 31, ((value >> 5) & 63) * 255 / 63, (value & 31) * 255 / 31);
    private static ushort Pack(int r, int g, int b) => (ushort)((Math.Clamp(r, 0, 255) * 31 / 255 << 11) |
        (Math.Clamp(g, 0, 255) * 63 / 255 << 5) | (Math.Clamp(b, 0, 255) * 31 / 255));

    private static (int R, int G, int B) Adjust(int r, int g, int b)
    {
        var luma = .2126 * r + .7152 * g + .0722 * b;
        int Channel(int c) => (int)Math.Round(Math.Clamp((luma + (c - luma) * 1.035 - 127.5) * 1.035 + 127.5, 0, 255));
        return (Channel(r), Channel(g), Channel(b));
    }

    public static bool Supported(RenderSurface s) => s.width is > 0 and <= 4096 && s.height is > 0 and <= 4096 && s.pixelFormat is
        PixelFormat.DXT1 or PixelFormat.DXT3 or PixelFormat.DXT5 or PixelFormat.R8G8B8 or PixelFormat.A8R8G8B8 or PixelFormat.X8R8G8B8;

    public static byte[]? Enhance(RenderSurface s)
    {
        if (!Supported(s)) return null;
        var result = (byte[])s.sourceData.Clone();
        var compressed = s.pixelFormat is PixelFormat.DXT1 or PixelFormat.DXT3 or PixelFormat.DXT5;
        if (compressed)
        {
            var stride = s.pixelFormat == PixelFormat.DXT1 ? 8 : 16;
            if (result.Length != ((s.width + 3) / 4) * ((s.height + 3) / 4) * stride) return null;
            for (var offset = 0; offset < result.Length; offset += stride)
            {
                var at = offset + (stride == 8 ? 0 : 8);
                var c0 = BitConverter.ToUInt16(result, at); var c1 = BitConverter.ToUInt16(result, at + 2);
                var a = Rgb(c0); var b = Rgb(c1);
                var x = Adjust(a.R, a.G, a.B); var y = Adjust(b.R, b.G, b.B);
                // Stretch the existing palette slightly; retain indices, transparency mode and every alpha bit.
                ushort Stretch((int R, int G, int B) p, (int R, int G, int B) other) => Pack(
                    (int)Math.Round(p.R + (p.R - other.R) * .045),
                    (int)Math.Round(p.G + (p.G - other.G) * .045),
                    (int)Math.Round(p.B + (p.B - other.B) * .045));
                var d0 = Stretch(x, y); var d1 = Stretch(y, x);
                if (s.pixelFormat == PixelFormat.DXT1 && (c0 > c1) != (d0 > d1)) continue;
                BitConverter.GetBytes(d0).CopyTo(result, at); BitConverter.GetBytes(d1).CopyTo(result, at + 2);
            }
        }
        else
        {
            var stride = s.pixelFormat == PixelFormat.R8G8B8 ? 3 : 4;
            if ((ulong)result.Length != (ulong)s.width * s.height * (uint)stride) return null;
            for (var i = 0; i < result.Length; i += stride)
            {
                var (r, g, b) = Adjust(result[i + 2], result[i + 1], result[i]);
                result[i] = (byte)b; result[i + 1] = (byte)g; result[i + 2] = (byte)r;
            }
        }
        return result;
    }

    public static Bitmap Preview(RenderSurface s, byte[] bytes)
    {
        var bitmap = new Bitmap((int)s.width, (int)s.height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var rgba = new byte[checked((int)(s.width * s.height * 4))];
        void Set(int x, int y, Color c)
        { var p = (y * (int)s.width + x) * 4; rgba[p] = c.B; rgba[p + 1] = c.G; rgba[p + 2] = c.R; rgba[p + 3] = c.A; }
        Bitmap Finish()
        {
            var locked = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try { for (var y = 0; y < bitmap.Height; y++) Marshal.Copy(rgba, y * bitmap.Width * 4, locked.Scan0 + y * locked.Stride, bitmap.Width * 4); }
            finally { bitmap.UnlockBits(locked); }
            return bitmap;
        }
        var dxt = s.pixelFormat is PixelFormat.DXT1 or PixelFormat.DXT3 or PixelFormat.DXT5;
        if (!dxt)
        {
            var stride = s.pixelFormat == PixelFormat.R8G8B8 ? 3 : 4;
            for (var y = 0; y < s.height; y++) for (var x = 0; x < s.width; x++)
            {
                var i = ((int)y * (int)s.width + (int)x) * stride;
                Set((int)x, (int)y, Color.FromArgb(s.pixelFormat == AC2RE.Definitions.PixelFormat.A8R8G8B8 ? bytes[i + 3] : 255, bytes[i + 2], bytes[i + 1], bytes[i]));
            }
            return Finish();
        }
        var blockSize = s.pixelFormat == PixelFormat.DXT1 ? 8 : 16;
        var offset = 0;
        for (var by = 0; by < s.height; by += 4) for (var bx = 0; bx < s.width; bx += 4, offset += blockSize)
        {
            var at = offset + (blockSize == 8 ? 0 : 8);
            var c0 = BitConverter.ToUInt16(bytes, at); var c1 = BitConverter.ToUInt16(bytes, at + 2);
            var p = new[] { Rgb(c0), Rgb(c1), (0, 0, 0), (0, 0, 0) };
            var four = s.pixelFormat != PixelFormat.DXT1 || c0 > c1;
            (int, int, int) Mix(int a, int b, int denominator) => ((p[0].Item1 * a + p[1].Item1 * b) / denominator,
                (p[0].Item2 * a + p[1].Item2 * b) / denominator, (p[0].Item3 * a + p[1].Item3 * b) / denominator);
            p[2] = four ? Mix(2, 1, 3) : Mix(1, 1, 2); p[3] = four ? Mix(1, 2, 3) : (0, 0, 0);
            var indices = BitConverter.ToUInt32(bytes, at + 4);
            var alphaPalette = new int[8]; ulong alphaIndices = 0;
            if (s.pixelFormat == PixelFormat.DXT5)
            {
                alphaPalette[0] = bytes[offset]; alphaPalette[1] = bytes[offset + 1];
                var count = alphaPalette[0] > alphaPalette[1] ? 7 : 5;
                for (var i = 1; i < count; i++) alphaPalette[i + 1] = ((count - i) * alphaPalette[0] + i * alphaPalette[1]) / count;
                if (count == 5) { alphaPalette[6] = 0; alphaPalette[7] = 255; }
                for (var i = 0; i < 6; i++) alphaIndices |= (ulong)bytes[offset + 2 + i] << (8 * i);
            }
            for (var n = 0; n < 16; n++)
            {
                var x = bx + n % 4; var y = by + n / 4; if (x >= s.width || y >= s.height) continue;
                var index = (int)((indices >> (2 * n)) & 3); var c = p[index];
                var alpha = !four && index == 3 ? 0 : 255;
                if (s.pixelFormat == PixelFormat.DXT3) alpha = ((bytes[offset + n / 2] >> (4 * (n % 2))) & 15) * 17;
                if (s.pixelFormat == PixelFormat.DXT5) alpha = alphaPalette[(alphaIndices >> (3 * n)) & 7];
                Set(x, y, Color.FromArgb(alpha, c.Item1, c.Item2, c.Item3));
            }
        }
        return Finish();
    }
}
