using System.IO;
using System.Text.Json;
using MODAC2.Server;

namespace MODAC2.ServerTool;

internal static class WorldDataFiles
{
    internal static string CharacterPath(string folder) => Path.Combine(folder, "characters.json");

    internal static string BackupFolder(string folder) => CharacterBackups.FolderFor(CharacterPath(folder));

    internal static string BackupCharacters(string folder)
    {
        var (ok, message) = CharacterBackups.Make(CharacterPath(folder), DateTime.Now);
        return ok ? message : throw new IOException(message);
    }

    internal static string RestoreCharacters(string folder, string backup)
    {
        var bytes = File.ReadAllBytes(backup);
        using (var document = JsonDocument.Parse(bytes.AsMemory(bytes.AsSpan().StartsWith("\uFEFF"u8) ? 3 : 0)))
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Array || !root.EnumerateArray().All(IsCharacter))
                throw new InvalidDataException("Choose a valid MOD-AC2Server character backup file.");
        }

        // Keep the previous save before the atomic replacement so a host can undo a restore.
        BackupCharacters(folder);
        var save = CharacterPath(folder);
        var temp = save + ".restore";
        using (var stream = File.Create(temp))
        {
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }
        File.Move(temp, save, overwrite: true);
        return $"Restored characters from {Path.GetFileName(backup)}.";
    }

    private static bool IsCharacter(JsonElement entry) => entry.ValueKind == JsonValueKind.Object &&
        entry.TryGetProperty("Id", out var id) && id.ValueKind == JsonValueKind.Number && id.TryGetUInt64(out _) &&
        entry.TryGetProperty("Account", out var account) && account.ValueKind == JsonValueKind.String &&
        entry.TryGetProperty("Name", out var name) && name.ValueKind == JsonValueKind.String;

    internal static int? CountInWorld(string folder, DateTime startedUtc)
    {
        var path = Path.Combine(folder, "editor-runtime", "players.json");
        try
        {
            if (File.GetLastWriteTimeUtc(path) < startedUtc) return null;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var document = JsonDocument.Parse(stream);
            return document.RootElement.ValueKind == JsonValueKind.Array ? document.RootElement.GetArrayLength() : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
}
