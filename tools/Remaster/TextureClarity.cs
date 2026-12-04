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

    public static bool Supported(RenderSurface s) => TexturePixels.Supported(s);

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
        var pixels = TexturePixels.Decode(s, bytes) ?? throw new InvalidDataException("Invalid texture pixels.");
        var bitmap = new Bitmap((int)s.width, (int)s.height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var locked = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            for (var y = 0; y < bitmap.Height; y++)
                Marshal.Copy(pixels, y * bitmap.Width * 4, locked.Scan0 + y * locked.Stride, bitmap.Width * 4);
        }
        finally { bitmap.UnlockBits(locked); }
        return bitmap;
    }
}
