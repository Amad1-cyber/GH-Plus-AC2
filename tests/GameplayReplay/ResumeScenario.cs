// SPDX-License-Identifier: AGPL-3.0-only
namespace GameplayReplay;

/// <summary>
/// A game that outlives a dropped connection (Networking grade 3, 2 December 2026, your "fix networking ... Connection to the next grade"): the
/// bridge's WebSocket is cut under a game that is in the world, the player's bridge joins again, and the same game session goes on, with no new
/// login. Run through a host bridge (tests/Run-TunnelTest.ps1 cuts the sockets with "drop-sessions" on the host bridge's input when this prints
/// READY-FOR-DROP).
/// </summary>
internal static class ResumeScenario
{
    public static int Run(int port)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        using var c = new ReplayClient(port);
        var login = c.Connect();
        Check(login is null, "login" + (login is null ? "" : $": {login}"));
        if (login is not null) return 1;
        var id = c.CreateCharacter("Resumer");
        Check(id.id != 0 && c.EnterWorld(id), "a character is made and enters the world");
        c.SceneRenderingComplete();
        c.Collect(1);

        // A chat command the server always answers, so each answer shows the game is in touch with its session.
        bool Answered(double within)
        {
            c.Drain();
            c.Script(Wire.SayRequest, Wire.Text("@help"));
            return c.WaitFor(() => Wire.Chats(c.Inbox).Any(), within);
        }
        Check(Answered(5), "the server answers before the connection is cut");
        Console.WriteLine("READY-FOR-DROP");
        Console.Out.Flush();

        // The harness cuts the WebSocket now. The game keeps asking for fifteen seconds: its player's bridge joins again by itself and the host gives it the game's
        // old connection back, so the game is answered throughout (it may not even notice) or after a short silence, and never needs a new login.
        var began = DateTime.UtcNow; var unanswered = 0; var longest = 0.0; DateTime? gapFrom = null; DateTime? lastAnswer = null;
        while ((DateTime.UtcNow - began).TotalSeconds < 15)
        {
            if (Answered(1.5))
            {
                lastAnswer = DateTime.UtcNow;
                if (gapFrom is { } g) { longest = Math.Max(longest, (DateTime.UtcNow - g).TotalSeconds); gapFrom = null; }
            }
            else { unanswered++; gapFrom ??= DateTime.UtcNow; }
        }
        Console.WriteLine($"      {unanswered} question(s) went unanswered meanwhile{(longest > 0 ? $" (the longest silence {longest:0.0} s)" : "")}");
        Check(lastAnswer is { } last && (DateTime.UtcNow - last).TotalSeconds < 4 && longest < 20,
            "the same game session is answered after the cut, with no new login");
        Check(Answered(5) && Answered(5), "and it stays in touch afterwards");
        c.LeaveWorld(); c.Collect(1);
        c.DeleteCharacter(id);
        return failures;
    }
}
