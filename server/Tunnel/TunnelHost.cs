using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MODAC2.Online;

namespace MODAC2.Server;

/// <summary>
/// Carries the game's UDP datagrams over WebSockets so a Cloudflare quick tunnel (HTTP only) can reach this server.
/// Each remote player gets one UDP socket, so the server sees one stable source port per player for both of its ports.
/// A message is one datagram: a channel byte (0 = login port, 1 = game port) followed by the datagram.
/// <para>
/// Before any datagram passes, the player signs in (<see cref="BridgeAuth"/>): with <paramref name="passwords"/> on, each
/// account has a password (<see cref="AccountPasswords"/>, next to <paramref name="dataPath"/>), and banned accounts are turned
/// away with the reason. Afterwards the bridge only lets the game log in as the account that signed in, and only lets it
/// address the connection the server gave it, so one visitor cannot speak for another's connection.
/// </para>
/// </summary>
internal sealed class TunnelHost(int httpPort, string token, IPAddress serverAddress, int serverPort, bool passwords = false, string dataPath = "",
    string bind = "127.0.0.1", (string Token, Func<string, IReadOnlyList<string>> Run)? admin = null)
{
    /// <summary>Where a cloud world takes the host's commands (POST, one line, <c>Authorization: Bearer</c> the admin token).</summary>
    public const string AdminPath = "/h";

    private const int MaxSessions = 8;
    private const int MaxFailures = 5;
    private static readonly TimeSpan Lockout = TimeSpan.FromMinutes(5);
    private static readonly Regex AccountPattern = new(@"^[A-Za-z0-9_.\-]{1,32}$", RegexOptions.CultureInvariant);

    private readonly IPEndPoint _logon = new(serverAddress, serverPort);
    private readonly IPEndPoint _game = new(serverAddress, serverPort + 1);
    private readonly byte[] _token = Encoding.UTF8.GetBytes(token);
    private readonly string _data = Path.GetFullPath(dataPath.Length > 0 ? dataPath : Path.Combine(AppContext.BaseDirectory, "characters.json"));
    private readonly Dictionary<string, (int Failures, DateTime Until)> _failures = new(StringComparer.OrdinalIgnoreCase);
    private readonly AddressGuard _addresses = new(); // failed sign-ins and new accounts per visitor address (AddressGuard.cs)
    private int _sessions;

    private string Folder => Path.GetDirectoryName(_data)!;

    /// <summary>Runs until cancelled. Returns 0 on a clean stop, 1 if the address could not be opened.</summary>
    public async Task<int> RunAsync(CancellationToken cancel)
    {
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://{bind}:{httpPort}/");
        try { listener.Start(); }
        catch (HttpListenerException ex)
        {
            Log.Warn($"Could not listen on {bind}:{httpPort}: {ex.Message}");
            return 1;
        }
        Log.Info($"{TunnelLink.HostListeningText} on {bind}:{httpPort}; forwarding to UDP {serverPort} and {serverPort + 1} on {serverAddress}. " +
                 (passwords ? $"Passwords are on ({Path.Combine(Folder, "accounts.json")})." : "Passwords are off."));
        using var stop = cancel.Register(() => listener.Close());

        while (!cancel.IsCancellationRequested)
        {
            HttpListenerContext context;
            try { context = await listener.GetContextAsync(); }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException) { break; }
            _ = HandleAsync(context, cancel);
        }
        return 0;
    }

    private bool TokenMatches(string candidate) =>
        CryptographicOperations.FixedTimeEquals(_token, Encoding.UTF8.GetBytes(candidate));

    private async Task HandleAsync(HttpListenerContext context, CancellationToken cancel)
    {
        var counted = false;
        try
        {
            var request = context.Request;
            if (request.Url?.AbsolutePath == AdminPath)
            {
                await AnswerHostCommandAsync(context, cancel);
                return;
            }
            if (!request.IsWebSocketRequest || request.Url?.AbsolutePath != TunnelLink.Path)
            {
                // Someone opened the tunnel address in a browser: confirm something is there, nothing more.
                var body = "ok"u8.ToArray();
                context.Response.StatusCode = 200;
                context.Response.ContentType = "text/plain";
                context.Response.ContentLength64 = body.Length;
                await context.Response.OutputStream.WriteAsync(body, cancel);
                context.Response.Close();
                return;
            }

            var offered = (request.Headers["Sec-WebSocket-Protocol"] ?? "")
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            var chosen = offered.FirstOrDefault(p => p.StartsWith(TunnelLink.SubprotocolPrefix, StringComparison.Ordinal) &&
                                                     TokenMatches(p[TunnelLink.SubprotocolPrefix.Length..]));
            var address = request.Headers["CF-Connecting-IP"];
            var from = address ?? "an unknown address";
            if (_addresses.Blocked(address, DateTime.UtcNow) is { } wait)
            {
                context.Response.StatusCode = 429;
                context.Response.Close();
                Log.Warn($"Refused a tunnel connection from {from}: too many failed sign-ins from that address ({wait} minute(s) to wait).");
                return;
            }
            if (chosen is null)
            {
                _addresses.Failed(address, DateTime.UtcNow);
                context.Response.StatusCode = 403;
                context.Response.Close();
                Log.Warn($"Refused a tunnel connection from {from}: the join token was wrong or missing.");
                return;
            }
            if (Interlocked.Increment(ref _sessions) > MaxSessions)
            {
                Interlocked.Decrement(ref _sessions);
                context.Response.StatusCode = 503;
                context.Response.Close();
                Log.Warn($"Refused a tunnel connection from {from}: {MaxSessions} players are already connected.");
                return;
            }
            counted = true;

            var accepted = await context.AcceptWebSocketAsync(chosen, TimeSpan.FromSeconds(20));
            var socket = accepted.WebSocket;
            var account = await SignInAsync(socket, from, cancel, address);
            if (account is null)
            {
                if (socket.State == WebSocketState.Open)
                    try { await socket.CloseOutputAsync(WebSocketCloseStatus.PolicyViolation, "refused", CancellationToken.None); } catch (Exception) { }
                return;
            }
            Log.Info($"A remote player connected through the tunnel from {from}{(account.Length > 0 ? $" as '{account}'" : "")} ({_sessions} online).");
            await PumpAsync(socket, account, from, cancel);
            Log.Info($"The remote player from {from} left the tunnel.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.Warn($"A tunnel session ended: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            if (counted) Interlocked.Decrement(ref _sessions);
            try { context.Response.Abort(); } catch (Exception) { /* already closed */ }
        }
    }

    // ---- the host's commands (a cloud world has no console) -------------------------------------------------------------

    private async Task AnswerHostCommandAsync(HttpListenerContext context, CancellationToken cancel)
    {
        var request = context.Request;
        var from = request.Headers["CF-Connecting-IP"] ?? "an unknown address";
        var given = Encoding.UTF8.GetBytes(request.Headers["Authorization"] ?? "");
        int status;
        string body;
        if (admin is not { } host || request.HttpMethod != "POST" ||
            !CryptographicOperations.FixedTimeEquals(given, Encoding.UTF8.GetBytes("Bearer " + host.Token)))
        {
            status = 403; body = "refused";
            Log.Warn($"Refused a host command from {from}: the admin token was wrong or missing.");
        }
        else
        {
            using var reader = new StreamReader(request.InputStream, Encoding.UTF8);
            var command = (await reader.ReadToEndAsync(cancel)).Trim();
            if (command.Length is 0 or > 512 || command.Any(char.IsControl)) { status = 400; body = "Send one command line of at most 512 characters."; }
            else if (command.Equals("stop", StringComparison.OrdinalIgnoreCase)) { status = 400; body = "A cloud world is stopped from Cloudflare (wrangler), not by a command."; }
            else
            {
                Log.Info($"Host command from {from}: {command}");
                var lines = await Task.Run(() => host.Run(command), cancel);
                status = 200; body = string.Join("\n", lines);
            }
        }
        var bytes = Encoding.UTF8.GetBytes(body);
        context.Response.StatusCode = status;
        context.Response.ContentType = "text/plain; charset=utf-8";
        context.Response.ContentLength64 = bytes.Length;
        await context.Response.OutputStream.WriteAsync(bytes, cancel);
        context.Response.Close();
    }

    // ---- sign-in --------------------------------------------------------------------------------------------------------

    /// <summary>The account that signed in, "" when passwords are off, or null when the visitor was refused.</summary>
    private async Task<string?> SignInAsync(WebSocket socket, string from, CancellationToken cancel, string? address = null)
    {
        await BridgeAuth.SendAsync(socket, BridgeAuth.Hello, [passwords ? BridgeAuth.PasswordsRequired : (byte)0], cancel);
        if (!passwords) return "";

        async Task<string?> Refuse(string reason, string log)
        {
            Log.Warn($"Refused a tunnel connection from {from}: {log}");
            try { await BridgeAuth.SendResultAsync(socket, false, reason, cancel); }
            catch (Exception ex) when (ex is not OperationCanceledException) { /* the visitor has already gone */ }
            return null;
        }

        if (await BridgeAuth.ReceiveAsync(socket, cancel) is not { Kind: BridgeAuth.Account } named)
            return await Refuse("This world asks for a password.", "it did not sign in (joining needs MOD-AC2S 0.4.22 or later).");
        var account = Encoding.UTF8.GetString(named.Body).Trim();
        if (!AccountPattern.IsMatch(account))
        {
            _addresses.Failed(address, DateTime.UtcNow);
            return await Refuse("That account name cannot be used here (1 to 32 letters, digits, dot, dash or underscore).", "an unusable account name.");
        }
        if (LockedOut(account) is { } minutes)
            return await Refuse($"Too many wrong passwords for account '{account}'. Try again in {minutes} minute(s).", $"account '{account}' is locked after wrong passwords.");
        var bans = new BanList(Path.Combine(Folder, "bans.json")).Read();
        if (bans?.GetValueOrDefault(account) is { } ban)
            return await Refuse($"Account '{account}' is banned from this world{(ban.Reason.Length > 0 ? ": " + ban.Reason : ".")}", $"account '{account}' is banned.");

        var store = new AccountPasswords(Path.Combine(Folder, "accounts.json"));
        AccountPasswords.Entry? entry;
        try { entry = store.Find(account); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        { return await Refuse("The host's account file cannot be read. Ask the host to look at the server's log.", ex.Message); }
        var known = entry is { HasPassword: true };
        if (!known && !MayChoose(account, entry))
            return await Refuse($"Account '{account}' already has characters on this world but no password yet. Ask the host to use " +
                                "Password reset for it in Host controls, then join again; your password will be set then.",
                                $"account '{account}' has characters and no password (the host can allow it with: password reset {account}).");

        var nonce = RandomNumberGenerator.GetBytes(AccountPasswords.NonceBytes);
        var salt = known ? Convert.FromBase64String(entry!.Salt) : RandomNumberGenerator.GetBytes(AccountPasswords.SaltBytes);
        var iterations = known ? entry!.Iterations : AccountPasswords.Iterations;
        await BridgeAuth.SendAsync(socket, BridgeAuth.Challenge, [known ? (byte)1 : (byte)0, .. BitConverter.GetBytes(iterations), .. salt, .. nonce], cancel);
        var answer = await BridgeAuth.ReceiveAsync(socket, cancel);

        if (known)
        {
            if (answer is not { Kind: BridgeAuth.Proof } proof ||
                !AccountPasswords.Verify(Convert.FromBase64String(entry!.StoredKey), account, nonce, proof.Body))
            {
                Failed(account);
                _addresses.Failed(address, DateTime.UtcNow);
                return await Refuse($"Wrong password for account '{account}'.", $"a wrong password for account '{account}'.");
            }
            Succeeded(account);
            await BridgeAuth.SendResultAsync(socket, true, $"Signed in as '{account}'.", cancel);
            Log.Info($"'{account}' {BridgeAuth.SignedInText} from {from}.");
            return account;
        }
        if (answer is not { Kind: BridgeAuth.Claim } claim || claim.Body.Length != AccountPasswords.KeyBytes)
            return await Refuse("The password could not be set.", $"no password was chosen for account '{account}'.");
        if (!_addresses.MayClaim(address, DateTime.UtcNow))
            return await Refuse("Too many new accounts from your connection in the last hour. Try again later.",
                                $"a new account '{account}' was refused: {AddressGuard.MaxClaims} new accounts from that address within the hour.");
        bool stored;
        try { stored = store.Claim(account, salt, iterations, claim.Body, e => MayChoose(account, e), DateTimeOffset.Now); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        { return await Refuse("The host's account file cannot be changed. Ask the host to look at the server's log.", ex.Message); }
        if (!stored)
            return await Refuse($"A password was just set for account '{account}' by someone else. Join again with that password.",
                                $"account '{account}' was claimed meanwhile.");
        _addresses.Claimed(address, DateTime.UtcNow);
        await BridgeAuth.SendResultAsync(socket, true, $"Your password is set for account '{account}' on this world. Use it whenever you join.", cancel);
        Log.Info($"'{account}' {BridgeAuth.SignedInText} from {from} and chose its password.");
        return account;
    }

    /// <summary>
    /// A new player may choose an account's password when the host allowed it (Password reset), or when the account has no
    /// characters on this world yet. An account that already has characters and no password (the host's own, or a friend's
    /// from before passwords) cannot be taken over by whoever joins with its name first.
    /// </summary>
    private bool MayChoose(string account, AccountPasswords.Entry? entry) => entry is { Allowed: true } || (entry is null && !HasCharacters(account));

    private bool HasCharacters(string account)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                if (!File.Exists(_data)) return false;
                using var document = JsonDocument.Parse(File.ReadAllText(_data));
                return document.RootElement.EnumerateArray().Any(c =>
                    c.TryGetProperty("Account", out var a) && string.Equals(a.GetString(), account, StringComparison.OrdinalIgnoreCase));
            }
            catch (IOException) when (attempt < 20) { Thread.Sleep(25); }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                return true; // when the saved characters cannot be read, assume the account has some
            }
        }
    }

    private int? LockedOut(string account)
    {
        lock (_failures)
            return _failures.TryGetValue(account, out var f) && f.Failures >= MaxFailures && f.Until > DateTime.UtcNow
                ? (int)Math.Ceiling((f.Until - DateTime.UtcNow).TotalMinutes) : null;
    }

    private void Failed(string account)
    {
        lock (_failures)
        {
            var f = _failures.GetValueOrDefault(account);
            if (f.Until <= DateTime.UtcNow) f = default; // wrong passwords are forgotten five minutes after the last one
            _failures[account] = (f.Failures + 1, DateTime.UtcNow + Lockout);
        }
    }

    private void Succeeded(string account) { lock (_failures) _failures.Remove(account); }

    // ---- the datagrams --------------------------------------------------------------------------------------------------

    private async Task PumpAsync(WebSocket socket, string account, string from, CancellationToken cancel)
    {
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        if (OperatingSystem.IsWindows())
        {
            // A stopped server's ICMP "port unreachable" must not break the next receive.
            const int sioUdpConnReset = unchecked((int)0x9800000C);
            udp.Client.IOControl(sioUdpConnReset, new byte[4], null);
        }
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        var connection = 0; // the connection id the server gave this player (0 until it answers a login)
        bool toldLogin = false, toldTraffic = false;

        bool Allowed(ReadOnlySpan<byte> datagram)
        {
            if (BridgeAuth.IsLogin(datagram))
            {
                if (account.Length == 0) return true;
                var named = BridgeAuth.LoginAccount(datagram);
                if (named is not null && named.Equals(account, StringComparison.OrdinalIgnoreCase)) return true;
                if (!toldLogin) Log.Warn($"Refused a game login as '{named}' through the tunnel from {from}: that player signed in as '{account}'.");
                toldLogin = true;
                return false;
            }
            var recipient = BridgeAuth.Recipient(datagram);
            if (recipient == 0 || recipient == Volatile.Read(ref connection)) return true;
            if (!toldTraffic) Log.Warn($"Dropped game traffic from {from} addressed to another player's connection ({recipient}).");
            toldTraffic = true;
            return false;
        }

        var toServer = Task.Run(async () =>
        {
            var buffer = new byte[TunnelLink.MaxDatagram + 1];
            while (socket.State == WebSocketState.Open)
            {
                var result = await TunnelFrames.ReceiveAsync(socket, buffer, linked.Token);
                if (result.MessageType == WebSocketMessageType.Close) break;
                if (!result.EndOfMessage || result.Count < 2 || buffer[0] > 1) continue; // not one of ours: drop it
                if (!Allowed(buffer.AsSpan(1, result.Count - 1))) continue;
                await udp.SendAsync(buffer.AsMemory(1, result.Count - 1), buffer[0] == 0 ? _logon : _game, linked.Token);
            }
        }, linked.Token);

        var toPlayer = Task.Run(async () =>
        {
            while (socket.State == WebSocketState.Open)
            {
                var received = await udp.ReceiveAsync(linked.Token);
                var channel = received.RemoteEndPoint.Port == _logon.Port ? 0 : received.RemoteEndPoint.Port == _game.Port ? 1 : -1;
                if (channel < 0 || received.Buffer.Length > TunnelLink.MaxDatagram) continue;
                // Everything the server sends this player names the player's connection; a new login gets a new one.
                if (BridgeAuth.Recipient(received.Buffer) is var id and not 0) Volatile.Write(ref connection, id);
                var message = new byte[received.Buffer.Length + 1];
                message[0] = (byte)channel;
                received.Buffer.CopyTo(message, 1);
                await socket.SendAsync(message, WebSocketMessageType.Binary, true, linked.Token);
            }
        }, linked.Token);

        try { await Task.WhenAny(toServer, toPlayer); }
        finally
        {
            linked.Cancel();
            try { await Task.WhenAll(toServer, toPlayer); } catch (Exception) { /* both pumps end by cancellation or a closed socket */ }
            if (socket.State == WebSocketState.Open)
                try { await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None); } catch (Exception) { }
        }
    }
}
