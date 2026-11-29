using System.Drawing;
using System.Security.Cryptography;
using System.Text.Json;
using AC2RE.Definitions;
using MODAC2.Remaster;

if (args.Length == 1 && args[0] == "self-test") { RemasterChecks.Run(); return 0; }
if (args.Length == 2 && args[0] == "repair-native") { NativeDatRepair.Repair(args[1]); return 0; }
if (args.Length == 3 && args[0] == "repair-options") { OptionsRepair.Run(args[1], args[2]); return 0; }
if (args.Length == 2 && args[0] == "native-check")
{ MODAC2.WorldCraft.ClientArchiveCheck.Verify(args[1], (percent, detail) => Console.WriteLine($"{percent}% {detail}")); return 0; }
if (args.Length == 3 && args[0] == "climate") { ClimateUpgrade.Apply(args[1], args[2]); return 0; }
// Remastery grade 2: let a generated client use 4 GB (see LargeAddress.cs); safe to run again.
if (args.Length == 2 && args[0] == "large-address")
{
    Console.WriteLine(LargeAddress.Apply(args[1]) ? "PASS: the client may now use 4 GB of memory (large address aware)."
                                                 : "PASS: the client was already large address aware.");
    return 0;
}
if (args.Length == 2 && args[0] == "audit-climate")
{ using var dat = new DatReader(Path.Combine(args[1], "portal.dat")); ClimateUpgrade.Records(dat, null); return 0; }
if (args.Length > 1 && args[0] == "audit-options")
{
    using var language = new DatReader(Path.Combine(args[1], "local_English.dat")); RemasterOptions.Build(language, true); return 0;
}
if (args.Length < 2 || args[0] is not ("audit" or "build" or "verify"))
{
    Console.WriteLine("Remaster audit <installed game> [report.json]\nRemaster build <installed game> <new client folder>\nRemaster verify <remastered client folder>"); return 2;
}
var source = Path.GetFullPath(args[1]);
var build = args[0] == "build";
if (args[0] == "verify")
{
    var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(source, "remaster-grade1.json")));
    foreach (var entry in manifest.RootElement.GetProperty("archives").EnumerateArray())
    {
        var path = Path.Combine(source, entry.GetProperty("name").GetString()!);
        using var input = File.OpenRead(path);
        if (Convert.ToHexString(SHA256.HashData(input)) != entry.GetProperty("outputSha256").GetString())
            throw new InvalidDataException($"Changed or incomplete remastered archive: {path}");
        if (entry.GetProperty("name").GetString() is "portal.dat" or "local_English.dat")
        { using var nativeTree = new DatReader(path); NativeDatRepair.Validate(nativeTree); }
        if (entry.TryGetProperty("generatedSurfaces", out var surfaceCount))
        {
            using var native = new DatReader(path);
            foreach (var change in entry.GetProperty("edits").EnumerateArray())
            {
                var id = new DataId(Convert.ToUInt32(change.GetProperty("id").GetString(), 16));
                using var record = native.getFileReader(id);
                if (change.GetProperty("kind").GetString() == "surface-2x")
                {
                    var s = new RenderSurface(record);
                    using var originalReader = native.getFileReader(new DataId(Convert.ToUInt32(change.GetProperty("sourceSurface").GetString(), 16)));
                    var old = new RenderSurface(originalReader);
                    if (s.width != old.width * 2 || s.height != old.height * 2 || s.pixelFormat != old.pixelFormat || record.BaseStream.Position != record.BaseStream.Length)
                        throw new InvalidDataException($"Invalid native 2x surface: {id.id:X8}.");
                }
                else if (change.GetProperty("kind").GetString() == "texture-levels")
                {
                    var texture = new RenderTexture(record);
                    using var top = native.getFileReader(texture.levelSurfaceDids[0]);
                    var level = new RenderSurface(top);
                    foreach (var lower in texture.levelSurfaceDids.Skip(1).Where(native.contains))
                    {
                        using var lowerReader = native.getFileReader(lower); var next = new RenderSurface(lowerReader);
                        if (next.width > level.width || next.height > level.height) throw new InvalidDataException($"Texture levels are out of order: {id.id:X8}.");
                        level = next;
                    }
                }
            }
            Console.WriteLine($"PASS: {surfaceCount.GetInt32()} new surfaces have native 2x dimensions and ordered texture levels.");
        }
        if (args.Length > 2)
        {
            var originalPath = Path.Combine(Path.GetFullPath(args[2]), entry.GetProperty("name").GetString()!);
            using (var baseline = File.OpenRead(originalPath))
                if (Convert.ToHexString(SHA256.HashData(baseline)) != entry.GetProperty("inputSha256").GetString())
                    throw new InvalidDataException("The supplied original installation does not match the build baseline.");
            using var before = new DatReader(originalPath); using var after = new DatReader(path);
            var edits = entry.GetProperty("edits").EnumerateArray().ToDictionary(e => Convert.ToUInt32(e.GetProperty("id").GetString(), 16));
            if (!before.dids.Select(d => d.id).Concat(edits.Keys).ToHashSet().SetEquals(after.dids.Select(d => d.id))) throw new InvalidDataException("Unexpected archive identity change.");
            foreach (var id in before.dids)
            {
                var original = before.readFileBytes(id); var generated = after.readFileBytes(id);
                if (!edits.ContainsKey(id.id) && !original.SequenceEqual(generated))
                    throw new InvalidDataException($"An unrelated record changed: {id.id:X8}.");
                if (edits.TryGetValue(id.id, out var edit) && Convert.ToHexString(SHA256.HashData(generated)) != edit.GetProperty("afterSha256").GetString())
                    throw new InvalidDataException($"An enhanced record does not match its manifest: {id.id:X8}.");
            }
            foreach (var edit in edits)
                if (Convert.ToHexString(SHA256.HashData(after.readFileBytes(new DataId(edit.Key)))) != edit.Value.GetProperty("afterSha256").GetString())
                    throw new InvalidDataException($"Generated record does not match its manifest: {edit.Key:X8}.");
        }
    }
    Console.WriteLine("PASS: every generated archive matches its recorded SHA-256."); return 0;
}
var output = build && args.Length > 2 ? Path.GetFullPath(args[2]) : "";
if (!Directory.Exists(source) || !File.Exists(Path.Combine(source, "ac2client.exe"))) throw new InvalidDataException("Choose the installed game directory.");
if (build)
{
    if (output.Length == 0 || Directory.Exists(output) || File.Exists(output)) throw new InvalidDataException("Build requires a new output directory; existing clients are never overwritten.");
    if (output.StartsWith(source.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("The output must be outside the installed game directory.");
    Directory.CreateDirectory(output);
    foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
    {
        var target = Path.Combine(output, Path.GetRelativePath(source, file)); Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(file, target);
    }
    LargeAddress.Apply(output); // grade 2: the 2x textures need more than the 2 GB a plain 32-bit program gets
    Directory.CreateDirectory(Path.Combine(output, "remaster-previews"));
}
var archives = new List<object>();
var previews = 0;
foreach (var path in Directory.EnumerateFiles(source, "*.dat").Where(p => !Path.GetFileName(p).Equals("Country.dat", StringComparison.OrdinalIgnoreCase)).Order())
{
    using var dat = new DatReader(path);
    var counts = new Dictionary<string, int>(); var changed = new List<object>();
    var colourSurfaces = Path.GetFileName(path).Equals("portal.dat", StringComparison.OrdinalIgnoreCase) ? ColourSurfaces(dat) : new HashSet<uint>();
    if (build && Path.GetFileName(path).Equals("portal.dat", StringComparison.OrdinalIgnoreCase))
    {
        archives.Add(WorldTextureUpgrade.Build(dat, Path.Combine(output, Path.GetFileName(path)), Path.Combine(output, "remaster-previews"), colourSurfaces)); continue;
    }
    if (build && Path.GetFileName(path).Equals("local_English.dat", StringComparison.OrdinalIgnoreCase))
    {
        archives.Add(WorldTextureUpgrade.Options(dat, Path.Combine(output, Path.GetFileName(path)))); continue;
    }
    // Cell archive IDs are geographic, so an outdoor cell can also begin with 0x41. Only portal.dat holds these surfaces.
    var candidates = Path.GetFileName(path).Equals("portal.dat", StringComparison.OrdinalIgnoreCase)
        ? dat.dids.Where(d => d.id >> 24 == 0x41).OrderBy(d => d.id).ToArray() : [];
    FileStream? writer = build ? new FileStream(Path.Combine(output, Path.GetFileName(path)), FileMode.Open, FileAccess.ReadWrite, FileShare.None) : null;
    using (writer)
    {
        foreach (var id in candidates)
        {
            var raw = dat.readFileBytes(id);
            if (raw.Length < 24) continue;
            if (BitConverter.ToUInt32(raw) != id.id || BitConverter.ToUInt32(raw, 20) > raw.Length - 24)
            {
                counts["2002-layout-unrecognized"] = counts.GetValueOrDefault("2002-layout-unrecognized") + 1;
                if (counts["2002-layout-unrecognized"] == 1) Console.WriteLine($"Surface sample {id.id:X8}: {Convert.ToHexString(raw.AsSpan(0, Math.Min(64, raw.Length)))} ({raw.Length} bytes)");
                continue;
            }
            using var reader = new AC2Reader(new MemoryStream(raw));
            var surface = new RenderSurface(reader);
            if (surface.did != id || reader.BaseStream.Position != raw.Length || surface.sourceData.Length != surface.imageSize) continue;
            var format = surface.pixelFormat.ToString(); counts[format] = counts.GetValueOrDefault(format) + 1;
            // Grade 1 changes world colour surfaces only. UI/localized art and tiny mip levels retain their exact bytes.
            if (!build || !colourSurfaces.Contains(id.id) || id.id >= 0x41100000 || surface.width < 16 || surface.height < 16 || TextureClarity.Enhance(surface) is not { } pixels || pixels.SequenceEqual(surface.sourceData)) continue;
            var replacement = (byte[])raw.Clone(); pixels.CopyTo(replacement, 24);
            WriteRecord(writer!, dat, dat.getEntry(id), replacement);
            changed.Add(new { id = $"{id.id:X8}", surface.width, surface.height, format,
                beforeSha256 = Convert.ToHexString(SHA256.HashData(raw)), afterSha256 = Convert.ToHexString(SHA256.HashData(replacement)) });
            if (previews < 6 && surface.width >= 128 && surface.height >= 128)
            {
                using var before = TextureClarity.Preview(surface, surface.sourceData); using var after = TextureClarity.Preview(surface, pixels);
                using var sheet = new Bitmap(before.Width * 2, before.Height);
                using (var g = Graphics.FromImage(sheet)) { g.Clear(Color.FromArgb(44, 44, 44)); g.DrawImageUnscaled(before, 0, 0); g.DrawImageUnscaled(after, before.Width, 0); }
                sheet.Save(Path.Combine(output, "remaster-previews", $"{Path.GetFileNameWithoutExtension(path)}-{id.id:X8}-before-after.png")); previews++;
            }
        }
        writer?.Flush(true);
    }
    // Verify record contents through a fresh archive reader, not through the writer's offsets.
    if (build)
    {
        using var verify = new DatReader(Path.Combine(output, Path.GetFileName(path)));
        foreach (var item in changed)
        {
            var json = JsonSerializer.SerializeToElement(item); var id = Convert.ToUInt32(json.GetProperty("id").GetString(), 16);
            var bytes = verify.readFileBytes(new DataId(id));
            if (Convert.ToHexString(SHA256.HashData(bytes)) != json.GetProperty("afterSha256").GetString()) throw new InvalidDataException($"Archive verification failed for {id:X8}.");
        }
    }
    string Hash(string file) { using var stream = File.OpenRead(file); return Convert.ToHexString(SHA256.HashData(stream)); }
    archives.Add(new { name = Path.GetFileName(path), records = dat.dids.Count(), surfaces = candidates.Length, colourSurfaces = colourSurfaces.Count, formats = counts,
        changed = changed.Count, inputSha256 = Hash(path), outputSha256 = build ? Hash(Path.Combine(output, Path.GetFileName(path))) : null, edits = changed });
    Console.WriteLine($"{Path.GetFileName(path)}: {candidates.Length} surfaces, {string.Join(", ", counts.Select(c => $"{c.Key}: {c.Value}"))}; {changed.Count} enhanced.");
}
var report = new { grade = 1, version = "0.4.36", createdUtc = DateTimeOffset.UtcNow,
    treatment = "New 2x colour texture levels with edge sharpening; native in-game Remastery texture selector; original lower levels retained.",
    option = "Options > Client > Graphics Options > Remastery: High enables Grade 1; lower texture detail uses original levels.",
    coverage = new[] { "players and enemies' skins", "world art", "props", "houses", "trees", "stones", "terrain", "weapons", "shields", "staves", "bows" },
    pending = new[] { "replacement 3D geometry", "renderer shader integration", "dynamic climate", "real-client visual and performance validation" }, archives };
var reportPath = build ? Path.Combine(output, "remaster-grade1.json") : args.Length > 2 ? Path.GetFullPath(args[2]) : "";
if (reportPath.Length > 0) File.WriteAllText(reportPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine(build ? $"Built and verified local client: {output}" : "Audit complete; no game files changed.");
return 0;

static HashSet<uint> ColourSurfaces(DatReader dat)
{
    var colour = new HashSet<uint>(); var dataMaps = new HashSet<uint>();
    foreach (var id in dat.dids.Where(d => d.id >> 24 == 0x30))
    {
        using var reader = dat.getFileReader(id);
        if (reader.BaseStream.Length < 8) continue;
        reader.ReadUInt32(); var count = reader.ReadUInt32(); reader.BaseStream.Position = 0;
        if (count > 64) continue;
        try
        {
            var modifier = new MaterialModifier(reader);
            if (reader.BaseStream.Position != reader.BaseStream.Length) continue;
            foreach (var p in modifier.properties.Where(p => p.dataType == RMDataType.TEXTURE && dat.contains(p.valTextureDid)))
            {
                using var textureReader = dat.getFileReader(p.valTextureDid);
                var texture = new RenderTexture(textureReader);
                if (textureReader.BaseStream.Position != textureReader.BaseStream.Length) continue;
                var target = (uint)p.nameId is >= 3000 and <= 3007 or 3009 or 3010 or 3014 ? colour : dataMaps;
                foreach (var surface in texture.levelSurfaceDids) target.Add(surface.id);
            }
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or ArgumentException) { }
    }
    colour.ExceptWith(dataMaps); // A surface shared with a normal/specular/data map must keep its original numeric values.
    Console.WriteLine($"Material audit: {colour.Count} colour surfaces; {dataMaps.Count} protected data-map surfaces.");
    return colour;
}

static void WriteRecord(FileStream output, DatReader original, BTEntry entry, byte[] bytes)
{
    if (bytes.Length != entry.size) throw new InvalidDataException("Grade 1 may not resize archive records.");
    var offset = entry.offset; var position = 0; var visited = new HashSet<uint>();
    while (position < bytes.Length)
    {
        if (!visited.Add(offset) || offset == 0 || offset + original.header.fileInfo.blockSize > output.Length)
            throw new InvalidDataException("Invalid archive block chain.");
        original.data.BaseStream.Position = offset;
        var next = original.data.ReadUInt32();
        if ((next & DatReader.BLOCK_FREE_FLAG) != 0) throw new InvalidDataException("Cannot write a free archive block.");
        var length = Math.Min(bytes.Length - position, (int)original.header.fileInfo.blockSize - 4);
        output.Position = offset + 4; output.Write(bytes, position, length); position += length; offset = next;
    }
}
