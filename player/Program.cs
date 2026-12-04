using System.Windows.Forms;
using MODAC2.Online;

namespace MODAC2.Player;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--selftest") return SelfTest.Run(args[1..]);
        if (args.Length > 0 && args[0] == "--update") return Updater.Run(args[1..]);
        if (args.Length > 0 && args[0] == "--messenger-test") return MessengerTest.Run(args[1..]);
        if (args.Length > 0 && args[0] == "--grade7") return Grade7.Run(args[1..]);
        if (args.Length > 1 && args[0] == "--update-copy") return Grade7.RunUpdateCopy(args[1..]);
        if (args.Length >= 2 && args[0] == "--snapshot-patches") return SnapshotPatches(args[1]);
        if (args.Length >= 2 && args[0] == "--snapshot-messenger")
        {
            try { return SnapshotForm(args[1], MessengerForm.Sample); }
            catch (Exception ex) { File.WriteAllText(args[1] + ".err", ex.ToString()); return 1; }
        }
        if (args.Length >= 2 && args[0] == "--snapshot")
            return Snapshot(args[1], args.Length >= 3 && !args[2].StartsWith("--", StringComparison.Ordinal) ? args[2] : null, args.Contains("--connecting"), args.Contains("--change-password"));
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string? Arg(string name)
        {
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        // --world LINK: a world on this PC instead of www.mod-ac2.net, for the host's own tests (other addresses are ignored).
        // --data DIR: the sign-in (and the updates' downloads) kept in DIR instead of %LOCALAPPDATA%\MOD-AC2S Player, for tests.
        // --no-update: no check for a newer Player. --updated PID: started by an update, in place of the Player whose process was PID.
        var data = Arg("--data");
        int? updatedFrom = int.TryParse(Arg("--updated"), out var previous) ? previous : null;
        // --press-update: the Update button pressed once the window is shown (for the tests; the new Player is not told to press it again).
        // --press-grade7 SOURCE [--grade7-output DIR]: the Grade 7 button pressed once the window is shown, on the game at SOURCE and without its question (for the tests).
        var again = new List<string>(); // what a restart after an update passes on: all but the last --updated
        for (var i = 0; i < args.Length; i++)
            if (args[i] is "--updated" or "--press-grade7" or "--grade7-output") i++;
            else if (args[i] != "--press-update") again.Add(args[i]);
        Application.Run(new PlayerForm(data is null ? null : new PlayerVault(data), Arg("--world"),
            autoUpdate: Updater.Enabled && !args.Contains("--no-update"), updatedFrom: updatedFrom, restartArgs: [.. again], pressUpdate: args.Contains("--press-update"),
            pressGrade7: Arg("--press-grade7"), grade7Output: Arg("--grade7-output"),
            // The "What's new" window (PatchNotes.cs): on a player's own start only; the tests start the Player with --data, or press a button, or ask for no notes.
            showPatchNotes: data is null && !args.Contains("--press-update") && Arg("--press-grade7") is null && !args.Contains("--no-notes")));
        return 0;
    }

    /// <summary>A window drawn to a PNG off screen (for checking its layout).</summary>
    private static int SnapshotForm(string png, Func<Form> make)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using (var dialog = make())
        {
            dialog.StartPosition = FormStartPosition.Manual; dialog.Location = new System.Drawing.Point(-3000, -3000);
            dialog.Show();
            Application.DoEvents();
            using var bitmap = new System.Drawing.Bitmap(dialog.Width, dialog.Height);
            dialog.DrawToBitmap(bitmap, new System.Drawing.Rectangle(0, 0, dialog.Width, dialog.Height));
            bitmap.Save(png, System.Drawing.Imaging.ImageFormat.Png);
            dialog.Close();
        }
        return 0;
    }

    /// <summary>The "What's new" window of the notes beside the program, drawn to a PNG (for checking its layout).</summary>
    private static int SnapshotPatches(string png)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using var dialog = PlayerForm.PatchNotesSample();
        dialog.StartPosition = FormStartPosition.Manual; dialog.Location = new System.Drawing.Point(-3000, -3000);
        dialog.Show();
        Application.DoEvents();
        using var bitmap = new System.Drawing.Bitmap(dialog.Width, dialog.Height);
        dialog.DrawToBitmap(bitmap, new System.Drawing.Rectangle(0, 0, dialog.Width, dialog.Height));
        bitmap.Save(png, System.Drawing.Imaging.ImageFormat.Png);
        dialog.Close();
        return 0;
    }

    /// <summary>
    /// The window drawn to a PNG (for checking the layout), with the sign-in kept in <paramref name="data"/>;
    /// <paramref name="connecting"/> shows the connection's progress over the play page, as Play does.
    /// </summary>
    private static int Snapshot(string png, string? data, bool connecting = false, bool changePassword = false)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using var form = new PlayerForm(new PlayerVault(data)) { StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(-3000, -3000), ShowInTaskbar = false };
        form.Show();
        if (connecting) form.ShowConnectingSample();
        Form shown = form;
        // The Change password window (account grade 3), drawn instead of the main window.
        using var dialog = changePassword ? form.ChangePasswordSample() : null;
        if (dialog is not null)
        {
            dialog.StartPosition = FormStartPosition.Manual; dialog.Location = new System.Drawing.Point(-3000, -3000); dialog.ShowInTaskbar = false;
            dialog.Show(); shown = dialog;
        }
        Application.DoEvents();
        using var bitmap = new System.Drawing.Bitmap(shown.Width, shown.Height);
        shown.DrawToBitmap(bitmap, new System.Drawing.Rectangle(0, 0, shown.Width, shown.Height));
        bitmap.Save(png, System.Drawing.Imaging.ImageFormat.Png);
        dialog?.Close();
        form.Close();
        return 0;
    }
}

/// <summary>
/// The player program without its window, for the tests (<c>tests\Run-PlayerTest.ps1</c>): sets up a sign-in in a scratch
/// folder, checks the seal and the PIN rules, signs in to a world through the bridge and holds it open for a while so a game
/// client can play through it. Writes PASS/FAIL lines to the report file; the exit code is the number of failures.
/// <c>--selftest --data DIR --link LINK --account NAME --password P --pin N --report FILE [--port N] [--hold SECONDS] [--expect-refusal]</c>
/// </summary>
internal static class SelfTest
{
    public static int Run(string[] args)
    {
        string Arg(string name, string fallback = "")
        {
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
        }
        var report = Arg("--report", Path.Combine(Path.GetTempPath(), "player-selftest.txt"));
        var lines = new List<string>();
        var failures = 0;
        void Check(bool ok, string what) { lines.Add($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; File.WriteAllLines(report, lines); }
        try
        {
            var data = Arg("--data"); var link = Arg("--link"); var account = Arg("--account"); var password = Arg("--password"); var pin = Arg("--pin");
            var port = int.Parse(Arg("--port", "29620")); var hold = double.Parse(Arg("--hold", "0"), System.Globalization.CultureInfo.InvariantCulture);
            var expectRefusal = args.Contains("--expect-refusal");

            // The rules for what may be chosen.
            if (TunnelLink.OpenEdition)
                Check(PlayerVault.CheckLink("ws://example.com/b#" + new string('a', 20), out _) is not null &&
                      PlayerVault.CheckLink("wss://example.com/b#" + new string('a', 20), out _) is null &&
                      PlayerVault.CheckLink("ws://127.0.0.1:9/b#" + new string('a', 20), out _) is null,
                    "GH+ AC2: any host's encrypted world link (wss://) is accepted; an unencrypted one only on this PC");
            else
                Check(PlayerVault.CheckLink("wss://example.com/b#" + new string('a', 20), out _) is not null &&
                      PlayerVault.CheckLink($"ws://{TunnelLink.SiteHost}/b#" + new string('a', 20), out _) is not null &&
                      PlayerVault.CheckLink($"wss://{TunnelLink.SiteHost}:8443/b#" + new string('a', 20), out _) is not null &&
                      PlayerVault.CheckLink(TunnelLink.SiteLink, out _) is null &&
                      PlayerVault.CheckLink("ws://127.0.0.1:9/b#" + new string('a', 20), out _) is null,
                    $"joins only Kingsland at {TunnelLink.SiteHost} over wss (or a world on this PC)");
            Check(PlayerVault.CheckPin("1111") is not null && PlayerVault.CheckPin("1234") is not null && PlayerVault.CheckPin("12") is not null &&
                  PlayerVault.CheckPin("2580") is null, "PINs: 4-8 digits, not one digit repeated, not a run");
            Check(PlayerVault.CheckPassword("short1", account) is not null && PlayerVault.CheckPassword("lettersonly", account) is not null &&
                  PlayerVault.CheckPassword(account + "123456", account) is not null, "passwords: 8+ characters, letters and a digit, not the account name");

            // Keeping up to date from the site (Updater): what a manifest must hold, what counts as newer, where it is read from.
            var sha = new string('a', 64);
            string Manifest(string file, string hash = "", long size = 1000) =>
                $$"""{"version":"0.4.32","build":52,"file":"{{file}}","sha256":"{{(hash.Length > 0 ? hash : sha)}}","size":{{size}}}""";
            Check(Updater.Parse(Manifest("MOD-AC2S-Player-0.4.32-build52.zip")) is { Build: 52, Version: "0.4.32" } &&
                  Updater.Parse(Manifest("../MOD-AC2S-Player-0.4.32-build52.zip")) is null &&
                  Updater.Parse(Manifest("MOD-AC2S-Player-0.4.32-build53.zip")) is null &&
                  Updater.Parse(Manifest("MOD-AC2S-Player-0.4.32-build52.zip", hash: "xyz")) is null &&
                  Updater.Parse(Manifest("MOD-AC2S-Player-0.4.32-build52.zip", size: 0)) is null &&
                  Updater.Parse("not json") is null,
                "an update manifest names a Player zip of its own version and build, with its SHA-256 and size (anything else is refused)");
            Updater.Manifest Published(string v, int b) => new(v, b, $"MOD-AC2S-Player-{v}-build{b}.zip", sha, 1000);
            var running = (new Version(0, 4, 32), 52);
            Check(Updater.IsNewer(Published("0.4.32", 53), running) && Updater.IsNewer(Published("0.4.33", 1), running) &&
                  !Updater.IsNewer(Published("0.4.32", 52), running) && !Updater.IsNewer(Published("0.4.31", 99), running),
                "a newer Player is a higher version, or the same version with a higher build");
            // The "What's new" window's notes (PatchNotes): what is shown to a PC, what is logged, what is remembered.
            {
                var notesFolder = Path.Combine(Path.GetTempPath(), "player-notes-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(notesFolder);
                var rows = new[] { ("0.4.94", "135"), ("0.4.93", "134"), ("0.4.92", "132"), ("0.4.91", "131"), ("0.4.90", "130"), ("0.4.89", "129"), ("0.4.88", "128") }
                    .Select(r => $$"""{"version":"{{r.Item1}}","build":"{{r.Item2}}","date":"2 Dec 2026","time":"","kind":"World and Player update","goal":"Notes of {{r.Item1}}.\nA second line."}""");
                File.WriteAllText(Path.Combine(notesFolder, PatchNotes.FileName), "[" + string.Join(",", rows) + ",{\"version\":\"bad\",\"goal\":\"x\"},{\"version\":\"0.4.80\"}]");
                var all = PatchNotes.Load(notesFolder);
                Check(all.Count == 8 && all[0].Version == "0.4.94" && all[0].Heading == "0.4.94 (build 135)" && all[0].Goal.Contains('\n') && PatchNotes.Load(Path.Combine(notesFolder, "none")).Count == 0,
                    "patch-notes.json is read newest first (a row without a note is left out, and a missing file gives no notes)");
                var notesRunning = (new Version(0, 4, 94), 135);
                Check(PatchNotes.Pending(all, null, notesRunning).Select(p => p.Version).SequenceEqual(["0.4.94", "0.4.93", "0.4.92", "0.4.91", "0.4.90"]),
                    $"a PC that was never shown any gets the newest {PatchNotes.FirstShown}");
                Check(PatchNotes.Pending(all, (new Version(0, 4, 92), 132), notesRunning).Select(p => p.Version).SequenceEqual(["0.4.94", "0.4.93"]) &&
                      PatchNotes.Pending(all, (new Version(0, 4, 94), 135), notesRunning).Count == 0 &&
                      PatchNotes.Pending(all, (new Version(0, 4, 93), 134), (new Version(0, 4, 93), 134)).Count == 0 &&
                      PatchNotes.Pending(all, (new Version(0, 4, 88), 128), (new Version(0, 4, 93), 134)).Select(p => p.Version).SequenceEqual(["0.4.93", "0.4.92", "0.4.91", "0.4.90", "0.4.89"]),
                    "an updated PC is shown the patches since the version it was last shown, and none that are newer than the Player that runs or already seen");
                var shown = PatchNotes.Pending(all, (new Version(0, 4, 92), 132), notesRunning);
                var logPath = PatchNotes.Record(notesFolder, shown, notesRunning, (new Version(0, 4, 92), 132), new DateTime(2026, 12, 3, 10, 5, 12));
                var logText = logPath is null ? "" : File.ReadAllText(logPath);
                Check(logPath == Path.Combine(notesFolder, PatchNotes.LogFileName) && logText.Contains("[2026-12-03 10:05:12] ") && logText.Contains("0.4.94 build 135 shows 2 patch note(s) (last shown: 0.4.92 build 132):") &&
                      logText.Contains("  0.4.94 (build 135), 2 Dec 2026, World and Player update: Notes of 0.4.94. A second line.") && logText.Contains("  0.4.93 (build 134), "),
                    "what is shown is logged in patch-log.txt: the time, the version, what was shown before, and each patch's date, kind and note");
                Check(PatchNotes.LastSeen(notesFolder) is { } seenNow && seenNow.Version == new Version(0, 4, 94) && seenNow.Build == 135 &&
                      PatchNotes.Pending(all, PatchNotes.LastSeen(notesFolder), notesRunning).Count == 0, "and the version is remembered as shown, so the window does not come twice");
                PatchNotes.Record(notesFolder, shown, notesRunning, null);
                Check(File.ReadAllText(logPath!).Split("shows ").Length == 3, "a later showing is added to the log, never written over it");
                Check(PatchNotes.Paragraphs("Short note.") == "Short note." && PatchNotes.Paragraphs("One.\nTwo. Three. " + new string('x', 260)) == "One.\nTwo. Three. " + new string('x', 260) &&
                      PatchNotes.Paragraphs("First sentence is here. " + new string('y', 240) + ". Second one follows. And a third? Yes!").Split('\n').Length == 4,
                    "a long note without its own breaks is laid out a sentence to a line, a short one or one with breaks as written");
                try { Directory.Delete(notesFolder, recursive: true); } catch (IOException) { }
            }
            // How many are in (OnlineStatus): what the site's /status says, and how it is put beside the world's name.
            Check(OnlineStatus.Parse("{\"world\":\"Kingsland\",\"online\":true,\"players\":3}") is { Online: true, Players: 3 } &&
                  OnlineStatus.Parse("{\"world\":\"Kingsland\",\"online\":true}") is { Online: true, Players: null } &&
                  OnlineStatus.Parse("{\"online\":false}") is { Online: false } && OnlineStatus.Parse("{\"online\":true,\"players\":-4}") is { Players: null } &&
                  OnlineStatus.Parse("not json") is null && OnlineStatus.Parse("{\"players\":2}") is null &&
                  OnlineStatus.Describe(new OnlineStatus.Status(true, 3)) == "3 players online" && OnlineStatus.Describe(new OnlineStatus.Status(true, 1)) == "1 player online" &&
                  OnlineStatus.Describe(new OnlineStatus.Status(true, 0)) == "Nobody online yet" && OnlineStatus.Describe(new OnlineStatus.Status(false, null)) == "Offline right now" &&
                  OnlineStatus.Describe(null) == "Status unavailable", "the site's /status is read for how many players are in, and shown beside the world's name");
            var testManifest = Environment.GetEnvironmentVariable(Updater.TestManifestVariable);
            Environment.SetEnvironmentVariable(Updater.TestManifestVariable, "https://example.com/player-update.json");
            var away = Updater.ManifestUri;
            Environment.SetEnvironmentVariable(Updater.TestManifestVariable, "http://127.0.0.1:9/player-update.json");
            var here = Updater.ManifestUri;
            Environment.SetEnvironmentVariable(Updater.TestManifestVariable, testManifest);
            Check(away.ToString() == Updater.SiteManifest && here.IsLoopback && Updater.Enabled != TunnelLink.OpenEdition,
                TunnelLink.OpenEdition ? "GH+ AC2 does not update from the Mod-AC2 site"
                    : $"updates come from {Updater.SiteManifest} (a test's manifest only from this PC)");

            // Remastery Grade 7 (Grade7.cs): what the site's layer manifest must hold, what a pack may contain, which folder may be the source.
            if (Grade7.Enabled)
            {
                const string AuthorUrl = "https://raw.githubusercontent.com/martymcmodding/qUINT/98fed77b26669202027f575a6d8f590426c21ebd/Shaders/qUINT_mxao.fx";
                string Layer(string file = "MOD-AC2S-Grade7-Layer-1.zip", string url = AuthorUrl, string path = "reshade-shaders/Shaders/qUINT_mxao.fx", string hash = "") =>
                    $$"""{"pack":1,"file":"{{file}}","sha256":"{{sha}}","size":1000,"external":[{"path":"{{path}}","url":"{{url}}","sha256":"{{(hash.Length > 0 ? hash : sha)}}","size":100}]}""";
                Check(Grade7.Parse(Layer(), false) is { Pack: 1, External.Count: 1 } &&
                      Grade7.Parse(Layer(path: "reshade-shaders\\\\Shaders\\\\qUINT_mxao.fx"), false)?.External[0].Path == "reshade-shaders/Shaders/qUINT_mxao.fx" &&
                      Grade7.Parse(Layer(path: "../x.fx"), false) is null && Grade7.Parse(Layer(path: "reshade-shaders/Shaders/../../d3d8.dll"), false) is null &&
                      Grade7.Parse(Layer(path: "C:/Windows/x.fx"), false) is null && Grade7.Parse(Layer(path: "/x.fx"), false) is null && Grade7.Parse(Layer(path: "d3d8.dll"), false) is null &&
                      Grade7.Parse(Layer(url: "https://example.com/x.fx"), false) is null && Grade7.Parse(Layer(url: "http://raw.githubusercontent.com/x/y/z/a.fx"), false) is null &&
                      Grade7.Parse(Layer(url: "https://user@raw.githubusercontent.com/x/y/z/a.fx"), false) is null &&
                      Grade7.Parse(Layer(url: "http://127.0.0.1:9/x.fx"), false) is null && Grade7.Parse(Layer(url: "http://127.0.0.1:9/x.fx"), true) is not null &&
                      Grade7.Parse(Layer(file: "../MOD-AC2S-Grade7-Layer-1.zip"), false) is null && Grade7.Parse(Layer(file: "MOD-AC2S-Grade7-Layer-2.zip"), false) is null &&
                      Grade7.Parse(Layer(hash: "xyz"), false) is null && Grade7.Parse("not json", false) is null,
                    "the Grade 7 layer manifest names one pack with its SHA-256 and size, and files only below reshade-shaders, fetched only from the authors' repository host (anything else is refused)");
                Check(Grade7.PackPathAllowed("d3d8.dll") && Grade7.PackPathAllowed("reshade-shaders/Shaders/SweetFX/SMAA.fx") && Grade7.PackPathAllowed("graphics-layer-licenses/ReShade-LICENSE.txt") &&
                      !Grade7.PackPathAllowed("ac2client.exe") && !Grade7.PackPathAllowed("portal.dat") && !Grade7.PackPathAllowed("evil.dll") && !Grade7.PackPathAllowed("reshade-shaders/Shaders/x.exe"),
                    "a layer pack may hold the two DLLs, ReShade's settings, shaders, the mask picture and licences, and nothing else");
                var scratch = Path.Combine(Path.GetTempPath(), "grade7-selftest-" + Guid.NewGuid().ToString("N"));
                try
                {
                    Directory.CreateDirectory(scratch);
                    Check(Grade7.CheckSource(scratch) is not null, "an empty folder is not the installed game (Grade 7 is not made from it)");
                    foreach (var name in new[] { "ac2client.exe", "portal.dat", "cell_1.dat", "local_English.dat" }) File.WriteAllText(Path.Combine(scratch, name), "x");
                    Check(Grade7.CheckSource(scratch) is null && !Grade7.IsFinished(scratch), "a folder with the game's files is a source, and is not a finished Grade 7 copy");
                    File.WriteAllText(Path.Combine(scratch, "remaster-grade1.json"), """{"grade": 6}""");
                    Check(Grade7.CheckSource(scratch) is { } why && why.Contains("already a Remastery copy"), "a Remastery copy is not a source: Grade 7 is made from the game's own files");
                }
                finally { try { Directory.Delete(scratch, recursive: true); } catch (IOException) { } }
            }

            // The sealed sign-in.
            var vault = new PlayerVault(data);
            vault.Forget();
            vault.Create(account, password, pin, link, "");
            var file = File.ReadAllText(Path.Combine(data, "profile.json"));
            TunnelLink.TryParse(link, out _, out var token);
            Check(!file.Contains(password) && !file.Contains(token), "the saved sign-in holds neither the password nor the world's access code in clear");
            var wrongPin = pin == "9753" ? "8642" : "9753";
            var refused = false;
            try { vault.Unlock(wrongPin); } catch (PlayerVault.WrongPinException) { refused = true; }
            Check(refused && new PlayerVault(data).Current?.FailedPins == 1, "a wrong PIN does not open it, and is counted");
            var secret = new PlayerVault(data).Unlock(pin);
            Check(secret.Password == password && secret.Link == link.Trim() && new PlayerVault(data).Current?.FailedPins == 0,
                "the right PIN opens it (and clears the count)");

            // Signing in to the world through the bridge.
            using var bridge = new Bridge();
            var said = new List<string>();
            var failure = bridge.ConnectAsync(secret, account, port, (line, _) => said.Add(line), CancellationToken.None).GetAwaiter().GetResult();
            if (expectRefusal)
                Check(failure is not null, $"the world refuses this sign-in: {failure}");
            else
            {
                Check(failure is null, $"signs in to the world over the bridge as {account} ({(failure ?? said.LastOrDefault(l => l.Length > 0) ?? "")})");
                Check(bridge.Port == port, $"the bridge listens on 127.0.0.1 UDP {bridge.Port} for the game");
                if (failure is null && hold > 0)
                {
                    lines.Add($"HOLD  {hold:0} s for a game client on UDP {bridge.Port}"); File.WriteAllLines(report, lines);
                    var until = DateTime.UtcNow.AddSeconds(hold);
                    while (DateTime.UtcNow < until && bridge.Running) Thread.Sleep(200);
                    Check(bridge.Running, "the bridge stayed open while the game played through it");
                }
                // Account grade 3 (--change-to NEW): the account's own password changed through the Player's own code: the world is told, the sealed sign-in
                // keeps the new one, the world takes it and turns the old one away.
                var changeTo = Arg("--change-to");
                if (failure is null && changeTo.Length > 0)
                {
                    // Someone at an unlocked PC who does not know the current password cannot set a new one: the world asks for the proof first.
                    var denied = Bridge.ChangePasswordAsync(secret with { Password = secret.Password + "x" }, account, changeTo, CancellationToken.None).GetAwaiter().GetResult();
                    Check(denied is not null && denied.Contains("Wrong password"), $"a change with a wrong current password is refused ({denied ?? "it was accepted"})");
                    var changed = Bridge.ChangePasswordAsync(secret, account, changeTo, CancellationToken.None).GetAwaiter().GetResult();
                    Check(changed is null, $"the account's password is changed on the world ({changed ?? "done"})");
                    if (changed is null)
                    {
                        vault.ReplacePassword(pin, changeTo);
                        var reopened = new PlayerVault(data).Unlock(pin);
                        Check(reopened.Password == changeTo && reopened.Link == secret.Link && !File.ReadAllText(Path.Combine(data, "profile.json")).Contains(changeTo),
                            "the saved sign-in holds the new password (sealed, not in clear) and the same world link");
                        bridge.Stop();
                        using var again = new Bridge();
                        var withNew = again.ConnectAsync(reopened, account, port + 4, (_, _) => { }, CancellationToken.None).GetAwaiter().GetResult();
                        Check(withNew is null, $"the world accepts the new password ({withNew ?? "signed in"})");
                        again.Stop();
                        using var stale = new Bridge();
                        var withOld = stale.ConnectAsync(secret, account, port + 6, (_, _) => { }, CancellationToken.None).GetAwaiter().GetResult();
                        Check(withOld is not null && withOld.Contains("Wrong password"), $"the old password is turned away ({withOld ?? "it signed in"})");
                    }
                }
            }
        }
        catch (Exception ex) { Check(false, $"self-test: {ex.GetType().Name}: {ex.Message}"); }
        lines.Add(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        File.WriteAllLines(report, lines);
        return failures;
    }
}
