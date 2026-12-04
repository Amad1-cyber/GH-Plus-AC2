using AC2RE.Definitions;

namespace GameplayReplay;

/// <summary>
/// Chat among four players (build 201, the 1.0.00 list's "chat delivery, filtering/tabs, Unicode, invites, declines, logout cleanup and
/// permissions with at least four players"): a world room reaches everyone in it, word for word in any script; leaving a room filters
/// it out; a who-list names only who is in it; the second message within a second waits; a tell reaches only its one; a fellowship is
/// joined by one and declined by another, its talk reaches only its members, and a member who logs out is gone from it, from the
/// rooms and from tells; kingdom talk is refused to someone pledged to none.
/// </summary>
internal static class ChatScenario
{
    public static int Run(int port)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        var names = new[] { "Talkone", "Talktwo", "Talkthree", "Talkfour" };
        var players = new List<(ReplayClient C, InstanceId Id, string Name)>();
        foreach (var name in names)
        {
            var c = new ReplayClient(port);
            var error = c.Connect();
            var id = error is null ? c.CreateCharacter(name) : default;
            var entered = id.id != 0 && c.EnterWorld(id);
            Check(entered, $"{name} enters the world" + (error is null ? "" : $" ({error})"));
            if (!entered) { c.Dispose(); foreach (var p in players) p.C.Dispose(); return failures; }
            c.SceneRenderingComplete(); c.Collect(0.8);
            players.Add((c, id, name));
        }
        var (one, two, three, four) = (players[0], players[1], players[2], players[3]);
        void Pump(double seconds) { var until = DateTime.UtcNow.AddSeconds(seconds); while (DateTime.UtcNow < until) foreach (var p in players) p.C.Collect(0.05); }
        bool Until(Func<bool> done, double seconds)
        {
            var until = DateTime.UtcNow.AddSeconds(seconds);
            while (true) { if (done()) return true; if (DateTime.UtcNow >= until) return false; foreach (var p in players) p.C.Collect(0.05); }
        }
        bool Heard((ReplayClient C, InstanceId Id, string Name) p, string text) => Wire.Chats(p.C.Inbox).Any(t => t.Contains(text, StringComparison.Ordinal));
        void DrainAll() { foreach (var p in players) p.C.Drain(); }
        void Say((ReplayClient C, InstanceId Id, string Name) p, string text) => p.C.Script(Wire.SayRequest, Wire.Text(text));

        // ---- a world room, word for word in several scripts --------------------------------------------------------------------------
        const string unicode = "Grüße aus Arwic – ¿qué tal? Ελληνικά, 日本語, 한국어 ✓";
        DrainAll(); Say(one, $"@general {unicode}");
        var line = $"[general] {one.Name}: {unicode}";
        Check(Until(() => players.All(p => Heard(p, line)), 4), "a message in the general room reaches all four, word for word in Latin, Greek, Japanese and Korean script");

        // ---- leaving a room filters it out; the who-list names only who is in it --------------------------------------------------
        DrainAll(); Say(four, "@chat leave general"); four.C.WaitFor(() => Heard(four, "[general] Left."), 3);
        Pump(1.2); DrainAll(); Say(one, "@general only the room now");
        Check(Until(() => Heard(two, "[general] Talkone: only the room now") && Heard(three, "[general] Talkone: only the room now"), 4) &&
              !Heard(four, "only the room now"), "after leaving the general room, the fourth no longer receives it; the others do");
        DrainAll(); Say(two, "@chat who general");
        Check(two.C.WaitFor(() => Heard(two, "[general] Online: "), 3) && Heard(two, "Talkone") && Heard(two, "Talkthree") && !Heard(two, "Talkfour"),
            $"the who-list names the three in the room and not the one who left ({Wire.Chats(two.C.Inbox).FirstOrDefault(t => t.StartsWith("[general] Online")) ?? "(nothing)"})");
        DrainAll(); Say(three, "@trade selling iron"); Say(three, "@trade and stone");
        Check(Until(() => Heard(one, "[trade] Talkthree: selling iron"), 3) && Heard(three, "Please wait a second") && !Heard(one, "and stone"),
            "a second room message within a second is held back with a word to its sender, and reaches nobody");

        // ---- a tell reaches only its one, in any script -------------------------------------------------------------------------
        DrainAll(); two.C.Script(Wire.TellRequest, Wire.Tell("ありがとう, ça va?", "Talkthree"));
        Check(Until(() => Heard(three, "Talktwo tells you, \"ありがとう, ça va?\""), 3) && !Heard(one, "ありがとう") && !Heard(four, "ありがとう"),
            "a tell reaches only the one it is for, word for word");

        // ---- a fellowship: one joins, one declines; its talk reaches only its members ---------------------------------------------
        DrainAll(); Say(one, "@fcreate Chatterers"); one.C.WaitFor(() => Heard(one, "Invite others"), 3);
        Say(one, "@invite Talktwo"); Pump(0.5); Say(one, "@invite Talkthree"); Pump(0.5);
        Check(Heard(two, "Talkone invites you to join the fellowship Chatterers") && Heard(three, "Talkone invites you to join the fellowship Chatterers"),
            "the leader invites two players, each asked to @accept or @decline");
        Say(two, "@accept"); Say(three, "@decline");
        Check(Until(() => Heard(one, "Talktwo joins Chatterers") && Heard(one, "Talkthree declines to join Chatterers"), 3) && Heard(three, "You decline to join Chatterers"),
            "one accepts and joins; the other declines, and the leader is told of both");
        DrainAll(); Say(two, "@f to the fellows only");
        Check(Until(() => Heard(one, "[Chatterers] Talktwo: to the fellows only") && Heard(two, "[Chatterers] Talktwo: to the fellows only"), 3) &&
              !Heard(three, "to the fellows only") && !Heard(four, "to the fellows only"), "fellowship talk reaches its two members and nobody else");
        DrainAll(); Say(three, "@f hello?");
        Check(three.C.WaitFor(() => Heard(three, "You are not in a fellowship."), 3) && !Heard(one, "hello?"), "someone who declined cannot speak in the fellowship");

        // ---- permission: kingdom talk is refused to one pledged to no kingdom -------------------------------------------------------
        DrainAll(); Say(four, "@k anyone there?");
        Check(four.C.WaitFor(() => Heard(four, "Pledge to a kingdom first"), 3) && players.All(p => !Heard(p, "anyone there?")),
            "kingdom talk is refused to a player pledged to no kingdom, and reaches nobody");

        // ---- a member logs out: gone from the fellowship, the rooms and tells -------------------------------------------------------
        DrainAll(); two.C.LeaveWorld(); two.C.Collect(0.5); two.C.Logoff();
        Check(Until(() => Heard(one, "Talktwo leaves Chatterers"), 4), "when a member logs out, the leader is told they left the fellowship");
        Pump(1.2); DrainAll(); Say(one, "@chat who general");
        Check(one.C.WaitFor(() => Heard(one, "[general] Online: "), 3) && !Heard(one, "Talktwo"), "the logged-out player is gone from the room's who-list");
        DrainAll(); one.C.Script(Wire.TellRequest, Wire.Tell("still there?", "Talktwo"));
        Check(one.C.WaitFor(() => Heard(one, "Talktwo is not online."), 3), "a tell to them says they are not online");
        Pump(1.2); DrainAll(); Say(one, "@general last word");
        Check(Until(() => Heard(three, "[general] Talkone: last word"), 3), "the room still works for those who remain");
        two.C.Dispose();

        foreach (var p in players.Where(p => p.Name != "Talktwo"))
        {
            p.C.Drain(); p.C.LeaveWorld(); p.C.Collect(0.5); p.C.Drain(); p.C.DeleteCharacter(p.Id); p.C.Collect(0.3); p.C.Logoff(); p.C.Dispose();
        }
        using (var again = new ReplayClient(port))
            if (again.Connect() is null && again.Characters.FirstOrDefault(x => x.name == "Talktwo") is { } left) { again.DeleteCharacter(left.id); again.Collect(0.3); again.Logoff(); }
        Console.WriteLine(failures == 0 ? "ALL CHAT CHECKS PASSED" : $"{failures} FAILED");
        return failures;
    }
}
