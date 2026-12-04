using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;

namespace MODAC2.ServerTool;

internal sealed record WorldProfile(Guid Id, string Title, string LanIp, string WanIp, int Port, string GameFolder, string Hostname = "")
{
    private static readonly string[] RequiredFiles = ["portal.dat", "cell_1.dat", "local_English.dat"];

    internal string LanEndpoint => $"{LanIp}:{Port}";
    internal string WanEndpoint => $"{WanIp}:{Port}";
    internal string PublicHost => Hostname.Length > 0 ? Hostname : WanIp;
    internal string PublicEndpoint => $"{PublicHost}:{Port}";
    internal string Ports => $"UDP {Port} and {Port + 1}";

    internal static string[] LocalAddresses() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up)
        .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
        .Select(entry => entry.Address)
        .Where(address => address.AddressFamily == AddressFamily.InterNetwork)
        .Where(address => !IPAddress.IsLoopback(address) && !address.ToString().StartsWith("169.254.", StringComparison.Ordinal))
        .Select(address => address.ToString())
        .Prepend(IPAddress.Loopback.ToString())
        .Distinct()
        .ToArray();

    internal static WorldProfile Validate(Guid id, string title, string lan, string wan, string port, string gameFolder, string hostname)
    {
        var lanIp = ValidateLan(lan);
        var wanIp = ValidateWan(wan, lanIp);
        return new WorldProfile(id, ValidateTitle(title), lanIp, wanIp, ValidatePort(port), ValidateGameFolder(gameFolder), ValidateHostname(hostname, wanIp));
    }

    internal static string ValidateLan(string text)
    {
        if (!TryIPv4(text.Trim(), out var address) || !LocalAddresses().Contains(address.ToString()))
            throw new ArgumentException((TryIPv4(text.Trim(), out var typed) && IsPublic(typed.GetAddressBytes())
                ? $"{typed} is a public internet address: it belongs under WAN. " : "") +
                $"For LAN IPv4 choose one of this PC's own addresses ({DescribeLocal()}), or 127.0.0.1 for this PC only.");
        return address.ToString();
    }

    /// <summary>
    /// This PC's address on its home network: an adapter with a default gateway, wired before Wi-Fi, never a virtual one (Hyper-V,
    /// WSL, VPN); null when there is none.
    /// </summary>
    internal static string? PreferredLan() => Adapters().Where(a => a.Gateway).OrderBy(a => a.Rank).Select(a => a.Address).FirstOrDefault();

    /// <summary>This PC's other addresses on a network with a gateway, besides the one given (wired and Wi-Fi on the same router), named by adapter.</summary>
    internal static List<string> OtherNetworkAddresses(string lan) =>
        Adapters().Where(a => a.Gateway && a.Address != lan).OrderBy(a => a.Rank).Select(a => $"{a.Address} ({a.Name})").ToList();

    /// <summary>This PC's own addresses, named by adapter ("192.168.1.20 Ethernet, 192.168.1.21 Wi-Fi").</summary>
    internal static string DescribeLocal()
    {
        var all = Adapters().OrderBy(a => a.Gateway ? 0 : 1).ThenBy(a => a.Rank).Select(a => $"{a.Address} {a.Name}").ToList();
        return all.Count == 0 ? "none found: check the network connection" : string.Join(", ", all);
    }

    private static IEnumerable<(string Address, string Name, bool Gateway, int Rank)> Adapters()
    {
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel ||
                adapter.Name.StartsWith("vEthernet", StringComparison.OrdinalIgnoreCase) ||
                adapter.Description.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase) || adapter.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase))
                continue;
            var properties = adapter.GetIPProperties();
            var gateway = properties.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
            var rank = adapter.NetworkInterfaceType switch { NetworkInterfaceType.Ethernet => 0, NetworkInterfaceType.Wireless80211 => 1, _ => 2 };
            foreach (var unicast in properties.UnicastAddresses)
                if (unicast.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(unicast.Address) &&
                    !unicast.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal))
                    yield return (unicast.Address.ToString(), adapter.Name, gateway, rank);
        }
    }

    /// <summary>A typed public address, or null (what belongs under WAN when it was typed under LAN).</summary>
    internal static string? PublicAddress(string text) =>
        TryIPv4(text.Trim(), out var address) && IsPublic(address.GetAddressBytes()) ? address.ToString() : null;

    internal static string ValidateWan(string text, string lanIp)
    {
        var wan = text.Trim();
        if (wan.Length == 0) return wan;
        if (!TryIPv4(wan, out var address))
            throw new ArgumentException("Enter the WAN address as four numbers, such as 203.0.113.45, or leave it empty to play on your own network.");
        if (!IsPublic(address.GetAddressBytes()))
            throw new ArgumentException(WhyNotPublic(address));
        if (IPAddress.IsLoopback(IPAddress.Parse(lanIp)))
            throw new ArgumentException($"For internet play choose this PC's network address for LAN IPv4 ({PreferredLan() ?? DescribeLocal()}): 127.0.0.1 is only for this PC.");
        return address.ToString();
    }

    /// <summary>
    /// Why a WAN entry is not a public internet address, in words a host can act on (3 December 2026: a host entered 192.168.1.21, the
    /// PC's own Wi-Fi address, as WAN and was told only "Enter a valid public IPv4 address").
    /// </summary>
    internal static string WhyNotPublic(IPAddress address)
    {
        var text = address.ToString(); var b = address.GetAddressBytes();
        if (IsThisPcLan(text))
            return $"{text} is this PC's own address on your home network (LAN), not its internet (WAN) address: choose it under LAN IPv4. " +
                   "Leave WAN empty to play on your network, or enter the public address your router's status page or a \"what is my IP\" website shows.";
        if (b[0] == 100 && b[1] is >= 64 and <= 127)
            return $"{text} is your internet provider's shared address (carrier-grade NAT): players on the internet cannot reach it and port forwarding " +
                   "cannot help. Ask your provider for a public IPv4 address, or use a VPN that you and your players share.";
        return $"{text} is a private network address, not a public internet one. Enter the public address your router's status page or a " +
               "\"what is my IP\" website shows, or leave WAN empty to play on your network.";
    }

    /// <summary>True for one of this PC's own network addresses other than 127.0.0.1 (what belongs under LAN IPv4).</summary>
    internal static bool IsThisPcLan(string text) =>
        TryIPv4(text.Trim(), out var address) && !IPAddress.IsLoopback(address) && LocalAddresses().Contains(address.ToString());

    internal static string ValidateTitle(string title)
    {
        title = title.Trim();
        if (title.Length is < 1 or > 32 || title.Any(char.IsControl))
            throw new ArgumentException("Enter a world title of 1 to 32 characters.");
        return title;
    }

    internal static string ValidateHostname(string text, string wanIp)
    {
        var host = CleanHostname(text);
        if (host.Length == 0) return host;
        if (wanIp.Length == 0) throw new ArgumentException("Enter the public WAN IPv4 address that the game hostname points to.");
        if (host.Length > 253 || !host.Contains('.') || Uri.CheckHostName(host) != UriHostNameType.Dns ||
            host.Split('.').Any(label => label.Length is < 1 or > 63 || label[0] == '-' || label[^1] == '-' ||
                label.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')))
            throw new ArgumentException($"{text.Trim()} is not a hostname. Enter just the name, such as play.example.com: letters, digits, hyphens and dots.");
        return host;
    }

    /// <summary>
    /// The hostname in what was typed (3 December 2026: a host's entries were refused for their https://, path or :port): the scheme,
    /// path, query and port are dropped and the name lower-cased.
    /// </summary>
    internal static string CleanHostname(string text)
    {
        var host = text.Trim().ToLowerInvariant();
        var scheme = host.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0) host = host[(scheme + 3)..];
        var cut = host.IndexOfAny(['/', '?', '#']);
        if (cut >= 0) host = host[..cut];
        var at = host.LastIndexOf('@');
        if (at >= 0) host = host[(at + 1)..];
        var colon = host.IndexOf(':');
        if (colon >= 0) host = host[..colon];
        return host.TrimEnd('.');
    }

    /// <summary>Cloudflare's published IPv4 ranges: a name that answers with them is proxied (orange cloud), which carries no game UDP.</summary>
    private static readonly (uint Network, int Bits)[] CloudflareRanges = [.. new[] { "173.245.48.0/20", "103.21.244.0/22", "103.22.200.0/22",
        "103.31.4.0/22", "141.101.64.0/18", "108.162.192.0/18", "190.93.240.0/20", "188.114.96.0/20", "197.234.240.0/22", "198.41.128.0/17",
        "162.158.0.0/15", "104.16.0.0/13", "104.24.0.0/14", "172.64.0.0/13", "131.0.72.0/22" }.Select(r =>
        { var parts = r.Split('/'); var b = IPAddress.Parse(parts[0]).GetAddressBytes(); return ((uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]), int.Parse(parts[1], CultureInfo.InvariantCulture)); })];

    internal static bool IsCloudflare(IPAddress address)
    {
        var b = address.GetAddressBytes(); var value = (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]);
        return CloudflareRanges.Any(r => (value ^ r.Network) >> (32 - r.Bits) == 0);
    }

    internal async Task VerifyHostnameAsync(CancellationToken cancellation)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(TimeSpan.FromSeconds(8));
        IPAddress[] addresses;
        try { addresses = await Dns.GetHostAddressesAsync(Hostname, AddressFamily.InterNetwork, limit.Token).ConfigureAwait(false); }
        catch (SocketException) { addresses = []; }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            throw new ArgumentException($"DNS lookup for {Hostname} timed out. Try again or clear the optional hostname.");
        }
        var expected = IPAddress.Parse(WanIp);
        if (addresses.Length > 0 && addresses.All(address => address.Equals(expected))) return;
        var zone = string.Join('.', Hostname.Split('.').TakeLast(2));
        if (addresses.Any(IsCloudflare))
            throw new ArgumentException($"{Hostname} is proxied by Cloudflare (it answers with Cloudflare's addresses), and the game's UDP cannot pass through " +
                $"Cloudflare's proxy. In Cloudflare's DNS for {zone}, add an A record for a name of its own, such as play.{zone}, pointing to {WanIp} with " +
                $"Proxy status \"DNS only\" (grey cloud), and enter that name here. Leave the website's own records as they are. Or clear the optional hostname " +
                "and share the WAN address.");
        if (addresses.Length == 0)
            throw new ArgumentException($"{Hostname} has no IPv4 (A) record yet. Add one pointing to {WanIp} (DNS only), wait a few minutes for it to " +
                "spread, then try again, or clear the optional hostname.");
        throw new ArgumentException($"{Hostname} points to {string.Join(", ", addresses.Select(a => a.ToString()))}, not to your WAN address {WanIp}. " +
            $"Change its A record to {WanIp} (DNS only), wait a few minutes, then try again, or clear the optional hostname.");
    }

    internal static int ValidatePort(string port)
    {
        if (!int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out var firstPort) || firstPort is < 1024 or > 65534)
            throw new ArgumentException("Enter a UDP base port from 1024 to 65534. The server also uses the next port.");
        return firstPort;
    }

    internal static string ValidateGameFolder(string gameFolder)
    {
        gameFolder = gameFolder.Trim();
        if (!Path.IsPathFullyQualified(gameFolder) || !Directory.Exists(gameFolder))
            throw new ArgumentException("Choose your installed Asheron's Call 2: Fallen Kings game folder.");
        gameFolder = Path.GetFullPath(gameFolder);
        var missing = RequiredFiles.Where(file => !File.Exists(Path.Combine(gameFolder, file))).ToArray();
        if (missing.Length > 0)
            throw new ArgumentException("Missing game files: " + string.Join(", ", missing) + ".");
        return gameFolder;
    }

    private static bool TryIPv4(string text, out IPAddress address)
    {
        address = IPAddress.None;
        var parts = text.Split('.');
        if (parts.Length != 4) return false;
        var bytes = new byte[4];
        for (var i = 0; i < parts.Length; i++)
            if (parts[i].Length > 3 || !byte.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out bytes[i]))
                return false;
        address = new IPAddress(bytes);
        return true;
    }

    private static bool IsPublic(byte[] ip) => ip[0] is > 0 and < 224 and not (10 or 127) &&
        (ip[0], ip[1], ip[2]) is not ((100, >= 64 and <= 127, _) or (169, 254, _) or (172, >= 16 and <= 31, _) or
            (192, 168, _) or (192, 0, 0 or 2) or (198, 18 or 19, _) or (198, 51, 100) or (203, 0, 113));
}

internal sealed class WorldStore(string root)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    internal string Folder(Guid id) => Path.Combine(root, id.ToString("N"));

    internal IEnumerable<WorldProfile> Load(Action<string> report)
    {
        if (!Directory.Exists(root)) yield break;
        foreach (var folder in Directory.EnumerateDirectories(root))
        {
            if (!Guid.TryParseExact(Path.GetFileName(folder), "N", out var id)) continue;
            var file = Path.Combine(folder, "profile.json");
            if (!File.Exists(file)) continue;
            WorldProfile? profile;
            try
            {
                profile = JsonSerializer.Deserialize<WorldProfile>(File.ReadAllText(file));
                if (profile is null || profile.Id != id || string.IsNullOrWhiteSpace(profile.Title) ||
                    profile.LanIp is null || profile.WanIp is null || profile.GameFolder is null)
                    throw new InvalidDataException("The profile is incomplete.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
            {
                report($"Could not load profile {id:N}: {ex.Message}");
                continue;
            }
            yield return profile with { Hostname = profile.Hostname ?? "" };
        }
    }

    internal void Save(WorldProfile profile)
    {
        var folder = Directory.CreateDirectory(Folder(profile.Id)).FullName;
        var temp = Path.Combine(folder, "profile.tmp");
        File.WriteAllText(temp, JsonSerializer.Serialize(profile, Json));
        File.Move(temp, Path.Combine(folder, "profile.json"), overwrite: true);
    }
}
