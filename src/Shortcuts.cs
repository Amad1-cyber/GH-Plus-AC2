using System.Runtime.InteropServices;

namespace MODAC2;

internal static class Shortcuts
{
    /// <summary>The shortcut's own name, so the desktop shows which version and build it starts.</summary>
    public static string Title => $"{AppInfo.Name} Version {AppInfo.VersionNumber} and BUILD {AppInfo.BuildNumber}";

    /// <summary>The desktop folder. The tests point it elsewhere with MOD_AC2S_DESKTOP, so they never touch the real one.</summary>
    private static string Desktop =>
        Environment.GetEnvironmentVariable("MOD_AC2S_DESKTOP") is { Length: > 0 } folder
            ? folder
            : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

    private static string ProgramPath =>
        Environment.ProcessPath ?? throw new InvalidOperationException("The program's own path is unknown.");

    /// <summary>
    /// Puts the shortcut on the desktop, named for this version and build, and removes this program's older shortcuts
    /// (named for whatever version they were made at). Returns the new shortcut's path.
    /// </summary>
    public static string CreatePlay()
    {
        var exe = ProgramPath;
        var path = Path.Combine(Desktop, Title + ".lnk");
        Directory.CreateDirectory(Desktop);

        var type = Type.GetTypeFromProgID("WScript.Shell")
                   ?? throw new InvalidOperationException("Windows Script Host is not available, so a shortcut cannot be made.");
        object shell = Activator.CreateInstance(type)!;
        try
        {
            var older = Ours(shell).Where(file => !file.Equals(path, StringComparison.OrdinalIgnoreCase)).ToList();

            dynamic link = ((dynamic)shell).CreateShortcut(path);
            try
            {
                link.TargetPath = exe;
                link.Arguments = "--play";
                link.WorkingDirectory = Path.GetDirectoryName(exe);
                link.Description = $"{Title}: start the server and play Asheron's Call 2";
                link.IconLocation = exe + ",0";
                link.Save();
            }
            finally { Marshal.FinalReleaseComObject(link); }

            foreach (var file in older)
                try { File.Delete(file); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* left as it was */ }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
        return path;
    }

    /// <summary>
    /// The sign-in shortcut that starts this program with <c>--online</c> (0.4.44, your "we want that online all the time"):
    /// whenever you sign in to Windows, the server starts and Kingsland opens at www.mod-ac2.net, minimized.
    /// </summary>
    private static string StartupLink =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), AppInfo.Name + " - Kingsland online.lnk");

    public static bool OnlineAtSignIn => File.Exists(StartupLink);

    public static void SetOnlineAtSignIn(bool on)
    {
        if (!on) { if (File.Exists(StartupLink)) File.Delete(StartupLink); return; }
        var type = Type.GetTypeFromProgID("WScript.Shell")
                   ?? throw new InvalidOperationException("Windows Script Host is not available, so a shortcut cannot be made.");
        object shell = Activator.CreateInstance(type)!;
        try
        {
            dynamic link = ((dynamic)shell).CreateShortcut(StartupLink);
            try
            {
                link.TargetPath = ProgramPath;
                link.Arguments = "--online";
                link.WorkingDirectory = Path.GetDirectoryName(ProgramPath);
                link.WindowStyle = 7; // minimized
                link.Description = "Opens Kingsland online at www.mod-ac2.net when you sign in to Windows";
                link.IconLocation = ProgramPath + ",0";
                link.Save();
            }
            finally { Marshal.FinalReleaseComObject(link); }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
    }

    /// <summary>Renames this program's existing desktop shortcut for this version and build. Null if there is none: nothing is created.</summary>
    public static string? UpdateExisting()
    {
        var type = Type.GetTypeFromProgID("WScript.Shell");
        if (type is null || !Directory.Exists(Desktop)) return null;
        object shell = Activator.CreateInstance(type)!;
        bool any;
        try { any = Ours(shell).Any(); }
        finally { Marshal.FinalReleaseComObject(shell); }
        return any ? CreatePlay() : null;
    }

    /// <summary>
    /// Shortcuts on the desktop named like this program that really do start it. A file that only shares the start of
    /// the name (someone's notes, a link to something else) is not ours and is left alone.
    /// </summary>
    private static IEnumerable<string> Ours(object shell)
    {
        dynamic wsh = shell;
        var folder = Path.GetDirectoryName(ProgramPath)!;
        foreach (var file in Directory.EnumerateFiles(Desktop, AppInfo.Name + "*.lnk"))
        {
            string target;
            dynamic link = wsh.CreateShortcut(file);
            try { target = (string)link.TargetPath; }
            finally { Marshal.FinalReleaseComObject(link); }
            var name = Path.GetFileName(target);
            var here = string.Equals(Path.GetDirectoryName(target), folder, StringComparison.OrdinalIgnoreCase);
            // Earlier builds named the program MODAC2.exe.
            if (here && (name.Equals(Path.GetFileName(ProgramPath), StringComparison.OrdinalIgnoreCase) ||
                         name.Equals("MODAC2.exe", StringComparison.OrdinalIgnoreCase)))
                yield return file;
        }
    }
}
