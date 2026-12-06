using System.Text.RegularExpressions;

namespace GameplayReplay;

/// <summary>
/// Two players on one server: they are shown to each other, moves and chat are relayed, a spectator sees a
/// fight but not the fighter's private messages, a corpse belongs to its killer, and leaving removes the avatar.
/// </summary>
internal static class MultiplayerScenario
{
    private const uint StartCell = 0x75B90031;

    public static int Run(int port, string worldPath)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        void Note(string what) => Console.WriteLine($"      {what}");

        using var a = new ReplayClient(port);
        using var b = new ReplayClient(port);
        void Settle(double seconds)
        {
            var until = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < until) { a.Collect(0.05); b.Collect(0.05); }
        }
        bool WaitBoth(Func<bool> done, double timeout)
        {
            var until = DateTime.UtcNow.AddSeconds(timeout);
            while (true)
            {
                if (done()) return true;
                if (DateTime.UtcNow >= until) return false;
                a.Collect(0.05); b.Collect(0.05);
            }
        }
        bool CreatedFor(ReplayClient c, ulong id) => c.Transcript.Any(p => p.Length >= 12 &&
            BitConverter.ToUInt32(p, 0) == Wire.CreateObject && BitConverter.ToUInt64(p, 4) == id);

        Check(ReplayClient.CreateRequestFor("Muda").AsSpan().SequenceEqual(ReplayClient.CapturedCreateRequest),
            "a rebuilt create request for 'Muda' is byte-identical to the captured one");

        var login = a.Connect() ?? b.Connect();
        Check(login is null, "two clients log in on the same account" + (login is null ? "" : $": {login}"));
        if (login is not null) return 1;
        var idA = a.CreateCharacter("Muda"); var idB = b.CreateCharacter("Nera");
        Check(idA.id != 0 && idB.id != 0 && idA.id != idB.id, $"two characters are created (0x{idA.id:X} and 0x{idB.id:X})");
        if (idA.id == 0 || idB.id == 0) return 1;
        Check(a.EnterWorld(idA) && b.EnterWorld(idB), "both enter the world");

        // The second player's scene is built after the first is ready, so B sees A at once and A sees B within a second.
        a.SceneRenderingComplete(); Settle(1.2);
        b.SceneRenderingComplete();
        Check(WaitBoth(() => CreatedFor(a, idB.id) && CreatedFor(b, idA.id), 4), "each player is shown the other's avatar");
        // One visual sequence per character, shared by everyone who sees it (0.4.33): B is given A's number where it stands, and
        // the level that follows takes the next one, for A as well, so neither A's game nor B's sees a gap or a repeat.
        Settle(0.6);
        var ownA = Wire.VisualStamps(a.Transcript, idA.id).ToList();
        var startB = Wire.CreatedVisualStamps(b.Transcript, idA.id).FirstOrDefault();
        var seenB = Wire.VisualStamps(b.Transcript, idA.id).ToList();
        Check(ownA.Count >= 2 && ownA.SequenceEqual(Enumerable.Range(1, ownA.Count).Select(i => (ushort)i)) &&
              seenB.Count >= 1 && seenB.SequenceEqual(Enumerable.Range(startB + 1, seenB.Count).Select(i => (ushort)i)) && seenB.All(ownA.Contains),
            $"A's visual updates run 1, 2, 3… for A ({string.Join(", ", ownA)}); B, shown A at {startB}, gets the next ones ({string.Join(", ", seenB)})");
        int LoginDescriptions(ReplayClient viewer) => viewer.Transcript.Count(p => BitConverter.ToUInt32(p, 0) == 0x10068);
        Check(LoginDescriptions(a) == 1 && LoginDescriptions(b) == 1,
            $"each client finishes login once, not again when another avatar appears (A: {LoginDescriptions(a)}, B: {LoginDescriptions(b)})");
        IEnumerable<ulong> ItemsOfA(ReplayClient viewer) =>
            Wire.CreatedIds(viewer.Transcript, 0x8180).Where(i => ((i >> 8) & 0xFFFFFFFF) == (idA.id & 0xFFFFFFFF));
        var shownBefore = ItemsOfA(b).ToHashSet();
        Check(shownBefore.Count > 0, $"B is shown A's equipped weapon ({shownBefore.Count} item(s))");
        // Networking grade 4 warm-up (2 December 2026): played to the real game, the first jump another player makes after the body was placed in the game is dropped unless the body was told
        // where it stands again and again for a moment (six times, 250 ms apart, from half a second after it appeared). A real game sends nothing while it stands, so the server tells.
        Settle(1.8);
        var warm = Wire.PositionFlagsOf(b.Transcript, idA.id).Where(p => p.Flags == 4).ToList();
        Check(warm.Count is >= 5 and <= 6, $"B, shown A, is told 5 or 6 times where A stands in the first seconds, with ground contact ({warm.Count})");

        // Movement is relayed to the other player and not echoed back.
        a.Drain(); b.Drain();
        // Positions are reported, and relayed, with the cell that really contains them (as the real game does).
        a.SendPosition(StartCell, 140f, 20f, 126f);
        var movedA = ReplayClient.Outdoor(StartCell, 140f, 20f);
        Check(WaitBoth(() => Wire.PositionsOf(b.Inbox, idA.id).Any(p => p == (movedA.Cell, movedA.X, movedA.Y, 126f)), 3),
            $"A's move is relayed to B (cell 0x{movedA.Cell:X8})");
        b.SendPosition(StartCell, 135f, 15f, 126.5f);
        Check(WaitBoth(() => Wire.PositionsOf(a.Inbox, idB.id).Any(p => p == (StartCell, 135f, 15f, 126.5f)), 3),
            "B's move is relayed to A");
        Check(!Wire.PositionsOf(a.Inbox, idA.id).Any(), "A is not sent its own move back");

        // Networking grade 3 (2 December 2026): a move goes on as it arrives, not at the end of the server's 50 ms beat. Thirty small moves of A, and the
        // time each takes to be told to B (the median would be 25 ms or more if each waited for the beat).
        var delays = new List<double>();
        var relayStamps = new List<ushort>();
        for (var i = 0; i < 30; i++)
        {
            a.Drain(); b.Drain();
            var x = 141f + i * 0.1f;
            var target = ReplayClient.Outdoor(StartCell, x, 20f);
            var relayFrom = System.Diagnostics.Stopwatch.GetTimestamp();
            a.SendPosition(StartCell, x, 20f, 126f);
            b.WaitFor(() => Wire.PositionsOf(b.Inbox, idA.id).Any(p => p == (target.Cell, target.X, target.Y, 126f)), 1);
            delays.Add((System.Diagnostics.Stopwatch.GetTimestamp() - relayFrom) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            if (Wire.PositionStampsOf(b.Inbox, idA.id).LastOrDefault() is { Length: > 0 } relayed) relayStamps.Add(relayed.Stamp);
            a.Collect(0.03);
        }
        // The real-game second-player check (2 December 2026, the two-laptop test): B's game applies a position of A only when its stamp is newer than the last it has for A. A walking player's
        // moves were relayed with one and the same stamp, so every step after the first was ignored and each saw the other standing where it was first shown.
        Check(relayStamps.Count >= 28 && relayStamps.Zip(relayStamps.Skip(1)).All(pair => pair.Second == (ushort)(pair.First + 1)),
            $"every move of A that B is told carries the next position stamp ({relayStamps.Count} moves, stamps {(relayStamps.Count > 0 ? relayStamps[0] : 0)} to {(relayStamps.Count > 0 ? relayStamps[^1] : 0)})");
        delays.Sort();
        Check(delays[delays.Count / 2] < 15 && delays[^2] < 120,
            $"A's moves reach B as they arrive (median {delays[delays.Count / 2]:0.0} ms, slowest but one {delays[^2]:0.0} ms; waiting for the 50 ms beat would make the median 25 ms or more)");

        // Networking grade 4 (2 December 2026, your "both players see each other running and idle, but the actions are not working, such as jump not sighted"): the game's position pack carries
        // a jump (flag 0x2 and the jump velocity), and the relay used to say "on the ground" to everyone else. A's jump reaches B with its flag and velocity, the reports in the air say so
        // (no contact), the ones after the landing say contact again, and A is not sent its own jump back.
        a.Drain(); b.Drain();
        a.SendJump(StartCell, 142f, 20f, 126f, 1.5f, 0.5f, 6.0f);
        Check(b.WaitFor(() => Wire.PositionFlagsOf(b.Inbox, idA.id).Any(p => (p.Flags & 2) != 0), 2), "A's jump reaches B with the jump flag");
        var jumped = Wire.PositionFlagsOf(b.Inbox, idA.id).FirstOrDefault(p => (p.Flags & 2) != 0);
        Check(jumped.Jump is { } v && Math.Abs(v.X - 1.5f) < 1e-4 && Math.Abs(v.Y - 0.5f) < 1e-4 && Math.Abs(v.Z - 6.0f) < 1e-4,
            $"with the velocity A's game reported ({(jumped.Jump is { } w ? $"{w.X:0.0}, {w.Y:0.0}, {w.Z:0.0}" : "none")})");
        a.SendPosition(StartCell, 142.4f, 20.2f, 128f);
        Check(b.WaitFor(() => Wire.PositionFlagsOf(b.Inbox, idA.id).Any(p => p.Flags == 0), 2), "A's next report, still in the air, says it is not in contact with the ground");
        a.Collect(1.5); // the arc of a 6 m/s jump lasts 1.2 s
        a.SendPosition(StartCell, 142.9f, 20.3f, 126f);
        Check(b.WaitFor(() => Wire.PositionFlagsOf(b.Inbox, idA.id).LastOrDefault().Flags == 4, 2), "and after the landing the reports say contact again");
        Check(!Wire.PositionFlagsOf(a.Inbox, idA.id).Any(), "A is not sent its own jump back");

        // Chat: speech reaches both, a tell only its recipient.
        a.Drain(); b.Drain();
        a.Script(Wire.SayRequest, Wire.Text("hello there"));
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains("Muda says, \"hello there\"") &&
                             Wire.Chats(b.Inbox).Contains("Muda says, \"hello there\""), 3), "a spoken line reaches both players");
        a.Drain(); b.Drain();
        a.Script(Wire.TellRequest, Wire.Tell("psst", "Nera"));
        Check(WaitBoth(() => Wire.Chats(b.Inbox).Contains("Muda tells you, \"psst\"") &&
                             Wire.Chats(a.Inbox).Contains("You tell Nera, \"psst\""), 3), "a tell reaches its recipient and confirms to the sender");
        Check(!Wire.Chats(a.Inbox).Any(t => t.Contains("tells you")), "the sender is not told 'tells you'");
        a.Script(Wire.TellRequest, Wire.Tell("hi", "Nobody"));
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains("Nobody is not online."), 3), "a tell to someone who is not online says so");

        // Say is local, while tells work even when players cannot see each other.
        b.SendPosition(StartCell, 535f, 15f, 126.5f);
        var movedB = ReplayClient.Outdoor(StartCell, 535f, 15f);
        Check(WaitBoth(() => Wire.PositionsOf(a.Inbox, idB.id).Any(p => p == (movedB.Cell, movedB.X, movedB.Y, 126.5f)), 3),
            $"B moves outside local speech range (three landblocks east: cell 0x{movedB.Cell:X8}, x {movedB.X})");
        a.Drain(); b.Drain();
        a.Script(Wire.SayRequest, Wire.Text("local speech"));
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains("Muda says, \"local speech\""), 3), "the speaker sees their own local speech");
        Settle(0.5);
        Check(!Wire.Chats(b.Inbox).Any(t => t.Contains("local speech")), "distant players do not receive local speech");
        a.Script(Wire.TellRequest, Wire.Tell("distant tell", "nErA"));
        Check(WaitBoth(() => Wire.Chats(b.Inbox).Contains("Muda tells you, \"distant tell\""), 3),
            "tells reach distant players and recipient names ignore letter case");
        b.SendPosition(StartCell, 135f, 15f, 126.5f);
        Settle(1.2);

        // A fight with B watching from two metres away. Every kill drops treasure (the development aid): since 1.0.4 the commonest
        // drop, a Wood Dagger, is pyreal gold, so two kills could leave no corpse with items to check ownership on (build 216's run).
        a.Drain(); a.Script(Wire.SayRequest, Wire.Text("@treasure always"));
        a.WaitFor(() => Wire.Chats(a.Inbox).Any(t => t.StartsWith("Treasure:")), 3);
        a.Drain();
        var candidates = Candidate.Load(worldPath);
        var killed = new HashSet<uint>(); var unseen = new Dictionary<uint, int>();
        var kills = 0; var lootChecked = false; var glowChecked = false; var started = DateTime.UtcNow;
        foreach (var c in candidates)
        {
            if (kills >= 6 || lootChecked || (DateTime.UtcNow - started).TotalSeconds > 140) break;
            if (killed.Contains(c.Entity) || unseen.GetValueOrDefault(c.Entity) >= 3) continue;

            a.Drain(); b.Drain();
            a.SendPosition(c.Cell, c.X + 1f, c.Y, c.Z);
            b.SendPosition(c.Cell, c.X + 2f, c.Y, c.Z);
            bool Selected(ReplayClient who) => Wire.Selections(who.Inbox).Any(s => s.Id == c.Iid);
            var visible = false;
            for (var attempt = 0; attempt < 5 && !visible; attempt++)
            {
                Settle(0.8);
                a.Script(Wire.SelectRequest, Wire.Identity(c.Iid));
                b.Script(Wire.SelectRequest, Wire.Identity(c.Iid));
                visible = WaitBoth(() => Selected(a) && Selected(b), 0.8);
            }
            if (!visible) { unseen[c.Entity] = unseen.GetValueOrDefault(c.Entity) + 1; continue; }

            if (!glowChecked)
            {
                bool Fx(ReplayClient who, uint opcode) => who.Inbox.Any(p => p.Length >= 20 &&
                    BitConverter.ToUInt32(p, 0) == opcode && BitConverter.ToUInt64(p, 4) == c.Iid &&
                    BitConverter.ToUInt32(p, 16) == 0x810002B2);
                Check(Fx(a, 0x100A0) && Fx(b, 0x100A0), "both players receive a light for the enemy each selected");
                a.Drain(); b.Drain();
                a.Script(Wire.SelectRequest, Wire.Identity(idA.id));
                Check(WaitBoth(() => Fx(a, 0x100A1) && Wire.ObjectStatValues(b.Inbox, c.Iid, 0x102).Any(), 3) && !Fx(b, 0x100A1),
                    "clearing one player's enemy stops only their light; the other player's selection stays lit");
                a.Drain(); b.Drain();
                a.Script(Wire.SelectRequest, Wire.Identity(c.Iid));
                Check(WaitBoth(() => Fx(a, 0x100A0) && Wire.ObjectStatValues(b.Inbox, c.Iid, 0x102).Any(), 3) && !Fx(b, 0x100A1),
                    "reselecting restores the light without restarting the other observer's light");
                glowChecked = true;
            }
            a.Drain(); b.Drain();
            Note($"both players can see and select entity 0x{c.Entity:X8} (level {c.Level}, {c.Health} health)");
            a.Script(Wire.EnterCombatRequest, Wire.Identity(c.Iid));
            var logA = new List<byte[]>(); var logB = new List<byte[]>();
            var deadline = DateTime.UtcNow.AddSeconds(60); var nextPosition = DateTime.UtcNow.AddSeconds(2);
            var outcome = "";
            while (DateTime.UtcNow < deadline && outcome == "")
            {
                Settle(0.4);
                logA.AddRange(a.Drain()); logB.AddRange(b.Drain());
                if (DateTime.UtcNow >= nextPosition)
                {
                    a.SendPosition(c.Cell, c.X + 1f, c.Y, c.Z); b.SendPosition(c.Cell, c.X + 2f, c.Y, c.Z);
                    nextPosition = DateTime.UtcNow.AddSeconds(2);
                }
                var chats = Wire.Chats(logA).ToList();
                if (chats.Any(t => t.StartsWith("You defeated "))) outcome = "defeated";
                else if (chats.Any(t => t.StartsWith("You have died"))) outcome = "died";
            }
            killed.Add(c.Entity);
            if (outcome == "died")
            {
                Note($"A died to entity 0x{c.Entity:X8}; resurrecting and trying another");
                a.Script(Wire.ResurrectRequest, []);
                Settle(1.0); a.Drain(); b.Drain();
                continue;
            }
            if (outcome != "defeated") { Check(false, $"entity 0x{c.Entity:X8} was not defeated within 60 seconds"); continue; }
            kills++;

            var seriesA = Wire.ObjectStatValues(logA, c.Iid, 0x102).ToList();
            var seriesB = Wire.ObjectStatValues(logB, c.Iid, 0x102).ToList();
            Check(seriesA.Count > 0 && seriesA.SequenceEqual(seriesB), $"B sees the same creature health updates as A: {string.Join(" > ", seriesB)}");
            Check(logB.Count(p => p.Length >= 4 && BitConverter.ToUInt32(p, 0) == Wire.AttackAnimation) > 0, "B sees the attack animations");
            // The negatives below only mean something if A did receive these messages.
            Check(Wire.Chats(logA).Any(t => t.StartsWith("You hit") || t.StartsWith("Critical hit! You hit")) && Wire.ExperienceValues(logA).Any(),
                "A is sent its own combat messages and experience");
            Check(!Wire.Chats(logB).Any(t => t.StartsWith("You hit") || t.StartsWith("Critical hit!") || t.StartsWith("Your attack misses") || t.StartsWith("You defeated") ||
                                              t.Contains(" hits you for ") || t.EndsWith(" misses you.")),
                "A's combat messages stay private to A");
            Check(!Wire.ExperienceValues(logB).Any(), "B is not given A's experience");

            a.Script(Wire.LeaveCombatRequest, []);
            Settle(0.5); a.Drain(); b.Drain();

            if (!Wire.Chats(logA).Any(t => t.Contains("found loot on its corpse"))) continue;

            // Both walk to where it fell (since 0.4.53 a creature low on health flees, so it may die away from the fight).
            a.ApproachLastReport(c.Iid, 1f); b.ApproachLastReport(c.Iid, 2f); a.Drain(); b.Drain();
            // The corpse belongs to its killer. Since 0.4.53 every corpse opens its loot window: B's is empty, and B is told why.
            bool EmptyWindowForB() => Wire.Chats(b.Inbox).Any(t => t.StartsWith("This creature has no loot available to you")) &&
                Wire.Calls(b.Inbox).Any(x => x.Function == Wire.OpenedLootCall && Wire.TryReadOpenedLoot(x.Args, out _) is { } w && w.Container == c.Iid && w.Items.Count == 0);
            b.Script(Wire.OpenLootRequest, Wire.Identity(c.Iid));
            Check(WaitBoth(EmptyWindowForB, 3), "B's open request for A's corpse shows B an empty window: the loot is A's");
            b.Drain();
            b.Script(Wire.UseRequest, Wire.UseObject(c.Iid, idB.id));
            Check(WaitBoth(EmptyWindowForB, 3), "and so does using it: B cannot loot A's corpse");
            a.Drain();
            a.Script(Wire.UseRequest, Wire.UseObject(c.Iid, idA.id));
            Check(WaitBoth(() => Wire.Calls(a.Inbox).Any(x => x.Function == Wire.OpenedLootCall), 4), "A can open its own corpse");
            var lootProblem = "no window call";
            Check(Wire.Calls(a.Inbox).Where(x => x.Function == Wire.OpenedLootCall).Any(x => Wire.TryReadOpenedLoot(x.Args, out lootProblem) is { } l && l.Container == c.Iid),
                "and the window call is one the 2002 game can unpack" + (lootProblem.Length > 0 ? $" ({lootProblem})" : ""));
            // Control for the negative check below: the killer's client really is sent corpse items.
            Check(Wire.CreatedIds(a.Transcript, 0x8191).Any(), "the killer is shown the corpse items");
            a.Drain();
            a.Script(Wire.TakeAllRequest, Wire.TakeAll(c.Iid, idA.id));
            Check(WaitBoth(() => Wire.Chats(a.Inbox).Any(t => t.StartsWith("Loot collected") || t.StartsWith("Collected ")), 4), "A collects the loot");
            Check(!Wire.CreatedIds(b.Transcript, 0x8191).Any() && ItemsOfA(b).ToHashSet().SetEquals(shownBefore),
                "B is never shown the corpse items or A's new backpack items");
            lootChecked = true;
        }
        Check(kills > 0, $"{kills} creature(s) were defeated with a spectator");
        Check(lootChecked, "a corpse with loot was found to check ownership on");

        // A traveller leaving through a portal is seen to go in the 2002 game's portal swirl (Portal_Use 0x410004FA, build 221's sound
        // pass), by those who see them; the traveller is not sent it. Both first stand by the portal nearest the start.
        a.Drain(); b.Drain();
        a.SendPosition(StartCell, 135f, 13f, 126.5f); b.SendPosition(StartCell, 135f, 15f, 126.5f);
        // A scene comes in a few objects a tenth of a second (and a moved player's old one stays a while): ask again until the portal is in view.
        bool Beside(ReplayClient who)
        {
            for (var attempt = 0; attempt < 10; attempt++)
            {
                Settle(1);
                who.Drain(); who.Script(Wire.SayRequest, Wire.Text("@use portal"));
                who.WaitFor(() => Wire.Chats(who.Inbox).Any(t => t.StartsWith("You are beside ") || t.StartsWith("Nothing named")), 3);
                if (Wire.Chats(who.Inbox).Any(t => t.StartsWith("You are beside "))) return true;
            }
            return false;
        }
        var portalNear = Beside(b);
        Check(portalNear, $"B is put beside the portal nearest the start ({Wire.Chats(b.Inbox).LastOrDefault()})");
        if (portalNear)
        {
            Beside(a);
            Check(WaitBoth(() => Wire.PositionsOf(a.Inbox, idB.id).Any() || Wire.CreatedIds(a.Inbox, (uint)(idB.id >> 48)).Contains(idB.id), 4), "A, beside the same portal, sees B there");
            Settle(1.2);
            a.Drain(); b.Drain();
            b.Script(Wire.SayRequest, Wire.Text("@use portal"));
            bool Swirl(ReplayClient who) => who.Inbox.Any(p => p.Length >= 20 && BitConverter.ToUInt32(p, 0) == 0x100A0 &&
                BitConverter.ToUInt64(p, 4) == idB.id && BitConverter.ToUInt32(p, 16) == 0x410004FA);
            Check(WaitBoth(() => Swirl(a), 4), "when B steps through the portal, A sees B go in the game's portal swirl (Portal_Use)");
            Check(!Swirl(b), "B, the traveller, is not sent the swirl");
        }

        // Leaving the world removes the avatar and its equipment from the other player's view. A may have been resurrected at the
        // starting place, kilometres from B (build 216's run), so both first stand together again and B is shown A.
        a.Drain(); b.Drain();
        a.SendPosition(StartCell, 135f, 13f, 126.5f); b.SendPosition(StartCell, 135f, 15f, 126.5f);
        Check(WaitBoth(() => Wire.PositionsOf(b.Inbox, idA.id).Any(), 4), "B sees A again before A leaves (told where A stands)");
        Settle(0.5);
        a.Drain(); b.Drain();
        a.LeaveWorld();
        Check(WaitBoth(() => Wire.DestroyedIds(b.Inbox).Contains(idA.id), 4), "when A leaves, B is told to remove A's avatar");
        Check(Wire.DestroyedIds(b.Inbox).Any(i => i >> 48 == 0x8180 && ((i >> 8) & 0xFFFFFFFF) == (idA.id & 0xFFFFFFFF)),
            "A's equipped items are removed from B's view too");
        Check(!Wire.DestroyedIds(b.Inbox).Contains(idB.id), "B is not told to remove itself");
        Settle(0.5);

        a.Drain(); b.Drain();
        a.DeleteCharacter(idA);
        Check(WaitBoth(() => a.Has((uint)AC2RE.Definitions.MessageOpcode.Login__CharacterSet), 3), "A's character is deleted");
        b.LeaveWorld(); Settle(0.8); b.Drain();
        b.DeleteCharacter(idB);
        Check(WaitBoth(() => b.Has((uint)AC2RE.Definitions.MessageOpcode.Login__CharacterSet), 3), "B's character is deleted");
        a.Logoff(); b.Logoff();
        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        return failures;
    }
}
