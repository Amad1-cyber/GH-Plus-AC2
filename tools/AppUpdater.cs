using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MODAC2.Updates;

/// <summary>
/// Keeps a program downloaded from www.mod-ac2.net up to date (0.5.4: your "add update app feature for the WorldCraft1, and ServerTool"), as the
/// Player's own updater does: the package's marker file (written by its package script) names the site's manifest (version, build, file, SHA-256
/// and size of the newest package, written by site\deploy.ps1). A newer package is downloaded from the site's /download/ and taken only if its
/// size and SHA-256 are the published ones, no path in it leads outside its folder, and the program inside is the published version. Its files go
/// over the installed ones: each file in use is renamed aside (".old", which Windows allows for a running program) and the new one copied in; if
/// anything fails, every file is put back. The files set aside are removed at the next start. A copy without the marker (a build on a host PC,
/// or the World Craft inside the Server Tool) is updated with what it came with, never from here.
/// </summary>
internal sealed class AppUpdater
{
    private const long MaxZipBytes = 64L * 1024 * 1024;
    private const string AsideList = "set-aside.txt";
    private static readonly Regex Hex64 = new("^[0-9a-f]{64}$", RegexOptions.CultureInvariant);

    public sealed record Marker(string Product, string Manifest, string Program);
    public sealed record Manifest(string Version, int Build, string File, string Sha256, long Size)
    {
        public string Text => $"{Version} build {Build}";
    }

    /// <summary>The package's own folder (where its marker is), its marker, and where downloads and staging go.</summary>
    public string Root { get; }
    public Marker? Package { get; }
    public string WorkFolder { get; }
    public bool Enabled => Package is not null;

    /// <param name="programFolder">The running program's folder.</param>
    /// <param name="markerName">The marker's file name (in the program's folder or the one above it).</param>
    /// <param name="product">The package names' start ("MOD-AC2S-Server-Tool", "MOD-AC2-World-Craft").</param>
    public AppUpdater(string programFolder, string markerName, string product)
    {
        var here = Path.TrimEndingDirectorySeparator(Path.GetFullPath(programFolder));
        Root = File.Exists(Path.Combine(here, markerName)) ? here : Path.GetFullPath(Path.Combine(here, ".."));
        // (A test against a site on this PC works in a temporary folder, never in a real installation's.)
        WorkFolder = string.IsNullOrEmpty(Environment.GetEnvironmentVariable(TestManifestVariable))
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), product, "updates")
            : Path.Combine(Path.GetTempPath(), $"{product}-updates-test");
        try
        {
            var path = Path.Combine(Root, markerName);
            if (File.Exists(path) && JsonSerializer.Deserialize<Marker>(File.ReadAllText(path)) is { } marker && marker.Product == product &&
                Uri.TryCreate(marker.Manifest, UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.Host.EndsWith("mod-ac2.net", StringComparison.OrdinalIgnoreCase) &&
                !Path.IsPathRooted(marker.Program) && !marker.Program.Contains(".."))
                Package = marker;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        _product = product;
    }

    private readonly string _product;

    /// <summary>For the tests: a manifest on this PC (http://127.0.0.1:PORT/...). Any other address is ignored.</summary>
    public const string TestManifestVariable = "MODAC2_APP_UPDATE_URL";

    /// <summary>Where the manifest is read: the package's, or for the tests one on this PC.</summary>
    public Uri ManifestUri
    {
        get
        {
            var test = Environment.GetEnvironmentVariable(TestManifestVariable);
            return Uri.TryCreate(test, UriKind.Absolute, out var local) && local.IsLoopback && local.Scheme is "http" or "https" ? local : new Uri(Package!.Manifest);
        }
    }

    /// <summary>The installed version and build (the program's file version "0.5.4.162").</summary>
    public (Version Version, int Build) Current
    {
        get
        {
            var exe = Package is null ? null : Path.Combine(Root, Package.Program);
            var info = exe is not null && File.Exists(exe) ? FileVersionInfo.GetVersionInfo(exe) : null;
            return info is null ? (new Version(0, 0, 0), 0) : (new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart), info.FilePrivatePart);
        }
    }

    public static bool IsNewer(Manifest m, (Version Version, int Build) current) =>
        Version.TryParse(m.Version, out var v) && (v > current.Version || v == current.Version && m.Build > current.Build);

    public Manifest? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var m = new Manifest(root.GetProperty("version").GetString() ?? "", root.GetProperty("build").GetInt32(), root.GetProperty("file").GetString() ?? "",
                (root.GetProperty("sha256").GetString() ?? "").ToLowerInvariant(), root.GetProperty("size").GetInt64());
            return Version.TryParse(m.Version, out var v) && v.Build >= 0 && v.Revision < 0 && m.Build > 0 && m.File == $"{_product}-{m.Version}-build{m.Build}.zip" &&
                   Hex64.IsMatch(m.Sha256) && m.Size is > 0 and <= MaxZipBytes ? m : null;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
    }

    private static HttpClient Http(TimeSpan timeout)
    {
        var http = new HttpClient { Timeout = timeout };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
        return http;
    }

    /// <summary>The newest package the site publishes, or null when its answer is not a usable manifest.</summary>
    public async Task<Manifest?> FetchAsync(CancellationToken cancel)
    {
        if (Package is null) return null;
        using var http = Http(TimeSpan.FromSeconds(30));
        http.MaxResponseContentBufferSize = 64 * 1024;
        using var request = new HttpRequestMessage(HttpMethod.Get, ManifestUri);
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
        using var response = await http.SendAsync(request, cancel);
        response.EnsureSuccessStatusCode();
        return Parse(await response.Content.ReadAsStringAsync(cancel));
    }

    /// <summary>Downloads and checks the published package and unpacks it into a fresh staging folder; returns that folder.</summary>
    public async Task<string> DownloadAsync(Manifest m, IProgress<double>? progress, CancellationToken cancel)
    {
        Directory.CreateDirectory(WorkFolder);
        var zip = Path.Combine(WorkFolder, m.File); var part = zip + ".part";
        try
        {
            using var http = Http(TimeSpan.FromMinutes(10));
            using var response = await http.GetAsync(new Uri(ManifestUri, "/download/" + m.File), HttpCompletionOption.ResponseHeadersRead, cancel);
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync(cancel);
            await using var target = File.Create(part);
            var buffer = new byte[81920]; long total = 0; int read;
            while ((read = await source.ReadAsync(buffer, cancel)) > 0)
            {
                total += read;
                if (total > m.Size) throw new InvalidDataException("the download is larger than the published package");
                await target.WriteAsync(buffer.AsMemory(0, read), cancel);
                progress?.Report((double)total / m.Size);
            }
            if (total != m.Size) throw new InvalidDataException("the download is not the size the site gives");
        }
        catch
        {
            try { if (File.Exists(part)) File.Delete(part); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
        string hash;
        await using (var check = File.OpenRead(part)) hash = Convert.ToHexString(await SHA256.HashDataAsync(check, cancel)).ToLowerInvariant();
        if (hash != m.Sha256) { File.Delete(part); throw new InvalidDataException("the download does not match the SHA-256 the site gives, so it was discarded"); }
        File.Move(part, zip, overwrite: true);

        var stage = Path.Combine(WorkFolder, $"stage-{m.Version}-build{m.Build}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(stage);
        var inside = Path.GetFullPath(stage) + Path.DirectorySeparatorChar;
        using (var archive = ZipFile.OpenRead(zip))
        {
            // Only the programs: the source in the package stays in the download.
            var entries = archive.Entries.Where(e => e.Name.Length > 0 && !e.FullName.StartsWith("source/", StringComparison.OrdinalIgnoreCase))
                .Select(e => (Entry: e, Path: Path.GetFullPath(Path.Combine(stage, e.FullName)))).ToList();
            if (entries.Any(e => !e.Path.StartsWith(inside, StringComparison.OrdinalIgnoreCase))) throw new InvalidDataException("the package holds a path outside its folder, so it was refused");
            if (entries.Sum(e => e.Entry.Length) > 8 * MaxZipBytes) throw new InvalidDataException("the package unpacks to far more than the program");
            foreach (var (entry, destination) in entries) { Directory.CreateDirectory(Path.GetDirectoryName(destination)!); entry.ExtractToFile(destination, overwrite: true); }
        }
        var exe = Path.Combine(stage, Package!.Program);
        if (!File.Exists(exe)) throw new InvalidDataException($"the package holds no {Package.Program}");
        var version = FileVersionInfo.GetVersionInfo(exe).FileVersion ?? "";
        if (version != $"{m.Version}.{m.Build}") throw new InvalidDataException($"the package's program is version {version}, not {m.Version}.{m.Build} as the site says");
        return stage;
    }

    /// <summary>Puts the staged files over the installed ones (each one there renamed aside first); everything is put back if a step fails.</summary>
    public int Apply(string staged)
    {
        var done = new List<(string Destination, string? Aside)>();
        try
        {
            foreach (var source in Directory.EnumerateFiles(staged, "*", SearchOption.AllDirectories))
            {
                var destination = Path.Combine(Root, Path.GetRelativePath(staged, source));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                string? aside = null;
                if (File.Exists(destination))
                {
                    aside = destination + ".old";
                    if (File.Exists(aside))
                        try { File.Delete(aside); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { aside = $"{destination}.{Guid.NewGuid():N}.old"; }
                    File.Move(destination, aside);
                }
                done.Add((destination, aside));
                File.Copy(source, destination);
            }
        }
        catch (Exception)
        {
            for (var i = done.Count - 1; i >= 0; i--)
                try
                {
                    if (File.Exists(done[i].Destination)) File.Delete(done[i].Destination);
                    if (done[i].Aside is { } aside && File.Exists(aside)) File.Move(aside, done[i].Destination);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
        try { Directory.CreateDirectory(WorkFolder); File.AppendAllLines(Path.Combine(WorkFolder, AsideList), done.Where(d => d.Aside is not null).Select(d => d.Aside!)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        // An installed copy (tools\Install\Setup.ps1) shows its new version in Settings > Apps > Installed apps.
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey($@"Software\Microsoft\Windows\CurrentVersion\Uninstall\{_product}", writable: true);
            if (key?.GetValue("InstallLocation") is string location && Path.GetFullPath(location).TrimEnd(Path.DirectorySeparatorChar).Equals(Root, StringComparison.OrdinalIgnoreCase) &&
                FileVersionInfo.GetVersionInfo(Path.Combine(Root, Package!.Program)).FileVersion is { Length: > 0 } version)
                key.SetValue("DisplayVersion", version);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        return done.Count;
    }

    /// <summary>At start: the files an earlier update set aside (only those it recorded, only ".old" files inside this package) and old downloads go.</summary>
    public void CleanUp()
    {
        try
        {
            if (!Directory.Exists(WorkFolder)) return;
            var list = Path.Combine(WorkFolder, AsideList);
            var inside = Root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var left = new List<string>();
            if (File.Exists(list))
                foreach (var path in File.ReadAllLines(list).Where(l => l.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (!path.EndsWith(".old", StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) continue;
                    if (!Path.GetFullPath(path).StartsWith(inside, StringComparison.OrdinalIgnoreCase)) { left.Add(path); continue; }
                    try { File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { left.Add(path); }
                }
            foreach (var entry in Directory.EnumerateFileSystemEntries(WorkFolder))
            {
                if (string.Equals(entry, list, StringComparison.OrdinalIgnoreCase)) continue;
                try { if (Directory.Exists(entry)) Directory.Delete(entry, recursive: true); else File.Delete(entry); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            if (left.Count > 0) File.WriteAllLines(list, left); else if (File.Exists(list)) File.Delete(list);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Starts the updated program again with the same arguments and returns (the caller closes its window).</summary>
    public void Restart(string[] args)
    {
        var info = new ProcessStartInfo(Path.Combine(Root, Package!.Program)) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(Path.Combine(Root, Package.Program))! };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        Process.Start(info)?.Dispose();
    }
}
