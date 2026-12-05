using System.Drawing;
using System.Security.Cryptography;
using System.Text.Json;
using AC2RE.Definitions;
using MODAC2.Remaster;

if (args.Length == 1 && args[0] == "self-test") { RemasterChecks.Run(); return 0; }
if (args.Length == 2 && args[0] == "repair-native") { NativeDatRepair.Repair(args[1]); return 0; }
if (args.Length == 3 && args[0] == "repair-options") { OptionsRepair.Run(args[1], args[2]); return 0; }
if (args.Length == 2 && args[0] == "hollow-crown")
{ Console.WriteLine($"Hollow Crown records added: {HollowCrown.Apply(Path.GetFullPath(args[1]))}."); return 0; }
// Armor-Ethics (0.4.77): the coifs, hats, hoods and helms worn on every head, and the daylight fill in the skies; safe to run again.
if (args.Length == 2 && args[0] == "armor-ethics")
{
    var directory = Path.GetFullPath(args[1]);
    GradeLabel.EnsureClosed(directory);
    var result = ArmorEthics.Apply(directory);
    Console.WriteLine($"Armor-Ethics: headgear records added: {result.Added}; replaced: {result.Replaced}; daylight sky records: {result.Sky}; inventory lighting scenes: {result.Inventory}.");
    // Grade 8 (version 7 of this step): the smooth meshes cut once more (ModelGrade8). After the headgear, so a copy being brought up to date
    // is written once with each; a copy that has it is left alone. Set MODAC2_NO_MODELS=1 to keep the 2002 meshes.
    if (Environment.GetEnvironmentVariable("MODAC2_NO_MODELS") != "1")
    {
        var models = ModelGrade8.Apply(directory);
        Console.WriteLine(models.Already ? $"Grade 8 models: already in this copy ({models.Cut} meshes)." : $"Grade 8 models: {models.Cut} meshes cut, {models.Left} left as they were, +{models.Added / 1048576.0:0.0} MiB.");
    }
    if (Environment.GetEnvironmentVariable("MODAC2_NO_MEADOW") != "1")
        UpgradeLandscape(directory);
    return 0;
}
if (args.Length == 2 && args[0] == "terrain-upgrade")
{
    var directory = Path.GetFullPath(args[1]);
    GradeLabel.EnsureClosed(directory);
    var terrain = TerrainUpgrade.Apply(directory);
    Console.WriteLine(terrain.Already
        ? "Terrain geology & strata: already upgraded."
        : $"Terrain geology & strata: {terrain.LandblocksUpgraded:N0} landblocks upgraded to 5 m grid; {terrain.MoundsSmoothed:N0} vertices rounded (max {terrain.MaxShiftMetres:0.##} m); {terrain.SculptedVertices:N0} mountain/hill vertices sculpted; strata={(terrain.StrataUpdated ? "updated" : "kept")}.");
    return 0;
}
if (args.Length == 2 && args[0] == "grade10-landscape")
{
    var directory = Path.GetFullPath(args[1]);
    GradeLabel.EnsureClosed(directory);
    UpgradeLandscape(directory);
    return 0;
}
if (args.Length == 2 && args[0] == "terrain-upgrade")
{
    var directory = Path.GetFullPath(args[1]);
    GradeLabel.EnsureClosed(directory);
    var terrain = TerrainUpgrade.Apply(directory);
    Console.WriteLine(terrain.Already
        ? "Terrain geology & strata: already upgraded."
        : $"Terrain geology & strata: {terrain.LandblocksUpgraded:N0} landblocks upgraded to 5 m grid; {terrain.MoundsSmoothed:N0} vertices rounded (max {terrain.MaxShiftMetres:0.##} m); {terrain.SculptedVertices:N0} mountain/hill vertices sculpted; strata={(terrain.StrataUpdated ? "updated" : "kept")}.");
    return 0;
}

static void UpgradeLandscape(string directory)
{
    var result = Meadow.Apply(directory);
    Console.WriteLine(result.Already ? $"Grade {Meadow.Grade} landscape: already in this copy."
        : $"Grade {Meadow.Grade} landscape: {result.Textures} ground textures repainted ({result.Surfaces} new mip surfaces).");
    if (Environment.GetEnvironmentVariable("MODAC2_NO_TERRAIN") != "1" && File.Exists(Path.Combine(directory, "cell_1.dat")))
    {
        var terrain = TerrainUpgrade.Apply(directory);
        Console.WriteLine(terrain.Already
            ? "Terrain geology & strata: already at 5 m geology and multi-strata cliff rock."
            : $"Terrain geology & strata: {terrain.LandblocksUpgraded:N0} landblocks upgraded (subdiv 4, 5 m); {terrain.MoundsSmoothed:N0} mound vertices smoothed (max {terrain.MaxShiftMetres:0.##} m); {terrain.SculptedVertices:N0} slope relief vertices; strata={(terrain.StrataUpdated ? "updated" : "kept")}.");
    }
    // The grass and flowers drawn three times as far (FrillDistance.cs): the program's own six bytes, checked first.
    var frills = FrillDistance.Apply(directory);
    Console.WriteLine(FrillDistance.Of(directory) switch
    {
        FrillDistance.State.Extended => $"Grade {Meadow.Grade} grass distance: High's level {FrillDistance.HighLevel} and {FrillDistance.Factor:0}x the radius, {FrillDistance.HighLevel / 2.0 * FrillDistance.Factor:0.#}x the 2002 distance{(frills ? "" : " (already)")}.",
        FrillDistance.State.Retail => $"Grade {Meadow.Grade} grass distance: still the 2002 radius.",
        _ => $"Grade {Meadow.Grade} grass distance: this ac2client.exe is not the 2002 program the change is made for; left as it is.",
    });
    GradeLabel.Apply(directory, Meadow.Grade);
    GradeLabel.MarkGrade(directory, Meadow.Grade);
    Console.WriteLine($"Options label: Remastery Grade {Meadow.Grade}.");
}
// grass-distance CLIENT on|off: Grade 10's far grass in a copy's own program (FrillDistance.cs), switched at Play by the Player's Remastery choice
// (4 December 2026, your "add disable remastery and enable remastery grade 1 to 10"): on for Grade 10, off (the 2002 distance) below it.
if (args.Length == 3 && args[0] == "grass-distance" && args[2] is "on" or "off")
{
    var copy = Path.GetFullPath(args[1]);
    GradeLabel.EnsureClosed(copy);
    var changed = args[2] == "on" ? FrillDistance.Apply(copy) : FrillDistance.Restore(copy);
    Console.WriteLine(FrillDistance.Of(copy) switch
    {
        FrillDistance.State.Extended => $"Grass distance: far (Grade 10){(changed ? ", changed" : "")}.",
        FrillDistance.State.Retail => $"Grass distance: the 2002 distance{(changed ? ", changed" : "")}.",
        _ => "Grass distance: this ac2client.exe is not the 2002 program the change is made for; left as it is.",
    });
    return 0;
}
// grade-label CLIENT [GRADE]: the game's Options window names the grade the copy holds (GradeLabel.cs); without GRADE, the copy's own.
if (args.Length is 2 or 3 && args[0] == "grade-label")
{
    var copy = Path.GetFullPath(args[1]);
    var wanted = args.Length == 3 ? int.Parse(args[2]) : GradeLabel.Of(copy);
    Console.WriteLine(GradeLabel.Apply(copy, wanted) ? $"PASS: the Options window now reads Remastery Grade {wanted}." : $"PASS: the Options window already reads Remastery Grade {wanted}.");
    return 0;
}
// The GUN banner (2 December 2026): the line the game says at every start, made true; safe to run again.
if (args.Length == 2 && args[0] == "gun-banner")
{ Console.WriteLine($"GUN banner: {(GunBanner.Apply(Path.GetFullPath(args[1])) ? "replaced" : "already as wanted")}."); return 0; }
if (args.Length == 2 && args[0] == "native-check")
{ MODAC2.WorldCraft.ClientArchiveCheck.Verify(args[1], (percent, detail) => Console.WriteLine($"{percent}% {detail}")); return 0; }
if (args.Length == 3 && args[0] == "climate") { ClimateUpgrade.Apply(args[1], args[2]); return 0; }
// Dynamic weather (0.5.6): weather CLIENT CLEAR SHOWER MIST DRIZZLE STORM writes the weather days and the sky list's weights into a
// Remastery copy (Weather.cs); audit-weather GAME prints the sky list of any game folder.
if (args.Length == 7 && args[0] == "weather")
{
    var w = args.Skip(2).Select(a => float.Parse(a, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
    return Weather.Apply(args[1], new Weather.Weights(w[0], w[1], w[2], w[3], w[4]));
}
if (args.Length == 2 && args[0] == "audit-weather") return Weather.Audit(args[1]);
// Grade 8 (2 December 2026): audit-models GAME cuts every mesh in memory and reads it back; writes nothing.
if (args.Length == 2 && args[0] == "audit-models") return ModelGrade8.Audit(args[1]);
if (args.Length >= 3 && args[0] == "preview-models")
    return ModelGrade8.Preview(args[1], args[2], args.Skip(3).Select(a => Convert.ToUInt32(a.Replace("0x", ""), 16)));
// grade8-models DIR: the cut meshes written into a generated Remastery copy (the game closed); safe to run again.
if (args.Length == 2 && args[0] == "grade8-models")
{
    var result = ModelGrade8.Apply(Path.GetFullPath(args[1]));
    Console.WriteLine(result.Already ? $"Grade 8 models: already in this copy ({result.Cut} meshes)." : $"Grade 8 models: {result.Cut} meshes cut, {result.Left} left as they were, +{result.Added / 1048576.0:0.0} MiB.");
    return 0;
}
if (args.Length == 2 && args[0] == "audit-maps")
{
    using var dat = new DatReader(Path.Combine(args[1], "portal.dat"));
    MaterialTextures.Read(dat).AuditMaps(dat);
    return 0;
}
// Remastery grade 2: let a generated client use 4 GB (see LargeAddress.cs); safe to run again.
if (args.Length == 2 && args[0] == "large-address")
{
    Console.WriteLine(LargeAddress.Apply(args[1]) ? "PASS: the client may now use 4 GB of memory (large address aware)."
                                                 : "PASS: the client was already large address aware.");
    return 0;
}
if (args.Length == 2 && args[0] == "audit-coverage") { CoverageAudit.Run(Path.GetFullPath(args[1])); return 0; }
if (args.Length == 2 && args[0] == "audit-ui-scenes") { UiSceneAudit.Run(Path.GetFullPath(args[1])); return 0; }
if (args.Length == 2 && args[0] == "audit-ui-layouts") { UiSceneAudit.Layouts(Path.GetFullPath(args[1])); return 0; }
if (args.Length >= 3 && args[0] == "audit-entity-classes") { EntityClassAudit.Run(Path.GetFullPath(args[1]), args.Skip(2)); return 0; }
if (args.Length == 2 && args[0] == "audit-climate")
{ using var dat = new DatReader(Path.Combine(args[1], "portal.dat")); ClimateUpgrade.Records(dat, null); return 0; }
if (args.Length > 1 && args[0] == "audit-options")
{
    using var language = new DatReader(Path.Combine(args[1], "local_English.dat")); RemasterOptions.Build(language, true); return 0;
}
// story-text <client folder> <shards.json>: the Story scenes' subtitles written into the copy's local_English.dat (StoryText).
if (args.Length == 3 && args[0] == "story-text")
{
    Console.WriteLine(JsonSerializer.Serialize(StoryText.Apply(Path.GetFullPath(args[1]), Path.GetFullPath(args[2]))));
    return 0;
}
// title-page <client folder> [card.png]: an existing copy's loading screen made Kingsland's title page (TitlePage; a new build has it).
if (args.Length is 2 or 3 && args[0] == "title-page")
{
    Console.WriteLine(JsonSerializer.Serialize(TitlePage.Apply(Path.GetFullPath(args[1]), args.Length == 3 ? Path.GetFullPath(args[2]) : null)));
    return 0;
}
// title-card <installed game or client folder> <card.png>: the loading screen's title card as it would be made, written nowhere
// but to the picture.
if (args.Length == 3 && args[0] == "title-card")
{
    using var dat = new DatReader(Path.Combine(args[1], "portal.dat"));
    if (TitlePage.Card(dat.readFileBytes(new DataId(TitlePage.Picture))) is not { } card)
    { Console.WriteLine("That picture is not the 2002 data's (already the card?), or this is not the Mod-AC2 edition."); return 1; }
    using var reader = new AC2Reader(new MemoryStream(card)); var surface = new RenderSurface(reader);
    using var bitmap = TextureClarity.Preview(surface, surface.sourceData);
    bitmap.Save(args[2]);
    Console.WriteLine($"The title card: {args[2]}");
    return 0;
}
// title-page-check <installed game>: what the title page would make of the installed game's loading screen, written nowhere.
if (args.Length == 2 && args[0] == "title-page-check")
{
    using var language = new DatReader(Path.Combine(args[1], "local_English.dat"));
    var edited = TitlePage.Edit(language.readFileBytes(new DataId(TitlePage.Table)));
    if (edited is null) { Console.WriteLine("No loading-screen line to change (already the title page, or not the Mod-AC2 edition)."); return 1; }
    using var reader = new AC2Reader(new MemoryStream(edited)); var table = new StringTable(reader);
    foreach (var (key, entry) in table.strings)
        foreach (var text in entry.strings.Where(TitlePage.IsTitle)) Console.WriteLine($"{key.id:X8}: {text.Replace("\n", " | ")}");
    return 0;
}
// list-surfaces <game or client folder> [least width]: the large pictures (render surfaces 0x41...) of portal.dat and
// local_English.dat, with their size and format (the interface's screens are among them).
if (args.Length is 2 or 3 && args[0] == "list-surfaces")
{
    var least = args.Length == 3 ? int.Parse(args[2]) : 512;
    foreach (var name in new[] { "portal.dat", "local_English.dat" })
    {
        using var dat = new DatReader(Path.Combine(args[1], name));
        foreach (var id in dat.dids.Where(d => d.id >> 24 == 0x41))
        {
            try
            {
                var raw = dat.readFileBytes(id);
                int width, height; string format;
                if (raw.Length > 24 && BitConverter.ToUInt32(raw, 16) == 500)
                { using var jpeg = new Bitmap(new MemoryStream(raw, 24, BitConverter.ToInt32(raw, 20))); (width, height, format) = (jpeg.Width, jpeg.Height, "JPEG (500)"); }
                else
                { using var reader = new AC2Reader(new MemoryStream(raw)); var surface = new RenderSurface(reader); (width, height, format) = ((int)surface.width, (int)surface.height, surface.pixelFormat.ToString()); }
                if (width >= least) Console.WriteLine($"{name} {id.id:X8} {width}x{height} {format} {raw.Length} bytes");
            }
            catch (Exception e) when (e is InvalidDataException or EndOfStreamException or ArgumentException or IOException) { }
        }
    }
    return 0;
}
// dump-surface <game or client folder> <surface id, hex> <out.png>: a render surface decoded to a picture, with its format (to
// compare a client copy's surface with the installed game's).
if (args.Length == 4 && args[0] == "dump-surface")
{
    using var surfaces = new DatReader(Path.Combine(args[1], "portal.dat"));
    var surfaceId = new DataId(Convert.ToUInt32(args[2].Replace("0x", ""), 16));
    var raw = surfaces.readFileBytes(surfaceId);
    // A story picture is a JPEG (format 500, its size in the JPEG itself): written out as it is.
    if (BitConverter.ToUInt32(raw, 16) == 500)
    {
        File.WriteAllBytes(Path.ChangeExtension(args[3], ".jpg"), raw.AsSpan(24, BitConverter.ToInt32(raw, 20)).ToArray());
        using var jpeg = new Bitmap(Path.ChangeExtension(args[3], ".jpg"));
        Console.WriteLine($"{surfaceId.id:X8}: JPEG {jpeg.Width}x{jpeg.Height}, {raw.Length} bytes, SHA-256 {Convert.ToHexString(SHA256.HashData(raw))[..16]}");
        return 0;
    }
    using var surfaceReader = new AC2Reader(new MemoryStream(raw));
    var surface = new RenderSurface(surfaceReader);
    using var picture = TextureClarity.Preview(surface, surface.sourceData);
    picture.Save(args[3]);
    Console.WriteLine($"{surfaceId.id:X8}: {surface.width}x{surface.height} {surface.pixelFormat}, {raw.Length} bytes, SHA-256 {Convert.ToHexString(SHA256.HashData(raw))[..16]}");
    return 0;
}
// find-text <installed game> <word>: every string of the game's own text (local_English.dat) that holds the word, with its table.
if (args.Length == 3 && args[0] == "find-text")
{
    using var language = new DatReader(Path.Combine(args[1], "local_English.dat"));
    foreach (var id in language.dids.Where(d => d.id >> 24 == 0x25))
    {
        try
        {
            using var reader = new AC2Reader(new MemoryStream(language.readFileBytes(id))); var table = new StringTable(reader);
            foreach (var (key, entry) in table.strings)
                foreach (var text in entry.strings.Where(s => s.Contains(args[2], StringComparison.OrdinalIgnoreCase)))
                    Console.WriteLine($"{id.id:X8} {key:X8}: {text.Replace("\n", " | ")}");
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or ArgumentException) { }
    }
    return 0;
}
if (args.Length < 2 || args[0] is not ("audit" or "build" or "build-grade5" or "build-grade6" or "build-grade7" or "verify"))
{
    Console.WriteLine("Remaster audit <installed game> [report.json]\nRemaster build <installed game> <new client folder>\nRemaster build-grade5 <installed game> <new client folder>\nRemaster build-grade6 <installed game> <new client folder>\nRemaster verify <remastered client folder>"); return 2;
}
try
{
    return RunArchiveCommand(args);
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
{
    Console.Error.WriteLine($"Remaster {args[0]} failed. {ex.Message}");
    return 1;
}

static int RunArchiveCommand(string[] args)
{
    var source = Path.GetFullPath(args[1]);
    var build = args[0] is "build" or "build-grade5" or "build-grade6" or "build-grade7";
    var grade = args[0] switch { "build-grade7" => 7, "build-grade6" => 6, "build-grade5" => 5, _ => 4 };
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
        var materials = Path.GetFileName(path).Equals("portal.dat", StringComparison.OrdinalIgnoreCase) ? MaterialTextures.Read(dat) : null;
        var colourSurfaces = materials?.ColourSurfaces ?? new HashSet<uint>();
        if (build && materials is not null)
        {
            // Grade 3's colour surfaces and, since Grade 4, the materials' bump maps (TextureGrade4).
            // Grade 5's landscape, outdoor scenery and portal textures; Grade 6 keeps them and adds their relief at full size.
            var environment = grade >= 5 ? EnvironmentGrade5.Read(dat, source) : null;
            archives.Add(WorldTextureUpgrade.Build(dat, Path.Combine(output, Path.GetFileName(path)), Path.Combine(output, "remaster-previews"),
                colourSurfaces, materials.BumpSurfaces, environment, grade)); continue;
        }
        if (build && Path.GetFileName(path).Equals("local_English.dat", StringComparison.OrdinalIgnoreCase))
        {
            archives.Add(WorldTextureUpgrade.Options(dat, Path.Combine(output, Path.GetFileName(path)), grade)); continue;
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
    // (The manifest keeps its first grade's file name, remaster-grade1.json, which "verify" and the launcher read.)
    var report = new { grade, version = "0.4.59", createdUtc = DateTimeOffset.UtcNow,
        treatment = "New 2x colour texture levels (Lanczos-3, detail by content, fitted compression: Grade 3) and, since Grade 4, the materials' " +
                    "bump maps at 2x too, enlarged as data (normals unit length again, heights as heights, never sharpened); native in-game " +
                    "Remastery texture selector. Original lower levels retained." +
                    (grade >= 5 ? " Stronger alpha-preserving local detail on native landscape textures, outdoor scenery such as rocks, and portal models." : "") +
                    (grade >= 6 ? " Grade 6: the landscape's, scenery's and portals' relief maps up to 512 px enlarged to 1024 px as well; the game's anisotropic filtering " +
                                  "and cloud shadows are switched on at Play (ui/GamePreferences.cs)." : "") +
                    (grade >= 7 ? " Grade 7: lighting and atmosphere. The inventory figure's own lights (six, one along each axis in each sense, so every side of the figure is lit " +
                                  "in the dark places too) and, with the graphics layer's Grade 7 preset, shadows lifted so a dark place keeps its shapes. The textures are Grade 6's: the " +
                                  "people's, creatures' and equipment's colour surfaces up to 512 px are already 2x, and the larger ones cannot grow within portal.dat's 2 GiB." : ""),
        option = $"Options > Client > Graphics Options > Remastery Grade {grade}. The highest texture detail uses the new levels. Lower settings use the original ones.",
        coverage = new[] { "players and enemies' skins", "world art", "props", "houses", "trees", "stones", "terrain", "weapons", "shields", "staves", "bows",
                           "the materials' bump maps (the relief the lighting draws)" },
        pending = new[] { "replacement 3D geometry", "renderer shader integration", "real-client visual and performance validation" }, archives };
    var reportPath = build ? Path.Combine(output, "remaster-grade1.json") : args.Length > 2 ? Path.GetFullPath(args[2]) : "";
    if (reportPath.Length > 0) File.WriteAllText(reportPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    Console.WriteLine(build ? $"Built and verified local client: {output}" : "Audit complete; no game files changed.");
    return 0;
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
