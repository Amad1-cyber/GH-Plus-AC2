using System.Diagnostics;
using System.Text.Json;

namespace GameplayReplay;

/// <summary>Persistent simulated clients, real elapsed time, loss recovery and exact-once saved XP.</summary>
internal static class SoakScenario
{
    internal static int Run(int port, string savePath, double seconds, int playerCount)
    {
        if (seconds < 30) throw new ArgumentOutOfRangeException(nameof(seconds), "Use at least 30 seconds; release soak is 14400.");
        if (playerCount is not (3 or 4)) throw new ArgumentOutOfRangeException(nameof(playerCount), "Use three or four simulated players.");
        var clients = Enumerable.Range(0, playerCount).Select(_ => new ReplayClient(port)).ToArray();
        var names = new[] { "Soak Alin", "Soak Bera", "Soak Cora", "Soak Deni" };
        var earned = new ulong[clients.Length];
        (ulong Total, ulong Available)[] SavedExperience()
        {
            using var saved = JsonDocument.Parse(File.ReadAllText(savePath));
            var characters = saved.RootElement.EnumerateArray().ToDictionary(c => c.GetProperty("Name").GetString()!);
            return names.Take(playerCount).Select(name =>
            {
                var character = characters[name];
                return (character.GetProperty("Experience").GetUInt64(), character.GetProperty("AvailableExperience").GetUInt64());
            }).ToArray();
        }
        var timer = Stopwatch.StartNew(); var cycle = 0; var nextAward = 0d; var nextRelog = 1800d;
        void Pump(double duration)
        {
            var until = Stopwatch.GetTimestamp() + duration * Stopwatch.Frequency;
            while (Stopwatch.GetTimestamp() < until)
                foreach (var c in clients) { c.Collect(.015); if (c.Disconnected) throw new IOException("A soak client disconnected."); }
        }
        void Until(Func<bool> condition, string failure)
        {
            var deadline = Stopwatch.GetTimestamp() + 8 * Stopwatch.Frequency;
            while (!condition() && Stopwatch.GetTimestamp() < deadline) Pump(.05);
            if (!condition()) throw new InvalidDataException(failure);
        }
        try
        {
            for (var i = 0; i < clients.Length; i++)
            {
                var c = clients[i];
                if (c.Connect() is { } error) throw new IOException(error);
                var id = c.CreateCharacter(names[i]);
                if (id.id == 0 || !c.EnterWorld(id)) throw new IOException("Soak character could not enter.");
                c.SceneRenderingComplete();
            }
            Pump(1);
            // The normal starter kit may grant spendable XP independently of total XP.
            var startingExperience = SavedExperience();
            timer.Restart();
            Console.WriteLine($"START {DateTimeOffset.UtcNow:O}; {playerCount} simulated clients; required {seconds:0} actual seconds.");
            while (timer.Elapsed.TotalSeconds < seconds)
            {
                cycle++;
                foreach (var c in clients) { c.Drain(); c.Transcript.Clear(); }
                var token = $"soak-{cycle}";
                for (var i = 0; i < clients.Length; i++)
                {
                    clients[i].SendPosition(0x75B90031, 135 + i * 2 + cycle % 2, 15, 126.5f);
                    clients[i].Script(Wire.TellRequest, Wire.Tell(token, names[(i + 1) % clients.Length]));
                }
                Until(() => clients.All(c => Wire.Chats(c.Inbox).Any(t => t.Contains("tells you") && t.Contains(token))), "A multiplayer tell was lost or stalled.");
                if (clients.Any(c => Wire.Chats(c.Inbox).Count(t => t.Contains("tells you") && t.Contains(token)) != 1))
                    throw new InvalidDataException("A multiplayer tell was delivered more than once.");
                if (timer.Elapsed.TotalSeconds >= nextAward)
                {
                    for (var i = 0; i < clients.Length; i++)
                    {
                        var c = clients[i]; c.Drain();
                        c.DropNextMessageDatagram = true;
                        c.Script(Wire.SayRequest, Wire.Text("@xp 1"));
                        c.Script(Wire.SayRequest, Wire.Text("@skills"));
                    }
                    Until(() => clients.All(c => Wire.Chats(c.Inbox).Any(t => t.Contains("given 1 experience")) &&
                        Wire.Chats(c.Inbox).Any(t => t.Contains("Your skills"))), "Loss recovery stalled an XP award or following skill request.");
                    for (var i = 0; i < clients.Length; i++) earned[i]++;
                    nextAward += 60;
                    Console.WriteLine($"PROGRESS {DateTimeOffset.UtcNow:O}; elapsed {timer.Elapsed.TotalSeconds:0}/{seconds:0}s; cycle {cycle}; XP {earned[0]}; all {playerCount} responsive.");
                }
                if (timer.Elapsed.TotalSeconds >= nextRelog)
                {
                    var c = clients[(int)(nextRelog / 1800) % clients.Length]; var id = c.CharacterId;
                    c.Drain(); c.LeaveWorld();
                    Until(() => c.Has((uint)AC2RE.Definitions.MessageOpcode.Login__CharacterSet), "Periodic leave-world was not acknowledged.");
                    c.Drain(); if (!c.EnterWorld(id)) throw new IOException("Periodic re-entry failed.");
                    c.SceneRenderingComplete(); nextRelog += 1800;
                    Console.WriteLine($"PASS periodic re-entry at {timer.Elapsed.TotalMinutes:0} minutes; {playerCount - 1} peers remain online.");
                }
                Pump(Math.Min(4, Math.Max(0, seconds - timer.Elapsed.TotalSeconds)));
            }
            foreach (var c in clients) { c.Drain(); c.LeaveWorld(); }
            Until(() => clients.All(c => c.Has((uint)AC2RE.Definitions.MessageOpcode.Login__CharacterSet)), "Final leave-world was not acknowledged.");
            var finalExperience = SavedExperience();
            for (var i = 0; i < clients.Length; i++)
            {
                var expected = (startingExperience[i].Total + earned[i], startingExperience[i].Available + earned[i]);
                if (finalExperience[i] != expected)
                    throw new InvalidDataException($"{names[i]}: expected saved XP {expected}, got {finalExperience[i]}.");
            }
            foreach (var c in clients) c.Logoff();
            Console.WriteLine($"ALL SOAK CHECKS PASSED: {timer.Elapsed.TotalSeconds:0} actual seconds, {cycle} cycles, {playerCount} saved characters, exact-once XP under packet loss.");
            return 0;
        }
        catch (Exception e) { Console.WriteLine($"FAIL SOAK after {timer.Elapsed}: {e}"); return 1; }
        finally { foreach (var c in clients) c.Dispose(); }
    }
}
