using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using AC2RE.Definitions;
using DrawingFormat = System.Drawing.Imaging.PixelFormat;

namespace MODAC2.Remaster;

/// <summary>
/// Kingsland's title page on the game's loading screen (0.4.66, your "when the game is loading after the Fallen Kings splash
/// screen, show a title "Kingsland" a custom public server "made by: A.S / O.C" and then let the characters of the player appear
/// in the next page"). After the intro the 2002 client shows its data-patch screen until the character list arrives, and then
/// the character selection; the server holds the list a few seconds (its <c>--title-seconds</c>) so the page is seen.
/// <list type="bullet">
/// <item>Its picture (render surface 0x41003AD5, 1024x598 R8G8B8: the moonlit valley and the game's emblem) becomes the title
/// card: "Kingsland" in gold beneath the emblem, "a custom public server", "made by: A.S / O.C" (<see cref="Card"/>).</item>
/// <item>Its status line (PatchText: the ID_DataPatch_* strings of the interface's table 0x25000012, keyed by the client's own
/// name hash 0x5DEE60: ConnectingGUN 0x5234795B, Connecting2 0x279F415B, Connected 0x959EC3E8, Interrogation 0xF56B2CCC,
/// PatchingDone 0xEDEE91EF) says Kingsland and the stage, in one line: the real-game check showed the game drops line breaks
/// there and cuts a longer line off (<see cref="Edit"/>). A connection that fails still says so (ConnectFailed is as it was).</item>
/// </list>
/// Mod-AC2 edition only (the words are in src\Makers.cs).
/// </summary>
internal static class TitlePage
{
    /// <summary>The interface's string table, which holds the loading screen's lines.</summary>
    internal const uint Table = 0x25000012;
    /// <summary>The loading screen's picture.</summary>
    internal const uint Picture = 0x41003AD5;
    /// <summary>The 2002 data's picture (SHA-256 of the record, its beginning): only that one is made the card.</summary>
    private const string PictureSha = "4B2971748B41D4FA";

    /// <summary>Each loading-screen line as the 2002 data (or an earlier Remastery copy) has it, and the title page's.</summary>
    internal static IReadOnlyList<(string From, string To)> Lines { get; } =
#if HAS_MAKERS && !OPEN_EDITION
    [
        ("Connecting to Authentication Server ...", Stage("connecting through www.mod-ac2.net ...")),
        (MODAC2.Makers.Credit + "\nConnecting through www.mod-ac2.net ...", Stage("connecting through www.mod-ac2.net ...")), // 0.4.38 to 0.4.65
        ("Logging in, please wait ...", Stage("logging in ...")),
        ("Connection successful!", Stage("connected")),
        ("Looking for data to patch...", Stage("preparing your characters ...")),
        ("Patching Done!", MODAC2.Makers.TitleLine),
        // The first title page (0.4.66's first copy): five lines of title the game showed run together on one line.
        (Page("Connecting through www.mod-ac2.net ..."), Stage("connecting through www.mod-ac2.net ...")),
        (Page("Logging in ..."), Stage("logging in ...")),
        (Page("Connected."), Stage("connected")),
        (Page("Preparing your characters ..."), Stage("preparing your characters ...")),
        (Page("Your characters are ready."), MODAC2.Makers.TitleLine),
    ];

    private static string Stage(string stage) => "Kingsland - " + stage;
    private static string Page(string stage) => MODAC2.Makers.Title + "\n\n" + stage;

    /// <summary>Whether a line is the title page's.</summary>
    internal static bool IsTitle(string text) => text.StartsWith("Kingsland - ", StringComparison.Ordinal) || text.StartsWith(MODAC2.Makers.Title, StringComparison.Ordinal);
#else
    [];

    internal static bool IsTitle(string text) => false;
#endif

    /// <summary>
    /// <paramref name="raw"/> (table 0x25000012) with every loading-screen line the title page's, the rest of the table byte for
    /// byte as it was; null when there is nothing to change (already done, or not the Mod-AC2 edition). A line found twice in the
    /// table is left alone.
    /// </summary>
    internal static byte[]? Edit(byte[] raw)
    {
        if (Lines.Count == 0) return null;
        using var reader = new AC2Reader(new MemoryStream(raw)); var table = new StringTable(reader);
        if (reader.BaseStream.Position != raw.Length) throw new InvalidDataException($"0x{Table:X8} does not read whole.");
        var texts = table.strings.Values.SelectMany(e => e.strings).GroupBy(s => s).ToDictionary(g => g.Key, g => g.Count());
        var replaced = Lines.Where(l => texts.GetValueOrDefault(l.From) == 1).ToDictionary(l => l.From, l => l.To);
        if (replaced.Count == 0) return null;
        var output = raw;
        foreach (var (from, to) in replaced) output = RemasterOptions.ReplaceLiteral(output, from, to);
        // Read back: the table reads whole with the same entries, each one's strings as they were except the loading screen's
        // lines, which are the title page's.
        using var check = new AC2Reader(new MemoryStream(output)); var after = new StringTable(check);
        if (check.BaseStream.Position != output.Length || BitConverter.ToUInt32(output, 16) != table.strings.Count ||
            !table.strings.All(e => after.strings.TryGetValue(e.Key, out var now) &&
                now.strings.SequenceEqual(e.Value.strings.Select(s => replaced.GetValueOrDefault(s, s)))))
            throw new InvalidDataException("The title page's table failed its read-back.");
        return output;
    }

    /// <summary>
    /// The loading screen's picture made the title card: the 2002 picture (only that one: null for anything else, as for a card
    /// already made) with a shade over its snow and, beneath the emblem, "Kingsland" in gold, "a custom public server" and
    /// "made by: A.S / O.C"; the record's header and every pixel's layout (rows top down, blue, green, red) as they were.
    /// </summary>
    internal static byte[]? Card(byte[] raw)
    {
#if HAS_MAKERS && !OPEN_EDITION
        if (!Convert.ToHexString(SHA256.HashData(raw)).StartsWith(PictureSha, StringComparison.Ordinal)) return null;
        using var reader = new AC2Reader(new MemoryStream(raw)); var surface = new RenderSurface(reader);
        const int Width = 1024, Height = 598;
        if (surface.pixelFormat != AC2RE.Definitions.PixelFormat.R8G8B8 || surface.width != Width || surface.height != Height ||
            raw.Length != 24 + Width * Height * 3 || BitConverter.ToInt32(raw, 20) != Width * Height * 3)
            throw new InvalidDataException($"0x{Picture:X8} is not the 1024x598 picture the loading screen had.");
        using var picture = TextureClarity.Preview(surface, surface.sourceData);
        Paint(picture);
        var argb = new byte[Width * Height * 4];
        var locked = picture.LockBits(new Rectangle(0, 0, Width, Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, DrawingFormat.Format32bppArgb);
        try { for (var y = 0; y < Height; y++) Marshal.Copy(locked.Scan0 + y * locked.Stride, argb, y * Width * 4, Width * 4); }
        finally { picture.UnlockBits(locked); }
        var output = (byte[])raw.Clone();
        for (var i = 0; i < Width * Height; i++)
        { output[24 + i * 3] = argb[i * 4]; output[24 + i * 3 + 1] = argb[i * 4 + 1]; output[24 + i * 3 + 2] = argb[i * 4 + 2]; }
        return output;
#else
        return null;
#endif
    }

#if HAS_MAKERS && !OPEN_EDITION
    private static void Paint(Bitmap picture)
    {
        using var g = Graphics.FromImage(picture);
        g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAlias;
        g.CompositingQuality = CompositingQuality.HighQuality; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        // A shade over the snow below the emblem, so the words read.
        using (var shade = new LinearGradientBrush(new Rectangle(0, 404, picture.Width, picture.Height - 404),
                   Color.FromArgb(0, 0, 0, 10), Color.FromArgb(185, 0, 0, 10), LinearGradientMode.Vertical))
            g.FillRectangle(shade, 0, 405, picture.Width, picture.Height - 405);
        var family = new[] { "Palatino Linotype", "Book Antiqua", "Georgia", "Times New Roman" }
            .Select(name => FontFamily.Families.FirstOrDefault(f => f.Name == name)).FirstOrDefault(f => f is not null) ?? FontFamily.GenericSerif;
        var lines = MODAC2.Makers.Title.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Words(g, picture.Width, lines[0], family, FontStyle.Bold, 86, 468, gold: true);
        Words(g, picture.Width, lines[1], family, FontStyle.Italic, 31, 530, gold: false);
        Words(g, picture.Width, lines[2], family, FontStyle.Regular, 23, 571, gold: false);
    }

    /// <summary>One line, centred: a soft dark glow, then gold (or parchment) letters with a dark edge.</summary>
    private static void Words(Graphics g, int width, string text, FontFamily family, FontStyle style, float size, float middle, bool gold)
    {
        using var path = new GraphicsPath();
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        path.AddString(text, family, (int)style, size, new RectangleF(0, middle - size, width, size * 2), format);
        for (var wide = 12; wide >= 3; wide -= 3)
            using (var glow = new Pen(Color.FromArgb(gold ? 34 : 26, 0, 0, 0), wide) { LineJoin = LineJoin.Round }) g.DrawPath(glow, path);
        var bounds = path.GetBounds(); bounds.Inflate(2, 2);
        using Brush fill = gold
            ? new LinearGradientBrush(bounds, Color.Empty, Color.Empty, LinearGradientMode.Vertical)
            { InterpolationColors = new ColorBlend { Colors = [Color.FromArgb(255, 255, 244, 196), Color.FromArgb(255, 232, 190, 96), Color.FromArgb(255, 150, 98, 30)], Positions = [0f, 0.5f, 1f] } }
            : new SolidBrush(Color.FromArgb(255, 238, 228, 204));
        g.FillPath(fill, path);
        using var edge = new Pen(gold ? Color.FromArgb(230, 52, 30, 8) : Color.FromArgb(210, 18, 12, 6), gold ? 1.7f : 1.1f) { LineJoin = LineJoin.Round };
        g.DrawPath(edge, path);
    }
#endif

    /// <summary>
    /// <c>Remaster title-page &lt;client&gt; [card.png]</c>: an existing Remastery copy's loading screen made the title page (a copy
    /// built from now on has it already: the options step and the world step). The status lines go into local_English.dat (its
    /// original kept once as .before-title-page) and the card into portal.dat (the original picture's record kept beside it, not a
    /// copy of the whole 1.7 GB archive); the copy's manifest (remaster-grade1.json) is brought up to date, so its file check
    /// still passes. With a picture path, the card is also written there to look at.
    /// </summary>
    internal static object Apply(string client, string? preview = null)
    {
        var lines = Rewrite(client, "local_English.dat", Table, Edit, "title-page", keepWholeArchive: true);
        var card = Rewrite(client, "portal.dat", Picture, Card, "title-card", keepWholeArchive: false);
        if (preview is not null)
        {
            using var dat = new DatReader(Path.Combine(client, "portal.dat"));
            using var reader = new AC2Reader(new MemoryStream(dat.readFileBytes(new DataId(Picture))));
            var surface = new RenderSurface(reader);
            using var bitmap = TextureClarity.Preview(surface, surface.sourceData);
            bitmap.Save(preview);
        }
        return new { lines, card };
    }

    /// <summary>One record of one archive replaced by <paramref name="make"/>'s answer (none: nothing to do), the archive written
    /// whole and read back, and the manifest's checksums brought up to date.</summary>
    private static object Rewrite(string client, string archiveName, uint record, Func<byte[], byte[]?> make, string kind, bool keepWholeArchive)
    {
        var path = Path.Combine(client, archiveName);
        var temporary = path + ".title-page";
        byte[] before, after;
        using (var source = new DatReader(path))
        {
            before = source.readFileBytes(new DataId(record));
            if (make(before) is not { } made) return new { archive = archiveName, changed = 0 };
            after = made;
            using (var writer = new NativeDatWriter(temporary, source))
            {
                foreach (var id in source.dids.OrderBy(d => d.id))
                    writer.Add(id.id, id.id == record ? after : source.readFileBytes(id), source.getEntry(id).date);
                writer.Complete();
            }
            using var verify = new DatReader(temporary);
            foreach (var id in source.dids)
                if (!verify.readFileBytes(id).SequenceEqual(id.id == record ? after : source.readFileBytes(id)))
                    throw new InvalidDataException($"Title page archive round-trip failed: {archiveName} {id.id:X8}.");
        }
        if (keepWholeArchive) { var backup = path + ".before-title-page"; if (!File.Exists(backup)) File.Copy(path, backup); }
        else { var kept = Path.Combine(client, $"{record:X8}.before-title-page"); if (!File.Exists(kept)) File.WriteAllBytes(kept, before); }
        File.Move(temporary, path, true);
        string sha;
        using (var stream = File.OpenRead(path)) sha = Convert.ToHexString(SHA256.HashData(stream));
        var manifestPath = Path.Combine(client, "remaster-grade1.json");
        var manifestUpdated = false;
        if (File.Exists(manifestPath) && JsonNode.Parse(File.ReadAllText(manifestPath)) is JsonObject manifest &&
            manifest["archives"] is JsonArray archives && archives.OfType<JsonObject>().FirstOrDefault(a => (string?)a["name"] == archiveName) is { } archive)
        {
            archive["outputSha256"] = sha;
            var edits = archive["edits"] as JsonArray ?? (JsonArray)(archive["edits"] = new JsonArray());
            var recordId = $"{record:X8}";
            if (edits.OfType<JsonObject>().FirstOrDefault(e => (string?)e["id"] == recordId) is { } edit) edit["afterSha256"] = Convert.ToHexString(SHA256.HashData(after));
            else
            {
                edits.Add(new JsonObject { ["id"] = recordId, ["kind"] = kind, ["beforeSha256"] = Convert.ToHexString(SHA256.HashData(before)),
                    ["afterSha256"] = Convert.ToHexString(SHA256.HashData(after)) });
                archive["changed"] = edits.Count;
            }
            File.WriteAllText(manifestPath, manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            manifestUpdated = true;
        }
        return new { archive = archiveName, changed = 1, record = $"{record:X8}", sha256 = sha, manifestUpdated };
    }
}
