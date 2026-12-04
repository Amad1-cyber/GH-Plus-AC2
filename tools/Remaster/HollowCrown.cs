using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using AC2RE.Definitions;
using MODAC2.WorldCraft;

namespace MODAC2.Remaster;

internal static class HollowCrown
{
    private const uint FirstMesh = 0x0608C100, Material = 0x3108C100, Modifier = 0x3008C100;
    private const uint Texture = 0x4008C100, Surface = 0x4110C100;
    private const uint BaseMaterial = 0x31000036, BaseModifier = 0x30000035, BaseTexture = 0x4000005D;

    // The native helmet meshes are in the heads' rest coordinates. Size each band to its own head silhouette.
    internal readonly record struct Fit(uint Body, float XRadius, float YRadius, float Y, float Z);
    internal static readonly Fit[] Fits =
    [
        new(0x1001, .116f, .121f, .025f, 1.844f),
        new(0x2001, .131f, .137f, .019f, 1.856f),
        new(0x1002, .133f, .153f, .060f, 2.422f),
        new(0x2002, .127f, .148f, .075f, 2.410f),
        new(0x1004, .120f, .154f, .194f, 2.070f),
        new(0x2004, .123f, .155f, .171f, 2.116f)
    ];

    internal static Dictionary<uint, byte[]> Records(DatReader dat)
    {
        var material = dat.readFileBytes(new(BaseMaterial));
        var modifier = dat.readFileBytes(new(BaseModifier));
        Substitute(material, BaseMaterial, Material);
        Substitute(material, BaseModifier, Modifier);
        Substitute(modifier, BaseModifier, Modifier);
        Substitute(modifier, BaseTexture, Texture);

        var records = new Dictionary<uint, byte[]>
        {
            [Material] = material,
            [Modifier] = modifier,
            [Texture] = Pack(w => { w.Write(Texture); w.Write((uint)RenderTexture.TextureType.TWO_D); w.Write(1); w.Write(Surface); }),
            [Surface] = GoldSurface()
        };
        foreach (var fit in Fits)
        {
            var appearance = HollowCrownAsset.AppearanceFor(fit.Body);
            var mesh = FirstMesh + appearance - HollowCrownAsset.FirstAppearance;
            records.Add(mesh, Mesh(mesh, fit));
            records.Add(appearance, Worn(appearance, mesh));
        }
        foreach (var (id, payload) in records)
            if (dat.contains(new(id)) && !dat.readFileBytes(new DataId(id)).SequenceEqual(payload))
                throw new InvalidDataException($"Hollow Crown record {id:X8} is already in use.");
        return records;
    }

    // The 6330 appearance table uses two-word mesh replacements, as in the native Human head table 0x2000000D.
    internal static byte[] Worn(uint id, uint mesh) => Pack(w =>
    {
        w.Write(id); w.Write(0); // No inherited appearance.
        w.Write(0x02000001u); w.Write((uint)AppearanceKey.Worn); w.Write(1);
        w.Write(1f); w.Write(0); w.Write(0); // Threshold, material modifiers, opacity modifiers.
        w.Write(1); w.Write((uint)MeshType.Helmet); w.Write(mesh);
        w.Write(0); w.Write(0); w.Write(0); // Part-group, FX and icon modifiers.
        w.Write(0x02000001u); w.Write((uint)AppearanceKey.Worn); w.Write(1);
    });

    private static byte[] GoldSurface() => Pack(w =>
    {
        const int width = 4, height = 8;
        w.Write(Surface); w.Write(0u); w.Write(width); w.Write(height); w.Write((uint)PixelFormat.X8R8G8B8); w.Write(width * height * 4);
        uint[] rows = [0xFF815017, 0xFFD19836, 0xFFFFDE88, 0xFFC9922F, 0xFFBD822A, 0xFFE5B848, 0xFFFFE194, 0xFFB17A28];
        foreach (var colour in rows)
            for (var x = 0; x < width; x++) w.Write(colour);
    });

    private readonly record struct Vertex(Vector3 Position, Vector3 Normal, float U, float V);

    private static byte[] Mesh(uint id, Fit fit)
    {
        const int segments = 48;
        var vertices = new List<Vertex>();
        Vector3 Ring(int i, float width, float z)
        {
            var angle = i * MathF.Tau / segments;
            return new(fit.XRadius * width * MathF.Cos(angle), fit.Y + fit.YRadius * width * MathF.Sin(angle), fit.Z + z);
        }
        float Tip(int i) => i % 6 == 0 ? .136f : i % 6 is 1 or 5 ? .066f : .042f;
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float bottom, float top)
        {
            var normal = Vector3.Normalize(Vector3.Cross(b - a, c - a));
            vertices.AddRange([new(a, normal, 0, bottom), new(b, normal, 1, bottom), new(c, normal, 1, top),
                new(a, normal, 0, bottom), new(c, normal, 1, top), new(d, normal, 0, top)]);
        }
        for (var i = 0; i < segments; i++)
        {
            var j = i + 1;
            Quad(Ring(i, 1, 0), Ring(j, 1, 0), Ring(j, 1.06f, Tip(j)), Ring(i, 1.06f, Tip(i)), .12f, .87f);
            Quad(Ring(j, .91f, 0), Ring(i, .91f, 0), Ring(i, .97f, Tip(i)), Ring(j, .97f, Tip(j)), .12f, .66f);
            Quad(Ring(i, 1.06f, Tip(i)), Ring(j, 1.06f, Tip(j)), Ring(j, .97f, Tip(j)), Ring(i, .97f, Tip(i)), .26f, .26f);
            Quad(Ring(j, 1, 0), Ring(i, 1, 0), Ring(i, .91f, 0), Ring(j, .91f, 0), .14f, .14f);
        }

        var min = vertices.Select(v => v.Position).Aggregate(Vector3.Min);
        var max = vertices.Select(v => v.Position).Aggregate(Vector3.Max);
        var centre = (min + max) / 2;
        var radius = vertices.Max(v => Vector3.Distance(centre, v.Position));
        return Pack(w =>
        {
            w.Write(id); w.Write((uint)MeshType.Helmet); w.Write(1); w.Write(Material);
            w.Write(0x300002D2u); w.Write(vertices.Count); // Native helmet vertex format.
            foreach (var vertex in vertices)
            {
                Vector(w, vertex.Position); Vector(w, vertex.Normal);
                w.Write(0xFFFFFFFFu); w.Write(0u);
                var tangent = Vector3.Normalize(Vector3.Cross(MathF.Abs(vertex.Normal.Z) < .9f ? Vector3.UnitZ : Vector3.UnitY, vertex.Normal));
                Vector(w, tangent); Vector(w, Vector3.Cross(vertex.Normal, tangent));
                w.Write(vertex.U); w.Write(vertex.V); w.Write(vertex.U); w.Write(vertex.V);
            }
            Vector(w, min); Vector(w, max); Vector(w, centre); w.Write(radius);
            w.Write(1); w.Write((uint)DegradeType.NORMAL); w.Write(7); w.Write(1);
            w.Write(0); w.Write(vertices.Count);
            for (ushort i = 0; i < vertices.Count; i++) w.Write(i);
            w.Write(0u); w.Write(0u); w.Write(0u); // Unused tail in the original helmet meshes.
        });
    }

    internal static void Vector(BinaryWriter w, Vector3 value) { w.Write(value.X); w.Write(value.Y); w.Write(value.Z); }

    internal static byte[] Pack(Action<BinaryWriter> write)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        write(writer);
        return stream.ToArray();
    }

    internal static void Substitute(byte[] record, uint original, uint replacement)
    {
        var offsets = Enumerable.Range(0, record.Length / 4).Where(i => BitConverter.ToUInt32(record, i * 4) == original).ToArray();
        if (offsets.Length != 1) throw new InvalidDataException($"Unexpected crown material template field {original:X8}.");
        BitConverter.GetBytes(replacement).CopyTo(record, offsets[0] * 4);
    }

    internal static int Apply(string directory)
    {
        var manifestPath = Path.Combine(directory, "remaster-grade1.json");
        if (!File.Exists(manifestPath)) throw new InvalidDataException("Choose a generated Remastery client folder.");
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        var archive = manifest["archives"]!.AsArray().Single(a => a!["name"]!.GetValue<string>() == "portal.dat")!;
        var path = Path.Combine(directory, "portal.dat");
        var temporary = path + ".hollow-crown.tmp";
        Dictionary<uint, byte[]> records;
        using (var source = new DatReader(path))
        {
            records = Records(source);
            var missing = records.Where(pair => !source.contains(new(pair.Key))).ToList();
            if (missing.Count == 0) return 0;
            File.Copy(path, temporary, overwrite: true);
            using (var writer = new NativeDatWriter(temporary, source, append: true))
            {
                foreach (var id in source.dids) writer.AddExisting(source.getEntry(id));
                foreach (var (id, raw) in missing) writer.Add(id, raw, 0);
                writer.Complete();
            }
            using var verify = new DatReader(temporary);
            if (verify.dids.Count() != source.dids.Count() + missing.Count ||
                records.Any(pair => !verify.readFileBytes(new DataId(pair.Key)).SequenceEqual(pair.Value)))
                throw new InvalidDataException("The crown records did not round-trip through the DAT archive.");
            var edits = archive["edits"]!.AsArray();
            foreach (var (id, raw) in missing)
                edits.Add(new JsonObject { ["id"] = $"{id:X8}", ["kind"] = "hollow-crown",
                    ["afterSha256"] = Convert.ToHexString(SHA256.HashData(raw)) });
            archive["records"] = verify.dids.Count();
            archive["changed"] = edits.Count;
        }
        using (var stream = File.OpenRead(temporary)) archive["outputSha256"] = Convert.ToHexString(SHA256.HashData(stream));
        File.WriteAllText(manifestPath + ".tmp", manifest.ToJsonString(CraftDocument.Json));
        File.Move(temporary, path, overwrite: true);
        File.Move(manifestPath + ".tmp", manifestPath, overwrite: true);
        return records.Count;
    }
}
