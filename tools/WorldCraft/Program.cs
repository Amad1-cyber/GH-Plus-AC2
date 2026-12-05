using System.Windows;

namespace MODAC2.WorldCraftApp;

/// <summary>
/// MOD-AC2 World Craft (0.5.4, your "World Craft is a 3D editor tool of landscape + objects/npcs/enemy ai's of whatever Fallen Kings
/// server", as its own C# program). Started on its own it lists the worlds on this PC; the launcher and the MOD-AC2Server Tool start
/// it on a world:
///   --server DIR   a server's folder (Kingsland's dist\server, or any host's)
///   --world DIR    a MOD-AC2Server Tool world's folder
///   --game DIR     the world's game folder, where the world does not name it
///   --snapshot PNG draw the editor into a picture and close (the tests; no PIN, nothing is written)
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Updating.Updater.CleanUp(); // what an earlier update set aside
        Theme.Apply(app);
        string? Arg(string name) { var i = Array.FindIndex(args, a => a.Equals(name, StringComparison.OrdinalIgnoreCase)); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        try
        {
            var game = Arg("--game");
            CraftWorld? world = Arg("--server") is { } server ? CraftWorld.FromServer(server, game)
                : Arg("--world") is { } folder ? CraftWorld.FromToolWorld(folder)
                : Arg("--project") is { } project ? CraftWorld.FromProject(project) : null;
            if (world is not null && game is not null) world = world with { GameFolder = game };
            if (Arg("--snapshot") is { } png)
            {
                if (world is null) { Console.Error.WriteLine("--snapshot needs --server or --world."); return 2; }
                new MainWindow(world, viewOnly: true).Snapshot(png, Arg("--tab"), args.Contains("--top", StringComparer.OrdinalIgnoreCase),
                    args.Contains("--layers", StringComparer.OrdinalIgnoreCase), Arg("--view"));
                return 0;
            }
            // A copy from the site puts its shortcut on the desktop at its first start (and again if its folder moves).
            if (Updating.Updater.Enabled)
                Updates.DesktopShortcut.Ensure("MOD-AC2-World-Craft", "MOD-AC2 World Craft 1", "The 3D world editor for Asheron's Call 2: Fallen Kings worlds");
            var viewOnly = false;
            if (world is null) world = WorldPicker.Choose(out viewOnly);
            if (world is null || (!viewOnly && !Access.Unlock(world, null))) return 0;
            // A world never started (or straight from a game folder) is read from its game data first; whatever cannot be read, the
            // editor still opens with what the world has.
            if (Prepare.Run(world, null) is { } problem)
                MessageBox.Show(problem + " World Craft opens with what this world has: its saved edits, climate and starts.", "World Craft",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            var main = new MainWindow(world, viewOnly: viewOnly);
            app.ShutdownMode = ShutdownMode.OnMainWindowClose; app.MainWindow = main;
            return app.Run(main);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException or ArgumentException)
        {
            MessageBox.Show(e.Message, "World Craft", MessageBoxButton.OK, MessageBoxImage.Warning);
            return 1;
        }
    }
}
