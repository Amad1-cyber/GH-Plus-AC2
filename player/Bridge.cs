using System.Diagnostics;
using System.Net.NetworkInformation;
using MODAC2.Online;
using MODAC2.Server;

namespace MODAC2.Server
{
    /// <summary>The bridge's log (<see cref="TunnelClient"/>, linked from the server), shown in the player's window.</summary>
    internal static class Log
    {
        public static event Action<string, bool>? Written;
        public static void Info(string message) => Written?.Invoke(message, false);
        public static void Warn(string message) => Written?.Invoke(message, true);
    }
}

namespace MODAC2.Player
{
    /// <summary>
    /// The player's connection to a Kingsland world: the same joining bridge MOD-AC2S uses (<see cref="TunnelClient"/>, compiled
    /// in, so this program holds no server), run inside this program. It signs in with the account and password (the host checks
    /// a proof; the password never travels), then listens on 127.0.0.1 where the game is pointed.
    /// </summary>
    internal sealed class Bridge : IDisposable
    {
        private CancellationTokenSource? _stop;
        private Task<int>? _running;
        private Action<string, bool>? _watch;
        public event Action<string>? Disconnected;

        public int Port { get; private set; }
        public bool Running => _running is { IsCompleted: false };

        /// <summary>The latency meter's words for the game's caption ("LAN 3 ms" on the host's own network, else "34 ms"); empty until the first answer (Networking grade 3).</summary>
        public static string LatencyText { get; private set; } = "";
        static Bridge() => TunnelClient.LatencyChanged += (ms, route) => LatencyText = route == "LAN" ? $"LAN {ms} ms" : $"{ms} ms";

        /// <summary>Signs in and opens the bridge; null when connected, else the reason.</summary>
        public async Task<string?> ConnectAsync(PlayerVault.Secret secret, string account, int preferredPort, Action<string, bool> log, CancellationToken cancel)
        {
            Stop();
            if (!TunnelLink.TryParse(secret.Link, out var endpoint, out var token)) return "The saved world link is not usable. Set up the sign-in again.";
            if (!TunnelLink.IsAllowedWorld(endpoint))
                return TunnelLink.OpenEdition ? "Only encrypted worlds (wss://) can be joined." : $"This program joins only Kingsland at {TunnelLink.SiteHost}. Set up the sign-in again.";
            Port = FreeUdpPair(preferredPort);
            var outcome = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            string? lastWarning = null;
            void Watch(string line, bool warning)
            {
                log(line, warning);
                if (line.Contains(TunnelLink.JoinedText)) outcome.TrySetResult(null);
                else if (warning) lastWarning = line;
            }
            _watch = Watch;
            Log.Written += _watch;
            try
            {
                _stop = new CancellationTokenSource();
                var client = new TunnelClient(endpoint, token, Port, account, secret.Password);
                var stop = _stop.Token;
                _running = Task.Run(() => client.RunAsync(stop));
                _ = _running.ContinueWith(_ =>
                {
                    var reason = lastWarning ?? "The connection to the world ended.";
                    if (!outcome.TrySetResult(reason) && !stop.IsCancellationRequested) Disconnected?.Invoke(reason);
                }, TaskScheduler.Default);
                var finished = await Task.WhenAny(outcome.Task, Task.Delay(TimeSpan.FromSeconds(30), cancel));
                if (finished != outcome.Task) { Stop(); return cancel.IsCancellationRequested ? "Cancelled." : "The world did not answer in time."; }
                if (outcome.Task.Result is { } failure) { Stop(); return failure; }
                return null;
            }
            catch { Stop(); throw; }
        }

        /// <summary>
        /// Changes the account's password on the world (account grade 3): a short visit of its own to the host, which proves the current password and sets the
        /// new one; no game starts, and a game already in play goes on. Null when changed, else the reason. The password never leaves this PC: the host
        /// is sent only proofs and a check value (see <see cref="AccountPasswords"/>).
        /// </summary>
        public static async Task<string?> ChangePasswordAsync(PlayerVault.Secret secret, string account, string newPassword, CancellationToken cancel)
        {
            if (!TunnelLink.TryParse(secret.Link, out var endpoint, out var token)) return "The saved world link is not usable. Set up the sign-in again.";
            if (!TunnelLink.IsAllowedWorld(endpoint))
                return TunnelLink.OpenEdition ? "Only encrypted worlds (wss://) can be joined." : $"This program joins only Kingsland at {TunnelLink.SiteHost}. Set up the sign-in again.";
            return await new TunnelClient(endpoint, token, 0, account, secret.Password).ChangePasswordAsync(newPassword, cancel);
        }

        /// <summary>
        /// Opens the account's messenger session on the world (0.4.94, MessengerHost.cs): a connection of its own to the host, signed in with the password as for a game, kept while the
        /// Messenger window is open; no game starts. The session, or in <c>Problem</c> why not.
        /// </summary>
        public static async Task<(MessengerClient? Client, string? Problem)> OpenMessengerAsync(PlayerVault.Secret secret, string account, CancellationToken cancel)
        {
            if (!TunnelLink.TryParse(secret.Link, out var endpoint, out var token)) return (null, "The saved world link is not usable. Set up the sign-in again.");
            if (!TunnelLink.IsAllowedWorld(endpoint))
                return (null, TunnelLink.OpenEdition ? "Only encrypted worlds (wss://) can be joined." : $"This program joins only Kingsland at {TunnelLink.SiteHost}. Set up the sign-in again.");
            return await new TunnelClient(endpoint, token, 0, account, secret.Password).OpenMessengerAsync(cancel);
        }

        public void Stop()
        {
            try { _stop?.Cancel(); } catch (ObjectDisposedException) { }
            try { _running?.Wait(TimeSpan.FromSeconds(5)); } catch (AggregateException) { }
            _stop?.Dispose();
            _stop = null; _running = null; LatencyText = "";
            if (_watch is not null) { Log.Written -= _watch; _watch = null; }
        }

        public void Dispose() => Stop();

        /// <summary>A pair of free UDP ports on this PC, from <paramref name="preferred"/> on.</summary>
        public static int FreeUdpPair(int preferred)
        {
            var used = IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Select(e => e.Port).ToHashSet();
            for (var port = preferred; port < preferred + 200 && port < 65000; port += 2)
                if (!used.Contains(port) && !used.Contains(port + 1)) return port;
            throw new InvalidOperationException("No free UDP port pair was found on this PC.");
        }
    }

    /// <summary>The installed Asheron's Call 2 (2002) and starting it with the selected game endpoint.</summary>
    internal static class GameClient
    {
        private static readonly string[] Required = ["ac2client.exe", "portal.dat", "cell_1.dat", "local_English.dat"];
        private static readonly string[] Usual =
        [
            @"C:\Program Files (x86)\Microsoft Games\Asheron's Call 2",
            @"C:\Program Files\Microsoft Games\Asheron's Call 2",
            @"C:\Program Files (x86)\Turbine\Asheron's Call 2",
            @"C:\Games\Asheron's Call 2",
        ];

        public static string Find() => Usual.FirstOrDefault(folder => Check(folder) is null) ?? "";

        /// <summary>Null when the folder holds the game, else what is missing.</summary>
        public static string? Check(string folder)
        {
            if (folder.Length == 0 || !Directory.Exists(folder)) return "Choose the folder Asheron's Call 2 is installed in.";
            var missing = Required.Where(file => !File.Exists(Path.Combine(folder, file))).ToList();
            return missing.Count == 0 ? null : $"That folder has no {string.Join(", ", missing)}.";
        }

        /// <param name="server">The world the game connects to through the bridge (www.mod-ac2.net for Kingsland), shown in the
        /// game window's caption (0.4.55).</param>
        public static Process Start(string folder, int port, string account, string? server = null)
            => StartGame(folder, "127.0.0.1", port, account, "Kingsland", server, () => Bridge.LatencyText);

        public static Process StartDirect(DirectServer server) =>
            StartGame(server.GameFolder, server.Host, server.Port, server.Account,
                server.Name.Length > 0 ? server.Name : "Direct server", server.Address);

        private static Process StartGame(string folder, string host, int port, string account, string world,
            string? server, Func<string>? latency = null)
        {
            // Remastery Grade 4: grass, flowers and scenery seen from afar; Grade 6: anisotropic filtering and cloud shadows on (ui\GamePreferences.cs).
            MODAC2.UI.GamePreferences.RaiseNatureDistances(folder);
            MODAC2.UI.GamePreferences.SkipConfigurationWindow(); // no Configuration window waiting for OK at each start (2 December 2026)
            var info = new ProcessStartInfo(Path.Combine(folder, "ac2client.exe"))
            {
                WorkingDirectory = folder, UseShellExecute = true
            };
            foreach (var argument in new[] { "--host", host, "--port", port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "--account", account, "--rodat", "on" }) info.ArgumentList.Add(argument);
            var game = Process.Start(info) ?? throw new InvalidOperationException("The game did not start.");
            MODAC2.UI.GameWindowTitle.RaisePriority(game); // the game first on this PC (5 December 2026)
            var current = Updater.Current;
            MODAC2.UI.GameWindowTitle.Track(game, current.Version.ToString(), current.Build.ToString(), world, server, latency);
            return game;
        }
    }
}
