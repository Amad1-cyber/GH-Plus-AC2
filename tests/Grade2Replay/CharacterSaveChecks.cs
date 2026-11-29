using System.Text.Json;
using MODAC2.Server;

internal static class CharacterSaveChecks
{
    internal static void Run(Action<bool, string> check)
    {
        if (!OperatingSystem.IsWindows()) return; // Windows denies replacement of an open destination.
        var folder = Path.Combine(Path.GetTempPath(), "modac2-save-lock-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "characters.json");
        File.WriteAllText(path, "[{\"Name\":\"Before\"}]");
        var store = new CharacterStore(path);
        store.Named("Before")!.Name = "After";
        using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            using var started = new ManualResetEventSlim();
            var saving = Task.Run(() => { started.Set(); store.Save(); });
            started.Wait(); Thread.Sleep(80);
            check(!saving.IsCompleted && File.ReadAllText(path) == "[{\"Name\":\"Before\"}]",
                "a locked destination preserves the old save while replacement retries");
            locked.Dispose(); saving.GetAwaiter().GetResult();
        }
        check(JsonSerializer.Deserialize<SavedCharacter[]>(File.ReadAllText(path))!.Single().Name == "After",
            "a brief Windows file lock clears and the same save request commits the changed character");
        store.Named("After")!.Name = "Unsaved";
        using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var refused = false;
            try { store.Save(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { refused = true; }
            check(refused && JsonSerializer.Deserialize<SavedCharacter[]>(File.ReadAllText(path))!.Single().Name == "After",
                "persistent save access failure stays visible and preserves the last committed character");
        }
        store.Save();
        check(JsonSerializer.Deserialize<SavedCharacter[]>(File.ReadAllText(path))!.Single().Name == "Unsaved" && !File.Exists(path + ".tmp"),
            "saving recovers after persistent access returns without leaving a partial destination");
    }
}
