using AC2RE.Definitions;

namespace GameplayReplay;

/// <summary>
/// Repeated travel in and out of view with several players (build 201, the 1.0.00 list's "repeated travel and leaving/re-entering
/// visibility ranges with several players; no stale targets, disappearing actors or physics desync"). Three players meet at Harald the
/// Trader; one travels to the Lugian halls and back six times. Each time the two who stay see the traveller taken out of their world and
/// put back, are never told where it stands while it is away (a position for an object the game no longer has), see it again where it
/// really stands, and keep seeing each other throughout; the traveller sees both again on each return.
/// </summary>
internal static class VisibilityScenario
{
    private const int Trips = 6;

    public static int Run(int port)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        var names = new[] { "Roamer", "Staywell", "Watchful" };
        var clients = new List<(ReplayClient C, InstanceId Id)>();
        foreach (var name in names)
        {
            var c = new ReplayClient(port);
            var error = c.Connect();
            var id = error is null ? c.CreateCharacter(name) : default;
            var entered = id.id != 0 && c.EnterWorld(id);
            Check(entered, $"{name} enters the world" + (error is null ? "" : $" ({error})"));
            if (!entered) { c.Dispose(); foreach (var (o, _) in clients) o.Dispose(); return failures; }
            c.SceneRenderingComplete(); c.Collect(1.0);
            clients.Add((c, id));
        }
        void All(double seconds) { var until = DateTime.UtcNow.AddSeconds(seconds); while (DateTime.UtcNow < until) foreach (var (c, _) in clients) c.Collect(0.05); }
        bool Until(Func<bool> done, double seconds)
        {
            var until = DateTime.UtcNow.AddSeconds(seconds);
            while (true) { if (done()) return true; if (DateTime.UtcNow >= until) return false; foreach (var (c, _) in clients) c.Collect(0.05); }
        }
        static bool Created(IEnumerable<byte[]> log, ulong id) => log.Any(p => p.Length >= 12 && BitConverter.ToUInt32(p, 0) == Wire.CreateObject && BitConverter.ToUInt64(p, 4) == id);
        static bool Destroyed(IEnumerable<byte[]> log, ulong id) => Wire.DestroyedIds(log).Contains(id);
        bool Heard(ReplayClient c, string text) => Wire.Chats(c.Inbox).Any(t => t.Contains(text, StringComparison.Ordinal));
        void Say(ReplayClient c, string text) { c.Drain(); c.Script(Wire.SayRequest, Wire.Text(text)); }
        // In the traveller's view: created after it was last taken out (or never taken out since it was created).
        static bool Shown(List<byte[]> log, ulong id) =>
            log.FindLastIndex(p => p.Length >= 12 && BitConverter.ToUInt32(p, 0) == Wire.CreateObject && BitConverter.ToUInt64(p, 4) == id) >
            log.FindLastIndex(p => IsRemoval(p, id));
        static bool IsRemoval(byte[] p, ulong id) => p.Length >= 12 && BitConverter.ToUInt32(p, 0) == Wire.DestroyObject && BitConverter.ToUInt64(p, 4) == id;
        // The traveller's game answers a server-made move with its new place, as the real game does (the server builds its scene then).
        // (The server tells a placement again a few times, so a late word about the place just left is passed over: the new place is in
        // another landblock.)
        var landblocks = new uint[clients.Count];
        (uint Cell, float X, float Y, float Z) Arrive(int who = 0)
        {
            var (moved, identity) = clients[who];
            bool Elsewhere((uint Cell, float X, float Y, float Z) p) => p.Cell >> 16 != landblocks[who];
            moved.WaitFor(() => Wire.PositionsOf(moved.Inbox, identity.id).Any(Elsewhere), 4);
            var at = Wire.PositionsOf(moved.Inbox, identity.id).LastOrDefault(Elsewhere);
            if (at.Cell != 0) { moved.SendPosition(at.Cell, at.X, at.Y, at.Z, exactCell: true); landblocks[who] = at.Cell >> 16; }
            moved.SceneRenderingComplete();
            return at;
        }

        for (var who = 0; who < clients.Count; who++)
        {
            var c = clients[who].C;
            Say(c, "@goto Harald the Trader"); c.WaitFor(() => Heard(c, "You travel to Harald the Trader"), 4);
            Arrive(who);
        }
        All(6.0); // past the 5 s the old scenes at the start are kept
        var (roamer, roamerId) = clients[0];
        var stayers = clients.Skip(1).ToList();
        Check(stayers.All(s => Shown(s.C.Transcript, roamerId.id)) && Shown(stayers[0].C.Transcript, stayers[1].Id.id) && Shown(stayers[1].C.Transcript, stayers[0].Id.id),
            "the three meet at Harald the Trader and each is shown the others");
        var stayersMet = stayers.Select(s => s.C.Transcript.Count).ToArray(); // from here on, the two who stay must never lose each other

        int gone = 0, back = 0, quietAway = 0, placed = 0, seesThem = 0;
        var worst = 0f;
        for (var trip = 1; trip <= Trips; trip++)
        {
            foreach (var (c, _) in clients) c.Drain();
            Say(roamer, "@goto the Lugian halls");
            if (Until(() => stayers.All(s => Destroyed(s.C.Inbox, roamerId.id)), 4)) gone++;
            Arrive();
            // Every other trip stays away past the 5 s the old scene is kept (TravelGameplay.OldSceneSeconds), so the traveller's view is
            // really taken down and built again on its return; the others come straight back, the old objects still in view.
            All(trip % 2 == 0 ? 6.5 : 1.5);
            // Nothing about it after its removal: a position or a creation the game would put on an object it no longer has.
            if (stayers.All(s => s.C.Inbox.SkipWhile(p => !IsRemoval(p, roamerId.id)).Skip(1).ToList() is var after &&
                                 !Wire.PositionsOf(after, roamerId.id).Any() && !Created(after, roamerId.id))) quietAway++;
            foreach (var (c, _) in clients) c.Drain();
            Say(roamer, "@goto Harald the Trader");
            var own = Arrive();
            if (Until(() => stayers.All(s => Created(s.C.Inbox, roamerId.id)), 5)) back++;
            Until(() => stayers.All(s => Shown(roamer.Transcript, s.Id.id)), 5);
            All(1.5); // its game's answer to the move reaches the others as a position
            if (stayers.All(s => Shown(roamer.Transcript, s.Id.id))) seesThem++;
            // Where the stayers see the traveller against where the server put it (its arrival, as its game answered it).
            // (Its place in their world: the newest position told them, else the place its creation carries.)
            (uint Cell, float X, float Y) Seen((ReplayClient C, InstanceId Id) s) =>
                Wire.PositionsOf(s.C.Inbox, roamerId.id).Select(p => (p.Cell, p.X, p.Y)).DefaultIfEmpty(
                    s.C.Inbox.Select(Wire.Description).OfType<Wire.Described>().Where(d => d.Id == roamerId.id).Select(d => (d.Cell, d.X, d.Y)).LastOrDefault()).Last();
            var apart = stayers.Select(s => Seen(s) is var p && p.Cell >> 16 == own.Cell >> 16 && p.Cell != 0
                ? MathF.Sqrt((p.X - own.X) * (p.X - own.X) + (p.Y - own.Y) * (p.Y - own.Y)) : 999f).Max();
            worst = Math.Max(worst, apart);
            if (trip == 1)
                Console.WriteLine($"      trip 1: the server put it at 0x{own.Cell:X8} ({own.X:0.0}, {own.Y:0.0}); the others last saw it at " +
                    string.Join(" / ", stayers.Select(s => Seen(s) is var p && p.Cell != 0 ? $"0x{p.Cell:X8} ({p.X:0.0}, {p.Y:0.0})" : "nowhere")));
            if (own.Cell != 0 && apart < 3f) placed++;
            Thread.Sleep(trip % 2 == 0 ? 500 : 2500); // some returns straight away, some after a pause
        }
        Check(gone == Trips, $"each time it leaves, both who stay see the traveller taken out of their world ({gone} of {Trips})");
        Check(quietAway == Trips, $"while it is away they are never told where it stands, nor shown it ({quietAway} of {Trips})");
        Check(back == Trips, $"each time it returns, both see it put back ({back} of {Trips})");
        Check(placed == Trips, $"and see it where the server put it, within 3 m ({placed} of {Trips}; the farthest {worst:0.0} m)");
        Check(seesThem == Trips, $"on each return both who stayed are in the traveller's view, kept or shown again ({seesThem} of {Trips})");
        Check(!Destroyed(stayers[0].C.Transcript.Skip(stayersMet[0]), stayers[1].Id.id) && !Destroyed(stayers[1].C.Transcript.Skip(stayersMet[1]), stayers[0].Id.id),
            "the two who stayed see each other throughout: neither disappears for the other");

        foreach (var (c, id) in clients)
        {
            c.Drain(); c.LeaveWorld(); c.Collect(0.6); c.Drain();
            c.DeleteCharacter(id); c.Collect(0.4); c.Logoff(); c.Dispose();
        }
        Console.WriteLine(failures == 0 ? "ALL VISIBILITY CHECKS PASSED" : $"{failures} FAILED");
        return failures;
    }
}
