using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using MODAC2.Player;

namespace MODAC2.WorldCraftApp;

/// <summary>
/// A link in World Craft 1 to Kingsland, the live world at www.mod-ac2.net (live player count from /status, browser link to
/// https://www.mod-ac2.net/, and a read-only local land preview from an installed game or Remastery folder on this PC).
/// </summary>
internal static class KingslandLink
{
    public const string WorldName = "Kingsland";
    public const string Host = "www.mod-ac2.net";
    public const string SiteUrl = "https://www.mod-ac2.net/";

    public static void OpenSite()
    {
        try { Process.Start(new ProcessStartInfo(SiteUrl) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException) { }
    }

    public static async Task<string> FetchStatusTextAsync(CancellationToken cancel)
    {
        var status = await OnlineStatus.FetchAsync(Host, cancel);
        return OnlineStatus.Describe(status);
    }

    public static CraftWorld? CreatePreviewWorld(Window? owner)
    {
        if (AppInfo.ModAc2 && CraftWorld.Discover().FirstOrDefault(w => w.IsKingsland) is { } hostKingsland)
            return hostKingsland;
        var game = CraftWorld.GameSources().LastOrDefault()?.Folder;
        if (string.IsNullOrEmpty(game))
        {
            var pick = new Microsoft.Win32.OpenFolderDialog { Title = "Choose Asheron's Call 2 or Remastery folder to preview Kingsland land" };
            if (pick.ShowDialog(owner) != true) return null;
            if (!CraftWorld.IsGameFolder(pick.FolderName))
                throw new IOException("Choose a game folder containing portal.dat and cell_1.dat.");
            game = pick.FolderName;
        }
        var folder = Path.Combine(CraftWorld.OwnWorldsRoot, "Kingsland-Preview");
        Directory.CreateDirectory(folder);
        return new CraftWorld($"{WorldName} ({Host})", CraftWorld.GameData, Path.Combine(folder, "world-craft.json"),
            Path.Combine(folder, "editor-runtime"), Path.GetFullPath(game));
    }

    public static Button ToolbarButton() =>
        Theme.Button($"{WorldName} ↗", (_, _) => OpenSite(),
            $"Open {WorldName}, the live world at {Host} ({SiteUrl})");

    public static Border BuildCard(Window? owner, Action<CraftWorld>? openPreview, out Action refreshStatus)
    {
        var statusText = new TextBlock { Text = $"Checking {Host}…", Foreground = Theme.Gold, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap };
        var hyperlink = new Hyperlink(new Run(Host)) { NavigateUri = new Uri(SiteUrl), Foreground = Theme.Gold };
        hyperlink.RequestNavigate += (_, e) => { OpenSite(); e.Handled = true; };
        var hostLine = new TextBlock { Foreground = Theme.Dim, Margin = new Thickness(0, 1, 0, 0) };
        hostLine.Inlines.Add(new Run("Live world · "));
        hostLine.Inlines.Add(hyperlink);

        var left = new StackPanel();
        left.Children.Add(new TextBlock { Text = WorldName, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Theme.Silver });
        left.Children.Add(hostLine);
        left.Children.Add(statusText);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = openPreview is null ? new Thickness(0, 6, 0, 0) : new Thickness(8, 0, 0, 0)
        };
        var open = new Button { Content = $"Visit {Host} ↗", Background = Theme.Royal, MinWidth = 112 };
        open.Click += (_, _) => OpenSite();
        actions.Children.Add(open);

        if (openPreview is not null)
        {
            var preview = Theme.Button("Preview land", (_, _) =>
            {
                try
                {
                    if (CreatePreviewWorld(owner) is { } previewWorld) openPreview(previewWorld);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    MessageBox.Show(owner, ex.Message, "World Craft");
                }
            }, $"Open a read-only preview of {WorldName}'s landscape from the AC2 game folder on this PC");
            actions.Children.Add(preview);
        }

        UIElement body;
        if (openPreview is null)
        {
            var stacked = new StackPanel();
            stacked.Children.Add(left);
            stacked.Children.Add(actions);
            body = stacked;
        }
        else
        {
            var dock = new DockPanel();
            DockPanel.SetDock(actions, Dock.Right);
            dock.Children.Add(actions);
            dock.Children.Add(left);
            body = dock;
        }

        refreshStatus = async () =>
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                var text = await FetchStatusTextAsync(timeout.Token);
                statusText.Text = text;
            }
            catch (OperationCanceledException) { statusText.Text = "Status unavailable"; }
        };

        return new Border
        {
            Child = body, Background = Theme.Panel, BorderBrush = Theme.Line, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 8, 0, 4)
        };
    }
}
