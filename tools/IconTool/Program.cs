using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using MODAC2;

// Renders the crest into the launcher icon. Usage: IconTool <output.ico> [preview.png]
var iconPath = args[0];
var previewPath = args.Length > 1 ? args[1] : null;
int[] sizes = [16, 24, 32, 48, 64, 128, 256];

// Asheron's Call 2: Fallen Kings. The lettering cannot be read at 16 pixels, so that size keeps the plain crest.
const string IconLabel = "AC2:FK";
string? Label(int size) => size >= 24 ? IconLabel : null;

// The M is for "mod". Big enough to read even at 16 pixels, so every size has it.
const string IconMonogram = "M";

byte[] Png(int size)
{
    using var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(bitmap))
    {
        g.Clear(Color.Transparent);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        Crest.Draw(g, new RectangleF(size * 0.04f, size * 0.02f, size * 0.92f, size * 0.96f), detailed: size >= 48, label: Label(size), monogram: IconMonogram);
    }
    using var stream = new MemoryStream();
    bitmap.Save(stream, ImageFormat.Png);
    return stream.ToArray();
}

// An .ico is a small directory followed by the images; PNG images are allowed at every size.
var images = sizes.Select(Png).ToArray();
using (var file = File.Create(iconPath))
using (var w = new BinaryWriter(file))
{
    w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)sizes.Length);
    var offset = 6 + 16 * sizes.Length;
    for (var i = 0; i < sizes.Length; i++)
    {
        w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
        w.Write((byte)0); w.Write((byte)0);
        w.Write((ushort)1); w.Write((ushort)32);
        w.Write(images[i].Length); w.Write(offset);
        offset += images[i].Length;
    }
    foreach (var image in images) w.Write(image);
}
Console.WriteLine($"Wrote {iconPath} ({sizes.Length} sizes).");

if (previewPath is not null)
{
    // Big crest, plus the small sizes on black, to judge the design at a glance.
    using var sheet = new Bitmap(760, 330, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(sheet))
    {
        g.Clear(Palette.Black);
        Crest.Draw(g, new RectangleF(10, 10, 310, 310), true, IconLabel, IconMonogram);
        var x = 350;
        foreach (var size in new[] { 128, 64, 48, 32, 24, 16 })
        {
            using var small = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var sg = Graphics.FromImage(small))
            {
                sg.Clear(Color.Transparent);
                Crest.Draw(sg, new RectangleF(size * 0.04f, size * 0.02f, size * 0.92f, size * 0.96f), size >= 48, Label(size), IconMonogram);
            }
            g.DrawImage(small, x, 20);
            x += size + 12;
            if (x > 700) { x = 350; }
        }
    }
    sheet.Save(previewPath, ImageFormat.Png);
    Console.WriteLine($"Wrote {previewPath}.");
}
