using System.Windows.Forms;
using MODAC2.Online;

namespace MODAC2.Player;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--selftest") return SelfTest.Run(args[1..]);
        if (args.Length >= 2 && args[0] == "--snapshot") return Snapshot(args[1], args.Length >= 3 ? args[2] : null);
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        // --world LINK: a world on this PC instead of www.mod-ac2.net, for the host's own tests (other addresses are ignored).
        var at = Array.IndexOf(args, "--world");
        Application.Run(new PlayerForm(world: at >= 0 && at + 1 < args.Length ? args[at + 1] : null));
        return 0;
    }

    /// <summary>The window drawn to a PNG (for checking the layout), with the sign-in kept in <paramref name="data"/>.</summary>
    private static int Snapshot(string png, string? data)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using var form = new PlayerForm(new PlayerVault(data)) { StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(-3000, -3000), ShowInTaskbar = false };
        form.Show();
        Application.DoEvents();
        using var bitmap = new System.Drawing.Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new System.Drawing.Rectangle(0, 0, form.Width, form.Height));
        bitmap.Save(png, System.Drawing.Imaging.ImageFormat.Png);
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
            }
        }
        catch (Exception ex) { Check(false, $"self-test: {ex.GetType().Name}: {ex.Message}"); }
        lines.Add(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        File.WriteAllLines(report, lines);
        return failures;
    }
}
