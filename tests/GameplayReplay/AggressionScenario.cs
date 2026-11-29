using System.Globalization;
using System.Text.Json;

namespace GameplayReplay;

/// <summary>
/// Creatures that start a fight by themselves. The distances come from each creature's recovered profile: it notices a player
/// within its perception (never more than 24 m) and gives up the chase once it is further from its spawn point than its homesick
/// distance. Two rules are the server's own: it only starts a fight with a player at most two levels below it, and it only looks
/// for a fight while it is at home, so one that just gave up does not turn round at once. The character is level 1 and never
/// attacks anything here.
/// </summary>
internal static class AggressionScenario
{
    private sealed record Kind(ulong Iid, uint Cell, float X, float Y, float Z, uint Level, float Perception, float Homesick);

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
        float FromHome(Kind k, (uint Cell, float X, float Y, float Z) r) => MathF.Sqrt((r.X - k.X) * (r.X - k.X) + (r.Y - k.Y) * (r.Y - k.Y));
        void Revive()
        {
            if (!Wire.Chats(c.Inbox).Any(t => t.StartsWith("You have died"))) return;
            c.Drain(); c.Script(Wire.ResurrectRequest, []); c.Collect(1.0); c.Drain();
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

        // ---- the leash ---------------------------------------------------------------------------------------------
        // The character keeps 8 m ahead of the creature, so it never gets within reach and is never more than 25 m from it:
        // only the leash can end the chase.
        float farthest = 0; var turned = false; var stop = DateTime.UtcNow.AddSeconds(60);
        (uint Cell, float X, float Y, float Z) last = first.Count > 0 ? first[^1] : (leash.Cell, leash.X, leash.Y, leash.Z);
        while (DateTime.UtcNow < stop && !turned && farthest <= 32f)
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
        Check(farthest >= 20f && farthest <= 27f, $"it follows the character out to about its 25 m leash and no further ({farthest:0.0} m)");
        Check(turned, "then it gives up the chase and turns back");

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

        // ---- the level rule --------------------------------------------------------------------------------------------
        int Fights(Kind? k, double seconds, float away)
        {
            if (k is null) return -1;
            c.SendPosition(k.Cell, k.X + (k.X < 96 ? 1 : -1) * away, k.Y, k.Z);
            c.Collect(seconds);
            var moved = Reports(k).Count;
            Revive();
            return moved;
        }
        // (A level 3 creature attacking a level 1 character is checked above, after the arrival protection.)
        var four = Show(levelFour, 8f);
        Check(four is not null, four is null ? "the server shows a level 4 creature" : $"the server shows a level 4 creature, 0x{four.Iid:X16}");
        var fourMoves = Fights(four, 6, 8f);
        Check(four is not null && fourMoves == 0, $"a level 4 creature, three levels above it, leaves the character alone ({fourMoves} reports)");

        var big = Show(strong, 6f);
        Check(big is not null, big is null ? "the server shows a creature of level 8 or more" : $"the server shows a level {big.Level} creature, 0x{big.Iid:X16}");
        var bigMoves = Fights(big, 6, 6f);
        Check(big is not null && bigMoves == 0, $"a level {big?.Level} creature leaves the character alone even at 6 m ({bigMoves} reports)");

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
