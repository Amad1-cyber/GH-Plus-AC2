using MODAC2;
using MODAC2.Online;

// Checks the join-link format and the reading of cloudflared's output. No network, no Cloudflare.
var failures = 0;
void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }

// Tokens
var tokens = Enumerable.Range(0, 200).Select(_ => TunnelLink.NewToken()).ToList();
Check(tokens.All(TunnelLink.IsValidToken), "generated tokens are valid (32 characters of letters, digits, - and _)");
Check(tokens.Distinct().Count() == tokens.Count, "200 generated tokens are all different");
Check(!TunnelLink.IsValidToken(null) && !TunnelLink.IsValidToken("") && !TunnelLink.IsValidToken("short") &&
      !TunnelLink.IsValidToken(new string('a', 65)) && !TunnelLink.IsValidToken("has space has space 123") &&
      !TunnelLink.IsValidToken("has/slash/has/slash/123") && !TunnelLink.IsValidToken("has.dot.has.dot.has.dot"),
    "tokens that are short, long or hold other characters are refused");

// Links
var token = TunnelLink.NewToken();
var link = TunnelLink.Build("https://random-words-here.trycloudflare.com", token);
Check(link == $"wss://random-words-here.trycloudflare.com/b#{token}", $"a tunnel address becomes a join link: {link}");
Check(TunnelLink.TryParse(link, out var endpoint, out var parsed) && endpoint.ToString() == "wss://random-words-here.trycloudflare.com/b" && parsed == token,
    "the join link reads back to its address and token");
Check(TunnelLink.TryParse("  " + link + "\r\n", out _, out _), "spaces and a line break around a pasted link are ignored");
Check(TunnelLink.TryParse(link.Replace("wss://", "https://"), out var viaHttps, out _) && viaHttps.Scheme == "wss", "an https:// version of the link is accepted");
Check(TunnelLink.Build("http://127.0.0.1:29500", token) == $"ws://127.0.0.1:29500/b#{token}" &&
      TunnelLink.TryParse($"ws://127.0.0.1:29500/b#{token}", out var local, out _) && local.Port == 29500 && local.Scheme == "ws",
    "a local test address keeps its port");
Check(!TunnelLink.TryParse(null, out _, out _) && !TunnelLink.TryParse("", out _, out _) && !TunnelLink.TryParse("not a link", out _, out _),
    "nothing, empty text and plain words are not links");
Check(!TunnelLink.TryParse("wss://example.trycloudflare.com/b", out _, out _), "a link without a token is refused");
Check(!TunnelLink.TryParse("wss://example.trycloudflare.com/b#short", out _, out _), "a link with a short token is refused");
Check(!TunnelLink.TryParse($"ftp://example.trycloudflare.com/b#{token}", out _, out _), "a link with another scheme is refused");
Check(!TunnelLink.TryParse($"wss://example.trycloudflare.com/elsewhere#{token}", out _, out _), "a link to another path is refused");
Check(TunnelLink.TryParse($"wss://example.trycloudflare.com#{token}", out var rootEndpoint, out _) && rootEndpoint.AbsolutePath == "/b",
    "a link with no path is taken to mean the bridge path");
try { TunnelLink.Build("ftp://x", token); Check(false, "building from a non-web address throws"); }
catch (ArgumentException) { Check(true, "building from a non-web address throws"); }
try { TunnelLink.Build("https://x.trycloudflare.com", "short"); Check(false, "building with a bad token throws"); }
catch (ArgumentException) { Check(true, "building with a bad token throws"); }

// cloudflared's output, as it prints it
string[] banner =
[
    "2026-11-27T12:00:00Z INF Thank you for trying Cloudflare Tunnel. Doing so, without a Cloudflare account, is a quick way to experiment and try it out.",
    "2026-11-27T12:00:01Z INF Requesting new quick Tunnel on trycloudflare.com...",
    "2026-11-27T12:00:02Z INF +--------------------------------------------------------------------------------------------+",
    "2026-11-27T12:00:02Z INF |  Your quick Tunnel has been created! Visit it at (it may take some time to be reachable):  |",
    "2026-11-27T12:00:02Z INF |  https://Random-Words-Here.trycloudflare.com                                               |",
    "2026-11-27T12:00:02Z INF +--------------------------------------------------------------------------------------------+",
];
var found = banner.Select(TunnelLink.FindQuickTunnelUrl).Where(u => u is not null).ToList();
Check(found.Count == 1 && found[0] == "https://random-words-here.trycloudflare.com",
    "the address is found on exactly one line of the banner, in lower case");
Check(TunnelLink.FindQuickTunnelUrl("2026-11-27T12:00:03Z ERR failed to request quick Tunnel: Post \"https://api.trycloudflare.com/tunnel\": dial tcp: lookup api.trycloudflare.com: no such host") is null,
    "the address-handing service named in an error line is not taken for a tunnel");
Check(TunnelLink.FindQuickTunnelUrl("2026-11-27T12:00:03Z ERR see https://api.trycloudflare.com and then https://my-tunnel.trycloudflare.com") == "https://my-tunnel.trycloudflare.com",
    "a real tunnel address on the same line as the service is still found");
Check(TunnelLink.FindQuickTunnelUrl("visit https://example.com/trycloudflare.com") is null && TunnelLink.FindQuickTunnelUrl("http://x.trycloudflare.com") is null,
    "other addresses, and plain http, are not taken for a tunnel");

// ---- The Kingsland world copy -------------------------------------------------------------------------------------
// Small stand-ins for the game's data files; the real copy is the same code with bigger files.
{
    var root = Path.Combine(Path.GetTempPath(), "modac2-worldcopy-" + Guid.NewGuid().ToString("N")[..8]);
    var game = Path.Combine(root, "game"); var copy = Path.Combine(root, "world");
    Directory.CreateDirectory(game);
    var random = new Random(7);
    byte[] Bytes(int n) { var b = new byte[n]; random.NextBytes(b); return b; }
    File.WriteAllBytes(Path.Combine(game, "portal.dat"), Bytes(5 << 20));       // several 1 MB blocks, so a copy can be cut short
    File.WriteAllBytes(Path.Combine(game, "cell_1.dat"), Bytes(2_500_000));
    File.WriteAllBytes(Path.Combine(game, "local_English.dat"), Bytes(700_001));
    File.WriteAllBytes(Path.Combine(game, "cell_2.dat"), Bytes(4_321));
    File.WriteAllBytes(Path.Combine(game, "local_Korean.dat"), Bytes(1_000));    // not a file the server reads
    File.WriteAllBytes(Path.Combine(game, "ac2client.exe"), Bytes(1_000));
    var messages = new List<string>();
    try
    {
        Check(!WorldCopy.IsComplete(game, copy) && WorldCopy.Resolve(game, copy) == game, "before it is made, the world copy is not complete and the server would read the game folder");
        Check(WorldCopy.Size(game) == (5 << 20) + 2_500_000 + 700_001 + 4_321, "the size to copy counts the data files the server reads and the small cell file, and nothing else");
        Check(WorldCopy.Install(game, copy, messages.Add) == 4, "making the copy copies the four data files");
        Check(new[] { "portal.dat", "cell_1.dat", "local_English.dat", "cell_2.dat" }.All(n => File.ReadAllBytes(Path.Combine(copy, n)).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(game, n)))),
            "every copied file is identical to the original, byte for byte");
        Check(!File.Exists(Path.Combine(copy, "local_Korean.dat")) && !File.Exists(Path.Combine(copy, "ac2client.exe")), "the other languages and the client program are not copied");
        Check(Directory.GetFiles(copy, "*.part").Length == 0, "no temporary file is left behind");
        Check(messages.Any(m => m.Contains("portal.dat")) && messages[^1].StartsWith("Copied 4"), "progress is reported file by file and ends with a summary");
        Check(WorldCopy.IsComplete(game, copy) && WorldCopy.Resolve(game, copy) == copy, "the finished copy is complete, and the server reads it instead of the game folder");

        // A second run does nothing.
        var stamp = File.GetLastWriteTimeUtc(Path.Combine(copy, "portal.dat"));
        Thread.Sleep(30);
        Check(WorldCopy.Install(game, copy) == 0 && File.GetLastWriteTimeUtc(Path.Combine(copy, "portal.dat")) == stamp, "making it again copies nothing and leaves the files alone");

        // A damaged copy is noticed and repaired.
        using (var cut = new FileStream(Path.Combine(copy, "cell_1.dat"), FileMode.Open)) cut.SetLength(1_000_000);
        Check(!WorldCopy.IsComplete(game, copy) && WorldCopy.Resolve(game, copy) == game, "a file that is shorter than the original makes the copy incomplete, so the server falls back to the game folder");
        Check(WorldCopy.Install(game, copy) == 1 && WorldCopy.IsComplete(game, copy), "making it again repairs just that file");
        File.Delete(Path.Combine(copy, "local_English.dat"));
        Check(!WorldCopy.IsComplete(game, copy) && WorldCopy.Install(game, copy) == 1 && WorldCopy.IsComplete(game, copy), "a missing file is copied again too");
        File.WriteAllBytes(Path.Combine(copy, "portal.dat.part"), Bytes(10));  // what an interrupted run leaves
        Check(WorldCopy.IsComplete(game, copy), "a leftover temporary file does not make a complete copy incomplete");

        // Cancelling in the middle of a file leaves no short file under the real name and no temporary file.
        var copy2 = Path.Combine(root, "world2");
        using (var cancel = new CancellationTokenSource())
        {
            var seen = 0;
            try
            {
                WorldCopy.Install(game, copy2, m => { if (++seen == 2) cancel.Cancel(); }, cancel.Token);
                Check(false, "cancelling stops the copy");
            }
            catch (OperationCanceledException) { Check(true, "cancelling stops the copy"); }
        }
        Check(!WorldCopy.IsComplete(game, copy2) && Directory.GetFiles(copy2, "*.part").Length == 0, "a cancelled copy is not complete and leaves no temporary file");
        Check(File.Exists(Path.Combine(copy2, "portal.dat")) && !File.Exists(Path.Combine(copy2, "cell_1.dat")),
            "the file that was being copied when it was cancelled is not there under its real name (a file that is there is a whole one)");
        Check(WorldCopy.Install(game, copy2) >= 1 && WorldCopy.IsComplete(game, copy2), "after a cancel, making the copy again finishes it");

        // Things that must be refused.
        try { WorldCopy.Install(game, game + "\\"); Check(false, "copying the game folder onto itself is refused"); }
        catch (ArgumentException) { Check(true, "copying the game folder onto itself is refused"); }
        var bare = Path.Combine(root, "bare"); Directory.CreateDirectory(bare);
        File.WriteAllBytes(Path.Combine(bare, "portal.dat"), Bytes(10));
        var target = Path.Combine(root, "world3");
        try { WorldCopy.Install(bare, target); Check(false, "a game folder without a needed file is refused"); }
        catch (FileNotFoundException ex) { Check(ex.Message.Contains("cell_1.dat"), "a game folder without a needed file is refused, naming the file"); }
        Check(!Directory.Exists(target) && !WorldCopy.IsComplete(bare, target), "a refused copy creates nothing");
        Check(!WorldCopy.IsComplete(Path.Combine(root, "nowhere"), copy) && !WorldCopy.IsComplete(game, Path.Combine(root, "nowhere")), "folders that do not exist are never complete");
        Check(WorldCopy.WorldName == "Kingsland" && Path.GetFileName(WorldCopy.DefaultDirectory) == "Kingsland" &&
              WorldCopy.DefaultDirectory.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), StringComparison.OrdinalIgnoreCase),
            "the world is named Kingsland and its copy lives in the user's local data, not in the program folder");
    }
    finally { try { Directory.Delete(root, true); } catch (IOException) { } }
}

// ---- Backups of the saved characters ------------------------------------------------------------------------------
{
    var root = Path.Combine(Path.GetTempPath(), "modac2-backups-" + Guid.NewGuid().ToString("N")[..8]);
    Directory.CreateDirectory(root);
    var data = Path.Combine(root, "characters.json");
    var t0 = new DateTime(2026, 11, 27, 22, 0, 0);
    try
    {
        var (ok0, none) = MODAC2.Server.CharacterBackups.Make(data, t0);
        Check(ok0 && none.StartsWith("No saved characters") && !Directory.Exists(MODAC2.Server.CharacterBackups.FolderFor(data)),
            "with no saved characters yet, nothing is backed up and no folder is made");
        File.WriteAllText(data, "[{\"Name\":\"Hero\"}]");
        var (ok1, first) = MODAC2.Server.CharacterBackups.Make(data, t0);
        var list = MODAC2.Server.CharacterBackups.List(data);
        Check(ok1 && list.Count == 1 && File.ReadAllText(list[0]) == File.ReadAllText(data) && Path.GetFileName(list[0]) == "characters-20261127-220000.json",
            $"the first backup is an exact copy, named for its time, in a backups folder next to the file ({first})");
        var (ok2, same) = MODAC2.Server.CharacterBackups.Make(data, t0.AddMinutes(30));
        Check(ok2 && same.Contains("unchanged") && MODAC2.Server.CharacterBackups.List(data).Count == 1, "an unchanged file is not copied again");
        File.WriteAllText(data, "[{\"Name\":\"Hero\",\"Level\":2}]");
        MODAC2.Server.CharacterBackups.Make(data, t0);   // the same second as the first copy: must not overwrite it
        list = MODAC2.Server.CharacterBackups.List(data);
        Check(list.Count == 2 && File.ReadAllText(list[0]) == "[{\"Name\":\"Hero\"}]" && File.ReadAllText(list[1]).Contains("Level"),
            "a changed file gets a new copy, and a copy made in the same second does not overwrite the earlier one");
        for (var i = 1; i <= 25; i++)
        {
            File.WriteAllText(data, $"[{{\"Name\":\"Hero\",\"Level\":{i + 2}}}]");
            MODAC2.Server.CharacterBackups.Make(data, t0.AddHours(i));
        }
        list = MODAC2.Server.CharacterBackups.List(data);
        Check(list.Count == MODAC2.Server.CharacterBackups.Keep && File.ReadAllText(list[^1]).Contains("\"Level\":27") && File.ReadAllText(list[0]).Contains("\"Level\":8"),
            $"only the newest {MODAC2.Server.CharacterBackups.Keep} copies are kept, oldest removed first ({list.Count} kept)");
        Check(Directory.GetFiles(MODAC2.Server.CharacterBackups.FolderFor(data), "*.part").Length == 0, "no temporary file is left behind");
        using (File.Open(data, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var (okLocked, locked) = MODAC2.Server.CharacterBackups.Make(data, t0.AddDays(2));
            Check(!okLocked && locked.StartsWith("Could not back up"), "a file that cannot be read is reported, not thrown");
        }
        Check(MODAC2.Server.CharacterBackups.List(data).Count == MODAC2.Server.CharacterBackups.Keep, "and a failed backup changes nothing");
    }
    finally { try { Directory.Delete(root, true); } catch (IOException) { } }
}

// ---- Movement checks ------------------------------------------------------------------------------------------------
{
    const uint Arwic = 0x75B90031, East = 0x76B90001, Dungeon = 0x75B90105, OtherDungeon = 0x01D90123;
    var t = new MODAC2.Server.MovementTracker();
    t.Reset(Arwic, 50, 50, 0);
    var reports = 0;
    for (var i = 1; i <= 50; i++) if (t.Report(Arwic, 50 + 0.5f * i, 50, i * 0.1f) is not null) reports++;   // 5 m/s for 5 s
    Check(reports == 0 && Math.Abs(t.Fastest - 5f) < 0.6f, $"running at 5 m/s is never reported, and its speed is measured ({t.Fastest:0.0} m/s)");
    Check(t.Report(Arwic, 75, 50, 5.2f) is null, "falling (no ground distance) is not reported");
    var jump = t.Report(Arwic, 75, 350 - 160, 5.3f);
    Check(jump is { } j && j.Distance > 130 && j.Speed > MODAC2.Server.MovementTracker.MaxSpeed && t.Reported == 1,
        $"a 140 m jump in a tenth of a second is reported ({jump?.Distance:0} m, {jump?.Speed:0} m/s)");
    Check(t.Report(Arwic, 75, 190, 5.31f) is not null, "a reported jump does not silently advance the accepted position");
    t.Accept(Arwic, 75, 190, 5.3f); // the running server is still in measure-only mode
    Check(t.Report(Arwic, 75.5f, 190, 5.4f) is null && t.Report(Arwic, 76, 190, 6.5f) is null, "the next ordinary step after explicitly accepting a jump is not reported");
    Check(t.Report(Arwic, 76 + 24, 190, 6.6f) is null, "a burst of 24 m (a lag spike) is below the reporting distance");
    t.Reset(Arwic, 20, 20, 40);
    Check(t.Report(Arwic, 70, 20, 50) is null && t.Reported == 2,
        "running on while the reports stall for 10 s, then 50 m at once (5 m/s), is not reported: the speed is over the whole gap");
    t.Reset(Arwic, 159, 10, 10);
    Check(t.Report(East, 1, 10, 10.5f) is null && MODAC2.Server.MovementTracker.Ground(Arwic, 159, 10, East, 1, 10) is { } across && Math.Abs(across - 2) < 0.01f,
        "walking over a landblock edge outdoors is measured as the 2 m it is");
    Check(MODAC2.Server.MovementTracker.Ground(Dungeon, 10, 10, Dungeon + 1, 13, 14) is { } inside && Math.Abs(inside - 5) < 0.01f,
        "two rooms of the same dungeon are measured (indoor positions share their landblock)");
    Check(MODAC2.Server.MovementTracker.Ground(Arwic, 10, 10, OtherDungeon, 10, 10) is null, "a move into another landblock's dungeon cannot be measured...");
    t.Reset(Arwic, 10, 10, 20);
    Check(t.Report(OtherDungeon, 10, 10, 20.1f) is null && t.Report(OtherDungeon, 12, 10, 20.2f) is null, "...so it is not reported, and measuring restarts there");
    t.Reset(Arwic, 10, 10, 30);
    t.Reset(East, 100, 100, 30.05f);   // a portal, recall or resurrection the server made
    Check(t.Report(East, 100.5f, 100, 30.1f) is null, "after a move the server made, the first report at the destination is not reported");
    Check(t.Report(Arwic, float.NaN, 10, 31) is null && t.Report(Arwic, 10, float.PositiveInfinity, 31) is null, "a position that is not a number is ignored");
    var fresh = new MODAC2.Server.MovementTracker();
    Check(fresh.Report(Arwic, 10, 10, 1) is null && fresh.Report(Arwic, 11, 10, 1.1f) is null, "the first report of a stay only starts the measurement");

    // Refusing (the server's default): the allowance fills at 25 m/s, holds 2 s of it, and may be overdrawn by 25 m.
    var hops = new MODAC2.Server.MovementTracker();
    hops.Reset(Arwic, 10, 10, 0);
    float hx = 10; var refusedHops = 0;
    for (var i = 1; i <= 20; i++) { if (hops.Report(Arwic, hx + 20, 10, i * 0.1f) is null) hx += 20; else refusedHops++; }
    Check(refusedHops > 0 && hx - 10 <= 25 * 2f + 25,
        $"20 m hops ten times a second get no further than 25 m/s plus 25 m allows ({hx - 10:0} m in 2 s, {refusedHops} hops refused)");
    var bank = new MODAC2.Server.MovementTracker();
    bank.Reset(Arwic, 10, 10, 0);
    Check(bank.Report(Arwic, 10, 10, 10) is null && bank.Report(Arwic, 110, 10, 10.1f) is not null,
        "standing still for 10 s does not save up for a 100 m jump");
    Check(bank.Report(Arwic, 110, 10, 10.2f) is not null && bank.Report(Arwic, 11, 10, 10.3f) is null,
        "a refused move is not paid for and does not move the accepted position: trying again is refused, a step from the old place is not");
    var burst = new MODAC2.Server.MovementTracker();
    burst.Reset(Arwic, 10, 10, 0);
    for (var i = 1; i <= 4; i++) burst.Report(Arwic, 10 + 1.75f * i, 10, i * 0.25f);   // running at 7 m/s
    var held = 0;
    for (var i = 5; i <= 24; i++) if (burst.Report(Arwic, 10 + 1.75f * i, 10, 6f + i * 0.002f) is not null) held++;   // 5 s held up, then 35 m at once
    Check(held == 0, $"positions the network held up for 5 s of running, arriving at once, all pass ({held} refused)");
}

// ---- The world clock (day and night carry on across restarts) -----------------------------------------------------------
{
    var epoch = MODAC2.Server.WorldClock.Epoch;
    const double Day = MODAC2.Server.WorldClock.DayLength;
    Check(Day == 7347 && MODAC2.Server.WorldClock.StartAt(epoch) == 0 && Math.Abs(MODAC2.Server.WorldClock.StartAt(epoch.AddSeconds(Day + 100)) - 100) < 0.001,
        "a server starts its time at how far the real clock is into the 7,347-second game day");
    var start = new DateTimeOffset(2026, 11, 28, 8, 0, 0, TimeSpan.Zero);
    var first = MODAC2.Server.WorldClock.StartAt(start) + 5000;            // a server up for 5000 s
    var second = MODAC2.Server.WorldClock.StartAt(start.AddSeconds(3600)) + 1400;   // one restarted an hour in, at the same moment
    Check(Math.Abs(MODAC2.Server.WorldClock.DayFraction(first) - MODAC2.Server.WorldClock.DayFraction(second)) < 1e-9,
        "a restarted server shows the same hour as one that kept running");
    Check(MODAC2.Server.WorldClock.StartAt(start) is >= 0 and < Day && MODAC2.Server.WorldClock.StartAt(epoch.AddSeconds(-50)) is var before && Math.Abs(before - (Day - 50)) < 0.001,
        "the starting time stays below one game day (as small as before), also for dates before the counting date");
    Check(MODAC2.Server.WorldClock.Describe(Day / 2) == "12:00 of the world's day (122 real minutes long)", "the log names the hour on a 24-hour face");
}

// ---- Kingsland's armour rule and the species an item's own text names ------------------------------------------------
{
    var shipped = MODAC2.Server.ArmourRule.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "combat.json")), out var problem);
    Check(problem is null && shipped.ByName.Count >= 10 && shipped.Default == 3, $"the shipped combat.json reads whole ({shipped.ByName.Count} words, default {shipped.Default})");
    Check(shipped.Of("Enameled Mail Gauntlets") == 10 && shipped.Of("Hard Leather Boots") == 5 && shipped.Of("Banded Leather Helm") == 5 &&
          shipped.Of("Brocaded Boots") == 3, "a piece's armour is the first word of the table in its name, else the default");
    Check(MODAC2.Server.ArmourRule.Reduce(10, 0) == 10 && MODAC2.Server.ArmourRule.Reduce(10, 5) == 9 && MODAC2.Server.ArmourRule.Reduce(10, 100) == 5 &&
          MODAC2.Server.ArmourRule.Reduce(1, 50) == 1 && MODAC2.Server.ArmourRule.Reduce(0, 50) == 0,
        "a blow does damage x 100 / (100 + armour), rounded down, never less than 1 (and nothing stays nothing)");
    Check(MODAC2.Server.ArmourRule.Percent(5) == 95 && MODAC2.Server.ArmourRule.Percent(0) == 100, "the share that gets through, for the examine panel");
    Check(shipped.ShieldOf("Fortress Shield") == 12 && shipped.ShieldOf("Hide Buckler") == 4 && shipped.ShieldOf("Kite Shield") == 8 &&
          shipped.ShieldOf("Targe") == 5 && shipped.ShieldOf("Rusty Sword") is null && shipped.ShieldOf("Shadow Totem") is null,
        "a shield's armour comes from the shield table (the 2002 Fortress Shield, Hide Buckler, Kite Shield, Targe); other items are not shields");
    var broken = MODAC2.Server.ArmourRule.Parse("""{ "armour": { "default": 2, "byName": [["iron", 9], ["bad"], ["", 3]] } }""", out var why);
    Check(why is not null && broken.Default == 2 && broken.Of("Iron Helm") == 9 && broken.Of("Cloth Hat") == 2,
        "a bad entry is reported and skipped; the rest of the table is used");
    Check(MODAC2.Server.ItemSpecies.UsableBy("Magic weapon usable by Humans and Lugians.").SequenceEqual(["Human", "Lugian"]) &&
          MODAC2.Server.ItemSpecies.UsableBy("Missile weapon usable by Lugians. May be used by itself or with another hammer.").SequenceEqual(["Lugian"]) &&
          MODAC2.Server.ItemSpecies.UsableBy("Melee weapon usable by any race.").Length == 0 && MODAC2.Server.ItemSpecies.UsableBy("A fine blade.").Length == 0,
        "the species come from the description's \"usable by\" (the 2002 texts of the Scepter, the Chuck and the Shortsword)");
    Check(MODAC2.Server.ItemSpecies.Plural(["Human", "Lugian", "Tumerok"]) == "Humans, Lugians and Tumeroks" && MODAC2.Server.ItemSpecies.Plural(["Lugian"]) == "Lugians",
        "the species are named in plain English");
}

// ---- Passwords for the online bridge (the SCRAM-style proof and accounts.json) ---------------------------------------
{
    const int Fast = 1000; // the real check uses AccountPasswords.Iterations; fewer keep this test quick
    var salt = Enumerable.Range(1, 16).Select(i => (byte)i).ToArray();
    var nonce = Enumerable.Range(40, 16).Select(i => (byte)i).ToArray();
    var stored = MODAC2.Server.AccountPasswords.StoredKeyOf(MODAC2.Server.AccountPasswords.ClientKey("correct horse", salt, Fast));
    var proof = MODAC2.Server.AccountPasswords.Proof("correct horse", salt, Fast, "Friend", nonce);
    Check(MODAC2.Server.AccountPasswords.Verify(stored, "friend", nonce, proof), "the right password proves itself (account names compared without case)");
    Check(!MODAC2.Server.AccountPasswords.Verify(stored, "friend", nonce, MODAC2.Server.AccountPasswords.Proof("wrong horse", salt, Fast, "friend", nonce)),
        "a wrong password does not");
    var otherNonce = nonce.Select(b => (byte)(b ^ 0x5A)).ToArray();
    Check(!MODAC2.Server.AccountPasswords.Verify(stored, "friend", otherNonce, proof), "a proof seen once cannot be replayed for a new challenge");
    Check(!MODAC2.Server.AccountPasswords.Verify(stored, "other", nonce, proof), "a proof is bound to its account");
    Check(!proof.AsSpan().SequenceEqual(MODAC2.Server.AccountPasswords.ClientKey("correct horse", salt, Fast)) && !stored.AsSpan().SequenceEqual(proof),
        "neither the stored key nor the proof is the key itself");

    var root = Path.Combine(Path.GetTempPath(), "linktests-accounts-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    try
    {
        var store = new MODAC2.Server.AccountPasswords(Path.Combine(root, "accounts.json"));
        Check(store.Find("Friend") is null, "an account nobody has chosen a password for has no entry");
        Check(store.Claim("Friend", salt, Fast, stored, _ => true, DateTimeOffset.Now) && store.Find("FRIEND") is { HasPassword: true },
            "a new player's password is stored (only its salt and stored key)");
        Check(!store.Claim("friend", salt, Fast, stored, _ => true, DateTimeOffset.Now), "an account with a password cannot be claimed again");
        Check(!File.ReadAllText(store.FilePath).Contains("correct horse"), "the file never holds the password");
        Check(store.Reset("Friend", DateTimeOffset.Now) && store.Find("friend") is { HasPassword: false, Allowed: true },
            "the host's password reset removes it and lets the next player choose one");
        Check(!store.Claim("Closed", salt, Fast, stored, e => e is { Allowed: true }, DateTimeOffset.Now), "an account the rules do not open cannot be claimed");
        File.WriteAllText(store.FilePath, "{ damaged");
        var failedClosed = false;
        try { store.Find("friend"); } catch (InvalidDataException) { failedClosed = true; }
        Check(failedClosed && File.ReadAllText(store.FilePath) == "{ damaged", "a damaged file is an error, never an empty list, and is left alone");

        var bans = new MODAC2.Server.BanList(Path.Combine(root, "bans.json"));
        Check(bans.Find("Pest") is null && bans.Change("Pest", new() { Since = DateTimeOffset.Now, Reason = "spam" }) && bans.Find("pest")?.Reason == "spam",
            "a ban is kept with its reason (names without case)");
        Check(bans.Change("pest", null) && bans.Find("Pest") is null, "unban removes it");

// Admins in game chat (0.4.29): only an admin account, and only from this PC (the host's game or the bridge, which checks the
// password); a LAN player connecting directly could name any account.
Check(MODAC2.Server.AdminRule.MayActAsHost(true, System.Net.IPAddress.Loopback) && MODAC2.Server.AdminRule.MayActAsHost(true, System.Net.IPAddress.IPv6Loopback) &&
      !MODAC2.Server.AdminRule.MayActAsHost(true, System.Net.IPAddress.Parse("192.168.1.20")) && !MODAC2.Server.AdminRule.MayActAsHost(false, System.Net.IPAddress.Loopback),
    "the host's commands in chat: an admin from this PC only, never from the LAN, never a non-admin");

// Kingsland's PvP rules (0.4.30, content/pvp.json): towns are safe zones; the rule decides who may fight where.
{
    var arwic = new MODAC2.Server.WorldEventsContent.Town("Arwic", 0x75B90031, 131.13f, 13.54f, 126.6f);
    string RulesFile(string rule)
    {
        var path = Path.Combine(root, $"pvp-{rule}.json");
        File.WriteAllText(path, "{\"rule\":\"" + rule + "\",\"safeZones\":[{\"town\":\"Arwic\",\"metres\":120}]," +
                                "\"conflictZones\":[{\"name\":\"the Field\",\"town\":\"Arwic\",\"distance\":450,\"toward\":\"north\",\"metres\":150,\"contested\":true}]}");
        return path;
    }
    var problems = new List<string>();
    MODAC2.Server.PvpRules Rules(string rule) => MODAC2.Server.PvpRules.Load(RulesFile(rule), [arwic], problems.Add);
    var kingdoms = Rules("kingdoms");
    var field = kingdoms.ConflictZones.FirstOrDefault();
    var (outsideCell, outsideX, outsideY) = MODAC2.Server.OutdoorGrid.Offset(arwic.Cell, arwic.X, arwic.Y, 1000, 0);
    (string, string, uint, float, float) Town(string name, string kingdom) => (name, kingdom, arwic.Cell, arwic.X, arwic.Y);
    (string, string, uint, float, float) Field(string name, string kingdom) => (name, kingdom, field!.Cell, field.X, field.Y);
    (string, string, uint, float, float) Outside(string name, string kingdom) => (name, kingdom, outsideCell, outsideX, outsideY);
    Check(problems.Count == 0 && field is { Contested: true } && kingdoms.SafeZones.Count == 1 &&
          MathF.Abs(MODAC2.Server.NpcLifeContent.Apart(field.Cell, field.X, field.Y, arwic.Cell, arwic.X, arwic.Y) - 450) < 0.5f,
        "pvp.json reads: Arwic's safe zone and a contested conflict zone 450 m north of it");
    if (field is not null)
    {
        Check(kingdoms.WhyNot(Town("A", "Shadow"), Town("B", "Dominion"))?.Contains("safe zone") == true &&
              Rules("full").WhyNot(Town("A", ""), Town("B", "")) is not null, "a town is a safe zone whatever the rule");
        Check(kingdoms.WhyNot(Field("A", "Shadow"), Field("B", "Dominion")) is null &&
              kingdoms.WhyNot(Field("A", "Shadow"), Field("B", "Shadow")) is not null &&
              kingdoms.WhyNot(Field("A", ""), Field("B", "Dominion")) is not null &&
              kingdoms.WhyNot(Field("A", "Shadow"), Field("B", "")) is not null &&
              kingdoms.WhyNot(Outside("A", "Shadow"), Outside("B", "Dominion")) is not null,
            "kingdoms: different kingdoms fight in a conflict zone; not one kingdom, not the unpledged, not outside it");
        var free = Rules("free");
        Check(free.WhyNot(Field("A", ""), Field("B", "")) is null && free.WhyNot(Outside("A", ""), Outside("B", "")) is not null,
            "free: anyone fights anyone inside a conflict zone, nobody outside it");
        var full = Rules("full");
        Check(full.WhyNot(Outside("A", ""), Outside("B", "")) is null && full.WhyNot(Field("A", ""), Field("B", "")) is null,
            "full: anyone fights anyone anywhere outside the safe zones");
        Check(Rules("duels").WhyNot(Field("A", "Shadow"), Field("B", "Dominion"))?.Contains("duels") == true,
            "duels: no fight between players but agreed duels");
    }
}
        File.WriteAllText(bans.FilePath, "not json");
        Check(bans.Read() is null && !bans.Change("x", null) && File.ReadAllText(bans.FilePath) == "not json", "a damaged ban list is reported and never overwritten");
    }
    finally { try { Directory.Delete(root, true); } catch (IOException) { } }
}

// ---- Outdoor cells: creatures walking across cell lines and landblock edges -------------------------------------------
{
    // Positions from the real 2002 session logs, as (cell, x, y).
    foreach (var (cell, x, y) in new (uint, float, float)[] { (0x8EB80021, 93.2f, 4.3f), (0x75BA0008, 16.1f, 146.7f), (0x74BB0039, 151.7f, 8.4f), (0x75B90031, 131.1f, 13.5f) })
        Check(MODAC2.Server.OutdoorGrid.CellAt(cell >> 16, x, y) == cell, $"cell 0x{cell:X8} is where the real game reported ({x}, {y})");
    var g = MODAC2.Server.OutdoorGrid.Step(0x75B90031, 139f, 13f, 120f, 0x75B90039, 150f, 13f, 130f, 2f);
    Check(g is { } a && a.Cell == 0x75B90039 && Math.Abs(a.X - 141f) < 0.001f && Math.Abs(a.Z - 121.818f) < 0.01f,
        $"a 2 m step over a 20 m cell line ends in the next cell, with the height moved in proportion (0x{g?.Cell:X8}, x {g?.X:0.###}, z {g?.Z:0.###})");
    var e = MODAC2.Server.OutdoorGrid.Step(0x75B90039, 159f, 13f, 0f, 0x76B90001, 3f, 13f, 0f, 2f);
    Check(e is { } b && b.Cell == 0x76B90001 && Math.Abs(b.X - 1f) < 0.001f, $"a step over a landblock edge ends in the next landblock (0x{e?.Cell:X8}, x {e?.X:0.###})");
    var w = MODAC2.Server.OutdoorGrid.Step(0x76B90001, 1f, 1f, 0f, 0x75B80040, 159f, 159f, 0f, 3f);
    Check(w is { } c && c.Cell == 0x75B80040 && c.X > 157 && c.Y > 157, $"and back over a landblock corner, westward and southward (0x{w?.Cell:X8})");
    Check(MODAC2.Server.OutdoorGrid.Step(0x75B90031, 130f, 10f, 0f, 0x75B90031, 130.02f, 10f, 0f, 2f) is null, "already there: no step");
    Check(MODAC2.Server.OutdoorGrid.Step(0x75B90031, 130f, 10f, 0f, 0x75B90031, 131f, 10f, 0f, 5f) is { } s && Math.Abs(s.X - 131f) < 0.001f, "a step never overshoots its target");
    Check(MODAC2.Server.OutdoorGrid.Step(0x01D90123, 1f, 1f, 0f, 0x01D90123, 4f, 5f, 0f, 1f) is { } inRoom && inRoom.Cell == 0x01D90123,
        "indoors, a step inside one room stays in the room");
    // A dungeon's rooms share their landblock's frame (placements lie a median 21 m from their own room's origin).
    var far = MODAC2.Server.OutdoorGrid.Step(0x01D90123, 1f, 1f, 0f, 0x01D90124, 11f, 1f, 0f, 1f);
    Check(far is { } f1 && f1.Cell == 0x01D90123 && Math.Abs(f1.X - 2f) < 0.001f,
        $"underground, a step towards another room of the same dungeon keeps its own room while still far from the target (0x{far?.Cell:X8}, x {far?.X:0.###})");
    var near = MODAC2.Server.OutdoorGrid.Step(0x01D90123, 1f, 1f, 0f, 0x01D90124, 5f, 1f, 0f, 1f);
    Check(near is { } n1 && n1.Cell == 0x01D90124,
        $"and is in the target's room once it ends within {MODAC2.Server.OutdoorGrid.RoomReach} m of it (0x{near?.Cell:X8})");
    Check(MODAC2.Server.OutdoorGrid.Step(0x01D90123, 1f, 1f, 0f, 0x01DA0124, 4f, 5f, 0f, 1f) is null &&
          MODAC2.Server.OutdoorGrid.Step(0x75B90031, 1f, 1f, 0f, 0x01D90123, 4f, 5f, 0f, 1f) is null,
        "but there is no step into another dungeon, or between indoors and outdoors");
    Check(MODAC2.Server.OutdoorGrid.SameDungeon(0x01D90123, 0x01D90150) && !MODAC2.Server.OutdoorGrid.SameDungeon(0x01D90123, 0x01DA0123) &&
          !MODAC2.Server.OutdoorGrid.SameDungeon(0x01D90123, 0x01D90010),
        "two rooms are of the same dungeon only when both are indoors in one landblock");
    Check(MODAC2.Server.OutdoorGrid.Step(0x00000001, 1f, 1f, 0f, 0x00000001, -5f, 1f, 0f, 3f) is null, "nor off the edge of the world");
}

// ---- Vitae (the death penalty chosen for Kingsland: 5 points a death, at most 40, earned back with experience) -------
{
    var p = 0u;
    for (var death = 1; death <= 10; death++) p = MODAC2.Server.Vitae.AfterDeath(p);
    Check(MODAC2.Server.Vitae.AfterDeath(0) == 5 && MODAC2.Server.Vitae.AfterDeath(35) == 40 && p == 40,
        "each death costs 5 vitae points, and ten deaths stop at 40");
    Check(MODAC2.Server.Vitae.Cap(130, 0) == 130 && MODAC2.Server.Vitae.Cap(130, 5) == 123 && MODAC2.Server.Vitae.Cap(130, 40) == 78 &&
          MODAC2.Server.Vitae.Cap(100, 100) == 60 && MODAC2.Server.Vitae.Cap(1, 40) == 1,
        "a point is 1% off the maximum (130 at 95% is 123, at 60% is 78), never more than 40% off and never below 1");
    Check(MODAC2.Server.Vitae.PointCost(250) == 2 && MODAC2.Server.Vitae.PointCost(50) == 1 && MODAC2.Server.Vitae.PointCost(0) == 1,
        "a point costs 1% of the level's experience span, at least 1");
    var e = MODAC2.Server.Vitae.Earn(10, 0, 25, 10);
    Check(e == (8, 5ul, 2u), $"25 experience at 10 a point wins back 2 points and carries 5 towards the next ({e})");
    var e2 = MODAC2.Server.Vitae.Earn(8, 5, 5, 10);
    Check(e2 == (7, 0ul, 1u), $"the carried experience counts: 5 more completes a point ({e2})");
    var e3 = MODAC2.Server.Vitae.Earn(3, 0, 1000, 10);
    Check(e3 == (0, 0ul, 3u), $"experience past full vitae is not banked ({e3})");
    Check(MODAC2.Server.Vitae.Earn(0, 0, 500, 10) == (0, 0ul, 0u), "at full vitae nothing changes");
    Check(MODAC2.Server.Vitae.Percent(5) == "95%" && MODAC2.Server.Vitae.Percent(40) == "60%" && MODAC2.Server.Vitae.Percent(0) == "100%", "shown as a percentage");
}

// ---- Critical hits (chosen for Kingsland: 5%, or 15% for skills promising critical strikes; 1.5 times the damage) ----
{
    Check(MODAC2.Server.CriticalHits.Damage(10) == 15 && MODAC2.Server.CriticalHits.Damage(9) == 14 && MODAC2.Server.CriticalHits.Damage(1) == 2 &&
          MODAC2.Server.CriticalHits.Damage(28) == 42, "a critical hit does 1.5 times the damage, rounded half up, and always at least one more");
    Check(MODAC2.Server.CriticalHits.MentionsCriticalStrikes("A powerful melee attack that does devastating damage on critical strikes.") &&
          MODAC2.Server.CriticalHits.MentionsCriticalStrikes("A powerful projectile attack that has increased bonuses on critical strikes.") &&
          !MODAC2.Server.CriticalHits.MentionsCriticalStrikes("A basic melee attack."),
        "the three skills whose descriptions promise critical strikes are recognised from their own text");
    var random = new Random(2026);
    int Count(double chance) { var hits = 0; for (var i = 0; i < 200_000; i++) if (MODAC2.Server.CriticalHits.Roll(chance, random)) hits++; return hits; }
    var normal = Count(MODAC2.Server.CriticalHits.ChanceFor(false)); var skilled = Count(MODAC2.Server.CriticalHits.ChanceFor(true));
    Check(Math.Abs(normal / 200_000.0 - 0.05) < 0.003 && Math.Abs(skilled / 200_000.0 - 0.15) < 0.004,
        $"over 200,000 rolls, ordinary hits are critical {normal / 2000.0:0.00}% of the time and critical-strike skills {skilled / 2000.0:0.00}%");
}

// World events and the storyline (Kingsland's own content, server/content/events.json)
{
    var shippedPath = Path.Combine(AppContext.BaseDirectory, "events.json");
    var problems = new List<string>();
    var shipped = MODAC2.Server.WorldEventsContent.Parse(File.ReadAllText(shippedPath), problems.Add);
    Check(problems.Count == 0 && shipped.Towns.Select(t => t.Name).SequenceEqual(["Arwic", "the Lugian halls"]) &&
          shipped.Raids is { EveryMinutes: 120, Raiders: 5 } && shipped.Bosses is { EveryMinutes: 120, Title: "Dread" } &&
          shipped.Chapters.Count >= 1 && shipped.Chapters[0].Title == "The Hollow Crowns",
        "the shipped events file reads whole: two towns, raids and roaming bosses every 2 hours, and the first chapter" +
        (problems.Count > 0 ? $" ({string.Join("; ", problems)})" : ""));
    var story = MODAC2.Server.WorldEventsContent.Parse("""
        { "towns": [ { "name": "Underground", "cell": "0x01D90123", "x": 1, "y": 1, "z": 1 }, { "name": "Arwic", "cell": "0x75B90031", "x": 131, "y": 13, "z": 126 } ],
          "chapters": [ { "starts": "2027-01-01", "title": "Second", "text": "Two." }, { "starts": "2026-12-01", "title": "First", "text": "One." },
                        { "starts": "someday", "title": "Broken", "text": "No date." } ] }
        """, problems.Add);
    Check(story.Towns.Count == 1 && story.Towns[0].Name == "Arwic" && story.Chapters.Count == 2 && problems.Count == 2,
        $"a town in a dungeon and a chapter without a date are left out, and each is reported ({problems.Count} reported)");
    Check(story.Current(new DateOnly(2026, 11, 30)) is null && story.Current(new DateOnly(2026, 12, 1))?.Title == "First" &&
          story.Current(new DateOnly(2026, 12, 31))?.Title == "First" && story.Current(new DateOnly(2027, 3, 1))?.Title == "Second" &&
          story.Current(new DateOnly(2027, 3, 1))?.Number == 2 && story.Next(new DateOnly(2026, 12, 15))?.Title == "Second",
        "the chapter in force is the latest one whose date has come (in date order, whatever the file's order), and the next is known");
    Check(MODAC2.Server.WorldEventsContent.Roughly(0, 1000, "Arwic") == "about 1.0 km north of Arwic" &&
          MODAC2.Server.WorldEventsContent.Roughly(707, 707, "Arwic") == "about 1.0 km north-east of Arwic" &&
          MODAC2.Server.WorldEventsContent.Roughly(-480, 0, "Arwic") == "about 500 m west of Arwic" &&
          MODAC2.Server.WorldEventsContent.Roughly(0, -2600, "Arwic") == "about 2.6 km south of Arwic" &&
          MODAC2.Server.WorldEventsContent.Roughly(60, 40, "Arwic") == "near Arwic",
        "a roaming boss is announced with a rough distance and compass direction from the town (x east, y north)");
    Check(MODAC2.Server.WorldEventsContent.Plural("Drudge Robber") == "Drudge Robbers" &&
          MODAC2.Server.WorldEventsContent.Plural("Brave Crawlspace Vermin") == "Brave Crawlspace Vermin" &&
          MODAC2.Server.WorldEventsContent.Plural("Blood Fly") == "Blood Flies" && MODAC2.Server.WorldEventsContent.Plural("Swordsman") == "Swordsmen" &&
          MODAC2.Server.WorldEventsContent.Plural("Cutter Beetle") == "Cutter Beetles" && MODAC2.Server.WorldEventsContent.Plural("Grub Mass") == "Grub Masses",
        "raid announcements name the raiders in the plural");
}

// NPC life (Kingsland's own, server/content/npc-life.json): greetings, lines, shops, and the stand-in for a missing hunt creature
{
    var problems = new List<string>();
    var shipped = MODAC2.Server.NpcLifeContent.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "npc-life.json")), problems.Add);
    Check(problems.Count == 0 && shipped.Shops.Count == 11 && shipped.GreetingsFor("Arwic").Length > 0 && shipped.GreetingsFor("the Lugian halls").Length > 0 &&
          shipped.GreetingsFor("Somewhere else") == shipped.Greetings["anywhere"] && shipped.Prices["weapon"] == 40 && shipped.GiverNotReady.Length > 0,
        "the shipped npc-life file reads whole: greetings by town (and for anywhere else), 11 shops and their prices" +
        (problems.Count > 0 ? $" ({string.Join("; ", problems)})" : ""));
    Check(MODAC2.Server.NpcLifeContent.Fill("Well met, {player}. {npc} of {town}.", "Hero", "Sabine", "Arwic") == "Well met, Hero. Sabine of Arwic." &&
          MODAC2.Server.NpcLifeContent.Fill("In {town}.", "Hero", "Sabine", "") == "In these lands.",
        "a line's blanks are filled with the player, the NPC and the town (or \"these lands\")");
    var broken = MODAC2.Server.NpcLifeContent.Parse("""
        { "greetings": { "Arwic": [] }, "shops": [ { "vendor": "Nobody", "stock": [ "potions" ] }, { "vendor": "Ok", "stock": [ "jewelry", "item:0x47000FDC" ] } ],
          "prices": { "weapon": 0, "jewelry": 70 } }
        """, problems.Add);
    Check(broken.Shops.Count == 1 && broken.Shops[0].Stock.Length == 2 && !broken.Prices.ContainsKey("weapon") && broken.Prices["jewelry"] == 70 &&
          !broken.Greetings.ContainsKey("Arwic") && problems.Count == 3,
        $"empty greetings, a shop of unknown stock and a zero price are left out and reported ({problems.Count} reported)");
    // Stand-ins: within five levels of the hunt, the kind nearest the giver; else the closest in level.
    (uint, uint, uint, float, float)[] world =
    [
        (0x47000001, 50, 0x7CB90031, 10, 10),   // level 50, about 1 km east of the giver
        (0x47000002, 52, 0x75BA0031, 10, 10),   // level 52, 160 m north
        (0x47000003, 20, 0x75B90031, 140, 12),  // level 20, right beside the giver
        (0x47000004, 30, 0x75B90102, 0, 0),     // a dungeon room: never a stand-in
    ];
    var giver = (0x75B90031u, 131f, 13f);
    var stand = MODAC2.Server.NpcLifeContent.Substitute(55, giver, world);
    var low = MODAC2.Server.NpcLifeContent.Substitute(24, giver, world);
    Check(stand?.Entity == 0x47000002 && low?.Entity == 0x47000003 && MODAC2.Server.NpcLifeContent.Substitute(5, giver, world)?.Entity == 0x47000003 &&
          MODAC2.Server.NpcLifeContent.Substitute(55, giver, [(0x47000004u, 55u, 0x75B90102u, 0f, 0f)]) is null,
        "a hunt for missing creatures gets the nearest kind within five levels, else the closest in level, never one indoors");
}

// Sign-in limits per visitor address (0.4.38, "improve security on the app").
{
    var guard = new MODAC2.Server.AddressGuard();
    var t0 = new DateTime(2026, 11, 29, 1, 0, 0, DateTimeKind.Utc);
    for (var i = 0; i < MODAC2.Server.AddressGuard.MaxFailures - 1; i++) guard.Failed("203.0.113.7", t0.AddSeconds(i));
    Check(guard.Blocked("203.0.113.7", t0.AddSeconds(30)) is null, "nine failed sign-ins from one address do not block it yet");
    guard.Failed("203.0.113.7", t0.AddSeconds(40));
    Check(guard.Blocked("203.0.113.7", t0.AddSeconds(41)) == 15 && guard.Blocked("198.51.100.2", t0.AddSeconds(41)) is null,
        "the tenth within ten minutes blocks that address for 15 minutes, and no other");
    Check(guard.Blocked("203.0.113.7", t0.AddSeconds(40) + MODAC2.Server.AddressGuard.Block) is null, "the block ends after 15 minutes");
    var slow = new MODAC2.Server.AddressGuard();
    for (var i = 0; i < 30; i++) slow.Failed("198.51.100.9", t0.AddMinutes(i * 2));
    Check(slow.Blocked("198.51.100.9", t0.AddMinutes(61)) is null, "occasional failures spread over an hour never block (only ten within ten minutes do)");
    var claims = new MODAC2.Server.AddressGuard();
    for (var i = 0; i < MODAC2.Server.AddressGuard.MaxClaims; i++) { Check(claims.MayClaim("192.0.2.4", t0.AddMinutes(i)), $"new account {i + 1} from one address is allowed"); claims.Claimed("192.0.2.4", t0.AddMinutes(i)); }
    Check(!claims.MayClaim("192.0.2.4", t0.AddMinutes(10)) && claims.MayClaim("192.0.2.4", t0.AddMinutes(70)),
        "a sixth new account within the hour is refused, and allowed again once the hour has passed");
    Check(guard.Blocked(null, t0) is null && claims.MayClaim(null, t0.AddMinutes(10)) && claims.MayClaim("", t0.AddMinutes(10)),
        "a connection without Cloudflare's address is never limited here (it cannot lock everyone else out)");
    var many = new MODAC2.Server.AddressGuard();
    for (var i = 0; i < MODAC2.Server.AddressGuard.MaxAddresses + 500; i++) many.Failed($"10.0.{i / 256}.{i % 256}", t0.AddSeconds(i));
    Check(many.Count <= MODAC2.Server.AddressGuard.MaxAddresses && many.Count > 0,
        $"memory stays bounded: of {MODAC2.Server.AddressGuard.MaxAddresses + 500} addresses, {many.Count} are remembered");
}

Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
return failures;
