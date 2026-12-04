namespace GameplayReplay;

/// <summary>
/// How a creature behaves around a player. A creature that is shot from a distance closes in on its attacker one report
/// at a time; once the attacker is beyond the pursuit limit it gives up and walks back to its spawn point and stays there; and a
/// creature that is killed leaves a corpse that is removed after about 30 s, when a new one (a new instance, at the spawn
/// point, with full health and no loot) takes its place.
/// </summary>
internal static class CreatureScenario
{
    private const uint CreateObject = 0x10058;

    public static int Run(int port, string worldPath, string gameDirectory)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        void Note(string what) => Console.WriteLine($"      {what}");

        var (_, _, _, chasers) = TravelScenario.LoadWorld(worldPath, gameDirectory);
        var (skills, _) = SkillsScenario.Load(worldPath, gameDirectory);
        var bowRange = skills.TryGetValue(0xCF, out var bow) ? Math.Max(3f, bow.Range) : 3f;
        Check(chasers.Count > 0, $"the game data gives {chasers.Count} candidate creatures to chase with (the starter bow reaches {bowRange:0.#} m)");
        if (chasers.Count == 0) return 1;

        using var c = new ReplayClient(port);
        var error = c.Connect();
        Check(error is null, "login and the character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return 1;
        var id = c.CreateCharacter("Chasa");
        Check(id.id != 0 && c.EnterWorld(id), "a character is created and enters the world");
        if (id.id == 0) return 1;
        c.SceneRenderingComplete(); c.Collect(1.5); c.Drain();

        bool Select(ulong iid, int attempts = 4)
        {
            for (var attempt = 0; attempt < attempts; attempt++)
            {
                c.Collect(0.8);
                c.Script(Wire.SelectRequest, Wire.Identity(iid));
                if (c.WaitFor(() => Wire.Selections(c.Inbox).Any(x => x.Id == iid), 0.7)) return true;
            }
            return false;
        }

        // ---- a chase, a giving-up and a walk home -------------------------------------------------------------
        TravelScenario.Spot? chaser = null;
        foreach (var k in chasers)
        {
            c.Drain();
            c.SendPosition(k.Cell, k.X + 1f, k.Y, k.Z);
            if (Select(k.Iid)) { chaser = k; break; }
        }
        Check(chaser is not null, chaser is null ? "the server shows one of the candidate creatures" : $"the server shows creature 0x{chaser.Iid:X16}");
        var start = Math.Min(bowRange - 0.5f, 9f);
        if (chaser is not null && start > 5f)
        {
            var k = chaser;
            var standX = k.X + start;
            float Distance((uint Cell, float X, float Y, float Z) report, float x)
            {
                var dx = report.X - x + ((int)(report.Cell >> 24) - (int)(k.Cell >> 24)) * 160f;
                var dy = report.Y - k.Y + ((int)((report.Cell >> 16) & 255) - (int)((k.Cell >> 16) & 255)) * 160f;
                return MathF.Sqrt(dx * dx + dy * dy);
            }
            float FromMe((uint Cell, float X, float Y, float Z) report) => Distance(report, standX);
            float FromHome((uint Cell, float X, float Y, float Z) report) => Distance(report, k.X);
            List<(uint Cell, float X, float Y, float Z)> Reports() => Wire.PositionsOf(c.Inbox, k.Iid).ToList();

            c.SendPosition(k.Cell, standX, k.Y, k.Z);
            c.Collect(0.6); c.Drain();
            c.Script(Wire.EnterCombatRequest, Wire.Identity(k.Iid));
            var closing = c.WaitFor(() => Reports().Count >= 2, 10);
            var reports = Reports();
            Check(closing && Wire.Chats(c.Inbox).All(t => !t.StartsWith("Your target is out of range")),
                $"shooting a creature from {start:0.#} m makes it move: it sends position reports");
            Check(reports.Count >= 2 && FromMe(reports[0]) < start - 0.5f &&
                  reports.Zip(reports.Skip(1)).All(p => FromMe(p.Second) < FromMe(p.First)),
                "each report brings it closer to its attacker: " + string.Join(" > ", reports.Select(r => FromMe(r).ToString("0.0") + " m")));
            // The game applies a position only when its stamp is newer than the last one it has: each report takes the next stamp
            // (until 0.4.54 a creature's was always 0, so the game showed creatures standing still while they chased).
            var stamps = Wire.PositionStampsOf(c.Transcript, k.Iid).ToList();
            Check(stamps.Count >= 2 && stamps.All(s => s.Length == 56) && stamps.Zip(stamps.Skip(1)).All(p => p.Second.Stamp == (ushort)(p.First.Stamp + 1)) && stamps[0].Stamp >= 1,
                "each of its position reports carries the next position stamp, so the game moves it: " +
                string.Join(", ", stamps.Take(8).Select(s => s.Stamp)) + $" ({stamps.FirstOrDefault().Length} bytes)");
            if (Wire.Chats(c.Inbox).Any(t => t.Contains(" hits you for "))) Note("the creature landed a blow before the character moved away");

            c.Script(Wire.LeaveCombatRequest, []);
            // The old 25 m cutoff would retreat here; the wider pursuit continues until the native leash applies.
            var beforeWiderChase = Reports().Count;
            var initialDistance = reports.Count > 0 ? FromHome(reports[^1]) : 0;
            c.SendPosition(k.Cell, standX + 35f, k.Y, k.Z);
            Check(c.WaitFor(() => Reports() is { Count: > 0 } r && r.Count >= beforeWiderChase + 2 && FromHome(r[^1]) > initialDistance + 1, 5),
                "the creature continues pursuing an attacker beyond the former 25 m cutoff");
            var beforeRetreat = Reports().Count;
            // Out of its sight: since 0.4.53 a creature stalks whoever it can see within 80 m, so the attacker goes 130 m out. The
            // creature goes where it last saw it and gives up about 10 s later.
            c.SendPosition(k.Cell, standX + 130f, k.Y, k.Z);
            var home = c.WaitFor(() => Reports() is { Count: > 0 } r && FromHome(r[^1]) <= 0.6f && r.Count > beforeRetreat, 45);
            // The server uses a 3D 0.5 m arrival radius; allow its final sub-metre step
            // after this horizontal 0.6 m observation before checking that it stays idle.
            if (home) c.Collect(1);
            var all = Reports();
            Check(home, $"with its attacker {start + 130f:0} m away, out of its sight, the creature gives up and walks back to its spawn point (last report {(all.Count > 0 ? FromHome(all[^1]) : float.NaN):0.0} m from it)");
            var farthest = all.Count == 0 ? 0 : all.Select((r, i) => (Distance: FromHome(r), Index: i)).MaxBy(x => x.Distance).Index;
            var walk = all.Skip(farthest).Select(FromHome).ToList();
            Check(walk.Zip(walk.Skip(1)).All(p => p.Second <= p.First + 0.01f),
                "from its farthest point it walks straight back: " + string.Join(" > ", walk.Select(d => d.ToString("0.0"))));
            var reportCount = all.Count;
            c.Collect(2.0);
            Check(Reports().Count == reportCount, "once home it stays there");
        }
        else Note(chaser is null ? "no chase was possible" : $"the starter bow reaches only {bowRange:0.#} m, too short to start a chase from beyond melee range");

        // ---- a kill and the respawn ---------------------------------------------------------------------------
        Candidate? victim = null; var killedAt = DateTime.MinValue;
        var started = DateTime.UtcNow;
        foreach (var v in Candidate.Load(worldPath))
        {
            if ((DateTime.UtcNow - started).TotalSeconds > 150) break;
            c.Drain();
            c.SendPosition(v.Cell, v.X + 1f, v.Y, v.Z);
            if (!Select(v.Iid, 5)) continue;
            // Shoot from 8 m, so the creature has to leave its spawn point to reach the character.
            c.SendPosition(v.Cell, v.X + 8f, v.Y, v.Z);
            c.Collect(0.4);
            c.Drain();
            c.Script(Wire.EnterCombatRequest, Wire.Identity(v.Iid));
            var outcome = ""; var deadline = DateTime.UtcNow.AddSeconds(60); var nextReport = DateTime.UtcNow.AddSeconds(2);
            var holding = false;
            while (DateTime.UtcNow < deadline && outcome == "")
            {
                c.Collect(0.4);
                // Low on health a creature flees (0.4.53), straight away from the shooter: back along the way it came, over its spawn
                // point (one run shot it there: 4.5 m in, two 2.25 m flight steps back). Its death place must not be its spawn point,
                // or the respawn check below proves nothing. So the character holds its fire and keeps after it, 6 m behind: at the end
                // of its flight it turns at bay, away from home, and the fight is finished there.
                var said = Wire.Chats(c.Inbox).ToList();
                var fled = said.Any(t => t.EndsWith(" turns and flees!"));
                var atBay = said.Any(t => t.EndsWith(" turns at bay!"));
                if (fled && !atBay)
                {
                    if (!holding) { c.Script(Wire.LeaveCombatRequest, []); holding = true; }
                    if (Wire.PositionsOf(c.Inbox, v.Iid).LastOrDefault() is { Cell: not 0 } running)
                        c.SendPosition(running.Cell, running.X < 150 ? running.X + 6f : running.X - 6f, running.Y, running.Z);
                }
                else if (holding && atBay) { c.Script(Wire.EnterCombatRequest, Wire.Identity(v.Iid)); holding = false; }
                else if (!fled && DateTime.UtcNow >= nextReport) { c.SendPosition(v.Cell, v.X + 8f, v.Y, v.Z); nextReport = DateTime.UtcNow.AddSeconds(2); }
                var chats = Wire.Chats(c.Inbox).ToList();
                if (chats.Any(t => t.StartsWith("You defeated "))) outcome = "defeated";
                else if (chats.Any(t => t.StartsWith("You have died"))) outcome = "died";
            }
            if (outcome == "defeated") { victim = v; killedAt = DateTime.UtcNow; break; }
            if (outcome == "died") { c.Drain(); c.Script(Wire.ResurrectRequest, []); c.Collect(1.0); }
            else { c.Script(Wire.LeaveCombatRequest, []); c.Collect(0.5); }
        }
        Check(victim is not null, victim is null ? "the character defeats a creature" : $"the character defeats entity 0x{victim.Entity:X8} (level {victim.Level})");
        if (victim is not null)
        {
            ushort? InstanceOf(IEnumerable<byte[]> messages) => messages
                .Where(p => p.Length >= 48 && BitConverter.ToUInt32(p, 0) == CreateObject && BitConverter.ToUInt64(p, 4) == victim.Iid)
                .Select(p => Wire.Description(p)?.Instance).LastOrDefault();
            var before = InstanceOf(c.Transcript);
            // The control for the spawn-point check below: it really was drawn away from where it was placed.
            var lastSeen = Wire.PositionsOf(c.Inbox, victim.Iid).LastOrDefault();
            var drawnAway = MathF.Sqrt((lastSeen.X - victim.X) * (lastSeen.X - victim.X) + (lastSeen.Y - victim.Y) * (lastSeen.Y - victim.Y));
            var path = Wire.PositionsOf(c.Inbox, victim.Iid).Select(p => MathF.Sqrt((p.X - victim.X) * (p.X - victim.X) + (p.Y - victim.Y) * (p.Y - victim.Y)).ToString("0.0"));
            var fightWords = Wire.Chats(c.Inbox).Where(t => !t.StartsWith("You hit") && !t.Contains(" hits you")).Take(12);
            Check(drawnAway >= 1f, $"the creature died {drawnAway:0.0} m from its spawn point, having come towards the shooter" +
                (drawnAway >= 1f ? "" : $" (its reports from the spawn point: {string.Join(" ", path)}; said: {string.Join(" | ", fightWords)})"));
            var foundLoot = Wire.Chats(c.Inbox).Any(t => t.Contains("found loot on its corpse"));
            c.Drain();
            // With loot on the corpse, the killer opens it; the window and the corpse's items must be cleaned up at the respawn.
            var corpseItems = new List<ulong>();
            if (foundLoot)
            {
                c.SendPosition(victim.Cell, lastSeen.X + 1f, lastSeen.Y, lastSeen.Z);
                c.Collect(0.4);
                c.Script(Wire.UseRequest, Wire.UseObject(victim.Iid, id.id));
                Check(c.WaitFor(() => Wire.Calls(c.Inbox).Any(x => x.Function == Wire.OpenedLootCall), 4), "the killer opens the corpse's loot window");
                corpseItems = Wire.CreatedIds(c.Inbox, 0x8191).ToList();
                var windowArgs = Wire.Calls(c.Inbox).Where(x => x.Function == Wire.OpenedLootCall).Select(x => x.Args).FirstOrDefault() ?? [];
                var window = Wire.TryReadOpenedLoot(windowArgs, out var windowProblem);
                Check(window is { } corpseWindow && corpseWindow.Container == victim.Iid && corpseWindow.Items.Order().SequenceEqual(corpseItems.Order()),
                    "the window call is in the 2002 layout and lists the corpse's items" + (window is null ? $" ({windowProblem})" : ""));
                using (var icons = new ItemIcons(gameDirectory))
                {
                    var (shown, wrong) = icons.Verify(c.Inbox, 0x8191);
                    Check(shown > 0 && wrong == 0, $"the corpse's {shown} item(s) in the loot window carry the icon their installed definition names" +
                        (wrong == 0 ? "" : $" ({string.Join("; ", icons.Problems)})"));
                }
                c.Drain();
            }
            else Note("the creature left no loot, so the clean-up of an open loot window is not checked");
            var nextReport = DateTime.UtcNow.AddSeconds(2);
            var gone = false;
            while (!gone && DateTime.UtcNow < killedAt.AddSeconds(45))
            {
                c.Collect(0.4);
                if (DateTime.UtcNow >= nextReport) { c.SendPosition(victim.Cell, victim.X + 8f, victim.Y, victim.Z); nextReport = DateTime.UtcNow.AddSeconds(2); }
                gone =Wire.DestroyedIds(c.Inbox).Contains(victim.Iid);
            }
            var after = (DateTime.UtcNow - killedAt).TotalSeconds;
            Check(gone && after is >= 28 and <= 40, $"the corpse is removed {after:0.#} s after the kill (the server waits 30 s)");
            Check(c.WaitFor(() => InstanceOf(c.Inbox) is not null, 3), "a new creature of the same kind is created in its place");
            var created = c.Inbox.LastOrDefault(p => p.Length >= 48 && BitConverter.ToUInt32(p, 0) == CreateObject && BitConverter.ToUInt64(p, 4) == victim.Iid);
            if (created is not null)
            {
                Check(InstanceOf(c.Inbox) == (ushort)(before + 1), $"it is a new instance ({before} then {InstanceOf(c.Inbox)}), so the game does not confuse it with the corpse");
                // Where it stands is the recorded spawn point; the server stands it on the installed ground there (SurfacePlacement),
                // so the height may differ a little from the capture.
                var place = Wire.Description(created);
                Check(place is { } d && Math.Abs(d.X - victim.X) < 0.01f && Math.Abs(d.Y - victim.Y) < 0.01f && Math.Abs(d.Z - victim.Z) < 3f && d.Cell == victim.Cell,
                    $"it appears at the spawn point, on the ground there (height {place?.Z:0.00}, recorded {victim.Z:0.00})");
            }
            c.Collect(0.5);
            if (corpseItems.Count > 0)
            {
                var destroyed = Wire.DestroyedIds(c.Inbox).ToHashSet();
                Check(corpseItems.All(destroyed.Contains), $"the corpse's {corpseItems.Count} item(s) are removed from the killer's view with the corpse");
                // The window goes before its corpse (0.4.53: a window left open on a destroyed corpse crashed the 2002 game).
                var inbox = c.Inbox.ToList();
                var closedAt = inbox.FindIndex(p => p.Length >= 20 && BitConverter.ToUInt32(p, 0) == 0x10066 && BitConverter.ToUInt32(p, 4) == Wire.ClosedLootCall &&
                                                    BitConverter.ToUInt64(p, p.Length - 8) == victim.Iid);
                var removedAt = inbox.FindIndex(p => p.Length >= 12 && BitConverter.ToUInt32(p, 0) == 0x100C2 && BitConverter.ToUInt64(p, 4) == victim.Iid);
                Check(closedAt >= 0 && removedAt > closedAt, $"the killer's open loot window is closed before the corpse is removed (messages {closedAt}, {removedAt})");
            }
            // Its profile's health on Kingsland's curve at its level (0.4.59).
            var full = MODAC2.Server.KingslandScale.Health(victim.Health, victim.Level);
            Check(Wire.ObjectStatValues(c.Inbox, victim.Iid, 0x102).Contains(full), $"it has its full {full} health");
            c.Drain();
            Check(Select(victim.Iid) && Wire.Selections(c.Inbox).Any(s => s.Id == victim.Iid && s.Health == full && s.Maximum == full),
                "selecting it shows it alive and unhurt");
            c.Drain();
            c.Script(Wire.OpenLootRequest, Wire.Identity(victim.Iid));
            Check(c.WaitFor(() => Wire.Chats(c.Inbox).Any(t => t.StartsWith("This loot request is no longer valid")), 3), "a loot request for the respawned creature is refused");
        }

        c.Drain();
        c.LeaveWorld();
        Check(c.WaitFor(() => c.Has(0x10027), 3), "leaving the world is confirmed");
        c.Collect(0.5); c.Drain();
        c.DeleteCharacter(id);
        Check(c.WaitFor(() => c.Has((uint)AC2RE.Definitions.MessageOpcode.Login__CharacterSet), 3), "the character is deleted");
        c.Logoff();
        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        return failures;
    }
}
