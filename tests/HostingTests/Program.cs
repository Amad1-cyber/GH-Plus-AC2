using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Text.Json;
using MODAC2;
using MODAC2.UI;
using MODAC2.WorldCraft;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--title-fixture")
        {
            Application.EnableVisualStyles();
            using var form = new Form { Text = "Asheron's Call 2", ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual, Location = new(-30000, -30000) };
            using var timer = new System.Windows.Forms.Timer { Interval = 500 };
            var ticks = 0; var observed = 0;
            timer.Tick += (_, _) =>
            {
                if (GameWindowTitle.Read(form.Handle) == GameWindowTitle.Format("0.4.46", "70", "Kingsland")) observed++;
                if (++ticks == 4) form.Text = "Asheron's Call 2"; // the game can reset its own caption during startup
                if (ticks == 10) { File.WriteAllText(args[1], observed.ToString()); form.Close(); }
            };
            form.Shown += (_, _) => { GameWindowTitle.Track(Process.GetCurrentProcess(), "0.4.46", "70", "Kingsland"); timer.Start(); };
            Application.Run(form); return 0;
        }
        return RunAsync(args).GetAwaiter().GetResult();
    }

    private static async Task<int> RunAsync(string[] args)
    {
        var failed = 0;
        void Check(bool ok, string text) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {text}"); if (!ok) failed++; }
        var root = Path.GetFullPath(Path.Combine("artifacts", "hosting-check-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(root);
        Console.WriteLine("Evidence: " + root);
        var fixture = Path.Combine(root, "native-fixture"); Directory.CreateDirectory(fixture);
        void Archives(Action<byte[]>? change = null)
        {
            var bytes = new byte[2048];
            void Put(int at, uint value) => BitConverter.GetBytes(value).CopyTo(bytes, at);
            Put(300, 0x5442); Put(304, 1024); Put(308, (uint)bytes.Length); Put(332, 1024);
            Put(1028, 0xFFFFFFFF); Put(1032, 0x7FFFF000); Put(1028 + 248, 1);
            change?.Invoke(bytes);
            foreach (var name in new[] { "portal.dat", "cell_1.dat", "local_English.dat" }) File.WriteAllBytes(Path.Combine(fixture, name), bytes);
        }
        bool Refused(Action<byte[]> change)
        {
            Archives(change);
            try { ClientArchiveCheck.Verify(fixture); return false; }
            catch (InvalidDataException) { return true; }
        }
        Archives(); ClientArchiveCheck.Verify(fixture);
        Check(true, "retail sentinel and stale unused child pointers are accepted without requiring an unused node tail");
        Check(Refused(b => BitConverter.GetBytes(4096u).CopyTo(b, 1028)), "a live B-tree child outside the archive is refused");
        Check(Refused(b => BitConverter.GetBytes(1024u).CopyTo(b, 1028)), "a live cyclic B-tree is refused");
        Check(Refused(b => BitConverter.GetBytes(61u).CopyTo(b, 1276)), "a truncated used entry list is refused");
        Check(Refused(b => { BitConverter.GetBytes(61u).CopyTo(b, 1276); BitConverter.GetBytes(1024u).CopyTo(b, 1024); }),
            "a cyclic continuation chain is refused");
        if (args.Length >= 2)
        {
            ClientArchiveCheck.Verify(args[0], (_, text) => Console.WriteLine(text));
            Check(true, "the original installed native archives pass the corrected check");
            ClientArchiveCheck.Verify(args[1], (_, text) => Console.WriteLine(text));
            Check(true, "the selected Remastery archives pass the corrected check");
        }

        var titleReport = Path.Combine(root, "title.txt");
        var fixtureInfo = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
        fixtureInfo.ArgumentList.Add("--title-fixture"); fixtureInfo.ArgumentList.Add(titleReport);
        using (var title = Process.Start(fixtureInfo)!)
        {
            await title.WaitForExitAsync();
            Check(title.ExitCode == 0 && File.Exists(titleReport) && int.Parse(File.ReadAllText(titleReport)) >= 3,
                "native Windows caption gains version, build and Kingsland, and recovers after a startup caption reset");
        }
        if (args.Length < 3) return failed == 0 ? 0 : 1;
        var candidate = Path.GetFullPath(args[2]);
        var exe = Path.Combine(candidate, "MOD-AC2S.exe");
        var serverFolder = Path.Combine(root, "server"); Directory.CreateDirectory(serverFolder);
        foreach (var file in Directory.EnumerateFiles(Path.Combine(candidate, "server")))
            if (Path.GetExtension(file) is ".exe" or ".dll" or ".json" && !Path.GetFileName(file).StartsWith("characters"))
                File.Copy(file, Path.Combine(serverFolder, Path.GetFileName(file)));
        Directory.CreateDirectory(Path.Combine(serverFolder, "content"));
        foreach (var file in Directory.EnumerateFiles(Path.Combine(candidate, "server", "content")))
            File.Copy(file, Path.Combine(serverFolder, "content", Path.GetFileName(file)));
        var port = 33840;
        while (IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(e => e.Port == port || e.Port == port + 1)) port += 2;
        var settingsPath = Path.Combine(root, "settings.json");
        File.WriteAllText(settingsPath, JsonSerializer.Serialize(new Settings
        {
            GameDir = Path.GetFullPath(args[1]), Port = port, ServerPath = Path.Combine(serverFolder, "MODAC2.Server.exe"),
            ServerArgs = "--bind 127.0.0.1 --port {port} --dats \"{worlddir}\""
        }));
        var before = File.ReadAllBytes(settingsPath);
        Process Control(string option)
        {
            var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var arg in new[] { option, "--host-settings", settingsPath, "--host-local" }) info.ArgumentList.Add(arg);
            info.Environment["MOD_AC2S_WORLD_COPY"] = Path.GetFullPath(args[1]); // read-only test data; no AppData copy is changed
            return Process.Start(info)!;
        }
        async Task<HostingStatus?> WaitStatus(Func<HostingStatus, bool> match, int seconds = 30)
        {
            var until = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < until)
            {
                var status = await BackgroundHost.RequestAsync("status", settingsPath, 500);
                if (status is not null && match(status)) return status;
                await Task.Delay(250);
            }
            return null;
        }
        try
        {
            using (var launcher = Control("--host-start"))
            {
                var output = launcher.StandardOutput.ReadToEndAsync(); var errors = launcher.StandardError.ReadToEndAsync();
                await launcher.WaitForExitAsync();
                Check(launcher.ExitCode == 0, "the initiating launcher starts Kingsland and exits successfully: " + await errors);
                _ = await output;
            }
            var initial = await WaitStatus(s => s.Running);
            Check(initial is { Running: true, Online: false }, "the server remains running after its initiating launcher has exited");
            if (initial is null) throw new Exception("The isolated host did not start; inspect its host.log.");
            using (var duplicate = Control("--host-background"))
            {
                await duplicate.WaitForExitAsync();
                Check(duplicate.ExitCode == 0 && (await BackgroundHost.RequestAsync("status", settingsPath))?.HostPid == initial.HostPid,
                    "a duplicate sign-in/launcher start reuses the existing host without a second server");
            }
            await BackgroundHost.RequestAsync("command broadcast HOST-LIFECYCLE-CHECK", settingsPath);
            var commanded = await WaitStatus(s => s.Lines.Any(l => l.Text.Contains("HOST-LIFECYCLE-CHECK")));
            Check(commanded is not null, "a reopened launcher can send host commands through the private pipe");
            using (var server = Process.GetProcessById(initial.ServerPid)) { server.Kill(); await server.WaitForExitAsync(); }
            var restarted = await WaitStatus(s => s.Running && s.ServerPid != initial.ServerPid, 45);
            Check(restarted is not null && restarted.HostPid == initial.HostPid, "the background supervisor restarts a crashed server with no launcher running");
            Check(File.ReadAllBytes(settingsPath).SequenceEqual(before), "host lifecycle operations preserve the selected game and server settings");
            await BackgroundHost.RequestAsync("stop", settingsPath);
            await Task.Delay(2500);
            Check(await BackgroundHost.RequestAsync("status", settingsPath, 500) is null &&
                !IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(e => e.Port == port || e.Port == port + 1),
                "explicit Stop shuts down the supervisor and its server without restarting them");
        }
        finally { await BackgroundHost.RequestAsync("stop", settingsPath, 500); }
        Console.WriteLine(failed == 0 ? "ALL HOSTING CHECKS PASSED" : $"{failed} HOSTING CHECK(S) FAILED");
        return failed == 0 ? 0 : 1;
    }
}
