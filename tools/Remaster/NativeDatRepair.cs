using System.Security.Cryptography;
using System.Text.Json.Nodes;
using AC2RE.Definitions;
using MODAC2.WorldCraft;

namespace MODAC2.Remaster;

internal static class NativeDatRepair
{
    internal static void Validate(DatReader dat)
    {
        var queue = new Queue<uint>(); var seen = new HashSet<uint>(); var records = new HashSet<uint>();
        queue.Enqueue(dat.header.fileInfo.treeRootOffset);
        while (queue.TryDequeue(out var offset))
        {
            if (!seen.Add(offset)) throw new InvalidDataException("Cyclic native DAT tree.");
            var at = offset; var bytes = new byte[0x4CC]; var position = 0;
            while (position < bytes.Length)
            {
                if (at == 0 || at + dat.header.fileInfo.blockSize > dat.data.BaseStream.Length) throw new InvalidDataException("Native fixed-size node has a missing continuation block.");
                dat.data.BaseStream.Position = at; var next = dat.data.ReadUInt32();
                if ((next & 0x80000000) != 0) throw new InvalidDataException("Native node points into free space.");
                var count = Math.Min(bytes.Length - position, (int)dat.header.fileInfo.blockSize - 4);
                var read = dat.data.Read(bytes, position, count); if (read != count) throw new EndOfStreamException();
                position += read; at = next;
            }
            var entries = BitConverter.ToUInt32(bytes, 248);
            if (entries > 61) throw new InvalidDataException("Native node entry count exceeded.");
            for (var i = 0; i <= entries; i++) { var child = BitConverter.ToUInt32(bytes, i * 4); if (child != 0) queue.Enqueue(child); }
            uint previous = 0;
            for (var i = 0; i < entries; i++)
            {
                var id = BitConverter.ToUInt32(bytes, 252 + i * 16);
                if (i > 0 && id <= previous || !records.Add(id)) throw new InvalidDataException("Unordered/duplicate native tree identity.");
                previous = id;
            }
        }
        if (!records.SetEquals(dat.dids.Select(d => d.id))) throw new InvalidDataException("Fixed-size native tree lost records.");
        Console.WriteLine($"PASS: {seen.Count} full native 0x4CC-byte nodes; {records.Count} reachable records.");
    }

    internal static void Repair(string game)
    {
        var manifestPath = Path.Combine(game, "remaster-grade1.json");
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        foreach (var name in new[] { "local_English.dat", "portal.dat" })
        {
            var path = Path.Combine(game, name); var baseline = path + ".before-native-repair";
            if (File.Exists(baseline)) throw new IOException("Native repair backup already exists; verify the existing repair before repeating.");
            File.Copy(path, baseline);
            using (var original = new DatReader(baseline))
            {
                using (var writer = new NativeDatWriter(path, original, true))
                {
                    foreach (var id in original.dids) writer.AddExisting(original.getEntry(id));
                    writer.Complete();
                }
                using var verify = new DatReader(path); Validate(verify);
                foreach (var id in original.dids)
                    if (!original.readFileBytes(id).SequenceEqual(verify.readFileBytes(id))) throw new InvalidDataException("Repair changed an archive record.");
            }
            var archive = manifest["archives"]!.AsArray().Single(a => a!["name"]!.GetValue<string>() == name)!;
            using var stream = File.OpenRead(path); archive["outputSha256"] = Convert.ToHexString(SHA256.HashData(stream));
        }
        manifest["nativeTreeRepair"] = "Fixed 0x4CC-byte nodes and native free-block reserve";
        File.WriteAllText(manifestPath, manifest.ToJsonString(CraftDocument.Json));
        Console.WriteLine("PASS: native DAT trees repaired; all texture and option records retained.");
    }
}
