namespace MODAC2;

internal static class Program
{
    private static bool _quiet;
    private static bool _dialogShown;
    private static int _problems;

    /// <summary>Where unexpected errors are written: a file next to the user's other app data, not a stack-trace dialog.</summary>
    public static string ErrorLogPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppInfo.Name, "error.log");

    /// <summary>
    /// <c>--play</c> starts the server and the game as soon as the window opens (the desktop shortcut uses it).
    /// <c>--make-shortcut</c> puts that shortcut on the desktop and exits; <c>--update-shortcut</c> renames an existing one
    /// for this version and build (nothing happens if there is none).
    /// <c>--snapshot FILE.png [--settings] [--activity] [--host-controls] [--connecting] [--height N]</c> saves a picture without showing the window
    /// (<c>--connecting</c>: the connection's progress where the artwork is, as Play shows it);
    /// the exit code is 3 if anything went wrong while drawing it.
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
#if !OPEN_EDITION
        var hostSettings = Array.FindIndex(args, a => a == "--host-settings");
        var settingsPath = hostSettings >= 0 && hostSettings + 1 < args.Length ? Path.GetFullPath(args[hostSettings + 1]) : Settings.FilePath;
        if (args.Contains("--host-background")) return BackgroundHost.Run(settingsPath, !args.Contains("--host-local"));
        // The automatic starts (0.4.55): Windows sign-in (--online) and the 24/7 task. Both stand aside after an ordered shutdown.
        if (args.Contains("--online") || args.Contains(AlwaysOn.Argument))
            return BackgroundHost.RunAutomatically(settingsPath, !args.Contains("--host-local"));
        if (args.Contains("--host-start"))
        {
            var online = !args.Contains("--host-local");
            var status = BackgroundHost.EnsureAsync(online, _ => { }, CancellationToken.None, settingsPath, online).GetAwaiter().GetResult();
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(status));
            return 0;
        }
        if (args.Contains("--host-status"))
        {
            var status = BackgroundHost.RequestAsync("status", settingsPath).GetAwaiter().GetResult();
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(status));
            return status is null ? 1 : 0;
        }
        // Kingsland runs around the clock (0.4.55): only a shutdown you order in VS Code ends it (tools\Kingsland.ps1, the
        // "Kingsland: shut down" task, or Claude on your word), and that is the one that says --ordered.
        if (args.Contains("--host-stop"))
        {
            if (!args.Contains("--ordered"))
            {
                Console.Error.WriteLine("Kingsland runs around the clock. Only a shutdown ordered in VS Code ends it: --host-stop --ordered.");
                return 2;
            }
            var status = BackgroundHost.ShutdownAsync(settingsPath).GetAwaiter().GetResult();
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(status));
            return status is null ? 1 : 0;
        }
        var alwaysOn = Array.FindIndex(args, a => a == "--host-always-on");
        if (alwaysOn >= 0)
        {
            var mode = alwaysOn + 1 < args.Length ? args[alwaysOn + 1] : "status";
            try
            {
                if (mode == "on") AlwaysOn.Install();
                else if (mode == "off") AlwaysOn.Remove();
                var program = AlwaysOn.InstalledProgram();
                Console.WriteLine(program is null ? "The 24/7 task is not in place."
                    : $"The 24/7 task is in place: it starts {program} {AlwaysOn.Argument} at sign-in and every {AlwaysOn.Minutes} minutes.");
                return 0;
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or TimeoutException or
                System.ComponentModel.Win32Exception)
            {
                Console.WriteLine("The 24/7 task could not be changed: " + ex.Message);
                return 1;
            }
        }
#endif
        _quiet = args.Contains("--snapshot", StringComparer.OrdinalIgnoreCase);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Report(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Report(e.ExceptionObject as Exception);

        if (args.Contains("--make-shortcut", StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                Console.Out.WriteLine(Shortcuts.CreatePlay());
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not create the shortcut: " + ex.Message, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        // build.cmd runs this after every build, so the shortcut's name keeps showing the build it starts. Quiet by design.
        if (args.Contains("--update-shortcut", StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                Console.Out.WriteLine(Shortcuts.UpdateExisting() ?? "No desktop shortcut to update.");
                return 0;
            }
            catch (Exception ex)
            {
                Report(ex);
                return 1;
            }
        }

        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        // (--editor-snapshot went with the 2D editor window in 0.5.4: World Craft's own --snapshot draws the 3D editor.)

        var snapshot = Array.FindIndex(args, a => a.Equals("--snapshot", StringComparison.OrdinalIgnoreCase));
        if (snapshot >= 0 && snapshot + 1 < args.Length)
        {
            var height = Array.FindIndex(args, a => a.Equals("--height", StringComparison.OrdinalIgnoreCase));
            var clientHeight = height >= 0 && height + 1 < args.Length && int.TryParse(args[height + 1], out var h) ? h : 0;
            using var form = new MainForm();
            form.SaveSnapshot(args[snapshot + 1], args.Contains("--settings", StringComparer.OrdinalIgnoreCase), clientHeight,
                args.Contains("--activity", StringComparer.OrdinalIgnoreCase), args.Contains("--host-controls", StringComparer.OrdinalIgnoreCase),
                args.Contains("--connecting", StringComparer.OrdinalIgnoreCase));
            return _problems > 0 ? 3 : 0;
        }

        using var main = new MainForm(autoPlay: args.Contains("--play", StringComparer.OrdinalIgnoreCase));
        if (args.Contains("--editor", StringComparer.OrdinalIgnoreCase)) main.Shown += (_, _) => main.OpenWorldEditor();
        // --online (the sign-in shortcut): start the server and open Kingsland at www.mod-ac2.net (0.4.44, "online all the time").
        main.AutoOnline = args.Contains("--online", StringComparer.OrdinalIgnoreCase);
        Application.Run(main);
        return 0;
    }

    /// <summary>Records an unexpected error and, once per run, says so in plain words. The program keeps going.</summary>
    private static void Report(Exception? exception)
    {
        if (exception is null) return;
        _problems++;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ErrorLogPath)!);
            File.AppendAllText(ErrorLogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {AppInfo.VersionLine}{Environment.NewLine}{exception}{Environment.NewLine}{Environment.NewLine}");
            if (_quiet || _dialogShown) return;
            _dialogShown = true;
            MessageBox.Show($"Something went wrong: {exception.Message}\n\nThe details were saved to:\n{ErrorLogPath}\n\n{AppInfo.Name} will keep running.",
                AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (Exception)
        {
            // Nothing more can be done about a failure to report a failure.
        }
    }
}
