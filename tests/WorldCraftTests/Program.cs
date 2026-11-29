using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Text.Json;
using AC2RE.Definitions;
using GameplayReplay;
using MODAC2;
using MODAC2.WorldCraft;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var failed = 0;
        void Check(bool ok, string message) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {message}"); if (!ok) failed++; }
        var sequence = new EditorSequence();
        Check(!Enumerable.Range(0, 9).Any(i => sequence.Press(0x30, i * 100)) && sequence.Press(0x30, 1000), "exactly ten zero releases unlock the PIN prompt");
        sequence = new(); sequence.Press(0x30, 0); sequence.Press(0x41, 100);
        Check(!Enumerable.Range(0, 9).Any(i => sequence.Press(0x30, 200 + i * 100)), "another key resets the sequence");
        Check(!sequence.Press(0x30, 20000), "a long gap resets the sequence");
        // The editor PIN is never written in the source (a plain hash of an 8-digit PIN is reversed in seconds): Mod-AC2's own is
        // checked only when given in MODAC2_EDITOR_PIN; the comparison and a host's own PIN (GH+ AC2) are checked with test PINs.
        Check(!EditorSequence.VerifyPin("00000000") && !EditorSequence.VerifyPin("12345678") && !EditorSequence.VerifyPin(""), "wrong PINs are refused");
        if (Environment.GetEnvironmentVariable("MODAC2_EDITOR_PIN") is { Length: > 1 } configured)
            Check(EditorSequence.VerifyPin(configured) && !EditorSequence.VerifyPin(configured[..^1]), "the configured PIN is required; a partial PIN is refused");
        var testHash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("2580"));
        Check(EditorSequence.Matches("2580", testHash) && !EditorSequence.Matches("2581", testHash) && !EditorSequence.Matches("258", testHash),
            "the PIN comparison accepts only the exact PIN");
        var hostPin = Path.Combine(Path.GetTempPath(), "modac2-editor-pin-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            Check(HostEditorPin.Check("12") is not null && HostEditorPin.Check("12ab") is not null && HostEditorPin.Check("123456789") is not null &&
                  HostEditorPin.Check("2580") is null, "a host's own editor PIN is 4-8 digits");
            HostEditorPin.ChooseAt(hostPin, "2580");
            Check(HostEditorPin.MatchesAt(hostPin, "2580") && !HostEditorPin.MatchesAt(hostPin, "2581") && !HostEditorPin.MatchesAt(hostPin, "258") &&
                  !File.ReadAllText(hostPin).Contains("\"2580\""), "a host's own editor PIN is kept salted and slow-hashed, and only that PIN opens the editor");
        }
        finally { File.Delete(hostPin); }
        var doc = new CraftDocument();
        try { doc.Climate.RainAmount = 2; doc.Validate(); Check(false, "invalid rain refused"); }
        catch (InvalidDataException) { Check(true, "invalid climate values are refused before writing"); }
        if (args.Length < 2) return failed == 0 ? 0 : 1;
        var exe = Path.GetFullPath(args[0]); var folder = Path.GetDirectoryName(exe)!; var game = args[1];
        var path = Path.Combine(folder, "content", "world-craft.json");
        if (File.Exists(path)) throw new IOException("Use an isolated server folder without existing world craft overrides.");
        doc = new(); doc.PlayerStarts["Human"] = new() { Cell = "75B90031", X = 146, Y = 15, Z = 126.5f };
        doc.Climate.OverrideStartHour = true; doc.Climate.StartHour = 12; doc.Save(path);
        var save = Path.Combine(folder, "craft-test-characters.json");
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in new[] { "--bind", "127.0.0.1", "--port", "29470", "--dats", game, "--data", save, "--dev", "--movecheck", "log" }) info.ArgumentList.Add(arg);
        using var server = Process.Start(info)!; var stdout = server.StandardOutput.ReadToEndAsync(); var stderr = server.StandardError.ReadToEndAsync();
        try
        {
            var until = DateTime.UtcNow.AddSeconds(40);
            while ((!IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(e => e.Port == 29471) ||
                !File.Exists(Path.Combine(folder, "editor-runtime", "catalog.json"))) && !server.HasExited && DateTime.UtcNow < until) Thread.Sleep(100);
            var catalog = JsonSerializer.Deserialize<List<CraftActor>>(File.ReadAllText(Path.Combine(folder, "editor-runtime", "catalog.json")))!;
            Check(catalog.Count > 5000 && catalog.Any(a => a.Kind == "NPC") && catalog.Any(a => a.Kind == "Enemy") && catalog.Any(a => a.Kind == "Prop"), "runtime catalog contains supported props, NPCs and enemy templates");
            using var client = new ReplayClient(29470);
            Check(client.Connect() is null, "editor test client logs in");
            var id = client.CreateCharacter("Craft Walker"); Check(id.id != 0 && client.EnterWorld(id), "new character enters the edited world");
            client.SceneRenderingComplete(); client.Collect(1);
            byte[]? Created(ulong target) => client.Inbox.LastOrDefault(p => p.Length >= 12 && BitConverter.ToUInt32(p) == 0x10058 && BitConverter.ToUInt64(p, 4) == target);
            (uint Cell, float X, float Y, float Z) At(byte[] packet)
            {
                using var r = new AC2Reader(new MemoryStream(packet)); r.ReadUInt32(); r.ReadUInt64(); _ = new VisualDesc(r);
                r.ReadUInt32(); r.ReadUInt16(); r.ReadUInt16(); r.ReadUInt32();
                return (r.ReadUInt32(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            }
            var avatar = Created(id.id);
            Check(avatar is not null && At(avatar) == (0x75B90031u, 146f, 15f, 126.5f), "authored Human start controls the new player's native position");
            Check(client.ServerTime is { } time && Math.Abs(time.Time % 7347 - 7347 / 2d) < 30, "authored start hour drives the native day/night clock");
            var actor = CraftDocument.Clone(catalog.First(a => a.Kind == "NPC" && a.Cell.StartsWith("75B9")));
            actor.Id = "8140FC0000000001"; actor.Name = "Craft Test Resident"; actor.Cell = "75B90031"; actor.X = 140; actor.Y = 15; actor.Z = 126.5f;
            doc.Actors.Add(actor); doc.Save(path); client.Drain();
            var actorId = CraftActor.ParseId(actor.Id);
            Check(client.WaitFor(() => Created(actorId) is not null, 7), "saved duplicate appears live without restarting the server");
            actor.X = 143; doc.Save(path); client.Drain();
            Check(client.WaitFor(() => Created(actorId) is { } p && At(p).X == 143, 7), "changing a placement recreates it at the authored position");
            actor.Cell = "85B90031"; doc.Save(path); client.Drain();
            Check(client.WaitFor(() => Wire.DestroyedIds(client.Inbox).Contains(actorId), 7), "moving to another landblock removes it from the old scene index");
            actor.Cell = "75B90031"; doc.Save(path); client.Drain();
            Check(client.WaitFor(() => Created(actorId) is not null, 7), "moving back reindexes and restores visibility");
            actor.Enabled = false; doc.Save(path); client.Drain();
            Check(client.WaitFor(() => Wire.DestroyedIds(client.Inbox).Contains(actorId), 7), "disabling an authored placement removes it live");
            actor.Enabled = true; doc.Save(path); client.Drain();
            Check(client.WaitFor(() => Created(actorId) is not null, 7), "reenabling restores the same authored identity");
            var good = File.ReadAllText(path); actor.TemplateId = "8140FFFFFFFFFFFF"; doc.Save(path); client.Drain(); client.Collect(3);
            Check(!Wire.DestroyedIds(client.Inbox).Contains(actorId) && !server.HasExited, "an unavailable template is rejected without clearing the running world");
            File.WriteAllText(path, good); client.Collect(3);
            Check(Directory.EnumerateFiles(Path.Combine(folder, "content", "craft-backups")).Count() >= 6, "world saves retain previous documents for rollback");
            using (var form = new WorldEditorForm(folder, game)) form.Snapshot(Path.Combine(folder, "world-editor.png"));
            Check(File.Exists(Path.Combine(folder, "world-editor.png")), "world editor map and inspectors render successfully");
            client.LeaveWorld(); client.Collect(.5); client.Logoff();
        }
        finally
        {
            server.StandardInput.WriteLine("stop"); server.StandardInput.Flush();
            if (!server.WaitForExit(15000)) { server.Kill(true); server.WaitForExit(); }
            File.WriteAllText(Path.Combine(folder, "craft-test-server.log"), stdout.Result + stderr.Result);
        }
        Console.WriteLine(failed == 0 ? "ALL WORLD CRAFT CHECKS PASSED" : $"{failed} FAILED");
        return failed == 0 ? 0 : 1;
    }
}
