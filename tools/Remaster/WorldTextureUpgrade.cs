using System.Drawing;
using System.Drawing.Drawing2D;
using System.Security.Cryptography;
using AC2RE.Definitions;

namespace MODAC2.Remaster;

internal static class WorldTextureUpgrade
{
    internal static object Build(DatReader source, string target, string previewFolder, HashSet<uint> colours, HashSet<uint>? bumps = null,
        EnvironmentGrade5? landscape = null, int grade = 4)
    {
        bumps ??= [];
        var edits = new List<object>(); var descriptors = new Dictionary<uint, byte[]>(); var cards = new Dictionary<uint, byte[]>();
        var upgraded = new Dictionary<(uint Surface, bool Environment), uint>(); var nextId = 0x41080000u; var previews = 0;
        var upgradedEnvironment = new HashSet<DataId>();
        var environmentPreviews = 0;
        var crown = HollowCrown.Records(source).Where(pair => !source.contains(new(pair.Key))).ToDictionary();
        // Armor-Ethics headgear (0.4.77): its identities are Kingsland's own; a source already holding one must hold the same record.
        var headgear = Headgear.Records(source);
        foreach (var (id, bytes) in headgear)
            if (source.contains(new(id)) && !source.readFileBytes(new DataId(id)).SequenceEqual(bytes))
                throw new InvalidDataException($"Headgear identity {id:X8} is already taken in the source archive.");
        headgear = headgear.Where(pair => !source.contains(new(pair.Key))).ToDictionary();
        var daylight = ClimateUpgrade.Daylight(source); // Armor-Ethics: the sun's fill on shaded sides (0.4.77).
        var inventoryLighting = InventoryLighting.Edit(source);
        var portalArt = landscape is null ? [] : PortalTextureGrade5.Records(source, landscape);
        int bumpMaps = 0, normalMaps = 0, landscapeBumps = 0;
        var liveBytes = source.dids.Sum(d => (long)source.getEntry(d).size);
        Console.WriteLine($"Rebuilding world archive: {liveBytes / 1048576} MiB of live records; native 2x highest mip levels.");
        using (var writer = new NativeDatWriter(target, source))
        {
            foreach (var id in source.dids.Where(d => d.id >> 24 == 0x40).OrderBy(d => d.id))
            {
                using var input = source.getFileReader(id); var texture = new RenderTexture(input);
                if (input.BaseStream.Position != input.BaseStream.Length || texture.textureType != RenderTexture.TextureType.TWO_D || texture.levelSurfaceDids.Count == 0) continue;
                var available = texture.levelSurfaceDids.FirstOrDefault(d => source.contains(d));
                // Colour (Grade 3's treatment) or, since Grade 4, a material's bump map (enlarged as data, up to 256 px sources).
                var environment = landscape?.Includes(id) == true;
                var bump = available != DataId.NULL && !environment && !colours.Contains(available.id) && bumps.Contains(available.id);
                if (available == DataId.NULL || !environment && !colours.Contains(available.id) && !bump) continue;
                using var sr = source.getFileReader(available); var surface = new RenderSurface(sr);
                // Grade 6: the landscape's, scenery's and portals' own relief maps go to 512 px sources too (TextureGrade4.LargestLandscapeSource).
                var landscapeBump = bump && grade >= 6 && landscape?.Bumps.Contains(id) == true;
                var largest = bump ? landscapeBump ? TextureGrade4.LargestLandscapeSource : TextureGrade4.LargestSource : 512;
                if (!TextureClarity.Supported(surface) || surface.width < 4 || surface.width > largest || surface.height < 4 || surface.height > largest ||
                    sr.BaseStream.Position != sr.BaseStream.Length || TextureClarity.Enhance(surface) is null) continue;
                var upgrade = (available.id, environment);
                if (!upgraded.TryGetValue(upgrade, out var newId))
                {
                    while (source.contains(new DataId(nextId))) nextId++;
                    newId = nextId++; if (newId >= 0x41100000) throw new InvalidDataException("No free native world-surface identities.");
                    var kind = TextureGrade4.BumpKind.Normals;
                    var replacement = bump ? TextureUpscale.BuildBump(surface, newId, out kind) :
                        TextureUpscale.Build(surface, newId, environment ? 1f : 0.6f);
                    if (bump) { bumpMaps++; if (kind == TextureGrade4.BumpKind.Normals) normalMaps++; if (landscapeBump && Math.Max(surface.width, surface.height) > TextureGrade4.LargestSource) landscapeBumps++; }
                    writer.Add(newId, replacement, source.getEntry(available).date); upgraded.Add(upgrade, newId);
                    edits.Add(new { id = $"{newId:X8}", kind = "surface-2x", use = bump ? kind == TextureGrade4.BumpKind.Normals ? "normal-map" : "height-map" :
                            environment ? "environment" : "colour",
                        sourceSurface = $"{available.id:X8}", width = surface.width * 2, height = surface.height * 2, beforeSha256 = (string?)null,
                        afterSha256 = Convert.ToHexString(SHA256.HashData(replacement)) });
                    if (environment && environmentPreviews < 6 && surface.width >= 64 ||
                        previews < 8 && surface.width >= 128 && surface.height >= 64 || bump && bumpMaps <= 3 && surface.width >= 64)
                    {
                        using var before = TextureClarity.Preview(surface, surface.sourceData);
                        using var rr = new AC2Reader(new MemoryStream(replacement)); var result = new RenderSurface(rr);
                        using var after = TextureClarity.Preview(result, result.sourceData);
                        using var sheet = new Bitmap(after.Width * 2, after.Height);
                        using (var g = Graphics.FromImage(sheet))
                        {
                            g.Clear(Color.FromArgb(44, 44, 44)); g.InterpolationMode = InterpolationMode.NearestNeighbor;
                            g.DrawImage(before, new Rectangle(0, 0, after.Width, after.Height)); g.DrawImageUnscaled(after, after.Width, 0);
                        }
                        sheet.Save(Path.Combine(previewFolder, $"{(environment ? "environment" : bump ? "bump" : "world")}-{available.id:X8}-original-left-remastery-right.png"));
                        if (environment) environmentPreviews++; else previews++;
                    }
                    if (upgraded.Count % 100 == 0) Console.WriteLine($"  {upgraded.Count} high-resolution world/skin/equipment surfaces generated...");
                }
                if (environment) upgradedEnvironment.Add(id);
                var levels = texture.levelSurfaceDids.ToList();
                // Some retail textures reserve the highest mip for an absent highres.dat. Fill that slot when present.
                if (!source.contains(levels[0])) levels[0] = new DataId(newId); else levels.Insert(0, new DataId(newId));
                using var stream = new MemoryStream(); using (var w = new AC2Writer(stream))
                { w.Write(id); w.Write((uint)texture.textureType); w.Write(levels, d => w.Write(d)); }
                descriptors[id.id] = stream.ToArray();
                edits.Add(new { id = $"{id.id:X8}", kind = "texture-levels", beforeSha256 = Convert.ToHexString(SHA256.HashData(source.readFileBytes(id))),
                    afterSha256 = Convert.ToHexString(SHA256.HashData(descriptors[id.id])) });
            }
            if (upgraded.Count == 0) throw new InvalidDataException("No world textures were upgraded.");
            // The loading screen's picture made Kingsland's title card (TitlePage.cs, 0.4.66; Mod-AC2 edition only).
            if (source.contains(new DataId(TitlePage.Picture)) && TitlePage.Card(source.readFileBytes(new DataId(TitlePage.Picture))) is { } card)
            {
                cards[TitlePage.Picture] = card;
                edits.Add(new { id = $"{TitlePage.Picture:X8}", kind = "title-card", beforeSha256 = Convert.ToHexString(SHA256.HashData(source.readFileBytes(new DataId(TitlePage.Picture)))),
                    afterSha256 = Convert.ToHexString(SHA256.HashData(card)) });
            }
            foreach (var (id, bytes) in daylight)
                edits.Add(new { id = $"{id:X8}", kind = "daylight", beforeSha256 = Convert.ToHexString(SHA256.HashData(source.readFileBytes(new DataId(id)))),
                    afterSha256 = Convert.ToHexString(SHA256.HashData(bytes)) });
            if (inventoryLighting is not null)
            {
                var id = new DataId(InventoryLighting.SceneId);
                cards.Add(id.id, inventoryLighting);
                edits.Add(new { id = $"{id.id:X8}", kind = "inventory-lighting", beforeSha256 = Convert.ToHexString(SHA256.HashData(source.readFileBytes(id))),
                    afterSha256 = Convert.ToHexString(SHA256.HashData(inventoryLighting)) });
            }
            foreach (var id in source.dids.OrderBy(d => d.id))
                writer.Add(id.id, cards.GetValueOrDefault(id.id) ?? descriptors.GetValueOrDefault(id.id) ?? daylight.GetValueOrDefault(id.id) ??
                    portalArt.GetValueOrDefault(id.id) ?? source.readFileBytes(id), source.getEntry(id).date);
            foreach (var (id, bytes) in portalArt)
            {
                if (!source.contains(new(id))) writer.Add(id, bytes, 0);
                edits.Add(new { id = $"{id:X8}", kind = "grade5-portal", afterSha256 = Convert.ToHexString(SHA256.HashData(bytes)) });
            }
            foreach (var (id, bytes) in crown)
            {
                writer.Add(id, bytes, 0);
                edits.Add(new { id = $"{id:X8}", kind = "hollow-crown", afterSha256 = Convert.ToHexString(SHA256.HashData(bytes)) });
            }
            foreach (var (id, bytes) in headgear)
            {
                writer.Add(id, bytes, 0);
                edits.Add(new { id = $"{id:X8}", kind = "headgear", afterSha256 = Convert.ToHexString(SHA256.HashData(bytes)) });
            }
            writer.Complete();
        }
        using (var verify = new DatReader(target))
        {
            var newPortalArt = portalArt.Keys.Count(id => !source.contains(new(id)));
            if (verify.dids.Count() != source.dids.Count() + upgraded.Count + crown.Count + headgear.Count + newPortalArt)
                throw new InvalidDataException("Remastered world B-tree lost records.");
            foreach (var id in source.dids)
                if (!verify.readFileBytes(id).SequenceEqual(cards.GetValueOrDefault(id.id) ?? descriptors.GetValueOrDefault(id.id) ??
                    daylight.GetValueOrDefault(id.id) ?? portalArt.GetValueOrDefault(id.id) ?? source.readFileBytes(id)))
                    throw new InvalidDataException($"World archive round-trip failed: {id.id:X8}.");
            foreach (var (id, bytes) in crown)
                if (!verify.readFileBytes(new DataId(id)).SequenceEqual(bytes)) throw new InvalidDataException($"Crown record round-trip failed: {id:X8}.");
            foreach (var (id, bytes) in headgear)
                if (!verify.readFileBytes(new DataId(id)).SequenceEqual(bytes)) throw new InvalidDataException($"Headgear record round-trip failed: {id:X8}.");
            foreach (var (id, bytes) in portalArt)
                if (!verify.readFileBytes(new DataId(id)).SequenceEqual(bytes)) throw new InvalidDataException($"Portal record round-trip failed: {id:X8}.");
        }
        Console.WriteLine($"World remastery: {upgraded.Count} new 2x surfaces ({bumpMaps} of them bump maps: {normalMaps} normal maps, " +
                          $"{bumpMaps - normalMaps} height maps{(grade >= 6 ? $"; {landscapeBumps} landscape, scenery or portal relief maps over {TextureGrade4.LargestSource} px at full size" : "")}); " +
                          $"{descriptors.Count} model/material texture chains upgraded. Original lower mip levels retained.");
        var environmentCoverage = landscape is null ? null : new
        {
            terrain = landscape.Terrain.Count(upgradedEnvironment.Contains),
            scenery = landscape.Scenery.Count(upgradedEnvironment.Contains),
            portals = landscape.Portals.Count(upgradedEnvironment.Contains),
            portalArt = portalArt.Count
        };
        Console.WriteLine(environmentCoverage is null ? "" :
            $"Grade 5 upgraded {environmentCoverage.terrain} terrain, {environmentCoverage.scenery} outdoor scenery and {environmentCoverage.portals} portal texture chains, with {environmentCoverage.portalArt} custom portal asset records.");
        return new { name = Path.GetFileName(target), records = source.dids.Count(), generatedSurfaces = upgraded.Count, bumpMaps, normalMaps, landscapeBumps, environmentCoverage,
            upgradedTextures = descriptors.Count, changed = edits.Count, inputSha256 = Hash(source.datFileName), outputSha256 = Hash(target), edits };
    }

    internal static object Options(DatReader source, string target, int grade = 4)
    {
        var replacements = RemasterOptions.Build(source, false, grade); var edits = new List<object>();
        if (replacements.Count == 0) throw new InvalidDataException("The native in-game Texture Detail option could not be located.");
        using (var writer = new NativeDatWriter(target, source))
        {
            foreach (var id in source.dids.OrderBy(d => d.id))
            {
                var original = source.readFileBytes(id); var output = replacements.GetValueOrDefault(id.id) ?? original;
                writer.Add(id.id, output, source.getEntry(id).date);
                if (id.id == GunBanner.Table && replacements.ContainsKey(id.id))
                {
                    if (!GunBanner.Told(output)) throw new InvalidDataException("The GUN banner failed read-back.");
                    edits.Add(new { id = $"{id.id:X8}", kind = "gun-banner", afterSha256 = Convert.ToHexString(SHA256.HashData(output)) });
                }
                else if (replacements.ContainsKey(id.id))
                {
                    using var r = new AC2Reader(new MemoryStream(output)); var table = new StringTable(r);
                    if (r.BaseStream.Position != output.Length || !table.strings.Values.Any(v => v.strings.Any(s =>
                        s.StartsWith("Remastery", StringComparison.Ordinal) || RemasterOptions.IsConnectionCredit(s))))
                        throw new InvalidDataException("Native Remastery option label failed read-back.");
                    edits.Add(new { id = $"{id.id:X8}", kind = "in-game-options", beforeSha256 = Convert.ToHexString(SHA256.HashData(original)),
                        afterSha256 = Convert.ToHexString(SHA256.HashData(output)) });
                }
            }
            writer.Complete();
        }
        using (var verify = new DatReader(target))
            foreach (var id in source.dids)
                if (!verify.readFileBytes(id).SequenceEqual(replacements.GetValueOrDefault(id.id) ?? source.readFileBytes(id)))
                    throw new InvalidDataException($"Options archive round-trip failed: {id.id:X8}.");
        return new { name = Path.GetFileName(target), records = source.dids.Count(), changed = edits.Count,
            inputSha256 = Hash(source.datFileName), outputSha256 = Hash(target), edits };
    }
    private static string Hash(string path) { using var stream = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(stream)); }
}
