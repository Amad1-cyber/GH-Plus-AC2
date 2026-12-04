using System.Diagnostics;
using System.Text.Json;
using MODAC2.WorldCraft;

namespace MODAC2.WorldCraftApp;

/// <summary>
/// A Fallen Kings world World Craft can edit (0.5.4): its World Craft document, the editor-runtime folder its server writes
/// (catalog.json, terrain.bin, players.json) and its game folder. Kingsland's server keeps them in its own folder
/// (content\world-craft.json, editor-runtime\); a MOD-AC2Server Tool world in its world folder (world-craft.json, editor-runtime\),
/// which the tool passes to its server with --world-craft and --editor-runtime.
/// </summary>
internal sealed record CraftWorld(string Title, string Kind, string CraftFile, string Runtime, string GameFolder)
{
    internal sealed record GameSource(string Name, string Folder)
    {
        public override string ToString() => Name;
    }
    public const string Kingsland = "Kingsland", ToolWorld = "Server Tool world", ServerFolder = "Server folder",
        GameData = "Game folder: edits stay in World Craft until sent to a world";
    public bool IsKingsland => Kind == Kingsland;
    public string Catalog => Path.Combine(Runtime, "catalog.json");
    public string Visuals => Path.Combine(Runtime, "visuals.json");
    public string TerrainFile => Path.Combine(Runtime, "terrain.bin");
    public string Players => Path.Combine(Runtime, "players.json");
    public string Backups => Path.Combine(Path.GetDirectoryName(CraftFile)!, "craft-backups");
    public override string ToString() => $"{Title} ({Kind})";

    public static string ToolWorldsRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MOD-AC2Server Tool", "Worlds");

    /// <summary>A server's own folder (the one holding MODAC2.Server.exe): Kingsland's dist\server or any host's.</summary>
    public static CraftWorld FromServer(string serverFolder, string? game = null, string? title = null)
    {
        var folder = Path.GetFullPath(serverFolder);
        var kingsland = File.Exists(Path.Combine(folder, "..", "MOD-AC2S.exe"));
        // Kingsland is edited only by its admins, with the host install's World Craft (it knows Kingsland's admin password); World Craft 1 from
        // the site would otherwise open its folder as any server's, with a registry of its own (0.5.5).
        if (kingsland && !AppInfo.ModAc2)
            throw new IOException("This is Kingsland's server folder. Kingsland is edited only with the World Craft of its host install " +
                                  "(the worldcraft folder beside MOD-AC2S.exe), which asks for Kingsland's admin password.");
        game ??= LauncherGame(Path.Combine(folder, "..", "settings.json")) ?? "";
        return new(title ?? (kingsland ? "Kingsland" : Path.GetFileName(folder)), kingsland ? Kingsland : ServerFolder,
            Path.Combine(folder, "content", "world-craft.json"), Path.Combine(folder, "editor-runtime"), game);
    }

    /// <summary>A MOD-AC2Server Tool world's folder (profile.json, characters.json, editor-runtime\).</summary>
    public static CraftWorld FromToolWorld(string worldFolder)
    {
        var folder = Path.GetFullPath(worldFolder);
        using var profile = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "profile.json")));
        var title = profile.RootElement.TryGetProperty("Title", out var t) ? t.GetString() ?? "World" : "World";
        var game = profile.RootElement.TryGetProperty("GameFolder", out var g) ? g.GetString() ?? "" : "";
        return new(title, ToolWorld, Path.Combine(folder, "world-craft.json"), Path.Combine(folder, "editor-runtime"), game);
    }

    /// <summary>Whatever folder was chosen: a server folder, a Server Tool world, a Fallen Kings game folder, or a folder holding an editor-runtime.</summary>
    public static CraftWorld FromFolder(string folder)
    {
        if (File.Exists(Path.Combine(folder, "project.json"))) return FromProject(folder);
        if (File.Exists(Path.Combine(folder, "MODAC2.Server.exe"))) return FromServer(folder);
        if (File.Exists(Path.Combine(folder, "profile.json"))) return FromToolWorld(folder);
        if (IsGameFolder(folder)) return FromGame(folder);
        if (Directory.Exists(Path.Combine(folder, "editor-runtime")))
            return new(Path.GetFileName(Path.GetFullPath(folder)), ServerFolder, Path.Combine(folder, "world-craft.json"), Path.Combine(folder, "editor-runtime"), "");
        throw new IOException("Choose a world's server folder (with MODAC2.Server.exe), a Server Tool world folder (with profile.json), a Fallen Kings " +
                              "game folder (with portal.dat and cell_1.dat) or a folder holding an editor-runtime.");
    }

    /// <summary>A folder holding the game's own world data (the installed game, or a Remastery copy of it).</summary>
    public static bool IsGameFolder(string folder) =>
        File.Exists(Path.Combine(folder, "portal.dat")) && File.Exists(Path.Combine(folder, "cell_1.dat"));

    /// <summary>World Craft's own worlds: the edits of a world opened straight from a game folder are kept here, one folder per game folder.</summary>
    public static string OwnWorldsRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MOD-AC2 World Craft", "Worlds");
    private static string ProjectsRoot => Path.Combine(OwnWorldsRoot, "Projects");

    internal static List<GameSource> GameSources(string? worldGame = null)
    {
        var options = new List<GameSource>();
        if (worldGame is { Length: > 0 } && IsGameFolder(worldGame)) options.Add(new GameSource("World game data", worldGame));
        var original = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft Games", "Asheron's Call 2");
        if (IsGameFolder(original)) options.Add(new GameSource("Original game", original));
        var remastery = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MOD-AC2S");
        if (Directory.Exists(remastery))
            foreach (var folder in Directory.EnumerateDirectories(remastery, "Remaster-*-Client-*").Where(IsGameFolder).OrderBy(f => f))
            {
                var label = Path.GetFileName(folder).Replace("Remaster-", "Remastery ").Replace("-Client-", " · ");
                try
                {
                    using var marker = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "graphics-layer.json")));
                    if (marker.RootElement.TryGetProperty("grade", out var grade) && grade.TryGetInt32(out var number))
                        label = $"Remastery Grade {number} · {Path.GetFileName(folder)}";
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { }
                options.Add(new GameSource(label, folder));
            }
        return options.DistinctBy(source => Path.GetFullPath(source.Folder), StringComparer.OrdinalIgnoreCase).ToList();
    }

    private sealed record ProjectInfo(string Title, string GameFolder);

    internal static CraftWorld FromProject(string directory)
    {
        var folder = Path.GetFullPath(directory);
        var profile = JsonSerializer.Deserialize<ProjectInfo>(File.ReadAllText(Path.Combine(folder, "project.json")))
            ?? throw new InvalidDataException("The World Craft project has no settings.");
        return new(profile.Title, GameData, Path.Combine(folder, "world-craft.json"), Path.Combine(folder, "editor-runtime"), profile.GameFolder);
    }

    internal static CraftWorld CreateProject(string title, string gameFolder, int blocksWide, int blocksHigh, int block, double x, double y)
    {
        title = title.Trim();
        if (title.Length is < 1 or > 64 || title.Any(char.IsControl)) throw new InvalidDataException("Enter a world name of 1–64 characters.");
        if (blocksWide is < 1 or > 256 || blocksHigh is < 1 or > 256 || block is < 0 or > 0xFFFF ||
            !double.IsFinite(x) || !double.IsFinite(y) || x < 0 || x >= Terrain.Block || y < 0 || y >= Terrain.Block)
            throw new InvalidDataException("Use a size of 1–256 landblocks per side, a four-digit hexadecimal start landblock and X/Y from 0 to less than 160 metres.");
        gameFolder = Path.GetFullPath(gameFolder);
        if (!IsGameFolder(gameFolder)) throw new InvalidDataException("Choose an installed game or Remastery folder.");

        var folder = Path.Combine(ProjectsRoot, Guid.NewGuid().ToString("N"));
        var world = new CraftWorld(title, GameData, Path.Combine(folder, "world-craft.json"), Path.Combine(folder, "editor-runtime"), gameFolder);
        var wx = (block >> 8) * Terrain.Block + x;
        var wy = (block & 255) * Terrain.Block + y;
        var (cell, localX, localY) = SceneView.CellAt(wx, wy);
        var point = new CraftPoint { Cell = cell, X = localX, Y = localY };
        using (var assets = NativeModels.Open(world))
            point.Z = (float)(assets?.StartHeight(point.CellId, x, y) ?? throw new InvalidDataException("No outdoor surface was found at that start."));

        var extent = new CraftExtent(Math.Clamp((block >> 8) - blocksWide / 2, 0, 256 - blocksWide),
            Math.Clamp((block & 255) - blocksHigh / 2, 0, 256 - blocksHigh), blocksWide, blocksHigh);
        var document = new CraftDocument { Editor = new CraftEditorState { Extent = extent } };
        foreach (var species in new[] { "Human", "Lugian", "Tumerok" }) document.PlayerStarts[species] = CraftDocument.Clone(point);
        document.Save(world.CraftFile);
        File.WriteAllText(Path.Combine(folder, "project.json"), JsonSerializer.Serialize(new ProjectInfo(title, gameFolder)));
        return world;
    }

    /// <summary>
    /// A Fallen Kings world straight from a game folder (0.5.4, your "World Craft should be able to open all worlds that are game types"):
    /// nobody has to host it first. Its edits live in World Craft's own folder for that game folder; any server given that world-craft.json
    /// (--world-craft) applies them.
    /// </summary>
    public static CraftWorld FromGame(string gameFolder)
    {
        var game = Path.GetFullPath(gameFolder).TrimEnd(Path.DirectorySeparatorChar);
        var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(game.ToLowerInvariant())))[..12];
        var name = string.Concat(Path.GetFileName(game).Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-')).Trim();
        var folder = Path.Combine(OwnWorldsRoot, $"{(name.Length > 0 ? name : "Game")}-{key}");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "game-folder.txt"), game);
        return new(Path.GetFileName(game), GameData, Path.Combine(folder, "world-craft.json"), Path.Combine(folder, "editor-runtime"), game);
    }

    /// <summary>
    /// The worlds on this PC: Kingsland beside this app (the MOD-AC2S host install), every Server Tool world, and every Fallen Kings game
    /// folder found (the worlds' own, the usual install, this PC's Remastery copies, and those World Craft opened before).
    /// </summary>
    public static List<CraftWorld> Discover()
    {
        var found = new List<CraftWorld>();
        void Try(Func<CraftWorld> make) { try { found.Add(make()); } catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or ArgumentException) { } }
        if (Directory.Exists(ProjectsRoot))
            foreach (var project in Directory.EnumerateDirectories(ProjectsRoot).Where(d => File.Exists(Path.Combine(d, "project.json"))))
                Try(() => FromProject(project));
        var beside = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "server"));
        // The server beside this app is a world only in the MOD-AC2S host install (Kingsland) or when a server has run there; the engine World
        // Craft 1 and the Server Tool bring along is not one.
        if (File.Exists(Path.Combine(beside, "MODAC2.Server.exe")) &&
            (AppInfo.ModAc2 && File.Exists(Path.Combine(beside, "..", "MOD-AC2S.exe")) || File.Exists(Path.Combine(beside, "editor-runtime", "catalog.json"))))
            Try(() => FromServer(beside));
        if (Directory.Exists(ToolWorldsRoot))
            foreach (var folder in Directory.EnumerateDirectories(ToolWorldsRoot).Where(f => File.Exists(Path.Combine(f, "profile.json"))))
                Try(() => FromToolWorld(folder));
        var games = new List<string>(found.Select(w => w.GameFolder));
        games.AddRange(GameSources().Select(source => source.Folder));
        if (Directory.Exists(OwnWorldsRoot))
            foreach (var marker in Directory.EnumerateFiles(OwnWorldsRoot, "game-folder.txt", SearchOption.AllDirectories))
                try { games.Add(File.ReadAllText(marker).Trim()); } catch (IOException) { }
        foreach (var game in games.Where(g => g.Length > 0 && IsGameFolder(g)).Select(g => Path.GetFullPath(g).TrimEnd(Path.DirectorySeparatorChar))
                     .Distinct(StringComparer.OrdinalIgnoreCase))
            Try(() => FromGame(game));
        return found;
    }

    /// <summary>
    /// A server engine that can read this world's data for the editor (--craft-export, 0.5.4 build 161 and later): the world's own, or
    /// one beside this app (the host install's server, or the Server Tool's).
    /// </summary>
    public string? Engine(Version? minimum = null)
    {
        var candidates = new List<string>();
        if (Kind is Kingsland or ServerFolder) candidates.Add(Path.Combine(Path.GetDirectoryName(CraftFile)!, "..", "MODAC2.Server.exe"));
        candidates.Add(Path.Combine(AppContext.BaseDirectory, "..", "server", "MODAC2.Server.exe"));
        foreach (var exe in candidates.Select(Path.GetFullPath).Where(File.Exists))
        {
            var version = FileVersionInfo.GetVersionInfo(exe);
            if (new Version(version.FileMajorPart, version.FileMinorPart, version.FileBuildPart, version.FilePrivatePart) >=
                (minimum ?? new Version(0, 5, 4, 161))) return exe;
        }
        return null;
    }

    private static string? LauncherGame(string settings)
    {
        try
        {
            if (!File.Exists(settings)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(settings));
            return doc.RootElement.TryGetProperty("GameDir", out var dir) ? dir.GetString() : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }
}

/// <summary>
/// One editor at a time per world (0.5.4, "real-time locks"): world-craft.lock beside the document names who has it open. A lock whose
/// process has ended on this PC, or that is older than a day, is taken over.
/// </summary>
internal sealed class EditLock : IDisposable
{
    private sealed record Holder(string Machine, string User, int Process, DateTime Since);
    private readonly string _path;
    public bool Held { get; }
    public string? Other { get; }

    public EditLock(string craftFile)
    {
        _path = Path.ChangeExtension(craftFile, ".lock");
        try
        {
            if (File.Exists(_path) && JsonSerializer.Deserialize<Holder>(File.ReadAllText(_path)) is { } holder && Alive(holder))
            { Other = $"{holder.User} on {holder.Machine} since {holder.Since.ToLocalTime():HH:mm}"; return; }
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(new Holder(Environment.MachineName, Environment.UserName, Environment.ProcessId, DateTime.UtcNow)));
            Held = true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { Other = "another editor (the lock could not be read)"; }
    }

    private static bool Alive(Holder holder)
    {
        if (DateTime.UtcNow - holder.Since > TimeSpan.FromDays(1)) return false;
        if (!holder.Machine.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)) return true;
        if (holder.Process == Environment.ProcessId) return false;
        try { using var p = Process.GetProcessById(holder.Process); return !p.HasExited && p.ProcessName.Contains("World Craft", StringComparison.OrdinalIgnoreCase); }
        catch (ArgumentException) { return false; }
    }

    public void Dispose()
    {
        if (!Held) return;
        try { File.Delete(_path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
