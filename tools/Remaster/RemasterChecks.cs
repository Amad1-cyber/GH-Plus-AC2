using AC2RE.Definitions;
using PixelFormat = AC2RE.Definitions.PixelFormat;

namespace MODAC2.Remaster;

internal static class RemasterChecks
{
    internal static void Run()
    {
        foreach (var format in new[] { PixelFormat.DXT1, PixelFormat.DXT3, PixelFormat.DXT5, PixelFormat.R8G8B8, PixelFormat.A8R8G8B8, PixelFormat.X8R8G8B8 })
        {
            const int size = 8;
            var pixels = new byte[size * size * 4];
            for (var y = 0; y < size; y++) for (var x = 0; x < size; x++)
            {
                var at = (y * size + x) * 4;
                pixels[at] = 51; pixels[at + 1] = 170; pixels[at + 2] = 221;
                pixels[at + 3] = (byte)(x < 4 ? 0 : 255);
            }
            var payload = TextureUpscale.Encode(pixels, size, size, format);
            byte[] Record(uint id, int width, int height, byte[] data)
            {
                var raw = new byte[24 + data.Length];
                foreach (var (at, value) in new[] { (0, id), (4, 0u), (8, (uint)width), (12, (uint)height), (16, (uint)format), (20, (uint)data.Length) })
                    BitConverter.GetBytes(value).CopyTo(raw, at);
                data.CopyTo(raw, 24); return raw;
            }
            using var reader = new AC2Reader(new MemoryStream(Record(0x41000001, size, size, payload)));
            var surface = new RenderSurface(reader);
            using var decoded = TextureClarity.Preview(surface, surface.sourceData);
            var colour = decoded.GetPixel(6, 2);
            if (Math.Abs(colour.R - 221) > 10 || Math.Abs(colour.G - 170) > 10 || Math.Abs(colour.B - 51) > 10)
                throw new InvalidDataException($"{format}: RGB channels or block colour failed round-trip.");
            if (format is PixelFormat.DXT1 or PixelFormat.DXT3 or PixelFormat.DXT5 or PixelFormat.A8R8G8B8)
                if (decoded.GetPixel(1, 2).A != 0 || decoded.GetPixel(6, 2).A != 255)
                    throw new InvalidDataException($"{format}: transparent/opaque silhouette failed round-trip.");
            var enlarged = TextureUpscale.Build(surface, 0x41080000);
            using var expandedReader = new AC2Reader(new MemoryStream(enlarged)); var expanded = new RenderSurface(expandedReader);
            using var preview = TextureClarity.Preview(expanded, expanded.sourceData);
            if (expanded.did.id != 0x41080000 || expanded.width != 16 || expanded.height != 16 || expanded.pixelFormat != format || expandedReader.BaseStream.Position != enlarged.Length)
                throw new InvalidDataException($"{format}: native 2x surface header/payload failed.");
            if (format is PixelFormat.DXT1 or PixelFormat.DXT3 or PixelFormat.DXT5 or PixelFormat.A8R8G8B8)
                if (preview.GetPixel(1, 4).A != 0 || preview.GetPixel(13, 4).A != 255)
                    throw new InvalidDataException($"{format}: upscaling lost silhouette transparency.");
            Console.WriteLine($"PASS {format}: RGB, alpha, 2x dimensions, native identity and payload boundaries.");
        }
        LargeAddressCheck();
        Grade3Checks();
        Grade4Checks();
        Grade6Checks();
        HeadgearChecks();
        DaylightChecks();
        WeatherChecks();
        ModelGrade8Checks();
        Grade10Checks();
        FrillDistanceChecks();
        TerrainChecks();
    }

    /// <summary>The grass distance (FrillDistance.cs) on a made-up program with the 2002 client's sections at the same addresses.</summary>
    private static void FrillDistanceChecks()
    {
        var folder = Path.Combine(Path.GetTempPath(), "remaster-frill-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var image = new byte[0x10400];
            image[0] = (byte)'M'; image[1] = (byte)'Z';
            const int pe = 0x80;
            BitConverter.GetBytes(pe).CopyTo(image, 0x3C);
            BitConverter.GetBytes(0x00004550u).CopyTo(image, pe);
            BitConverter.GetBytes((ushort)2).CopyTo(image, pe + 6);          // two sections
            BitConverter.GetBytes((ushort)0xE0).CopyTo(image, pe + 20);      // a PE32 optional header
            BitConverter.GetBytes(0x400000u).CopyTo(image, pe + 24 + 28);    // the image base
            BitConverter.GetBytes(0x12345u).CopyTo(image, pe + 24 + 64);     // a checksum to recompute
            void Section(int index, uint rva, uint size, uint raw)
            {
                var at = pe + 24 + 0xE0 + index * 40;
                BitConverter.GetBytes(size).CopyTo(image, at + 8); BitConverter.GetBytes(rva).CopyTo(image, at + 12);
                BitConverter.GetBytes(size).CopyTo(image, at + 16); BitConverter.GetBytes(raw).CopyTo(image, at + 20);
            }
            Section(0, 0x11B000, 0xF000, 0x400);   // code: 0x51B730, 0x5286FA and 0x529EBC
            Section(1, 0x556000, 0x1000, 0xF400);  // constants: 0x956964
            new byte[] { 0xBE, 0x02, 0x00, 0x00, 0x00 }.CopyTo(image, 0xB30);
            new byte[] { 0x75, 0x0E }.CopyTo(image, 0xDAFA);
            new byte[] { 0x75, 0x06 }.CopyTo(image, 0xF2BC);
            BitConverter.GetBytes(0.65f).CopyTo(image, 0xFD64);
            var exe = Path.Combine(folder, "ac2client.exe");
            File.WriteAllBytes(exe, image);
            if (FrillDistance.Of(folder) != FrillDistance.State.Retail || !FrillDistance.Apply(folder) || FrillDistance.Apply(folder) ||
                FrillDistance.Of(folder) != FrillDistance.State.Extended)
                throw new InvalidDataException("Grass distance: not changed once and only once.");
            var after = File.ReadAllBytes(exe);
            if (after[0xB31] != FrillDistance.HighLevel || after[0xDAFA] != 0x74 || after[0xF2BC] != 0x74 || BitConverter.ToSingle(after, 0xFD64) != FrillDistance.Factor ||
                BitConverter.ToUInt32(after, pe + 24 + 64) != LargeAddress.Checksum(after, pe + 24 + 64))
                throw new InvalidDataException("Grass distance: the six bytes or the header checksum are not as they should be.");
            var changed = 0;
            for (var i = 0; i < image.Length; i++) if (image[i] != after[i] && (i < pe + 24 + 64 || i >= pe + 24 + 68)) changed++;
            if (changed != 7) throw new InvalidDataException($"Grass distance: {changed} bytes changed besides the checksum, not 7.");
            if (!FrillDistance.Restore(folder) || FrillDistance.Of(folder) != FrillDistance.State.Retail || BitConverter.ToSingle(File.ReadAllBytes(exe), 0xFD64) != 0.65f)
                throw new InvalidDataException("Grass distance: the 2002 radius did not come back.");
            image[0xF2BC] = 0x90; File.WriteAllBytes(exe, image);
            if (FrillDistance.Apply(folder) || FrillDistance.Of(folder) != FrillDistance.State.Unknown || !File.ReadAllBytes(exe).SequenceEqual(image))
                throw new InvalidDataException("Grass distance: a program that is not the 2002 client was changed.");
            Console.WriteLine($"PASS Grade 10 grass distance: High's level {FrillDistance.HighLevel} and {FrillDistance.Factor:0}x the radius (7 bytes), once, checksum recomputed, restorable, and another program left alone.");
        }
        finally { Directory.Delete(folder, true); }
    }

    private static void Grade10Checks()
    {
        const int size = 128;
        // Any old grass (a dark quadrant and yellow flower dots in it): the stock grass does not take its spots (4 December, "green dark
        // spots", "yellow spots, remove these"), and it is the photograph's detail, not an even colour (1.0.1, your "dull grass lands").
        var grass = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var at = (y * size + x) * 4;
                var shade = x < size / 2 && y < size / 2 ? 26 : 110;
                grass[at] = (byte)(shade / 3); grass[at + 1] = (byte)(shade + (x + y) % 7); grass[at + 2] = (byte)(shade * 2 / 3); grass[at + 3] = 255;
            }
        for (var dot = 0; dot < 40; dot++)
        {
            var at = (((dot * 37) % size) * size + (dot * 53) % size) * 4;
            grass[at] = 57; grass[at + 1] = 210; grass[at + 2] = 242;
        }
        var stock = Meadow.PaintStock(Meadow.Ground.Meadow, grass, size);
        static (int Spread, bool Yellow, double B, double G, double R) Look(byte[] bgra)
        {
            int low = 255, high = 0; var yellow = false; double b = 0, g = 0, r = 0;
            for (var at = 0; at < bgra.Length; at += 4)
            {
                low = Math.Min(low, bgra[at + 1]); high = Math.Max(high, bgra[at + 1]);
                yellow |= bgra[at + 2] * 100 > bgra[at + 1] * 85; // red near green: yellow
                b += bgra[at]; g += bgra[at + 1]; r += bgra[at + 2];
            }
            var n = bgra.Length / 4.0;
            return (high - low, yellow, b / n, g / n, r / n);
        }
        var near = Look(stock);
        if (stock.Length != Meadow.StockSize * Meadow.StockSize * 4 || stock.Where((_, index) => index % 4 == 3).Any(value => value != 255) || near.Yellow ||
            near.Spread < 40 || Math.Abs(near.G - 110) > 8 || Math.Abs(near.R - 80) > 8 || Math.Abs(near.B - 24) > 8 ||
            !stock.SequenceEqual(Meadow.PaintStock(Meadow.Ground.Meadow, grass, size)))
            throw new InvalidDataException($"Grade 10's stock grass is not {Meadow.StockSize} px, opaque, without yellow, with the blades' detail on their green " +
                                           $"(green spread {near.Spread}, mean {near.R:0}/{near.G:0}/{near.B:0}, yellow {near.Yellow}) and deterministic.");

        // Seen from afar (a 32-pixel mip in the game's own DXT1): no patches or spots.
        const int mipSize = 32;
        var mip = stock; var width = Meadow.StockSize;
        while (width > mipSize) { mip = Meadow.Half(mip, width, width); width /= 2; }
        var compressed = TextureUpscale.Encode(mip, mipSize, mipSize, PixelFormat.DXT1);
        var record = new byte[24 + compressed.Length];
        foreach (var (offset, value) in new[] { (0, 0x41240000u), (8, (uint)mipSize), (12, (uint)mipSize), (16, (uint)PixelFormat.DXT1), (20, (uint)compressed.Length) })
            BitConverter.GetBytes(value).CopyTo(record, offset);
        compressed.CopyTo(record, 24);
        using var input = new AC2Reader(new MemoryStream(record));
        var far = Look(TextureUpscale.Pixels(new RenderSurface(input)));
        if (far.Yellow || far.Spread > 32) throw new InvalidDataException($"Grade 10's distant stock grass (32 px, DXT1) shows spots (green spread {far.Spread}, yellow {far.Yellow}).");

        // The highland rock: the rock photograph on the region's own rock colour.
        var slate = new byte[size * size * 4];
        for (var at = 0; at < slate.Length; at += 4) { slate[at] = 90; slate[at + 1] = 80; slate[at + 2] = 70; slate[at + 3] = 255; }
        var rock = Look(Meadow.PaintStock(Meadow.Ground.Highland, slate, size));
        if (Math.Abs(rock.B - 90) > 6 || Math.Abs(rock.G - 80) > 6 || Math.Abs(rock.R - 70) > 6 || rock.Spread < 40)
            throw new InvalidDataException($"Grade 10's stock rock is not the region's colour with the photograph's detail (mean {rock.R:0}/{rock.G:0}/{rock.B:0}, spread {rock.Spread}).");
        Console.WriteLine($"PASS Grade 10: stock grass {Meadow.StockSize} px with the blades' detail on their green (spread {near.Spread}, mean {near.R:0}/{near.G:0}/{near.B:0}), " +
                          $"no yellow, opaque, deterministic, no spots from afar (spread {far.Spread}); stock rock on the region's colour (spread {rock.Spread}).");
    }

    /// <summary>
    /// Grade 8 models, on meshes built here in the portal's own layout: a sphere (smooth: every triangle becomes four, the old vertices stay byte for
    /// byte, each new point lies on the curve between its ends and the bounds hold it), a cube and a flat grid (hard or flat: left as they are), a
    /// helmet (left alone) and a skinned sphere (its bone and weight carried to the new points).
    /// </summary>
    private static void ModelGrade8Checks()
    {
        var (spherePoints, sphereTriangles) = Sphere(2);
        var sphere = TestMesh(0x12, MeshType.UpperBody, spherePoints.Select(p => (p, p)).ToList(), sphereTriangles, null);
        var cut = ModelGrade8.Subdivide(sphere, out var reason, out var report) ?? throw new InvalidDataException($"Grade 8: a smooth sphere was left alone ({reason}).");
        var edges = sphereTriangles.Chunk(3).SelectMany(t => new[] { (t[0], t[1]), (t[1], t[2]), (t[2], t[0]) }).Select(e => (Math.Min(e.Item1, e.Item2), Math.Max(e.Item1, e.Item2))).ToHashSet().Count;
        using var read = new AC2Reader(new MemoryStream(cut)); read.ReadDataId();
        var parsed = new CStaticMesh(read);
        var size = (int)parsed.vertexArray.vertexFormat.vertexSize; var data = parsed.vertexArray.vertexData; var count = data.Length / size;
        var indices = parsed.geometry.degrades[0].materials.SelectMany(m => m.indices).ToList();
        if (count != spherePoints.Count + edges || indices.Count != sphereTriangles.Length * 4 || indices.Any(i => i >= count) || report.Edges != edges)
            throw new InvalidDataException($"Grade 8: the sphere has {count} vertices and {indices.Count / 3} triangles (wanted {spherePoints.Count + edges} and {sphereTriangles.Length / 3 * 4}).");
        if (!data.AsSpan(0, spherePoints.Count * size).SequenceEqual(sphere.AsSpan(24, spherePoints.Count * size)))
            throw new InvalidDataException("Grade 8: an old vertex was changed.");
        var lifted = 0;
        for (var v = spherePoints.Count; v < count; v++)
        {
            var p = new System.Numerics.Vector3(BitConverter.ToSingle(data, v * size), BitConverter.ToSingle(data, v * size + 4), BitConverter.ToSingle(data, v * size + 8));
            var n = new System.Numerics.Vector3(BitConverter.ToSingle(data, v * size + 12), BitConverter.ToSingle(data, v * size + 16), BitConverter.ToSingle(data, v * size + 20));
            if (!float.IsFinite(p.X + p.Y + p.Z) || MathF.Abs(n.Length() - 1) > 1e-3f || p.Length() > 1.0001f) throw new InvalidDataException($"Grade 8: new vertex {v} is off the sphere or has no unit normal.");
            if (p.Length() > .995f) lifted++; // the chord's middle lies at 0.98 to 0.986 of the radius; a lifted point is near 1
        }
        if (lifted < edges / 2 || report.Lifted < edges / 2) throw new InvalidDataException($"Grade 8: only {lifted} of {edges} new points were lifted onto the sphere.");
        for (var v = spherePoints.Count; v < count; v++) // a lifted point may rise above the chord's middle, never outside the stored bounding sphere
            if (System.Numerics.Vector3.Distance(new(BitConverter.ToSingle(data, v * size), BitConverter.ToSingle(data, v * size + 4), BitConverter.ToSingle(data, v * size + 8)), parsed.boundingSphere.center) > parsed.boundingSphere.radius + 1e-5f)
                throw new InvalidDataException("Grade 8: the bounding sphere does not hold a lifted point.");
        foreach (var (name, points, triangles) in new[] { ("a cube", Cube().Item1, Cube().Item2), ("a flat grid", Grid().Item1, Grid().Item2) })
            if (ModelGrade8.Subdivide(TestMesh(0x12, MeshType.UpperBody, points, triangles, null), out reason, out _) is not null || reason != "flat")
                throw new InvalidDataException($"Grade 8: {name} was cut ({reason}) though it has no curve to round.");
        if (ModelGrade8.Subdivide(TestMesh(0x12, MeshType.Helmet, spherePoints.Select(p => (p, p)).ToList(), sphereTriangles, null), out reason, out _) is not null || reason != "helmet")
            throw new InvalidDataException("Grade 8: a helmet was cut.");
        var skinned = ModelGrade8.Subdivide(TestMesh(0x10012, MeshType.UpperBody, spherePoints.Select(p => (p, p)).ToList(), sphereTriangles, 3), out reason, out _) ?? throw new InvalidDataException($"Grade 8: a skinned sphere was left alone ({reason}).");
        using var skinRead = new AC2Reader(new MemoryStream(skinned)); skinRead.ReadDataId();
        var skin = new CStaticMesh(skinRead); var skinFormat = skin.vertexArray.vertexFormat; var skinData = skin.vertexArray.vertexData;
        for (var v = 0; v < skinData.Length / (int)skinFormat.vertexSize; v++)
            if (skinData[v * (int)skinFormat.vertexSize + (int)skinFormat.offsetMatrices] != 3 || BitConverter.ToSingle(skinData, v * (int)skinFormat.vertexSize + (int)skinFormat.offsetMatrixWeights) != 1f)
                throw new InvalidDataException($"Grade 8: skinned vertex {v} lost its bone or weight.");
        Console.WriteLine($"PASS Grade 8 models: a sphere's {sphereTriangles.Length / 3} triangles became {indices.Count / 3} with {edges} new points ({report.Lifted} lifted, old vertices untouched, bounds hold them); a cube, a flat grid and a helmet are left alone; a skinned sphere keeps its bone and weight.");
    }

    /// <summary>An octahedron cut <paramref name="levels"/> times (every triangle into four) and pushed onto the unit sphere.</summary>
    private static (List<System.Numerics.Vector3>, int[]) Sphere(int levels)
    {
        var points = new List<System.Numerics.Vector3> { new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1) };
        var triangles = new List<int>();
        foreach (var (a, b, c) in new[] { (0, 2, 4), (2, 1, 4), (1, 3, 4), (3, 0, 4), (2, 0, 5), (1, 2, 5), (3, 1, 5), (0, 3, 5) }) triangles.AddRange([a, b, c]);
        for (var level = 0; level < levels; level++)
        {
            var middles = new Dictionary<(int, int), int>(); var next = new List<int>();
            int Middle(int a, int b)
            {
                var key = (Math.Min(a, b), Math.Max(a, b));
                if (!middles.TryGetValue(key, out var at)) { points.Add(System.Numerics.Vector3.Normalize(points[a] + points[b])); middles[key] = at = points.Count - 1; }
                return at;
            }
            foreach (var t in triangles.Chunk(3))
            {
                int ab = Middle(t[0], t[1]), bc = Middle(t[1], t[2]), ca = Middle(t[2], t[0]);
                next.AddRange([t[0], ab, ca, ab, t[1], bc, ca, bc, t[2], ab, bc, ca]);
            }
            triangles = next;
        }
        return (points, [.. triangles]);
    }

    /// <summary>A unit cube with each face's own four vertices and normals: every edge a hard corner.</summary>
    private static (List<(System.Numerics.Vector3, System.Numerics.Vector3)>, int[]) Cube()
    {
        var vertices = new List<(System.Numerics.Vector3, System.Numerics.Vector3)>(); var triangles = new List<int>();
        foreach (var (normal, u, v) in new[] { (System.Numerics.Vector3.UnitX, System.Numerics.Vector3.UnitY, System.Numerics.Vector3.UnitZ), (-System.Numerics.Vector3.UnitX, System.Numerics.Vector3.UnitZ, System.Numerics.Vector3.UnitY),
                     (System.Numerics.Vector3.UnitY, System.Numerics.Vector3.UnitZ, System.Numerics.Vector3.UnitX), (-System.Numerics.Vector3.UnitY, System.Numerics.Vector3.UnitX, System.Numerics.Vector3.UnitZ),
                     (System.Numerics.Vector3.UnitZ, System.Numerics.Vector3.UnitX, System.Numerics.Vector3.UnitY), (-System.Numerics.Vector3.UnitZ, System.Numerics.Vector3.UnitY, System.Numerics.Vector3.UnitX) })
        {
            var first = vertices.Count;
            foreach (var (s, t) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) }) vertices.Add((normal + u * s + v * t, normal));
            triangles.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        }
        return (vertices, [.. triangles]);
    }

    /// <summary>A flat 4 by 4 grid with every normal up: nothing to round.</summary>
    private static (List<(System.Numerics.Vector3, System.Numerics.Vector3)>, int[]) Grid()
    {
        var vertices = new List<(System.Numerics.Vector3, System.Numerics.Vector3)>(); var triangles = new List<int>();
        for (var y = 0; y <= 4; y++) for (var x = 0; x <= 4; x++) vertices.Add((new System.Numerics.Vector3(x, y, 0), System.Numerics.Vector3.UnitZ));
        for (var y = 0; y < 4; y++) for (var x = 0; x < 4; x++) { var a = y * 5 + x; triangles.AddRange([a, a + 1, a + 6, a, a + 6, a + 5]); }
        return (vertices, [.. triangles]);
    }

    /// <summary>A mesh record as the portal holds them: one material, one detail level of one fragment; <paramref name="bone"/> makes it a one-bone skinned format (0x10012).</summary>
    private static byte[] TestMesh(uint format, MeshType type, List<(System.Numerics.Vector3 Position, System.Numerics.Vector3 Normal)> vertices, int[] triangles, int? bone)
    {
        var padded = triangles.Length % 2 == 0 ? triangles : [.. triangles, triangles[^3], triangles[^2], triangles[^1]]; // (an even index count keeps the u16 list word-aligned)
        var min = vertices.Select(v => v.Position).Aggregate(System.Numerics.Vector3.Min); var max = vertices.Select(v => v.Position).Aggregate(System.Numerics.Vector3.Max);
        var centre = (min + max) / 2; var radius = vertices.Max(v => System.Numerics.Vector3.Distance(centre, v.Position));
        return HollowCrown.Pack(w =>
        {
            w.Write(0x06FFFF01u); w.Write((uint)type); w.Write(1); w.Write(0x31000036u); w.Write(format); w.Write(vertices.Count);
            foreach (var (position, normal) in vertices)
            {
                HollowCrown.Vector(w, position); HollowCrown.Vector(w, normal);
                if (bone is { } b) { w.Write((byte)b); w.Write(1f); }
            }
            while (w.BaseStream.Position % 4 != 0) w.Write((byte)0);
            HollowCrown.Vector(w, min); HollowCrown.Vector(w, max); HollowCrown.Vector(w, centre); w.Write(radius);
            w.Write(1); w.Write((uint)DegradeType.NORMAL); w.Write(7); w.Write(1);
            w.Write(0); w.Write(padded.Length);
            foreach (var index in padded) w.Write((ushort)index);
            while (w.BaseStream.Position % 4 != 0) w.Write((byte)0);
            w.Write(0u); w.Write(0u); w.Write(0u);
        });
    }

    /// <summary>
    /// Armor-Ethics daylight: a 2002 sky hour (0.5 direct, 0.5 ambient) by full day gives ambient three quarters and by night little more
    /// than its half, each hour's total kept to the bit; nothing else in the record changes, and a second pass changes nothing.
    /// </summary>
    private static void DaylightChecks()
    {
        var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write(2u); w.Write(0x1A000000u); w.Write(2u);
            foreach (var (time, grey) in new[] { (0f, (byte)51), (.5f, (byte)255) })
            {
                w.Write(time); w.Write(30f); w.Write(400f); w.Write(.5f); w.Write([grey, grey, grey, (byte)255]);
                w.Write(.5f); w.Write(90f); w.Write(55f); w.Write([(byte)200, (byte)210, (byte)220, (byte)255]);
                w.Write(.5f); w.Write([grey, grey, grey, (byte)255]); w.Write([(byte)28, (byte)28, (byte)28, (byte)255]);
                w.Write(0u); w.Write(0f); w.Write(.1f); w.Write(.2f);
            }
            w.Write(0u);
        }
        var raw = stream.ToArray();
        var once = ClimateUpgrade.DaylightRecord(raw);
        using var reader = new AC2Reader(new MemoryStream(once)); var day = new CDayDesc(reader);
        var (night, noon) = (day.hours[0], day.hours[1]);
        if (noon.ambientBrightness != .75f || noon.directBrightness != .25f || MathF.Abs(night.ambientBrightness - .55f) > 1e-6f ||
            night.directBrightness + night.ambientBrightness != 1f || night.fogMaxDist != 400 || noon.directPitch != 55 || noon.rainWindY != .2f)
            throw new InvalidDataException($"Daylight split wrong: night {night.directBrightness}/{night.ambientBrightness}, day {noon.directBrightness}/{noon.ambientBrightness}.");
        if (Enumerable.Range(0, raw.Length).Count(i => raw[i] != once[i]) is 0 or > 16)
            throw new InvalidDataException("Daylight changed more than the hours' brightness.");
        if (!ClimateUpgrade.DaylightRecord(once).SequenceEqual(once)) throw new InvalidDataException("A second daylight pass changed the sky.");
        Console.WriteLine("PASS daylight: shaded sides get 0.75 ambient by full day (0.55 by night), totals kept, nothing else changed, a second pass a no-op.");
    }

    /// <summary>
    /// Armor-Ethics headgear: every shape builds on every body as the native helmets are laid out (16-bit indices, unit normals, each
    /// triangle wound along its normals), and a Tumerok's snout meets no closed face: nothing lies before the face below the brow.
    /// </summary>
    /// <summary>Dynamic weather (0.5.6, Weather.cs): made days change only their weather keyframes, and the sky list round-trips.</summary>
    private static void WeatherChecks()
    {
        float[] times = [0f, .18f, .3f, .45f, .49f, .5f, .6f, .636f, .7f, .8f, .9f, .95f, .99f];
        var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write(2u); w.Write(Weather.ClearDay); w.Write((uint)times.Length);
            foreach (var time in times)
            {
                w.Write(time); w.Write(-50f); w.Write(1500f); w.Write(0f); w.Write([(byte)160, (byte)170, (byte)200, (byte)255]);
                w.Write(.5f); w.Write(90f); w.Write(55f); w.Write([(byte)250, (byte)250, (byte)250, (byte)255]);
                w.Write(.5f); w.Write([(byte)200, (byte)200, (byte)200, (byte)255]); w.Write([(byte)28, (byte)28, (byte)28, (byte)255]);
                w.Write(0u); w.Write(0f); w.Write(0f); w.Write(0f);
            }
            w.Write(0u);
        }
        var clear = stream.ToArray();
        var storm = Weather.MakeDay(clear, Weather.StormDay, Weather.Pattern(Weather.StormDay));
        using (var r = new AC2Reader(new MemoryStream(storm)))
        {
            var day = new CDayDesc(r);
            var noon = day.hours.Single(h => h.beginTime == .5f); var dawn = day.hours.Single(h => h.beginTime == .3f);
            if (day.did.id != Weather.StormDay || noon.rainAmount != 1f || noon.fogMaxDist != 170 || noon.rainWindX != .9f ||
                MathF.Abs(noon.directBrightness - .15f) > 1e-6f || dawn.rainAmount != 0 || dawn.fogMaxDist != 1500 || storm.Length != clear.Length)
                throw new InvalidDataException("Weather: the storm day's noon or dawn keyframe is wrong.");
        }
        var changed = Enumerable.Range(0, clear.Length).Count(i => clear[i] != storm[i]);
        if (changed is 0 or > 6 * 32 + 4) throw new InvalidDataException($"Weather: the storm day changed {changed} bytes.");
        byte[] list;
        using (var l = new MemoryStream())
        using (var w = new BinaryWriter(l))
        {
            w.Write(0u); w.Write(Weather.SkyList); w.Write(0d); w.Write(0d); w.Write(30d); w.Write(30d); w.Write(0x35000000u);
            w.Write(2u); w.Write(Weather.ShowerDay); w.Write(50f); w.Write(Weather.ClearDay); w.Write(50f);
            w.Flush(); list = l.ToArray();
        }
        var weights = new Weather.Weights(40, 20, 15, 15, 10);
        var written = Weather.SkyListRecord(list, weights.Days());
        using (var r = new AC2Reader(new MemoryStream(written)))
        {
            var sky = new CSkyDesc(r);
            if (sky.days.Count != 5 || sky.days.Sum(d => d.frequency) != 100 || sky.gameTimeDid.id != 0x35000000 || sky.maxLightTickSize != 30 ||
                !written.AsSpan(0, 44).SequenceEqual(list.AsSpan(0, 44)))
                throw new InvalidDataException("Weather: the sky list did not keep its header or take the five weighted days.");
        }
        if (!Weather.SkyListRecord(list, Weather.Weights.Original.Days()).SequenceEqual(list))
            throw new InvalidDataException("Weather: the 2002 weights do not give back the 2002 sky list.");
        try { new Weather.Weights(0, 0, 0, 0, 0).Validate(); throw new InvalidOperationException(); }
        catch (InvalidDataException) { }
        catch (InvalidOperationException) { throw new InvalidDataException("Weather: all-zero weights were accepted."); }
        Console.WriteLine($"PASS weather: a storm day changes only its weather keyframes ({changed} bytes; rain 1 and 170 m fog at noon, dawn untouched), the sky list keeps its header and takes five weighted days, and the 2002 weights give back the 2002 list byte for byte.");
    }

    private static void HeadgearChecks()
    {
        var built = 0;
        foreach (var shape in Enum.GetValues<MODAC2.WorldCraft.HeadShape>().Where(s => s != MODAC2.WorldCraft.HeadShape.None))
            foreach (var fit in HollowCrown.Fits)
            {
                var b = Headgear.Build(shape, fit, null);
                var (v, i) = (b.Vertices, b.Indices);
                if (i.Count == 0 || i.Count % 3 != 0 || v.Count > ushort.MaxValue || i.Any(k => k < 0 || k >= v.Count))
                    throw new InvalidDataException($"Headgear {shape} on {fit.Body:X4}: malformed vertex or index lists.");
                if (v.Any(x => MathF.Abs(x.Normal.Length() - 1) > 1e-3f || !float.IsFinite(x.Position.X + x.Position.Y + x.Position.Z)))
                    throw new InvalidDataException($"Headgear {shape} on {fit.Body:X4}: a normal is not unit length.");
                for (var t = 0; t < i.Count; t += 3)
                {
                    var (a, c, d) = (v[i[t]], v[i[t + 1]], v[i[t + 2]]);
                    if (System.Numerics.Vector3.Dot(System.Numerics.Vector3.Cross(c.Position - a.Position, d.Position - a.Position), a.Normal + c.Normal + d.Normal) <= 0)
                        throw new InvalidDataException($"Headgear {shape} on {fit.Body:X4}: triangle {t / 3} is wound against its normals.");
                    if (fit.Body is 0x1004 or 0x2004)
                    {
                        var centre = (a.Position + c.Position + d.Position) / 3;
                        var r = (fit.XRadius + fit.YRadius) / 2;
                        var degrees = MathF.Atan2((centre.Y - fit.Y) / fit.YRadius, centre.X / fit.XRadius) * 180 / MathF.PI;
                        if (MathF.Abs(degrees - 90) < 40 && centre.Z < fit.Z - .2f * r)
                            throw new InvalidDataException($"Headgear {shape} on {fit.Body:X4}: a closed face would meet the snout.");
                    }
                }
                built++;
            }
        Console.WriteLine($"PASS headgear: {built} shapes on six bodies, laid out and wound as the native helmets; Tumerok snouts meet open faces.");
    }

    /// <summary>
    /// Grade 4: a normal map (a bumpy surface's directions) enlarged stays a normal map: every texel unit length, a flat one
    /// still flat, the bumps' slopes kept in their range; it is told from a grey height map, which is enlarged as heights within
    /// its own range; the tiles meet (bump maps repeat); the 2x surface keeps its format through DXT3.
    /// </summary>
    /// <summary>
    /// Grade 6: a 512 px normal map (the size a landscape relief map has) is enlarged to 1024 px in the surface's own format with unit
    /// normals, the 256 px rule still holds for everything else, and every earlier grade's selector label and tooltip is recognised
    /// (and so relabelled), Grade 5's and 6's included.
    /// </summary>
    private static void Grade6Checks()
    {
        const int size = 512;
        var normal = new byte[size * size * 4];
        for (var y = 0; y < size; y++) for (var x = 0; x < size; x++)
        {
            double u = 2 * Math.PI * x / size * 4, v = 2 * Math.PI * y / size * 4;
            var n = System.Numerics.Vector3.Normalize(new((float)(-0.6 * Math.Cos(u) * Math.Cos(v)), (float)(0.6 * Math.Sin(u) * Math.Sin(v)), 1));
            var at = (y * size + x) * 4;
            normal[at] = (byte)Math.Round((n.Z + 1) * 127.5); normal[at + 1] = (byte)Math.Round((n.Y + 1) * 127.5); normal[at + 2] = (byte)Math.Round((n.X + 1) * 127.5); normal[at + 3] = 255;
        }
        var grown = TextureGrade4.Enlarge(normal, size, size, TextureGrade4.BumpKind.Normals);
        if (grown.Length != size * 2 * size * 2 * 4) throw new InvalidDataException("Grade 6: a 512 px relief map did not become 1024 px.");
        double worst = 0;
        for (var i = 0; i < grown.Length / 4; i += 7)
        {
            var n = new System.Numerics.Vector3(grown[i * 4 + 2] / 127.5f - 1, grown[i * 4 + 1] / 127.5f - 1, grown[i * 4] / 127.5f - 1);
            worst = Math.Max(worst, Math.Abs(n.Length() - 1));
        }
        if (worst > 0.02) throw new InvalidDataException($"Grade 6 left a 1024 px normal map off unit length (worst {worst:0.000}).");
        var payload = TextureUpscale.Encode(grown, size * 2, size * 2, PixelFormat.DXT3);
        if (payload.Length != size * 2 * size * 2) throw new InvalidDataException("Grade 6: a 1024 px DXT3 relief map has the wrong size.");
        if (TextureGrade4.LargestSource != 256 || TextureGrade4.LargestLandscapeSource != 512)
            throw new InvalidDataException("Grade 6's relief size limits changed (256 px elsewhere, 512 px for the landscape).");
        foreach (var label in Enumerable.Range(1, Meadow.Grade).Select(grade => $"Remastery Grade {grade}"))
            if (!RemasterOptions.IsGradeLabel(label) || !RemasterOptions.IsGradeTooltip(label + ": The highest setting uses the new textures."))
                throw new InvalidDataException($"The selector label '{label}' would not be relabelled by a later grade.");
        if (RemasterOptions.IsGradeLabel("Texture Detail") || RemasterOptions.IsGradeLabel("Remastery Grade") || RemasterOptions.IsGradeLabel("Remastery Grade 12"))
            throw new InvalidDataException("A label that is not a grade's was taken for one.");
        Console.WriteLine($"PASS Grade 6: 512 px relief to 1024 px with unit normals and a 1 MiB DXT3 payload; size limits 256 / 512 px; grade labels 1–{Meadow.Grade} recognised.");
    }

    private static void Grade4Checks()
    {
        const int size = 32;
        var normal = new byte[size * size * 4]; var height = new byte[size * size * 4]; var flat = new byte[size * size * 4];
        for (var y = 0; y < size; y++) for (var x = 0; x < size; x++)
        {
            // A repeating bump field: h = sin(x)·cos(y), its normal (-dh/dx, -dh/dy, 1) normalised.
            double u = 2 * Math.PI * x / size, v = 2 * Math.PI * y / size;
            var n = System.Numerics.Vector3.Normalize(new((float)(-0.8 * Math.Cos(u) * Math.Cos(v)), (float)(0.8 * Math.Sin(u) * Math.Sin(v)), 1));
            var at = (y * size + x) * 4;
            normal[at] = (byte)Math.Round((n.Z + 1) * 127.5); normal[at + 1] = (byte)Math.Round((n.Y + 1) * 127.5); normal[at + 2] = (byte)Math.Round((n.X + 1) * 127.5); normal[at + 3] = 255;
            var h = (byte)Math.Round(128 + 100 * Math.Sin(u) * Math.Cos(v));
            height[at] = height[at + 1] = height[at + 2] = h; height[at + 3] = 255;
            flat[at] = 255; flat[at + 1] = 128; flat[at + 2] = 128; flat[at + 3] = 200;
        }
        if (TextureGrade4.Classify(normal) != TextureGrade4.BumpKind.Normals || TextureGrade4.Classify(height) != TextureGrade4.BumpKind.Heights ||
            TextureGrade4.Classify(flat) != TextureGrade4.BumpKind.Normals)
            throw new InvalidDataException("Grade 4 cannot tell a normal map from a height map.");
        var grown = TextureGrade4.Enlarge(normal, size, size, TextureGrade4.BumpKind.Normals);
        double worst = 0;
        for (var i = 0; i < size * size * 4; i++)
        {
            var n = new System.Numerics.Vector3(grown[i * 4 + 2] / 127.5f - 1, grown[i * 4 + 1] / 127.5f - 1, grown[i * 4] / 127.5f - 1);
            worst = Math.Max(worst, Math.Abs(n.Length() - 1));
        }
        if (worst > 0.02) throw new InvalidDataException($"Grade 4 left normals off unit length (worst {worst:0.000}).");
        var level = TextureGrade4.Enlarge(flat, size, size, TextureGrade4.BumpKind.Normals);
        if (Enumerable.Range(0, size * size * 4).Any(i => level[i * 4] != 255 || level[i * 4 + 1] != 128 || level[i * 4 + 2] != 128 || level[i * 4 + 3] != 200))
            throw new InvalidDataException("Grade 4 changed a flat normal map or its alpha.");
        var heights = TextureGrade4.Enlarge(height, size, size, TextureGrade4.BumpKind.Heights);
        int low = height.Where((_, i) => i % 4 == 0).Min(), high = height.Where((_, i) => i % 4 == 0).Max();
        if (heights.Where((_, i) => i % 4 == 0).Any(h => h < low || h > high))
            throw new InvalidDataException("Grade 4 put a height map outside its own range.");
        // The tiles meet: the last column of the 2x map continues into the first as the original's do.
        var seam = Enumerable.Range(0, size * 2).Max(y => Math.Abs(heights[(y * size * 2 + size * 2 - 1) * 4] - heights[(y * size * 2) * 4]));
        var inner = Enumerable.Range(0, size * 2).Max(y => Math.Abs(heights[(y * size * 2 + 1) * 4] - heights[(y * size * 2) * 4]));
        if (seam > inner + 3) throw new InvalidDataException($"Grade 4 broke the tiling seam ({seam} against {inner} inside).");
        // Through the game's own format: DXT3, the 2x header and payload.
        var payload = TextureUpscale.Encode(normal, size, size, PixelFormat.DXT3);
        var raw = new byte[24 + payload.Length];
        foreach (var (at, value) in new[] { (0, 0x41000003u), (4, 0u), (8, (uint)size), (12, (uint)size), (16, (uint)PixelFormat.DXT3), (20, (uint)payload.Length) })
            BitConverter.GetBytes(value).CopyTo(raw, at);
        payload.CopyTo(raw, 24);
        using var reader = new AC2Reader(new MemoryStream(raw)); var surface = new RenderSurface(reader);
        var built = TextureUpscale.BuildBump(surface, 0x41080001, out var kind);
        using var builtReader = new AC2Reader(new MemoryStream(built)); var expanded = new RenderSurface(builtReader);
        if (kind != TextureGrade4.BumpKind.Normals || expanded.width != size * 2 || expanded.height != size * 2 || expanded.pixelFormat != PixelFormat.DXT3 ||
            builtReader.BaseStream.Position != built.Length)
            throw new InvalidDataException("Grade 4's 2x bump surface has the wrong header or payload.");
        Console.WriteLine($"PASS grade 4: bump maps enlarged as data: normals unit length (worst {worst:0.000}), a flat map untouched, " +
                          $"heights within their range, the tiles meet, DXT3 2x surface well formed.");
    }

    /// <summary>
    /// Grade 3: the fitted block compression loses less than Grade 2's on a textured test image (stone-like noise over a
    /// gradient); a hard edge enlarged gains no halo (every value within the edge's two colours); a smooth gradient stays as
    /// smooth (no detail added where there is none); cut-out transparency survives.
    /// </summary>
    private static void Grade3Checks()
    {
        const int size = 64;
        var random = new Random(2002);
        var image = new byte[size * size * 4];
        for (var y = 0; y < size; y++) for (var x = 0; x < size; x++)
        {
            var at = (y * size + x) * 4; var grain = random.Next(-28, 29);
            image[at] = (byte)Math.Clamp(60 + x + grain, 0, 255); image[at + 1] = (byte)Math.Clamp(90 + y + grain / 2, 0, 255);
            image[at + 2] = (byte)Math.Clamp(120 + (x + y) / 2 + grain, 0, 255); image[at + 3] = 255;
        }
        double Error(byte[] payload)
        {
            var raw = new byte[24 + payload.Length];
            foreach (var (at, value) in new[] { (0, 0x41000002u), (4, 0u), (8, (uint)size), (12, (uint)size), (16, (uint)PixelFormat.DXT1), (20, (uint)payload.Length) })
                BitConverter.GetBytes(value).CopyTo(raw, at);
            payload.CopyTo(raw, 24);
            using var reader = new AC2Reader(new MemoryStream(raw)); var surface = new RenderSurface(reader);
            var decoded = TextureUpscale.Pixels(surface); double sum = 0;
            for (var i = 0; i < decoded.Length; i++) if (i % 4 != 3) sum += Math.Pow(decoded[i] - image[i], 2);
            return sum / (size * size * 3);
        }
        var grade2 = Error(TextureUpscale.EncodeGrade2(image, size, size, PixelFormat.DXT1));
        var grade3 = Error(TextureUpscale.Encode(image, size, size, PixelFormat.DXT1));
        double Psnr(double mse) => 10 * Math.Log10(255 * 255 / mse);
        if (!(grade3 < grade2)) throw new InvalidDataException($"Grade 3 compression is not better than Grade 2's ({grade3:0.0} vs {grade2:0.0}).");
        Console.WriteLine($"PASS grade 3: fitted DXT1 compression {Psnr(grade3):0.0} dB against Grade 2's {Psnr(grade2):0.0} dB on a textured image.");

        var edge = new byte[16 * 16 * 4];
        for (var i = 0; i < 16 * 16; i++) { var v = (byte)(i % 16 < 8 ? 50 : 200); edge[i * 4] = edge[i * 4 + 1] = edge[i * 4 + 2] = v; edge[i * 4 + 3] = 255; }
        var sharp = TextureGrade3.Detail(TextureGrade3.Enlarge(edge, 16, 16), 32, 32);
        var outside = Enumerable.Range(0, 32 * 32).Count(i => sharp[i * 4] < 50 || sharp[i * 4] > 200);
        if (outside != 0) throw new InvalidDataException($"Grade 3 enlargement put a halo on a hard edge ({outside} pixels outside its colours).");
        var gradient = new byte[16 * 16 * 4];
        for (var i = 0; i < 16 * 16; i++) { var v = (byte)(80 + (i % 16) * 4); gradient[i * 4] = gradient[i * 4 + 1] = gradient[i * 4 + 2] = v; gradient[i * 4 + 3] = 255; }
        var smooth = TextureGrade3.Detail(TextureGrade3.Enlarge(gradient, 16, 16), 32, 32);
        var steps = Enumerable.Range(0, 31).Select(x => smooth[(16 * 32 + x + 1) * 4] - smooth[(16 * 32 + x) * 4]).ToArray();
        if (steps.Any(s => s < 0 || s > 3)) throw new InvalidDataException($"Grade 3 roughened a smooth gradient (steps {string.Join(",", steps)}).");
        var cut = new byte[8 * 8 * 4];
        for (var i = 0; i < 64; i++) { cut[i * 4] = 40; cut[i * 4 + 1] = 160; cut[i * 4 + 2] = 90; cut[i * 4 + 3] = (byte)(i % 8 < 4 ? 0 : 255); }
        var grown = TextureGrade3.Enlarge(cut, 8, 8);
        if (grown[(4 * 16 + 1) * 4 + 3] != 0 || grown[(4 * 16 + 14) * 4 + 3] != 255 || grown[(4 * 16 + 14) * 4 + 1] < 150)
            throw new InvalidDataException("Grade 3 enlargement lost a cut-out silhouette or darkened its colour.");
        Console.WriteLine("PASS grade 3: no halo on hard edges, smooth gradients stay smooth, cut-out silhouettes and their colours kept.");
    }

    /// <summary>Grade 2: a minimal 32-bit program header gains the large-address flag once, keeps its other flags, and its checksum is recomputed.</summary>
    private static void LargeAddressCheck()
    {
        var folder = Path.Combine(Path.GetTempPath(), "remaster-laa-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var image = new byte[0x400];
            image[0] = (byte)'M'; image[1] = (byte)'Z';
            BitConverter.GetBytes(0x80).CopyTo(image, 0x3C);
            BitConverter.GetBytes(0x00004550u).CopyTo(image, 0x80);
            BitConverter.GetBytes((ushort)0x010E).CopyTo(image, 0x80 + 4 + 18); // the 2002 client's own flags
            BitConverter.GetBytes(0x12345u).CopyTo(image, 0x80 + 24 + 64);      // a non-zero checksum to recompute
            File.WriteAllBytes(Path.Combine(folder, "ac2client.exe"), image);
            if (!LargeAddress.Apply(folder) || LargeAddress.Apply(folder) || !LargeAddress.IsSet(folder))
                throw new InvalidDataException("Large address flag: not set once and only once.");
            var after = File.ReadAllBytes(Path.Combine(folder, "ac2client.exe"));
            if (BitConverter.ToUInt16(after, 0x80 + 4 + 18) != 0x012E)
                throw new InvalidDataException("Large address flag: the program's other flags changed.");
            if (BitConverter.ToUInt32(after, 0x80 + 24 + 64) != LargeAddress.Checksum(after, 0x80 + 24 + 64))
                throw new InvalidDataException("Large address flag: the header checksum was not recomputed.");
            Console.WriteLine("PASS grade 2: the client copy becomes large address aware once, other flags kept, checksum recomputed.");
        }
        finally { Directory.Delete(folder, true); }
    }

    private static void TerrainChecks()
    {
        // 1. SurfaceStrata: add 3-tier slope strata (scree & stratified cliff rock) onto monotone surfaces (37 Cragstone, 1 Grass)
        // and fix broken overlapping [0..1] pitch groups (surface 2), keeping idempotency.
        (uint Index, (float minP, float maxP, uint matDid)[] Groups)[] specs =
        [
            (1, [(0f, 1f, 0x2B000033u)]),
            (2, [(0f, 1f, 0x2B00003Cu), (0.42f, 0.98f, 0x2B000037u)]),
            (5, [(0f, 0.57f, 0x2B00004Cu), (0.57f, 1f, 0x2B00004Du)]),
            (6, [(0f, 0.71f, 0x2B000058u), (0.71f, 1f, 0x2B00006Fu)]),
            (11, [(0f, 0.50f, 0x2B00005Du), (0.50f, 1f, 0x2B00005Eu)]),
            (12, [(0f, 0.71f, 0x2B000034u), (0.71f, 1f, 0x2B000035u)]),
            (14, [(0f, 0.77f, 0x2B00003Au), (0.77f, 1f, 0x2B00003Bu)]),
            (16, [(0f, 0.77f, 0x2B000044u), (0.77f, 1f, 0x2B000038u)]),
            (23, [(0f, 0.71f, 0x2B000070u), (0.71f, 1f, 0x2B000071u)]),
            (32, [(0f, 1f, 0x2B000037u)]),
            (37, [(0f, 1f, 0x2B000041u)]),
        ];
        var baselineBytes = HollowCrown.Pack(w =>
        {
            w.Write(0u); w.Write(Meadow.SurfaceDescription);
            w.Write(0x400003AEu); w.Write(0.012f); w.Write(0x3100002Du);
            w.Write(0x400003A9u); w.Write(0.001f); w.Write(0f); w.Write(0f);
            w.Write(specs.Length);
            foreach (var (index, groups) in specs)
            {
                w.Write(0x80000000u | index);
                w.Write(groups.Length);
                foreach (var (minP, maxP, matDid) in groups)
                {
                    w.Write(minP); w.Write(maxP); w.Write(100f); w.Write(1u); w.Write(0u); w.Write(0x37000001u);
                    w.Write(1);
                    w.Write([0xCC, 0xCC, 0xCC, 0xFF, 0xCC, 0xCC, 0xCC, 0xFF]); // far/near vertex colors
                    for (var f = 0; f < 9; f++) w.Write(f % 3 == 2 ? 1u : 0u); // hue/sat/bright min,max,power
                    w.Write(1f); w.Write(1f); // vc frequency, vcolorFreqCount
                    w.Write(1); w.Write(matDid); w.Write(1f); w.Write(20f); w.Write(1f); // baseMaterials
                    for (var list = 0; list < 6; list++) { w.Write(0); w.Write(0f); } // 4 alphas + detail + bump
                }
                w.Write(0u); // emptyRoad
            }
            w.Write(0); // roads
        });

        var upgradedBytes = SurfaceStrata.Upgrade(baselineBytes) ?? throw new InvalidDataException("SurfaceStrata returned null on unupgraded surfaces.");
        if (SurfaceStrata.Upgrade(upgradedBytes) is not null)
            throw new InvalidDataException("SurfaceStrata was not idempotent on second pass.");
        using var verifyReader = new AC2Reader(new MemoryStream(upgradedBytes));
        var parsed = new CSurfaceDesc(verifyReader);
        if (verifyReader.BaseStream.Position != upgradedBytes.Length)
            throw new InvalidDataException("SurfaceStrata emitted trailing or truncated bytes.");
        var cragstone = parsed.surfaces.Single(s => (s.surfIndex & 0x7Fu) == 37);
        var fixedTwo = parsed.surfaces.Single(s => (s.surfIndex & 0x7Fu) == 2);
        if (cragstone.terrainMaterials.Count != 3 || cragstone.terrainMaterials[2].baseMaterials[0].materialDid.id != 0x2B000035u ||
            fixedTwo.terrainMaterials.Count != 3 || fixedTwo.terrainMaterials[0].maxPitch >= 0.55f)
            throw new InvalidDataException("SurfaceStrata did not construct clean 3-tier slope strata.");

        // 2. TerrainGeology: 4x4 synthetic world containing a Cragstone-style boxy mound under a building pin, an unpinned sharp mound,
        // a road, a cave mouth, and a steep mountain. Verify pinning, smoothing, 5 m block seams, and 5468-byte DAT packaging.
        const int blocks = 4;
        var side = blocks * 16 + 1;
        var z10 = new float[side * side];
        var ci10 = new uint[side * side];
        var heightTable = Enumerable.Range(0, 256).Select(i => i * 2f).ToArray();
        for (var ix = 0; ix < side; ix++)
            for (var iy = 0; iy < side; iy++)
            {
                var idx = ix * side + iy;
                float h = 68f;
                uint surf = 37u;
                uint road = iy == 10 ? 1u : 0u;
                if (ix is >= 22 and <= 26 && iy is >= 22 and <= 26) h = 88f; // Built mound plateau
                if (ix is >= 38 and <= 40 && iy is >= 22 and <= 24) h = 92f; // Unbuilt sharp prism mound
                if (ix is >= 46 and <= 60 && iy is >= 46 and <= 60)
                {
                    var d = MathF.Sqrt((ix - 53) * (ix - 53) + (iy - 53) * (iy - 53));
                    h = MathF.Max(68f, 280f - d * 24f);
                    surf = h >= 210f ? 16u : 12u;
                }
                if (ix == 8 && iy == 8) { surf = 30u; h = 74f; } // Cave mouth
                z10[idx] = h;
                ci10[idx] = (surf << 2) | (road << 8);
            }

        var structures = new[] { new MODAC2.WorldCraft.TerrainGeology.StructurePin(240.0, 240.0, 88.0, 14.0, 4.0) };
        var pin = MODAC2.WorldCraft.TerrainGeology.ClassifyPins(z10, ci10, blocks, blocks, structures);
        var zSmooth = MODAC2.WorldCraft.TerrainGeology.SmoothMounds(z10, pin, blocks, blocks, out var smoothed, out var maxShift);
        if (smoothed == 0 || maxShift <= 1.0f || zSmooth[24 * side + 24] != 88f || zSmooth[20 * side + 10] != 68f || zSmooth[8 * side + 8] != 74f)
            throw new InvalidDataException($"TerrainGeology mound smoothing/pin check failed (smoothed={smoothed}, maxShift={maxShift}).");
        if (zSmooth[39 * side + 23] >= 91.5f)
            throw new InvalidDataException("TerrainGeology did not round unpinned sharp prism mound peak.");

        // Check block-border 5 m seam continuity (col 32 of block (1,1) == col 0 of block (2,1)).
        var edgeHeightsA = new byte[33];
        var edgeHeightsB = new byte[33];
        for (var r = 0; r < 33; r++)
        {
            edgeHeightsA[r] = MODAC2.WorldCraft.TerrainGeology.Evaluate5m(zSmooth, z10, pin, ci10, heightTable, blocks, blocks, 64, 32 + r).HeightIndex;
            edgeHeightsB[r] = MODAC2.WorldCraft.TerrainGeology.Evaluate5m(zSmooth, z10, pin, ci10, heightTable, blocks, blocks, 2 * 32, 1 * 32 + r).HeightIndex;
        }
        if (!edgeHeightsA.SequenceEqual(edgeHeightsB))
            throw new InvalidDataException("TerrainGeology produced unequal block-seam heights.");
        var packed = MODAC2.WorldCraft.TerrainGeology.PackLandBlockData(0x0101FFFFu, 0x0101FFFEu, 0u, new byte[1089], new uint[1089]);
        if (packed.Length != 5468)
            throw new InvalidDataException($"Subdiv 4 CLandBlockData packed to {packed.Length} bytes instead of 5468.");

        Console.WriteLine($"PASS terrain geology & strata: SurfaceStrata 3-tier cliff rock + bug fixes, idempotent; {smoothed} vertices rounded (max {maxShift:0.#} m) with buildings/roads/caves pinned, 5 m block seams bit-identical, 5468-byte subdiv 4 pack.");
    }
}
