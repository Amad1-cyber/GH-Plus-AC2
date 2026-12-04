using System.IO;
using System.Runtime.InteropServices;

namespace MODAC2.Updates;

/// <summary>
/// A desktop shortcut for a program downloaded from www.mod-ac2.net (0.5.4: your "create shortcut for the desktop of each server tool and
/// worldcraft 1"): made at its first start, and pointed again at the program when its folder has moved. A shortcut the user deleted is not
/// made again unless the program moves. Remembered in %LOCALAPPDATA%\&lt;product&gt;\shortcut.txt; the tests point the desktop elsewhere with
/// MOD_AC2S_DESKTOP. Never throws.
/// </summary>
internal static class DesktopShortcut
{
    public static void Ensure(string product, string name, string description)
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (exe is null) return;
            var desktop = Environment.GetEnvironmentVariable("MOD_AC2S_DESKTOP") is { Length: > 0 } folder
                ? folder : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var path = Path.Combine(desktop, name + ".lnk");
            var memory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), product, "shortcut.txt");
            var remembered = File.Exists(memory) ? File.ReadAllText(memory).Trim() : "";
            // Made before for this very program: leave the desktop as the user keeps it (even without the shortcut).
            if (remembered.Equals(exe, StringComparison.OrdinalIgnoreCase)) return;
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type is null) return;
            object shell = Activator.CreateInstance(type)!;
            try
            {
                dynamic link = ((dynamic)shell).CreateShortcut(path);
                try
                {
                    link.TargetPath = exe;
                    link.WorkingDirectory = Path.GetDirectoryName(exe);
                    link.Description = description;
                    link.IconLocation = exe + ",0";
                    link.Save();
                }
                finally { Marshal.FinalReleaseComObject(link); }
            }
            finally { Marshal.FinalReleaseComObject(shell); }
            Directory.CreateDirectory(Path.GetDirectoryName(memory)!);
            File.WriteAllText(memory, exe);
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or
                                       Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
    }
}
