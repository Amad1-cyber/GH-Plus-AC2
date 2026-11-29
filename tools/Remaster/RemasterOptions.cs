using System.Text;
using AC2RE.Definitions;

namespace MODAC2.Remaster;

internal static class RemasterOptions
{
#if HAS_MAKERS && !OPEN_EDITION
    // The makers' line (src\Makers.cs, linked only in the Mod-AC2 edition; the public source carries no personal details).
    internal const string ConnectionCredit = MODAC2.Makers.Credit;
#endif

    /// <summary>The makers' line on the connecting screen: only Mod-AC2's own build writes it (false elsewhere).</summary>
    internal static bool IsConnectionCredit(string text) =>
#if HAS_MAKERS && !OPEN_EDITION
        text.StartsWith(ConnectionCredit, StringComparison.Ordinal);
#else
        false;
#endif
    internal static Dictionary<uint, byte[]> Build(DatReader dat, bool audit)
    {
        var edits = new Dictionary<uint, byte[]>();
        foreach (var id in dat.dids.Where(d => d.id >> 24 == 0x25))
        {
            var raw = dat.readFileBytes(id);
            try
            {
                using var reader = new AC2Reader(new MemoryStream(raw)); var table = new StringTable(reader);
                if (reader.BaseStream.Position != raw.Length) continue;
                var changed = false; var replacement = raw;
                foreach (var entry in table.strings)
                    for (var i = 0; i < entry.Value.strings.Count; i++)
                    {
                        var text = entry.Value.strings[i];
#if HAS_MAKERS && !OPEN_EDITION
                        if (text == "Connecting to Authentication Server ...")
                        {
                            if (!audit) replacement = ReplaceLiteral(replacement, text, ConnectionCredit + "\nConnecting through www.mod-ac2.net ...");
                            changed = true;
                        }
#endif
                        if (text.Contains("Remastery", StringComparison.OrdinalIgnoreCase) || (text.Contains("texture", StringComparison.OrdinalIgnoreCase) &&
                            (text.Contains("detail", StringComparison.OrdinalIgnoreCase) || text.Contains("resolution", StringComparison.OrdinalIgnoreCase))))
                            Console.WriteLine($"OPTION {id.id:X8}:{entry.Key.id:X8}: {text}");
                        if (text.Trim().Equals("Texture Detail", StringComparison.OrdinalIgnoreCase) || text.Trim().Equals("Texture Detail:", StringComparison.OrdinalIgnoreCase))
                        { if (!audit) replacement = ReplaceLiteral(replacement, text, "Remastery Grade 2"); changed = true; }
                        else if (text.Contains("Specifies the level of texture detail", StringComparison.OrdinalIgnoreCase) ||
                            text.StartsWith("Adjusts the overall resolution of textures.", StringComparison.Ordinal))
                        { if (!audit) replacement = ReplaceLiteral(replacement, text, "Remastery Grade 2: the highest setting uses the new 2x world, character and equipment textures, and the game may use 4 GB of memory. Lower settings use the original textures."); changed = true; }
                    }
                if (changed && !audit)
                {
                    // 6330 StringTable uses a uint count, not AC2RE's generic ushort count + bucket size.
                    // Keep the entire native structure untouched and replace only the two encrypted literals.
                    if (BitConverter.ToUInt32(replacement, 16) != table.strings.Count) throw new InvalidDataException("Native string-table count changed.");
                    edits[id.id] = replacement;
                }
            }
            catch (Exception e) when (e is InvalidDataException or EndOfStreamException or ArgumentException) { }
        }
        return edits;
    }

    private static byte[] ReplaceLiteral(byte[] raw, string original, string replacement)
    {
        byte[] Encoded(string value)
        { using var stream = new MemoryStream(); using var writer = new AC2Writer(stream); writer.Write(value, Encoding.Unicode); return stream.ToArray(); }
        var before = Encoded(original); var after = Encoded(replacement); var found = -1;
        var needleLength = 2 + original.Length * 2;
        for (var at = 0; at + before.Length <= raw.Length; at += 4)
            if (raw.AsSpan(at, needleLength).SequenceEqual(before.AsSpan(0, needleLength)))
            { if (found >= 0) throw new InvalidDataException("Ambiguous native option literal."); found = at; }
        if (found < 0) throw new InvalidDataException("Native option literal was not found.");
        var result = new byte[raw.Length - before.Length + after.Length];
        raw.AsSpan(0, found).CopyTo(result); after.CopyTo(result, found);
        raw.AsSpan(found + before.Length).CopyTo(result.AsSpan(found + after.Length));
        return result;
    }
}
