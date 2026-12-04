using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MODAC2.Player;

/// <summary>
/// The Player keeps itself up to date with what www.mod-ac2.net publishes (0.4.32). At each start it reads the site's
/// <c>/player-update.json</c> (version, build, file, SHA-256 and size of the newest Player; <c>site\deploy.ps1</c> writes it with
/// each release). When a newer Player is published it downloads that zip from the site's <c>/download/</c>, and takes it only if
/// its size and SHA-256 are the ones the site gives, no path in it leads outside its folder, and the program inside is the
/// published version. The new files then go over the program's own: each file in use is renamed aside (".old", which Windows
/// allows for a running program) and the new one copied in; if anything fails, every file is put back as it was. The Player
/// then starts the new version. The files set aside are removed at the next start (only those the updater itself recorded).
/// The open edition (GH+ AC2) does not update from the site.
/// </summary>
internal static class Updater
{
    public const string SiteManifest = "https://www.mod-ac2.net/player-update.json";
    public const string ProgramFile = "MOD-AC2S Player.exe";
    /// <summary>For the tests: a manifest on this PC (http://127.0.0.1:PORT/player-update.json). Any other address is ignored.</summary>
    public const string TestManifestVariable = "MODAC2_PLAYER_UPDATE_URL";
    public const int Updated = 0, UpToDate = 10, Failed = 20;
    private const long MaxZipBytes = 64L * 1024 * 1024;
    private const string AsideList = "set-aside.txt";
    private static readonly Regex ZipName = new(@"^MOD-AC2S-Player-\d+\.\d+\.\d+-build\d+\.zip$", RegexOptions.CultureInvariant);
    private static readonly Regex Hex64 = new("^[0-9a-f]{64}$", RegexOptions.CultureInvariant);

    /// <summary>The newest Player the site publishes.</summary>
    public sealed record Manifest(string Version, int Build, string File, string Sha256, long Size)
    {
        public string Text => $"{Version} and BUILD {Build}";
    }

#if OPEN_EDITION
    public static bool Enabled => false;
#else
    public static bool Enabled => true;
#endif

    /// <summary>Where the manifest is read: the site, or for the tests a manifest on this PC (see <see cref="TestManifestVariable"/>).</summary>
    public static Uri ManifestUri
    {
        get
        {
            var test = Environment.GetEnvironmentVariable(TestManifestVariable);
            return Uri.TryCreate(test, UriKind.Absolute, out var local) && local.IsLoopback && local.Scheme is "http" or "https" ? local : new Uri(SiteManifest);
        }
    }

    /// <summary>The folder this Player runs from.</summary>
    public static string ProgramFolder => Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);

    /// <summary>This Player's version and build (from "0.4.32+build.52").</summary>
    public static (Version Version, int Build) Current
    {
        get
        {
            var text = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
            var parts = text.Split("+build.");
            return (Version.TryParse(parts[0], out var v) ? v : new Version(0, 0, 0), parts.Length == 2 && int.TryParse(parts[1], out var b) ? b : 0);
        }
    }

    /// <summary>Newer: a higher version, or the same version with a higher build.</summary>
    public static bool IsNewer(Manifest m, (Version Version, int Build) current) =>
        Version.TryParse(m.Version, out var v) && (v > current.Version || v == current.Version && m.Build > current.Build);

    /// <summary>Reads and checks the manifest; null when it cannot be read or names nothing usable.</summary>
    public static Manifest? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var m = new Manifest(root.GetProperty("version").GetString() ?? "", root.GetProperty("build").GetInt32(), root.GetProperty("file").GetString() ?? "",
                (root.GetProperty("sha256").GetString() ?? "").ToLowerInvariant(), root.GetProperty("size").GetInt64());
            return Version.TryParse(m.Version, out var v) && v.Build >= 0 && v.Revision < 0 && m.Build > 0 && m.File == $"MOD-AC2S-Player-{m.Version}-build{m.Build}.zip" &&
                   ZipName.IsMatch(m.File) && Hex64.IsMatch(m.Sha256) && m.Size is > 0 and <= MaxZipBytes ? m : null;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
    }

    private static HttpClient Http(TimeSpan timeout)
    {
        var http = new HttpClient { Timeout = timeout };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
        return http;
    }

    /// <summary>The newest Player the site publishes (null when the site's answer is not a usable manifest).</summary>
    public static async Task<Manifest?> FetchAsync(CancellationToken cancel)
    {
        using var http = Http(TimeSpan.FromSeconds(30));
        http.MaxResponseContentBufferSize = 64 * 1024;
        using var request = new HttpRequestMessage(HttpMethod.Get, ManifestUri);
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
        using var response = await http.SendAsync(request, cancel);
        response.EnsureSuccessStatusCode();
        return Parse(await response.Content.ReadAsStringAsync(cancel));
    }

    /// <summary>
    /// Downloads the published zip into <paramref name="workFolder"/>, checks its size and SHA-256, unpacks it into a fresh staging
    /// folder (refusing any path that would leave it) and checks that the Player inside is the published version. Returns the
    /// folder that holds the new program.
    /// </summary>
    public static async Task<string> DownloadAsync(Manifest m, string workFolder, CancellationToken cancel)
    {
        Directory.CreateDirectory(workFolder);
        var zip = Path.Combine(workFolder, m.File);
        var part = zip + ".part";
        try
        {
            using (var http = Http(TimeSpan.FromMinutes(10)))
            using (var response = await http.GetAsync(new Uri(ManifestUri, "/download/" + m.File), HttpCompletionOption.ResponseHeadersRead, cancel))
            {
                response.EnsureSuccessStatusCode();
                await using var source = await response.Content.ReadAsStreamAsync(cancel);
                await using var target = File.Create(part);
                var buffer = new byte[81920];
                long total = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, cancel)) > 0)
                {
                    total += read;
                    if (total > m.Size) throw new InvalidDataException("the download is larger than the published Player");
                    await target.WriteAsync(buffer.AsMemory(0, read), cancel);
                }
                if (total != m.Size) throw new InvalidDataException("the download is not the size the site gives");
            }
        }
        catch
        {
            // An interrupted response must not leave a stale partial package beside a working installation.
            try { if (File.Exists(part)) File.Delete(part); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
        string hash;
        await using (var check = File.OpenRead(part)) hash = Convert.ToHexString(await SHA256.HashDataAsync(check, cancel)).ToLowerInvariant();
        if (hash != m.Sha256) { File.Delete(part); throw new InvalidDataException("the download does not match the SHA-256 the site gives, so it was discarded"); }
        File.Move(part, zip, overwrite: true);

        var stage = Path.Combine(workFolder, $"stage-{m.Version}-build{m.Build}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(stage);
        var root = Path.GetFullPath(stage) + Path.DirectorySeparatorChar;
        using (var archive = ZipFile.OpenRead(zip))
        {
            // Every path is checked before anything is written.
            var entries = archive.Entries.Where(e => e.Name.Length > 0).Select(e => (Entry: e, Path: Path.GetFullPath(Path.Combine(stage, e.FullName)))).ToList();
            if (entries.Any(e => !e.Path.StartsWith(root, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("the package holds a path outside its folder, so it was refused");
            if (entries.Sum(e => e.Entry.Length) > 8 * MaxZipBytes) throw new InvalidDataException("the package unpacks to far more than a Player");
            foreach (var (entry, destination) in entries)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                entry.ExtractToFile(destination, overwrite: true);
            }
        }
        // The package holds the program at its top (or in one folder).
        var exe = Directory.EnumerateFiles(stage, ProgramFile, SearchOption.AllDirectories).OrderBy(p => p.Length).FirstOrDefault()
                  ?? throw new InvalidDataException($"the package holds no {ProgramFile}");
        var version = FileVersionInfo.GetVersionInfo(exe).FileVersion ?? "";
        if (version != $"{m.Version}.{m.Build}") throw new InvalidDataException($"the package's Player is version {version}, not {m.Version}.{m.Build} as the site says");
        return Path.GetDirectoryName(exe)!;
    }

    /// <summary>
    /// Puts the staged files over the program's folder: each one there already is renamed aside (".old") and the new one copied in.
    /// If any step fails, the new files are removed and the old ones put back before the error is passed on. Files the package
    /// does not hold are left alone. The files set aside are recorded in <paramref name="workFolder"/> for <see cref="CleanUp"/>.
    /// </summary>
    public static int Apply(string staged, string programFolder, string workFolder)
    {
        var done = new List<(string Destination, string? Aside)>();
        try
        {
            foreach (var source in Directory.EnumerateFiles(staged, "*", SearchOption.AllDirectories))
            {
                var destination = Path.Combine(programFolder, Path.GetRelativePath(staged, source));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                string? aside = null;
                if (File.Exists(destination))
                {
                    aside = destination + ".old";
                    if (File.Exists(aside))
                        try { File.Delete(aside); }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { aside = $"{destination}.{Guid.NewGuid():N}.old"; }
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
                    // Whatever stands there now is the new copy (or part of one); the file set aside goes back.
                    if (File.Exists(done[i].Destination)) File.Delete(done[i].Destination);
                    if (done[i].Aside is { } aside && File.Exists(aside)) File.Move(aside, done[i].Destination);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* left as it is: the next start tries no more */ }
            throw;
        }
        try
        {
            Directory.CreateDirectory(workFolder);
            File.AppendAllLines(Path.Combine(workFolder, AsideList), done.Where(d => d.Aside is not null).Select(d => d.Aside!));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* the files set aside stay until removed by hand */ }
        return done.Count;
    }

    /// <summary>
    /// At start: the files an earlier update set aside in this program's folder (only those it recorded, and only ".old" files) are
    /// removed if they are free, and the downloads and staging folders in <paramref name="workFolder"/> go. Never throws.
    /// </summary>
    public static void CleanUp(string programFolder, string workFolder)
    {
        try
        {
            if (!Directory.Exists(workFolder)) return;
            var list = Path.Combine(workFolder, AsideList);
            var inside = Path.GetFullPath(programFolder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var left = new List<string>();
            if (File.Exists(list))
                foreach (var path in File.ReadAllLines(list).Where(l => l.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (!path.EndsWith(".old", StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) continue;
                    if (!Path.GetFullPath(path).StartsWith(inside, StringComparison.OrdinalIgnoreCase)) { left.Add(path); continue; } // another copy's
                    try { File.Delete(path); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { left.Add(path); }
                }
            foreach (var entry in Directory.EnumerateFileSystemEntries(workFolder))
            {
                if (string.Equals(entry, list, StringComparison.OrdinalIgnoreCase)) continue;
                try { if (Directory.Exists(entry)) Directory.Delete(entry, recursive: true); else File.Delete(entry); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            if (left.Count > 0) File.WriteAllLines(list, left);
            else if (File.Exists(list)) File.Delete(list);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// <c>--update [--data DIR] [--report FILE]</c>: updates this Player from the site without opening its window. Exit code
    /// <see cref="Updated"/>, <see cref="UpToDate"/> or <see cref="Failed"/>; the report says what happened.
    /// </summary>
    public static int Run(string[] args)
    {
        string Arg(string name)
        {
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : "";
        }
        var report = Arg("--report");
        var data = Arg("--data");
        var work = Path.Combine(data.Length > 0 ? data : PlayerVault.DefaultFolder, "updates");
        int Say(int code, string line)
        {
            if (report.Length > 0) File.AppendAllLines(report, [line]);
            return code;
        }
        var (version, build) = Current;
        if (!Enabled) return Say(Failed, "REFUSED  this edition does not update from the site");
        CleanUp(ProgramFolder, work);
        try
        {
            var published = FetchAsync(CancellationToken.None).GetAwaiter().GetResult();
            if (published is null) return Say(Failed, $"REFUSED  the site's {ManifestUri.AbsolutePath} is not a usable manifest");
            if (!IsNewer(published, (version, build))) return Say(UpToDate, $"CURRENT  {version} and BUILD {build} (the site publishes {published.Text})");
            var staged = DownloadAsync(published, work, CancellationToken.None).GetAwaiter().GetResult();
            var files = Apply(staged, ProgramFolder, work);
            return Say(Updated, $"UPDATED  {version} and BUILD {build} -> {published.Text} ({files} files)");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return Say(Failed, $"REFUSED  {ex.Message}");
        }
    }
}
