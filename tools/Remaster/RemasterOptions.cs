using System.Text;
using AC2RE.Definitions;

namespace MODAC2.Remaster;

internal static class RemasterOptions
{
#if HAS_MAKERS && !OPEN_EDITION
    // The makers' line (src\Makers.cs, linked only in the Mod-AC2 edition; the public source carries no personal details).
    internal const string ConnectionCredit = MODAC2.Makers.Credit;
#endif

    /// <summary>The makers' line on the connecting screen (since 0.4.66 the title page, TitlePage.cs): only Mod-AC2's own build
    /// writes it (false elsewhere).</summary>
    internal static bool IsConnectionCredit(string text) =>
#if HAS_MAKERS && !OPEN_EDITION
        text.StartsWith(ConnectionCredit, StringComparison.Ordinal) || TitlePage.IsTitle(text);
#else
        false;
#endif
    internal static Dictionary<uint, byte[]> Build(DatReader dat, bool audit, int grade = 4)
    {
        var label = $"Remastery Grade {grade}";
        var tooltip = grade >= Meadow.Grade
            ? "The highest setting shows the grass and flowers far out, and photographed grass and rock on the land at twice the detail, with the earlier texture and lighting upgrades."
            : grade >= 6
            ? "The highest setting uses the 2x textures of Grade 5 (mountains, terrain, outdoor scenery, portals) and the full-size relief of the landscape, and the game may use 4 GB of memory. Lower settings use the original texture levels."
            : grade == 5
            ? "The highest setting adds enhanced mountain, terrain, outdoor scenery and portal textures to the 2x colour and relief maps. Lower settings use the original texture levels."
            : "The highest setting uses the new 2x world, creature, character and equipment textures and the materials' 2x relief (bump) maps, and the game may use 4 GB of memory. Lower settings use the original textures.";
        var edits = new Dictionary<uint, byte[]>();
        foreach (var id in dat.dids.Where(d => d.id >> 24 == 0x25))
        {
            var raw = dat.readFileBytes(id);
            // The GUN banner, which says an alarming thing at every start, says what is so (GunBanner.cs). Its table is read apart: it is not laid out as the option tables are.
            if (id.id == GunBanner.Table)
            {
                if (GunBanner.Edit(raw) is { } friendly) { Console.WriteLine($"GUN banner {id.id:X8}: replaced."); if (!audit) edits[id.id] = friendly; }
                continue;
            }
            try
            {
                using var reader = new AC2Reader(new MemoryStream(raw)); var table = new StringTable(reader);
                if (reader.BaseStream.Position != raw.Length) continue;
                var changed = false; var replacement = raw;
                foreach (var entry in table.strings)
                    for (var i = 0; i < entry.Value.strings.Count; i++)
                    {
                        var text = entry.Value.strings[i];
                        if (text.Contains("Remastery", StringComparison.OrdinalIgnoreCase) || (text.Contains("texture", StringComparison.OrdinalIgnoreCase) &&
                            (text.Contains("detail", StringComparison.OrdinalIgnoreCase) || text.Contains("resolution", StringComparison.OrdinalIgnoreCase))))
                            Console.WriteLine($"OPTION {id.id:X8}:{entry.Key.id:X8}: {text}");
                        // A copy labelled by an earlier grade ("Remastery Grade 2", its tooltip): relabelled, not left behind.
                        var earlierLabel = IsGradeLabel(text);
                        var earlierTooltip = IsGradeTooltip(text);
                        if (text == label || text == $"{label}: {tooltip}") continue;
                        if (earlierLabel || text.Trim().Equals("Texture Detail", StringComparison.OrdinalIgnoreCase) || text.Trim().Equals("Texture Detail:", StringComparison.OrdinalIgnoreCase))
                        { if (!audit) replacement = ReplaceLiteral(replacement, text, label); changed = true; }
                        else if (earlierTooltip || text.Contains("Specifies the level of texture detail", StringComparison.OrdinalIgnoreCase) ||
                            text.StartsWith("Adjusts the overall resolution of textures.", StringComparison.Ordinal))
                        { if (!audit) replacement = ReplaceLiteral(replacement, text, $"{label}: {tooltip}"); changed = true; }
                    }
                // The loading screen's lines become Kingsland's title page (TitlePage.cs, 0.4.66; Mod-AC2 edition only), where the
                // connecting line had carried the makers' line since 0.4.38.
                if (id.id == TitlePage.Table && TitlePage.Edit(replacement) is { } titled)
                {
                    if (!audit) replacement = titled;
                    changed = true;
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

    /// <summary>The selector's label as an earlier grade wrote it ("Remastery Grade 4"): relabelled by every later grade (Grade 6 found
    /// the pattern ending at 4, so a Grade 5 copy would have been left labelled Grade 5).</summary>
    internal static bool IsGradeLabel(string text) => System.Text.RegularExpressions.Regex.IsMatch(text, @"^Remastery Grade (?:[1-9]|10)$");

    internal static bool IsGradeTooltip(string text) => System.Text.RegularExpressions.Regex.IsMatch(text, @"^Remastery Grade (?:[1-9]|10): ");

    internal static byte[] ReplaceLiteral(byte[] raw, string original, string replacement)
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
