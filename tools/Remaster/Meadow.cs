using System.Drawing;
using AC2RE.Definitions;

namespace MODAC2.Remaster;

/// <summary>
/// Remastery Grade 9, the landscape's ground cover (3 December 2026, your "the far away area where there is invisible grass, populate these areas with grass
/// and flowers that are already around the lands", "add flowers everywhere also, weeds, shrubs, dead grass, grain, vines, thorn bushes" and the list of
/// fantasy grasses). The game draws its clumps of grass and flowers ("frill items") only within a radius of the player that no setting, option or record
/// moves (the Frill Distance is already High, the table 0x10000000 and the terrain's colour distance were tried: the edge stayed); beyond it only the
/// ground's colour texture is seen, which at Arwic and in much of the world is a dark moss with stones: the "invisible grass". So the ground textures
/// themselves are repainted as the same meadow that stands nearer: blades, then flowers, weeds, dead grass, grain, shrubs, vines and thorn bushes as ground
/// cover, and the fantasy grasses as the cover of their own ground (steppe, forest glade, highland, swamp, snow, the anomalous purple ground).
/// Only the ground's look: no gameplay (nothing whistles, slips or burns). Every mip level is rebuilt, since the far ground is drawn from the small ones.
/// </summary>
internal static partial class Meadow
{
    /// <summary>The surfaces made here: a reserved range above every identity the other steps use (world textures stop below 0x41100000, the headgear is at 0x4110xxxx).</summary>
    internal const uint FirstId = 0x41200000, LastId = 0x41210000;
    // Grade 10's even grass (0x4122xxxx; the first version, with flower dots, used 0x4121xxxx and is replaced where it was made).
    private const uint Grade10FirstId = 0x41220000, Grade10LastId = 0x41230000;
    private const int Slots = 12;

    internal enum Ground { Meadow, DryMeadow, Dirt, Steppe, Forest, Gloom, Swamp, Highland, Frost, Anomaly }

    /// <summary>The retail ground textures (the landscape's base materials of the 0x13000000 surface description) and the cover each gets.</summary>
    internal static readonly (uint Texture, Ground Kind)[] Table =
    [
        (0x40000241, Ground.Meadow),     // Arwic's lush grass
        (0x40000714, Ground.Meadow),     // greener grassland
        (0x40000259, Ground.DryMeadow), (0x4000068C, Ground.DryMeadow), (0x40000258, Ground.DryMeadow),
        (0x40000244, Ground.Dirt), (0x40000246, Ground.Dirt), (0x40000252, Ground.Steppe), (0x4000024E, Ground.Steppe),
        (0x40000247, Ground.Forest), (0x4000068A, Ground.Forest), (0x40000253, Ground.Forest),
        (0x40000248, Ground.Gloom),
        (0x40000715, Ground.Swamp), (0x40000BF5, Ground.Swamp),
        (0x40000349, Ground.Highland), (0x4000034A, Ground.Highland), (0x4000042C, Ground.Highland), (0x4000042B, Ground.Highland),
        (0x40000BBD, Ground.Highland), (0x40000243, Ground.Highland), (0x40000523, Ground.Highland), (0x40000245, Ground.Highland),
        (0x40000251, Ground.Frost),
        (0x4000024A, Ground.Anomaly),
        // 1.0.1: the mountains' red-brown cliff rock (Arwic's) and the grey mossy rock, drawn from the stock rock in their own colours (MeadowStock.cs).
        // Appended, so every texture above keeps its slots.
        (0x40000250, Ground.Highland), (0x4000025A, Ground.Highland),
    ];

    /// <summary>
    /// The replacement mip chains and landscape colours this copy still needs. Grade 10 replaces an older chain only for grassland materials.
    /// </summary>
    internal static Dictionary<uint, byte[]> Records(DatReader source)
    {
        var records = new Dictionary<uint, byte[]>();
        const uint arwicGrass = 0x40000241;
        var hasArwicGrass = false;
        for (var index = 0; index < Table.Length; index++)
        {
            var (textureId, kind) = Table[index];
            if (!source.contains(new DataId(textureId))) continue;
            RenderTexture texture;
            using (var input = source.getFileReader(new DataId(textureId)))
            {
                texture = new RenderTexture(input);
                if (input.BaseStream.Position != input.BaseStream.Length || texture.textureType != RenderTexture.TextureType.TWO_D || texture.levelSurfaceDids.Count == 0) continue;
            }
            var evenGrass = EvenGrass(kind);
            // The grasslands and the highland rock are drawn from stock art (MeadowStock.cs, 1.0.1); a copy that has it is done, and one with
            // Grade 10's even grass or Grade 9's painting of them is drawn again.
            var stock = Stock(kind);
            if (stock ? texture.levelSurfaceDids.All(d => d.id is >= StockFirstId and < StockLastId && source.contains(d))
                : texture.levelSurfaceDids.Any(d => d.id is >= FirstId and < LastId))
            {
                hasArwicGrass |= textureId == arwicGrass;
                continue;
            }
            var levels = texture.levelSurfaceDids.Where(source.contains).ToList();
            if (levels.Count == 0) continue;
            DataId best = levels[0]; var bestSize = 0;
            foreach (var level in levels) { var size = source.readFileBytes(level).Length; if (size > bestSize) { bestSize = size; best = level; } }
            using var reader = source.getFileReader(best); var surface = new RenderSurface(reader);
            if (!TextureClarity.Supported(surface) || surface.width < 64 || surface.height < 64 || surface.width != surface.height || surface.width > 2048) continue;
            var width = (int)surface.width;
            var original = TextureUpscale.Pixels(surface);
            var pixels = stock ? PaintStock(kind, original, width) : evenGrass ? PaintEvenGrass(kind, original, width, textureId) : Paint(kind, original, width, width, textureId);
            if (stock) width = StockSize;
            var ids = new List<DataId>();
            var next = (stock ? StockFirstId : evenGrass ? Grade10FirstId : FirstId) + (uint)(index * Slots);
            while (true)
            {
                var payload = TextureUpscale.Encode(pixels, width, width, surface.pixelFormat);
                var record = new byte[24 + payload.Length];
                foreach (var (at, value) in new[] { (0, next), (4, surface.unk1), (8, (uint)width), (12, (uint)width), (16, (uint)surface.pixelFormat), (20, (uint)payload.Length) })
                    BitConverter.GetBytes(value).CopyTo(record, at);
                payload.CopyTo(record, 24);
                records[next] = record; ids.Add(new DataId(next)); next++;
                if (width <= 4 || ids.Count >= Slots) break;
                pixels = Half(pixels, width, width); width /= 2;
            }
            using var stream = new MemoryStream();
            using (var writer = new AC2Writer(stream)) { writer.Write(new DataId(textureId)); writer.Write((uint)texture.textureType); writer.Write(ids, d => writer.Write(d)); }
            records[textureId] = stream.ToArray();
            hasArwicGrass |= textureId == arwicGrass;
        }
        if (!hasArwicGrass) throw new InvalidDataException("Arwic's grass texture is missing or uses an unsupported format.");
        if (GrassVertexColours(source) is { } colours) records[SurfaceDescription] = colours;
        return records;
    }

    // ---------------------------------------------------------------------------------------------------------------------------------------------------
    // painting: BGRA in, BGRA out, every stroke wrapping round the edges so the tile still tiles
    // ---------------------------------------------------------------------------------------------------------------------------------------------------

    private readonly record struct Rgb(int R, int G, int B);
    private static Rgb Rg(int r, int g, int b) => new(r, g, b);

    private static Rgb Ramp(Rgb[] stops, double t)
    {
        t = Math.Clamp(t, 0, 0.9999) * (stops.Length - 1); var i = (int)t; var f = t - i;
        return new((int)(stops[i].R + (stops[i + 1].R - stops[i].R) * f), (int)(stops[i].G + (stops[i + 1].G - stops[i].G) * f), (int)(stops[i].B + (stops[i + 1].B - stops[i].B) * f));
    }

    private static readonly Rgb[] Lush = [Rg(22, 46, 8), Rg(52, 92, 14), Rg(84, 128, 22), Rg(122, 164, 38)];
    private static readonly Rgb[] Dry = [Rg(46, 50, 14), Rg(88, 96, 24), Rg(130, 128, 38), Rg(176, 162, 66)];
    private static readonly Rgb[] Gold = [Rg(52, 44, 16), Rg(92, 80, 26), Rg(132, 116, 40), Rg(170, 150, 66)];
    private static readonly Rgb[] Shade = [Rg(12, 30, 10), Rg(30, 62, 18), Rg(52, 92, 30), Rg(84, 126, 46)];
    private static readonly Rgb[] Bog = [Rg(16, 30, 22), Rg(34, 56, 34), Rg(58, 84, 44), Rg(92, 112, 60)];

    private sealed class Canvas(byte[] pixels, int size, Random random)
    {
        public readonly byte[] Pixels = pixels; public readonly int Size = size; public readonly Random Random = random;
        public double Scale => Size / 512.0; public int Area => Size * Size;

        public double Gauss() { var u1 = 1 - Random.NextDouble(); var u2 = Random.NextDouble(); return Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2); }
        public double Range(double lo, double hi) => lo + Random.NextDouble() * (hi - lo);
        public int Next(int n) => Random.Next(n);

        public void Put(int x, int y, Rgb c, double a)
        {
            x = ((x % Size) + Size) % Size; y = ((y % Size) + Size) % Size; var p = (y * Size + x) * 4;
            Pixels[p + 2] = (byte)Math.Clamp(Pixels[p + 2] * (1 - a) + c.R * a, 0, 255);
            Pixels[p + 1] = (byte)Math.Clamp(Pixels[p + 1] * (1 - a) + c.G * a, 0, 255);
            Pixels[p] = (byte)Math.Clamp(Pixels[p] * (1 - a) + c.B * a, 0, 255);
        }

        public void Stroke(double x, double y, double length, double angleDeg, Rgb c, double alpha, int thick = 1, double taper = 0.5)
        {
            var rad = angleDeg * Math.PI / 180; var steps = Math.Max(1, (int)length);
            for (var s = 0; s < steps; s++)
            {
                var px = (int)Math.Round(x + Math.Cos(rad) * s); var py = (int)Math.Round(y + Math.Sin(rad) * s);
                var a = alpha * (1 - taper * s / steps);
                for (var t = 0; t < thick; t++) Put(px + t, py, c, a);
            }
        }

        /// <summary>A bending line (vine, tangle): a stroke whose heading drifts as it goes; leaves now and then.</summary>
        public void Curve(double x, double y, double length, double angleDeg, Rgb c, Rgb leaf, double alpha, int leaves)
        {
            var angle = angleDeg; var drift = Range(-5, 5);
            for (var s = 0; s < length; s++)
            {
                angle += drift + Gauss() * 3; if (Random.Next(12) == 0) drift = Range(-6, 6);
                x += Math.Cos(angle * Math.PI / 180); y += Math.Sin(angle * Math.PI / 180);
                Put((int)x, (int)y, c, alpha);
                if (leaves > 0 && s % Math.Max(4, (int)(length / leaves)) == 3) { Put((int)x + 1, (int)y - 1, leaf, 0.9); Put((int)x - 1, (int)y - 1, leaf, 0.9); Put((int)x, (int)y - 2, leaf, 0.9); }
            }
        }

        public void Blob(double cx, double cy, double radius, Rgb c, double alpha, double soft = 0.5)
        {
            var r = (int)Math.Ceiling(radius);
            for (var dy = -r; dy <= r; dy++) for (var dx = -r; dx <= r; dx++)
            {
                var d = Math.Sqrt(dx * dx + dy * dy) / radius; if (d > 1) continue;
                Put((int)cx + dx, (int)cy + dy, c, alpha * (1 - soft * d * d));
            }
        }

        /// <summary>An irregular patch (several overlapping blobs), for moss and the like.</summary>
        public void Patch(double cx, double cy, double radius, Rgb c, double alpha)
        {
            for (var k = 0; k < 6; k++) Blob(cx + Gauss() * radius * 0.45, cy + Gauss() * radius * 0.35, radius * Range(0.35, 0.7), c, alpha, 0.6);
        }

        public void Scatter(int count, Action<double, double> draw) { for (var n = 0; n < count; n++) draw(Random.Next(Size), Random.Next(Size)); }
    }

    /// <summary>The ground re-coloured by <paramref name="ramp"/> (darker ground gives darker cover); stones and bare earth keep part of their own colour.</summary>
    private static void Recolour(Canvas canvas, Rgb[] ramp, double lift, double keepGreen, double keepOther)
    {
        var p = canvas.Pixels;
        for (var i = 0; i < canvas.Area; i++)
        {
            double b = p[i * 4] / 255.0, g = p[i * 4 + 1] / 255.0, r = p[i * 4 + 2] / 255.0;
            var lum = 0.3 * r + 0.59 * g + 0.11 * b;
            var c = Ramp(ramp, Math.Clamp(lum * lift - 0.04, 0, 1));
            var k = g > b * 1.1 && g > r * 0.9 ? keepGreen : keepOther;
            p[i * 4 + 2] = (byte)Math.Clamp(r * 255 * (1 - k) + c.R * k, 0, 255);
            p[i * 4 + 1] = (byte)Math.Clamp(g * 255 * (1 - k) + c.G * k, 0, 255);
            p[i * 4] = (byte)Math.Clamp(b * 255 * (1 - k) + c.B * k, 0, 255);

        }
    }

    private static readonly Rgb[] Blooms = [Rg(244, 214, 40), Rg(238, 238, 226), Rg(150, 92, 204), Rg(226, 112, 150), Rg(222, 84, 44), Rg(110, 150, 240)];

    private static void Blades(Canvas c, Rgb[] ramp, int per, double lo, double hi, double alpha)
    {
        c.Scatter(c.Area / per, (x, y) => c.Stroke(x, y, (5 + c.Random.NextDouble() * 8) * c.Scale, -90 + c.Gauss() * 24, Ramp(ramp, c.Range(lo, hi)), alpha));
    }

    private static void Flowers(Canvas c, int per, Rgb[]? palette = null)
    {
        palette ??= Blooms; var big = c.Scale > 1 ? 2 : 1;
        c.Scatter(c.Area / per, (x, y) =>
        {
            var bloom = palette[c.Next(palette.Length)];
            c.Stroke(x, y + 2, 3 * c.Scale, -90, Rg(60, 110, 24), 0.9);
            for (var dx = 0; dx <= big; dx++) for (var dy = 0; dy <= big; dy++) c.Put((int)x + dx, (int)y + dy, bloom, 1);
        });
    }

    private static void Weeds(Canvas c, int per) =>
        c.Scatter(c.Area / per, (x, y) => c.Stroke(x, y, (4 + c.Random.NextDouble() * 5) * c.Scale, -90 + c.Gauss() * 50, Rg(34, 78, 18), 0.8, 2));

    private static void DeadGrass(Canvas c, int per) =>
        c.Scatter(c.Area / per, (x, y) => c.Stroke(x, y, (5 + c.Random.NextDouble() * 7) * c.Scale, -90 + c.Gauss() * 30, Rg(166 + c.Next(30), 144 + c.Next(20), 66), 0.7));

    private static void Grain(Canvas c, int per) =>
        c.Scatter(c.Area / per, (x, y) =>
        {
            c.Stroke(x, y, (10 + c.Random.NextDouble() * 6) * c.Scale, -90 + c.Gauss() * 8, Rg(190, 168, 62), 0.85);
            c.Put((int)x, (int)(y - 11 * c.Scale), Rg(226, 190, 70), 1); c.Put((int)x, (int)(y - 12 * c.Scale), Rg(226, 190, 70), 1);
        });

    private static void Shrubs(Canvas c, int per, Rgb dark, Rgb light) =>
        c.Scatter(c.Area / per, (x, y) =>
        {
            var r = c.Range(9, 15) * c.Scale;
            c.Blob(x + 2 * c.Scale, y + 3 * c.Scale, r, Rg(14, 30, 8), 0.5);              // its shadow
            c.Blob(x, y, r, dark, 0.95, 0.35);
            for (var k = 0; k < 14; k++) c.Blob(x + c.Gauss() * r * 0.4, y - r * 0.2 + c.Gauss() * r * 0.35, c.Range(1.2, 2.4) * c.Scale, light, 0.7);
        });

    private static void ThornBushes(Canvas c, int per) =>
        c.Scatter(c.Area / per, (x, y) =>
        {
            c.Blob(x, y, 6 * c.Scale, Rg(40, 40, 18), 0.9, 0.3);
            for (var k = 0; k < 11; k++) c.Stroke(x, y, c.Range(5, 9) * c.Scale, c.Range(0, 360), Rg(76, 62, 30), 0.9, 1, 0.2);
            for (var k = 0; k < 4; k++) c.Put((int)(x + c.Gauss() * 4 * c.Scale), (int)(y + c.Gauss() * 4 * c.Scale), Rg(150, 30, 40), 1);
        });

    private static void Vines(Canvas c, int per, Rgb line, Rgb leaf) =>
        c.Scatter(c.Area / per, (x, y) => c.Curve(x, y, c.Range(46, 90) * c.Scale, c.Range(0, 360), line, leaf, 0.85, 8));

    internal static byte[] Paint(Ground kind, byte[] bgra, int w, int h, uint seed)
    {
        var c = new Canvas((byte[])bgra.Clone(), w, new Random((int)(seed ^ (uint)kind * 7919)));
        switch (kind)
        {
            case Ground.Meadow:
                Recolour(c, Lush, 1.7, 0.8, 0.3);
                Blades(c, Lush, 14, 0.25, 1, 0.55);
                Weeds(c, 9000); DeadGrass(c, 2600); Grain(c, 9000); Flowers(c, 2300);
                Shrubs(c, 60000, Rg(30, 66, 14), Rg(86, 134, 40)); ThornBushes(c, 90000); Vines(c, 70000, Rg(40, 90, 25), Rg(70, 130, 40));
                break;
            case Ground.DryMeadow:
                Recolour(c, Dry, 2.0, 0.75, 0.35);
                Blades(c, Dry, 14, 0.3, 1, 0.55);
                DeadGrass(c, 900); Grain(c, 3000); Weeds(c, 11000); Flowers(c, 3500);
                Shrubs(c, 80000, Rg(58, 70, 22), Rg(110, 124, 46)); ThornBushes(c, 70000); Vines(c, 90000, Rg(70, 84, 30), Rg(100, 120, 40));
                break;
            case Ground.Dirt:     // the cliff and dirt layer under many grasses: its own colour kept, tufts and flowers only
                Recolour(c, Gold, 1.0, 0.3, 0.3);
                Blades(c, Dry, 40, 0.3, 1, 0.45);
                DeadGrass(c, 3000); Weeds(c, 20000); Flowers(c, 9000); Grain(c, 16000);
                ThornBushes(c, 80000);
                break;
            case Ground.Steppe:   // Whisper-Reed, Copper-Mane, Slick-Blade, Ember-Tuft
                Recolour(c, Gold, 1.6, 0.5, 0.5);
                Blades(c, Gold, 14, 0.3, 1, 0.55);
                DeadGrass(c, 1500); Grain(c, 5000); Flowers(c, 5000); Weeds(c, 14000);
                c.Scatter(c.Area / 6000, (x, y) => c.Stroke(x, y, c.Range(16, 28) * c.Scale, -90 + c.Gauss() * 6, Rg(214, 200, 150), 0.75));               // Whisper-Reed: tall, pale, hollow
                c.Scatter(c.Area / 14000, (x, y) => { var a = c.Range(-100, -80); for (var k = 0; k < 7; k++) c.Stroke(x + k * 2, y + Math.Sin(k) * 2, c.Range(8, 13) * c.Scale, a + k * 3, Rg(198 + c.Next(20), 112 + c.Next(20), 36), 0.8); });   // Copper-Mane: metallic orange waves
                c.Scatter(c.Area / 20000, (x, y) => { c.Stroke(x, y, 9 * c.Scale, -90 + c.Gauss() * 10, Rg(40, 92, 40), 0.9, 2); c.Put((int)x, (int)(y - 6 * c.Scale), Rg(245, 250, 240), 0.9); });   // Slick-Blade: oiled, glinting
                c.Scatter(c.Area / 40000, (x, y) => { c.Blob(x, y, 5 * c.Scale, Rg(38, 38, 40), 0.9, 0.2); for (var k = 0; k < 3; k++) c.Put((int)(x + c.Gauss() * 3), (int)(y + 3 * c.Scale), Rg(240, 70, 30), 1); });   // Ember-Tuft: charcoal with a red glow at the root
                Shrubs(c, 90000, Rg(70, 84, 30), Rg(120, 130, 50)); ThornBushes(c, 60000);
                break;
            case Ground.Forest:   // Lantern-Sedge, Shadow-Moss, Gloom-Fescue
                Recolour(c, Shade, 2.2, 0.8, 0.4);
                Blades(c, Shade, 12, 0.25, 1, 0.55);
                Weeds(c, 5000); Flowers(c, 6000, [Rg(240, 240, 235), Rg(150, 92, 204), Rg(110, 150, 240)]);
                c.Scatter(c.Area / 2500, (x, y) => { c.Blob(x, y, 2 * c.Scale, Rg(60, 130, 255), 0.45); c.Put((int)x, (int)y, Rg(150, 220, 255), 1); });   // Lantern-Sedge: blue-tipped
                c.Scatter(c.Area / 30000, (x, y) => c.Patch(x, y, c.Range(14, 30) * c.Scale, Rg(8, 10, 8), 0.8));                       // Shadow-Moss: black velvet
                c.Scatter(c.Area / 12000, (x, y) => c.Stroke(x, y, c.Range(5, 9) * c.Scale, -90 + c.Gauss() * 20, Rg(205, 220, 195), 0.6));  // Gloom-Fescue: pale, translucent
                Vines(c, 30000, Rg(34, 70, 22), Rg(56, 110, 34)); Shrubs(c, 50000, Rg(20, 48, 14), Rg(60, 104, 36)); ThornBushes(c, 120000);
                break;
            case Ground.Gloom:
                Recolour(c, Shade, 3.2, 0.85, 0.5);
                Blades(c, Shade, 12, 0.2, 0.9, 0.5);
                c.Scatter(c.Area / 20000, (x, y) => c.Patch(x, y, c.Range(14, 34) * c.Scale, Rg(6, 8, 6), 0.85));
                c.Scatter(c.Area / 2000, (x, y) => { c.Blob(x, y, 2 * c.Scale, Rg(60, 130, 255), 0.4); c.Put((int)x, (int)y, Rg(150, 220, 255), 1); });
                c.Scatter(c.Area / 9000, (x, y) => c.Stroke(x, y, c.Range(5, 9) * c.Scale, -90 + c.Gauss() * 20, Rg(205, 220, 195), 0.6));
                Vines(c, 24000, Rg(28, 56, 20), Rg(46, 90, 30)); Weeds(c, 4000);
                break;
            case Ground.Swamp:    // Leech-Grass, Cradle-Rush, Mire-Tangle
                Recolour(c, Bog, 2.4, 0.8, 0.5);
                Blades(c, Bog, 12, 0.25, 1, 0.55);
                c.Scatter(c.Area / 6000, (x, y) => { c.Stroke(x, y, c.Range(8, 14) * c.Scale, -90 + c.Gauss() * 15, Rg(34, 70, 30), 0.9); c.Put((int)x, (int)(y - 4 * c.Scale), Rg(170, 30, 40), 1); });     // Leech-Grass: serrated reed, blood-red specks
                c.Scatter(c.Area / 8000, (x, y) => c.Stroke(x, y, c.Range(14, 26) * c.Scale, c.Gauss() * 12, Rg(150, 132, 84), 0.8, 2));                                                        // Cradle-Rush: woven mats
                Vines(c, 18000, Rg(60, 80, 30), Rg(84, 110, 40));                                                                                                                              // Mire-Tangle
                Weeds(c, 7000); Flowers(c, 9000, [Rg(238, 238, 226), Rg(226, 112, 150)]);
                break;
            case Ground.Highland: // Iron-Bristle (needles from cracked stone), Glass-Stalk (translucent, on the cold blue-grey stone)
                {
                    var stats = ListMean(c);
                    c.Scatter(c.Area / 9000, (x, y) => { for (var k = 0; k < 8; k++) c.Stroke(x + c.Gauss() * 3 * c.Scale, y + c.Gauss() * 2 * c.Scale, c.Range(4, 8) * c.Scale, -90 + c.Gauss() * 30, Rg(150, 156, 162), 0.8); });
                    if (stats.B >= stats.R)
                        c.Scatter(c.Area / 12000, (x, y) => c.Stroke(x, y, c.Range(6, 11) * c.Scale, -90 + c.Gauss() * 15, Rg(190, 235, 240), 0.5));
                    c.Scatter(c.Area / 30000, (x, y) => c.Blob(x, y, c.Range(5, 9) * c.Scale, Rg(70, 96, 40), 0.7));   // tufts in the crevices
                    break;
                }
            case Ground.Frost:    // Frost-Braid
                c.Scatter(c.Area / 16000, (x, y) => { for (var s = 0; s < 14 * c.Scale; s++) { c.Put((int)(x + Math.Sin(s * 0.9) * 1.5), (int)(y - s), Rg(226, 236, 248), 0.8); c.Put((int)(x + Math.Sin(s * 0.9 + 3.14) * 1.5), (int)(y - s), Rg(190, 210, 235), 0.8); } });
                c.Scatter(c.Area / 9000, (x, y) => c.Put((int)x, (int)y, Rg(255, 255, 255), 1));
                break;
            case Ground.Anomaly:  // Mirror-Blade and Chrono-Wheat
                c.Scatter(c.Area / 7000, (x, y) => { c.Stroke(x, y, c.Range(5, 10) * c.Scale, -90 + c.Gauss() * 25, Rg(228, 228, 255), 0.85, 2); c.Put((int)x, (int)y, Rg(255, 255, 255), 1); });
                c.Scatter(c.Area / 9000, (x, y) => { c.Stroke(x, y, c.Range(9, 15) * c.Scale, -90 + c.Gauss() * 8, Rg(222, 184, 60), 0.85); c.Put((int)x, (int)(y - 10 * c.Scale), Rg(240, 206, 80), 1); });
                break;
        }
        return c.Pixels;
    }

    private static (double R, double G, double B) ListMean(Canvas c)
    {
        double r = 0, g = 0, b = 0; var n = c.Area;
        for (var i = 0; i < n; i += 7) { b += c.Pixels[i * 4]; g += c.Pixels[i * 4 + 1]; r += c.Pixels[i * 4 + 2]; }
        var k = (n + 6) / 7; return (r / k, g / k, b / k);
    }

    /// <summary>Half size, box filter (BGRA).</summary>
    internal static byte[] Half(byte[] src, int w, int h)
    {
        var nw = w / 2; var nh = h / 2; var d = new byte[nw * nh * 4];
        for (var y = 0; y < nh; y++) for (var x = 0; x < nw; x++) for (var c = 0; c < 4; c++)
            d[(y * nw + x) * 4 + c] = (byte)((src[(2 * y * w + 2 * x) * 4 + c] + src[(2 * y * w + 2 * x + 1) * 4 + c] + src[((2 * y + 1) * w + 2 * x) * 4 + c] + src[((2 * y + 1) * w + 2 * x + 1) * 4 + c] + 2) / 4);
        return d;
    }
}
