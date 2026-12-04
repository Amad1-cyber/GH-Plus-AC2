using AC2RE.Definitions;

namespace GameplayReplay;

/// <summary>
/// World events at once, a late arrival, and a restart (build 201, the 1.0.00 list's "events when timers overlap, a late player
/// arrives, the server restarts, or the boss/quest giver despawns"; the boss's despawn is the 'events' phase's). 'events-overlap': a
/// raid, a roaming boss and an incursion run together; a second of each is refused while the first runs; a player who enters
/// afterwards is told of all three; the server then stops with all three under way. 'events-resume', after the restart: nothing is
/// under way, the next raid and boss are on fresh timers, and no event creature is left in the world for anyone to meet.
/// </summary>
internal static class EventsOverlapScenario
{
    private const string First = "Eventkeeper", Late = "Eventlate";
    private static bool IsEventCreature(ulong id) => id >> 40 == 0x8140EE;

    private static (ReplayClient Client, InstanceId Id)? Enter(int port, string name, bool create, Action<bool, string> check)
    {
        var c = new ReplayClient(port);
        var error = c.Connect();
        check(error is null, $"{name} logs in" + (error is null ? "" : $" ({error})"));
        if (error is not null) { c.Dispose(); return null; }
        var id = create ? c.CreateCharacter(name) : c.Characters.FirstOrDefault(x => x.name == name)?.id ?? default;
        var entered = id.id != 0 && c.EnterWorld(id);
        check(entered, $"{name} enters the world at Arwic");
        if (!entered) { c.Dispose(); return null; }
        c.SceneRenderingComplete(); c.Collect(2.0);
        return (c, id);
    }

    private static bool Heard(ReplayClient c, string text) => Wire.Chats(c.Inbox).Any(t => t.Contains(text, StringComparison.Ordinal));
    private static string Line(ReplayClient c, string text) => Wire.Chats(c.Inbox).FirstOrDefault(t => t.Contains(text, StringComparison.Ordinal)) ?? "(nothing)";
    private static void Say(ReplayClient c, string text) { c.Drain(); c.Script(Wire.SayRequest, Wire.Text(text)); }

    public static int Run(int port)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        if (Enter(port, First, true, Check) is not { } first) return failures + 1;
        var (a, _) = first;

        // ---- three events at once -----------------------------------------------------------------------------------------------
        Say(a, "@raid 2");
        Check(a.WaitFor(() => Heard(a, " are raiding ") && Heard(a, "Defend the town."), 5), $"a raid starts ({Line(a, "[Kingsland]")})");
        Say(a, "@boss");
        Check(a.WaitFor(() => Heard(a, " roams ") && Heard(a, "Whoever defeats it earns a great reward."), 5), $"a roaming boss appears while the raid runs ({Line(a, " roams ")})");
        Say(a, "@incursion");
        Check(a.WaitFor(() => Heard(a, " begins at ") && Heard(a, "Use @incursions for progress."), 5), $"and an incursion begins as well ({Line(a, " begins at ")})");
        Say(a, "@raid 1");
        Check(a.WaitFor(() => Heard(a, "is already under way."), 3) && !Heard(a, " are raiding "), "a second raid is refused while the first runs");
        Say(a, "@boss");
        Check(a.WaitFor(() => Heard(a, "is already roaming"), 3) && !Heard(a, "Whoever defeats it"), "a second boss is refused while the first roams");
        Say(a, "@incursion");
        Check(a.WaitFor(() => Heard(a, "An incursion is already under way."), 3), "a second incursion is refused while the first runs");
        Say(a, "@news");
        Check(a.WaitFor(() => Heard(a, "[Kingsland] Right now ") && Heard(a, " are raiding ") && Heard(a, " roams ") && Heard(a, " is under way at "), 3),
            "@news names all three under way");

        // ---- a late arrival is told of all of them ---------------------------------------------------------------------------------
        if (Enter(port, Late, true, Check) is { } late)
        {
            var (b, _) = late;
            Check(b.WaitFor(() => Heard(b, "[Kingsland] Right now ") && Heard(b, " are raiding ") && Heard(b, " roams ") && Heard(b, " is under way at "), 4),
                $"a player entering afterwards is told of the raid, the boss and the incursion ({string.Join(" | ", Wire.Chats(b.Inbox).Where(t => t.StartsWith("[Kingsland]")).Take(4))})");
            b.Drain(); b.LeaveWorld(); b.Collect(0.8); b.Logoff(); b.Dispose();
        }
        // The server stops with all three under way (the next phase starts it again).
        a.Drain(); a.LeaveWorld(); a.Collect(0.8); a.Logoff(); a.Dispose();
        Console.WriteLine(failures == 0 ? "ALL EVENT OVERLAP CHECKS PASSED" : $"{failures} FAILED");
        return failures;
    }

    public static int Resume(int port)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        foreach (var name in new[] { First, Late })
        {
            if (Enter(port, name, false, Check) is not { } entry) { failures++; continue; }
            var (c, id) = entry;
            c.Collect(3.0);
            Check(!Heard(c, "[Kingsland] Right now ") && !Heard(c, " is under way at "), $"after the restart {name} is told of no event under way");
            var leftovers = Wire.CreatedIds(c.Transcript, 0x8140).Where(IsEventCreature).Distinct().ToList();
            Check(leftovers.Count == 0, $"and no raider, boss or incursion creature is left in the world at Arwic ({leftovers.Count})");
            Say(c, "@news");
            Check(c.WaitFor(() => Heard(c, "[Kingsland] The next raid is expected in about"), 3) && !Heard(c, "Right now"),
                $"@news gives the next raid on a fresh timer ({Line(c, "The next raid")})");
            c.Drain(); c.LeaveWorld(); c.Collect(0.8); c.Drain();
            c.DeleteCharacter(id); c.Collect(0.5); c.Logoff(); c.Dispose();
        }
        Console.WriteLine(failures == 0 ? "ALL EVENT RESUME CHECKS PASSED" : $"{failures} FAILED");
        return failures;
    }
}
