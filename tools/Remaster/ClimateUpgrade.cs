using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using AC2RE.Definitions;
using MODAC2.WorldCraft;

namespace MODAC2.Remaster;

internal static class ClimateUpgrade
{
    internal static Dictionary<uint, byte[]> Records(DatReader dat, CraftClimate? climate)
    {
        var edits = new Dictionary<uint, byte[]>();
        foreach (var id in dat.dids.Where(d => d.id >> 24 == 0x1A))
        {
            var raw = dat.readFileBytes(id);
            using var r = new AC2Reader(new MemoryStream(raw));
            var day = new CDayDesc(r);
            if (day.did != id || r.BaseStream.Position != raw.Length) throw new InvalidDataException($"Unknown native sky layout: {id.id:X8}");
            Console.WriteLine($"SKY {id.id:X8}: {day.hours.Count} times of day, {day.objects.Count} sky objects.");
            if (climate is not { OverrideSky: true }) continue;
            var updated = (byte[])raw.Clone(); r.BaseStream.Position = 8;
            var count = r.ReadUInt32();
            for (var i = 0; i < count; i++)
            {
                var at = (int)r.BaseStream.Position; _ = new CDayDesc.SkyTimeOfDay(r); var end = (int)r.BaseStream.Position;
                void Float(int offset, float value) => BitConverter.GetBytes(value).CopyTo(updated, offset);
                Float(at + 4, climate.FogNear); Float(at + 8, climate.FogFar);
                var rgb = Convert.ToUInt32(climate.FogColor, 16);
                updated[at + 16] = (byte)(rgb >> 16); updated[at + 17] = (byte)(rgb >> 8); updated[at + 18] = (byte)rgb;
                Float(at + 20, climate.DirectBrightness); Float(at + 36, climate.AmbientBrightness);
                Float(end - 12, climate.RainAmount); Float(end - 8, climate.WindX); Float(end - 4, climate.WindY);
            }
            using var readback = new AC2Reader(new MemoryStream(updated)); var check = new CDayDesc(readback);
            if (check.hours.Count != day.hours.Count || check.objects.Count != day.objects.Count || check.hours.Any(h =>
                h.fogMinDist != climate.FogNear || h.fogMaxDist != climate.FogFar || h.rainAmount != climate.RainAmount ||
                h.directBrightness != climate.DirectBrightness || h.ambientBrightness != climate.AmbientBrightness ||
                h.rainWindX != climate.WindX || h.rainWindY != climate.WindY)) throw new InvalidDataException("Climate record read-back failed.");
            edits[id.id] = updated;
        }
        if (climate is { OverrideSky: true } && edits.Count == 0) throw new InvalidDataException("No native sky records found.");
        return edits;
    }

    internal static void Apply(string game, string document)
    {
        var client = Path.GetFullPath(game); var manifestPath = Path.Combine(client, "remaster-grade1.json");
        if (!File.Exists(manifestPath)) throw new InvalidDataException("Apply climate to a generated Remastery client, preserving the installed original.");
        foreach (var process in Process.GetProcessesByName("ac2client"))
        {
            using (process)
                if (Path.GetDirectoryName(process.MainModule?.FileName)?.Equals(client, StringComparison.OrdinalIgnoreCase) == true)
                    throw new IOException("Close the game before applying native climate assets; keep the editor open.");
        }
        var settings = CraftDocument.Load(document); var archive = Path.Combine(client, "portal.dat");
        var baseline = Path.Combine(client, "portal.before-climate.backup");
        var temporary = Path.Combine(client, "portal.climate.tmp");
        if (!File.Exists(baseline)) { File.Copy(archive, baseline + ".tmp", true); File.Move(baseline + ".tmp", baseline); }
        var edits = new Dictionary<uint, byte[]>();
        using (var source = new DatReader(baseline))
        {
            edits = Records(source, settings.Climate);
            using (var writer = new NativeDatWriter(temporary, source))
            {
                foreach (var id in source.dids.OrderBy(d => d.id)) writer.Add(id.id, edits.GetValueOrDefault(id.id) ?? source.readFileBytes(id), source.getEntry(id).date);
                writer.Complete();
            }
            using var verify = new DatReader(temporary);
            if (!source.dids.ToHashSet().SetEquals(verify.dids)) throw new InvalidDataException("Climate archive lost records.");
            foreach (var id in source.dids)
                if (!verify.readFileBytes(id).SequenceEqual(edits.GetValueOrDefault(id.id) ?? source.readFileBytes(id)))
                    throw new InvalidDataException("Climate archive read-back failed.");
        }
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        var portal = manifest["archives"]!.AsArray().Single(a => a!["name"]!.GetValue<string>() == "portal.dat")!;
        var manifestEdits = portal["edits"]!.AsArray();
        foreach (var old in manifestEdits.Where(e => e!["kind"]?.GetValue<string>() == "climate").ToArray()) manifestEdits.Remove(old);
        using (var original = new DatReader(baseline))
            foreach (var edit in edits)
                manifestEdits.Add(JsonSerializer.SerializeToNode(new { id = $"{edit.Key:X8}", kind = "climate",
                    beforeSha256 = Convert.ToHexString(SHA256.HashData(original.readFileBytes(new(edit.Key)))) , afterSha256 = Convert.ToHexString(SHA256.HashData(edit.Value)) }));
        using (var stream = File.OpenRead(temporary)) portal["outputSha256"] = Convert.ToHexString(SHA256.HashData(stream));
        portal["changed"] = manifestEdits.Count;
        manifest["climate"] = JsonSerializer.SerializeToNode(settings.Climate);
        File.WriteAllText(manifestPath + ".tmp", manifest.ToJsonString(CraftDocument.Json));
        File.Move(temporary, archive, true); File.Move(manifestPath + ".tmp", manifestPath, true);
        Console.WriteLine($"PASS: {edits.Count} native sky records applied; all other world/Remastery records retained. Restart the game to load them.");
    }
}
