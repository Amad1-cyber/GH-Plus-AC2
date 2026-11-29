using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using MODAC2.Online;

namespace MODAC2.Server;

/// <summary>
/// The joining player's end of the bridge: listens on 127.0.0.1 UDP <paramref name="localPort"/> and +1 (where the game
/// is pointed) and carries those datagrams to the host over a WebSocket. See <see cref="TunnelHost"/> for the framing and
/// <see cref="BridgeAuth"/> for the sign-in, which happens before the game is pointed here.
/// </summary>
internal sealed class TunnelClient(Uri endpoint, string token, int localPort, string account = "", string password = "")
{
    /// <summary>How long to wait for the host's greeting; a host before 0.4.22 sends none.</summary>
    private static readonly TimeSpan HelloWait = TimeSpan.FromSeconds(8);

    public async Task<int> RunAsync(CancellationToken cancel)
    {
        UdpClient logon, game;
        try
        {
            logon = Bind(localPort);
            try { game = Bind(localPort + 1); }
            catch (SocketException) { logon.Dispose(); throw; }
        }
        catch (SocketException ex)
        {
            Log.Warn($"Could not open UDP {localPort} and {localPort + 1} on 127.0.0.1: {ex.Message}");
            return 1;
        }

        using (logon)
        using (game)
        using (var socket = new ClientWebSocket())
        {
            socket.Options.AddSubProtocol(TunnelLink.SubprotocolPrefix + token);
            socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
            try
            {
                await socket.ConnectAsync(endpoint, cancel);
                Log.Info("[progress:transport] Encrypted world connection established.");
            }
            catch (OperationCanceledException) { return 0; }
            catch (Exception ex) when (ex is WebSocketException or HttpRequestException)
            {
                Log.Warn(ex.Message.Contains("403") ? "The host refused the connection. Is the join link complete and current?"
                                                    : $"Could not reach the online world: {ex.Message}");
                return 1;
            }

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            var buffer = new byte[TunnelLink.MaxDatagram + 1];
            // The first read is not cancelled when the greeting is late (that would end the connection); it is handed on.
            Task<WebSocketReceiveResult>? pending = TunnelFrames.ReceiveAsync(socket, buffer, linked.Token);
            if (await Task.WhenAny(pending, Task.Delay(HelloWait, cancel)) == pending)
            {
                var first = await pending;
                pending = null;
                if (first.MessageType == WebSocketMessageType.Close)
                {
                    Log.Warn("The host closed the connection.");
                    return 2;
                }
                if (first.EndOfMessage && first.Count >= 3 && buffer[0] == BridgeAuth.Channel && buffer[1] == BridgeAuth.Hello &&
                    (buffer[2] & BridgeAuth.PasswordsRequired) != 0)
                {
                    if (await SignInAsync(socket, cancel) is { } refusal)
                    {
                        Log.Warn(refusal);
                        try { await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None); } catch (Exception) { }
                        return 3;
                    }
                }
            }
            else if (cancel.IsCancellationRequested) return 0;
            else Log.Info("The host did not greet this bridge (an older MOD-AC2S), so no password was asked for.");

            Log.Info($"{TunnelLink.JoinedText} Point the game at 127.0.0.1, UDP {localPort}.");
            var peers = new IPEndPoint?[2];
            var sendLock = new SemaphoreSlim(1, 1);

            async Task FromGame(UdpClient udp, byte channel)
            {
                while (!linked.IsCancellationRequested)
                {
                    var received = await udp.ReceiveAsync(linked.Token);
                    if (received.Buffer.Length is 0 || received.Buffer.Length > TunnelLink.MaxDatagram) continue;
                    peers[channel] = received.RemoteEndPoint;
                    var message = new byte[received.Buffer.Length + 1];
                    message[0] = channel;
                    received.Buffer.CopyTo(message, 1);
                    await sendLock.WaitAsync(linked.Token);
                    try { await socket.SendAsync(message, WebSocketMessageType.Binary, true, linked.Token); }
                    finally { sendLock.Release(); }
                }
            }

            async Task FromHost(Task<WebSocketReceiveResult>? waiting)
            {
                while (socket.State == WebSocketState.Open)
                {
                    var result = waiting is not null ? await waiting : await TunnelFrames.ReceiveAsync(socket, buffer, linked.Token);
                    waiting = null;
                    if (result.MessageType == WebSocketMessageType.Close) break;
                    if (!result.EndOfMessage || result.Count < 2 || buffer[0] > 1 || peers[buffer[0]] is not { } peer) continue;
                    await (buffer[0] == 0 ? logon : game).SendAsync(buffer.AsMemory(1, result.Count - 1), peer, linked.Token);
                }
            }

            var pumps = new[] { Task.Run(() => FromGame(logon, 0), linked.Token), Task.Run(() => FromGame(game, 1), linked.Token), Task.Run(() => FromHost(pending), linked.Token) };
            try { await Task.WhenAny(pumps); }
            finally
            {
                linked.Cancel();
                try { await Task.WhenAll(pumps); } catch (Exception) { /* the pumps end by cancellation or a closed socket */ }
            }
            if (cancel.IsCancellationRequested) return 0;
            Log.Warn("The host closed the connection.");
            return 2;
        }
    }

    /// <summary>Signs in with the account and password; null when signed in, else what the host or the exchange said.</summary>
    private async Task<string?> SignInAsync(WebSocket socket, CancellationToken cancel)
    {
        if (account.Length == 0 || password.Length == 0)
            return "This world asks for a password. Enter your account name and a password (at least 6 characters) before joining.";
        await BridgeAuth.SendAsync(socket, BridgeAuth.Account, Encoding.UTF8.GetBytes(account), cancel);
        var challenge = await BridgeAuth.ReceiveAsync(socket, cancel);
        if (challenge is { Kind: BridgeAuth.Result } early) return Said(early.Body);
        if (challenge is not { Kind: BridgeAuth.Challenge } c || c.Body.Length != 1 + 4 + AccountPasswords.SaltBytes + AccountPasswords.NonceBytes)
            return "The host did not answer the sign-in.";
        var known = c.Body[0] == 1;
        Log.Info("[progress:challenge] Account challenge received.");
        var iterations = BitConverter.ToInt32(c.Body, 1);
        if (iterations is < 10_000 or > 10_000_000) return "The host asked for an unusable password check.";
        var salt = c.Body[5..(5 + AccountPasswords.SaltBytes)];
        var nonce = c.Body[(5 + AccountPasswords.SaltBytes)..];
        if (known)
            await BridgeAuth.SendAsync(socket, BridgeAuth.Proof, AccountPasswords.Proof(password, salt, iterations, account, nonce), cancel);
        else
        {
            if (password.Length is < AccountPasswords.MinLength or > AccountPasswords.MaxLength)
                return $"Choose a password of {AccountPasswords.MinLength} to {AccountPasswords.MaxLength} characters for account '{account}'.";
            await BridgeAuth.SendAsync(socket, BridgeAuth.Claim, AccountPasswords.StoredKeyOf(AccountPasswords.ClientKey(password, salt, iterations)), cancel);
        }
        Log.Info("[progress:proof] Account proof sent.");
        if (await BridgeAuth.ReceiveAsync(socket, cancel) is not { Kind: BridgeAuth.Result } result) return "The host did not answer the sign-in.";
        if (result.Body.Length == 0 || result.Body[0] != BridgeAuth.SignedIn) return Said(result.Body);
        Log.Info(Encoding.UTF8.GetString(result.Body, 1, result.Body.Length - 1));
        Log.Info("[progress:authenticated] World accepted the sign-in.");
        return null;
    }

    private static string Said(byte[] body) =>
        body.Length > 1 ? Encoding.UTF8.GetString(body, 1, Math.Min(body.Length - 1, 400)) : "The host refused the sign-in.";

    private static UdpClient Bind(int port)
    {
        var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
        if (OperatingSystem.IsWindows())
        {
            // The game client closing its socket must not break the next receive.
            const int sioUdpConnReset = unchecked((int)0x9800000C);
            udp.Client.IOControl(sioUdpConnReset, new byte[4], null);
        }
        return udp;
    }
}
