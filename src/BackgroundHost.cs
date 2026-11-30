using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MODAC2.Online;

namespace MODAC2;

internal sealed record HostingLine(long Id, string Text);
internal sealed record HostingStatus(int HostPid, int ServerPid, bool Running, bool Online, string State,
    string Version, string Build, HostingLine[] Lines);

/// <summary>A separate, hidden process owns Kingsland. Launcher windows connect through a private Windows pipe.</summary>
internal static class BackgroundHost
{
    internal static string Key(string settingsPath) => "MODAC2-Kingsland-" + Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(Path.GetFullPath(settingsPath).ToUpperInvariant())))[..24];

    internal static async Task<HostingStatus?> RequestAsync(string command, string? settingsPath = null, int timeoutMs = 1500)
    {
        using var timeout = new CancellationTokenSource(timeoutMs);
        try
        {
            using var pipe = new NamedPipeClientStream(".", Key(settingsPath ?? Settings.FilePath), PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(timeout.Token).ConfigureAwait(false);
            using var reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, true);
            using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 4096, true) { AutoFlush = true };
            await writer.WriteLineAsync(command.AsMemory(), timeout.Token).ConfigureAwait(false);
            var answer = await reader.ReadLineAsync(timeout.Token).ConfigureAwait(false);
            return answer is null ? null : JsonSerializer.Deserialize<HostingStatus>(answer);
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or UnauthorizedAccessException or JsonException) { return null; }
    }

    /// <summary>True when a running host was started by an older MOD-AC2S than this one (its server keeps that build's code).</summary>
    internal static bool IsOlder(HostingStatus status) =>
        int.TryParse(status.Build, out var running) && int.TryParse(AppInfo.BuildNumber, out var mine) && running < mine;

    internal static async Task<HostingStatus> EnsureAsync(bool online, Action<string> progress, CancellationToken cancel,
        string? settingsPath = null, bool startOnline = true)
    {
        settingsPath ??= Settings.FilePath;
        var current = await RequestAsync("status", settingsPath).ConfigureAwait(false);
        // 0.4.53: a host started by an older MOD-AC2S kept running that build's server whatever launcher joined it, so a new
        // build's fixes never reached the game until the host was stopped by hand (your reports from 14:31 to 18:24 all came
        // from build 71). A newer launcher now stops the older host, waits for it to finish, and starts its own.
        if (current is not null && IsOlder(current))
        {
            progress($"Kingsland is running an older build ({current.Version} build {current.Build}); restarting it as {AppInfo.VersionNumber} build {AppInfo.BuildNumber}...");
            await RequestAsync("stop", settingsPath).ConfigureAwait(false);
            try
            {
                using var old = Process.GetProcessById(current.HostPid);
                if (!old.WaitForExit(30000)) progress("The older host is still stopping...");
            }
            catch (ArgumentException) { /* already gone */ }
            catch (InvalidOperationException) { /* already gone */ }
            current = null;
        }
        if (current is null)
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!)
            { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = AppContext.BaseDirectory };
            start.ArgumentList.Add("--host-background");
            start.ArgumentList.Add("--host-settings"); start.ArgumentList.Add(Path.GetFullPath(settingsPath));
            if (!startOnline) start.ArgumentList.Add("--host-local");
            // Deliberately not adopted by ChildProcesses: closing any launcher must leave the host running.
            using var process = Process.Start(start) ?? throw new IOException("The background host could not start.");
        }
        string? last = null;
        var until = DateTime.UtcNow.AddSeconds(100);
        var requested = false;
        while (DateTime.UtcNow < until)
        {
            cancel.ThrowIfCancellationRequested();
            var status = await RequestAsync(online && !requested ? "online" : "status", settingsPath).ConfigureAwait(false);
            if (status is not null)
            {
                requested = true;
                if (status.State != last) { progress(status.State); last = status.State; }
                if (status.Running && (!online || status.Online)) return status;
            }
            await Task.Delay(500, cancel).ConfigureAwait(false);
        }
        throw new TimeoutException("Kingsland is still starting in the background. " + last + " Details: host.log beside the launcher.");
    }

    internal static int Run(string settingsPath, bool online = true)
    {
        using var mutex = new Mutex(false, @"Local\" + Key(settingsPath));
        try { if (!mutex.WaitOne(0)) return 0; }
        catch (AbandonedMutexException) { /* recover from a stopped previous host */ }
        try { new Supervisor(settingsPath, online).RunAsync().GetAwaiter().GetResult(); return 0; }
        finally { mutex.ReleaseMutex(); }
    }

    private sealed class Supervisor(string settingsPath, bool online)
    {
        private readonly Settings _settings = Settings.ReadAt(settingsPath);
        private readonly CancellationTokenSource _stop = new();
        private readonly OnlineHost _online = new();
        private readonly object _gate = new();
        private readonly Queue<HostingLine> _lines = new();
        private long _sequence;
        private Process? _server;
        private volatile bool _wantOnline = online;
        /// <summary>
        /// A host started online (every real one) stays public at www.mod-ac2.net until it is stopped: it refuses "offline"
        /// (0.4.54, your "force the game server to be public, not LAN"). Only a host started with --host-local (the tests') can be
        /// switched either way.
        /// </summary>
        private readonly bool _alwaysPublic = online;
        private volatile HostingStatus _status = new(Environment.ProcessId, 0, false, false, "Starting Kingsland...",
            AppInfo.VersionNumber, AppInfo.BuildNumber, []);
        private string LogPath => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(settingsPath))!, "host.log");

        private void Log(string text)
        {
            lock (_gate)
            {
                var line = $"{DateTime.Now:HH:mm:ss}  {text}";
                _lines.Enqueue(new(++_sequence, line));
                while (_lines.Count > 128) _lines.Dequeue();
                try
                {
                    if (File.Exists(LogPath) && new FileInfo(LogPath).Length > (8 << 20)) File.Move(LogPath, LogPath + ".old", true);
                    File.AppendAllText(LogPath, line + Environment.NewLine);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }

        private void Publish(string state, bool running, bool online)
        {
            var pid = running && _server is not null ? _server.Id : 0;
            _status = new(Environment.ProcessId, pid, running, online, state, AppInfo.VersionNumber, AppInfo.BuildNumber, []);
        }

        private HostingStatus Snapshot()
        {
            lock (_gate) return _status with { Lines = _lines.ToArray() };
        }

        internal async Task RunAsync()
        {
            var listener = ListenAsync();
            var retry = 2;
            var healthAt = DateTime.UtcNow;
            var missedHealth = 0;
            Log($"Kingsland background host: {AppInfo.VersionLine}. Closing MODAC2 leaves this host running.");
            try
            {
                while (!_stop.IsCancellationRequested)
                {
                    try
                    {
                        var settings = _settings;
                        if (_server is not { HasExited: false })
                        {
                            if (_server is not null)
                            {
                                Log($"Server exited ({_server.ExitCode}); restarting Kingsland.");
                                _online.Close(); _server.Dispose(); _server = null;
                            }
                            Publish("Starting the Kingsland server...", false, false);
                            if (!File.Exists(settings.ServerPath)) throw new FileNotFoundException("Server program not found.", settings.ServerPath);
                            if (Lan.UdpListeners(settings.Port).Count != 0 || Lan.UdpListeners(settings.Port + 1).Count != 0)
                                throw new IOException($"UDP {settings.Port}/{settings.Port + 1} is already in use. Stop the old host first.");
                            var world = WorldCopy.DefaultDirectory;
                            if (!WorldCopy.IsComplete(settings.GameDir, world))
                                await Task.Run(() => WorldCopy.Install(settings.GameDir, world, Log, _stop.Token));
                            var args = settings.ServerArgs.Replace("{ip}", "127.0.0.1").Replace("{port}", settings.Port.ToString())
                                .Replace("{gamedir}", settings.GameDir).Replace("{worlddir}", world);
                            var info = new ProcessStartInfo(Path.GetFullPath(settings.ServerPath), args)
                            {
                                UseShellExecute = false, CreateNoWindow = true,
                                WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(settings.ServerPath))!,
                                RedirectStandardInput = true, StandardInputEncoding = new UTF8Encoding(false),
                                RedirectStandardOutput = true, RedirectStandardError = true
                            };
                            _server = new Process { StartInfo = info };
                            _server.OutputDataReceived += (_, e) => { if (e.Data is not null) Log("[server] " + e.Data); };
                            _server.ErrorDataReceived += (_, e) => { if (e.Data is not null) Log("[server] " + e.Data); };
                            _server.Start(); ChildProcesses.Adopt(_server);
                            _server.BeginOutputReadLine(); _server.BeginErrorReadLine();
                            Log($"Started server PID {_server.Id}.");
                            var readyBy = DateTime.UtcNow.AddSeconds(45);
                            while (!_server.HasExited && DateTime.UtcNow < readyBy &&
                                (Lan.UdpListeners(settings.Port).Count == 0 || Lan.UdpListeners(settings.Port + 1).Count == 0))
                                await Task.Delay(250, _stop.Token);
                            if (_server.HasExited || Lan.UdpListeners(settings.Port).Count == 0 || Lan.UdpListeners(settings.Port + 1).Count == 0)
                                throw new IOException("The server did not become ready.");
                        }
                        if (!_wantOnline)
                        {
                            if (_online.IsOpen) { _online.Close(); Log("Online sharing stopped by the host."); }
                            Publish("Server running; online sharing stopped.", true, false);
                        }
                        else if (!_online.IsOpen)
                        {
                            Publish("Server ready; connecting the Kingsland tunnel...", true, false);
                            await _online.OpenAsync(settings.Port, Log, text => Publish(text, true, false), _stop.Token, settings.ServerPath);
                            // The website, rather than the presence of cloudflared alone, confirms public availability.
                            Publish("Tunnel connected; checking the website...", true, false);
                            if (!await OnlineHost.IsReachableAsync("https://" + TunnelLink.SiteHost, _stop.Token, attempts: 3))
                                throw new IOException("The tunnel connected but the website still reports offline.");
                            Log("Kingsland is online at " + TunnelLink.SiteHost + ".");
                            Publish("Kingsland is online. Hosting continues when the launcher closes.", true, true);
                            healthAt = DateTime.UtcNow.AddSeconds(30); missedHealth = 0;
                        }
                        else if (DateTime.UtcNow >= healthAt)
                        {
                            var reachable = await OnlineHost.IsReachableAsync("https://" + TunnelLink.SiteHost, _stop.Token, attempts: 1);
                            healthAt = DateTime.UtcNow.AddSeconds(30);
                            missedHealth = reachable ? 0 : missedHealth + 1;
                            Publish(reachable ? "Kingsland is online. Hosting continues when the launcher closes."
                                : "The website has not answered; checking the connection...", true, reachable);
                            if (missedHealth >= 3) throw new IOException("The website stopped reaching Kingsland; reconnecting the tunnel.");
                        }
                        retry = 2;
                        await Task.Delay(1000, _stop.Token);
                    }
                    catch (OperationCanceledException) when (_stop.IsCancellationRequested) { break; }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or
                        System.ComponentModel.Win32Exception or HttpRequestException or TimeoutException or OperationCanceledException or ArgumentException)
                    {
                        _online.Close();
                        if (_server is { HasExited: false } server && Lan.UdpListeners(_settings.Port).Count == 0)
                        { Helpers.Stop(server); _server = null; }
                        var running = _server is { HasExited: false };
                        var message = ex.Message + $" Retrying in {retry} seconds.";
                        Log(message); Publish(message, running, false);
                        try { await Task.Delay(TimeSpan.FromSeconds(retry), _stop.Token); }
                        catch (OperationCanceledException) { break; }
                        retry = Math.Min(60, retry * 2);
                    }
                }
            }
            finally
            {
                _stop.Cancel(); _online.Close(); Helpers.Stop(_server); _server = null;
                Publish("Kingsland stopped.", false, false); Log("Kingsland stopped by the host.");
                await listener;
            }
        }

        private async Task ListenAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                try
                {
                    using var pipe = new NamedPipeServerStream(Key(settingsPath), PipeDirection.InOut, 1,
                        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await pipe.WaitForConnectionAsync(_stop.Token);
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                    timeout.CancelAfter(3000);
                    using var reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, true);
                    using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 4096, true) { AutoFlush = true };
                    var command = await reader.ReadLineAsync(timeout.Token);
                    if (command is null || command.Length > 2048) continue;
                    if (command == "online") _wantOnline = true;
                    else if (command == "offline" && !_alwaysPublic) _wantOnline = false;
                    else if (command.StartsWith("command ", StringComparison.Ordinal) &&
                        !command.Any(char.IsControl) && _server is { HasExited: false })
                    {
                        lock (_gate) { _server.StandardInput.WriteLine(command[8..]); _server.StandardInput.Flush(); }
                    }
                    await writer.WriteLineAsync(JsonSerializer.Serialize(Snapshot()).AsMemory(), timeout.Token);
                    if (command == "stop") _stop.Cancel();
                }
                catch (Exception ex) when (ex is IOException or OperationCanceledException or InvalidOperationException) { }
            }
        }
    }
}
