using System.Security.Cryptography;
using System.Text.Json.Nodes;
using AC2RE.Definitions;
using MODAC2.WorldCraft;

namespace MODAC2.Remaster;

internal static partial class Meadow
{
    internal readonly record struct Result(int Textures, int Surfaces, bool Already);

    /// <summary>
    /// The ground cover of an existing Remastery copy (<c>Remaster armor-ethics CLIENT</c> runs it after the Grade 8 models; set MODAC2_NO_MEADOW=1 to keep the old ground):
    /// the new mip surfaces and the replaced level lists written to portal.dat in one pass, the manifest told (a texture's earlier "texture-levels" edit is replaced by its
    /// "meadow-texture" one, keeping the "before" hash, so the build check still matches every record to its manifest line). A copy that has it is left alone.
    /// </summary>
    internal static Result Apply(string directory)
    {
        var manifestPath = Path.Combine(directory, "remaster-grade1.json");
        if (!File.Exists(manifestPath)) throw new InvalidDataException("Choose a generated Remastery client folder.");
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        var archive = manifest["archives"]!.AsArray().Single(a => a!["name"]!.GetValue<string>() == "portal.dat")!;
        var path = Path.Combine(directory, "portal.dat"); var temporary = path + ".meadow.tmp";
        Result result;
        using (var source = new DatReader(path))
        {
            var records = Records(source);
            if (records.Count == 0) return new(0, 0, true);
            var added = records.Keys.Count(id => !source.contains(new DataId(id)));
            result = new(records.Keys.Count(id => id >> 24 == 0x40), added, false);
            File.Copy(path, temporary, overwrite: true);
            using (var writer = new NativeDatWriter(temporary, source, append: true))
            {
                foreach (var id in source.dids)
                    if (!records.ContainsKey(id.id)) writer.AddExisting(source.getEntry(id));
                foreach (var (id, bytes) in records) writer.Add(id, bytes, source.contains(new DataId(id)) ? source.getEntry(new DataId(id)).date : 0);
                writer.Complete();
            }
            using var verify = new DatReader(temporary);
            if (verify.dids.Count() != source.dids.Count() + added || source.dids.Any(id => !verify.contains(id)) ||
                records.Any(pair => !verify.readFileBytes(new DataId(pair.Key)).SequenceEqual(pair.Value)))
                throw new InvalidDataException("The ground-cover records did not round-trip through the DAT archive.");
            NativeDatRepair.Validate(verify);
            var edits = archive["edits"]!.AsArray();
            foreach (var (id, bytes) in records.OrderBy(pair => pair.Key))
            {
                string? before = null;
                foreach (var stale in edits.Where(e => Convert.ToUInt32(e!["id"]!.GetValue<string>(), 16) == id).ToList())
                { before ??= stale!["beforeSha256"]?.GetValue<string>(); edits.Remove(stale); }
                var kind = id == SurfaceDescription ? "landscape-vertex-colours" : id >> 24 == 0x40 ? "meadow-texture" : "meadow-surface";
                var edit = new JsonObject { ["id"] = $"{id:X8}", ["kind"] = kind };
                if (id == SurfaceDescription || id >> 24 == 0x40)
                    edit["beforeSha256"] = before ?? Convert.ToHexString(SHA256.HashData(source.readFileBytes(new DataId(id))));
                edit["afterSha256"] = Convert.ToHexString(SHA256.HashData(bytes));
                edits.Add(edit);
            }
            archive["records"] = verify.dids.Count();
            archive["changed"] = edits.Count;
        }
        using (var stream = File.OpenRead(temporary)) archive["outputSha256"] = Convert.ToHexString(SHA256.HashData(stream));
        File.WriteAllText(manifestPath + ".tmp", manifest.ToJsonString(CraftDocument.Json));
        File.Move(temporary, path, overwrite: true);
        File.Move(manifestPath + ".tmp", manifestPath, overwrite: true);
        return result;
    }
}
