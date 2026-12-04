using System.Text.Json;
using System.Text.Json.Nodes;
using AC2RE.Definitions;
using MODAC2.WorldCraft;

namespace MODAC2.Remaster;

internal static class OptionsRepair
{
    internal static void Run(string game, string original)
    {
        var path = Path.Combine(game, "local_English.dat"); var target = path + ".options.tmp";
        using var baseline = new DatReader(Path.Combine(original, "local_English.dat"));
        // The copy keeps its own grade's label (a Grade 5 or 6 copy was relabelled "Grade 4" by this repair until 1 December 2026).
        var grade = 4;
        try { grade = Math.Clamp(JsonNode.Parse(File.ReadAllText(Path.Combine(game, "remaster-grade1.json")))?["grade"]?.GetValue<int>() ?? 4, 1, 9); }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException or InvalidOperationException or FormatException) { }
        var archive = WorldTextureUpgrade.Options(baseline, target, grade);
        using (var verify = new DatReader(target))
        {
            NativeDatRepair.Validate(verify);
            var bytes = verify.readFileBytes(new(0x250007C6));
            using var reader = new AC2Reader(new MemoryStream(bytes)); var table = new StringTable(reader);
            if (BitConverter.ToUInt32(bytes, 16) != table.strings.Count || reader.BaseStream.Position != bytes.Length)
                throw new InvalidDataException("Native uint-count string table is invalid.");
            Console.WriteLine($"PASS: native option table uses uint count {table.strings.Count}; no generic dictionary bucket word.");
        }
        if (!File.Exists(path + ".before-options-repair")) File.Copy(path, path + ".before-options-repair");
        File.Move(target, path, true);
        var manifestPath = Path.Combine(game, "remaster-grade1.json"); var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        var archives = manifest["archives"]!.AsArray(); var index = archives.Select((a, i) => (a, i)).Single(p => p.a!["name"]!.GetValue<string>() == "local_English.dat").i;
        var entry = JsonSerializer.SerializeToNode(archive)!; entry["name"] = "local_English.dat"; archives[index] = entry;
        manifest["nativeOptionsRepair"] = "Preserved native uint-count table; only label and tooltip literals replaced";
        File.WriteAllText(manifestPath, manifest.ToJsonString(CraftDocument.Json));
        Console.WriteLine("PASS: options archive repaired; native table structure retained.");
    }
}
