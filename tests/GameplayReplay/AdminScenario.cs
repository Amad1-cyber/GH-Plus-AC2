namespace GameplayReplay;

/// <summary>
/// Admins in game chat (0.4.29, your "Admin" account): an account in <c>admins.json</c> uses the host's commands from chat as
/// <c>@host COMMAND</c> and reads the answers there. The replay connects from this PC (loopback), as the online world's bridge
/// does, so the "from this PC only" rule lets it act once its account is an admin; before that it is refused.
/// </summary>
internal static class AdminScenario
{
    public static int Run(int port, string dataPath)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        var admins = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dataPath))!, "admins.json");
        if (File.Exists(admins)) File.Delete(admins);
        using var c = new ReplayClient(port);
        var error = c.Connect();
        Check(error is null, "login and the character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return failures + 1;
        var id = c.CreateCharacter("Overseer");
        Check(id.id != 0 && c.EnterWorld(id), "a character is created and enters the world");
        if (id.id == 0) return failures + 1;
        c.SceneRenderingComplete(); c.Collect(1.0);
        void Say(string text) => c.Script(Wire.SayRequest, Wire.Text(text));
        List<string> Chats() => Wire.Chats(c.Inbox).ToList();
        bool Told(string part) => Chats().Any(t => t.Contains(part, StringComparison.Ordinal));
        string First(string part) => Chats().FirstOrDefault(t => t.Contains(part, StringComparison.Ordinal)) ?? "(nothing)";

        c.Drain(); Say("@host players");
        Check(c.WaitFor(() => Told("Only an admin account can use the host's commands."), 3), "an account that is not an admin is refused");
        Check(!Told("character(s) online"), "and nothing of the host's answer reaches it");

        File.WriteAllText(admins, "[\"modactest\"]");
        c.Drain(); Say("@host players");
        Check(c.WaitFor(() => Told("1 character(s) online."), 3), $"once its account is in admins.json, @host players answers in chat ({First("online")})");
        Check(Told("Overseer, level 1"), "with the character's line");
        c.Drain(); Say("@host broadcast The realm is watched.");
        Check(c.WaitFor(() => Told("[Host] The realm is watched."), 3), "@host broadcast reaches everyone in the world");
        c.Drain(); Say("@host");
        Check(c.WaitFor(() => Told("Host commands:") && Told("Type them after @host."), 3), "@host alone lists the commands");
        c.Drain(); Say("@host stop");
        Check(c.WaitFor(() => Told("Stopping the server is for the host's PC only."), 3), "stopping the server is not offered in chat");
        c.Drain(); Say("@host admins");
        Check(c.WaitFor(() => Told("admin accounts: modactest."), 3), "@host admins lists the admin accounts");

        File.Delete(admins);
        c.Drain(); Say("@host players");
        Check(c.WaitFor(() => Told("Only an admin account can use the host's commands."), 3), "taken out of admins.json, it is refused again at once");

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
