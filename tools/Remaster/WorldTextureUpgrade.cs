using System.Drawing;
using System.Drawing.Drawing2D;
using System.Security.Cryptography;
using AC2RE.Definitions;

namespace MODAC2.Remaster;

internal static class WorldTextureUpgrade
{
    internal static object Build(DatReader source, string target, string previewFolder, HashSet<uint> colours)
    {
        var edits = new List<object>(); var descriptors = new Dictionary<uint, byte[]>();
        var upgraded = new Dictionary<uint, uint>(); var nextId = 0x41080000u; var previews = 0;
        var liveBytes = source.dids.Sum(d => (long)source.getEntry(d).size);
        Console.WriteLine($"Rebuilding world archive: {liveBytes / 1048576} MiB of live records; native 2x highest mip levels.");
        using (var writer = new NativeDatWriter(target, source))
        {
            foreach (var id in source.dids.Where(d => d.id >> 24 == 0x40).OrderBy(d => d.id))
            {
                using var input = source.getFileReader(id); var texture = new RenderTexture(input);
                if (input.BaseStream.Position != input.BaseStream.Length || texture.textureType != RenderTexture.TextureType.TWO_D || texture.levelSurfaceDids.Count == 0) continue;
                var available = texture.levelSurfaceDids.FirstOrDefault(d => source.contains(d));
                if (available == DataId.NULL || !colours.Contains(available.id)) continue;
                using var sr = source.getFileReader(available); var surface = new RenderSurface(sr);
                if (!TextureClarity.Supported(surface) || surface.width is < 4 or > 512 || surface.height is < 4 or > 512 ||
                    sr.BaseStream.Position != sr.BaseStream.Length || TextureClarity.Enhance(surface) is null) continue;
                if (!upgraded.TryGetValue(available.id, out var newId))
                {
                    while (source.contains(new DataId(nextId))) nextId++;
                    newId = nextId++; if (newId >= 0x41100000) throw new InvalidDataException("No free native world-surface identities.");
                    var replacement = TextureUpscale.Build(surface, newId);
                    writer.Add(newId, replacement, source.getEntry(available).date); upgraded.Add(available.id, newId);
                    edits.Add(new { id = $"{newId:X8}", kind = "surface-2x", sourceSurface = $"{available.id:X8}",
                        width = surface.width * 2, height = surface.height * 2, beforeSha256 = (string?)null,
                        afterSha256 = Convert.ToHexString(SHA256.HashData(replacement)) });
                    if (previews < 8 && surface.width >= 128 && surface.height >= 64)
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
                        sheet.Save(Path.Combine(previewFolder, $"world-{available.id:X8}-original-left-remastery-right.png")); previews++;
                    }
                    if (upgraded.Count % 100 == 0) Console.WriteLine($"  {upgraded.Count} high-resolution world/skin/equipment surfaces generated...");
                }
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
            foreach (var id in source.dids.OrderBy(d => d.id))
                writer.Add(id.id, descriptors.GetValueOrDefault(id.id) ?? source.readFileBytes(id), source.getEntry(id).date);
            writer.Complete();
        }
        using (var verify = new DatReader(target))
        {
            if (verify.dids.Count() != source.dids.Count() + upgraded.Count) throw new InvalidDataException("Remastered world B-tree lost records.");
            foreach (var id in source.dids)
                if (!verify.readFileBytes(id).SequenceEqual(descriptors.GetValueOrDefault(id.id) ?? source.readFileBytes(id)))
                    throw new InvalidDataException($"World archive round-trip failed: {id.id:X8}.");
        }
        Console.WriteLine($"World remastery: {upgraded.Count} new 2x surfaces; {descriptors.Count} model/material texture chains upgraded. Original lower mip levels retained.");
        return new { name = Path.GetFileName(target), records = source.dids.Count(), generatedSurfaces = upgraded.Count,
            upgradedTextures = descriptors.Count, changed = edits.Count, inputSha256 = Hash(source.datFileName), outputSha256 = Hash(target), edits };
    }

    internal static object Options(DatReader source, string target)
    {
        var replacements = RemasterOptions.Build(source, false); var edits = new List<object>();
        if (replacements.Count == 0) throw new InvalidDataException("The native in-game Texture Detail option could not be located.");
        using (var writer = new NativeDatWriter(target, source))
        {
            foreach (var id in source.dids.OrderBy(d => d.id))
            {
                var original = source.readFileBytes(id); var output = replacements.GetValueOrDefault(id.id) ?? original;
                writer.Add(id.id, output, source.getEntry(id).date);
                if (replacements.ContainsKey(id.id))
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
