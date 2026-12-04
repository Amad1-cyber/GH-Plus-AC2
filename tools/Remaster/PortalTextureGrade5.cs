using AC2RE.Definitions;

namespace MODAC2.Remaster;

internal static class PortalTextureGrade5
{
    // The shared 6330 travel portal material uses vertex colour and an empty diffuse map.
    private const uint PortalMaterial = 0x310006BD;
    private const uint PortalModifier = 0x30000A6C;
    private const uint Texture = 0x4008D100;
    private const uint FirstSurface = 0x4110D100;

    internal static Dictionary<uint, byte[]> Records(DatReader dat, EnvironmentGrade5 environment)
    {
        if (!environment.PortalMaterials.Contains(new(PortalMaterial))) return [];
        using var materialReader = dat.getFileReader(new(PortalMaterial));
        var material = new MaterialInstance(materialReader);
        if (!material.modifierDids.Contains(new(PortalModifier))) return [];
        var modifier = dat.readFileBytes(new DataId(PortalModifier));
        using var reader = new AC2Reader(new MemoryStream(modifier));
        if (reader.ReadDataId().id != PortalModifier) return [];
        var fields = reader.ReadUInt32();
        var mapOffset = -1;
        for (var i = 0; i < fields; i++)
        {
            var at = (int)reader.BaseStream.Position;
            var field = new MaterialProperty(reader);
            if (field.nameId == MaterialPropId.DiffuseMap && field.dataType == RMDataType.TEXTURE && field.valTextureDid == DataId.NULL)
                mapOffset = at + 12; // Name, type and value size precede the texture id.
        }
        if (mapOffset < 0 || reader.BaseStream.Position != modifier.Length) return [];
        BitConverter.GetBytes(Texture).CopyTo(modifier, mapOffset);
        var levels = new[] { 256, 128, 64, 32, 16, 8, 4 };
        var records = new Dictionary<uint, byte[]> { [PortalModifier] = modifier };
        records[Texture] = Pack(w =>
        {
            w.Write(Texture); w.Write((uint)RenderTexture.TextureType.TWO_D); w.Write(levels.Length);
            for (uint i = 0; i < levels.Length; i++) w.Write(FirstSurface + i);
        });
        for (uint i = 0; i < levels.Length; i++)
        {
            var id = FirstSurface + i;
            records[id] = Surface(id, levels[i]);
        }
        if (records.Keys.Any(id => id != PortalModifier && dat.contains(new(id))))
            throw new InvalidDataException("A Grade 5 portal texture identity is already in use.");
        return records;
    }

    // A monochrome swirl preserves the native portal variants' vertex tints and their existing blend mode.
    private static byte[] Surface(uint id, int size) => Pack(w =>
    {
        w.Write(id); w.Write(0u); w.Write(size); w.Write(size); w.Write((uint)PixelFormat.X8R8G8B8); w.Write(size * size * 4);
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var u = (x + 0.5f) / size * 2 - 1;
            var v = (y + 0.5f) / size * 2 - 1;
            var radius = MathF.Sqrt(u * u + v * v);
            var angle = MathF.Atan2(v, u);
            var bands = 0.5f + 0.5f * MathF.Cos(4 * angle + 13 * radius);
            var weight = Math.Clamp(radius * 5, 0, 1) * Math.Clamp((1 - radius) * 5, 0, 1);
            var light = (uint)MathF.Round(255 - weight * (10 + 86 * (1 - bands)));
            w.Write(0xFF000000u | light << 16 | light << 8 | light);
        }
    });

    private static byte[] Pack(Action<BinaryWriter> write)
    {
        using var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes);
        write(writer);
        return bytes.ToArray();
    }
}
