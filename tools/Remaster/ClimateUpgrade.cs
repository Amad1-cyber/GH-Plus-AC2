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
            if (climate is null)
                foreach (var hour in day.hours)
                    Console.WriteLine($"  t={hour.beginTime,6:0.###} fog {hour.fogMinDist,7:0.#}..{hour.fogMaxDist,7:0.#} sky {hour.fogSky,6:0.##} " +
                        $"fogRGB {hour.fogColor.r:0.##},{hour.fogColor.g:0.##},{hour.fogColor.b:0.##} direct {hour.directBrightness:0.##} ambient {hour.ambientBrightness:0.##} " +
                        $"rain {hour.rainAmount:0.##} dirRGB {hour.directColor.r:0.##},{hour.directColor.g:0.##},{hour.directColor.b:0.##}");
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

    /// <summary>Armor-Ethics daylight (0.4.77) for every native sky record it changes (DaylightRecord).</summary>
    internal static Dictionary<uint, byte[]> Daylight(DatReader dat)
    {
        var edits = new Dictionary<uint, byte[]>();
        foreach (var id in dat.dids.Where(d => d.id >> 24 == 0x1A))
        {
            var raw = dat.readFileBytes(id);
            if (BitConverter.ToUInt32(raw, 4) != id.id) throw new InvalidDataException($"Unknown native sky layout: {id.id:X8}");
            var updated = DaylightRecord(raw);
            if (!updated.SequenceEqual(raw)) edits[id.id] = updated;
        }
        return edits;
    }

    /// <summary>
    /// By day a figure's shaded side (a player's own back, seen against the sun) had only the sky's ambient half of the light (the
    /// 2002 skies give 0.5 direct, 0.5 ambient at every hour). Each hour keeps its total, so sunlit sides are as bright as before, and
    /// gives ambient fill a share from a half (by night) to three quarters (full day) by the light of its ambient colour (the mean of
    /// its channels, whatever their order). The share depends on nothing it changes, so a second pass changes nothing.
    /// </summary>
    internal static byte[] DaylightRecord(byte[] raw)
    {
        using var r = new AC2Reader(new MemoryStream(raw));
        var day = new CDayDesc(r);
        if (r.BaseStream.Position != raw.Length) throw new InvalidDataException($"Unknown native sky layout: {day.did.id:X8}");
        var updated = (byte[])raw.Clone(); var written = new HashSet<int>();
        r.BaseStream.Position = 8;
        var count = r.ReadUInt32();
        for (var i = 0; i < count; i++)
        {
            var at = (int)r.BaseStream.Position; var hour = new CDayDesc.SkyTimeOfDay(r);
            var (direct, ambient) = DaylightSplit(hour.directBrightness, hour.ambientBrightness, hour.ambientColor);
            BitConverter.GetBytes(direct).CopyTo(updated, at + 20); BitConverter.GetBytes(ambient).CopyTo(updated, at + 36);
            for (var k = 0; k < 4; k++) { written.Add(at + 20 + k); written.Add(at + 36 + k); }
        }
        using var readback = new AC2Reader(new MemoryStream(updated)); var check = new CDayDesc(readback);
        if (readback.BaseStream.Position != updated.Length || check.hours.Count != day.hours.Count ||
            Enumerable.Range(0, raw.Length).Any(i => raw[i] != updated[i] && !written.Contains(i)) ||
            check.hours.Zip(day.hours).Any(h => (h.First.directBrightness, h.First.ambientBrightness) !=
                DaylightSplit(h.Second.directBrightness, h.Second.ambientBrightness, h.Second.ambientColor)))
            throw new InvalidDataException($"Daylight sky record read-back failed: {day.did.id:X8}");
        return updated;
    }

    internal static (float Direct, float Ambient) DaylightSplit(float direct, float ambient, RGBAColor colour)
    {
        var light = Math.Clamp((colour.r + colour.g + colour.b) / 3, 0, 1);
        var total = direct + ambient;
        var fill = total * (.5f + .25f * light);
        return (total - fill, fill); // Exact (fill is at least half the total), so the total is unchanged to the bit.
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
            // Dynamic weather (0.5.6, Weather.cs): its days made from the clear day as the climate leaves it, and the sky list's weights.
            var c = settings.Climate;
            if (c.DynamicWeather)
                foreach (var (id, bytes) in Weather.Records(source, new Weather.Weights(c.WeatherClear, c.WeatherShower, c.WeatherMist, c.WeatherDrizzle, c.WeatherStorm),
                             edits.GetValueOrDefault(Weather.ClearDay)))
                    edits[id] = bytes;
            using (var writer = new NativeDatWriter(temporary, source))
            {
                foreach (var id in source.dids.OrderBy(d => d.id)) writer.Add(id.id, edits.GetValueOrDefault(id.id) ?? source.readFileBytes(id), source.getEntry(id).date);
                foreach (var (id, bytes) in edits.Where(e => !source.contains(new DataId(e.Key)))) writer.Add(id, bytes, 0);
                writer.Complete();
            }
            using var verify = new DatReader(temporary);
            var expected = source.dids.Select(d => d.id).Concat(edits.Keys).ToHashSet();
            if (!expected.SetEquals(verify.dids.Select(d => d.id))) throw new InvalidDataException("Climate archive lost records.");
            foreach (var id in expected)
                if (!verify.readFileBytes(new DataId(id)).SequenceEqual(edits.GetValueOrDefault(id) ?? source.readFileBytes(new DataId(id))))
                    throw new InvalidDataException("Climate archive read-back failed.");
        }
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        var portal = manifest["archives"]!.AsArray().Single(a => a!["name"]!.GetValue<string>() == "portal.dat")!;
        var manifestEdits = portal["edits"]!.AsArray();
        // The climate replaces the sky records' Armor-Ethics daylight split (one manifest edit per record).
        foreach (var old in manifestEdits.Where(e => e!["kind"]?.GetValue<string>() is "climate" or "weather-day" or "weather-list" ||
                     e!["kind"]?.GetValue<string>() == "daylight" && edits.ContainsKey(Convert.ToUInt32(e["id"]!.GetValue<string>(), 16))).ToArray())
            manifestEdits.Remove(old);
        using (var original = new DatReader(baseline))
            foreach (var edit in edits)
            {
                var weather = edit.Key is Weather.SkyList or Weather.MistDay or Weather.DrizzleDay or Weather.StormDay;
                var kind = !weather ? "climate" : edit.Key == Weather.SkyList ? "weather-list" : "weather-day";
                manifestEdits.Add(original.contains(new DataId(edit.Key))
                    ? JsonSerializer.SerializeToNode(new { id = $"{edit.Key:X8}", kind,
                        beforeSha256 = Convert.ToHexString(SHA256.HashData(original.readFileBytes(new(edit.Key)))), afterSha256 = Convert.ToHexString(SHA256.HashData(edit.Value)) })
                    : JsonSerializer.SerializeToNode(new { id = $"{edit.Key:X8}", kind, afterSha256 = Convert.ToHexString(SHA256.HashData(edit.Value)) }));
            }
        using (var stream = File.OpenRead(temporary)) portal["outputSha256"] = Convert.ToHexString(SHA256.HashData(stream));
        portal["changed"] = manifestEdits.Count;
        manifest["climate"] = JsonSerializer.SerializeToNode(settings.Climate);
        File.WriteAllText(manifestPath + ".tmp", manifest.ToJsonString(CraftDocument.Json));
        File.Move(temporary, archive, true); File.Move(manifestPath + ".tmp", manifestPath, true);
        Console.WriteLine($"PASS: {edits.Count} native sky records applied{(settings.Climate.DynamicWeather ? " (with dynamic weather)" : "")}; all other world/Remastery records retained. Restart the game to load them.");
    }
}
