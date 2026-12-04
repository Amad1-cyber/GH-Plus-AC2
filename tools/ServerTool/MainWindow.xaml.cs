using System.Collections.Concurrent;
using System.ComponentModel;
using System.Net;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Navigation;
using System.Windows.Threading;
using Microsoft.Win32;
using MODAC2.Player;

namespace MODAC2.ServerTool;

public partial class MainWindow : Window
{
    private enum Step { Lan, Wan, Title, Game, Port, Review }

    private sealed class KnownWorld(string title, string detail, string source, string initialPresence) : INotifyPropertyChanged
    {
        private string _presence = initialPresence;
        public string Title { get; } = title;
        public string Detail { get; } = detail;
        public string Source { get; } = source;
        public string DetailsLabel => $"Details for {Title}";
        public event PropertyChangedEventHandler? PropertyChanged;
        public string Presence
        {
            get => _presence;
            set
            {
                if (_presence == value) return;
                _presence = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Presence)));
            }
        }
    }

    private readonly KnownWorld[] _knownWorlds =
    [
        new("Kingsland", "www.mod-ac2.net", "https://www.mod-ac2.net/", "Checking…"),
        new("Icefire", "icefire.portalspace.net:8610", "https://www.thwargle.com/ac2-unreal/", "Count unavailable"),
        new("Dawnsong", "Retired Turbine world", "https://asheron.info/wiki/index.php/News_Archive_-_2012", "0 online")
    ];

    private readonly WorldStore _store = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MOD-AC2Server Tool", "Worlds"));
    private readonly List<WorldProfile> _profiles = [];
    private readonly ConcurrentQueue<string> _pendingLog = new();
    private readonly Queue<string> _recentLog = new();
    private readonly DispatcherTimer _logTimer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly DispatcherTimer _playersTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _directoryTimer = new() { Interval = TimeSpan.FromMinutes(1) };
    private readonly CancellationTokenSource _windowLifetime = new();
    private Guid _worldId;
    private Step _step;
    private WorldProcess? _session;
    private DateTime _startedUtc;
    private bool _checkingHostname;
    private bool _busyStopping;
    private bool _closeAfterStop;
    private bool _loadingProfile;

    public MainWindow()
    {
        InitializeComponent();
        DirectoryList.ItemsSource = _knownWorlds;
        try { LanAddress.ItemsSource = WorldProfile.LocalAddresses(); }
        catch (NetworkInformationException ex) { Log(ex.Message); }
        try { _profiles.AddRange(_store.Load(Log)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log(ex.Message); }

        BindProfiles();
        if (SavedWorlds.Items.Count > 0) SavedWorlds.SelectedIndex = 0;
        else LoadProfile(null);

        _logTimer.Tick += (_, _) => RefreshLog();
        _playersTimer.Tick += (_, _) => RefreshLocalPlayers();
        _directoryTimer.Tick += async (_, _) => await RefreshDirectoryAsync();
        _logTimer.Start();
        _playersTimer.Start();
        _updater.CleanUp(); // what an earlier update set aside
        // A copy from the site puts its shortcut on the desktop at its first start (and again if its folder moves).
        if (_updater.Enabled) MODAC2.Updates.DesktopShortcut.Ensure("MOD-AC2S-Server-Tool", "MOD-AC2Server Tool",
            "Create and host your own Asheron's Call 2: Fallen Kings world");
        UpdateNote.Text = $"Version {ToolVersion}";
        Loaded += async (_, _) =>
        {
            _directoryTimer.Start();
            await Task.WhenAll(RefreshDirectoryAsync(), CheckUpdatesAsync());
        };
        Closed += (_, _) =>
        {
            _logTimer.Stop();
            _playersTimer.Stop();
            _directoryTimer.Stop();
            _windowLifetime.Cancel();
            _windowLifetime.Dispose();
        };
        Closing += WindowClosing;
    }

    // ---- updates (0.5.4, your "add update app feature for the WorldCraft1, and ServerTool") ----------------------------------------------------
    // A copy downloaded from www.mod-ac2.net (its package names /server-tool-update.json in server-tool-package.json) checks the site when it
    // opens and offers Update when a newer tool is published; the package is checked as the Player checks its own (size, SHA-256, paths,
    // version) and put in with every file set aside first, all put back if a step fails. The World Craft inside comes with it.
    private readonly MODAC2.Updates.AppUpdater _updater = new(AppContext.BaseDirectory, "server-tool-package.json", "MOD-AC2S-Server-Tool");
    private MODAC2.Updates.AppUpdater.Manifest? _newer;

    private static string ToolVersion =>
        (typeof(MainWindow).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? "").Replace("+build.", " build ");

    private async Task CheckUpdatesAsync()
    {
        if (!_updater.Enabled) { UpdateNote.Text = $"Version {ToolVersion} · updates come with the install it belongs to"; return; }
        UpdateButton.Visibility = Visibility.Visible;
        UpdateButton.Content = "Check for updates";
        UpdateNote.Text = $"Version {ToolVersion} · checking www.mod-ac2.net…";
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(_windowLifetime.Token);
            limit.CancelAfter(TimeSpan.FromSeconds(20));
            var published = await _updater.FetchAsync(limit.Token);
            if (published is null || !MODAC2.Updates.AppUpdater.IsNewer(published, _updater.Current))
            { UpdateNote.Text = $"Version {ToolVersion} · the newest the site publishes"; UpdateButton.Content = "Check for updates"; return; }
            _newer = published;
            UpdateNote.Text = $"Version {ToolVersion} · {published.Text} is available";
            UpdateButton.Content = $"Update to {published.Text}";
            UpdateButton.Visibility = Visibility.Visible;
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or IOException or InvalidDataException)
        { UpdateNote.Text = $"Version {ToolVersion} · the site could not be reached ({ex.Message}); Check for updates tries again"; }
    }

    private async void UpdateClicked(object sender, RoutedEventArgs e)
    {
        if (_newer is not { } published)
        {
            UpdateButton.IsEnabled = false;
            try { await CheckUpdatesAsync(); } finally { UpdateButton.IsEnabled = true; }
            return;
        }
        if (_session is not null) { UpdateNote.Text = "Stop the server first: the update replaces its engine too."; return; }
        UpdateButton.IsEnabled = false;
        try
        {
            var staged = await _updater.DownloadAsync(published, new Progress<double>(f => UpdateNote.Text = $"Downloading {published.Text}: {f:P0}"), _windowLifetime.Token);
            var files = _updater.Apply(staged);
            Log($"MOD-AC2Server Tool {published.Text} is in ({files} files); starting it.");
            _updater.Restart(Environment.GetCommandLineArgs().Skip(1).ToArray());
            Application.Current.Shutdown();
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception)
        {
            UpdateNote.Text = $"The update was not put in: {ex.Message}. This copy is as it was.";
            UpdateButton.IsEnabled = true;
        }
    }

    private async Task RefreshDirectoryAsync()
    {
        var token = _windowLifetime.Token;
        var kingsland = _knownWorlds[0];
        var host = new Uri(kingsland.Source).Host;
        var status = await OnlineStatus.FetchAsync(host, token);
        if (!token.IsCancellationRequested) kingsland.Presence = FormatPresence(status);
    }

    private static string FormatPresence(OnlineStatus.Status? status) => status switch
    {
        null => "Status unavailable",
        { Online: false } => "Offline",
        { Players: int count } => $"{count} online",
        _ => "Count unavailable"
    };

    private void RefreshLocalPlayers()
    {
        if (_session?.Listening.IsCompletedSuccessfully != true) return;
        var count = WorldDataFiles.CountInWorld(DataFolder, _startedUtc);
        LocalPlayers.Text = count is int n ? $"Players online · {n}" : "Players online · checking…";
    }

    private void BindProfiles()
    {
        _loadingProfile = true;
        SavedWorlds.ItemsSource = _profiles.OrderBy(profile => profile.Title, StringComparer.CurrentCultureIgnoreCase).ToArray();
        SavedWorlds.SelectedItem = _profiles.Find(profile => profile.Id == _worldId);
        _loadingProfile = false;
        SavedWorlds.IsEnabled = _profiles.Count > 0 && _session is null;
        UpdateProfileHint();
    }

    private void LoadProfile(WorldProfile? profile)
    {
        _worldId = profile?.Id ?? Guid.NewGuid();
        LanAddress.Text = profile?.LanIp ?? "127.0.0.1";
        WanAddress.Text = profile?.WanIp ?? "";
        ApprovedHostname.Text = profile?.Hostname ?? "";
        if (WanAddress.Text.Length > 0) SetUpWanNow.IsChecked = true;
        else SetUpWanLater.IsChecked = true;
        WorldTitle.Text = profile?.Title ?? "";
        BasePort.Text = (profile?.Port ?? 9000).ToString(CultureInfo.InvariantCulture);
        var defaultFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            "Microsoft Games", "Asheron's Call 2");
        GameFolder.Text = profile?.GameFolder ?? (Directory.Exists(defaultFolder) ? defaultFolder : "");
        SetStatus("Stopped", profile is null ? "Choose an address and your game folder to start." : $"Ready to start {profile.Title}.", "#677D9F");
        _step = Step.Lan;
        ShowCreationStep();
        RefreshLog();
    }

    private void WorldSelected(object sender, SelectionChangedEventArgs e)
    {
        UpdateProfileHint();
        if (!_loadingProfile && SavedWorlds.SelectedItem is WorldProfile profile) LoadProfile(profile);
    }

    private void UpdateProfileHint()
    {
        if (SavedWorldsHint is not null)
            SavedWorldsHint.Visibility = SavedWorlds.SelectedIndex < 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void NewWorldClicked(object sender, RoutedEventArgs e)
    {
        SavedWorlds.SelectedIndex = -1;
        LoadProfile(null);
        LanAddress.Focus();
    }

    private void ModeChanged(object sender, RoutedEventArgs e)
    {
        if (SettingsPanel is null) return;
        _step = Step.Lan;
        if (TypicalMode.IsChecked == true && !string.IsNullOrWhiteSpace(WanAddress.Text)) SetUpWanNow.IsChecked = true;
        ShowCreationStep();
    }

    private void WanChoiceChanged(object sender, RoutedEventArgs e)
    {
        if (QuestionError is not null) ShowCreationStep();
    }

    private bool ConfigureWan => TypicalMode.IsChecked != true || SetUpWanNow.IsChecked == true;

    private void ShowCreationStep()
    {
        static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

        var guided = TypicalMode.IsChecked == true;
        ProgressPanel.Visibility = Show(guided);
        StepNumber.Text = $"Step {(int)_step + 1} of 6";
        StepProgress.Value = (int)_step + 1;
        LanField.Visibility = Show(!guided || _step == Step.Lan);
        var wanStep = guided && _step == Step.Wan;
        var showWanFields = !guided || wanStep && ConfigureWan;
        WanChoices.Visibility = Show(wanStep);
        WanField.Visibility = HostnameField.Visibility = Show(showWanFields);
        NetworkRow.Visibility = Show(showWanFields || _step == Step.Lan);
        NetworkRow.Margin = new Thickness(0, wanStep ? 12 : 0, 0, 0);
        TitleField.Visibility = Show(!guided || _step == Step.Title);
        PortField.Visibility = Show(!guided || _step == Step.Port);
        TitleRow.Visibility = Show(!guided || _step is Step.Title or Step.Port);
        GameField.Visibility = Show(!guided || _step == Step.Game);
        ReviewPanel.Visibility = Show(guided && _step == Step.Review);
        NetworkHelp.Visibility = Show(!guided || _step == Step.Review && ConfigureWan);
        QuestionError.Visibility = Visibility.Collapsed;

        Grid.SetColumn(WanField, guided ? 0 : 2);
        Grid.SetColumn(PortField, guided ? 0 : 2);
        foreach (var field in new[] { LanField, WanField, TitleField, PortField }) Grid.SetColumnSpan(field, guided ? 3 : 1);
        TitleRow.Margin = GameField.Margin = new Thickness(0, guided ? 0 : 12, 0, 0);
        LanQuestion.Content = guided ? "Where will the server listen on your _local network?" : "_LAN IPv4";
        WanQuestion.Content = guided ? "Public _WAN IPv4 address" : "_WAN IPv4 (optional)";
        TitleQuestion.Content = guided ? "What is the server _title?" : "Server _title";
        GameQuestion.Content = guided ? "Where is your Fallen Kings _game installed?" : "Fallen Kings _game folder";
        PortQuestion.Content = guided ? "Which UDP _port should players use?" : "UDP _base port";
        QuestionHelp.Text = !guided ? "The server uses the base port and the next port." : _step switch
        {
            Step.Lan => "Choose 127.0.0.1 to play on this PC. To invite others, choose the IPv4 address of this PC’s Wi-Fi or Ethernet adapter.",
            Step.Wan when ConfigureWan => "Use the public IPv4 address from your router or internet provider. You can add a game hostname if you have one.",
            Step.Wan => "You can enable internet access later by reopening this world under Saved worlds.",
            Step.Title => "Pick a name that players will recognize. The game shows this title when players connect. You can use up to 32 characters.",
            Step.Game => "Select Browse and choose your original 2002 Fallen Kings folder. Look for portal.dat, cell_1.dat, and local_English.dat inside it.",
            Step.Port => "Keep 9000 unless another world uses it. Players enter the base port. Allow that port and the next one through your firewall for trusted players.",
            _ => "After launch, copy the appropriate address for your players. They enter the IP and base port in the Fallen Kings client."
        };
        UpdateControls();
    }

    private void BackClicked(object sender, RoutedEventArgs e)
    {
        _step--;
        ShowCreationStep();
        FocusQuestion();
    }

    private void NextClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            switch (_step)
            {
                case Step.Lan:
                    // A public address typed here belongs under WAN: it is moved there (and the internet step chosen) before checking.
                    if (WorldProfile.PublicAddress(LanAddress.Text) is not null) FixAddressMixups();
                    WorldProfile.ValidateLan(LanAddress.Text);
                    break;
                case Step.Wan when ConfigureWan:
                    if (FixAddressMixups() is { } fixedNote && string.IsNullOrWhiteSpace(WanAddress.Text))
                        throw new ArgumentException(fixedNote + " Enter your public internet address here (your router's status page or a \"what is my IP\" " +
                                                    "website shows it), or choose Set up later.");
                    if (string.IsNullOrWhiteSpace(WanAddress.Text))
                        throw new ArgumentException("Enter your public WAN IPv4 address or choose Set up later.");
                    var wanIp = WorldProfile.ValidateWan(WanAddress.Text, WorldProfile.ValidateLan(LanAddress.Text));
                    WorldProfile.ValidateHostname(ApprovedHostname.Text, wanIp);
                    break;
                case Step.Wan:
                    WanAddress.Clear();
                    ApprovedHostname.Clear();
                    break;
                case Step.Title: WorldProfile.ValidateTitle(WorldTitle.Text); break;
                case Step.Game: WorldProfile.ValidateGameFolder(GameFolder.Text); break;
                case Step.Port:
                    WorldProfile.ValidatePort(BasePort.Text);
                    var profile = ReadSettings();
                    var wan = profile.PublicHost.Length > 0 ? profile.PublicEndpoint : "Local play";
                    ReviewText.Text = $"{profile.Title}\nLAN  {profile.LanEndpoint}     WAN  {wan}\n{profile.Ports}\n{profile.GameFolder}";
                    break;
                case Step.Review: return;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException or NetworkInformationException)
        {
            ShowQuestionError(ex.Message);
            return;
        }

        _step++;
        ShowCreationStep();
        FocusQuestion();
    }

    private void FocusQuestion()
    {
        Control target = _step switch
        {
            Step.Lan => LanAddress,
            Step.Wan => ConfigureWan ? WanAddress : SetUpWanLater,
            Step.Title => WorldTitle,
            Step.Game => GameFolder,
            Step.Port => BasePort,
            _ => StartServer
        };
        target.Focus();
    }

    private void ShowQuestionError(string message)
    {
        QuestionError.Text = message;
        QuestionError.Visibility = Visibility.Visible;
        FocusQuestion();
    }

    /// <summary>
    /// Puts typed addresses where they belong (3 December 2026, a host's log of refusals): this PC's own address typed as WAN goes to LAN
    /// IPv4; a public address typed as LAN goes to WAN; with a WAN address, 127.0.0.1 under LAN becomes this PC's network address (wired
    /// before Wi-Fi). Each change is written in the activity log; returns what changed, or null.
    /// </summary>
    private string? FixAddressMixups()
    {
        var notes = new List<string>();
        var wan = WanAddress.Text.Trim(); var lan = LanAddress.Text.Trim();
        if (WorldProfile.IsThisPcLan(wan))
        {
            LanAddress.Text = lan = wan; WanAddress.Clear(); wan = "";
            notes.Add($"Moved {lan} to LAN IPv4: it is this PC's address on your home network, not its internet (WAN) address.");
        }
        if (WorldProfile.PublicAddress(lan) is { } typedPublic)
        {
            if (wan.Length == 0)
            {
                WanAddress.Text = wan = typedPublic; SetUpWanNow.IsChecked = true;
                notes.Add($"Moved {typedPublic} to WAN: it is a public internet address.");
            }
            if (WorldProfile.PreferredLan() is { } preferred) { LanAddress.Text = lan = preferred; notes.Add($"LAN IPv4 is now {preferred}, this PC's network address."); }
        }
        if (wan.Length > 0 && IPAddress.TryParse(lan, out var current) && IPAddress.IsLoopback(current) && WorldProfile.PreferredLan() is { } best)
        {
            LanAddress.Text = best;
            notes.Add($"LAN IPv4 is now {best}, this PC's network address: 127.0.0.1 is only for this PC, and internet players reach the world through your network.");
        }
        if (notes.Count == 0) return null;
        var text = string.Join(" ", notes);
        Log(text);
        return text;
    }

    private WorldProfile ReadSettings() => WorldProfile.Validate(_worldId, WorldTitle.Text, LanAddress.Text,
        ConfigureWan ? WanAddress.Text : "", BasePort.Text, GameFolder.Text, ConfigureWan ? ApprovedHostname.Text : "");

    private void BrowseClicked(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = "Select your Fallen Kings game folder" };
        if (Directory.Exists(GameFolder.Text)) picker.InitialDirectory = GameFolder.Text;
        if (picker.ShowDialog(this) == true) GameFolder.Text = picker.FolderName;
    }

    private async void StartClicked(object sender, RoutedEventArgs e)
    {
        if (_session is not null || _checkingHostname) return;
        WorldProfile profile;
        WorldProcess session;
        try
        {
            if (ConfigureWan && FixAddressMixups() is { } fixedNote && string.IsNullOrWhiteSpace(WanAddress.Text))
                throw new ArgumentException(fixedNote + " Leave WAN empty to play on your network, or enter the public address your router or a " +
                                            "\"what is my IP\" website shows; then Save & start.");
            profile = ReadSettings();
            if (profile.Hostname.Length > 0 && !await CheckHostnameAsync(profile)) return;
            QuestionError.Visibility = Visibility.Collapsed; // an earlier attempt's error is not this start's (0.5.6)
            _store.Save(profile);
            _profiles.RemoveAll(saved => saved.Id == profile.Id);
            _profiles.Add(profile);
            BindProfiles();
            _pendingLog.Clear();
            _recentLog.Clear();
            Activity.Clear();
            SetStatus("Starting", $"Loading world data for {profile.Title}…", "#4169DB");
            _startedUtc = DateTime.UtcNow;
            session = new WorldProcess(profile, DataFolder, Log);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException or Win32Exception or NetworkInformationException or InvalidOperationException)
        {
            UpdateControls();
            ShowQuestionError(ex.Message);
            SetStatus("Check setup", ex.Message, "#A53C31");
            Log(ex.Message);
            return;
        }

        _session = session;
        UpdateControls();
        _ = ObserveExitAsync(session);
        if (await Task.WhenAny(session.Listening, session.Exited) != session.Listening || _session != session || _busyStopping) return;

        LanEndpoint.Text = profile.LanEndpoint;
        WanEndpoint.Text = profile.PublicHost.Length > 0 ? profile.PublicEndpoint : "WAN unconfigured";
        WanEndpoint.ToolTip = profile.Hostname.Length > 0 ? $"WAN IPv4 endpoint: {profile.WanEndpoint}" : null;
        CopyLan.IsEnabled = true;
        CopyWan.IsEnabled = CheckWan.IsEnabled = profile.WanIp.Length > 0;
        JoinHelp.Visibility = Visibility.Visible;
        _running = profile;
        SetStatus("Running", $"{profile.Title} is listening on {profile.Ports}.", "#19845C");
        RefreshLocalPlayers();
        if (profile.WanIp.Length > 0)
        {
            NetworkHelpText.Text = WanCheck.Rule(profile) + " Restrict direct UDP access to trusted players.";
            _ = RunWanCheckAsync(profile, session);
        }
    }

    private WorldProfile? _running;
    private bool _checkingWan;

    private void CheckWanClicked(object sender, RoutedEventArgs e)
    {
        if (_running is { } profile && _session is { } session) _ = RunWanCheckAsync(profile, session);
    }

    /// <summary>
    /// The WAN check (0.5.6, your "the LAN works but the WAN doesnt, solve it"): the game's login sent to the WAN address from this PC, the router's
    /// automatic port forwarding looked for, and what that means, in the activity log and under the WAN address (WanCheck.cs).
    /// </summary>
    private async Task RunWanCheckAsync(WorldProfile profile, WorldProcess session)
    {
        if (_checkingWan || !IPAddress.TryParse(profile.WanIp, out var wan)) return;
        _checkingWan = true;
        CheckWan.IsEnabled = false;
        WanCheckNote.Visibility = Visibility.Visible;
        WanCheckNote.Foreground = (Brush)FindResource("Royal");
        WanCheckNote.Text = "Checking the WAN address…";
        try
        {
            Log($"WAN check: sending the game's login (account '{WanCheck.Account}') to {profile.WanEndpoint}, as a player on the internet would…");
            var answered = await WanCheck.AnswersAsync(wan, profile.Port, TimeSpan.FromSeconds(5), _windowLifetime.Token);
            var upnp = !answered && await WanCheck.RouterOffersUpnpAsync(profile.LanIp, _windowLifetime.Token);
            if (_session != session) return;
            Log(WanCheck.Explain(profile, answered, upnp, answered ? [] : WorldProfile.OtherNetworkAddresses(profile.LanIp)));
            WanCheckNote.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(answered ? "#19845C" : "#A53C31"));
            WanCheckNote.Text = answered
                ? "WAN answered: your router forwards the world's ports."
                : $"WAN did not answer from this PC: forward {profile.Ports} to {profile.LanIp} on your router, then test from outside your home. Details in Server activity.";
        }
        catch (OperationCanceledException) { }
        finally
        {
            _checkingWan = false;
            if (_session == session) CheckWan.IsEnabled = true;
        }
    }

    private async Task<bool> CheckHostnameAsync(WorldProfile profile)
    {
        _checkingHostname = true;
        UpdateControls();
        SetStatus("Checking DNS", $"Checking that {profile.Hostname} points to {profile.WanIp}…", "#4169DB");
        try
        {
            await profile.VerifyHostnameAsync(_windowLifetime.Token);
            return true;
        }
        catch (OperationCanceledException) { return false; }
        catch (ArgumentException ex)
        {
            _step = Step.Wan;
            ShowCreationStep();
            SetStatus("Check DNS", ex.Message, "#A53C31");
            ShowQuestionError(ex.Message);
            Log(ex.Message);
            return false;
        }
        finally
        {
            _checkingHostname = false;
            UpdateControls();
            if (StatusLabel.Text == "Check DNS") ApprovedHostname.Focus();
        }
    }

    private async Task ObserveExitAsync(WorldProcess session)
    {
        try
        {
            var code = await session.Exited;
            if (code == 0) SetStatus("Stopped", "The server has stopped. Your world is saved.", "#677D9F");
            else SetStatus("Start or runtime error", $"The server exited with code {code}. See Server activity or open the log.", "#A53C31");
        }
        catch (IOException ex)
        {
            SetStatus("Server error", ex.Message, "#A53C31");
            Log(ex.Message);
        }
        finally
        {
            session.Dispose();
            _session = null;
            _busyStopping = false;
            CopyLan.IsEnabled = CopyWan.IsEnabled = CheckWan.IsEnabled = false;
            _running = null;
            WanCheckNote.Visibility = Visibility.Collapsed;
            LanEndpoint.Text = "LAN unavailable";
            WanEndpoint.Text = "WAN unavailable";
            WanEndpoint.ToolTip = null;
            LocalPlayers.Text = "Players online · —";
            JoinHelp.Visibility = Visibility.Collapsed;
            RefreshLog();
            UpdateControls();
            if (_closeAfterStop) Close();
        }
    }

    private async void StopClicked(object sender, RoutedEventArgs e) => await StopWorldAsync();

    private async Task StopWorldAsync()
    {
        if (_session is not { } session || _busyStopping) return;
        _busyStopping = true;
        UpdateControls();
        SetStatus("Stopping", "Waiting for the server to save and exit…", "#4169DB");
        try { await session.StopAsync(); }
        catch (Exception ex) when (ex is IOException or TimeoutException)
        {
            if (_session != session) return;
            _busyStopping = false;
            _closeAfterStop = false;
            SetStatus("Stop pending", "The server is still open. Check its activity or try Stop server again.", "#A53C31");
            Log(ex.Message);
            UpdateControls();
        }
    }

    private void UpdateControls()
    {
        static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
        var idle = _session is null && !_checkingHostname;
        var guided = TypicalMode.IsChecked == true;
        ModePicker.IsEnabled = SettingsPanel.IsEnabled = NewWorld.IsEnabled = idle;
        SavedWorlds.IsEnabled = _profiles.Count > 0 && idle;
        BackStep.Visibility = Show(idle && guided && _step > Step.Lan);
        NextStep.Visibility = Show(idle && guided && _step < Step.Review);
        StartServer.Visibility = Show(idle && (!guided || _step == Step.Review));
        NextStep.IsDefault = NextStep.Visibility == Visibility.Visible;
        StartServer.IsDefault = StartServer.Visibility == Visibility.Visible;
        StopServer.Visibility = Show(_session is not null);
        StopServer.IsEnabled = _session is not null && !_busyStopping;
        if (_busyStopping) CopyLan.IsEnabled = CopyWan.IsEnabled = false;
        OpenLog.IsEnabled = File.Exists(LogPath);
        OpenDataFolder.IsEnabled = _profiles.Any(profile => profile.Id == _worldId);
        BackUpSave.IsEnabled = idle && OpenDataFolder.IsEnabled && File.Exists(WorldDataFiles.CharacterPath(DataFolder));
        RestoreSave.IsEnabled = idle && OpenDataFolder.IsEnabled;
        OpenWorldCraft.IsEnabled = OpenDataFolder.IsEnabled;
        SavedDataHint.Text = !OpenDataFolder.IsEnabled ? "Select a saved world to manage its character files." : idle
            ? "Back up or restore the selected world’s characters."
            : "Character progress saves automatically. Stop the server to use backups.";
    }

    private async void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (_session is null) return;
        e.Cancel = true;
        if (_closeAfterStop) return;
        if (MessageBox.Show(this, "Closing this window stops the world started here. Stop and close?", Title,
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        _closeAfterStop = true;
        await StopWorldAsync();
    }

    private void SetStatus(string state, string detail, string color)
    {
        StatusLabel.Text = state;
        StatusDetail.Text = detail;
        StatusLight.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
    }

    private string DataFolder => _store.Folder(_worldId);
    private string LogPath => Path.Combine(DataFolder, "server.log");

    private void Log(string line) => _pendingLog.Enqueue(line);

    private void RefreshLog()
    {
        OpenLog.IsEnabled = File.Exists(LogPath);
        if (_pendingLog.IsEmpty) return;
        while (_pendingLog.TryDequeue(out var line))
        {
            _recentLog.Enqueue(line);
            if (_recentLog.Count > 150) _recentLog.Dequeue();
        }
        Activity.Text = string.Join(Environment.NewLine, _recentLog);
        Activity.ScrollToEnd();
    }

    private void CopyLanClicked(object sender, RoutedEventArgs e) => Copy(LanEndpoint.Text);
    private void CopyWanClicked(object sender, RoutedEventArgs e) => Copy(WanEndpoint.Text);

    private void Copy(string endpoint)
    {
        try { Clipboard.SetText(endpoint); Log($"Copied {endpoint}."); }
        catch (ExternalException ex) { Log($"Could not copy the address: {ex.Message}"); }
    }

    private void OpenLogClicked(object sender, RoutedEventArgs e) => Open(LogPath);

    private void OpenDataClicked(object sender, RoutedEventArgs e) => Open(DataFolder);

    /// <summary>
    /// MOD-AC2 World Craft on this world (0.5.4): the 3D editor beside this app (worldcraft\), given the world's folder. Its edits go to
    /// the world's own world-craft.json, which the running server reloads within 2 seconds.
    /// </summary>
    private void WorldCraftClicked(object sender, RoutedEventArgs e)
    {
        var editor = Path.Combine(AppContext.BaseDirectory, "worldcraft", "MOD-AC2 World Craft.exe");
        if (!File.Exists(editor)) { Log("World Craft is missing: keep the worldcraft folder beside MOD-AC2Server Tool.exe."); return; }
        if (!File.Exists(Path.Combine(DataFolder, "editor-runtime", "catalog.json")))
            Log("Start this world once first: its server writes the land and placements World Craft shows.");
        try
        {
            var info = new System.Diagnostics.ProcessStartInfo(editor) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(editor)! };
            info.ArgumentList.Add("--world"); info.ArgumentList.Add(DataFolder);
            System.Diagnostics.Process.Start(info)?.Dispose();
        }
        catch (Exception ex) when (ex is Win32Exception or IOException) { Log($"World Craft could not start: {ex.Message}"); }
    }

    private void BackupClicked(object sender, RoutedEventArgs e)
    {
        if (_session is not null) return;
        RunSaveAction(() => WorldDataFiles.BackupCharacters(DataFolder));
    }

    private void RestoreClicked(object sender, RoutedEventArgs e)
    {
        if (_session is not null) return;
        var folder = WorldDataFiles.BackupFolder(DataFolder);
        var pick = new OpenFileDialog
        {
            Title = "Choose a character backup",
            Filter = "Character saves (*.json)|*.json",
            InitialDirectory = Directory.Exists(folder) ? folder : DataFolder
        };
        if (pick.ShowDialog(this) != true) return;
        var title = _profiles.Find(profile => profile.Id == _worldId)?.Title;
        var answer = MessageBox.Show(this, $"Restore characters for {title} from {Path.GetFileName(pick.FileName)}? The current save will be backed up first.",
            Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (answer == MessageBoxResult.Yes) RunSaveAction(() => WorldDataFiles.RestoreCharacters(DataFolder, pick.FileName));
    }

    private void RunSaveAction(Func<string> action)
    {
        try
        {
            var message = action();
            UpdateControls();
            SavedDataHint.Text = message;
            Log(message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            SavedDataHint.Text = ex.Message;
            Log(ex.Message);
        }
    }

    private void WorldDetailsClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string source }) Open(source);
    }

    private void VisitHelpLink(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        Open(e.Uri.AbsoluteUri);
    }

    private void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); }
        catch (Win32Exception ex) { Log($"Could not open {target}: {ex.Message}"); }
    }
}
