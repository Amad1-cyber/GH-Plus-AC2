using System.Drawing;
using System.Drawing.Imaging;

namespace MODAC2.Remaster;

/// <summary>
/// Remastery Grade 10's ground art from stock photographs (1.0.1, your "dull grass lands (replace with higher texture stock graphic art)"
/// and "fix / solve polygon mountains"): the grasslands are a photographed grass, and the highland rock a photographed rock, both public
/// domain (CC0 1.0, ambientCG Grass004 and Rock030; Stock/README.md), at 1024 x 1024, twice the 2002 textures' 512. The grass keeps only
/// the photograph's fine detail (the blades), on the blades' own green, so it has no dark or yellow spots and still matches the 3D grass
/// drawn on it; the rock keeps its own colour variation, moved to each region's rock colour. The mountains' shape is the 2002 terrain
/// mesh, which the server shares (it places players and creatures on it), so it stays; the sharper rock is what makes its broad faces
/// read as rock instead of flat polygons.
/// </summary>
internal static partial class Meadow
{
    /// <summary>The stock-art surfaces: their own range above Grade 10's even grass, so copies made before rebuild once.</summary>
    private const uint StockFirstId = 0x41240000, StockLastId = 0x41250000;

    /// <summary>The stock textures' size: their photographs' own.</summary>
    internal const int StockSize = 1024;

    /// <summary>The grounds drawn from stock art: the grasslands and the highland rock.</summary>
    internal static bool Stock(Ground kind) => EvenGrass(kind) || kind == Ground.Highland;

    private static readonly Lazy<byte[]> StockGrass = new(() => LoadStock("grass004.jpg"));
    private static readonly Lazy<byte[]> StockRock = new(() => LoadStock("rock030.jpg"));

    /// <summary>An embedded stock photograph as BGRA at <see cref="StockSize"/>.</summary>
    private static byte[] LoadStock(string name)
    {
        using var stream = typeof(Meadow).Assembly.GetManifestResourceStream($"MODAC2.Remaster.Stock.{name}")
            ?? throw new InvalidDataException($"The stock texture {name} is not in this program.");
        using var photo = new Bitmap(stream);
        using var sized = new Bitmap(StockSize, StockSize, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(sized))
        {
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            using var wrap = new ImageAttributes();
            wrap.SetWrapMode(System.Drawing.Drawing2D.WrapMode.Tile); // the edges sample their own tile, so it still tiles
            graphics.DrawImage(photo, new Rectangle(0, 0, StockSize, StockSize), 0, 0, photo.Width, photo.Height, GraphicsUnit.Pixel, wrap);
        }
        var locked = sized.LockBits(new Rectangle(0, 0, StockSize, StockSize), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var pixels = new byte[StockSize * StockSize * 4];
            for (var y = 0; y < StockSize; y++)
                System.Runtime.InteropServices.Marshal.Copy(locked.Scan0 + y * locked.Stride, pixels, y * StockSize * 4, StockSize * 4);
            for (var at = 3; at < pixels.Length; at += 4) pixels[at] = 255;
            return pixels;
        }
        finally { sized.UnlockBits(locked); }
    }

    /// <summary>The ground <paramref name="kind"/> from stock art; <paramref name="original"/> (BGRA, <paramref name="size"/> square) gives a rock its colour.</summary>
    internal static byte[] PaintStock(Ground kind, byte[] original, int size) =>
        kind == Ground.Highland ? StockRockLike(StockRock.Value, Mean(original)) : StockGrassOf(StockGrass.Value, EvenColour(kind));

    private static (double B, double G, double R) Mean(byte[] bgra)
    {
        double b = 0, g = 0, r = 0; var n = bgra.Length / 4;
        for (var at = 0; at < bgra.Length; at += 4) { b += bgra[at]; g += bgra[at + 1]; r += bgra[at + 2]; }
        return (b / n, g / n, r / n);
    }

    /// <summary>
    /// The grass photograph's fine detail on <paramref name="colour"/>: its brightness less its local average (a box of a 24th of the
    /// tile, so a patch of light or shade in the photograph is no spot), as a factor on the colour; a blade's red never comes near its
    /// green, so nothing reads yellow.
    /// </summary>
    private static byte[] StockGrassOf(byte[] photo, Rgb colour)
    {
        var size = (int)Math.Sqrt(photo.Length / 4);
        var light = new int[size * size];
        long total = 0;
        for (var index = 0; index < light.Length; index++)
        {
            var at = index * 4;
            light[index] = (54 * photo[at + 2] + 183 * photo[at + 1] + 19 * photo[at]) >> 8;
            total += light[index];
        }
        var meanLight = Math.Max(1.0, (double)total / light.Length);
        var radius = Math.Max(2, size / 24); var window = 2 * radius + 1;
        int Wrap(int i) => (i % size + size) % size;
        var rows = new int[light.Length];
        for (var y = 0; y < size; y++)
        {
            var row = y * size; var sum = 0;
            for (var x = -radius; x <= radius; x++) sum += light[row + Wrap(x)];
            for (var x = 0; x < size; x++) { rows[row + x] = sum; sum += light[row + Wrap(x + radius + 1)] - light[row + Wrap(x - radius)]; }
        }
        var output = new byte[photo.Length];
        for (var x = 0; x < size; x++)
        {
            var sum = 0;
            for (var y = -radius; y <= radius; y++) sum += rows[Wrap(y) * size + x];
            for (var y = 0; y < size; y++)
            {
                var index = y * size + x;
                var detail = (light[index] - sum / (double)(window * window)) / meanLight;
                var factor = Math.Clamp(1 + 0.9 * detail, 0.62, 1.38);
                var at = index * 4;
                var green = Math.Clamp(colour.G * factor, 0, 255);
                output[at] = (byte)Math.Clamp(colour.B * factor, 0, 255);
                output[at + 1] = (byte)green;
                output[at + 2] = (byte)Math.Clamp(Math.Min(colour.R * factor, green * 0.8), 0, 255);
                output[at + 3] = 255;
                sum += rows[Wrap(y + radius + 1) * size + x] - rows[Wrap(y - radius) * size + x];
            }
        }
        return output;
    }

    /// <summary>The rock photograph with its own colour variation, its average moved to <paramref name="target"/> (the region's rock).</summary>
    internal static byte[] StockRockLike(byte[] photo, (double B, double G, double R) target)
    {
        var own = Mean(photo);
        double Gain(double want, double have) => Math.Clamp(want / Math.Max(1, have), 0.25, 4);
        var (gb, gg, gr) = (Gain(target.B, own.B), Gain(target.G, own.G), Gain(target.R, own.R));
        var output = new byte[photo.Length];
        for (var at = 0; at < photo.Length; at += 4)
        {
            output[at] = (byte)Math.Clamp(photo[at] * gb, 0, 255);
            output[at + 1] = (byte)Math.Clamp(photo[at + 1] * gg, 0, 255);
            output[at + 2] = (byte)Math.Clamp(photo[at + 2] * gr, 0, 255);
            output[at + 3] = 255;
        }
        return output;
    }
}
