using System.Security.Cryptography;
using System.Text.Json.Nodes;
using AC2RE.Definitions;
using MODAC2.WorldCraft;

namespace MODAC2.Remaster;

/// <summary>
/// The grade the game's own Options window names (Options > Client > Graphics Options > "Remastery Grade N"), kept to the grade the copy
/// holds (4 December 2026, your picture of a Grade 9 copy still reading "Remastery Grade 7": the Player's Grade 9 step marked the copy's
/// graphics-layer.json but left the label the copy was made with). <c>Remaster grade-label CLIENT [GRADE]</c>; the <c>armor-ethics</c>
/// step (the Grade 9 step) runs it with 9.
/// </summary>
internal static class GradeLabel
{
    /// <summary>The grade a copy holds: the higher of what its remaster-grade1.json and its graphics-layer.json say (Grade 9 is recorded
    /// only in the layer's file), 4 when neither says.</summary>
    internal static int Of(string directory)
    {
        var grade = 0;
        foreach (var file in new[] { "remaster-grade1.json", "graphics-layer.json" })
            try
            {
                if (JsonNode.Parse(File.ReadAllText(Path.Combine(directory, file)))?["grade"]?.GetValue<int>() is int g) grade = Math.Max(grade, g);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException or FormatException) { }
        return grade == 0 ? 4 : Math.Clamp(grade, 1, Meadow.Grade);
    }

    internal static void MarkGrade(string directory, int grade)
    {
        foreach (var name in new[] { "remaster-grade1.json", "graphics-layer.json" })
        {
            var path = Path.Combine(directory, name);
            if (!File.Exists(path)) continue;
            var manifest = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            if (manifest["grade"]?.GetValue<int>() >= grade) continue;
            manifest["grade"] = grade;
            var temporary = path + ".grade.tmp";
            File.WriteAllText(temporary, manifest.ToJsonString(CraftDocument.Json));
            File.Move(temporary, path, overwrite: true);
        }
    }

    internal static void EnsureClosed(string directory)
    {
        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        foreach (var process in System.Diagnostics.Process.GetProcessesByName("ac2client"))
            using (process)
                if (Path.GetDirectoryName(process.MainModule?.FileName)?.Equals(folder, StringComparison.OrdinalIgnoreCase) == true)
                    throw new IOException("Close the game of this copy before updating its archives.");
    }

    /// <summary>
    /// The option's label and tooltip of an existing copy rewritten for <paramref name="grade"/>: only the changed records of local_English.dat,
    /// everything else as it was, the manifest told the new hashes. False when the copy already names that grade. The copy's game closed.
    /// </summary>
    internal static bool Apply(string directory, int grade)
    {
        var manifestPath = Path.Combine(directory, "remaster-grade1.json");
        if (!File.Exists(manifestPath)) throw new InvalidDataException("Choose a generated Remastery client folder.");
        EnsureClosed(directory);
        var path = Path.Combine(directory, "local_English.dat"); var temporary = path + ".grade-label.tmp";
        Dictionary<uint, byte[]> changed;
        Dictionary<uint, string> before;
        using (var source = new DatReader(path))
        {
            changed = RemasterOptions.Build(source, false, grade)
                .Where(p => source.contains(new DataId(p.Key)) && !source.readFileBytes(new DataId(p.Key)).SequenceEqual(p.Value))
                .ToDictionary(p => p.Key, p => p.Value);
            if (changed.Count == 0) return false;
            before = changed.Keys.ToDictionary(id => id, id => Convert.ToHexString(SHA256.HashData(source.readFileBytes(new DataId(id)))));
            File.Copy(path, temporary, overwrite: true);
            using (var writer = new NativeDatWriter(temporary, source, append: true))
            {
                foreach (var id in source.dids) if (!changed.ContainsKey(id.id)) writer.AddExisting(source.getEntry(id));
                foreach (var (id, bytes) in changed) writer.Add(id, bytes, source.getEntry(new DataId(id)).date);
                writer.Complete();
            }
            using var verify = new DatReader(temporary);
            if (verify.dids.Count() != source.dids.Count() || source.dids.Any(id => !verify.contains(id)) ||
                changed.Any(p => !verify.readFileBytes(new DataId(p.Key)).SequenceEqual(p.Value)) ||
                !changed.Keys.Any(id => Names(verify.readFileBytes(new DataId(id)), grade)))
                throw new InvalidDataException($"The Remastery Grade {grade} label did not round-trip through the DAT archive.");
            NativeDatRepair.Validate(verify);
        }
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        var archive = manifest["archives"]!.AsArray().SingleOrDefault(a => a!["name"]!.GetValue<string>() == "local_English.dat");
        if (archive is not null)
        {
            using (var stream = File.OpenRead(temporary)) archive["outputSha256"] = Convert.ToHexString(SHA256.HashData(stream));
            if (archive["edits"] is JsonArray edits)
                foreach (var (id, bytes) in changed)
                {
                    string? first = null;
                    foreach (var stale in edits.Where(e => e!["id"]?.GetValue<string>() == $"{id:X8}").ToList())
                    { first ??= stale!["beforeSha256"]?.GetValue<string>(); edits.Remove(stale); }
                    edits.Add(new JsonObject { ["id"] = $"{id:X8}", ["kind"] = id == GunBanner.Table ? "gun-banner" : "in-game-options",
                        ["beforeSha256"] = first ?? before[id], ["afterSha256"] = Convert.ToHexString(SHA256.HashData(bytes)) });
                }
        }
        File.WriteAllText(manifestPath + ".tmp", manifest.ToJsonString(CraftDocument.Json));
        File.Move(temporary, path, overwrite: true);
        File.Move(manifestPath + ".tmp", manifestPath, overwrite: true);
        return true;
    }

    /// <summary>Whether a table, read back, names "Remastery Grade N".</summary>
    internal static bool Names(byte[] raw, int grade)
    {
        try
        {
            using var reader = new AC2Reader(new MemoryStream(raw));
            var label = $"Remastery Grade {grade}";
            return new StringTable(reader).strings.Values.Any(v => v.strings.Any(s => s == label || s.StartsWith(label + ": ", StringComparison.Ordinal)));
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or ArgumentException) { return false; }
    }
}
