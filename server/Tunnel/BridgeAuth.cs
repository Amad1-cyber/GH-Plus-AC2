using System.Net.WebSockets;
using System.Text;
using AC2RE.Definitions;

namespace MODAC2.Server;

/// <summary>
/// The sign-in both ends of the online bridge exchange before any game traffic passes. Its messages use channel 2 (the game's
/// datagrams use 0 and 1, and bridges before 0.4.22 drop anything else, so an older joining bridge simply ignores the host's
/// greeting). A message is <c>[2][kind][body]</c>:
/// <list type="number">
/// <item>host: <see cref="Hello"/> [flags] (1 = this world asks for a password)</item>
/// <item>player: <see cref="Account"/> [account name, UTF-8]</item>
/// <item>host: <see cref="Challenge"/> [known 0/1][iterations, 4 bytes][salt 16][nonce 16], or <see cref="Result"/> when refused at once</item>
/// <item>player: <see cref="Proof"/> [32] for a known account, or <see cref="Claim"/> [stored key 32] to choose the password</item>
/// <item>host: <see cref="Result"/> [0 = signed in, 1 = refused][message, UTF-8]</item>
/// </list>
/// See <see cref="AccountPasswords"/> for the proof.
/// </summary>
internal static class BridgeAuth
{
    public const byte Channel = 2;
    public const byte Hello = 1, Account = 2, Challenge = 3, Proof = 4, Claim = 5, Result = 6;
    public const byte PasswordsRequired = 1;
    public const byte SignedIn = 0, Refused = 1;

    /// <summary>How long either end waits for the other's next step.</summary>
    public static readonly TimeSpan StepTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Log line the tests wait for when a password was checked.</summary>
    public const string SignedInText = "signed in through the tunnel";

    public static Task SendAsync(WebSocket socket, byte kind, byte[] body, CancellationToken cancel)
    {
        var message = new byte[2 + body.Length];
        message[0] = Channel; message[1] = kind;
        body.CopyTo(message, 2);
        return socket.SendAsync(message, WebSocketMessageType.Binary, true, cancel);
    }

    public static Task SendResultAsync(WebSocket socket, bool ok, string text, CancellationToken cancel) =>
        SendAsync(socket, Result, [ok ? SignedIn : Refused, .. Encoding.UTF8.GetBytes(text)], cancel);

    /// <summary>
    /// The next control message, or null when the other end closed, sent something else, or took longer than
    /// <see cref="StepTimeout"/> (which ends the connection: a WebSocket cannot be read again after a cancelled read).
    /// </summary>
    public static async Task<(byte Kind, byte[] Body)?> ReceiveAsync(WebSocket socket, CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(StepTimeout);
        var buffer = new byte[512];
        try
        {
            var result = await TunnelFrames.ReceiveAsync(socket, buffer, limit.Token);
            if (result.MessageType == WebSocketMessageType.Close || !result.EndOfMessage || result.Count < 2 || buffer[0] != Channel) return null;
            return (buffer[1], buffer[2..result.Count]);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { return null; }
        catch (WebSocketException) { return null; }
        catch (InvalidDataException) { return null; }
    }

    /// <summary>The account a game login packet names, or null when the datagram is not a login packet that can be read.</summary>
    public static string? LoginAccount(ReadOnlySpan<byte> datagram)
    {
        if (datagram.Length < 20 || (BitConverter.ToUInt32(datagram[4..]) & (uint)NetPacket.Flag.LOGON) == 0) return null;
        try
        {
            PacketFraming.Validate(datagram);
            using var reader = new PacketReader(new MemoryStream(datagram.ToArray()));
            var packet = new NetPacket(reader);
            // The same reading of the name as the server's own login handling.
            return packet.logonHeader is { } logon
                ? new string(logon.netAuth.accountName.Where(ch => !char.IsControl(ch)).Take(64).ToArray())
                : null;
        }
        catch (Exception) { return null; } // untrusted bytes: anything unreadable is simply not a login
    }

    public static bool IsLogin(ReadOnlySpan<byte> datagram) =>
        datagram.Length >= 20 && (BitConverter.ToUInt32(datagram[4..]) & (uint)NetPacket.Flag.LOGON) != 0;

    /// <summary>The connection a game packet is addressed to (the header's recipient id), 0 for a login.</summary>
    public static ushort Recipient(ReadOnlySpan<byte> datagram) => datagram.Length >= 14 ? BitConverter.ToUInt16(datagram[12..]) : (ushort)0;
}
