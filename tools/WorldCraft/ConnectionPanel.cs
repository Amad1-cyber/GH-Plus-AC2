using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MODAC2.Player;
using MODAC2.ServerTool;

namespace MODAC2.WorldCraftApp;

internal sealed partial class MainWindow
{
    private readonly TextBlock _viewportHud = new() { Foreground = Theme.Silver, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _networkState = new() { Foreground = Theme.Silver, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) };
    private string _worldState = "Editor project";

    private UIElement ViewportWithHud()
    {
        var grid = new Grid();
        grid.Children.Add(_scene);
        grid.Children.Add(new Border
        {
            Child = _viewportHud, Background = Theme.Navy, CornerRadius = new CornerRadius(4), Opacity = .94,
            Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(10), HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false
        });
        _scene.CameraChanged += RefreshViewportHud;
        return grid;
    }

    private void RefreshViewportHud()
    {
        var (cell, x, y) = SceneView.CellAt(_scene.FocusX, _scene.FocusY);
        var editing = _readOnly ? "Read only" : _dirty ? "Unsaved edits" : _scene.Tool.ToString();
        _viewportHud.Text = $"{(_scene.TopView ? "Top" : "Perspective")}  ·  {editing}\n" +
            $"{cell[..4]}  ·  E {x:0.0}  N {y:0.0}  Z {_scene.FocusZ:0.0} m\n{_worldState}";
    }

    private UIElement ConnectionPanel()
    {
        var panel = new StackPanel { Margin = new Thickness(8) };
        panel.Children.Add(_networkState);
        var routes = new List<Choice<(string Host, int Port)>>();
        if (ReadDirectProfile() is { } profile)
        {
            if (!string.IsNullOrWhiteSpace(profile.LanIp)) routes.Add(new("LAN from profile", (profile.LanIp, profile.Port)));
            var publicHost = string.IsNullOrWhiteSpace(profile.Hostname) ? profile.WanIp : profile.Hostname;
            if (!string.IsNullOrWhiteSpace(publicHost)) routes.Add(new("WAN from profile", (publicHost, profile.Port)));
        }
        routes.Add(new("Custom direct endpoint", ("127.0.0.1", 9000)));
        var route = new ComboBox { ItemsSource = routes };
        var host = AuthorField("", 253);
        var port = AuthorField("", 5);
        route.SelectionChanged += (_, _) =>
        {
            if (route.SelectedItem is not Choice<(string Host, int Port)> choice) return;
            host.Text = choice.Value.Host;
            port.Text = choice.Value.Port.ToString(CultureInfo.InvariantCulture);
        };
        route.SelectedIndex = 0;
        panel.Children.Add(Theme.Heading("Direct game connection"));
        panel.Children.Add(Row("Route", route));
        panel.Children.Add(Row("IPv4 or hostname", host));
        panel.Children.Add(Row("Game UDP port", port));
        var result = new TextBlock { Margin = new Thickness(4), TextWrapping = TextWrapping.Wrap, Foreground = Theme.Silver };
        var check = Theme.Button("Check connection", async (sender, _) =>
        {
            var button = (Button)sender;
            button.IsEnabled = false;
            result.Text = "Resolving and checking from this PC…";
            try { result.Text = await CheckDirect(host.Text.Trim(), port.Text.Trim()); }
            catch (Exception ex) when (ex is ArgumentException or SocketException or OperationCanceledException) { result.Text = ex.Message; }
            finally { button.IsEnabled = true; }
        });
        panel.Children.Add(check);
        panel.Children.Add(result);
        if (_world.IsKingsland)
        {
            var publicStatus = new TextBlock { Margin = new Thickness(4), TextWrapping = TextWrapping.Wrap, Foreground = Theme.Silver };
            panel.Children.Add(Theme.Button("Check Kingsland public status", async (sender, _) =>
            {
                var button = (Button)sender;
                button.IsEnabled = false;
                publicStatus.Text = "Checking www.mod-ac2.net…";
                try { publicStatus.Text = OnlineStatus.Describe(await OnlineStatus.FetchAsync("www.mod-ac2.net", CancellationToken.None)); }
                finally { button.IsEnabled = true; }
            }));
            panel.Children.Add(publicStatus);
        }
        var refresh = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        refresh.Tick += (_, _) => ReadRuntimeConnection();
        Loaded += (_, _) => { ReadRuntimeConnection(); if (!_snapshotting) refresh.Start(); };
        Closed += (_, _) => refresh.Stop();
        return new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private WorldProfile? ReadDirectProfile()
    {
        if (_world.Kind != CraftWorld.ToolWorld) return null;
        try { return JsonSerializer.Deserialize<WorldProfile>(File.ReadAllText(Path.Combine(Path.GetDirectoryName(_world.CraftFile)!, "profile.json"))); }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    private void ReadRuntimeConnection()
    {
        _worldState = _world.Kind == CraftWorld.GameData ? "Editor project" : "No recent server update";
        try
        {
            if (DateTime.UtcNow - File.GetLastWriteTimeUtc(_world.Players) < TimeSpan.FromSeconds(8))
            {
                using var players = JsonDocument.Parse(File.ReadAllText(_world.Players));
                if (players.RootElement.ValueKind == JsonValueKind.Array)
                {
                    var count = players.RootElement.GetArrayLength();
                    _worldState = $"Server active · {count} {(count == 1 ? "player" : "players")}";
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { _worldState = "Server status unavailable"; }
        _networkState.Text = _worldState;
        RefreshViewportHud();
    }

    private static async Task<string> CheckDirect(string host, string portText)
    {
        if (Uri.CheckHostName(host) is not (UriHostNameType.Dns or UriHostNameType.IPv4) ||
            !int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65534)
            return "Enter an IPv4 address or hostname and a UDP port from 1 to 65534.";
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        IPAddress[] addresses;
        try { addresses = await Dns.GetHostAddressesAsync(host, AddressFamily.InterNetwork, timeout.Token); }
        catch (SocketException) { return $"{host} did not resolve to an IPv4 address."; }
        catch (OperationCanceledException) { return $"DNS lookup for {host} timed out."; }
        if (addresses.Length == 0) return $"{host} did not resolve to an IPv4 address.";
        var endpoint = addresses[0];
        var watch = Stopwatch.StartNew();
        bool answered;
        try { answered = await WanCheck.AnswersAsync(endpoint, port, TimeSpan.FromSeconds(2), timeout.Token); }
        catch (OperationCanceledException) { answered = false; }
        return answered ? $"{endpoint}:{port} answered the game login probe in {watch.ElapsedMilliseconds:N0} ms from this PC." :
            $"{host} resolved to {endpoint}. The game did not answer UDP {port} from this PC.";
    }
}
