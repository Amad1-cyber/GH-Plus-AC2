using System.Text.Json.Nodes;
using AC2RE.Definitions;

namespace MODAC2.Remaster;

/// <summary>
/// Upgrades portal.dat 0x13000000 (CSurfaceDesc) so every mountain, hill, mound, desert, forest, and glacier surface
/// automatically reveals scree shoulders and stratified cliff rock on steep slopes instead of stretching grass or sand vertically.
/// Also preserves byte-for-byte faithful binary serialization for CSurfaceDesc.
/// </summary>
internal static class SurfaceStrata
{
    internal readonly record struct StrataSpec(float ScreedPitch, float CliffPitch, uint ScreeMaterial, uint CliffMaterial);

    // Native portal.dat 0x2B cliff/scree materials verified in 0x13000000.
    private const uint MatGreyScree = 0x2B000034;      // 40000349 rocky talus scree (surf 12)
    private const uint MatGreyCliff = 0x2B000035;      // 4000034A dark grey cliff strata (surf 12)
    private const uint MatAlpineScree = 0x2B00005D;    // 4000042B slate talus (surf 11)
    private const uint MatAlpineCliff = 0x2B00005E;    // 4000042C alpine granite cliff (surf 11)
    private const uint MatWarmCliff = 0x2B00004D;      // 4000025A warm stone cliff (surf 5)
    private const uint MatSandstoneScree = 0x2B00006F; // 40000523 desert sandstone rock (surf 6)
    private const uint MatRedCliff = 0x2B000071;       // 40000525 red desert cliff (surf 23)
    private const uint MatGlacialCliff = 0x2B000038;   // 40000245 alpine ice/rock cliff (surf 16)
    private const uint MatDirt = 0x2B000037;           // 40000244 earth/dirt (surf 32)

    private static readonly Dictionary<uint, StrataSpec> SurfaceStrataMap = new()
    {
        // Grasslands, meadows, Cragstone/Osteth mounds & hills -> grey rocky scree & cliff strata
        [1] = new(0.45f, 0.64f, MatGreyScree, MatGreyCliff),
        [3] = new(0.45f, 0.64f, MatGreyScree, MatGreyCliff),
        [22] = new(0.45f, 0.64f, MatGreyScree, MatGreyCliff),
        [36] = new(0.45f, 0.64f, MatGreyScree, MatGreyCliff),
        [37] = new(0.45f, 0.64f, MatGreyScree, MatGreyCliff), // Cragstone (0x8EB7, 0x6FA8)
        [19] = new(0.47f, 0.66f, MatGreyScree, MatWarmCliff),
        [25] = new(0.47f, 0.66f, MatGreyScree, MatWarmCliff),

        // Forest, steppe, savannah & mossy northern slopes -> grey/warm stone scree & cliff rock
        [5] = new(0.47f, 0.66f, MatGreyScree, MatWarmCliff),
        [7] = new(0.48f, 0.67f, MatGreyScree, MatGreyCliff),
        [8] = new(0.47f, 0.66f, MatDirt, MatGreyCliff),
        [9] = new(0.48f, 0.67f, MatGreyScree, MatGreyCliff),
        [14] = new(0.48f, 0.67f, MatGreyScree, MatGreyCliff),
        [15] = new(0.48f, 0.67f, MatGreyScree, MatWarmCliff),
        [18] = new(0.48f, 0.67f, MatGreyScree, MatWarmCliff),
        [28] = new(0.47f, 0.66f, MatGreyScree, MatGreyCliff),
        [30] = new(0.48f, 0.67f, MatGreyScree, MatGreyCliff),
        [39] = new(0.47f, 0.66f, MatGreyScree, MatGreyCliff),
        [49] = new(0.47f, 0.66f, MatDirt, MatGreyCliff),
        [50] = new(0.47f, 0.66f, MatDirt, MatGreyCliff),
        [31] = new(0.47f, 0.66f, MatGreyScree, MatGreyCliff),
        [21] = new(0.47f, 0.66f, MatSandstoneScree, MatWarmCliff),

        // Earth, dirt, volcanic & highland rock hills (also fixes broken [0..1] shadowing on surfs 2, 13, 26)
        [2] = new(0.48f, 0.68f, MatGreyScree, MatGreyCliff),
        [32] = new(0.48f, 0.68f, MatGreyScree, MatGreyCliff),
        [34] = new(0.48f, 0.68f, MatGreyScree, MatGreyCliff),
        [40] = new(0.48f, 0.68f, MatSandstoneScree, MatWarmCliff),
        [41] = new(0.50f, 0.70f, MatAlpineScree, MatGreyCliff),
        [20] = new(0.48f, 0.68f, MatSandstoneScree, MatWarmCliff),
        [26] = new(0.48f, 0.68f, MatSandstoneScree, MatWarmCliff),
        [13] = new(0.48f, 0.68f, MatGreyScree, MatGreyCliff),
        [27] = new(0.48f, 0.68f, MatSandstoneScree, MatWarmCliff),
        [29] = new(0.48f, 0.68f, MatSandstoneScree, MatWarmCliff),
        [43] = new(0.48f, 0.68f, MatSandstoneScree, MatWarmCliff),
        [45] = new(0.48f, 0.68f, MatSandstoneScree, MatWarmCliff),
        [46] = new(0.48f, 0.68f, MatSandstoneScree, MatWarmCliff),
        [52] = new(0.48f, 0.68f, MatSandstoneScree, MatWarmCliff),
        [53] = new(0.48f, 0.68f, MatSandstoneScree, MatWarmCliff),
        [10] = new(0.48f, 0.68f, MatSandstoneScree, MatWarmCliff),

        // Desert, sandstone mesa & red canyon badlands
        [33] = new(0.48f, 0.68f, MatSandstoneScree, MatRedCliff),
        [35] = new(0.48f, 0.68f, MatSandstoneScree, MatWarmCliff),
        [38] = new(0.48f, 0.68f, MatSandstoneScree, MatWarmCliff),
        [47] = new(0.48f, 0.68f, MatSandstoneScree, MatWarmCliff),
        [51] = new(0.48f, 0.68f, MatSandstoneScree, MatRedCliff),

        // Alpine snow, peaks & arctic barren ridges (leaves flat seafloor water beds < 33° completely untouched)
        [16] = new(0.57f, 0.75f, MatGlacialCliff, MatAlpineCliff),
        [24] = new(0.52f, 0.72f, MatGreyScree, MatGlacialCliff),
        [4] = new(0.55f, 0.75f, MatGlacialCliff, MatAlpineCliff),
        [17] = new(0.55f, 0.75f, MatGlacialCliff, MatAlpineCliff),
        [44] = new(0.55f, 0.75f, MatGlacialCliff, MatAlpineCliff),
    };

    /// <summary>Returns upgraded 0x13000000 bytes, or null when already upgraded.</summary>
    internal static byte[]? Upgrade(byte[] rawSurfaceDesc)
    {
        using var r = new AC2Reader(new MemoryStream(rawSurfaceDesc));
        var desc = new CSurfaceDesc(r);
        if (desc.did.id != Meadow.SurfaceDescription || r.BaseStream.Position != rawSurfaceDesc.Length)
            throw new InvalidDataException("The landscape surface description does not match the supported format.");

        // Index template MaterialGroups from native multi-layer surfaces (scree/cliff vertex colours & detail maps) so we reuse
        // authentic game shader parameters.
        var templates = new Dictionary<uint, CSurfaceDesc.MaterialGroup>();
        foreach (var surface in desc.surfaces)
            foreach (var group in surface.terrainMaterials)
                foreach (var bm in group.baseMaterials)
                    templates.TryAdd(bm.materialDid.id, group);

        var changed = false;
        foreach (var surface in desc.surfaces)
        {
            var idx = surface.surfIndex & 0x7Fu;
            if (!SurfaceStrataMap.TryGetValue(idx, out var spec)) continue;
            if (surface.terrainMaterials.Count >= 3 && MathF.Abs(surface.terrainMaterials[0].maxPitch - spec.ScreedPitch) < 0.01f)
                continue;
            if (surface.terrainMaterials.Count == 0) continue;

            var flatTemplate = surface.terrainMaterials[0];
            if (!templates.TryGetValue(spec.ScreeMaterial, out var screeTemplate) ||
                !templates.TryGetValue(spec.CliffMaterial, out var cliffTemplate))
                continue;

            var flat = CloneGroup(flatTemplate, 0f, spec.ScreedPitch);
            var scree = CloneGroup(screeTemplate, spec.ScreedPitch, spec.CliffPitch, spec.ScreeMaterial);
            var cliff = CloneGroup(cliffTemplate, spec.CliffPitch, 1f, spec.CliffMaterial);

            surface.terrainMaterials.Clear();
            surface.terrainMaterials.Add(flat);
            surface.terrainMaterials.Add(scree);
            surface.terrainMaterials.Add(cliff);
            changed = true;
        }

        return changed ? Write(desc) : null;
    }

    private static CSurfaceDesc.MaterialGroup CloneGroup(
        CSurfaceDesc.MaterialGroup src,
        float minPitch,
        float maxPitch,
        uint? forceBaseMaterial = null)
    {
        using var ms = new MemoryStream(256);
        using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
            WriteGroup(w, src);
        ms.Position = 0;
        var copy = new CSurfaceDesc.MaterialGroup(new AC2Reader(ms));
        copy.minPitch = minPitch;
        copy.maxPitch = maxPitch;
        if (forceBaseMaterial is { } matId && copy.baseMaterials.Count > 0)
        {
            var baseMat = copy.baseMaterials[0];
            baseMat.materialDid = new DataId(matId);
            baseMat.tileWidth = MathF.Max(12f, baseMat.tileWidth);
            copy.baseMaterials = [baseMat];
            copy.baseFreqCount = baseMat.frequency;
        }
        return copy;
    }

    internal static byte[] Write(CSurfaceDesc desc)
    {
        using var ms = new MemoryStream(desc.surfaces.Count * 512);
        using (var w = new BinaryWriter(ms))
        {
            w.Write(desc.version);
            w.Write(desc.did.id);
            w.Write(desc.farTextureDid.id);
            w.Write(desc.farTextureScale);
            w.Write(desc.farWaterMaterialDid.id);
            w.Write(desc.cloudTextureDid.id);
            w.Write(desc.cloudTextureScale);
            w.Write(desc.cloudScrollU);
            w.Write(desc.cloudScrollV);
            WriteSurfaceList(w, desc.surfaces);
            WriteSurfaceList(w, desc.roads);
            w.Flush();
        }
        return ms.ToArray();
    }

    private static void WriteSurfaceList(BinaryWriter w, List<CSurfaceDesc.LScapeSurfaceType> list)
    {
        w.Write(list.Count);
        foreach (var s in list)
        {
            w.Write(s.surfIndex);
            w.Write(s.terrainMaterials.Count);
            foreach (var g in s.terrainMaterials)
                WriteGroup(w, g);
            w.Write(s.emptyRoad ? 1u : 0u);
        }
    }

    private static void WriteGroup(BinaryWriter w, CSurfaceDesc.MaterialGroup g)
    {
        w.Write(g.minPitch);
        w.Write(g.maxPitch);
        w.Write(g.colorDistance);
        w.Write(g.colorInterp ? 1u : 0u);
        w.Write(g.autoEdge ? 1u : 0u);
        w.Write(g.physicsMatDid.id);
        w.Write(g.vertexColor.Count);
        foreach (var vc in g.vertexColor)
        {
            WriteRgba(w, vc.farVertexColor);
            WriteRgba(w, vc.vertexColor);
            w.Write(vc.minHue);
            w.Write(vc.maxHue);
            w.Write(vc.huePower);
            w.Write(vc.minSaturate);
            w.Write(vc.maxSaturate);
            w.Write(vc.saturatePower);
            w.Write(vc.minBrightness);
            w.Write(vc.maxBrightness);
            w.Write(vc.brightnessPower);
            w.Write(vc.frequency);
        }
        w.Write(g.vcolorFreqCount);
        WriteMats(w, g.baseMaterials, g.baseFreqCount);
        WriteAlphas(w, g.cornerAlphaTextures, g.cornerFreqCount);
        WriteAlphas(w, g.threeCornerAlphaTextures, g.threeCornerFreqCount);
        WriteAlphas(w, g.diagonalAlphaTextures, g.diagonalFreqCount);
        WriteAlphas(w, g.sideAlphaTextures, g.sideFreqCount);
        WriteMats(w, g.detailMaterials, g.detailFreqCount);
        WriteMats(w, g.bumpMaterials, g.bumpFreqCount);
    }

    private static void WriteRgba(BinaryWriter w, RGBAColor c)
    {
        w.Write((byte)Math.Round(c.r * 255));
        w.Write((byte)Math.Round(c.g * 255));
        w.Write((byte)Math.Round(c.b * 255));
        w.Write((byte)Math.Round(c.a * 255));
    }

    private static void WriteMats(BinaryWriter w, List<CSurfaceDesc.LScapeMaterialDesc> mats, float freqCount)
    {
        w.Write(mats.Count);
        foreach (var m in mats) { w.Write(m.materialDid.id); w.Write(m.frequency); w.Write(m.tileWidth); }
        w.Write(freqCount);
    }

    private static void WriteAlphas(BinaryWriter w, List<CSurfaceDesc.LScapeAlphaDesc> alphas, float freqCount)
    {
        w.Write(alphas.Count);
        foreach (var a in alphas) { w.Write(a.textureDid.id); w.Write(a.frequency); w.Write(a.tileWidth); }
        w.Write(freqCount);
    }
}
