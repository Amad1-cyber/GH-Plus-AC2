namespace GameplayReplay;

/// <summary>
/// The live world (0.4.28, your "add all of this as soon as possible"): Kingsland's monthly content updates and community
/// events (<c>server\content\updates.json</c>). The test server runs with <c>--live-now "2026-12-05 12:00"</c>: update 1
/// (The Hollow Crowns) has arrived and update 2 has not, and the Double Experience Weekend is on. Entering the world says
/// both; <c>@update</c> lists what update 1 brought (camps, dungeons, quests, equipment) and when update 2 comes;
/// <c>@events</c> shows the weekend on now and the Crown Hunt to come; and a kill is worth twice the experience, and says so.
/// </summary>
internal static class LiveWorldScenario
{
    public static int Run(int port, string? dataPath = null)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        using var c = new ReplayClient(port);
        var error = c.Connect();
        Check(error is null, "login and the character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return failures + 1;
        var id = c.CreateCharacter("Livewatcher");
        Check(id.id != 0 && c.EnterWorld(id), "a character is created and enters the world");
        if (id.id == 0) return failures + 1;
        c.SceneRenderingComplete(); c.Collect(1.5);
        void Say(string text) => c.Script(Wire.SayRequest, Wire.Text(text));
        List<string> Chats() => Wire.Chats(c.Inbox).ToList();
        bool Told(string start) => Chats().Any(t => t.StartsWith(start, StringComparison.Ordinal));
        bool Mentions(string part) => Chats().Any(t => t.Contains(part, StringComparison.Ordinal));
        string First(string part) => Chats().FirstOrDefault(t => t.Contains(part, StringComparison.Ordinal)) ?? "(nothing)";

        // Entering: the update in force and the event on now.
        Check(Told("Kingsland update 1: The Hollow Crowns."), $"entering the world names the update in force ({First("Kingsland update")})");
        Check(Told("On now: Double Experience Weekend (2x experience from kills)"), $"and the community event on now ({First("On now:")})");

        // @update: what update 1 brought, and the next one's date.
        c.Drain(); Say("@update");
        c.WaitFor(() => Told("The next update"), 4);
        Check(Told("Kingsland update 1: The Hollow Crowns (since 28 Nov 2026)."), "@update names the update and its date");
        Check(Mentions("Cutter Beetle") && Mentions("75 m south of Arwic"), $"its new creature camps ({First("New creatures:")})");
        Check(Mentions("New dungeons: the Sunken Cellars, through its portal in the portal halls; the Hovel, through its portal in the portal halls; and ") && Mentions(" more restored (@dungeons)."), "its new dungeons");
        Check(Mentions("Beetles at the Door, from Teltawa") && Mentions("Into the Sunken Cellars, from Teltawa"), "its new quests");
        Check(Mentions("Hard Leather Boots at Harald the Trader (40 gold)") && Mentions("Broadsword from Thornling Rogues"), $"its new equipment ({First("New equipment:")})");
        // 4 December 2026 (your "Creatures hit 25% softer"): a creature of a player's own level won the real game's fights.
        Check(Mentions("Balancing: creatures' damage x0.75."), $"update 1 makes creatures strike a quarter softer ({First("Balancing:")})");
        Check(Told("The next update, Embers in the Deep, arrives on 28 Dec 2026."), "and when the next update arrives");
        Check(!Mentions("Ember Vaults"), "update 2's content has not arrived before its date");

        // @events: on now and coming.
        c.Drain(); Say("@events");
        c.WaitFor(() => Told("Coming:"), 4);
        Check(Told("On now: Double Experience Weekend (2x experience from kills),"), "@events: the weekend is on now");
        Check(Told("Coming: The Crown Hunt, Sat 12 Dec 20:00 to Sat 12 Dec 21:30 (2x loot from corpses, a boss walks near Arwic)."),
            $"and the Crown Hunt is coming ({First("Coming: The Crown Hunt")})");

        // A kill during the weekend: twice the experience, and the message says why.
        c.Drain(); Say($"@xp {MODAC2.Server.PlayerProgression.ForNumber(8).Experience}"); c.WaitFor(() => Told("You reached level"), 3);
        c.Collect(10.5); // the arrival protection ends; then the creature can be fought
        c.Drain(); Say("@hunt");
        Check(c.WaitFor(() => Told("Hunting grounds:"), 4), "@hunt finds an easy creature");
        var at = Wire.PositionsOf(c.Inbox, id.id).LastOrDefault();
        c.Collect(1.5);
        var shown = c.Transcript.Where(m => m.Length > 80 && BitConverter.ToUInt32(m, 0) == Wire.CreateObject && BitConverter.ToUInt64(m, 4) >> 48 == 0x8140)
            .Select(Wire.Description).OfType<Wire.Described>().Select(d => (Id: d.Id, Cell: d.Cell, X: d.X, Y: d.Y))
            .Where(o => o.Cell >> 16 == at.Cell >> 16).OrderBy(o => (o.X - at.X) * (o.X - at.X) + (o.Y - at.Y) * (o.Y - at.Y)).ToList();
        ulong target = 0;
        foreach (var candidate in shown.Take(6))
        {
            c.Drain(); c.Script(Wire.SelectRequest, Wire.Identity(candidate.Id));
            // (Health on Kingsland's curve since 0.4.59: the game's 10 to 120 at the hunting grounds' levels are 1 to 13.)
            if (c.WaitFor(() => Wire.Selections(c.Inbox).Any(s => s.Id == candidate.Id && s.Health > 0 && s.Maximum is >= 1 and <= 13), 1)) { target = candidate.Id; break; }
        }
        Check(target != 0, "the creature beside the character can be selected");
        if (target != 0)
        {
            c.Drain();
            c.Script(Wire.EnterCombatRequest, Wire.Identity(target));
            var defeated = c.WaitFor(() => Told("You defeated "), 60);
            var said = Chats().FirstOrDefault(t => t.StartsWith("You defeated ", StringComparison.Ordinal)) ?? "";
            Check(defeated, $"the character defeats it ({said})");
            Check(said.Contains("experience (2x: Double Experience Weekend)", StringComparison.Ordinal), "and the kill is worth twice the experience, which the message says");
            c.Script(Wire.LeaveCombatRequest, []); c.Collect(1.2);
        }

        // World objectives (0.4.52): update 1's Beetle Tide, sixty Cutter Beetles defeated by anyone across Kingsland, told at each
        // quarter and when met, kept beside the saved characters. @objective add N (a development aid) stands in for the kills.
        c.Drain(); Say("@objectives");
        Check(c.WaitFor(() => Told("The Beetle Tide:"), 3), $"@objectives lists update 1's world objective ({First("The Beetle Tide")})");
        var progress = System.Text.RegularExpressions.Regex.Match(First("The Beetle Tide:"), @"The Beetle Tide: (\d+) of 60 Cutter Beetles defeated");
        Check(progress.Success, "with its count of sixty");
        var counted = progress.Success ? int.Parse(progress.Groups[1].Value) : 0;
        if (progress.Success && counted < 15)
        {
            c.Drain(); Say($"@objective add {15 - counted}");
            Check(c.WaitFor(() => Told("World objective, The Beetle Tide: 15 of 60 Cutter Beetles defeated across Kingsland."), 3),
                "a quarter of the way, everyone is told");
            c.Drain(); Say("@objective add 45");
            Check(c.WaitFor(() => Told("World objective complete: The Beetle Tide! Livewatcher struck down the last Cutter Beetle."), 3),
                $"when it is met, everyone is told who struck the last blow ({First("World objective complete")})");
            Check(Mentions("Every kill earns 1.25x experience until"), "and that every kill now earns a quarter more experience");
            c.Drain(); Say("@objectives");
            Check(c.WaitFor(() => Told("The Beetle Tide: complete (round 1; the last blow by Livewatcher)."), 3) && Mentions("It begins again on"),
                $"@objectives then says it is met, by whom, and when it begins again ({First("The Beetle Tide")})");
            c.Drain(); Say("@objective add 1");
            Check(c.WaitFor(() => Told("No world objective is open."), 3), "a met objective counts no more");
            if (dataPath is not null)
            {
                var saved = Path.Combine(Path.GetDirectoryName(dataPath)!, "world-objectives.json");
                var text = File.Exists(saved) ? File.ReadAllText(saved) : "";
                Check(text.Contains("\"The Beetle Tide\"") && text.Contains("\"Count\": 60") && text.Contains("\"LastBlow\": \"Livewatcher\""),
                    "the count and the last blow are kept in world-objectives.json beside the saved characters");
            }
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
