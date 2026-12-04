using System.Globalization;
using System.Net;
using System.Text.Json;

namespace MODAC2.Player;

internal sealed record DirectServer(Guid Id, string Name, string Host, int Port, string Account, string GameFolder)
{
    public string Address => $"{Host}:{Port}";
    public string DisplayName => Name.Length == 0 ? Address : $"{Name} ({Address})";

    public static DirectServer Parse(Guid id, string name, string address, string account, string folder)
    {
        const int gamePort = 9000;
        var parts = address.Trim().Split(':');
        var host = parts[0].Trim().ToLowerInvariant().TrimEnd('.');
        var port = gamePort;
        if (parts.Length > 2 || parts.Length == 2 &&
            (!int.TryParse(parts[1].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out port) || port is < 1 or > 65534))
            throw new ArgumentException("Enter an address with an optional port from 1 to 65534, such as 192.168.1.20:9000.");

        if (IPAddress.TryParse(host, out var ip))
        {
            var bytes = ip.GetAddressBytes();
            if (host.Split('.').Length != 4 || bytes.Length != 4 || host != ip.ToString() || bytes[0] is 0 or >= 224)
                throw new ArgumentException("Enter the host's IPv4 address in four numbers, such as 192.168.1.20.");
        }
        else if (host.All(c => char.IsAsciiDigit(c) || c == '.') || Uri.CheckHostName(host) != UriHostNameType.Dns ||
            host.Split('.').Any(label => label.Length is < 1 or > 63 || label[0] == '-' || label[^1] == '-' ||
                label.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')))
            throw new ArgumentException("Enter an IPv4 address or a game hostname, such as play.example.com.");

        name = name.Trim();
        if (name.Length > 48 || name.Any(char.IsControl)) throw new ArgumentException("Use up to 48 characters for the saved server name.");
        account = account.Trim();
        if (account.Length > 0 && PlayerVault.CheckAccount(account) is { } problem) throw new ArgumentException(problem);
        return new DirectServer(id, name, host, port, account, folder.Trim());
    }
}

internal sealed class DirectServers(string folder)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, IgnoreReadOnlyProperties = true };
    private string FilePath => Path.Combine(folder, "direct-servers.json");

    public List<DirectServer> Load()
    {
        // Allow another Player window to replace the file while this one is reading its snapshot.
        try
        {
            using var file = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var entries = JsonSerializer.Deserialize<List<DirectServer>>(file) ?? [];
            if (entries.Any(entry => entry is null || entry.Id == Guid.Empty || entry.Name is null || entry.Host is null ||
                entry.Port is < 1 or > 65534 || entry.Account is null || entry.GameFolder is null))
                throw new InvalidDataException("The saved server list contains an incomplete entry.");
            return entries;
        }
        catch (FileNotFoundException) { return []; }
        catch (DirectoryNotFoundException) { return []; }
    }

    public List<DirectServer> Save(DirectServer server) => Change(entries =>
    {
        entries.RemoveAll(entry => entry.Id == server.Id);
        entries.Add(server);
    });

    public List<DirectServer> Remove(Guid id) => Change(entries => entries.RemoveAll(entry => entry.Id == id));

    private List<DirectServer> Change(Action<List<DirectServer>> update)
    {
        Directory.CreateDirectory(folder);
        using var writeLock = new FileStream(FilePath + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        var entries = Load();
        update(entries);
        var temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(entries, Json));
        File.Move(temporary, FilePath, overwrite: true);
        return entries;
    }
}
