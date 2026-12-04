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

        // GM mode (0.4.59, your "add to the Admin characters made, a "GM" mode, high hp/defense/gold"): the account became an
        // admin while playing, so its first @gm makes the character a Game Master: ten times the health (filled), 900 more armour,
        // a million gold. @gm off plays it like anyone else's and is saved; an admin's character enters the world in GM mode.
        uint Stat(IEnumerable<byte[]> messages, uint key) => Wire.VitalValues(messages).Where(v => v.Key == key).Select(v => v.Value).DefaultIfEmpty(0u).Last();
        c.Drain(); Say("@gm");
        Check(c.WaitFor(() => Told("GM mode is on:"), 3), $"made an admin, @gm makes the character a Game Master ({First("GM mode")})");
        c.Collect(0.3);
        Check(Stat(c.Inbox, 0x100) == 100 && Stat(c.Inbox, 0x107) == 100 && Stat(c.Inbox, 0x102) == 100,
            $"GM mode: ten times the level's health (100 against 10), and full (0x100 {Stat(c.Inbox, 0x100)}, 0x107 {Stat(c.Inbox, 0x107)}, health {Stat(c.Inbox, 0x102)})");
        Check(Stat(c.Inbox, 0xC1C) == 1_000_000, $"and a million gold ({Stat(c.Inbox, 0xC1C)})");
        c.Drain(); c.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(id.id));
        c.WaitFor(() => Wire.ExamineProfiles(c.Inbox).Any(), 3);
        var gm = Wire.ExamineProfiles(c.Inbox).FirstOrDefault();
        var profileText = gm.Texts ?? [];
        var armourLine = profileText.FirstOrDefault(t => t?.StartsWith("Armour ", StringComparison.Ordinal) == true) ?? "";
        var armour = System.Text.RegularExpressions.Regex.Match(armourLine, @"^Armour (\d+): creatures' blows do (\d+)% of their damage\.$");
        Check(gm.WellFormed && armour.Success && int.Parse(armour.Groups[1].Value) >= 900 && int.Parse(armour.Groups[2].Value) <= 10 &&
              profileText.Any(t => t?.StartsWith("GM mode: ", StringComparison.Ordinal) == true),
            $"examining yourself shows the GM armour and the mode ({armourLine})");
        c.Drain(); Say("@host players");
        Check(c.WaitFor(() => Told("Overseer, level 1 (GM)"), 3), "the host's list of players marks the Game Master");
        c.Drain(); Say("@gm off");
        Check(c.WaitFor(() => Told("GM mode is off:"), 3), "@gm off turns it off");
        c.Collect(0.3);
        Check(Stat(c.Inbox, 0x100) == 10 && Stat(c.Inbox, 0x107) == 10 && Stat(c.Inbox, 0x102) == 10,
            $"its health is the level's again ({Stat(c.Inbox, 0x102)} / {Stat(c.Inbox, 0x107)})");
        // @maxlevel is the Game Masters' (2 December 2026, "max level is only for the GM"): refused while GM mode is off, and nothing changes.
        c.Drain(); Say("@maxlevel");
        Check(c.WaitFor(() => Told("@maxlevel is only for a Game Master"), 3) && !Told("You reached level"), "@maxlevel is refused while GM mode is off");
        c.Drain(); c.LeaveWorld();
        Check(c.WaitFor(() => c.Has(0x10027), 3), "the character leaves the world");
        c.Collect(0.5);
        var mark = c.Transcript.Count;
        Check(c.EnterWorld(id), "and enters again");
        c.SceneRenderingComplete(); c.Collect(1.5);
        Check(Stat(c.Transcript.Skip(mark), 0x107) == 10 && !Wire.Chats(c.Transcript.Skip(mark)).Any(t => t.StartsWith("GM mode is on:", StringComparison.Ordinal)),
            $"switched off, GM mode stays off when it enters again ({Stat(c.Transcript.Skip(mark), 0x107)})");
        c.Drain(); Say("@gm on");
        Check(c.WaitFor(() => Told("GM mode is on:"), 3), "@gm on brings it back");
        c.Drain(); c.LeaveWorld();
        c.WaitFor(() => c.Has(0x10027), 3); c.Collect(0.5);
        mark = c.Transcript.Count;
        Check(c.EnterWorld(id), "the Game Master enters the world again");
        c.SceneRenderingComplete(); c.Collect(1.5);
        Check(Stat(c.Transcript.Skip(mark), 0x107) == 100 && Stat(c.Transcript.Skip(mark), 0x102) == 100 &&
              Wire.Chats(c.Transcript.Skip(mark)).Any(t => t.StartsWith("GM mode is on:", StringComparison.Ordinal)),
            $"and is in GM mode from the start, told so in chat ({Stat(c.Transcript.Skip(mark), 0x102)} / {Stat(c.Transcript.Skip(mark), 0x107)})");

        File.Delete(admins);
        c.Drain(); Say("@host players");
        Check(c.WaitFor(() => Told("Only an admin account can use the host's commands."), 3), "taken out of admins.json, it is refused again at once");
        c.Drain(); Say("@gm");
        Check(c.WaitFor(() => Told("Only the characters of an admin account have GM mode."), 3), "and @gm says GM mode is for admin accounts' characters");
        c.Collect(0.3);
        Check(Stat(c.Inbox, 0x107) == 10 && Stat(c.Inbox, 0x102) <= 10, $"it loses GM mode there ({Stat(c.Inbox, 0x102)} / {Stat(c.Inbox, 0x107)})");

        // The host's teleport by the map's coordinates (0.4.55, your "hover an area on the map and press T, it teleports the player
        // there"): refused until teleporters.json names the account ("account/*", every character of it); then @tp with the
        // coordinates the map shows lands on the ground there, and @tp where says it in the same terms.
        var teleporters = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dataPath))!, "teleporters.json");
        if (File.Exists(teleporters)) File.Delete(teleporters);
        c.Drain(); Say("@tp 30.5N 5.6W");
        Check(c.WaitFor(() => Told("Only the host's own character can teleport."), 3), "a character not in teleporters.json cannot teleport");
        File.WriteAllText(teleporters, "[\"modactest/*\"]");
        c.Drain(); Say("@tp 30.5N 5.6W");
        Check(c.WaitFor(() => Told("You teleport to 30.5N, 5.6W,"), 5), $"with its account in teleporters.json, @tp 30.5N 5.6W takes it there ({First("teleport")})");
        Check(Told("Ruins of Old Cragstone"), $"and says the named place nearest, from the game's own map notes ({First("teleport")})");
        c.Collect(1.0);
        var arrived = Wire.PositionsOf(c.Inbox, id.id).LastOrDefault();
        Check(arrived.Cell >> 16 == 0x78A6 && Math.Abs(arrived.X - 57.6) < 21 && Math.Abs(arrived.Y - 62) < 21,
            $"the game is told the new place: the Ruins of Old Cragstone's landblock 0x78A6 (0x{arrived.Cell:X8} {arrived.X:0.0},{arrived.Y:0.0})");
        c.Drain(); Say("@tp where");
        Check(c.WaitFor(() => Told("You are at 30.5N, 5.6W"), 3), $"@tp where gives the map's coordinates ({First("You are")})");

        // The Teleport window (0.4.59, your "a dialog window that pops up to enter where to go and save the location below it as it
        // goes places, indicating what place nearby is where it goes"): @tp alone lists the saved places with the named place
        // nearest each, and writes the window's request beside the saved characters, where the host's launcher opens it.
        var folder = Path.GetDirectoryName(Path.GetFullPath(dataPath))!;
        var request = Path.Combine(folder, "teleport-dialog.json"); if (File.Exists(request)) File.Delete(request);
        c.Drain(); Say("@tp home");
        c.WaitFor(() => Told("You teleport to your"), 5); c.Collect(1.0);
        c.Drain(); Say("@tp");
        Check(c.WaitFor(() => Told("1. ") && Told("2. 30.5N, 5.6W, at Ruins of Old Cragstone"), 3),
            $"@tp alone lists the saved places, the latest first, each with its nearest named place ({string.Join(" / ", Chats().Where(t => t.Length > 2 && char.IsDigit(t[0])))})");
        Check(File.Exists(request) && File.ReadAllText(request) is var asked && asked.Contains("\"account\":\"modactest\"") && asked.Contains("Ruins of Old Cragstone"),
            "and the Teleport window's request is written for the host's launcher, with the saved places");
        // The window's choice comes back as teleport-order.json and is carried out as the character's @tp.
        File.WriteAllText(Path.Combine(folder, "teleport-order.json"), "{\"account\":\"modactest\",\"character\":\"Overseer\",\"to\":\"30.5N 5.6W\"}");
        c.Drain();
        Check(c.WaitFor(() => Told("You teleport to 30.5N, 5.6W,"), 5) && !File.Exists(Path.Combine(folder, "teleport-order.json")),
            "a place chosen in the Teleport window takes the character there");
        c.Drain(); Say("@tp 2");
        Check(c.WaitFor(() => Told("You teleport to your"), 5), $"@tp 2 goes back to the second saved place ({First("teleport")})");
        c.Collect(1.0);
        c.Drain(); Say("@tp 150.0N 3.0E");
        Check(c.WaitFor(() => Told("outside the world"), 3), "coordinates beyond the world are refused");
        File.Delete(teleporters);
        c.Drain(); Say("@tp where");
        Check(c.WaitFor(() => Told("Only the host's own character can teleport."), 3), "taken out of teleporters.json, it is refused again at once");

        // @maxlevel for a Game Master: the account is an admin again, GM mode on, and the level table's last level is reached at once.
        File.WriteAllText(admins, "[\"modactest\"]");
        c.Drain(); Say("@gm on");
        Check(c.WaitFor(() => Told("GM mode is on:"), 3), "an admin again, @gm on turns GM mode on");
        var lastLevel = MODAC2.Server.PlayerProgression.Last;
        c.Drain(); Say("@maxlevel");
        Check(c.WaitFor(() => Told($"GM mode: you are level {lastLevel.Number}, the maximum."), 5) && Told($"You reached level {lastLevel.Number}!"),
            $"@maxlevel brings a Game Master to level {lastLevel.Number} ({First("level")})");
        c.Collect(0.5);
        Check(Stat(c.Inbox, 0x107) >= lastLevel.Health && Wire.VitalValues(c.Inbox).Any(v => v.Key == 0x12C), "with that level's health and experience sent to the game");
        c.Drain(); Say("@maxlevel");
        Check(c.WaitFor(() => Told("at the maximum level"), 3) && !Told("You reached level"), "and saying it again changes nothing");
        File.Delete(admins);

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
