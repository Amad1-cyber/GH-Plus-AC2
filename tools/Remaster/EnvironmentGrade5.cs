using AC2RE.Definitions;

namespace MODAC2.Remaster;

/// <summary>Texture chains traced from the native landscape, outdoor scenery and portal objects.</summary>
internal sealed class EnvironmentGrade5
{
    internal HashSet<DataId> Terrain { get; } = [];
    internal HashSet<DataId> Scenery { get; } = [];
    internal HashSet<DataId> Portals { get; } = [];
    internal HashSet<DataId> PortalMaterials { get; } = [];
    /// <summary>Grade 6: the relief (bump) maps of the same landscape, scenery and portal materials, kept apart from the colour chains.</summary>
    internal HashSet<DataId> Bumps { get; } = [];

    internal bool Includes(DataId id) => Terrain.Contains(id) || Scenery.Contains(id) || Portals.Contains(id);

    internal static EnvironmentGrade5 Read(DatReader portal, string game)
    {
        var result = new EnvironmentGrade5();
        foreach (var id in portal.dids.Where(id => id.id >> 24 == 0x13))
            TryRead(portal, id, reader =>
            {
                var terrain = new CSurfaceDesc(reader);
                if (terrain.did != id || reader.BaseStream.Position != reader.BaseStream.Length) return;
                if (portal.contains(terrain.farTextureDid)) result.Terrain.Add(terrain.farTextureDid);
                foreach (var group in terrain.surfaces.SelectMany(type => type.terrainMaterials))
                    foreach (var layer in group.baseMaterials.Concat(group.detailMaterials))
                        ReadMaterials(portal, layer.materialDid, result.Terrain, result.Bumps);
            });

        var scenery = new HashSet<DataId>();
        using (var cells = new DatReader(Path.Combine(game, "cell_1.dat")))
            foreach (var id in cells.dids.Where(id => (id.id & 0xFFFF) == 0xFFFE))
                TryRead(cells, id, reader =>
                {
                    var block = new CLandBlockInfo(reader);
                    if (block.did != id || reader.BaseStream.Position != reader.BaseStream.Length) return;
                    scenery.UnionWith(block.entities.entities.Where(entity => entity.type == EntityType.Physics).Select(entity => entity.dataId));
                });
        ReadModels(portal, scenery, result.Scenery, null, result.Bumps);

        var portals = new HashSet<DataId>();
        foreach (var id in portal.dids.Where(id => id.id >> 24 == 0x81))
            TryRead(portal, id, reader =>
            {
                var qualities = new CBaseQualities(reader);
                if (qualities.ints?.GetValueOrDefault(IntStat.WeenieType) == (int)WeenieType.Portal &&
                    qualities.dids?.TryGetValue((DataIdStat)1, out var model) == true)
                    portals.Add(model);
            });
        ReadModels(portal, portals, result.Portals, result.PortalMaterials, result.Bumps);
        Console.WriteLine($"Grade 5 texture chains found: {result.Terrain.Count} terrain, {result.Scenery.Count} outdoor scenery, {result.Portals.Count} portals.");
        return result;
    }

    private static void ReadModels(DatReader portal, IEnumerable<DataId> roots, HashSet<DataId> textures,
        HashSet<DataId>? materials = null, HashSet<DataId>? bumps = null)
    {
        var visited = new HashSet<DataId>();
        void Visit(DataId id)
        {
            if (!visited.Add(id)) return;
            TryRead(portal, id, reader =>
            {
                switch (id.id >> 24)
                {
                    case 0x47:
                        var entity = new EntityDesc(reader);
                        if (entity.type == EntityType.Physics) Visit(entity.dataId);
                        break;
                    case 0x1F:
                        var visual = new VisualDesc(reader);
                        Visit(visual.parentDid);
                        foreach (var part in visual.pgdDescTable?.Values ?? Enumerable.Empty<PartGroupDataDesc>())
                            Visit(part.setupDid);
                        break;
                    case 4:
                        foreach (var mesh in new CSetup(reader).meshes) Visit(mesh);
                        break;
                    case 6:
                        if (reader.ReadDataId() != id) break;
                        reader.ReadUInt32(); // Native mesh type.
                        var count = reader.ReadUInt32();
                        if (count > 64) break;
                        for (var i = 0; i < count; i++)
                        {
                            var material = reader.ReadDataId();
                            materials?.Add(material);
                            ReadMaterials(portal, material, textures, bumps);
                        }
                        break;
                }
            });
        }
        foreach (var root in roots.OrderBy(id => id.id)) Visit(root);
    }

    internal static void ReadMaterials(DatReader portal, DataId id, HashSet<DataId> textures, HashSet<DataId>? bumps = null)
    {
        if (id.id >> 24 == 0x40 && portal.contains(id)) { textures.Add(id); return; }
        if (id.id >> 24 == 0x2B)
        {
            // A 6330 landscape render material refers directly to its texture in the layer stage, outside the property table.
            // Accept only aligned references to installed native texture records.
            if (!portal.contains(id)) return;
            var words = portal.readFileBytes(id).AsSpan();
            for (var at = 4; at <= words.Length - 4; at += 4)
            {
                var candidate = new DataId(BitConverter.ToUInt32(words[at..]));
                if (candidate.id >> 24 == 0x40 && portal.contains(candidate)) textures.Add(candidate);
            }
            return;
        }
        if (id.id >> 24 != 0x31) return;
        TryRead(portal, id, reader =>
        {
            var material = new MaterialInstance(reader);
            foreach (var modifier in material.modifierDids)
                TryRead(portal, modifier, input =>
                {
                    foreach (var property in new MaterialModifier(input).properties)
                    {
                        if (property.dataType == RMDataType.TEXTURE && property.nameId is
                            MaterialPropId.BumpMap or MaterialPropId.BumpDetailMap or MaterialPropId.BumpMap2 && portal.contains(property.valTextureDid))
                            bumps?.Add(property.valTextureDid);
                        if (property.dataType == RMDataType.TEXTURE && property.nameId is
                            >= MaterialPropId.DiffuseMap and <= MaterialPropId.DiffuseMap8 or MaterialPropId.DetailMap or MaterialPropId.DetailMap2
                            && portal.contains(property.valTextureDid))
                            textures.Add(property.valTextureDid);
                    }
                });
        });
    }

    private static void TryRead(DatReader dat, DataId id, Action<AC2Reader> read)
    {
        if (id == DataId.NULL || !dat.contains(id)) return;
        try
        {
            using var reader = dat.getFileReader(id);
            read(reader);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or KeyNotFoundException or NullReferenceException) { }
    }
}
