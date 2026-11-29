using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace MODAC2.UI;

/// <summary>Labels the launched game's window, including windows created after the configuration dialog.</summary>
internal static class GameWindowTitle
{
    internal static string Format(string version, string build, string world) =>
        $"Asheron's Call 2  |  MOD-AC2 {version} · Build {build}  |  {world}";

    public static void Track(Process game, string version, string build, string world)
    {
        var title = Format(version, build, world);
        // Own a separate handle: callers may dispose their Process object as soon as the game starts.
        var id = game.Id;
        _ = Task.Run(async () =>
        {
            try
            {
                using var process = Process.GetProcessById(id);
                while (!process.HasExited)
                {
                    EnumWindows((window, parameter) =>
                    {
                        GetWindowThreadProcessId(window, out var owner);
                        if (owner != id) return true;
                        var current = Read(window);
                        if (current.StartsWith("Asheron's Call 2", StringComparison.OrdinalIgnoreCase) && current != title)
                            SendMessageTimeout(window, 0x000C, IntPtr.Zero, title, 0x0002, 500, out _);
                        return true;
                    }, IntPtr.Zero);
                    await Task.Delay(1000).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        });
    }

    internal static string Read(IntPtr window)
    {
        var text = new StringBuilder(512); GetWindowText(window, text, text.Capacity); return text.ToString();
    }

    private delegate bool WindowCallback(IntPtr window, IntPtr parameter);
    [DllImport("user32.dll")]
    private static extern bool EnumWindows(WindowCallback callback, IntPtr parameter);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, StringBuilder text, int count);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr parameter, string text,
        uint flags, uint timeout, out UIntPtr result);
}
