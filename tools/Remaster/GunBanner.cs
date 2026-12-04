using System.Security.Cryptography;
using System.Text.Json.Nodes;
using AC2RE.Definitions;
using MODAC2.WorldCraft;

namespace MODAC2.Remaster;

/// <summary>
/// The game's GUN banner (2 December 2026, the screenshot of your "fix the loading point of the game ... no stopping moment"). The 2002 client
/// logs into a "GUN server" (Microsoft Games' account service, gone) through its GunDll when the world loads, and says in a banner at the top
/// of the screen "Cannot connect to GUN server.  It may be down, or you did not connect through the launcher." when that fails, which it does
/// at every start here (nothing registers GunDll, so the failure is at once: no wait, only the alarming line). Kingsland has no GUN server and
/// needs none: the line is replaced by one that says so (string 0x73651CBE of the interface table 0x25000002, a line ending in a line feed). Applied with the option
/// strings (<see cref="RemasterOptions.Build"/>: new copies, and <c>repair-options</c> for a copy that exists).
/// </summary>
internal static class GunBanner
{
    internal const uint Table = 0x25000002;
    internal const string From = "Cannot connect to GUN server.  It may be down, or you did not connect through the launcher.\n";
    internal const string To = "No GUN server is needed here: you are playing Kingsland through MOD-AC2S.\n";

    /// <summary>
    /// The banner of an existing Remastery copy (<c>Remaster gun-banner CLIENT</c>, run by the Player at Play once per version): the one record of
    /// local_English.dat rewritten, everything else as it was, the manifest told the new hash. False when it holds the line already.
    /// </summary>
    internal static bool Apply(string directory)
    {
        var manifestPath = Path.Combine(directory, "remaster-grade1.json");
        if (!File.Exists(manifestPath)) throw new InvalidDataException("Choose a generated Remastery client folder.");
        var path = Path.Combine(directory, "local_English.dat"); var temporary = path + ".gun-banner.tmp";
        byte[] friendly;
        using (var source = new DatReader(path))
        {
            if (!source.contains(new DataId(Table)) || Edit(source.readFileBytes(new DataId(Table))) is not { } edited) return false;
            friendly = edited;
            File.Copy(path, temporary, overwrite: true);
            using (var writer = new NativeDatWriter(temporary, source, append: true))
            {
                foreach (var id in source.dids)
                    if (id.id != Table) writer.AddExisting(source.getEntry(id));
                writer.Add(Table, friendly, source.getEntry(new DataId(Table)).date);
                writer.Complete();
            }
            using var verify = new DatReader(temporary);
            if (verify.dids.Count() != source.dids.Count() || source.dids.Any(id => !verify.contains(id)) || !Told(verify.readFileBytes(new DataId(Table))))
                throw new InvalidDataException("The GUN banner did not round-trip through the DAT archive.");
            NativeDatRepair.Validate(verify);
        }
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        var archive = manifest["archives"]!.AsArray().SingleOrDefault(a => a!["name"]!.GetValue<string>() == "local_English.dat");
        if (archive is not null)
        {
            using (var stream = File.OpenRead(temporary)) archive["outputSha256"] = Convert.ToHexString(SHA256.HashData(stream));
            if (archive["edits"] is JsonArray edits && !edits.Any(e => e!["kind"]?.GetValue<string>() == "gun-banner"))
                edits.Add(new JsonObject { ["id"] = $"{Table:X8}", ["kind"] = "gun-banner", ["afterSha256"] = Convert.ToHexString(SHA256.HashData(friendly)) });
        }
        File.WriteAllText(manifestPath + ".tmp", manifest.ToJsonString(CraftDocument.Json));
        File.Move(temporary, path, overwrite: true);
        File.Move(manifestPath + ".tmp", manifestPath, overwrite: true);
        return true;
    }

    /// <summary>Whether the table, read back, tells the replacement line.</summary>
    internal static bool Told(byte[] raw)
    {
        using var reader = new AC2Reader(new MemoryStream(raw));
        return new StringTable(reader).strings.Values.Any(v => v.strings.Any(s => s == To));
    }

    /// <summary>The table with the banner replaced; null when it is not in it (already replaced, or another table).</summary>
    internal static byte[]? Edit(byte[] raw)
    {
        try { return RemasterOptions.ReplaceLiteral(raw, From, To); }
        catch (InvalidDataException) { return null; }
    }
}
