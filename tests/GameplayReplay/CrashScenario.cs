using System.Text.Json;

namespace GameplayReplay;

/// <summary>
/// An actual crash with a player in the world (build 204, the 1.0.00 list's "an actual crash while online is restarted by the watchdog
/// and players reconnect"; the live world's watchdog brought the server back 13 s after a crash on 4 December). 'crash': a player earns
/// experience and takes a Broadsword, and stays in the world; the runner then ends the server at once (no shutdown of its own).
/// 'crash-resume', the server started again as the watchdog starts it: the same account signs in again, the character enters, and its
/// experience and its Broadsword are as they were before the crash.
/// </summary>
internal static class CrashScenario
{
    private const string Name = "Crashtest";
    private const uint Broadsword = 0x47000F1B;

    private static (ulong Experience, int Swords)? Saved(string dataPath)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(dataPath));
        var who = doc.RootElement.EnumerateArray().FirstOrDefault(c => c.GetProperty("Name").GetString() == Name);
        if (who.ValueKind != JsonValueKind.Object) return null;
        var swords = who.GetProperty("Items").EnumerateArray().Count(i => i.GetProperty("Entity").GetUInt32() == Broadsword &&
            (!i.TryGetProperty("Bonded", out var b) || b.ValueKind != JsonValueKind.True));
        return (who.GetProperty("Experience").GetUInt64(), swords);
    }

    private static string StateFile(string dataPath) => Path.Combine(Path.GetDirectoryName(dataPath)!, "crash-before.json");

    public static int Run(int port, string? dataPath)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        if (dataPath is null) { Check(false, "the saved characters' file is given"); return 1; }
        var c = new ReplayClient(port); // left open on purpose: the server is killed with this player in the world
        var error = c.Connect();
        var id = error is null ? c.CreateCharacter(Name) : default;
        Check(id.id != 0 && c.EnterWorld(id), "a player enters the world" + (error is null ? "" : $" ({error})"));
        if (id.id == 0) return failures;
        c.SceneRenderingComplete(); c.Collect(1.5);
        bool Heard(string text) => Wire.Chats(c.Inbox).Any(t => t.Contains(text, StringComparison.Ordinal));
        void Say(string text) { c.Drain(); c.Script(Wire.SayRequest, Wire.Text(text)); }
        Say("@xp 5000"); c.WaitFor(() => Heard("You reached level") || Heard("experience"), 3); c.Collect(0.5);
        Say($"@item {Broadsword:X8}"); c.WaitFor(() => Heard("Broadsword"), 3); c.Collect(1.0);
        var before = Saved(dataPath);
        Check(before is { Experience: > 0, Swords: 1 }, $"its experience and the Broadsword are saved before the crash ({before})");
        if (before is { } state) File.WriteAllText(StateFile(dataPath), JsonSerializer.Serialize(new[] { state.Experience, (ulong)state.Swords }));
        Console.WriteLine(failures == 0 ? "READY FOR THE CRASH (the player stays in the world)" : $"{failures} FAILED");
        return failures;
    }

    public static int Resume(int port, string? dataPath)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        if (dataPath is null || !File.Exists(StateFile(dataPath))) { Check(false, "the state before the crash was recorded"); return 1; }
        var before = JsonSerializer.Deserialize<ulong[]>(File.ReadAllText(StateFile(dataPath)))!;
        using var c = new ReplayClient(port);
        var error = c.Connect();
        Check(error is null, "after the crash and the restart, the player's account signs in again" + (error is null ? "" : $" ({error})"));
        if (error is not null) return failures;
        var me = c.Characters.FirstOrDefault(x => x.name == Name);
        Check(me is not null, "its character is listed");
        if (me is null) return failures;
        var entered = c.EnterWorld(me.id);
        Check(entered, "and enters the world again");
        if (!entered) return failures;
        c.SceneRenderingComplete(); c.Collect(1.5);
        var after = Saved(dataPath);
        Check(after is { } a && a.Experience == before[0] && (ulong)a.Swords == before[1],
            $"its experience ({after?.Experience} of {before[0]}) and its Broadsword ({after?.Swords}) are as they were before the crash");
        c.Drain(); c.LeaveWorld(); c.Collect(0.6); c.Drain();
        c.DeleteCharacter(me.id); c.Collect(0.4); c.Logoff();
        Console.WriteLine(failures == 0 ? "ALL CRASH CHECKS PASSED" : $"{failures} FAILED");
        return failures;
    }
}
