using System.Security.Cryptography;
using System.Text.Json.Nodes;
using AC2RE.Definitions;
using MODAC2.WorldCraft;

namespace MODAC2.Remaster;

/// <summary>
/// The Armor-Ethics update (0.4.77) of a generated Remastery copy, in one pass over portal.dat: the coifs', hats', hoods' and helms'
/// records (Headgear) and the daylight fill in the sky records (ClimateUpgrade.Daylight). Safe to run again: a copy holding them
/// is left untouched.
/// </summary>
internal static class ArmorEthics
{
    internal readonly record struct Result(int Added, int Replaced, int Sky, int Inventory);

    internal static Result Apply(string directory)
    {
        var manifestPath = Path.Combine(directory, "remaster-grade1.json");
        if (!File.Exists(manifestPath)) throw new InvalidDataException("Choose a generated Remastery client folder.");
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        var archive = manifest["archives"]!.AsArray().Single(a => a!["name"]!.GetValue<string>() == "portal.dat")!;
        var path = Path.Combine(directory, "portal.dat");
        var temporary = path + ".armor-ethics.tmp";
        Result result;
        using (var source = new DatReader(path))
        {
            var wanted = Headgear.Records(source).ToDictionary(pair => pair.Key, pair => (Bytes: pair.Value, Kind: "headgear"));
            // A sky set in the World Editor (ClimateUpgrade.Apply, its "climate" edits) is the player's own choice: left as it is.
            var climate = archive["edits"]!.AsArray().Where(e => e!["kind"]?.GetValue<string>() == "climate")
                .Select(e => Convert.ToUInt32(e!["id"]!.GetValue<string>(), 16)).ToHashSet();
            foreach (var (id, bytes) in ClimateUpgrade.Daylight(source))
                if (!climate.Contains(id)) wanted.Add(id, (bytes, "daylight"));
            if (InventoryLighting.Edit(source) is { } lighting)
                wanted.Add(InventoryLighting.SceneId, (lighting, "inventory-lighting"));
            var changed = wanted.Where(pair => !source.contains(new(pair.Key)) || !source.readFileBytes(new DataId(pair.Key)).SequenceEqual(pair.Value.Bytes))
                .ToDictionary();
            if (changed.Count == 0) return default;
            var sky = changed.Values.Count(v => v.Kind == "daylight");
            var inventory = changed.Values.Count(v => v.Kind == "inventory-lighting");
            var replaced = changed.Keys.Count(id => source.contains(new(id))) - sky - inventory;
            result = new(changed.Count - replaced - sky - inventory, replaced, sky, inventory);
            File.Copy(path, temporary, overwrite: true);
            using (var writer = new NativeDatWriter(temporary, source, append: true))
            {
                foreach (var id in source.dids)
                    if (!changed.ContainsKey(id.id)) writer.AddExisting(source.getEntry(id));
                foreach (var (id, record) in changed) writer.Add(id, record.Bytes, source.contains(new(id)) ? source.getEntry(new DataId(id)).date : 0);
                writer.Complete();
            }
            using var verify = new DatReader(temporary);
            if (verify.dids.Count() != source.dids.Count() + result.Added || source.dids.Any(id => !verify.contains(id)) ||
                wanted.Any(pair => !verify.readFileBytes(new DataId(pair.Key)).SequenceEqual(pair.Value.Bytes)))
                throw new InvalidDataException("The Armor-Ethics records did not round-trip through the DAT archive.");
            var edits = archive["edits"]!.AsArray();
            var original = new Dictionary<uint, string>();
            foreach (var stale in edits.Where(e => e!["kind"]?.GetValue<string>() is "headgear" or "daylight" or "inventory-lighting" &&
                         changed.ContainsKey(Convert.ToUInt32(e["id"]!.GetValue<string>(), 16))).ToList())
            {
                if (stale!["beforeSha256"]?.GetValue<string>() is { } before) original[Convert.ToUInt32(stale["id"]!.GetValue<string>(), 16)] = before;
                edits.Remove(stale);
            }
            foreach (var (id, record) in changed)
            {
                var edit = new JsonObject { ["id"] = $"{id:X8}", ["kind"] = record.Kind };
                if (record.Kind is "daylight" or "inventory-lighting")
                    edit["beforeSha256"] = original.GetValueOrDefault(id) ?? Convert.ToHexString(SHA256.HashData(source.readFileBytes(new DataId(id))));
                edit["afterSha256"] = Convert.ToHexString(SHA256.HashData(record.Bytes));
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
