using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using MODAC2;

// Renders the MOD-AC2 insignia (0.4.59: "MOD", "AC", "2+" on the crest's shield) into the launcher icon.
// Usage: IconTool <output.ico> [preview.png]
var iconPath = args[0];
var previewPath = args.Length > 1 ? args[1] : null;
int[] sizes = [16, 24, 32, 48, 64, 128, 256];

byte[] Png(int size)
{
    using var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(bitmap))
    {
        g.Clear(Color.Transparent);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        Crest.DrawInsignia(g, new RectangleF(size * 0.04f, size * 0.02f, size * 0.92f, size * 0.96f), detailed: size >= 48);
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
        Crest.DrawInsignia(g, new RectangleF(10, 10, 310, 310), true);
        var x = 350;
        foreach (var size in new[] { 128, 64, 48, 32, 24, 16 })
        {
            using var small = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var sg = Graphics.FromImage(small))
            {
                sg.Clear(Color.Transparent);
                Crest.DrawInsignia(sg, new RectangleF(size * 0.04f, size * 0.02f, size * 0.92f, size * 0.96f), size >= 48);
            }
            g.DrawImage(small, x, 20);
            x += size + 12;
            if (x > 700) { x = 350; }
        }
    }
    sheet.Save(previewPath, ImageFormat.Png);
    Console.WriteLine($"Wrote {previewPath}.");
}
