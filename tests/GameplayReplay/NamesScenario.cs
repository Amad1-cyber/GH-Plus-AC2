using System.Text.Json;

namespace GameplayReplay;

/// <summary>
/// A character saved by an older build has item names that are still the template "{{item}} ". Entering the world must
/// repair them, both in what is sent and in the saved file. The test runner damages the saved names before this runs.
/// </summary>
internal static class NamesScenario
{
    public static int Run(int port, string? dataPath)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }

        if (dataPath is not null)
        {
            using var before = JsonDocument.Parse(File.ReadAllText(dataPath));
            var stale = before.RootElement.EnumerateArray().SelectMany(c => c.GetProperty("Items").EnumerateArray())
                .Count(i => i.GetProperty("Name").GetString()!.Contains("{{"));
            Check(stale > 0, $"the saved character starts with stale item names ({stale} of them)");
        }

        using var client = new ReplayClient(port);
        var error = client.Connect();
        Check(error is null, "login and the character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return 1;
        var muda = client.Characters.FirstOrDefault(c => c.name == "Muda");
        Check(muda is not null, "the saved character is listed");
        if (muda is null) return 1;

        Check(client.EnterWorld(muda.id), "the character enters the world");
        client.SceneRenderingComplete();
        client.Collect(1.5);
        var entry = client.Drain();
        var items = entry.Where(p => p.Length >= 48 && BitConverter.ToUInt32(p, 0) == Wire.CreateObject &&
                                     BitConverter.ToUInt64(p, 4) >> 48 == 0x8180).Select(Wire.ItemName).ToList();
        Check(items.Count > 0 && items.All(n => n.literalValue is null && n.tableDid.id != 0 && n.variables.Count > 0),
            $"its items are sent with their native names ({items.Count} item(s))");

        client.LeaveWorld();
        Check(client.WaitFor(() => client.Has(0x10027), 3), "leaving the world is confirmed");
        client.Collect(0.5);

        if (dataPath is not null)
        {
            using var after = JsonDocument.Parse(File.ReadAllText(dataPath));
            var names = after.RootElement.EnumerateArray().SelectMany(c => c.GetProperty("Items").EnumerateArray())
                .Select(i => i.GetProperty("Name").GetString() ?? "").ToList();
            Check(names.Count > 0 && names.All(n => n.Trim().Length > 0 && !n.Contains("{{") && !n.Contains('[')),
                $"the saved names were repaired: {string.Join(", ", names)}");
        }
        client.Logoff();
        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        return failures;
    }
}
