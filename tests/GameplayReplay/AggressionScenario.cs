using System.Globalization;
using System.Text.Json;

namespace GameplayReplay;

/// <summary>
/// Creatures that start a fight by themselves, and how they hunt (Kingsland's rules since 0.4.53, CreatureAggression). A
/// creature notices a player within its recovered perception, whatever their levels, and turns on them in its fighting stance;
/// it stalks them past its native leash while it can see them, and gives up about 10 s after it has lost sight of them; it only
/// looks for a fight while it is at home, so one that just gave up does not turn round at once; and at 15% of its health it
/// flees for 6 s, then fights on against a player who kept after it and retreats home from one who did not. The character is
/// level 1 and never attacks anything here (@weaken, a development aid, brings a creature low).
/// </summary>
internal static class AggressionScenario
{
    private sealed record Kind(ulong Iid, uint Cell, float X, float Y, float Z, uint Level, float Perception, float Homesick);
    /// <summary>A creature's fighting stance, and the 2002 data's taunt (Melee_Taunt1).</summary>
    private const uint MonsterMode = 0x41000012, TauntBehavior = 0x41000102;

    private static string? S(JsonElement row, string key) => row.TryGetProperty(key, out var v) && v.ValueKind != JsonValueKind.Null ? v.ToString() : null;
    private static uint Hex(string? v) => Convert.ToUInt32((v ?? "0").Replace("0x", ""), 16);
    private static float Num(JsonElement row, string key) =>
        float.TryParse(S(row, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : float.NaN;

    /// <summary>Outdoor creature placements whose profile gives a perception.</summary>
    private static List<Kind> Load(string worldPath)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(worldPath));
        var profiles = doc.RootElement.GetProperty("creatures").EnumerateArray()
            .Where(r => S(r, "entity") is { Length: > 0 })
            .GroupBy(r => Hex(S(r, "entity"))).ToDictionary(g => g.Key, g => g.Last());
        var list = new List<Kind>();
        var seen = new HashSet<ulong>();
        foreach (var row in doc.RootElement.GetProperty("objects").EnumerateArray())
        {
            if (!profiles.TryGetValue(Hex(S(row, "entity")), out var profile)) continue;
            var x = Num(row, "x"); var y = Num(row, "y"); var z = Num(row, "z");
            var cell = Hex(S(row, "cell"));
            if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z) || (cell & 0xFFFF) is 0 or > 64) continue;
            var iid = Convert.ToUInt64(S(row, "iid")!.Replace("0x", ""), 16);
            if (!seen.Add(iid)) continue; // the server keeps the first row for an id
            var perception = Num(profile, "perception");
            if (!(perception > 0)) continue;
            list.Add(new Kind(iid, cell, x, y, z, uint.TryParse(S(profile, "level"), out var level) ? level : 0, perception,
                float.IsFinite(Num(profile, "homesick")) ? Num(profile, "homesick") : 0));
        }
        return list;
    }

    public static int Run(int port, string worldPath)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        void Note(string what) => Console.WriteLine($"      {what}");

        var all = Load(worldPath);
        // The leash walk goes up to 35 m along the x axis, so the spawn point needs room on that side inside its landblock.
        var leashers = all.Where(k => k.Level == 2 && k.Perception == 15 && k.Homesick == 25 && k.X is > 45 and < 147).Take(25).ToList();
        var levelThree = all.Where(k => k.Level == 3 && k.Perception >= 20).Take(25).ToList();
        var levelFour = all.Where(k => k.Level == 4 && k.Perception >= 15).Take(25).ToList();
        var strong = all.Where(k => k.Level >= 8 && k.Perception >= 20).Take(25).ToList();
        Note($"candidates: {leashers.Count} with a 15 m perception and a 25 m leash, {levelThree.Count} of level 3, {levelFour.Count} of level 4, {strong.Count} of level 8 or more");
        if (leashers.Count == 0 || levelThree.Count == 0 || levelFour.Count == 0 || strong.Count == 0) { Check(false, "the game data gives candidates of each kind"); return 1; }

        using var c = new ReplayClient(port);
        var error = c.Connect();
        Check(error is null, "login and the character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return 1;
        var id = c.CreateCharacter("Wander");
        Check(id.id != 0 && c.EnterWorld(id), "a level 1 character is created and enters the world");
        if (id.id == 0) return 1;
        var arrived = DateTime.UtcNow;
        c.SceneRenderingComplete(); c.Collect(0.5); c.Drain();

        bool Select(ulong iid, int attempts = 3)
        {
            for (var attempt = 0; attempt < attempts; attempt++)
            {
                c.Collect(0.6);
                c.Script(Wire.SelectRequest, Wire.Identity(iid));
                if (c.WaitFor(() => Wire.Selections(c.Inbox).Any(x => x.Id == iid), 0.6)) return true;
            }
            return false;
        }

        // The first candidate the server really shows, found from the given distance along the axis.
        Kind? Show(List<Kind> candidates, float away)
        {
            foreach (var k in candidates)
            {
                var dir = k.X < 96 ? 1 : -1;
                c.Drain();
                c.SendPosition(k.Cell, k.X + dir * away, k.Y, k.Z);
                if (Select(k.Iid)) return k;
            }
            return null;
        }
        List<(uint Cell, float X, float Y, float Z)> Reports(Kind k) => Wire.PositionsOf(c.Inbox, k.Iid).ToList();
        // Positions across landblocks: x and y in the frame of the creature's own landblock (a flight or a chase may cross an edge).
        (float X, float Y) Frame(Kind k, (uint Cell, float X, float Y, float Z) r) =>
            (r.X + ((int)(r.Cell >> 24) - (int)(k.Cell >> 24)) * 160f, r.Y + ((int)((r.Cell >> 16) & 255) - (int)((k.Cell >> 16) & 255)) * 160f);
        float FromHome(Kind k, (uint Cell, float X, float Y, float Z) r) =>
            Frame(k, r) is var (x, y) ? MathF.Sqrt((x - k.X) * (x - k.X) + (y - k.Y) * (y - k.Y)) : 0;
        void Revive()
        {
            if (!Wire.Chats(c.Inbox).Any(t => t.StartsWith("You have died"))) return;
            // Since 0.4.53 creatures of any level attack the level 1 character, so it dies more often here: wait for the
            // resurrection's move to the starting place before going on.
            c.Drain(); c.Script(Wire.ResurrectRequest, []);
            c.WaitFor(() => Wire.PositionsOf(c.Inbox, id.id).Any(), 8);
            c.Collect(0.5); c.Drain();
        }

        // ---- protection on arrival --------------------------------------------------------------------------------
        // For 10 s after the game has drawn the scene, no creature starts a fight (a character that logged out mid-fight was
        // killed before it could act). A level 3 creature, which would otherwise attack a level 1 character, is the test.
        var guard = Show(levelThree, 8f);
        Check(guard is not null, guard is null ? "the server shows a level 3 creature" : $"the server shows a level 3 creature, 0x{guard.Iid:X16}");
        if (guard is null) return 1;
        var foundAfter = (DateTime.UtcNow - arrived).TotalSeconds;
        while (DateTime.UtcNow < arrived.AddSeconds(8.5) && Reports(guard).Count == 0) c.Collect(0.3);
        var watched = (DateTime.UtcNow - arrived).TotalSeconds - foundAfter;
        Check(foundAfter < 6 && Reports(guard).Count == 0,
            $"right after entering the world, a level 3 creature 8 m away leaves the character alone ({watched:0.0} s watched, until {(DateTime.UtcNow - arrived).TotalSeconds:0.0} s after arrival)");
        Check(c.WaitFor(() => Reports(guard).Count >= 2, 8) && (DateTime.UtcNow - arrived).TotalSeconds >= 9.5,
            $"once the protection ends ({(DateTime.UtcNow - arrived).TotalSeconds:0.0} s after arrival) the same creature, two levels above the character, attacks it unprovoked");
        Revive();

        // ---- the notice radius -----------------------------------------------------------------------------------
        var leash = Show(leashers, 19f);
        Check(leash is not null, leash is null ? "the server shows one of the candidates with a 15 m perception" : $"the server shows creature 0x{leash.Iid:X16} (level 2, perceives 15 m, leash 25 m)");
        if (leash is null) return 1;
        var dir0 = leash.X < 96 ? 1 : -1;
        c.Collect(4.0);
        Check(Reports(leash).Count == 0, $"a level 2 creature does not stir while the level 1 character stands 19 m away ({Reports(leash).Count} reports)");
        c.Drain();
        c.SendPosition(leash.Cell, leash.X + dir0 * 10f, leash.Y, leash.Z);
        Check(c.WaitFor(() => Reports(leash).Count >= 2, 8), "...but at 10 m it notices the character and comes at it without being attacked");
        var first = Reports(leash);
        Check(first.Count >= 2 && first.All(r => r.Cell == leash.Cell) && first.Zip(first.Skip(1)).All(p => Math.Abs(p.Second.X - leash.X - dir0 * 10f) <= Math.Abs(p.First.X - leash.X - dir0 * 10f) + 0.01f),
            "each report brings it closer to the character: " + string.Join(" > ", first.Select(r => Math.Abs(r.X - leash.X - dir0 * 10f).ToString("0.0") + " m")));
        // Hostile, it is angry: its fighting stance at once (and the 2002 taunt where its model has one), before any blow.
        Check(Wire.ModesOf(c.Inbox, leash.Iid).Contains(MonsterMode), "noticing the character, it takes its fighting stance (mode 0x41000012)");
        Note(Wire.BehaviorsOf(c.Inbox, leash.Iid).Contains(TauntBehavior) ? "it taunts the character (Melee_Taunt1)" : "its model has no taunt");

        // ---- stalking ---------------------------------------------------------------------------------------------------
        // The character keeps 8 m ahead of the creature, so it never gets within reach: the creature follows it past its native
        // 25 m leash (0.4.52 gave up there), out to 40 m.
        float farthest = 0; var turned = false; var stop = DateTime.UtcNow.AddSeconds(60);
        (uint Cell, float X, float Y, float Z) last = first.Count > 0 ? first[^1] : (leash.Cell, leash.X, leash.Y, leash.Z);
        while (DateTime.UtcNow < stop && !turned && farthest <= 40f)
        {
            c.Collect(0.4);
            var r = Reports(leash);
            if (r.Count > 0) last = r[^1];
            var d = FromHome(leash, last);
            farthest = Math.Max(farthest, d);
            if (farthest > 12f && d < farthest - 3f) { turned = true; break; }
            c.SendPosition(leash.Cell, last.X + dir0 * 8f, last.Y, last.Z);
        }
        Note($"the creature came out {farthest:0.0} m from its spawn point");
        var cellsCrossed = Reports(leash).Select(r => r.Cell).Distinct().ToList();
        Check(cellsCrossed.Count > 1, "the chase crossed a 20 m cell line, as chases in the real game do (cells " +
            string.Join(", ", cellsCrossed.Select(c => $"0x{c:X8}")) + ")");
        Check(!turned && farthest > 32f, $"it stalks the character past its native 25 m leash ({farthest:0.0} m from home, still coming)");

        // ---- losing its prey ----------------------------------------------------------------------------------------------
        // The character goes out of its sight, 60 m on the far side of its spawn point (more than 80 m from it). It goes where it
        // last saw the character, gives up about 10 s after losing it, and turns back.
        var lostAt = DateTime.UtcNow;
        c.SendPosition(leash.Cell, leash.X - dir0 * 60f, leash.Y, leash.Z);
        stop = DateTime.UtcNow.AddSeconds(25);
        while (DateTime.UtcNow < stop && !turned)
        {
            c.Collect(0.4);
            var r = Reports(leash);
            if (r.Count > 0) last = r[^1];
            var d = FromHome(leash, last);
            farthest = Math.Max(farthest, d);
            if (d < farthest - 3f) turned = true;
        }
        var gaveUp = (DateTime.UtcNow - lostAt).TotalSeconds;
        Check(turned && gaveUp is >= 9 and <= 20, $"out of its sight, it gives up the hunt after about 10 s and turns back ({gaveUp:0.0} s)");

        // ---- it only looks for a fight at home ------------------------------------------------------------------------
        // The character now stands 6 m from it, well inside its 15 m perception. It must keep walking home all the same.
        c.SendPosition(leash.Cell, last.X + dir0 * 6f, last.Y, last.Z);
        var homeBy = DateTime.UtcNow.AddSeconds(45); var steps = new List<float>();
        while (DateTime.UtcNow < homeBy)
        {
            c.Collect(0.5);
            var r = Reports(leash);
            steps = r.Select(x => FromHome(leash, x)).ToList();
            if (steps.Count > 0 && steps[^1] <= 0.6f) break;
        }
        var walk = steps.Count == 0 ? steps : steps.Skip(steps.IndexOf(steps.Max())).ToList();
        Check(walk.Count > 2 && walk[^1] <= 0.6f && walk.Zip(walk.Skip(1)).All(p => p.Second <= p.First + 0.01f),
            "with the character 6 m away it still walks straight back to its spawn point: " + string.Join(" > ", walk.Select(d => d.ToString("0"))));
        Revive();

        // ---- flight -----------------------------------------------------------------------------------------------------
        // Brought to 10% of its health (@weaken) while it comes at the character, the creature turns and flees. The character
        // keeps after it, so when the flight is over it turns at bay and fights on.
        FleeCheck(leash, follow: true);
        Revive();
        // Another one: this time the character lets it go, so it retreats home, and recovers only once left alone there.
        var second = Show(leashers.Where(k => k.Iid != leash.Iid).ToList(), 19f);
        if (second is not null) { FleeCheck(second, follow: false); Revive(); }
        else Note("no second creature with a 15 m perception was shown, so the retreat is not checked");

        // ---- any level ---------------------------------------------------------------------------------------------------
        // Since 0.4.53 a creature turns hostile on sight whatever the levels (until 0.4.52 it left alone a player more than two
        // levels below it). A level 3 creature attacking the level 1 character is checked above, after the arrival protection.
        int Fights(Kind? k, double seconds, float away)
        {
            if (k is null) return -1;
            c.SendPosition(k.Cell, k.X + (k.X < 96 ? 1 : -1) * away, k.Y, k.Z);
            c.Collect(seconds);
            var moved = Reports(k).Count;
            Revive();
            return moved;
        }
        var four = Show(levelFour, 8f);
        Check(four is not null, four is null ? "the server shows a level 4 creature" : $"the server shows a level 4 creature, 0x{four.Iid:X16}");
        var fourMoves = Fights(four, 6, 8f);
        Check(four is not null && fourMoves >= 2, $"a level 4 creature, three levels above it, comes at the level 1 character on sight ({fourMoves} reports)");

        var big = Show(strong, 6f);
        Check(big is not null, big is null ? "the server shows a creature of level 8 or more" : $"the server shows a level {big.Level} creature, 0x{big.Iid:X16}");
        var bigMoves = Fights(big, 6, 6f);
        Check(big is not null && bigMoves >= 2, $"a level {big?.Level} creature comes at it too ({bigMoves} reports)");

        // One flight: the creature notices the character 10 m away and comes; @weaken brings it to 10% of its health; it says it
        // flees and runs away (each report further from where it turned); then, with the character close behind it, it turns at
        // bay and strikes again, or, with the character left behind, it retreats home, where it stays wounded until it has been
        // left alone for 30 s (the character goes out of its sight), and is whole again after that.
        void FleeCheck(Kind k, bool follow)
        {
            var dir = k.X < 96 ? 1 : -1;
            c.Drain();
            var standX = k.X + dir * 10f;
            c.SendPosition(k.Cell, standX, k.Y, k.Z);
            var coming = c.WaitFor(() => Reports(k).Count >= 2, 8);
            var whole = Select(k.Iid) ? Wire.Selections(c.Inbox).Where(s => s.Id == k.Iid).Select(s => s.Maximum).LastOrDefault() : 0u;
            Check(coming && whole > 0, $"{(follow ? "again, " : "")}the creature notices the character and comes (its full health {whole})");
            if (!coming || whole == 0) return;
            c.Script(Wire.SayRequest, Wire.Text("@weaken 10"));
            var fled = c.WaitFor(() => Wire.Chats(c.Inbox).Any(t => t.EndsWith(" turns and flees!")), 3);
            Check(fled, "at 10% of its health it turns and flees");
            if (!fled) return;
            var from = Reports(k).Count;
            // The character's place in the frame of the creature's landblock (SendPosition names the cell it falls in).
            var me = (X: standX, Y: k.Y, Z: k.Z);
            var ended = DateTime.UtcNow.AddSeconds(9);
            string? outcome = null;
            while (DateTime.UtcNow < ended && outcome is null)
            {
                c.Collect(0.5);
                outcome = Wire.Chats(c.Inbox).FirstOrDefault(t => t.EndsWith(" retreats.") || t.EndsWith(" turns at bay!"));
                if (follow && Reports(k) is { Count: > 0 } now)
                {
                    // Keep 6 m behind it, on the line from the character to it.
                    var (ax, ay) = Frame(k, now[^1]);
                    float dx = ax - me.X, dy = ay - me.Y, length = MathF.Max(0.01f, MathF.Sqrt(dx * dx + dy * dy));
                    me = (ax - dx / length * 6f, ay - dy / length * 6f, now[^1].Z);
                    c.SendPosition(k.Cell, me.X, me.Y, me.Z);
                }
            }
            var flight = Reports(k).Skip(Math.Max(0, from - 1)).ToList();
            float Gap((uint Cell, float X, float Y, float Z) r) => Frame(k, r) is var (x, y) ? MathF.Sqrt((x - standX) * (x - standX) + (y - k.Y) * (y - k.Y)) : 0;
            Check(flight.Count >= 3 && Gap(flight[^1]) > Gap(flight[0]) + 3f,
                "it runs away from where the character stood: " + string.Join(" > ", flight.Take(14).Select(r => Gap(r).ToString("0.0") + " m")));
            if (!follow)
            {
                Check(outcome?.EndsWith(" retreats.") == true, $"left alone when its flight is over, it retreats ({outcome ?? "no word"})");
                // The character goes 45 m the other way, out of its 15 m perception, and watches.
                c.SendPosition(k.Cell, k.X + dir * 45f, k.Y, k.Z);
                var home = c.WaitFor(() => Reports(k) is { Count: > 0 } r && FromHome(k, r[^1]) <= 0.6f, 30);
                var arrived = DateTime.UtcNow;
                c.Collect(5);
                Check(home && Wire.ObjectStatValues(c.Inbox, k.Iid, 0x102).LastOrDefault() < whole,
                    $"it walks back home and is still wounded there 5 s later ({Wire.ObjectStatValues(c.Inbox, k.Iid, 0x102).LastOrDefault()} of {whole})");
                var healed = c.WaitFor(() => Wire.ObjectStatValues(c.Inbox, k.Iid, 0x102).LastOrDefault() == whole, 40);
                Check(healed, $"left alone, it is whole again about 30 s after its retreat ({(DateTime.UtcNow - arrived).TotalSeconds:0} s after it got home)");
            }
            else
            {
                Check(outcome?.EndsWith(" turns at bay!") == true, $"kept after, it turns at bay when its flight is over ({outcome ?? "no word"})");
                var strikes = c.WaitFor(() => Wire.Chats(c.Inbox).Any(t => t.Contains(" misses you") || t.Contains(" hits you") ||
                    t.Contains(" critically hits you") || t.StartsWith("You block") || t.StartsWith("You parry") || t.StartsWith("You have died")), 8);
                Check(strikes, "and it fights on: it strikes at the character again");
            }
        }

        c.Drain();
        c.LeaveWorld();
        Check(c.WaitFor(() => c.Has(0x10027), 8), "leaving the world is confirmed");
        c.Collect(0.5); c.Drain();
        c.DeleteCharacter(id);
        Check(c.WaitFor(() => c.Has((uint)AC2RE.Definitions.MessageOpcode.Login__CharacterSet), 3), "the character is deleted");
        c.Logoff();
        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        return failures;
    }
}
