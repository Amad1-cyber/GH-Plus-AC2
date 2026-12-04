namespace GameplayReplay;

/// <summary>
/// Fights between players and contested territories (0.4.30; content/pvp.json, Kingsland's rule "kingdoms"): two players are
/// refused in Arwic's safe zone; @pvp says the rules; pledged to different kingdoms, they meet in the Crownless Field (a
/// contested conflict zone 450 m north of Arwic) and one slays the other, who loses no vitae, and everyone hears; pledged to the
/// same kingdom, they cannot fight; and that kingdom, holding the field alone, takes it after its claim time.
/// </summary>
internal static class PvpScenario
{
    public static int Run(int port)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        using var a = new ReplayClient(port);
        using var b = new ReplayClient(port);
        var errorA = a.Connect();
        var idA = errorA is null ? a.CreateCharacter("Shadowfang") : default;
        var enteredA = idA.id != 0 && a.EnterWorld(idA);
        Check(enteredA, $"Shadowfang enters Arwic ({errorA ?? $"character 0x{idA.id:X}"})");
        if (!enteredA) return failures;
        a.SceneRenderingComplete();
        a.Collect(1.0);

        var errorB = b.Connect();
        var idB = errorB is null ? b.CreateCharacter("Lightward") : default;
        var enteredB = idB.id != 0 && b.EnterWorld(idB);
        Check(enteredB, $"Lightward enters Arwic ({errorB ?? $"character 0x{idB.id:X}"})");
        if (!enteredB) return failures;
        b.SceneRenderingComplete();
        void Settle(double seconds) { var until = DateTime.UtcNow.AddSeconds(seconds); while (DateTime.UtcNow < until) { a.Collect(0.05); b.Collect(0.05); } }
        bool Wait(Func<bool> done, double seconds = 4) { var until = DateTime.UtcNow.AddSeconds(seconds); while (!done() && DateTime.UtcNow < until) Settle(0.1); return done(); }
        bool Heard(ReplayClient c, string text) => Wire.Chats(c.Inbox).Any(t => t.Contains(text, StringComparison.Ordinal));
        string First(ReplayClient c, string text) => Wire.Chats(c.Inbox).FirstOrDefault(t => t.Contains(text, StringComparison.Ordinal)) ?? "(nothing)";
        void Say(ReplayClient c, string text) => c.Script(Wire.SayRequest, Wire.Text(text));
        void Attack(ReplayClient c, ulong target) { c.Script(Wire.SelectRequest, Wire.Identity(target)); Settle(0.3); c.Script(Wire.EnterCombatRequest, Wire.Identity(target)); }
        Settle(1.5); a.Drain(); b.Drain();
        foreach (var c in new[] { a, b }) Say(c, $"@xp {MODAC2.Server.PlayerProgression.ForNumber(20).Experience}");
        Wait(() => Heard(a, "You reached level") && Heard(b, "You reached level"));
        Settle(10.5); // the arrival protection ends

        // ---- a town is a safe zone ---------------------------------------------------------------------------------------------
        a.Drain(); b.Drain();
        Attack(a, idB.id);
        Check(Wait(() => Heard(a, "Arwic is a safe zone: players fight here only in agreed duels")), $"in Arwic, attacking another player is refused ({First(a, "safe zone")})");
        a.Script(Wire.LeaveCombatRequest, []);
        a.Drain(); Say(a, "@pvp");
        Check(Wait(() => Heard(a, "Fights between players: members of different kingdoms fight each other inside the conflict zones")) &&
              Heard(a, "Conflict zones: the Crownless Field") && Heard(a, "You are in the safe zone of Arwic."),
            $"@pvp gives the rule, the zones and where you stand ({First(a, "Fights between players")})");

        // ---- kingdom against kingdom in the Crownless Field ---------------------------------------------------------------------
        Say(a, "@pledge Shadow"); Say(b, "@pledge Dominion");
        Wait(() => Heard(a, "You pledge yourself to the Shadow") && Heard(b, "You pledge yourself to the Dominion"));
        a.Drain(); b.Drain();
        Say(a, "@goto Crownless"); Say(b, "@goto Crownless");
        // Since the fort stones (0.4.75) @goto finds "Fort Stone of the Crownless Field" first, at the field's heart.
        bool Arrived(ReplayClient c) => Heard(c, "You travel to the Crownless Field") || Heard(c, "You travel to Fort Stone of the Crownless Field");
        Check(Wait(() => Arrived(a) && Arrived(b)), $"both go to the Crownless Field ({First(a, "You travel to")})");
        Settle(3.0); a.Drain(); b.Drain();
        Attack(a, idB.id);
        var slain = Wait(() => Heard(a, "You have slain Lightward."), 60);
        Check(slain, $"of different kingdoms there, they fight: Shadowfang slays Lightward ({First(a, "You hit Lightward")})");
        Check(Heard(b, "A death at another player's hands costs no vitae."), "the fallen loses no vitae");
        Check(Heard(a, "[Kingsland] Shadowfang of the Shadow has slain Lightward of the Dominion in the Crownless Field.") &&
              Heard(b, "[Kingsland] Shadowfang of the Shadow has slain Lightward of the Dominion in the Crownless Field."),
            "and everyone hears which kingdom won the fight");
        a.Script(Wire.LeaveCombatRequest, []);

        // ---- the same kingdom does not fight -----------------------------------------------------------------------------------
        b.Drain(); Say(b, "@resurrect"); Wait(() => Heard(b, "Lifestone") || Heard(b, "resurrect") || Heard(b, "starting"), 3);
        Say(b, "@pledge Shadow"); Wait(() => Heard(b, "You pledge yourself to the Shadow"));
        b.Drain(); Say(b, "@goto Crownless"); Wait(() => Heard(b, "You travel to the Crownless Field")); Settle(3.0);
        a.Drain();
        Attack(a, idB.id);
        Check(Wait(() => Heard(a, "Lightward is of your own kingdom, the Shadow.")), $"of the same kingdom, they cannot fight ({First(a, "kingdom")})");
        a.Script(Wire.LeaveCombatRequest, []);

        // ---- the Shadow takes the field ------------------------------------------------------------------------------------------
        var taken = Wait(() => Heard(a, "[Kingsland] The Shadow has taken the Crownless Field!"), 75);
        Check(taken, "holding the field alone for the claim time, the Shadow takes it, and everyone hears");
        Check(Wait(() => Heard(a, "Your kingdom holds the Crownless Field: you gain") && Heard(b, "Your kingdom holds the Crownless Field: you gain")),
            $"and its members gain experience ({First(a, "Your kingdom holds")})");
        Check(Wait(() => Heard(a, "Kingdom Points (your kingdom took the Crownless Field)") &&
                         Heard(b, "Kingdom Points (your kingdom took the Crownless Field)")),
            "both members receive the capture's Kingdom Points");
        a.Drain(); Say(a, "@territories");
        Check(Wait(() => Heard(a, "the Crownless Field: held by the Shadow.")), $"@territories says who holds it ({First(a, "Crownless")})");

        // ---- the other two forts, and the holders' reward (build 200: the 1.0.00 list's "the recurring hold reward and the other two
        // forts were outside this run") ------------------------------------------------------------------------------------------------
        foreach (var (zone, word) in new[] { ("the Hallward Steppe", "Hallward"), ("the Kingsway Crossing", "Kingsway") })
        {
            a.Drain(); b.Drain();
            Say(a, $"@goto {word}"); Say(b, $"@goto {word}");
            bool There(ReplayClient c) => Heard(c, $"You travel to {zone}") || Heard(c, $"You travel to Fort Stone of {zone}");
            Check(Wait(() => There(a) && There(b)), $"both go to {zone} ({First(a, "You travel to")})");
            Settle(2.0);
            Check(Wait(() => Heard(a, $"[Kingsland] The Shadow has taken {zone}!"), 75), $"holding {zone} alone for its claim time, the Shadow takes it");
            Check(Wait(() => Heard(a, $"Kingdom Points (your kingdom took {zone})") && Heard(b, $"Kingdom Points (your kingdom took {zone})")),
                $"both members receive {zone}'s capture Kingdom Points");
        }
        a.Drain(); b.Drain(); Say(a, "@holdnow");
        var zones = new[] { "the Crownless Field", "the Hallward Steppe", "the Kingsway Crossing" };
        Check(Wait(() => zones.All(z => Heard(a, $"Kingdom Points (your kingdom holds {z})") && Heard(b, $"Kingdom Points (your kingdom holds {z})")), 10),
            $"the holders' recurring reward pays each member for each of the three territories ({string.Join(" | ", Wire.Chats(a.Inbox).Where(t => t.Contains("holds")).Take(3))})");
        a.Drain(); Say(a, "@territories");
        Check(Wait(() => zones.All(z => Heard(a, $"{z}: held by the Shadow."))), $"@territories says the Shadow holds all three ({First(a, "held by")})");

        foreach (var (c, id) in new[] { (a, idA), (b, idB) })
        {
            c.Drain(); c.LeaveWorld(); Settle(1.0); c.Drain();
            c.DeleteCharacter(id); Settle(0.5);
            c.Logoff();
        }
        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        return failures;
    }

    public static int Resume(int port)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        using var client = new ReplayClient(port);
        var error = client.Connect();
        Check(error is null, "a fresh client connects after the restart");
        if (error is not null) return failures;
        var id = client.CreateCharacter("Fortwatch");
        var entered = id.id != 0 && client.EnterWorld(id);
        Check(entered, "a fresh character enters after the restart");
        if (!entered) return failures;
        client.SceneRenderingComplete();
        client.Collect(1.0);
        bool Heard(string text) => Wire.Chats(client.Inbox).Any(t => t.Contains(text, StringComparison.Ordinal));
        void Say(string text)
        {
            client.Drain();
            client.Script(Wire.SayRequest, Wire.Text(text));
        }

        Say("@territories");
        Check(client.WaitFor(() => Heard("the Crownless Field: held by the Shadow."), 4),
            "the restarted server retains Crownless Field ownership");
        Check(client.WaitFor(() => Heard("the Hallward Steppe: held by the Shadow.") && Heard("the Kingsway Crossing: held by the Shadow."), 4),
            $"and the Hallward Steppe's and the Kingsway Crossing's (build 200; {string.Join(" | ", Wire.Chats(client.Inbox).Where(t => t.Contains(": held by")).Select(t => t[..Math.Min(60, t.Length)]))})");
        Say("@forts");
        Check(client.WaitFor(() => Heard("the Crownless Field: held by the Shadow; its fort stone"), 4),
            "the restored territory has a fort stone listed for the Shadow");
        Say("@goto Crownless");
        var fortFound = client.WaitFor(() => Heard("You travel to Fort Stone of the Crownless Field (Shadow)"), 6);
        Check(fortFound, "the fort placement is dressed for its saved holder after startup");
        if (fortFound)
        {
            client.SceneRenderingComplete();
            client.Collect(2.0);
            Say("@level 20");
            client.WaitFor(() => Heard("level"), 4);
            Say("@pledge Shadow");
            var pledged = client.WaitFor(() => Heard("You pledge yourself to the Shadow"), 4);
            Check(pledged, "a member can pledge while standing beside the restored Shadow fort");
            if (pledged)
            {
                Say("@use Fort Stone of the Crownless Field");
                Check(client.WaitFor(() => Heard("Kingdom Points with the Shadow"), 4),
                    "the restored fort serves the holder's members as a Shadow shrine");
            }
        }
        client.LeaveWorld();
        client.Collect(0.8);
        client.DeleteCharacter(id);
        client.Collect(0.5);
        client.Logoff();
        Console.WriteLine(failures == 0 ? "ALL FORT RESTART CHECKS PASSED" : $"{failures} FAILED");
        return failures;
    }
}
