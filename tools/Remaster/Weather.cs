using AC2RE.Definitions;

namespace MODAC2.Remaster;

/// <summary>
/// Dynamic weather (0.5.6, your "Both in 1.0.00" of 4 December 2026), the 2002 game's own way. The game's weather is its sky
/// list (portal.dat 0x15000000, DB_TYPE_SKY_DESC): the days the client chooses among, each with a weight. The 2002 data names
/// two: 0x1A000001, a day with a shower at midday (rain from 0.5 to 0.6 of the day, the fog closing to 250 m), and 0x1A000002,
/// a clear day, at 50 each; a third, 0x1A000000, is the shower day again and is listed nowhere. Each day is thirteen keyframes
/// of fog, light, rain and wind at the same times of day.
/// <para>Three more days are made here from the copy's own clear day (so its daylight, Remastery or climate edits carry over),
/// each changing only the keyframes of its weather: <b>morning mist</b> (dawn to late morning), <b>drizzle</b> (a grey
/// afternoon of light rain) and a <b>storm</b> (heavy, wind-driven rain and dark fog round midday). The sky list then names
/// the five days with the weights chosen in World Craft. Nothing else changes; the client picks the day as it always did.</para>
/// </summary>
internal static class Weather
{
    internal const uint SkyList = 0x15000000, ShowerDay = 0x1A000001, ClearDay = 0x1A000002;
    internal const uint MistDay = 0x1A000010, DrizzleDay = 0x1A000011, StormDay = 0x1A000012;

    /// <summary>Weights for the five days; 0 leaves a day out of the list. The 2002 list is Shower 50, Clear 50, in that order.</summary>
    internal sealed record Weights(float Clear, float Shower, float Mist, float Drizzle, float Storm)
    {
        internal static readonly Weights Original = new(50, 50, 0, 0, 0);
        internal (uint Day, float Weight)[] Days() =>
            new[] { (ShowerDay, Shower), (ClearDay, Clear), (MistDay, Mist), (DrizzleDay, Drizzle), (StormDay, Storm) }.Where(d => d.Item2 > 0).ToArray();
        internal void Validate()
        {
            var all = new[] { Clear, Shower, Mist, Drizzle, Storm };
            if (all.Any(w => !float.IsFinite(w) || w < 0 || w > 1000) || all.Sum() <= 0)
                throw new InvalidDataException("Weather weights are 0 to 1000 each, and at least one must be above 0.");
        }
    }

    /// <summary>One keyframe's changes; null keeps the clear day's value.</summary>
    internal sealed record Change(float? FogNear = null, float? FogFar = null, float? FogSky = null, (byte R, byte G, byte B)? FogColour = null,
        float? DirectScale = null, float? Rain = null, float? WindX = null, float? WindY = null);

    internal static IReadOnlyDictionary<float, Change> Pattern(uint day) => Patterns[day];

    /// <summary>The weather of each made day, by the keyframe's time of day (the 2002 days' thirteen times).</summary>
    private static readonly Dictionary<uint, Dictionary<float, Change>> Patterns = new()
    {
        [MistDay] = new()
        {
            [0.3f] = new(FogNear: -40, FogFar: 160, FogSky: 0.9f, FogColour: (128, 136, 150)),
            [0.45f] = new(FogNear: -40, FogFar: 320, FogSky: 0.7f, FogColour: (150, 156, 166)),
            [0.49f] = new(FogNear: -50, FogFar: 700, FogSky: 0.3f),
        },
        [DrizzleDay] = new()
        {
            [0.45f] = new(FogNear: -60, FogFar: 900, FogSky: 0.4f, FogColour: (150, 152, 158), DirectScale: 0.8f),
            [0.49f] = new(FogNear: -80, FogFar: 600, FogSky: 0.7f, FogColour: (140, 143, 148), DirectScale: 0.6f, Rain: 0.3f, WindX: 0.1f),
            [0.5f] = new(FogNear: -80, FogFar: 550, FogSky: 0.75f, FogColour: (138, 140, 146), DirectScale: 0.6f, Rain: 0.35f, WindX: 0.1f),
            [0.6f] = new(FogNear: -80, FogFar: 550, FogSky: 0.75f, FogColour: (138, 140, 146), DirectScale: 0.6f, Rain: 0.35f, WindX: 0.1f),
            [0.636f] = new(FogNear: -80, FogFar: 600, FogSky: 0.7f, FogColour: (142, 145, 150), DirectScale: 0.6f, Rain: 0.3f, WindX: 0.1f),
            [0.7f] = new(FogNear: -80, FogFar: 650, FogSky: 0.65f, FogColour: (150, 154, 160), DirectScale: 0.65f, Rain: 0.25f),
            [0.8f] = new(FogNear: -80, FogFar: 900, FogSky: 0.5f, FogColour: (156, 160, 166), DirectScale: 0.75f, Rain: 0.1f),
        },
        [StormDay] = new()
        {
            [0.45f] = new(FogNear: -80, FogFar: 800, FogSky: 0.5f, FogColour: (110, 114, 122), DirectScale: 0.7f, WindX: 0.3f),
            [0.49f] = new(FogNear: -130, FogFar: 380, FogSky: 0.9f, FogColour: (84, 88, 96), DirectScale: 0.45f, Rain: 0.6f, WindX: 0.5f, WindY: 0.2f),
            [0.5f] = new(FogNear: -150, FogFar: 170, FogSky: 1f, FogColour: (70, 73, 80), DirectScale: 0.3f, Rain: 1f, WindX: 0.9f, WindY: 0.35f),
            [0.6f] = new(FogNear: -150, FogFar: 170, FogSky: 1f, FogColour: (70, 73, 80), DirectScale: 0.3f, Rain: 1f, WindX: 0.9f, WindY: 0.35f),
            [0.636f] = new(FogNear: -130, FogFar: 420, FogSky: 0.85f, FogColour: (96, 100, 108), DirectScale: 0.5f, Rain: 0.5f, WindX: 0.5f, WindY: 0.2f),
            [0.7f] = new(FogNear: -100, FogFar: 900, FogSky: 0.4f, FogColour: (140, 150, 160), DirectScale: 0.8f, Rain: 0.1f, WindX: 0.2f),
        },
    };

    /// <summary>
    /// The records to write: the three made days and the sky list with the chosen weights, each read back before it is
    /// returned. <paramref name="clear"/> is the copy's clear day as it will be written (after any climate edits).
    /// </summary>
    internal static Dictionary<uint, byte[]> Records(DatReader dat, Weights weights, byte[]? clear = null)
    {
        weights.Validate();
        var records = new Dictionary<uint, byte[]>();
        clear ??= dat.readFileBytes(new DataId(ClearDay));
        foreach (var (day, pattern) in Patterns) records[day] = MakeDay(clear, day, pattern);
        records[SkyList] = SkyListRecord(dat.readFileBytes(new DataId(SkyList)), weights.Days());
        return records;
    }

    /// <summary>The clear day under a new identity, its weather keyframes changed; every other byte kept.</summary>
    internal static byte[] MakeDay(byte[] clear, uint id, IReadOnlyDictionary<float, Change> pattern)
    {
        using var r = new AC2Reader(new MemoryStream(clear));
        var source = new CDayDesc(r);
        if (source.did.id != ClearDay || r.BaseStream.Position != clear.Length) throw new InvalidDataException("Unknown native clear-day layout.");
        var day = (byte[])clear.Clone();
        BitConverter.GetBytes(id).CopyTo(day, 4);
        r.BaseStream.Position = 8;
        var count = r.ReadUInt32();
        var used = new HashSet<float>();
        for (var i = 0; i < count; i++)
        {
            var at = (int)r.BaseStream.Position; var hour = new CDayDesc.SkyTimeOfDay(r); var end = (int)r.BaseStream.Position;
            var match = pattern.Keys.Where(t => MathF.Abs(t - hour.beginTime) < 0.0015f).Cast<float?>().FirstOrDefault();
            if (match is not { } time) continue;
            used.Add(time);
            var change = pattern[time];
            void Float(int offset, float value) => BitConverter.GetBytes(value).CopyTo(day, offset);
            if (change.FogNear is { } near) Float(at + 4, near);
            if (change.FogFar is { } far) Float(at + 8, far);
            if (change.FogSky is { } sky) Float(at + 12, sky);
            if (change.FogColour is { } c) { day[at + 16] = c.R; day[at + 17] = c.G; day[at + 18] = c.B; }
            if (change.DirectScale is { } scale) Float(at + 20, hour.directBrightness * scale);
            if (change.Rain is { } rain) Float(end - 12, rain);
            if (change.WindX is { } wx) Float(end - 8, wx);
            if (change.WindY is { } wy) Float(end - 4, wy);
        }
        if (used.Count != pattern.Count) throw new InvalidDataException($"The clear day lacks a keyframe the weather {id:X8} needs.");
        using var back = new AC2Reader(new MemoryStream(day));
        var made = new CDayDesc(back);
        if (back.BaseStream.Position != day.Length || made.did.id != id || made.hours.Count != source.hours.Count || made.objects.Count != source.objects.Count)
            throw new InvalidDataException($"Weather day {id:X8} read-back failed.");
        foreach (var (hour, before) in made.hours.Zip(source.hours))
        {
            var time = pattern.Keys.Where(t => MathF.Abs(t - hour.beginTime) < 0.0015f).Cast<float?>().FirstOrDefault();
            var expectedRain = time is { } t && pattern[t].Rain is { } rain ? rain : before.rainAmount;
            if (hour.beginTime != before.beginTime || hour.rainAmount != expectedRain) throw new InvalidDataException($"Weather day {id:X8} read-back failed.");
        }
        return day;
    }

    /// <summary>
    /// <c>Remaster weather CLIENT CLEAR SHOWER MIST DRIZZLE STORM</c>: the weather written into a generated Remastery copy (the
    /// installed game is never changed; the copy's game closed). The made days come from the copy's clear day as it is now;
    /// running it again replaces them and the list. The copy's manifest is told, as for every other Remastery record.
    /// </summary>
    internal static int Apply(string directory, Weights weights)
    {
        var client = Path.GetFullPath(directory);
        var manifestPath = Path.Combine(client, "remaster-grade1.json");
        if (!File.Exists(manifestPath)) throw new InvalidDataException("Weather goes into a generated Remastery copy, never the installed game.");
        foreach (var process in System.Diagnostics.Process.GetProcessesByName("ac2client"))
            using (process)
                if (Path.GetDirectoryName(process.MainModule?.FileName)?.Equals(client, StringComparison.OrdinalIgnoreCase) == true)
                    throw new IOException("Close the game of this copy before giving it weather.");
        var manifest = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(manifestPath))!;
        var archive = manifest["archives"]!.AsArray().Single(a => a!["name"]!.GetValue<string>() == "portal.dat")!;
        var path = Path.Combine(client, "portal.dat"); var temporary = path + ".weather.tmp";
        Dictionary<uint, byte[]> records;
        using (var source = new DatReader(path))
        {
            records = Records(source, weights);
            var added = records.Keys.Count(id => !source.contains(new DataId(id)));
            File.Copy(path, temporary, overwrite: true);
            using (var writer = new NativeDatWriter(temporary, source, append: true))
            {
                foreach (var id in source.dids) if (!records.ContainsKey(id.id)) writer.AddExisting(source.getEntry(id));
                foreach (var (id, bytes) in records) writer.Add(id, bytes, source.contains(new DataId(id)) ? source.getEntry(new DataId(id)).date : 0);
                writer.Complete();
            }
            using var verify = new DatReader(temporary);
            if (verify.dids.Count() != source.dids.Count() + added || source.dids.Any(id => !verify.contains(id)) ||
                records.Any(pair => !verify.readFileBytes(new DataId(pair.Key)).SequenceEqual(pair.Value)))
                throw new InvalidDataException("The weather records did not round-trip through the DAT archive.");
            NativeDatRepair.Validate(verify);
            var edits = archive["edits"]!.AsArray();
            foreach (var (id, bytes) in records.OrderBy(pair => pair.Key))
            {
                string? before = null;
                foreach (var stale in edits.Where(e => Convert.ToUInt32(e!["id"]!.GetValue<string>(), 16) == id).ToList())
                { before ??= stale!["beforeSha256"]?.GetValue<string>(); edits.Remove(stale); }
                var edit = new System.Text.Json.Nodes.JsonObject { ["id"] = $"{id:X8}", ["kind"] = id == SkyList ? "weather-list" : "weather-day" };
                if (source.contains(new DataId(id)))
                    edit["beforeSha256"] = before ?? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(source.readFileBytes(new DataId(id))));
                edit["afterSha256"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
                edits.Add(edit);
            }
            archive["records"] = verify.dids.Count();
            archive["changed"] = edits.Count;
        }
        using (var stream = File.OpenRead(temporary)) archive["outputSha256"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream));
        manifest["weather"] = System.Text.Json.JsonSerializer.SerializeToNode(weights);
        File.WriteAllText(manifestPath + ".tmp", manifest.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, path, true); File.Move(manifestPath + ".tmp", manifestPath, true);
        Console.WriteLine($"PASS: weather written: {string.Join(", ", weights.Days().Select(d => $"{Name(d.Day)} {d.Weight:0.#}"))}. Restart the game to see it.");
        return 0;
    }

    internal static string Name(uint day) => day switch
    {
        ClearDay => "clear", ShowerDay => "midday shower", MistDay => "morning mist", DrizzleDay => "drizzle", StormDay => "storm", _ => $"{day:X8}",
    };

    /// <summary><c>Remaster audit-weather GAME</c>: the sky list and the rain of each day it names; writes nothing.</summary>
    internal static int Audit(string game)
    {
        using var dat = new DatReader(Path.Combine(game, "portal.dat"));
        using var r = new AC2Reader(new MemoryStream(dat.readFileBytes(new DataId(SkyList))));
        var sky = new CSkyDesc(r);
        var total = sky.days.Sum(d => d.frequency);
        foreach (var d in sky.days)
        {
            using var dr = new AC2Reader(new MemoryStream(dat.readFileBytes(d.dayDescDid)));
            var day = new CDayDesc(dr);
            var wet = day.hours.Where(h => h.rainAmount > 0).ToList();
            Console.WriteLine($"{d.dayDescDid.id:X8} {Name(d.dayDescDid.id),-14} weight {d.frequency,6:0.#} ({100 * d.frequency / total,5:0.#}% of days): " +
                (wet.Count == 0 ? "no rain" : $"rain up to {wet.Max(h => h.rainAmount):0.##} from {wet.Min(h => h.beginTime):0.###} of the day") +
                $", nearest fog {day.hours.Min(h => h.fogMaxDist):0} m");
        }
        return 0;
    }

    /// <summary>The sky list with its days replaced (identity, version, tick sizes and game time kept).</summary>
    internal static byte[] SkyListRecord(byte[] list, (uint Day, float Weight)[] days)
    {
        using var r = new AC2Reader(new MemoryStream(list));
        var sky = new CSkyDesc(r);
        if (sky.did.id != SkyList || r.BaseStream.Position != list.Length) throw new InvalidDataException("Unknown native sky-list layout.");
        const int header = 4 + 4 + 8 * 4 + 4; // version, identity, four tick sizes, game time
        var written = new byte[header + 4 + days.Length * 8];
        list.AsSpan(0, header).CopyTo(written);
        BitConverter.GetBytes((uint)days.Length).CopyTo(written, header);
        for (var i = 0; i < days.Length; i++)
        {
            BitConverter.GetBytes(days[i].Day).CopyTo(written, header + 4 + i * 8);
            BitConverter.GetBytes(days[i].Weight).CopyTo(written, header + 8 + i * 8);
        }
        using var back = new AC2Reader(new MemoryStream(written));
        var check = new CSkyDesc(back);
        if (back.BaseStream.Position != written.Length || check.did.id != SkyList || check.gameTimeDid.id != sky.gameTimeDid.id ||
            !check.days.Select(d => (d.dayDescDid.id, d.frequency)).SequenceEqual(days.Select(d => (d.Day, d.Weight))))
            throw new InvalidDataException("Sky-list read-back failed.");
        return written;
    }
}
