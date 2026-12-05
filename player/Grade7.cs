using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MODAC2.Online;
using MODAC2.WorldCraft;

namespace MODAC2.Player;

/// <summary>An expected failure of the Grade 7 build, said to the player in its own words.</summary>
internal sealed class Grade7Exception(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Remastery Grade 7 on the player's own PC (0.4.90, your "create a working download for the Grade 7 client folder for each download of the player app ... send it to the
/// site of what is legal to add"). The finished Grade 7 folder is 2.2 GB and almost all of it is the 2002 game's own data (portal.dat, the cell and language archives,
/// ac2client.exe), which is not ours to hand out, so nothing of it is published. What www.mod-ac2.net publishes instead is the small part that is legal to give away: the
/// graphics layer pack (<c>grade7-layer.json</c> and <c>MOD-AC2S-Grade7-Layer-N.zip</c>: d3d8to9 and ReShade, both BSD, their licences, the shaders whose licences allow it,
/// and the Grade 7 settings). The shaders whose authors give no licence to pass them on (qUINT, UIMask, ReShadeUI) are not in the pack: the manifest lists where each one is
/// published by its author (raw.githubusercontent.com, a fixed commit) and the SHA-256 it must have, and this PC fetches it from there, as ReShade's own installer does.
/// The rest is made here from the player's installed game, which is not changed: <c>Remaster build-grade7</c> (the textures, in a copy), the layer put in, then the three
/// Kingsland steps the launcher runs at Play (title page, Armor-Ethics with the inventory figure's lights, the GUN banner line). All downloads are checked before the long
/// step starts. The copy is built under a name of its own (".building") and renamed only when it is whole.
/// </summary>
internal static class Grade7
{
    public const string ManifestName = "grade7-layer.json";
    /// <summary>For the tests: a stand-in for Remaster.exe (a script that makes a small fake copy). Honoured only while the test manifest variable points at this PC.</summary>
    public const string TestToolVariable = "MODAC2_REMASTER_TOOL";
    public const string FolderName = "Remaster-Grade7-Client-1.0.00";
    // Keep the installed folder and download names so the Player can find copies made by earlier releases.
    public const int Grade = 10;
    public const int Built = 0, AlreadyThere = 10, Failed = 20;
    /// <summary>The launcher's markers (src\MainForm.cs EnsureTitlePageAsync / EnsureArmorEthicsAsync): written the same way, so it does not run the steps again. A test keeps the number equal to the launcher's.</summary>
    public const string TitlePageMarker = "kingsland-title-page.json", ArmorEthicsMarker = "kingsland-armor-ethics.json";
    public const int ArmorEthicsVersion = 12; // Grade 10 terrain 5 m geology, mound rounding, and cliff rock strata.
    private const string LayerManifest = "graphics-layer.json";
    private const long MaxPackBytes = 64L * 1024 * 1024, MaxExternalBytes = 4L * 1024 * 1024, MaxUnpackedBytes = 128L * 1024 * 1024;
    private const int MaxExternalFiles = 40;
    private static readonly Regex PackName = new(@"^MOD-AC2S-Grade7-Layer-(\d+)\.zip$", RegexOptions.CultureInvariant);
    private static readonly Regex Hex64 = new("^[0-9a-f]{64}$", RegexOptions.CultureInvariant);
    private static readonly Regex Segment = new(@"^[A-Za-z0-9_][A-Za-z0-9_.\- ]*$", RegexOptions.CultureInvariant);

    /// <summary>A file the layer needs that its author publishes (so it is fetched there, not handed out from here): where it goes, where it is, what it must be.</summary>
    public sealed record External(string Path, string Url, string Sha256, long Size);
    public sealed record Layer(int Pack, string File, string Sha256, long Size, IReadOnlyList<External> External);
    public sealed record Outcome(string Folder, bool AlreadyThere, IReadOnlyList<string> Warnings);

#if OPEN_EDITION
    public static bool Enabled => false;
#else
    public static bool Enabled => Updater.Enabled;
#endif

    /// <summary>Where the copy is made: the same place and name as the host's own (%LOCALAPPDATA%\MOD-AC2S\Remaster-Grade7-Client-1.0.00).</summary>
    public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MOD-AC2S", FolderName);

    public static Uri ManifestUri => new(Updater.ManifestUri, "/" + ManifestName);

    /// <summary>The remastering tool beside the Player (the Player's download holds it), or, for the tests only, a stand-in.</summary>
    public static string ToolPath
    {
        get
        {
            var test = Environment.GetEnvironmentVariable(TestToolVariable);
            return !string.IsNullOrWhiteSpace(test) && Updater.ManifestUri.IsLoopback ? test : Path.Combine(Updater.ProgramFolder, "Remaster.exe");
        }
    }

    // ---------- the manifest ----------

    /// <summary>Reads and checks the layer manifest; null when it is not usable. Anything that could write outside the copy, or fetch from anywhere but the authors' repositories, is refused.</summary>
    public static Layer? Parse(string json, bool allowLocalUrls)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var pack = root.GetProperty("pack").GetInt32();
            var file = root.GetProperty("file").GetString() ?? "";
            var sha = (root.GetProperty("sha256").GetString() ?? "").ToLowerInvariant();
            var size = root.GetProperty("size").GetInt64();
            if (pack <= 0 || !PackName.IsMatch(file) || file != $"MOD-AC2S-Grade7-Layer-{pack}.zip" || !Hex64.IsMatch(sha) || size is <= 0 or > MaxPackBytes) return null;
            var external = new List<External>();
            foreach (var item in root.GetProperty("external").EnumerateArray())
            {
                var path = NormalPath(item.GetProperty("path").GetString() ?? "");
                var url = item.GetProperty("url").GetString() ?? "";
                var itemSha = (item.GetProperty("sha256").GetString() ?? "").ToLowerInvariant();
                var itemSize = item.GetProperty("size").GetInt64();
                if (path is null || !path.StartsWith("reshade-shaders/Shaders/", StringComparison.Ordinal) && !path.StartsWith("reshade-shaders/Textures/", StringComparison.Ordinal)) return null;
                if (!AllowedUrl(url, allowLocalUrls) || !Hex64.IsMatch(itemSha) || itemSize is <= 0 or > MaxExternalBytes) return null;
                external.Add(new External(path, url, itemSha, itemSize));
            }
            if (external.Count > MaxExternalFiles || external.Select(e => e.Path.ToLowerInvariant()).Distinct().Count() != external.Count) return null;
            return new Layer(pack, file, sha, size, external);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
    }

    /// <summary>A relative path inside the layer as the manifest and the package spell it (forward slashes), or null when it is not a plain relative path.</summary>
    public static string? NormalPath(string path)
    {
        var normal = path.Replace('\\', '/');
        if (normal.Length == 0 || normal.Length > 200 || normal.StartsWith('/') || normal.Contains(':')) return null;
        var parts = normal.Split('/');
        return parts.All(part => Segment.IsMatch(part)) ? normal : null;
    }

    /// <summary>Only the authors' own repository host over https (a stand-in on this PC for the tests).</summary>
    public static bool AllowedUrl(string url, bool allowLocal) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && string.IsNullOrEmpty(uri.UserInfo) &&
        (uri.Scheme == Uri.UriSchemeHttps && uri.Host.Equals("raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
         allowLocal && uri.IsLoopback && uri.Scheme is "http" or "https");

    public static async Task<Layer?> FetchAsync(CancellationToken cancel)
    {
        using var http = Http(TimeSpan.FromSeconds(30));
        http.MaxResponseContentBufferSize = 256 * 1024;
        using var request = new HttpRequestMessage(HttpMethod.Get, ManifestUri);
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
        using var response = await http.SendAsync(request, cancel);
        response.EnsureSuccessStatusCode();
        return Parse(await response.Content.ReadAsStringAsync(cancel), allowLocalUrls: Updater.ManifestUri.IsLoopback);
    }

    private static HttpClient Http(TimeSpan timeout)
    {
        var http = new HttpClient { Timeout = timeout };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
        return http;
    }

    // ---------- what may be the source, what is already there ----------

    /// <summary>Null when the folder is a plain installed game that a Grade 7 copy can be made of, else why not.</summary>
    public static string? CheckSource(string folder)
    {
        if (GameClient.Check(folder) is { } missing) return missing;
        if (File.Exists(Path.Combine(folder, "remaster-grade1.json")))
            return "That folder is already a Remastery copy. Choose the folder Asheron's Call 2 itself is installed in: Grade 10 is made from the game's own files.";
        if (File.Exists(Path.Combine(folder, "d3d8.dll")) || File.Exists(Path.Combine(folder, "d3d9.dll")))
            return "That folder already holds a d3d8.dll or d3d9.dll (a graphics layer). Choose the folder Asheron's Call 2 itself is installed in.";
        return null;
    }

    /// <summary>A finished Grade 7 copy: the game, the Grade 7 manifest of the remastering tool and the graphics layer's.</summary>
    public static bool IsFinished(string folder)
    {
        try
        {
            if (!File.Exists(Path.Combine(folder, "ac2client.exe")) || !File.Exists(Path.Combine(folder, "portal.dat")) || !File.Exists(Path.Combine(folder, LayerManifest))) return false;
            var manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "remaster-grade1.json")));
            return manifest?["grade"]?.GetValue<int>() >= 7;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException) { return false; }
    }

    /// <summary>The installed game's size in bytes.</summary>
    public static long SourceBytes(string source) => Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);

    /// <summary>About what the finished copy takes (the textures grow the archives: the 1.3 GB game makes 2.2 GB).</summary>
    public static long CopyBytes(string source) => SourceBytes(source) * 165 / 100;

    /// <summary>What has to be free while it is made: the game's files twice and a margin.</summary>
    public static long SpaceNeeded(string source) => SourceBytes(source) * 2 + 256L * 1024 * 1024;

    // ---------- the build ----------

    /// <summary>
    /// Makes the Grade 7 copy of <paramref name="source"/> at <paramref name="output"/> (which must not exist: an existing finished copy is returned as it is).
    /// <paramref name="work"/> holds the downloads meanwhile. <paramref name="say"/> is told each step and each line the remastering tool prints (from any thread).
    /// Nothing of the installed game is changed; a stopped or failed build leaves nothing behind.
    /// </summary>
    public static async Task<Outcome> BuildAsync(string source, string output, string work, Action<string> say, CancellationToken cancel)
    {
        output = Path.TrimEndingDirectorySeparator(Path.GetFullPath(output));
        if (IsFinished(output))
        {
            if (await EnsureArmorEthicsAsync(output, say, cancel) is { } update) throw new Grade7Exception(update);
            say($"Using the Remastery copy at {output}.");
            return new Outcome(output, true, []);
        }
        if (source.Length == 0) throw new Grade7Exception("Choose the folder Asheron's Call 2 is installed in.");
        source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
        if (CheckSource(source) is { } problem) throw new Grade7Exception(problem);
        if (output.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || output.Equals(source, StringComparison.OrdinalIgnoreCase))
            throw new Grade7Exception("The Grade 10 copy has to be made outside the installed game's own folder.");
        if (Directory.Exists(output) || File.Exists(output))
            throw new Grade7Exception($"There is already something at {output} that is not a finished Grade 10 copy. Rename or remove it, then try again.");
        if (!File.Exists(ToolPath)) throw new Grade7Exception($"The remastering tool ({Path.GetFileName(ToolPath)}) is not beside the Player. Download the Player again from {TunnelLink.SiteHost}.");
        try
        {
            var free = new DriveInfo(Path.GetPathRoot(output)!).AvailableFreeSpace;
            var needed = SpaceNeeded(source);
            if (free < needed)
                throw new Grade7Exception($"The Grade 10 copy needs about {needed / (1024.0 * 1024 * 1024):0.0} GB free on {Path.GetPathRoot(output)} and there is {free / (1024.0 * 1024 * 1024):0.0} GB. Free some space and try again.");
        }
        catch (ArgumentException) { /* a network path: the disk's size is not known */ }

        var building = output + ".building";
        var staging = Path.Combine(work, "layer-" + Guid.NewGuid().ToString("N"));
        var warnings = new List<string>();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            if (Directory.Exists(building)) { say("Removing what an earlier, stopped build left…"); Directory.Delete(building, recursive: true); }

            // 1. Everything to be downloaded, taken and checked first: a failure now costs seconds, not the minutes of the build.
            say($"Asking {TunnelLink.SiteHost} for the graphics layer…");
            var layer = await FetchAsync(cancel) ?? throw new Grade7Exception($"{TunnelLink.SiteHost} gave no usable graphics layer information (the site may not publish it yet).");
            var pack = Path.Combine(staging, "pack");
            await TakePackAsync(layer, staging, pack, say, cancel);
            await TakeExternalAsync(layer, pack, say, cancel);

            // 2. The textures and lighting: the game's files copied, then made over (the part that takes minutes).
            say("Making the Grade 10 copy of your game: the textures are enlarged, the lighting set, the models smoothed and the ground covered. This takes several minutes; your installed game is not changed.");
            var built = await RunToolAsync(["build-grade7", source, building], say, cancel);
            if (built.Exit != 0 || !File.Exists(Path.Combine(building, "remaster-grade1.json")))
                throw new Grade7Exception($"The remastering tool stopped (exit {built.Exit}): {LastLine(built.Output)}");

            // 3. The graphics layer, and its manifest (the launcher looks at it at each Play).
            say("Installing the d3d8to9 and ReShade graphics layer…");
            InstallLayer(pack, building);

            // 4. The three steps the launcher runs for a Remastery copy at Play; each only says so when it fails (the game still starts, without that touch).
            string? armorResult = null; // (written into its marker once the portal archive has its final length, as the launcher does)
            foreach (var (step, what) in new[] { ("title-page", "Kingsland's title page"), ("armor-ethics", "the Armor-Ethics headgear and the inventory figure's lights"), ("gun-banner", "the game's start-up line") })
            {
                say($"Adding {what}…");
                var done = await RunToolAsync([step, building], line => { }, cancel);
                if (done.Exit != 0) { warnings.Add($"{what} could not be added ({LastLine(done.Output)})"); say($"! {warnings[^1]}"); continue; }
                if (step == "title-page") File.WriteAllText(Path.Combine(building, TitlePageMarker), done.Output);
                else if (step == "armor-ethics") { armorResult = done.Output; MarkGrade(building); }
            }
            if (armorResult is not null)
                File.WriteAllText(Path.Combine(building, ArmorEthicsMarker), new JsonObject { ["version"] = ArmorEthicsVersion, ["portal"] = PortalStamp(building), ["result"] = armorResult }
                    .ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

            // 5. The check the Player makes at each Play, on the finished copy, then the copy takes its name.
            say("Checking the finished copy…");
            await Task.Run(() => ClientArchiveCheck.Verify(building, (percent, detail) => say($"{percent}% {detail}")), cancel);
            cancel.ThrowIfCancellationRequested();
            Directory.Move(building, output);
            say($"The Remastery copy is ready at {output}.");
            return new Outcome(output, false, warnings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or HttpRequestException or TaskCanceledException or System.ComponentModel.Win32Exception)
        {
            if (cancel.IsCancellationRequested) throw new OperationCanceledException(cancel);
            throw new Grade7Exception(ex.Message, ex);
        }
        finally
        {
            TryDelete(building); TryDelete(staging); // (a finished copy has been renamed by now, so only a failed or stopped one is removed)
        }
    }

    public static string PortalStamp(string folder)
    {
        var portal = new FileInfo(Path.Combine(folder, "portal.dat"));
        return $"{portal.Length}:{portal.LastWriteTimeUtc.Ticks}";
    }

    private static void TryDelete(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* removed at the next build */ }
    }

    private static string LastLine(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? "no message";

    // ---------- downloads ----------

    /// <summary>Downloads <paramref name="uri"/> to <paramref name="target"/>; taken only at the size and SHA-256 given (what was fetched is discarded otherwise).</summary>
    private static async Task DownloadCheckedAsync(Uri uri, string target, long size, string sha256, CancellationToken cancel)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var part = target + ".part";
        Exception? last = null;
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                using var http = Http(TimeSpan.FromMinutes(5));
                using var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancel);
                response.EnsureSuccessStatusCode();
                await using (var source = await response.Content.ReadAsStreamAsync(cancel))
                await using (var file = File.Create(part))
                {
                    var buffer = new byte[81920]; long total = 0; int read;
                    while ((read = await source.ReadAsync(buffer, cancel)) > 0)
                    {
                        total += read;
                        if (total > size) throw new InvalidDataException($"{Path.GetFileName(target)} is larger than the published {size} bytes");
                        await file.WriteAsync(buffer.AsMemory(0, read), cancel);
                    }
                    if (total != size) throw new InvalidDataException($"{Path.GetFileName(target)} is not the size published ({total} of {size} bytes)");
                }
                string hash;
                await using (var check = File.OpenRead(part)) hash = Convert.ToHexString(await SHA256.HashDataAsync(check, cancel)).ToLowerInvariant();
                if (hash != sha256) { File.Delete(part); throw new InvalidDataException($"{Path.GetFileName(target)} does not match the SHA-256 published for it, so it was discarded"); }
                File.Move(part, target, overwrite: true);
                return;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancel.IsCancellationRequested) // a hiccup: asked again (a wrong size or hash is not retried)
            {
                last = ex;
                try { File.Delete(part); } catch (IOException) { }
                await Task.Delay(TimeSpan.FromSeconds(2 * attempt), cancel);
            }
        }
        throw new Grade7Exception($"Could not download {uri.Host}{uri.AbsolutePath}: {last?.Message}");
    }

    private static async Task TakePackAsync(Layer layer, string staging, string pack, Action<string> say, CancellationToken cancel)
    {
        say($"Downloading the graphics layer pack ({layer.File}, {layer.Size / 1024} KB)…");
        var zip = Path.Combine(staging, layer.File);
        await DownloadCheckedAsync(new Uri(Updater.ManifestUri, "/download/" + layer.File), zip, layer.Size, layer.Sha256, cancel);
        Directory.CreateDirectory(pack);
        var root = Path.GetFullPath(pack) + Path.DirectorySeparatorChar;
        using var archive = ZipFile.OpenRead(zip);
        var entries = archive.Entries.Where(e => e.Name.Length > 0).ToList();
        // Every path is looked at before anything is written, and only what the layer uses is taken.
        foreach (var entry in entries)
        {
            var path = NormalPath(entry.FullName);
            if (path is null || !PackPathAllowed(path)) throw new InvalidDataException($"the pack holds {entry.FullName}, which the layer does not use, so it was refused");
            if (!Path.GetFullPath(Path.Combine(pack, path)).StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("the pack holds a path outside its folder, so it was refused");
        }
        if (entries.Sum(e => e.Length) > MaxUnpackedBytes) throw new InvalidDataException("the pack unpacks to far more than a graphics layer");
        foreach (var entry in entries)
        {
            var destination = Path.GetFullPath(Path.Combine(pack, NormalPath(entry.FullName)!));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination, overwrite: true);
        }
        foreach (var need in new[] { "d3d8.dll", "d3d9.dll", "ReShadePreset.ini", "ReShade.ini" })
            if (!File.Exists(Path.Combine(pack, need))) throw new InvalidDataException($"the pack holds no {need}");
    }

    /// <summary>What a layer pack may hold: the two DLLs, ReShade's two settings files, the licences, the shaders and the mask picture.</summary>
    public static bool PackPathAllowed(string path) =>
        path is "d3d8.dll" or "d3d9.dll" or "ReShade.ini" or "ReShadePreset.ini" ||
        path.StartsWith("graphics-layer-licenses/", StringComparison.Ordinal) && path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("reshade-shaders/Shaders/", StringComparison.Ordinal) && (path.EndsWith(".fx", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".fxh", StringComparison.OrdinalIgnoreCase)) ||
        path.StartsWith("reshade-shaders/Textures/", StringComparison.Ordinal) && path.EndsWith(".png", StringComparison.OrdinalIgnoreCase);

    private static async Task TakeExternalAsync(Layer layer, string pack, Action<string> say, CancellationToken cancel)
    {
        if (layer.External.Count == 0) return;
        say($"Fetching {layer.External.Count} shader files from their authors' own repositories (each is checked against its SHA-256)…");
        foreach (var item in layer.External)
        {
            var destination = Path.GetFullPath(Path.Combine(pack, item.Path));
            if (File.Exists(destination)) throw new InvalidDataException($"{item.Path} is both in the pack and fetched, so the layer was refused");
            await DownloadCheckedAsync(new Uri(item.Url), destination, item.Size, item.Sha256, cancel);
        }
    }

    // ---------- the layer in the copy ----------

    /// <summary>The pack's files into the copy (never over one of the game's), then the layer's manifest as tools\Install-GraphicsLayer.ps1 writes it.</summary>
    private static void InstallLayer(string pack, string client)
    {
        var files = new List<JsonObject>();
        foreach (var source in Directory.EnumerateFiles(pack, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            var relative = Path.GetRelativePath(pack, source);
            var destination = Path.Combine(client, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            if (File.Exists(destination)) throw new InvalidDataException($"{relative} is already in the game's files and would be replaced, so the layer was not put in");
            File.Copy(source, destination);
            // The manifest holds what must stay as it is: not the licences, and not ReShade's two settings files (ReShade rewrites ReShade.ini as it runs, and a player may
            // change either), which the launcher's check at Play would otherwise call "changed".
            if (!relative.StartsWith("graphics-layer-licenses", StringComparison.OrdinalIgnoreCase) && relative is not ("ReShade.ini" or "ReShadePreset.ini"))
                files.Add(new JsonObject { ["path"] = relative, ["sha256"] = Hash(destination) });
        }
        var manifest = new JsonObject
        {
            ["installed"] = DateTime.Now.ToString("s"), ["grade"] = 7, ["wrapper"] = "d3d8to9",
            ["wrapperSha256"] = Hash(Path.Combine(client, "d3d8.dll")), ["reshade"] = Hash(Path.Combine(client, "d3d9.dll")), ["files"] = new JsonArray(files.ToArray<JsonNode?>())
        };
        File.WriteAllText(Path.Combine(client, LayerManifest), manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
    }

    private static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    // ---------- the remastering tool ----------

    private static async Task<(int Exit, string Output)> RunToolAsync(string[] arguments, Action<string> line, CancellationToken cancel)
    {
        var info = new ProcessStartInfo(ToolPath)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(ToolPath))!
        };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        var output = new StringBuilder();
        using var process = new Process { StartInfo = info };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) { lock (output) output.AppendLine(e.Data); line(e.Data.Trim()); } };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) { lock (output) output.AppendLine(e.Data); line("! " + e.Data.Trim()); } };
        try { process.Start(); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { throw new Grade7Exception($"The remastering tool could not start: {ex.Message}", ex); }
        process.BeginOutputReadLine(); process.BeginErrorReadLine();
        using (cancel.Register(() => { try { process.Kill(entireProcessTree: true); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { } }))
            await process.WaitForExitAsync(CancellationToken.None);
        cancel.ThrowIfCancellationRequested();
        process.WaitForExit(); // the output events are all delivered once this returns
        lock (output) return (process.ExitCode, output.ToString().Trim());
    }

    // ---------- Remastery off, or a grade chosen ----------

    /// <summary>
    /// The parts of a Remastery copy that can be switched at Play, set for the grade chosen in the Player (4 December 2026, your "add disable
    /// remastery and enable remastery grade 1 to 10"): the graphics layer (d3d8to9 and ReShade, from Grade 6) and the far grass (Grade 10, the
    /// tool's <c>grass-distance</c>); the game's own options follow the same grade at its start (ui\GamePreferences.cs PlayedGrade). The textures,
    /// models and ground the copy was made with stay in its data, and the game's Options window keeps choosing between its new and its original
    /// textures. Returns what changed, and a problem to tell (the game starts anyway).
    /// </summary>
    public static async Task<(List<string> Changed, string? Problem)> ApplyChoiceAsync(string folder, int grade, CancellationToken cancel)
    {
        var changed = new List<string>();
        try
        {
            if (File.Exists(Path.Combine(folder, LayerManifest)))
            {
                var on = grade >= 6;
                foreach (var dll in new[] { "d3d8.dll", "d3d9.dll" })
                {
                    var live = Path.Combine(folder, dll); var off = live + ".off";
                    if (on && !File.Exists(live) && File.Exists(off)) { File.Move(off, live); changed.Add($"the graphics layer's {dll} on"); }
                    else if (!on && File.Exists(live)) { File.Move(live, off, true); changed.Add($"the graphics layer's {dll} off"); }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return (changed, $"The graphics layer could not be switched ({ex.Message})."); }
        if (!File.Exists(ToolPath)) return (changed, null);
        var run = await RunToolAsync(["grass-distance", folder, grade >= 10 ? "on" : "off"], _ => { }, cancel);
        if (run.Exit != 0) return (changed, $"The grass distance could not be set ({LastLine(run.Output)}).");
        if (run.Output.Contains(", changed", StringComparison.Ordinal)) changed.Add(grade >= 10 ? "the far grass on" : "the grass at its 2002 distance");
        return (changed, null);
    }

    // ---------- a copy made by an earlier release ----------

    /// <summary>Whether a Remastery copy holds this release's Armor-Ethics records: the launcher's marker, its version, and the portal.dat it was written for.</summary>
    public static bool ArmorEthicsCurrent(string folder)
    {
        try
        {
            var marker = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, ArmorEthicsMarker)));
            return marker?["version"]?.GetValue<int>() == ArmorEthicsVersion && marker["portal"]?.GetValue<string>() == PortalStamp(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException) { return false; }
    }

    /// <summary>
    /// Brings a Remastery copy up to this release (0.4.93: the Grade 8 models, the smooth meshes cut once more; the tool's <c>armor-ethics</c> step runs them after the headgear),
    /// as the launcher does at its Play: the tool's <c>armor-ethics</c> (it adds only what the copy lacks) and <c>gun-banner</c>, then the
    /// marker. Null when the copy needed nothing or was brought up to date; else a note for the player (the game still starts, as before).
    /// </summary>
    public static async Task<string?> EnsureArmorEthicsAsync(string folder, Action<string> say, CancellationToken cancel)
    {
        if (!File.Exists(Path.Combine(folder, "remaster-grade1.json")) || ArmorEthicsCurrent(folder)) return null;
        if (!File.Exists(ToolPath)) return "The remastering tool is not beside the Player, so this copy was not brought up to date (the models stay as in 2002).";
        try
        {
            say("Updating this Remastery copy to Grade 10 with more even grass and wildflowers visible at a distance…");
            var done = await RunToolAsync(["armor-ethics", folder], _ => { }, cancel);
            if (done.Exit != 0) return $"This copy could not be brought up to date ({LastLine(done.Output)}); its headgear and models stay as they were.";
            try { await RunToolAsync(["gun-banner", folder], _ => { }, cancel); } // the line the game says at each start (also set by the launcher's step)
            catch (Grade7Exception) { /* only a touch */ }
            File.WriteAllText(Path.Combine(folder, ArmorEthicsMarker), new JsonObject { ["version"] = ArmorEthicsVersion, ["portal"] = PortalStamp(folder), ["result"] = done.Output }
                .ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            MarkGrade(folder);
            return null;
        }
        catch (Grade7Exception ex) { return ex.Message; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return $"This copy could not be brought up to date ({ex.Message})."; }
    }

    /// <summary>Record the current grade in the installed layer manifest after the archive upgrade succeeds.</summary>
    public static void MarkGrade(string folder)
    {
        if (Environment.GetEnvironmentVariable("MODAC2_NO_MEADOW") == "1") return;
        var path = Path.Combine(folder, LayerManifest);
        try
        {
            if (JsonNode.Parse(File.ReadAllText(path)) is not JsonObject manifest || manifest["grade"]?.GetValue<int>() >= Grade) return;
            manifest["grade"] = Grade;
            File.WriteAllText(path, manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException) { }
    }

    // ---------- without a window (for the tests) ----------

    /// <summary>
    /// <c>--grade7 --source DIR [--output DIR] [--data DIR] [--report FILE]</c>: makes the Grade 7 copy without the Player's window. Exit code <see cref="Built"/>,
    /// <see cref="AlreadyThere"/> or <see cref="Failed"/>; the report says what happened.
    /// </summary>
    public static int Run(string[] args)
    {
        string Arg(string name)
        {
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : "";
        }
        var report = Arg("--report");
        int Say(int code, string line)
        {
            if (report.Length > 0) File.AppendAllLines(report, [line]);
            return code;
        }
        if (!Enabled) return Say(Failed, "REFUSED  this edition does not make Grade 10 copies from the site");
        var source = Arg("--source");
        var output = Arg("--output").Length > 0 ? Arg("--output") : DefaultFolder;
        var work = Path.Combine(Arg("--data").Length > 0 ? Arg("--data") : PlayerVault.DefaultFolder, "grade7");
        try
        {
            var outcome = BuildAsync(source, output, work, line => { if (report.Length > 0) File.AppendAllLines(report, ["  " + line]); }, CancellationToken.None).GetAwaiter().GetResult();
            foreach (var warning in outcome.Warnings) Say(Built, "WARNING  " + warning);
            return outcome.AlreadyThere ? Say(AlreadyThere, $"ALREADY  {outcome.Folder}") : Say(Built, $"BUILT  {outcome.Folder}");
        }
        catch (Grade7Exception ex) { return Say(Failed, "REFUSED  " + ex.Message); }
        catch (OperationCanceledException) { return Say(Failed, "REFUSED  stopped"); }
    }

    /// <summary>
    /// <c>--update-copy DIR [--report FILE]</c>: what the Play button does first for a Remastery copy (<see cref="EnsureArmorEthicsAsync"/>), without the window.
    /// Exit code <see cref="Built"/> when the copy is up to date (now or already); <see cref="Failed"/> with the note in the report when it could not be.
    /// </summary>
    public static int RunUpdateCopy(string[] args)
    {
        var report = "";
        var folder = args.Length > 0 ? args[0] : "";
        for (var i = 1; i + 1 < args.Length; i++) if (args[i] == "--report") report = args[i + 1];
        void Say(string line) { if (report.Length > 0) File.AppendAllLines(report, [line]); }
        if (folder.Length == 0 || !File.Exists(Path.Combine(folder, "remaster-grade1.json"))) { Say("REFUSED  not a Remastery copy"); return Failed; }
        var note = EnsureArmorEthicsAsync(folder, line => Say("  " + line), CancellationToken.None).GetAwaiter().GetResult();
        if (note is not null) { Say("WARNING  " + note); return Failed; }
        Say(ArmorEthicsCurrent(folder) ? "CURRENT  the copy holds this release's headgear" : "CURRENT  nothing to do");
        return Built;
    }
}
