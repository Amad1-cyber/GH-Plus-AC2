using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using MODAC2.Online;

namespace MODAC2;

/// <summary>
/// Fetches and checks <c>cloudflared</c>, the program that opens a Cloudflare quick tunnel. A fixed release is pinned
/// with the SHA-256 Cloudflare publishes in that release's notes; anything else is discarded.
/// Nothing sent from here names this program: the request carries a plain browser user agent.
/// </summary>
internal static class Cloudflared
{
    public const string Version = "2026.11.2";
    private const string Sha256 = "555b46c85582461d189cac30d14ad05480d612613801be9f110b8ce08c5b2113";
    private const long ExpectedBytes = 55_470_800;

    private static string DownloadUrl =>
        $"https://github.com/cloudflare/cloudflared/releases/download/{Version}/cloudflared-windows-amd64.exe";

    public static string ExePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppInfo.Name, "cloudflared", Version, "cloudflared.exe");

    public static bool IsInstalled() =>
        File.Exists(ExePath) && HashOf(ExePath).Equals(Sha256, StringComparison.OrdinalIgnoreCase);

    private static string HashOf(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    /// <summary>Returns the path of a verified cloudflared, downloading it first if needed.</summary>
    public static async Task<string> EnsureAsync(Action<string> progress, CancellationToken cancel)
    {
        if (IsInstalled()) return ExePath;
        Directory.CreateDirectory(Path.GetDirectoryName(ExePath)!);
        var part = ExePath + ".part";

        progress("Downloading cloudflared (about 53 MB, once)...");
        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
        using var response = await http.GetAsync(DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancel);
        response.EnsureSuccessStatusCode();

        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long total = 0, nextReport = 0;
        await using (var source = await response.Content.ReadAsStreamAsync(cancel))
        await using (var target = File.Create(part))
        {
            var buffer = new byte[81920];
            int read;
            while ((read = await source.ReadAsync(buffer, cancel)) > 0)
            {
                total += read;
                if (total > ExpectedBytes + 1_000_000)
                    throw new InvalidDataException("The download is larger than the published file.");
                hasher.AppendData(buffer, 0, read);
                await target.WriteAsync(buffer.AsMemory(0, read), cancel);
                if (total >= nextReport)
                {
                    progress($"Downloading cloudflared... {total / 1_048_576} of {ExpectedBytes / 1_048_576} MB");
                    nextReport = total + 5_000_000;
                }
            }
        }

        if (!Convert.ToHexString(hasher.GetHashAndReset()).Equals(Sha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(part);
            throw new InvalidDataException("The downloaded program did not match its published checksum, so it was discarded.");
        }
        File.Move(part, ExePath, overwrite: true);
        progress("cloudflared downloaded and verified.");
        return ExePath;
    }
}

/// <summary>Starting and stopping the helper programs (the bridge and cloudflared) and finding free ports.</summary>
internal static class Helpers
{
    public static Process Start(string exe, string arguments, Action<string> onLine) => Start(exe, arguments, "", onLine);

    /// <summary>Starts a helper; a non-empty <paramref name="password"/> reaches a joining bridge as BRIDGE_PASSWORD.</summary>
    public static Process Start(string exe, string arguments, string password, Action<string> onLine)
    {
        var info = new ProcessStartInfo(exe, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(exe)!
        };
        info.Environment.Remove("BRIDGE_PASSWORD");
        if (password.Length > 0) info.Environment["BRIDGE_PASSWORD"] = password;
        var process = new Process { StartInfo = info, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) onLine(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) onLine(e.Data); };
        process.Start();
        ChildProcesses.Adopt(process);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return process;
    }

    /// <summary>Our own programs end when asked ("stop" on standard input); anything else is ended outright.</summary>
    public static void Stop(Process? process, bool polite = true)
    {
        if (process is null) return;
        try
        {
            if (!process.HasExited)
            {
                if (polite)
                    try { process.StandardInput.WriteLine("stop"); process.StandardInput.Flush(); }
                    catch (Exception ex) when (ex is IOException or InvalidOperationException) { }
                if (!polite || !process.WaitForExit(3000)) process.Kill(entireProcessTree: true);
                process.WaitForExit(3000);
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
        process.Dispose();
    }

    public static int FreeTcpPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    /// <summary>The first port from <paramref name="preferred"/> up whose pair (port and port + 1) is free for UDP.</summary>
    public static int FreeUdpPair(int preferred)
    {
        for (var port = preferred; port < preferred + 60 && port < 65000; port += 2)
            if (Lan.UdpListeners(port).Count == 0 && Lan.UdpListeners(port + 1).Count == 0) return port;
        throw new InvalidOperationException("No free UDP port pair was found.");
    }
}

/// <summary>
/// www.mod-ac2.net's tunnel on this PC: a named Cloudflare tunnel whose DNS record sends www.mod-ac2.net to it, made once by
/// <c>site\setup-tunnel.ps1</c> (its details in <c>%LOCALAPPDATA%\MOD-AC2S\site\tunnel.json</c>, its credentials beside them,
/// never in the OneDrive folder). The site's Worker runs in front of it and passes on only the world's <c>/b</c>.
/// </summary>
internal sealed class SiteTunnel
{
    public string Tunnel { get; init; } = "";
    public string Name { get; init; } = "";
    public string Hostname { get; init; } = "";
    public string Credentials { get; init; } = "";

    public static string Folder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppInfo.Name, "site");

    public static string FilePath => Path.Combine(Folder, "tunnel.json");

    public static SiteTunnel? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            var site = System.Text.Json.JsonSerializer.Deserialize<SiteTunnel>(File.ReadAllText(FilePath));
            return site is not null && Guid.TryParse(site.Tunnel, out _) && File.Exists(site.Credentials) &&
                   site.Hostname.Equals(TunnelLink.SiteHost, StringComparison.OrdinalIgnoreCase) ? site : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { return null; }
    }

    /// <summary>
    /// cloudflared's settings for one run: the world's two paths on the site's hostname (the game's <c>/b</c> and the plain
    /// answer at <c>/</c> the site's status light asks for) to the bridge on this PC; anything else is refused at the tunnel.
    /// </summary>
    public string WriteConfig(int httpPort)
    {
        static string Quoted(string text) => "'" + text.Replace("'", "''") + "'";
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, "run.yml");
        File.WriteAllText(path,
            $"tunnel: {Tunnel}\n" +
            $"credentials-file: {Quoted(Credentials)}\n" +
            "ingress:\n" +
            $"  - hostname: {Hostname}\n    path: {Quoted("^" + TunnelLink.Path + "$")}\n    service: http://127.0.0.1:{httpPort}\n" +
            $"  - hostname: {Hostname}\n    path: {Quoted("^/$")}\n    service: http://127.0.0.1:{httpPort}\n" +
            "  - service: http_status:404\n");
        return path;
    }
}

/// <summary>
/// The hosting side of the online world: a bridge in front of the running server, and a Cloudflare tunnel to the bridge.
/// Mod-AC2: the named tunnel that www.mod-ac2.net leads to, and nowhere else. GH+ AC2 (the open edition): a temporary
/// Cloudflare address (a quick tunnel) with a fresh code each time.
/// </summary>
internal sealed class OnlineHost
{
    private Process? _bridge, _tunnel;

    public string? PublicAddress { get; private set; }
    public string? JoinLink { get; private set; }
    public bool IsOpen => _bridge is { HasExited: false } && _tunnel is { HasExited: false };

    public async Task<string> OpenAsync(int gamePort, Action<string> log, Action<string> status, CancellationToken cancel, string? serverPath = null)
    {
        Close();
        var serverExe = serverPath ?? Settings.BundledServerPath;
        if (!File.Exists(serverExe)) throw new FileNotFoundException("The bundled server program was not found.", serverExe);
        var cloudflared = await Cloudflared.EnsureAsync(status, cancel);
#if OPEN_EDITION
        var token = TunnelLink.NewToken();
#else
        var site = SiteTunnel.Load() ?? throw new InvalidOperationException(
            $"{TunnelLink.SiteHost} is not set up on this PC yet. Run site\\setup-tunnel.ps1 once (Cloudflare asks you to authorize it " +
            "in your browser), then press Host online again.");
        var token = TunnelLink.SiteCode;
#endif
        var httpPort = Helpers.FreeTcpPort();

        status("Starting the bridge...");
        var listening = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        // Passwords on: each account's password is checked by the bridge (accounts.json beside the bundled server's characters).
        // Players on this PC's own network join directly (--lan-port, Networking grade 3): no trip out to Cloudflare and back.
        _bridge = Helpers.Start(serverExe, $"--tunnel-host --token {token} --port {gamePort} --tunnel-port {httpPort} --lan-port {TunnelLink.LanPort} --passwords on", line =>
        {
            log("[bridge] " + line);
            if (line.Contains(TunnelLink.HostListeningText)) listening.TrySetResult(true);
        });
        _bridge.Exited += (_, _) => listening.TrySetResult(false);
        if (await Task.WhenAny(listening.Task, Task.Delay(TimeSpan.FromSeconds(10), cancel)) != listening.Task || !listening.Task.Result)
            throw new InvalidOperationException("The bridge did not start. See the log.");

#if OPEN_EDITION
        status("Opening a Cloudflare tunnel...");
        var reported = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _tunnel = Helpers.Start(cloudflared, $"tunnel --url http://127.0.0.1:{httpPort} --no-autoupdate", line =>
        {
            log("[tunnel] " + line);
            if (TunnelLink.FindQuickTunnelUrl(line) is { } url) reported.TrySetResult(url);
        });
        _tunnel.Exited += (_, _) => reported.TrySetException(
            new InvalidOperationException("cloudflared stopped before it reported an address. See the log."));
        if (await Task.WhenAny(reported.Task, Task.Delay(TimeSpan.FromSeconds(60), cancel)) != reported.Task)
            throw new TimeoutException("Cloudflare did not report an address within a minute.");
        PublicAddress = await reported.Task;
        JoinLink = TunnelLink.Build(PublicAddress, token);
        return JoinLink;
#else
        status($"Connecting {site.Hostname} to this PC...");
        var connected = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _tunnel = Helpers.Start(cloudflared, $"tunnel --no-autoupdate --config \"{site.WriteConfig(httpPort)}\" run {site.Tunnel}", line =>
        {
            log("[tunnel] " + line);
            if (line.Contains("Registered tunnel connection", StringComparison.Ordinal)) connected.TrySetResult(true);
        });
        _tunnel.Exited += (_, _) => connected.TrySetException(
            new InvalidOperationException("cloudflared stopped before the tunnel connected. See the log."));
        if (await Task.WhenAny(connected.Task, Task.Delay(TimeSpan.FromSeconds(60), cancel)) != connected.Task)
            throw new TimeoutException($"Cloudflare did not connect {site.Hostname} within a minute.");
        await connected.Task;

        PublicAddress = $"https://{site.Hostname}";
        JoinLink = TunnelLink.SiteLink;
        return JoinLink;
#endif
    }

    /// <summary>
    /// Whether the world answers at its address: the site's status (its Worker asks the world through the tunnel), or the
    /// bridge's own plain answer where no site runs in front. A fresh connection can take a little while.
    /// </summary>
    public static async Task<bool> IsReachableAsync(string address, CancellationToken cancel, int attempts = 20)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
        var paths = Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Host.Equals(TunnelLink.SiteHost, StringComparison.OrdinalIgnoreCase)
            ? new[] { "/status" } : new[] { "/status", "/" };
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            foreach (var path in paths)
            {
                try
                {
                    using var response = await http.GetAsync(address + path, cancel);
                    var body = (await response.Content.ReadAsStringAsync(cancel)).Trim();
                    if (response.IsSuccessStatusCode && (body == "ok" || body.Replace(" ", "").Contains("\"online\":true"))) return true;
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancel.IsCancellationRequested) { }
            }
            if (attempt + 1 < attempts) await Task.Delay(2000, cancel);
        }
        return false;
    }

    public void Close()
    {
        Helpers.Stop(_tunnel, polite: false);
        Helpers.Stop(_bridge);
        _tunnel = _bridge = null;
        PublicAddress = JoinLink = null;
    }
}

/// <summary>
/// The world this PC put in Cloudflare's cloud (<c>cloud\deploy.ps1</c> writes <c>%LOCALAPPDATA%\MOD-AC2S\cloud-world.json</c>,
/// outside the OneDrive-synced project folder because it holds the admin token): its join link, and where the host's
/// commands go (HTTPS POST, one line, with the admin token).
/// </summary>
internal sealed class CloudWorldLink
{
    public string Link { get; init; } = "";
    public string HostUrl { get; init; } = "";
    public string AdminToken { get; init; } = "";
    public string Domain { get; init; } = "";

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppInfo.Name, "cloud-world.json");

    public static CloudWorldLink? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            var world = System.Text.Json.JsonSerializer.Deserialize<CloudWorldLink>(File.ReadAllText(FilePath));
            return world is { Link.Length: > 0, HostUrl.Length: > 0, AdminToken.Length: >= 16 } && TunnelLink.TryParse(world.Link, out _, out _) ? world : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { return null; }
    }

    /// <summary>Runs a host command in the cloud world and returns what it answered (or why it could not).</summary>
    public async Task<string> SendHostCommandAsync(string command, CancellationToken cancel)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
        using var request = new HttpRequestMessage(HttpMethod.Post, HostUrl) { Content = new StringContent(command) };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", AdminToken);
        using var response = await http.SendAsync(request, cancel);
        var text = await response.Content.ReadAsStringAsync(cancel);
        return response.IsSuccessStatusCode ? text : $"The cloud world refused the command ({(int)response.StatusCode}): {text}";
    }
}

/// <summary>The visiting side: a bridge that listens on this PC's loopback where the game is pointed.</summary>
internal sealed class OnlineGuest
{
    private Process? _bridge;
    private volatile bool _connected;

    public int LocalPort { get; private set; }
    public bool IsConnected => _connected && _bridge is { HasExited: false };

    /// <summary>The latency meter's words for the game's caption ("LAN 3 ms" or "34 ms"), read from the join bridge's "[latency]" lines (Networking grade 3).</summary>
    public static string LatencyText { get; private set; } = "";

    /// <summary>Connects to the host, signing in as <paramref name="account"/>, and returns the local UDP port the game should use.</summary>
    public async Task<int> JoinAsync(string link, int preferredPort, string account, string password, Action<string> log, CancellationToken cancel)
    {
        Leave();
        if (!TunnelLink.TryParse(link, out var endpoint, out _) || !TunnelLink.IsAllowedWorld(endpoint))
            throw new FormatException(TunnelLink.OpenEdition ? "Enter an encrypted world link." : $"Kingsland is available only at {TunnelLink.SiteHost}.");
        var serverExe = Settings.BundledServerPath;
        if (!File.Exists(serverExe)) throw new FileNotFoundException("The bundled server program was not found.", serverExe);

        var port = Helpers.FreeUdpPair(preferredPort);
        var outcome = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var lastWarning = "";
        // The password goes to the bridge through its environment, never on the command line other programs can read.
        _bridge = Helpers.Start(serverExe, $"--join \"{link.Trim()}\" --port {port} --account {account}", password, line =>
        {
            // "[latency] 3 LAN": the meter's reading, for the game's caption; not a line for the log.
            if (line.Contains("[latency] ", StringComparison.Ordinal) && line[(line.IndexOf("[latency] ", StringComparison.Ordinal) + 10)..].Split(' ') is [var ms, var way, ..] && int.TryParse(ms, out var value))
            { LatencyText = way == "LAN" ? $"LAN {value} ms" : $"{value} ms"; return; }
            log("[join] " + line);
            if (line.Contains(TunnelLink.JoinedText)) { _connected = true; outcome.TrySetResult(null); }
            else if (line.Contains("WARNING")) lastWarning = line[(line.IndexOf("WARNING", StringComparison.Ordinal) + 8)..];
        });
        _bridge.Exited += (_, _) =>
        {
            _connected = false;
            outcome.TrySetResult(lastWarning.Length > 0 ? lastWarning : "The bridge stopped.");
        };

        if (await Task.WhenAny(outcome.Task, Task.Delay(TimeSpan.FromSeconds(25), cancel)) != outcome.Task)
        {
            Leave();
            throw new TimeoutException("Could not reach the online world in time.");
        }
        if (outcome.Task.Result is { } failure)
        {
            Leave();
            throw new InvalidOperationException(failure);
        }
        LocalPort = port;
        return port;
    }

    public void Leave()
    {
        Helpers.Stop(_bridge);
        _bridge = null;
        _connected = false; LatencyText = "";
    }
}
