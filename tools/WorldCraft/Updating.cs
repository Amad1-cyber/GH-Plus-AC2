using System.Net.Http;
using System.Windows;
using MODAC2.Updates;

namespace MODAC2.WorldCraftApp;

/// <summary>
/// World Craft 1 keeps itself up to date from www.mod-ac2.net (0.5.4, your "add update app feature for the WorldCraft1"): a copy downloaded from
/// the site (its package names /world-craft-update.json in world-craft-package.json) checks at start and offers Update when a newer one is out.
/// The World Craft inside the MOD-AC2Server Tool updates with the tool, and the host install's with its build.
/// </summary>
internal static class Updating
{
    public static readonly AppUpdater Updater = new(AppContext.BaseDirectory, "world-craft-package.json", "MOD-AC2-World-Craft");

    /// <summary>The newer World Craft the site publishes, or null (also when the site cannot be reached; never throws).</summary>
    public static async Task<AppUpdater.Manifest?> NewerAsync()
    {
        if (!Updater.Enabled) return null;
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var published = await Updater.FetchAsync(limit.Token);
            return published is not null && AppUpdater.IsNewer(published, Updater.Current) ? published : null;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or InvalidDataException) { return null; }
    }

    /// <summary>Downloads, checks and puts in the newer World Craft, then starts it and closes this one. Returns why not, or null.</summary>
    public static async Task<string?> UpdateAsync(AppUpdater.Manifest published, Action<string> say)
    {
        try
        {
            say($"Downloading World Craft {published.Text}…");
            var staged = await Updater.DownloadAsync(published, new Progress<double>(f => say($"Downloading World Craft {published.Text}: {f:P0}")), CancellationToken.None);
            var files = Updater.Apply(staged);
            say($"World Craft {published.Text} is in ({files} files). Starting it…");
            Updater.Restart(Environment.GetCommandLineArgs().Skip(1).ToArray());
            Application.Current.Shutdown();
            return null;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or InvalidDataException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return $"The update was not put in: {e.Message}. This copy is as it was.";
        }
    }
}
