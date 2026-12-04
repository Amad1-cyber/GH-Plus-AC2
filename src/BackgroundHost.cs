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

    /// <summary>
    /// The only pipe command that ends a host (0.4.55, your "the server should be on 24/7, nothing can shut it down unless I
    /// command it to shut down here in VS Code"). Only <see cref="ShutdownAsync"/> sends it, from <c>MOD-AC2S.exe --host-stop
    /// --ordered</c>: the VS Code tasks (tools\Kingsland.ps1), or Claude when you order it there. The old word "stop", which
    /// earlier launchers' Stop button and their newer-build restart sent, is refused.
    /// </summary>
    internal const string ShutdownCommand = "shutdown ordered in VS Code";

    /// <summary>The first build whose host refuses "stop" and knows <see cref="ShutdownCommand"/> (0.4.55).</summary>
    private const int FirstOrderedBuild = 82;

    /// <summary>
    /// The note an ordered shutdown leaves beside the settings. While it is there the automatic starts (Windows sign-in, the
    /// 24/7 task, opening the launcher) leave Kingsland off; a start you ask for (Play, Start, --host-start) removes it.
    /// </summary>
    internal static string StoppedNote(string settingsPath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(settingsPath))!, "host-stopped.json");

    internal static bool StoppedOnOrder(string? settingsPath = null) => File.Exists(StoppedNote(settingsPath ?? Settings.FilePath));

    /// <summary>The ordered shutdown: leaves the note, asks the host to end, and waits for it. Null when no host answered.</summary>
    internal static async Task<HostingStatus?> ShutdownAsync(string? settingsPath = null, int waitMs = 30000)
    {
        settingsPath ??= Settings.FilePath;
        File.WriteAllText(StoppedNote(settingsPath), JsonSerializer.Serialize(new { Stopped = DateTime.Now, By = "a shutdown ordered in VS Code" }));
        var status = await RequestAsync(ShutdownCommand, settingsPath).ConfigureAwait(false);
        // A host from before build 82 knows only the old word (and still obeys it), so the ordered shutdown says that too.
        if (status is not null && int.TryParse(status.Build, out var build) && build < FirstOrderedBuild)
            await RequestAsync("stop", settingsPath).ConfigureAwait(false);
        if (status is not null)
            try { using var host = Process.GetProcessById(status.HostPid); host.WaitForExit(waitMs); }
            catch (ArgumentException) { /* already gone */ }
            catch (InvalidOperationException) { /* already gone */ }
        return status;
    }

    internal static async Task<HostingStatus> EnsureAsync(bool online, Action<string> progress, CancellationToken cancel,
        string? settingsPath = null, bool startOnline = true)
    {
        settingsPath ??= Settings.FilePath;
        // Every caller is a start someone asked for (Play, Start, Always online's Turn on, --host-start), so an earlier ordered
        // shutdown's note goes: the automatic starts may bring Kingsland back again.
        try { File.Delete(StoppedNote(settingsPath)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        var current = await RequestAsync("status", settingsPath).ConfigureAwait(false);
        // 24/7 (0.4.55): a host from an older build keeps running. It moves to a newer build only when you order a restart in
        // VS Code (tools\Kingsland.ps1 restart); 0.4.53 and 0.4.54 stopped it here, which ended the world for everyone.
        if (current is not null && IsOlder(current))
            progress($"Kingsland keeps running {current.Version} build {current.Build} around the clock; it moves to " +
                $"{AppInfo.VersionNumber} build {AppInfo.BuildNumber} only when you order a restart in VS Code.");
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
        // 24/7 (0.4.55): while Kingsland runs, Windows does not put the PC to sleep when it is idle (the screen may still turn
        // off). This thread waits for the host until it ends, so the request lasts exactly as long as the host.
        if (online) SetThreadExecutionState(EsContinuous | EsSystemRequired);
        try { new Supervisor(settingsPath, online).RunAsync().GetAwaiter().GetResult(); return 0; }
        finally
        {
            if (online) SetThreadExecutionState(EsContinuous);
            mutex.ReleaseMutex();
        }
    }

    /// <summary>
    /// The automatic starts (0.4.55): Windows sign-in (<c>--online</c>) and the 24/7 task (<c>--host-keepalive</c>). They host
    /// Kingsland unless a shutdown was ordered in VS Code since the last start someone asked for.
    /// </summary>
    internal static int RunAutomatically(string settingsPath, bool online = true) =>
        StoppedOnOrder(settingsPath) ? 0 : Run(settingsPath, online);

    private const uint EsContinuous = 0x80000000, EsSystemRequired = 0x00000001;

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint flags);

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
#if !OPEN_EDITION
                            // Kingsland's public address, which the game is told on arrival (0.4.55).
                            if (_alwaysPublic) args += " --address " + TunnelLink.SiteHost;
#endif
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
                    // 24/7 (0.4.55): any failure is retried. Before, an error of a kind not listed here ended the host, and
                    // with it Kingsland, until someone started it again.
                    catch (Exception ex)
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
                    var ordered = command == ShutdownCommand;
                    if (ordered) Log("A shutdown was ordered in VS Code: Kingsland is stopping.");
                    else if (command == "stop")
                        Log("A stop request was refused: Kingsland runs around the clock and stops only when you order a shutdown in VS Code.");
                    else if (command == "online") _wantOnline = true;
                    else if (command == "offline" && !_alwaysPublic) _wantOnline = false;
                    else if (command.StartsWith("command ", StringComparison.Ordinal) &&
                        !command.Any(char.IsControl) && _server is { HasExited: false })
                    {
                        // The server's own "stop" (its console word) would end the world for everyone; it is refused here.
                        if (IsServerStop(command[8..]))
                            Log("The server command \"stop\" was refused: Kingsland stops only when you order a shutdown in VS Code.");
                        else lock (_gate) { _server.StandardInput.WriteLine(command[8..]); _server.StandardInput.Flush(); }
                    }
                    await writer.WriteLineAsync(JsonSerializer.Serialize(Snapshot()).AsMemory(), timeout.Token);
                    if (ordered) _stop.Cancel();
                }
                catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
                catch (Exception)
                {
                    // A broken or impatient caller; the pipe is opened again for the next one (never a busy loop).
                    try { await Task.Delay(200, _stop.Token); }
                    catch (OperationCanceledException) { }
                }
            }
        }
    }

    /// <summary>The server console's own "stop" (as the server reads it: a leading byte-order mark and spaces ignored).</summary>
    internal static bool IsServerStop(string line) =>
        line.Trim().TrimStart((char)0xFEFF).Trim().Equals("stop", StringComparison.OrdinalIgnoreCase);
}
