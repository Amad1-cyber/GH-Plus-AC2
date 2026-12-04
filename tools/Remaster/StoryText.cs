using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AC2RE.Definitions;

namespace MODAC2.Remaster;

/// <summary>
/// The Story scenes' subtitles in a client copy (0.4.65, your "when clicking into the Story tablet it shows imagery ... and the
/// text does not show"). The 2002 scenes (ActOsteth and the other acts) name their text by keys in their act's string table
/// (Osteth: 0x25000A57), and the English data left those entries empty (a key, a table word and no strings), so the game wrote
/// "string table error" over the pictures. <c>Remaster story-text &lt;client&gt; &lt;shards.json&gt;</c> writes the subtitles that
/// content/shards.json gives those keys into the copy's local_English.dat: each empty entry becomes an entry of one string, the
/// rest of the table and every other record byte for byte as they were. The game then tells them whenever the scene plays, from
/// a shard or from the Story page.
/// </summary>
internal static class StoryText
{
    /// <summary>The subtitles by table and key, from content/shards.json (a vision's "table", Osteth's 0x25000A57 by default).</summary>
    internal static Dictionary<uint, Dictionary<uint, string>> Read(string shardsJson)
    {
        var result = new Dictionary<uint, Dictionary<uint, string>>();
        using var document = JsonDocument.Parse(File.ReadAllText(shardsJson));
        foreach (var shard in document.RootElement.GetProperty("shards").EnumerateArray())
        {
            if (!shard.TryGetProperty("vision", out var vision) || !vision.TryGetProperty("subtitles", out var subtitles)) continue;
            var table = vision.TryGetProperty("table", out var t) ? Convert.ToUInt32(t.GetString()!.Replace("0x", ""), 16) : 0x25000A57u;
            if (!result.TryGetValue(table, out var texts)) result[table] = texts = new();
            foreach (var line in subtitles.EnumerateObject())
                texts[Convert.ToUInt32(line.Name.Replace("0x", ""), 16)] = line.Value.GetString() ?? "";
        }
        return result;
    }

    /// <summary>Each table with its empty entries filled; throws when a key is not an empty entry of its table.</summary>
    internal static Dictionary<uint, byte[]> Build(DatReader local, Dictionary<uint, Dictionary<uint, string>> subtitles)
    {
        var edits = new Dictionary<uint, byte[]>();
        foreach (var (table, texts) in subtitles)
        {
            var raw = local.readFileBytes(new DataId(table));
            if (BitConverter.ToUInt32(raw, 0) != table) throw new InvalidDataException($"0x{table:X8} is not a string table.");
            var output = raw;
            foreach (var (key, text) in texts)
            {
                // An empty entry: [key][table word][0 strings, pad][0 variables, pad]. A filled one is left as it is (already told).
                var at = -1;
                for (var i = 20; i + 16 <= output.Length; i += 4)
                    if (BitConverter.ToUInt32(output, i) == key && BitConverter.ToUInt32(output, i + 8) == 0 && BitConverter.ToUInt32(output, i + 12) == 0 &&
                        BitConverter.ToUInt32(output, i + 4) >> 24 == 0x25)
                    { if (at >= 0) throw new InvalidDataException($"0x{key:X8} appears twice in 0x{table:X8}."); at = i; }
                if (at < 0)
                {
                    if (Told(output, key) == text) continue; // written by an earlier run
                    throw new InvalidDataException($"0x{key:X8} is not an empty entry of 0x{table:X8}.");
                }
                output = [.. output.AsSpan(0, at), .. Entry(key, text), .. output.AsSpan(at + 16)];
            }
            // Read back: the table reads whole, and each key tells its subtitle.
            using (var reader = new AC2Reader(new MemoryStream(output)))
            {
                var read = new StringTable(reader);
                if (reader.BaseStream.Position != output.Length) throw new InvalidDataException($"0x{table:X8} does not read whole after the subtitles.");
                foreach (var (key, text) in texts)
                    if (!read.strings.TryGetValue(new StringId(key), out var entry) || entry.strings.Count != 1 || entry.strings[0] != text)
                        throw new InvalidDataException($"0x{key:X8} does not read back as its subtitle.");
            }
            if (!output.SequenceEqual(raw)) edits[table] = output;
        }
        return edits;
    }

    /// <summary>[key][0][1 string][not empty][the string, as the game encodes it, to four bytes][0 variables][pad].</summary>
    private static byte[] Entry(uint key, string text)
    {
        using var stream = new MemoryStream(); using var writer = new AC2Writer(stream);
        writer.Write(key); writer.Write(0u); writer.Write((ushort)1); writer.Write((ushort)1);
        writer.Write(text, Encoding.Unicode); writer.Align(4);
        writer.Write((ushort)0); writer.Align(4);
        return stream.ToArray();
    }

    private static string? Told(byte[] table, uint key)
    {
        using var reader = new AC2Reader(new MemoryStream(table));
        var read = new StringTable(reader);
        return read.strings.TryGetValue(new StringId(key), out var entry) && entry.strings.Count == 1 ? entry.strings[0] : null;
    }

    /// <summary>Writes the copy's local_English.dat with the subtitles (the original kept beside it once, as .before-story-text).</summary>
    internal static object Apply(string client, string shardsJson)
    {
        var path = Path.Combine(client, "local_English.dat");
        var subtitles = Read(shardsJson);
        Dictionary<uint, byte[]> edits;
        var temporary = path + ".story-text";
        using (var source = new DatReader(path))
        {
            edits = Build(source, subtitles);
            if (edits.Count == 0) return new { changed = 0, subtitles = subtitles.Values.Sum(t => t.Count) };
            using (var writer = new NativeDatWriter(temporary, source))
            {
                foreach (var id in source.dids.OrderBy(d => d.id))
                    writer.Add(id.id, edits.GetValueOrDefault(id.id) ?? source.readFileBytes(id), source.getEntry(id).date);
                writer.Complete();
            }
            using var verify = new DatReader(temporary);
            foreach (var id in source.dids)
                if (!verify.readFileBytes(id).SequenceEqual(edits.GetValueOrDefault(id.id) ?? source.readFileBytes(id)))
                    throw new InvalidDataException($"Story text archive round-trip failed: {id.id:X8}.");
        }
        var backup = path + ".before-story-text";
        if (!File.Exists(backup)) File.Copy(path, backup);
        File.Move(temporary, path, true);
        using var stream = File.OpenRead(path);
        return new { changed = edits.Count, subtitles = subtitles.Values.Sum(t => t.Count), tables = edits.Keys.Select(k => $"{k:X8}"), sha256 = Convert.ToHexString(SHA256.HashData(stream)) };
    }
}
