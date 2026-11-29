using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json;

namespace MODAC2;

internal static class AppInfo
{
    /// <summary>The name people see: window title, banner, shortcut, file properties.</summary>
#if OPEN_EDITION
    public const string Name = "GH+ AC2"; // the open edition for players and developers (Directory.Build.props)
#else
    public const string Name = "MOD-AC2S";
#endif

    private static readonly Version Parsed =
        Version.Parse(typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyFileVersionAttribute>()!.Version);

    /// <summary>For example "0.3.0".</summary>
    public static string VersionNumber { get; } = $"{Parsed.Major}.{Parsed.Minor}.{Parsed.Build}";

    /// <summary>The build count: it goes up by one with every successful build.</summary>
    public static string BuildNumber { get; } = Parsed.Revision.ToString();

    public static string VersionLine { get; } = $"Version {VersionNumber}  \u00B7  Build {BuildNumber}";

    public static string Title { get; } = $"{Name}  -  {VersionLine}";
}

/// <summary>Saved next to the launcher program.</summary>
internal sealed class Settings
{
    public string GameDir { get; set; } = @"C:\Program Files (x86)\Microsoft Games\Asheron's Call 2";
    public string AdapterIp { get; set; } = "";
    public int Port { get; set; } = 9000;
    public string ServerPath { get; set; } = "";
    public string ServerArgs { get; set; } = "";
    public string Host { get; set; } = "";
    public string Account { get; set; } = "player1";
    public string ClientArgs { get; set; } = "--rodat on"; // game data files opened read-only

    internal static string FilePath => Path.Combine(AppContext.BaseDirectory, "settings.json");

    private const string BundledServerName = "MODAC2.Server.exe";

    /// <summary>{worlddir} is the Kingsland world copy when it is complete and the game folder otherwise.</summary>
    internal const string DefaultServerArgs = "--port {port} --dats \"{worlddir}\"";

    private static string BundledServer => Path.Combine(AppContext.BaseDirectory, "server", BundledServerName);

    /// <summary>The server program that ships beside the launcher; also runs the online-world bridges.</summary>
    public static string BundledServerPath => BundledServer;

    public static bool IsBundledServer(string path) =>
        Path.GetFileName(path).Equals(BundledServerName, StringComparison.OrdinalIgnoreCase);

    public static Settings Load()
    {
        var settings = Read();

        // Use the built-in server unless another program was chosen; follow it if the program folder moved.
        var unset = string.IsNullOrWhiteSpace(settings.ServerPath);
        var moved = !unset && !File.Exists(settings.ServerPath) &&
                    Path.GetFileName(settings.ServerPath).Equals(BundledServerName, StringComparison.OrdinalIgnoreCase);
        if ((unset || moved) && File.Exists(BundledServer))
        {
            settings.ServerPath = BundledServer;
            if (unset) settings.ServerArgs = DefaultServerArgs;
        }
        // The built-in server's earlier default arguments read the game folder itself; it now reads the Kingsland world copy
        // ({worlddir} is that copy once it is complete, the game folder until then). Arguments someone edited are left alone.
        if (settings.ServerPath.Equals(BundledServer, StringComparison.OrdinalIgnoreCase) &&
            settings.ServerArgs.Trim() is "--port {port}" or "--port {port} --dats \"{gamedir}\"")
            settings.ServerArgs = DefaultServerArgs;
        return settings;
    }

    private static Settings Read() => ReadAt(FilePath);

    internal static Settings ReadAt(string path)
    {
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) ?? new Settings();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // An unreadable settings file falls back to the defaults.
        }
        return new Settings();
    }

    public void Save() =>
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
}

internal static class GameInstall
{
    private static readonly string[] RequiredFiles = ["ac2client.exe", "portal.dat", "cell_1.dat", "local_English.dat"];

    /// <summary>The 2002 release client.</summary>
    private const string LaunchVersion = "2.0.20.6330";

    public static (bool Ok, string Message) Inspect(string dir)
    {
        if (!Directory.Exists(dir))
            return (false, "Folder not found.");

        var missing = RequiredFiles.Where(f => !File.Exists(Path.Combine(dir, f))).ToList();
        if (missing.Count > 0)
            return (false, "Missing: " + string.Join(", ", missing));

        var version = ReadClientVersion(dir);
        if (version == LaunchVersion)
            return (true, $"Game files found. Client {version} (2002 release).\n" +
                          "Built-in server: login and characters work. World entry is experimental.");

        return (true, $"Game files found. Client {version ?? "version unknown"}.\n" +
                      "Check that your server program supports this version.");
    }

    private static string? ReadClientVersion(string dir)
    {
        try
        {
            return File.ReadLines(Path.Combine(dir, "version.ini"))
                .Select(line => line.Split('=', 2))
                .Where(p => p.Length == 2 && p[0].Trim().Equals("ac2client.exe", StringComparison.OrdinalIgnoreCase))
                .Select(p => p[1].Trim())
                .FirstOrDefault();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

internal sealed record LanAddress(string Adapter, IPAddress Address)
{
    public override string ToString() => $"{Address}  ({Adapter})";
}

internal static class Lan
{
    /// <summary>IPv4 addresses of active adapters, those with a gateway first.</summary>
    public static List<LanAddress> Addresses() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .OrderByDescending(n => n.GetIPProperties().GatewayAddresses.Count)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !a.Address.ToString().StartsWith("169.254."))
                .Select(a => new LanAddress(n.Name, a.Address)))
            .ToList();

    public static List<IPAddress> UdpListeners(int port) =>
        IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners()
            .Where(e => e.Port == port)
            .Select(e => e.Address)
            .ToList();
}
