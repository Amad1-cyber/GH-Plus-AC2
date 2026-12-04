using AC2RE.Definitions;

namespace MODAC2.Remaster;

[Flags]
internal enum TextureUse
{
    Colour = 1,
    Normal = 2,
    Specular = 4,
    Other = 8
}

internal sealed class MaterialTextures
{
    internal HashSet<uint> ColourSurfaces { get; } = [];
    /// <summary>Surfaces only ever used as bump maps (never as colour or anything else): Grade 4 enlarges these as data.</summary>
    internal HashSet<uint> BumpSurfaces { get; } = [];
    internal Dictionary<uint, TextureUse> Uses { get; } = [];

    internal static MaterialTextures Read(DatReader dat)
    {
        var result = new MaterialTextures();
        var protectedSurfaces = new HashSet<uint>();
        var notBump = new HashSet<uint>();
        foreach (var id in dat.dids.Where(d => d.id >> 24 == 0x30))
        {
            using var reader = dat.getFileReader(id);
            if (reader.BaseStream.Length < 8) continue;
            reader.ReadUInt32();
            var count = reader.ReadUInt32();
            reader.BaseStream.Position = 0;
            if (count > 64) continue;
            try
            {
                var modifier = new MaterialModifier(reader);
                if (reader.BaseStream.Position != reader.BaseStream.Length) continue;
                foreach (var property in modifier.properties.Where(p => p.dataType == RMDataType.TEXTURE && dat.contains(p.valTextureDid)))
                {
                    using var input = dat.getFileReader(property.valTextureDid);
                    var texture = new RenderTexture(input);
                    if (input.BaseStream.Position != input.BaseStream.Length) continue;
                    var use = property.nameId switch
                    {
                        >= MaterialPropId.DiffuseMap and <= MaterialPropId.DiffuseMap8 or
                            MaterialPropId.EnvironmentMap or MaterialPropId.DetailMap or MaterialPropId.DetailMap2 => TextureUse.Colour,
                        MaterialPropId.SpecularMap => TextureUse.Specular,
                        MaterialPropId.BumpMap or MaterialPropId.BumpDetailMap or MaterialPropId.BumpMap2 => TextureUse.Normal,
                        _ => TextureUse.Other
                    };
                    result.Uses[property.valTextureDid.id] = result.Uses.GetValueOrDefault(property.valTextureDid.id) | use;
                    var surfaces = use == TextureUse.Colour ? result.ColourSurfaces : protectedSurfaces;
                    surfaces.UnionWith(texture.levelSurfaceDids.Select(d => d.id));
                    (use == TextureUse.Normal ? result.BumpSurfaces : notBump).UnionWith(texture.levelSurfaceDids.Select(d => d.id));
                }
            }
            catch (Exception e) when (e is InvalidDataException or EndOfStreamException or ArgumentException) { }
        }
        result.ColourSurfaces.ExceptWith(protectedSurfaces);
        result.BumpSurfaces.ExceptWith(notBump);
        Console.WriteLine($"Material audit: {result.ColourSurfaces.Count} colour surfaces, {protectedSurfaces.Count} data-map surfaces " +
                          $"({result.BumpSurfaces.Count} used only as bump maps).");
        return result;
    }

    internal void AuditMaps(DatReader dat)
    {
        var maps = new List<(TextureUse Use, PixelFormat Format, uint Width, uint Height, uint Id)>();
        foreach (var (id, use) in Uses.OrderBy(pair => pair.Key))
        {
            if ((use & (TextureUse.Normal | TextureUse.Specular)) == 0) continue;
            using var input = dat.getFileReader(new DataId(id));
            var texture = new RenderTexture(input);
            var top = texture.levelSurfaceDids.FirstOrDefault(dat.contains);
            if (top == DataId.NULL) continue;
            using var surfaceReader = dat.getFileReader(top);
            var surface = new RenderSurface(surfaceReader);
            maps.Add((use, surface.pixelFormat, surface.width, surface.height, top.id));
        }
        foreach (var group in maps.GroupBy(m => (m.Use, m.Format)).OrderBy(g => g.Key.Use).ThenBy(g => g.Key.Format))
            Console.WriteLine($"{group.Key.Use} {group.Key.Format}: {group.Count()} texture chains, " +
                $"{group.Min(m => Math.Min(m.Width, m.Height))}–{group.Max(m => Math.Max(m.Width, m.Height))} px, sample {group.First().Id:X8}.");
    }
}
