using System.Net;
using System.Net.Sockets;
using System.Text;

namespace MODAC2.ServerTool;

/// <summary>
/// The WAN check (0.5.6, your "the LAN works but the WAN doesnt, solve it"). Once a world with a WAN address is running, this PC sends the 2002 game's own
/// first login packet to the WAN address, as a player on the internet would, and says what the answer means: the router rule the world needs, whether the
/// router offers automatic port forwarding (UPnP), and whether this PC is on the network twice (wired and Wi-Fi), where a rule for the other address
/// reaches nothing. The world answers a login packet with its connect reply and keeps nothing (its log shows "Login from ...: account 'wan-check'").
/// </summary>
internal static class WanCheck
{
    // The real game's first login packet (the one the tests' ReplayClient sends), with the account name "wan-check" in the game's string cipher.
    private static readonly byte[] Logon = Convert.FromHexString(
        "00000000000001000454EB99000000007800000004005BA1B7E600006C000000010000400100000079E9096B09004F8462374BF07BDDB6004C000000010200000168000000A4" +
        "00008B8B12275806343EFA3CDD5E69AEEA1B9633472E9EA2EF4E53F36AEDDE558ED2D6004E0D9C52D3B92330DC036CE55A38F1B76358CB58BA0D75E993689C334F0C00000000");

    internal const string Account = "wan-check";

    /// <summary>The router rule a world needs.</summary>
    internal static string Rule(WorldProfile profile) =>
        $"On your router, forward UDP ports {profile.Port} and {profile.Port + 1} (the same numbers outside and inside) to {profile.LanIp}, the address this world listens on.";

    /// <summary>Whether a world answers the login packet at that address and base port within the time given.</summary>
    internal static async Task<bool> AnswersAsync(IPAddress address, int port, TimeSpan within, CancellationToken cancel)
    {
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Any, 0));
        var end = new IPEndPoint(address, port);
        udp.Connect(end);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(within);
        try
        {
            var receive = udp.ReceiveAsync(limit.Token).AsTask();
            while (!limit.IsCancellationRequested)
            {
                await udp.SendAsync(Logon.AsMemory(), limit.Token);
                if (await Task.WhenAny(receive, Task.Delay(500, CancellationToken.None)) == receive)
                {
                    var reply = await receive;
                    if (reply.Buffer.Length >= 20 && (BitConverter.ToUInt32(reply.Buffer, 4) & 0x00040000) != 0) return true;
                    receive = udp.ReceiveAsync(limit.Token).AsTask();
                }
            }
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { }
        catch (SocketException) { } // a refusal (nothing listens there) is no answer either
        return false;
    }

    /// <summary>Whether a router on the network answers a UPnP search for an internet gateway (automatic port forwarding), asked from the LAN address.</summary>
    internal static async Task<bool> RouterOffersUpnpAsync(string lan, CancellationToken cancel)
    {
        if (!IPAddress.TryParse(lan, out var local) || IPAddress.IsLoopback(local)) return false;
        const string search = "M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\n" +
                              "ST: urn:schemas-upnp-org:device:InternetGatewayDevice:1\r\n\r\n";
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            using var udp = new UdpClient(new IPEndPoint(local, 0));
            var bytes = Encoding.ASCII.GetBytes(search);
            var group = new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900);
            await udp.SendAsync(bytes, group, limit.Token);
            await udp.SendAsync(bytes, group, limit.Token);
            while (true)
            {
                var text = Encoding.ASCII.GetString((await udp.ReceiveAsync(limit.Token)).Buffer);
                if (text.Contains("InternetGatewayDevice", StringComparison.OrdinalIgnoreCase) || text.Contains("WANIPConnection", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("WANPPPConnection", StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { return false; }
        catch (SocketException) { return false; }
    }

    /// <summary>What the check found, for the activity log.</summary>
    internal static string Explain(WorldProfile profile, bool answered, bool upnp, IReadOnlyList<string> otherAddresses)
    {
        if (answered)
            return $"WAN check: {profile.WanEndpoint} answered from this PC, so your router forwards {profile.Ports} to this PC and passes its public address " +
                   "back inside. Players on the internet join with Copy WAN.";
        var text = new StringBuilder($"WAN check: {profile.WanEndpoint} did not answer from this PC, though the world is running. Either your router does not " +
                                     $"forward {profile.Ports} to {profile.LanIp} yet, or it does not pass its public address back to your own network (many home " +
                                     "gateways don't, and then no PC at home can test the WAN address). ");
        text.Append(Rule(profile));
        text.Append(upnp ? " " : " Your router does not offer automatic port forwarding (UPnP), so add the rule in its settings page or its app. ");
        if (otherAddresses.Count > 0)
            text.Append($"This PC is also on your network as {string.Join(", ", otherAddresses)}: a router lists such a PC twice, and the rule must name " +
                        $"{profile.LanIp}. ");
        text.Append("Then test from outside your home: a player on the internet, or a laptop on a phone's hotspot. On this PC and your home network, join with Copy LAN.");
        return text.ToString();
    }
}
