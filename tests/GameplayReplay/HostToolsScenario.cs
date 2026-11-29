using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using AC2RE.Definitions;

namespace GameplayReplay;

/// <summary>Local host input against a scratch server and real UDP clients, with no admin authority granted to chat.</summary>
internal static class HostToolsScenario
{
    public static int Run(int port, string serverExe, string dataPath, string gameDirectory)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        if (File.Exists(dataPath)) throw new InvalidOperationException("Host-tools tests require a new scratch characters file.");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(dataPath))!);
        var deadId = new InstanceId(InstanceId.IdType.Player, 1);
        File.WriteAllText(dataPath, JsonSerializer.Serialize(new[] { new {
            Id = deadId.id, Account = "modactest", Name = "Host Dead", Species = SpeciesType.Human, Sex = SexType.Male,
            Class = ClassType.Warrior, Health = 0, MaxHealth = 100, Vigor = 100, MaxVigor = 100,
            Position = new { Cell = 0x75B90031u, X = 150f, Y = 30f, Z = 126.6f, Heading = 0 }
        }}));
        var info = new ProcessStartInfo(serverExe) {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true, StandardInputEncoding = new UTF8Encoding(false)
        };
        foreach (var arg in new[] { "--bind", "127.0.0.1", "--port", port.ToString(), "--dats", gameDirectory, "--data", dataPath, "--live-now", "2026-11-01 12:00" })
            info.ArgumentList.Add(arg);
        using var server = new Process { StartInfo = info };
        var lines = new ConcurrentQueue<string>();
        server.OutputDataReceived += (_, e) => { if (e.Data is not null) lines.Enqueue(e.Data); };
        server.Start();
        server.BeginOutputReadLine();
        var errors = server.StandardError.ReadToEndAsync();
        bool Logged(string text) => lines.Any(l => l.Contains(text, StringComparison.Ordinal));
        bool WaitLog(string text)
        {
            var deadline = DateTime.UtcNow.AddSeconds(8);
            while (!Logged(text) && !server.HasExited && DateTime.UtcNow < deadline) Thread.Sleep(30);
            return Logged(text);
        }
        void Command(string command) { server.StandardInput.WriteLine(command); server.StandardInput.Flush(); }
        try
        {
            Check(WaitLog("World 'Kingsland' listening on 127.0.0.1"), "the host-tools server starts on loopback with separate saved characters");
            if (server.HasExited || !Logged("World 'Kingsland' listening")) return failures + 1;
            Command("help");
            Check(WaitLog("Host commands: status; players;"), "the host can read the command list (since 0.4.35 it starts with status)");
            Command("status");
            Check(WaitLog("Host: up ") && WaitLog(" free; development grade 2;"), "status reports the uptime and the room left for the saves (0.4.44)");
            Command("audit");
            Check(WaitLog("Host: world audit written to world-audit-") && Directory.GetFiles(Path.GetDirectoryName(Path.GetFullPath(dataPath))!, "world-audit-*.md").Length > 0,
                "audit writes the world audit report beside the saves (0.4.50)");
            Command("players");
            Check(WaitLog("Host: 0 character(s) online."), "players reports an empty world");
            using var a = new ReplayClient(port);
            using var b = new ReplayClient(port);
            using var dead = new ReplayClient(port);
            var error = a.Connect() ?? b.Connect() ?? dead.Connect();
            Check(error is null, "three clients log in" + (error is null ? "" : ": " + error));
            if (error is not null) return failures + 1;
            var idA = a.CreateCharacter("Host Walker");
            var idB = b.CreateCharacter("Host Watcher");
            Check(idA.id != 0 && idB.id != 0 && a.EnterWorld(idA), "a living character enters; the other two clients stay in the character list");
            if (idA.id == 0 || idB.id == 0) return failures + 1;
            a.SceneRenderingComplete(); a.Collect(0.5); a.Drain(); b.Drain(); dead.Drain();
            Command("broadcast Welcome to Kingsland");
            Check(a.WaitFor(() => Wire.Chats(a.Inbox).Contains("[Host] Welcome to Kingsland"), 3), "the host's broadcast reaches an in-world player");
            b.Collect(0.3); dead.Collect(0.3);
            Check(!Wire.Chats(b.Inbox).Any(t => t.StartsWith("[Host]")) && !Wire.Chats(dead.Inbox).Any(t => t.StartsWith("[Host]")),
                "a broadcast is not sent to clients still in the character list");
            Check(b.EnterWorld(idB) && dead.EnterWorld(deadId), "the observer and the saved dead character enter");
            b.SceneRenderingComplete(); dead.SceneRenderingComplete();
            void Settle(double seconds)
            {
                var deadline = DateTime.UtcNow.AddSeconds(seconds);
                while (DateTime.UtcNow < deadline) { a.Collect(0.05); b.Collect(0.05); dead.Collect(0.05); }
            }
            bool WaitBoth(Func<bool> done)
            {
                var deadline = DateTime.UtcNow.AddSeconds(4);
                while (!done() && DateTime.UtcNow < deadline) Settle(0.1);
                return done();
            }
            Settle(1.5);
            Command("players");
            Check(WaitLog("Host: 3 character(s) online.") && WaitLog("Host: Host Dead, level 1, Human, dead,") &&
                  WaitLog("Host: Host Walker, level 1, Human, alive,"), "players lists exact names, levels, species, life state and cells");
            var heldIds = Wire.CreatedIds(b.Transcript, 0x8180).Where(id => ((id >> 8) & 0xFFFFFFFF) == (idA.id & 0xFFFFFFFF)).ToList();
            Check(heldIds.Count > 0, "the observer sees the first character's held equipment before the kick");
            a.Drain(); b.Drain(); dead.Drain();
            const string broadcast = "Maintenance — café in five minutes. @kick Host Watcher";
            Command("broadcast " + broadcast);
            Check(WaitBoth(() => new[] { a, b, dead }.All(c => Wire.Chats(c.Inbox).Contains("[Host] " + broadcast))),
                "a host announcement reaches all players, including the dead, and its text is not executed");
            a.Drain(); b.Drain(); dead.Drain();
            foreach (var text in new[] { "@kick Host Watcher", "@sendhome Host Watcher", "@broadcast forged", "kick Host Watcher" })
                a.Script(Wire.SayRequest, Wire.Text(text));
            Check(WaitBoth(() => Wire.Chats(b.Inbox).Any(t => t.Contains("kick Host Watcher\""))), "ordinary chat still reaches the observer");
            Check(!a.Disconnected && !b.Disconnected && !Wire.Chats(b.Inbox).Any(t => t.StartsWith("[Host]")) &&
                  !Wire.PositionsOf(b.Inbox, idB.id).Any() && !Logged("Host: kicked"), "player chat cannot kick, move a player or impersonate a host broadcast");

            a.SendPosition(0x75B90031, 155, 30, 126.6f);
            Check(WaitBoth(() => Wire.PositionsOf(b.Inbox, idA.id).Any(p => p.X == 155)), "a position change is seen by the observer");
            a.Drain(); b.Drain();
            Command("sendhome host walker");
            bool AtStart(ReplayClient c) => Wire.PositionsOf(c.Inbox, idA.id).Any(p => p.Cell == 0x75B90031 && Math.Abs(p.X - 131.13126f) < 0.01f && Math.Abs(p.Y - 13.535009f) < 0.01f);
            Check(WaitBoth(() => AtStart(a) && AtStart(b)), "sendhome matches a spaced name without case sensitivity and moves both client views to the correct start");
            Check(WaitLog("Host: sent Host Walker home."), "the recovery is recorded in the host log");
            using (var saved = JsonDocument.Parse(File.ReadAllText(dataPath)))
                Check(Math.Abs(saved.RootElement.EnumerateArray().Single(c => c.GetProperty("Id").GetUInt64() == idA.id)
                    .GetProperty("Position").GetProperty("X").GetSingle() - 131.13126f) < 0.01f, "the recovered position is saved immediately");
            dead.Drain();
            Command("sendhome Host Dead");
            Check(WaitLog("Host: Host Dead is dead. Use Resurrect"), "sendhome refuses to bypass death and resurrection");
            dead.Collect(0.2);
            Check(!Wire.PositionsOf(dead.Inbox, deadId.id).Any() && !Wire.DeathLocks(dead.Inbox).Contains(0u), "a refused recovery neither moves nor unlocks the dead character");
            Command("kick Nobody");
            Check(WaitLog("Host: no unique online character named 'Nobody'."), "a missing target is reported without kicking another player");
            Command("broadcast"); Command("players unexpected"); Command("not-a-command");
            Check(WaitLog("Host: unknown or incomplete command."), "incomplete and unknown commands are rejected without stopping the server");
            Command("broadcast " + new string('x', 513));
            Check(WaitLog("Host: use one line of at most 512 characters."), "overlong host input is refused");
            a.Drain(); b.Drain();
            a.SendPosition(0x75B90031, 145, 25, 126.6f);
            Check(WaitBoth(() => Wire.PositionsOf(b.Inbox, idA.id).Any(p => p.X == 145)), "a fresh position reaches the server just before the kick");
            b.Drain();
            Command("kick Host Walker");
            Check(WaitBoth(() => a.Disconnected && Wire.DestroyedIds(b.Inbox).Contains(idA.id)), "kick sends a network disconnect and removes the avatar from the observer");
            Check(heldIds.All(id => Wire.DestroyedIds(b.Inbox).Contains(id)), "kick also removes the held equipment from the observer");
            Check(WaitLog("Host: kicked Host Walker."), "the kick is recorded in the host log");
            using (var saved = JsonDocument.Parse(File.ReadAllText(dataPath)))
                Check(saved.RootElement.EnumerateArray().Single(c => c.GetProperty("Id").GetUInt64() == idA.id)
                    .GetProperty("Position").GetProperty("X").GetSingle() == 145, "kick saves the latest position rather than waiting for periodic saving");
            b.Drain();
            a.Script(Wire.SayRequest, Wire.Text("stale kicked connection"));
            Settle(0.4);
            Check(!Wire.Chats(b.Inbox).Any(t => t.Contains("stale kicked connection")), "the old connection cannot keep sending gameplay after a kick");
            using var returned = new ReplayClient(port);
            Check(returned.Connect() is null && returned.Characters.Any(c => c.id.id == idA.id) && returned.EnterWorld(idA),
                "the kicked player can reconnect with the saved character (a kick is not a ban)");
            returned.SceneRenderingComplete();

            // ---- teleport ----------------------------------------------------------------------------------------------
            bool Settled(Func<bool> done)
            {
                var deadline = DateTime.UtcNow.AddSeconds(4);
                while (!done() && DateTime.UtcNow < deadline) { returned.Collect(0.05); b.Collect(0.05); dead.Collect(0.05); }
                return done();
            }
            bool MovedTo(float x, float y) => Wire.PositionsOf(returned.Inbox, idA.id).Any(p => Math.Abs(p.X - x) < 0.05f && Math.Abs(p.Y - y) < 0.05f);
            returned.Drain();
            Command("teleport host walker to Host Watcher");
            Check(Settled(() => MovedTo(131.13126f, 13.535009f)) && WaitLog("Host: teleported Host Walker to Host Watcher"),
                "teleport moves a character to another online character");
            returned.Drain();
            Command("teleport Host Walker 0x75B90031 140 20 126.6");
            Check(Settled(() => MovedTo(140, 20)) && WaitLog("Host: teleported Host Walker to cell 0x75B90031 (140.0, 20.0, 126.6)"),
                "teleport moves a character to a cell and coordinates");
            Command("teleport Host Walker to Arwic");
            Check(WaitLog("Host: teleported Host Walker to Arwic, cell 0x"), "teleport knows the towns by name");
            Command("teleport Host Walker to the Arwic Mines");
            Check(WaitLog("Host: teleported Host Walker to the Arwic Mines, cell 0x"), "...and the dungeons");
            Command("teleport Host Walker to home");
            Check(WaitLog("Host: teleported Host Walker to their starting place"), "...and home");
            Command("teleport Host Walker to Nowhere At All");
            Check(WaitLog("Host: no place called 'Nowhere At All'."), "an unknown place is reported and nobody moves");
            Command("teleport Host Walker 0x75B90031 900 20 126.6");
            Check(WaitLog("is not a place in this world"), "coordinates outside the landblock are refused");
            Command("teleport Host Dead to Arwic");
            Check(WaitLog("Host: Host Dead is dead. Use Resurrect before moving them."), "teleport does not bypass death either");

            // ---- password reset (for the online bridge) ----------------------------------------------------------------
            var folder = Path.GetDirectoryName(Path.GetFullPath(dataPath))!;
            Command("password reset Host Watcher");
            Check(WaitLog("Host: opened account 'modactest': the next player who joins through your link"),
                "password reset names the character's account and opens it for a new password");
            using (var accounts = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "accounts.json"))))
                Check(accounts.RootElement.GetProperty("modactest").GetProperty("Allowed").GetBoolean() &&
                      accounts.RootElement.GetProperty("modactest").GetProperty("StoredKey").GetString() == "",
                    "accounts.json marks the account open, with no stored key");

            // ---- bans --------------------------------------------------------------------------------------------------
            // All three replay clients use the captured login's account, so a ban closes every one of them.
            Command("ban Host Watcher because testing bans");
            Check(Settled(() => returned.Disconnected && b.Disconnected && dead.Disconnected) &&
                  WaitLog("Host: banned account 'modactest' (testing bans); 3 connection(s) closed."),
                "ban finds the character's account and closes all of its connections");
            using (var bans = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "bans.json"))))
                Check(bans.RootElement.GetProperty("modactest").GetProperty("Reason").GetString() == "testing bans", "the ban is saved with its reason");
            Command("bans");
            Check(WaitLog("Host: 1 banned account(s).") && WaitLog("Host: 'modactest' since "), "bans lists it");
            using (var refused = new ReplayClient(port))
                Check(refused.Connect() is not null && WaitLog("account 'modactest' is banned (testing bans)."), "a banned account's login gets no reply, and the log says why");
            Command("unban modactest");
            Check(WaitLog("Host: unbanned account 'modactest'."), "unban lets it back in");

            // ---- reset ---------------------------------------------------------------------------------------------------
            using var again = new ReplayClient(port);
            Check(again.Connect() is null && again.EnterWorld(idA), "after the unban the account logs in again");
            again.SceneRenderingComplete(); again.Collect(0.5);
            int ItemsOf(ulong id)
            {
                using var saved = JsonDocument.Parse(File.ReadAllText(dataPath));
                return saved.RootElement.EnumerateArray().Single(c => c.GetProperty("Id").GetUInt64() == id).GetProperty("Items").GetArrayLength();
            }
            var itemsBefore = ItemsOf(idA.id);
            Command("reset Host Walker");
            Check(WaitLog("Host: 'reset Host Walker confirm' starts Host Walker again at level 1") && !again.Disconnected && ItemsOf(idA.id) == itemsBefore,
                "reset without confirm only says what it would do");
            var backupsBefore = Directory.Exists(Path.Combine(folder, "backups")) ? Directory.GetFiles(Path.Combine(folder, "backups")).Length : 0;
            Command("reset Host Walker confirm");
            Check(WaitLog("Host: reset Host Walker (was level 1, ") && again.WaitFor(() => again.Disconnected, 3),
                "reset confirm disconnects the character and starts it again");
            using (var saved = JsonDocument.Parse(File.ReadAllText(dataPath)))
            {
                var walker = saved.RootElement.EnumerateArray().Single(c => c.GetProperty("Id").GetUInt64() == idA.id);
                Check(itemsBefore > 0 && walker.GetProperty("Items").GetArrayLength() == 0 && walker.GetProperty("Position").ValueKind == JsonValueKind.Null &&
                      walker.GetProperty("Name").GetString() == "Host Walker" && walker.GetProperty("Level").GetUInt32() == 1,
                    $"the reset character keeps its name and starts with nothing ({itemsBefore} item(s) before) at its starting place");
            }
            var backups = Directory.GetFiles(Path.Combine(folder, "backups"), "characters-*.json").Order(StringComparer.Ordinal).ToArray();
            using (var newest = JsonDocument.Parse(File.ReadAllText(backups[^1])))
                Check(backups.Length > backupsBefore && newest.RootElement.EnumerateArray()
                          .Single(c => c.GetProperty("Id").GetUInt64() == idA.id).GetProperty("Items").GetArrayLength() == itemsBefore,
                    "a backup made just before the reset keeps the character as it was");
            Command("\uFEFFstop");
            Check(server.WaitForExit(5000) && server.ExitCode == 0, "stop still shuts down cleanly, including a wrapper's leading BOM");
        }
        finally
        {
            if (!server.HasExited)
            {
                Command("stop");
                if (!server.WaitForExit(5000)) { server.Kill(); server.WaitForExit(); }
            }
            server.WaitForExit(); // finish the asynchronous stdout collector
            File.WriteAllLines(Path.Combine(Path.GetDirectoryName(dataPath)!, "host-tools-stdout.log"), lines);
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(dataPath)!, "host-tools-stderr.log"), errors.GetAwaiter().GetResult());
        }
        Check(!lines.Any(l => l.Contains("WARNING")) && errors.Result.Length == 0, "the scratch server reports no warnings or stderr");
        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        return failures;
    }
}
