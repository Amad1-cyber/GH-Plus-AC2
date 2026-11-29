namespace MODAC2;

/// <summary>
/// The Kingsland world: the server's own copy of the data files it builds the game world from, taken from the installed
/// Asheron's Call 2 folder. The server only ever reads these files, but with its own copy it no longer depends on
/// the install in Program Files (which Windows treats specially: see UAC's VirtualStore), a game update or a repair
/// cannot change the world under a running server, and the original files are never opened by the server at all.
/// The game client keeps using the installed folder.
/// </summary>
internal static class WorldCopy
{
    /// <summary>The name the game shows for the world.</summary>
    public const string WorldName = "Kingsland";

    /// <summary>The files the server reads (the first three) and the small cell file that belongs with them. The language
    /// files other than English and the client itself are not needed by a server.</summary>
    private static readonly string[] Needed = ["portal.dat", "cell_1.dat", "local_English.dat"];
    private static readonly string[] Optional = ["cell_2.dat"];

    /// <summary>Under the user's local data, not in the program folder: the copy is over a gigabyte, and the program folder lives in OneDrive.</summary>
    public static string DefaultDirectory => Environment.GetEnvironmentVariable("MOD_AC2S_WORLD_COPY") is { Length: > 0 } testCopy
        ? Path.GetFullPath(testCopy) : Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MOD-AC2S", "Worlds", WorldName);

    /// <summary>The files to copy from this game folder: the needed ones always, the optional ones when the game folder has them.</summary>
    private static IEnumerable<string> FilesOf(string source) =>
        Needed.Concat(Optional.Where(name => File.Exists(Path.Combine(source, name))));

    /// <summary>Whether the copy holds every file of the game folder, each as long as the original.</summary>
    public static bool IsComplete(string source, string copy)
    {
        try
        {
            if (!Directory.Exists(source) || !Directory.Exists(copy)) return false;
            if (!Needed.All(name => File.Exists(Path.Combine(source, name)))) return false;
            return FilesOf(source).All(name =>
                File.Exists(Path.Combine(copy, name)) &&
                new FileInfo(Path.Combine(copy, name)).Length == new FileInfo(Path.Combine(source, name)).Length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>The folder the server should read: the copy when it is complete, otherwise the game folder itself.</summary>
    public static string Resolve(string source, string copy) => IsComplete(source, copy) ? copy : source;

    /// <summary>The bytes that would be copied from this game folder for a copy that has none of them yet.</summary>
    public static long Size(string source) => FilesOf(source).Where(name => File.Exists(Path.Combine(source, name)))
        .Sum(name => new FileInfo(Path.Combine(source, name)).Length);

    /// <summary>
    /// Brings the copy up to date and returns how many files were copied. A file that is already there with the original's
    /// length is left alone. Each file is written under a temporary name and renamed when whole, so an interrupted copy
    /// (a full disk, a cancel, a power cut) never leaves a short file that looks finished.
    /// </summary>
    public static int Install(string source, string copy, Action<string>? report = null, CancellationToken cancel = default)
    {
        var from = Path.GetFullPath(source).TrimEnd('\\', '/');
        var to = Path.GetFullPath(copy).TrimEnd('\\', '/');
        if (from.Equals(to, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The world copy has to be a different folder from the game folder.");
        foreach (var name in Needed)
            if (!File.Exists(Path.Combine(from, name)))
                throw new FileNotFoundException($"The game folder has no {name}.", Path.Combine(from, name));

        Directory.CreateDirectory(to);
        var toCopy = FilesOf(from).Where(name =>
            !File.Exists(Path.Combine(to, name)) ||
            new FileInfo(Path.Combine(to, name)).Length != new FileInfo(Path.Combine(from, name)).Length).ToList();
        var bytes = toCopy.Sum(name => new FileInfo(Path.Combine(from, name)).Length);
        if (toCopy.Count > 0)
        {
            var free = new DriveInfo(Path.GetPathRoot(to)!).AvailableFreeSpace;
            if (free < bytes + (64L << 20))
                throw new IOException($"There is not enough room for the world copy: it needs {bytes / (1 << 20)} MB and {free / (1 << 20)} MB are free.");
        }

        var done = 0;
        foreach (var name in toCopy)
        {
            cancel.ThrowIfCancellationRequested();
            var original = Path.Combine(from, name);
            var target = Path.Combine(to, name);
            var part = target + ".part";
            var length = new FileInfo(original).Length;
            report?.Invoke($"Copying {name} ({length / (1 << 20)} MB)...");
            try
            {
                using (var input = new FileStream(original, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan))
                using (var output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20, FileOptions.SequentialScan))
                {
                    var buffer = new byte[1 << 20];
                    int read;
                    while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        cancel.ThrowIfCancellationRequested();
                        output.Write(buffer, 0, read);
                    }
                }
                if (new FileInfo(part).Length != length)
                    throw new IOException($"{name} was copied short ({new FileInfo(part).Length} of {length} bytes).");
                File.Move(part, target, overwrite: true);
            }
            catch
            {
                try { File.Delete(part); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                throw;
            }
            done++;
        }
        report?.Invoke(done == 0 ? "The Kingsland world copy is already complete." : $"Copied {done} file(s) into the Kingsland world copy.");
        return done;
    }
}
