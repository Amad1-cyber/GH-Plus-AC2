namespace GameplayReplay;

/// <summary>
/// The movement check and the world clock. Walking is not reported; a move the client makes itself that no runner could make
/// is refused: the server puts the character back where it last accepted it (a forced move with new stamps), says so, and
/// ignores the reports the game still sends from where it jumped to. A move the server made (here the developer command
/// @start) is not taken for the player's own speed. The time each packet carries follows the real clock's point in the game
/// day, so day and night carry on across restarts.
/// </summary>
internal static class MovementScenario
{
    private const uint StartCell = 0x75B90031;
    private const float StartX = 131.1f, StartY = 13.5f, StartZ = 126.6f;
    private const double DayLength = 7347; // GameTime record 0x35000000
    private static readonly DateTimeOffset ClockEpoch = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static int Run(int port)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }

        using var c = new ReplayClient(port);
        var error = c.Connect();
        Check(error is null, "login and the character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return 1;
        var id = c.CreateCharacter("Mova");
        Check(id.id != 0 && c.EnterWorld(id), "a character is created and enters the world");
        if (id.id == 0) return 1;
        c.SceneRenderingComplete(); c.Collect(1.5); c.Drain();

        // ---- the world clock ----------------------------------------------------------------------------------------------
        Check(c.WaitFor(() => c.ServerTime is not null, 25), "the server's packets carry its time (the game's day and night come from it)");
        if (c.ServerTime is { } sync)
        {
            var now = DateTime.UtcNow;
            var expected = ((now - ClockEpoch.UtcDateTime).TotalSeconds % DayLength + DayLength) % DayLength;
            var got = ((sync.Time + (now - sync.At).TotalSeconds) % DayLength + DayLength) % DayLength;
            var apart = Math.Min(Math.Abs(expected - got), DayLength - Math.Abs(expected - got));
            Check(apart < 3, $"the server time is the real clock's point in the 7,347 s game day, so the hour carries on across restarts " +
                             $"({got:0} s into the day, expected {expected:0} s)");
            Check(sync.Time < DayLength + 3600, $"the server time stays small (below one game day plus the time it has been up: {sync.Time:0} s)");
        }

        // ---- a data record the game's own files lack --------------------------------------------------------------
        // The real 0.4.11 Lugian session (2026-11-28 00:28:58) asked for LIGHTINFO 0x5177FFFC and finished drawing
        // after the error reply. Before 0.4.11 the unanswered request prevented the scene from completing.
        // The answer is "not available" (CLIDAT_ERROR_EVENT 0x10036: the same type and id, then the error), as AC2RE's server does.
        const uint DataRequest = 0x10034, DataError = 0x10036, Type = 0x40000059, Record = 0x5177FFFC;
        var capturedLightingRequest = Convert.FromHexString("3400010059000040FCFF7751");
        Check(ReplayClient.Words(DataRequest, Type, Record).AsSpan().SequenceEqual(capturedLightingRequest),
            "the LIGHTINFO request matches the real 2002 Lugian session's type and record");
        bool Answered(uint type, uint record) => c.Inbox.Any(p => p.Length >= 16 && BitConverter.ToUInt32(p, 0) == DataError &&
            BitConverter.ToUInt32(p, 4) == type && BitConverter.ToUInt32(p, 8) == record && BitConverter.ToUInt32(p, 12) == 1);
        c.SendMessage(capturedLightingRequest, AC2RE.Definitions.NetQueue.DATABASE);
        Check(c.WaitFor(() => Answered(Type, Record), 3), "the Lugian LIGHTINFO request is answered 'not available', naming the same type and record");
        c.SendMessage(ReplayClient.Words(DataRequest, Type, Record), AC2RE.Definitions.NetQueue.DATABASE);
        c.SendMessage(ReplayClient.Words(DataRequest, 0x40000002, 0x1F00ABCD), AC2RE.Definitions.NetQueue.DATABASE);
        Check(c.WaitFor(() => Answered(0x40000002, 0x1F00ABCD), 3) &&
              c.Inbox.Count(p => p.Length >= 16 && BitConverter.ToUInt32(p, 0) == DataError && BitConverter.ToUInt32(p, 8) == Record) == 2,
            "every request is answered, a repeated one too (only the log mentions each record once)");
        c.Drain();
        List<string> Reports() => Wire.Chats(c.Inbox).Where(t => t.StartsWith("[movement check]")).ToList();

        c.Script(Wire.SayRequest, Wire.Text("@movecheck"));
        Check(c.WaitFor(() => Wire.Chats(c.Inbox).Any(t => t.StartsWith("Movement check reports on.") && t.Contains("are refused")), 3),
            "@movecheck turns the reports on and says such moves are refused");
        c.Drain();

        // Walking: 0.5 m every quarter second, 2 m/s, for 3 s.
        for (var i = 1; i <= 12; i++) { c.SendPosition(StartCell, StartX - 0.5f * i, StartY, StartZ); c.Collect(0.25); }
        c.Collect(0.5);
        Check(Reports().Count == 0, "walking is not reported");
        const float WalkedX = StartX - 6f;

        // A jump the client makes by itself: about 140 m at once, in the same landblock.
        var before = (c.TeleportStamp, c.ForceStamp);
        c.SendPosition(StartCell, StartX - 100f, StartY + 100f, StartZ);
        Check(c.WaitFor(() => Reports().Count == 1, 3), "a 140 m jump made at once is reported: " + string.Join(" | ", Reports()));
        Check(Reports().FirstOrDefault()?.Contains("put back") == true, "...and refused: the player is told they were put back");
        byte[]? putBack = null;
        Check(c.WaitFor(() => (putBack = c.Inbox.LastOrDefault(p => p.Length >= 56 && BitConverter.ToUInt32(p, 0) == 0x10086 &&
                                   BitConverter.ToUInt64(p, 4) == id.id)) is not null, 3) &&
              (c.TeleportStamp, c.ForceStamp) != before,
            "the server sends the game a forced move with new stamps");
        if (putBack is not null)
        {
            // [opcode][id 8][instance 2][2][time 8][cell][x][y][z][motion][4][stamps]
            var x = BitConverter.ToSingle(putBack, 28); var y = BitConverter.ToSingle(putBack, 32);
            Check(BitConverter.ToUInt32(putBack, 24) == StartCell && Math.Abs(x - WalkedX) < 0.01f && Math.Abs(y - StartY) < 0.01f,
                $"...back to the last accepted position, where the walk ended ({x:0.0}, {y:0.0}; expected {WalkedX:0.0}, {StartY:0.0})");
        }
        c.Drain();
        // The game still reports from where it jumped until it takes the forced move: those reports carry the old stamps.
        c.SendPosition(StartCell, StartX - 100.5f, StartY + 100f, StartZ, before.TeleportStamp, before.ForceStamp); c.Collect(0.6);
        Check(Reports().Count == 0, "reports still sent from the jumped-to place (old stamps) are ignored, not refused again");
        c.SendPosition(StartCell, WalkedX - 0.5f, StartY, StartZ); c.Collect(0.6);
        Check(Reports().Count == 0, "the next ordinary step from where it was put back is not reported");
        c.SendPosition(StartCell, StartX - 100f, StartY + 100f, StartZ); c.Collect(0.6);
        Check(Reports().Count == 1, "jumping again at once is refused again (the refused move gave nothing back)");
        c.Drain();
        c.SendPosition(StartCell, WalkedX - 1f, StartY, StartZ); c.Collect(0.6);

        // A move the server makes (the developer travel command @start, back to the starting place 7 m away).
        c.Drain();
        var stamps = (c.TeleportStamp, c.ForceStamp);
        c.Script(Wire.SayRequest, Wire.Text("@start"));
        Check(c.WaitFor(() => (c.TeleportStamp, c.ForceStamp) != stamps, 4), "the server moves the character back to the start (its movement stamp advances)");
        c.Collect(0.3);
        c.SendPosition(StartCell, StartX, StartY, StartZ); c.Collect(0.3);
        c.SendPosition(StartCell, StartX + 0.5f, StartY, StartZ); c.Collect(1.0);
        Check(Reports().Count == 0, "the server's own move is not taken for the player's speed");

        c.Drain();
        c.Script(Wire.SayRequest, Wire.Text("@movecheck"));
        Check(c.WaitFor(() => Wire.Chats(c.Inbox).Any(t => t.StartsWith("Movement check reports off.") && t.Contains("2 move(s) faster than")), 3),
            "@movecheck again turns the reports off and counts exactly the two refused moves: " + string.Join(" | ", Wire.Chats(c.Inbox)));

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
