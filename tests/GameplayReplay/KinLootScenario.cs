namespace GameplayReplay;

/// <summary>
/// Loot by kin (0.4.27, Kingsland's rule; your report "creatures have no loot"): 2,968 of the world's 6,413 creatures are of a kind
/// the captures never saw drop anything, so they dropped nothing. Now they drop from their kin's table. A character goes to such
/// a creature (<c>@hunt kin</c>), defeats it, and finds loot on its corpse, which opens in the loot window.
/// </summary>
internal static class KinLootScenario
{
    public static int Run(int port)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        using var c = new ReplayClient(port);
        var error = c.Connect();
        Check(error is null, "login and the character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return failures + 1;
        var id = c.CreateCharacter("Kinseeker");
        Check(id.id != 0 && c.EnterWorld(id), "a character is created and enters the world");
        if (id.id == 0) return failures + 1;
        c.SceneRenderingComplete(); c.Collect(1.0);
        void Say(string text) => c.Script(Wire.SayRequest, Wire.Text(text));
        List<string> Chats() => Wire.Chats(c.Inbox).ToList();

        c.Drain(); Say($"@xp {MODAC2.Server.PlayerProgression.ForNumber(8).Experience}"); c.WaitFor(() => Chats().Any(t => t.StartsWith("You reached level")), 3);

        // ---- Kingsland's treasure (0.4.34): every drawable weapon, armour and jewel in eight grades, on top of the tables ----
        c.Collect(0.5); c.Drain(); Say("@treasure 30 3");
        var given = c.WaitFor(() => Chats().Any(t => t.Contains("(treasure grade ")), 3) ? Chats().First(t => t.Contains("(treasure grade ")) : "";
        Check(System.Text.RegularExpressions.Regex.IsMatch(given, @"^You are given Superior .+ \(treasure grade 3, entity 0x47[0-9A-F]{6};"),
            $"a treasure in a grade carries the grade in its name ({given})");
        var pack = Wire.CreatedIds(c.Inbox, 0x8180).LastOrDefault();
        if (pack != 0)
        {
            c.Drain(); c.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(pack));
            c.WaitFor(() => Wire.ExamineProfiles(c.Inbox).Any(), 3);
            var lines = Wire.ExamineProfiles(c.Inbox).FirstOrDefault().Texts ?? [];
            Check(lines.Any(t => t is not null && t.StartsWith("Treasure grade: Superior, +3 ")), $"examining it names its grade and bonus ({string.Join(" | ", lines.Skip(1).Take(6))})");
        }
        else Check(false, "the treasure is in the pack");
        c.Drain(); Say("@treasure always 2");
        Check(c.WaitFor(() => Chats().Any(t => t.StartsWith("Treasure: every kill")), 3), "a test can make every kill drop treasure (in grade 2, Fine)");

        c.Collect(10.5); // the arrival protection ends; then the creature can be fought
        c.Drain(); Say("@hunt kin");
        Check(c.WaitFor(() => Chats().Any(t => t.StartsWith("Hunting grounds:")), 4), "@hunt kin finds an easy creature of a kind with no loot table of its own");
        var moved = System.Diagnostics.Stopwatch.StartNew(); // world objects can be used 5 s after a server-made move
        // The creature it stands next to: the nearest one the server has shown.
        var at = Wire.PositionsOf(c.Inbox, id.id).LastOrDefault();
        c.Collect(1.5);
        var shown = c.Transcript.Where(m => m.Length > 80 && BitConverter.ToUInt32(m, 0) == Wire.CreateObject && BitConverter.ToUInt64(m, 4) >> 48 == 0x8140)
            .Select(Wire.Description).OfType<Wire.Described>().Select(d => (Id: d.Id, Cell: d.Cell, X: d.X, Y: d.Y))
            .Where(o => o.Cell >> 16 == at.Cell >> 16).OrderBy(o => (o.X - at.X) * (o.X - at.X) + (o.Y - at.Y) * (o.Y - at.Y)).ToList();
        ulong target = 0;
        foreach (var candidate in shown.Take(6))
        {
            c.Drain(); c.Script(Wire.SelectRequest, Wire.Identity(candidate.Id));
            if (c.WaitFor(() => Wire.Selections(c.Inbox).Any(s => s.Id == candidate.Id && s.Health > 0 && s.Maximum is >= 2 and <= 7 /* the game's 20 to 60 on Kingsland's curve */), 1)) { target = candidate.Id; break; }
        }
        Check(target != 0, "the creature beside the character can be selected");
        if (target != 0)
        {
            c.Drain();
            c.Script(Wire.EnterCombatRequest, Wire.Identity(target));
            var defeated = c.WaitFor(() => Chats().Any(t => t.StartsWith("You defeated ")), 60);
            var said = Chats().FirstOrDefault(t => t.StartsWith("You defeated ")) ?? "";
            Check(defeated, $"the character defeats it ({said})");
            Check(said.Contains("found loot on its corpse"), "and finds loot on its corpse, from its kin's table");
            c.Script(Wire.LeaveCombatRequest, []); c.Collect(1.2);
            c.ApproachLastReport(target); // where it fell (it may have fled first)
            if (moved.Elapsed.TotalSeconds < 5.3) c.Collect(5.3 - moved.Elapsed.TotalSeconds); // a quick kill: past @hunt's 5 s
            c.Drain();
            c.Script(Wire.UseRequest, Wire.UseObject(target, id.id));
            var opened = c.WaitFor(() => Wire.Calls(c.Inbox).Any(x => x.Function == Wire.OpenedLootCall), 4);
            var listed = opened ? Wire.TryReadOpenedLoot(Wire.Calls(c.Inbox).First(x => x.Function == Wire.OpenedLootCall).Args, out _) : null;
            var count = listed is { } window ? window.Items.Count : 0;
            Check(count > 0, $"using the corpse opens the loot window with {count} item(s)");
            // Taking everything puts the Fine treasure in the pack with its grade's name, and examining it says the grade.
            c.Collect(1.2); c.Drain();
            c.Script(Wire.TakeAllRequest, Wire.TakeAll(target, id.id));
            c.Collect(2.0);
            c.Drain(); Say("@items");
            c.WaitFor(() => Chats().Any(t => t.Contains("Fine ")), 3);
            var listedItems = string.Join(" | ", Chats());
            Check(Chats().Any(t => t.Contains("Fine ")), $"the corpse held a Fine treasure, now in the pack ({(listedItems.Length > 200 ? listedItems[..200] : listedItems)})");
        }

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
