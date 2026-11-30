using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using MODAC2.Online;
using MODAC2.UI;
using MODAC2.WorldCraft;

namespace MODAC2;

internal enum LogKind { Info, Dim, Good, Bad }

internal sealed class MainForm : Form
{
    private const string FirewallRule = AppInfo.Name + " AC2 LAN";
    private const string LegacyFirewallRule = "MODAC2 AC2 LAN"; // named this in earlier builds

    /// <summary>Game server UDP ports listed in the game's Readme.rtf.</summary>
    private static readonly int[] GamePorts = [9000, 9001, 9004, 9005];

    private readonly Settings _settings = Settings.Load();
    private readonly bool _autoPlay;

    // Settings
    private readonly TextBox _gameDir = new();
    private readonly Label _gameStatus = new();
    private readonly Label _worldStatus = new();
    private bool _copyingWorld;
    private readonly DarkSelect _adapter = new();
    private readonly NumericUpDown _port = new() { Minimum = 1, Maximum = 65535 };
    private readonly TextBox _serverPath = new() { PlaceholderText = "Server .exe, .bat or .cmd" };
    private readonly TextBox _serverArgs = new() { PlaceholderText = "Optional. {ip}, {port}, {gamedir} are filled in; quote \"{gamedir}\"" };
    private readonly Label _serverStatus = new();
    private readonly TextBox _host = new();
    private readonly TextBox _account = new();
    private readonly TextBox _clientArgs = new();
    private readonly DarkSelect _hostAction = new();
    private readonly TextBox _hostArgument = new() { PlaceholderText = "Character name; a message; or NAME to PLACE for Teleport", MaxLength = 500 };
    private readonly GoldButton _sendHostCommand = new("Send");

    // Quick play
    private readonly HeaderBanner _banner = new() { VersionNumber = AppInfo.VersionNumber, BuildNumber = AppInfo.BuildNumber };
    private readonly GoldButton _play = new("Play", primary: true);
    private readonly GoldButton _start = new("Start server");
    private readonly GoldButton _stop = new("Stop server");
    private readonly GoldButton _makeShortcut = new("Desktop shortcut");
    private readonly GoldButton _settingsToggle = new("Settings  ▾");
    private readonly GoldButton _activityToggle = new("Show activity");
    private readonly ThemedGroupBox _logBox = new() { Text = "Activity", Dock = DockStyle.Fill, Visible = false };
    private bool _activityOpen;
    private readonly Label _chipGame = new(), _chipServer = new();

    // Online world
    private readonly GoldButton _openOnline = new("Host online");
    private readonly GoldButton _closeOnline = new("Stop sharing");
    private readonly Label _onlineStatus = new();
    private readonly TextBox _linkOut = new() { ReadOnly = true, PlaceholderText = "Your join link appears here" };
    private readonly GoldButton _copyLink = new("Copy link");
    private readonly TextBox _linkIn = new() { PlaceholderText = "Paste a friend's join link here" };
    // Not saved: typed for each join. The first join to a world sets it there for the account name under Settings.
    private readonly TextBox _joinPassword = new() { PlaceholderText = "Your password on that world (6 or more characters)", UseSystemPasswordChar = true, MaxLength = 64 };
    private readonly GoldButton _joinOnline = new("Join game");
    private readonly GoldButton _leaveOnline = new("Leave");

    /// <summary>How tall the settings area is when open. It scrolls, so the window never has to outgrow the screen.</summary>
    private const int SettingsHeight = 300;
    private readonly Panel _settingsHost = new() { AutoScroll = true };
    private readonly TableLayoutPanel _settingsPanel = new();
    private readonly RichTextBox _log = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Palette.Ink, ForeColor = Palette.Silver,
        Font = new Font("Consolas", 9F), ScrollBars = RichTextBoxScrollBars.Vertical, DetectUrls = false
    };
    private readonly List<(DateTime At, string Text, LogKind Kind)> _pendingLog = [];
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };

    private readonly OnlineHost _onlineHost = new();
    private readonly OnlineGuest _onlineGuest = new();
    /// <summary>The world this PC deployed to Cloudflare's cloud, if any (cloud\deploy.ps1).</summary>
    private readonly CloudWorldLink? _cloudWorld = CloudWorldLink.Load();
    private CancellationTokenSource? _work;
    private Process? _server;
    private HostingStatus? _hosting;
    private bool _pollingHost;
    private long _hostLogId;
    private int _hostLogPid;
    /// <summary>The connection last stated in Activity (online, and by which host), so a change is told once.</summary>
    private (int Pid, bool Online)? _toldConnection;
    private int _toldOlderHost;
    private bool HostingOnline => _hosting?.Online == true || _onlineHost.IsOpen;
    private string _lastAdapterIp = "";
    private bool _busy;
    private readonly EditorSequence _editorSequence = new();
    private WorldEditorForm? _worldEditor;
    private bool _editorPrompt;
    private bool _snapshot;
    // The connection's progress, in the main window where the artwork is (0.4.44: no separate window).
    private readonly ConnectionProgressView _connectionProgress = new() { Dock = DockStyle.Fill };
    private static readonly string[] ConnectionSteps = ["Client files", "Server startup", "Authentication", "Client data exchange", "Character list"];

    public MainForm(bool autoPlay = false)
    {
        _autoPlay = autoPlay;
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9F);
        BackColor = Palette.Black;
        ForeColor = Palette.Silver;
        Text = AppInfo.Title;
        ClientSize = new Size(1100, 540);
        MinimumSize = new Size(960, 550);
        StartPosition = FormStartPosition.CenterScreen;
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch (Exception) { /* a missing icon is only cosmetic */ }

        BuildLayout();
        ResumeLayout(false);
        PerformLayout();
        Skin.Apply(this);
        LoadSettingsIntoControls();
        SetOnlineStatus("Not online.", Palette.SilverDim);

        _gameDir.TextChanged += (_, _) => RefreshGameStatus();
        _adapter.SelectedIndexChanged += (_, _) => FollowAdapter();
        _serverPath.TextChanged += (_, _) => RefreshServerStatus();
        _port.ValueChanged += (_, _) => RefreshServerStatus();
        _play.Click += async (_, _) => await PlayNowAsync();
        _start.Click += async (_, _) => await StartServerClickedAsync();
        _stop.Click += (_, _) => StopServer();
        _makeShortcut.Click += (_, _) => MakeShortcut();
        _settingsToggle.Click += (_, _) => ShowSettings(!_settingsPanel.Visible);
        _activityToggle.Click += (_, _) => ShowActivity(!_activityOpen);
        _openOnline.Click += async (_, _) => await OpenOnlineAsync();
        _closeOnline.Click += (_, _) => CloseOnline();
        _copyLink.Click += (_, _) => CopyLink();
        _joinOnline.Click += async (_, _) => await JoinAndPlayAsync();
        _leaveOnline.Click += (_, _) => LeaveOnline();
        _timer.Tick += async (_, _) => { await PollHostAsync(); RefreshServerStatus(); };
        _log.HandleCreated += (_, _) => FlushPendingLog();
        FormClosing += OnClosingForm;

        RefreshAdapters();
        RefreshGameStatus();
        RefreshServerStatus();
        _timer.Start();
        Log($"{AppInfo.Name} ready. {AppInfo.VersionLine}.", LogKind.Good);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Chrome.ColorFrame(Handle);
        EditorKeyboard.Register(Handle);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0xFF && !_editorPrompt && EditorKeyboard.ReleasedKey(m.LParam, _gameDir.Text.Trim()) is { } key &&
            _editorSequence.Press(key, Environment.TickCount64)) BeginInvoke(OpenWorldEditor);
        base.WndProc(ref m);
    }

    internal void OpenWorldEditor()
    {
        if (_worldEditor is { IsDisposed: false }) { _worldEditor.Show(); _worldEditor.Activate(); return; }
        _editorPrompt = true;
        try
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            if (!EditorKeyboard.Unlock(this)) return;
            var server = Path.GetDirectoryName(Path.GetFullPath(_serverPath.Text.Length > 0 ? _serverPath.Text : Settings.BundledServerPath))!;
            _worldEditor = new WorldEditorForm(server, _gameDir.Text.Trim()); _worldEditor.Show(this); _worldEditor.Activate();
        }
        catch (Exception e) when (e is IOException or ArgumentException or System.Text.Json.JsonException)
        { MessageBox.Show(this, e.Message, "World Craft", MessageBoxButtons.OK, MessageBoxIcon.Information); }
        finally { _editorPrompt = false; }
    }

    /// <summary>Started with <c>--online</c> (the sign-in shortcut): open Kingsland online once the window is up.</summary>
    [System.ComponentModel.Browsable(false), System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool AutoOnline { get; set; }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (_snapshot) return;
        ActiveControl = _log; // no highlighted text box on opening
        await PollHostAsync();
        if (AutoOnline || Shortcuts.OnlineAtSignIn) await KeepOnlineAsync();
        if (_autoPlay) await PlayNowAsync();
    }

    /// <summary>
    /// <c>--online</c> (0.4.44, your "we want that online all the time"): starts the server and opens Kingsland at
    /// www.mod-ac2.net without asking again (turning on "Always online" in Settings asked once). The world stays online while
    /// this PC is on and signed in; around the clock without this PC needs the cloud world.
    /// </summary>
    private async Task KeepOnlineAsync()
    {
#if OPEN_EDITION
        Log("Starting online at sign-in is for Kingsland's own address (the Mod-AC2 edition).", LogKind.Dim);
        await Task.CompletedTask;
#else
        if (_busy || _onlineHost.IsOpen) return;
        SetBusy(true);
        _work = new CancellationTokenSource();
        try
        {
            SaveSettings();
            _hosting = await BackgroundHost.EnsureAsync(true, text => Post(() => SetOnlineStatus(text, Palette.Silver)), _work.Token);
            _linkOut.Text = TunnelLink.SiteLink;
            Log($"Kingsland is online at {TunnelLink.SiteHost}. Hosting continues when this window closes.", LogKind.Good);
            SetOnlineStatus($"Online at {TunnelLink.SiteHost}.", Palette.Gold);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log("Could not open Kingsland online: " + ex.Message, LogKind.Bad);
            _onlineHost.Close();
        }
        finally { SetBusy(false); }
#endif
    }

    // ---------- layout ----------

    private void BuildLayout()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(14, 10, 14, 12), BackColor = Palette.Black };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.Add(root);
        Controls.Add(_banner); // added last so it docks across the top

        var main = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1 };
        main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
        main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        // The artwork's place also shows the connection's progress while Play connects (0.4.44: no separate window).
        var stage = new Panel { Dock = DockStyle.Fill, MinimumSize = new Size(0, 400), Margin = new Padding(0, 0, 18, 0) };
        var artwork = new LauncherArtwork { Dock = DockStyle.Fill };
        stage.Controls.Add(_connectionProgress);
        stage.Controls.Add(artwork);
        _connectionProgress.VisibleChanged += (_, _) => artwork.Visible = !_connectionProgress.Visible;
        main.Controls.Add(stage, 0, 0);
        var actions = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, Margin = Padding.Empty };
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        main.Controls.Add(actions, 1, 0);
        AddAutoRow(root, main);

        // Quick play: the big button, the everyday actions and three status lights.
        var quickBox = new ThemedGroupBox { Text = "Play on this PC", Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        var quick = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, RowCount = 3 };
        quick.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        quick.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        quick.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _play.Margin = new Padding(3);
        _play.Dock = DockStyle.Fill;
        quick.Controls.Add(_play, 0, 0);
#if OPEN_EDITION
        const string playText = "Start your server and launch the game.";
#else
        const string playText = "Start your server and join Kingsland through www.mod-ac2.net. The first Play asks for your password and remembers it.";
#endif
        quick.Controls.Add(new Label { Text = playText, AutoSize = true,
            Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 3, 3) }, 0, 1);
        var chips = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 4, 0, 0), Anchor = AnchorStyles.Left };
        foreach (var chip in new[] { _chipGame, _chipServer })
        {
            chip.AutoSize = true;
            chip.Font = new Font("Segoe UI Semibold", 9F);
            chip.Margin = new Padding(3, 2, 12, 2);
            chips.Controls.Add(chip);
        }
        quick.Controls.Add(chips, 0, 2);
        quickBox.Controls.Add(quick);
        AddAutoRow(actions, quickBox);

        // Online world
        var online = AddGroup(actions, "Play with friends");
        AddRow(online, "Host", _onlineStatus, _openOnline, _closeOnline);
        AddRow(online, "Your link", _linkOut, _copyLink);
        AddRow(online, "Friend's link", _linkIn, _joinOnline, _leaveOnline);
        AddRow(online, "Password", _joinPassword);
        AddNote(online, new Label
        {
            Text = "Host to share your world, or paste a link and your password to join. The first time you join a world, " +
                   "the password you type becomes your account's password there. Share links only with people you trust.",
            ForeColor = Palette.SilverDim, MaximumSize = new Size(360, 0)
        });

        var tools = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Fill,
            Margin = new Padding(0, 6, 0, 6) };
        tools.Controls.AddRange([_settingsToggle, _activityToggle, _stop]);
        AddAutoRow(actions, tools);

        // Settings, folded away until wanted. They scroll inside a fixed-height area.
        _settingsHost.Dock = DockStyle.Fill;
        _settingsHost.Height = SettingsHeight;
        _settingsHost.Visible = false;
        _settingsPanel.Dock = DockStyle.Top;
        _settingsPanel.AutoSize = true;
        _settingsPanel.ColumnCount = 1;
        _settingsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _settingsHost.Controls.Add(_settingsPanel);
        Chrome.DarkControl(_settingsHost);

        var game = AddGroup(_settingsPanel, "Asheron's Call 2 game files");
        var browseGame = new GoldButton("Browse...");
        browseGame.Click += (_, _) => BrowseGameFolder();
        AddRow(game, "Game folder", _gameDir, browseGame);
        AddNote(game, _gameStatus);

        var world = AddGroup(_settingsPanel, $"{WorldCopy.WorldName} world (the server's own copy of the game data)");
        var installWorld = new GoldButton("Install world copy");
        installWorld.Click += async (_, _) => await InstallWorldClickedAsync();
        AddRow(world, "Copy folder", new Label { Text = WorldCopy.DefaultDirectory, AutoSize = true }, installWorld);
        AddNote(world, _worldStatus);

#if OPEN_EDITION
        var network = AddGroup(_settingsPanel, "Local area network");
#else
        // Kingsland is public, never a LAN server (0.4.54): only the game port is set here.
        var network = AddGroup(_settingsPanel, $"Network (Kingsland is public at {TunnelLink.SiteHost})");
#endif
        var rescan = new GoldButton("Rescan");
        rescan.Click += (_, _) => RefreshAdapters();
#if OPEN_EDITION
        AddRow(network, "LAN address", _adapter, rescan);
        var allow = new GoldButton("Allow in firewall");
        var remove = new GoldButton("Remove rule");
        allow.Click += async (_, _) => await ChangeFirewallAsync(add: true);
        remove.Click += async (_, _) => await ChangeFirewallAsync(add: false);
        AddRow(network, "Game port (UDP)", _port, allow, remove);
#else
        // No LAN address and no firewall opening: the server listens on this PC alone and the world is reached at the website.
        AddRow(network, "Game port (UDP, this PC)", _port);
#endif

        var server = AddGroup(_settingsPanel, "Server");
        var browseServer = new GoldButton("Browse...");
        browseServer.Click += (_, _) => BrowseServer();
        AddRow(server, "Server program", _serverPath, browseServer);
        AddRow(server, "Arguments", _serverArgs);
        AddRow(server, "", new Panel { Height = 0 }, _start);
        AddNote(server, _serverStatus);
#if !OPEN_EDITION
        // Always online (0.4.44): a Windows sign-in shortcut starts this program with --online.
        var alwaysState = new Label { AutoSize = true, ForeColor = Palette.Silver, MaximumSize = new Size(520, 0) };
        var alwaysOn = new GoldButton("Turn on");
        var alwaysOff = new GoldButton("Turn off");
        void ShowAlways() => alwaysState.Text = Shortcuts.OnlineAtSignIn
            ? $"On: Kingsland starts at Windows sign-in and stays online after you close this window."
            : "Off: no automatic start at Windows sign-in. Stop server ends background hosting.";
        alwaysOn.Click += async (_, _) =>
        {
            try { SaveSettings(); Shortcuts.SetOnlineAtSignIn(true); await KeepOnlineAsync(); }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or COMException)
            { Log("Could not turn on Always online: " + ex.Message, LogKind.Bad); }
            ShowAlways();
        };
        alwaysOff.Click += (_, _) =>
        {
            try { Shortcuts.SetOnlineAtSignIn(false); Log("Always online is off.", LogKind.Good); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log("Could not turn off Always online: " + ex.Message, LogKind.Bad); }
            ShowAlways();
        };
        ShowAlways();
        AddRow(server, "Always online", alwaysState, alwaysOn, alwaysOff);
#endif

        var hostTools = AddGroup(_settingsPanel, "Host controls");
        _hostAction.SetItems(["Players", "Broadcast", "Send home", "Kick", "Teleport", "Ban", "Unban", "Bans", "Reset character", "Password reset"]);
        _hostAction.SelectedIndex = 0;
        AddRow(hostTools, "Action", _hostAction);
        AddRow(hostTools, "Name / details", _hostArgument, _sendHostCommand);
        AddNote(hostTools, new Label { Text = "Players and Bans list in Activity. Send home returns a living character to their starting place; " +
            "Kick saves and disconnects them. Teleport: NAME to PLACE (another character, a town, a dungeon, home) or NAME CELL X Y Z. " +
            "Ban: NAME, or NAME because REASON. Reset character starts it again at level 1 (asks first, makes a backup). " +
            "Password reset lets the next player who joins with that account choose its password.", MaximumSize = new Size(560, 0) });
        _sendHostCommand.Click += (_, _) => SendHostCommand();
        _hostArgument.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            SendHostCommand();
        };

#if OPEN_EDITION
        var client = AddGroup(_settingsPanel, "Play (this PC or any PC on the LAN)");
        AddRow(client, "Server address", _host);
        AddRow(client, "Account name", _account);
        var launch = new GoldButton("Launch game");
        var copy = new GoldButton("Copy command");
        launch.Click += (_, _) => LaunchGame();
        copy.Click += (_, _) => CopyCommand();
        AddRow(client, "Extra options", _clientArgs, launch, copy);
#else
        // Kingsland is public (0.4.54): the game always joins through the website, so there is no direct LAN launch here.
        var client = AddGroup(_settingsPanel, $"Play (through {TunnelLink.SiteHost})");
        AddRow(client, "Account name", _account);
        var launch = new GoldButton("Play");
        launch.Click += async (_, _) => await PlayNowAsync();
        AddRow(client, "Extra options", _clientArgs, launch);
#endif
        var launcher = AddGroup(_settingsPanel, "Launcher");
        AddRow(launcher, "Quick access", new Label { Text = "Start the server and game from your desktop.", AutoSize = true }, _makeShortcut);
        AddAutoRow(root, _settingsHost);

        _logBox.Controls.Add(_log);
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(_logBox);
    }

    private static void AddAutoRow(TableLayoutPanel root, Control control)
    {
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(control);
    }

    private static TableLayoutPanel AddGroup(TableLayoutPanel root, string title)
    {
        var box = new ThemedGroupBox { Text = title, Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        box.Controls.Add(grid);
        AddAutoRow(root, box);
        return grid;
    }

    private static void AddRow(TableLayoutPanel grid, string label, Control field, params Button[] buttons)
    {
        var row = grid.RowCount++;
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.Controls.Add(new Label { Text = label, AutoSize = true, MinimumSize = new Size(110, 0), Anchor = AnchorStyles.Left }, 0, row);

        field.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        grid.Controls.Add(field, 1, row);

        if (buttons.Length == 0)
        {
            grid.SetColumnSpan(field, 2);
            return;
        }
        var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty, Anchor = AnchorStyles.Right };
        bar.Controls.AddRange(buttons);
        grid.Controls.Add(bar, 2, row);
    }

    private static void AddNote(TableLayoutPanel grid, Label note)
    {
        var row = grid.RowCount++;
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        note.AutoSize = true;
        note.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        note.Margin = new Padding(3, 4, 3, 4);
        grid.Controls.Add(note, 0, row);
        grid.SetColumnSpan(note, 3);
    }

    /// <summary>Folds the settings in or out, making the window taller or shorter by the settings area (never past the screen).</summary>
    private void ShowSettings(bool show)
    {
        if (_settingsHost.Visible == show) return;
        _settingsHost.Visible = show;
        _settingsToggle.Text = show ? "Settings  ▴" : "Settings  ▾";
        var screen = Screen.FromControl(this).WorkingArea;
        var wanted = ClientSize.Height + (show ? SettingsHeight + 8 : -(SettingsHeight + 8));
        var maximum = screen.Height - (Height - ClientSize.Height) - 20;
        ClientSize = new Size(ClientSize.Width, Math.Clamp(wanted, MinimumSize.Height, Math.Max(MinimumSize.Height, maximum)));
    }

    private void ShowActivity(bool show)
    {
        if (_activityOpen == show) return;
        _activityOpen = show;
        _logBox.Visible = show;
        _activityToggle.Text = show ? "Hide activity" : "Show activity";
        var maximum = Screen.FromControl(this).WorkingArea.Height - (Height - ClientSize.Height) - 20;
        var wanted = ClientSize.Height + (show ? 180 : -180);
        ClientSize = new Size(ClientSize.Width, Math.Clamp(wanted, MinimumSize.Height, Math.Max(MinimumSize.Height, maximum)));
    }

    // ---------- settings and status ----------

    private void LoadSettingsIntoControls()
    {
        _gameDir.Text = _settings.GameDir;
        _port.Value = Math.Clamp(_settings.Port, 1, 65535);
        _serverPath.Text = _settings.ServerPath;
        _serverArgs.Text = _settings.ServerArgs;
        _host.Text = _settings.Host;
        _account.Text = _settings.Account;
        _clientArgs.Text = _settings.ClientArgs;
        _lastAdapterIp = _settings.AdapterIp;
        // A world in Cloudflare's cloud is joined like a friend's: its link is ready in the box.
        if (_cloudWorld is not null && _linkIn.Text.Length == 0) _linkIn.Text = _cloudWorld.Link;
    }

    private void SaveSettings()
    {
        _settings.GameDir = _gameDir.Text.Trim();
        _settings.AdapterIp = SelectedIp?.ToString() ?? "";
        _settings.Port = (int)_port.Value;
        _settings.ServerPath = _serverPath.Text.Trim();
        _settings.ServerArgs = _serverArgs.Text;
        _settings.Host = _host.Text.Trim();
        _settings.Account = _account.Text.Trim();
        _settings.ClientArgs = _clientArgs.Text.Trim();
        try
        {
            _settings.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log("Settings were not saved: " + ex.Message, LogKind.Bad);
        }
    }

    private IPAddress? SelectedIp => (_adapter.SelectedItem as LanAddress)?.Address;

    private bool ServerRunning => _hosting?.Running == true || _server is { HasExited: false };

    /// <summary>A server line that is only a client request's bytes ("request 0x... #N from NAME, N bytes: ..."), kept in server.log.</summary>
    internal static bool IsRequestDump(string line) =>
        System.Text.RegularExpressions.Regex.IsMatch(line, @"\s(request 0x[0-9A-F]{8} #\d+ from |Examine request \(\d+ bytes\): )");

    private async Task PollHostAsync()
    {
#if !OPEN_EDITION
        if (_pollingHost) return;
        _pollingHost = true;
        try
        {
            _hosting = await BackgroundHost.RequestAsync("status", timeoutMs: 300);
            if (_hosting is { } status)
            {
                if (_hostLogPid != status.HostPid) { _hostLogPid = status.HostPid; _hostLogId = 0; }
                // The server's own lines, but not the raw request dumps it keeps for diagnosis (they buried the rest).
                foreach (var line in status.Lines.Where(l => l.Id > _hostLogId))
                {
                    if (!IsRequestDump(line.Text)) Log(line.Text, LogKind.Dim);
                    _hostLogId = line.Id;
                }
                // 0.4.53 (your "the server is not showing in the activity that it is connected to www.mod-ac2.net"): the
                // connection is said in plain words whenever it changes, with the build that serves it.
                if (_toldConnection != (status.HostPid, status.Online))
                {
                    _toldConnection = (status.HostPid, status.Online);
                    Log(status.Online
                            ? $"Connected to {TunnelLink.SiteHost}: Kingsland is online, served by {status.Version} build {status.Build} in the background."
                            : $"Not connected to {TunnelLink.SiteHost} yet: {status.State}",
                        status.Online ? LogKind.Good : LogKind.Dim);
                }
                if (BackgroundHost.IsOlder(status) && _toldOlderHost != status.HostPid)
                {
                    _toldOlderHost = status.HostPid;
                    Log($"Kingsland is still running {status.Version} build {status.Build}, from an older MOD-AC2S: this window is " +
                        $"{AppInfo.VersionNumber} build {AppInfo.BuildNumber}. Press Play to restart it with this build.", LogKind.Bad);
                }
                if (status.Online) _linkOut.Text = TunnelLink.SiteLink;
                else _linkOut.Clear();
                SetOnlineStatus(status.State, status.Online ? Palette.Gold : Palette.Silver);
            }
            else if (!_onlineHost.IsOpen) SetOnlineStatus("Background host stopped.", Palette.SilverDim);
        }
        finally { _pollingHost = false; }
#else
        await Task.CompletedTask;
#endif
    }

    private void RefreshAdapters()
    {
        var wanted = SelectedIp?.ToString() ?? _lastAdapterIp;
        var found = Lan.Addresses();
        _adapter.SetItems(found);
        if (found.Count == 0)
        {
            Log("No active network adapter with an IPv4 address was found.", LogKind.Bad);
            return;
        }
        var index = found.FindIndex(a => a.Address.ToString() == wanted);
        _adapter.SelectedIndex = Math.Max(index, 0);
    }

    /// <summary>Keeps the server address on this PC's LAN address unless another one was typed.</summary>
    private void FollowAdapter()
    {
        var ip = SelectedIp?.ToString();
        if (ip is null) return;
        if (_host.Text.Length == 0 || _host.Text == _lastAdapterIp)
            _host.Text = ip;
        _lastAdapterIp = ip;
    }

    private void RefreshGameStatus()
    {
        var game = _gameDir.Text.Trim();
        var (ok, message) = GameInstall.Inspect(game);
        var remastery = ok && File.Exists(Path.Combine(game, "remaster-grade1.json"));
        if (remastery) message += "\nRemastery Grade 1 available: in-game Options > Client > Graphics Options > Remastery > High.";
        _gameStatus.Text = message;
        _gameStatus.ForeColor = ok ? Palette.Silver : Palette.Ember;
        SetChip(_chipGame, remastery ? "Remastery Grade 1 ready" : ok ? "Game files ready" : "Game files missing", ok ? Palette.Gold : Palette.Ember);
        RefreshWorldStatus();
    }

    private void RefreshWorldStatus()
    {
        var game = _gameDir.Text.Trim();
        var copy = WorldCopy.DefaultDirectory;
        if (_copyingWorld) { _worldStatus.Text = "Copying the game data. This happens once and takes a minute or two."; _worldStatus.ForeColor = Palette.Silver; }
        else if (!GameInstall.Inspect(game).Ok) { _worldStatus.Text = "Needs the game files first."; _worldStatus.ForeColor = Palette.SilverDim; }
        else if (WorldCopy.IsComplete(game, copy)) { _worldStatus.Text = "Ready. The server reads its own copy of the game data."; _worldStatus.ForeColor = Palette.Gold; }
        else
        {
            _worldStatus.Text = "Not made yet: until it is, the server reads the game folder itself. It is made the first time you press " +
                                "Play or Start server, or press Install world copy.";
            _worldStatus.ForeColor = Palette.Silver;
        }
    }

    /// <summary>
    /// Makes the Kingsland world copy when it is missing or incomplete. It never stops play: when the copy cannot be made the
    /// problem is logged and the server reads the game folder instead.
    /// </summary>
    private async Task EnsureWorldAsync()
    {
        // A copy already under way (from Settings or Install world copy) holds the game's data files open for reading only,
        // and the 2002 game will not start while it cannot also write them ("Can't open the data files"): wait for it.
        if (_copyingWorld) Log("Waiting for the world copy to finish before the game starts...", LogKind.Dim);
        while (_copyingWorld) await Task.Delay(250);
        var game = _gameDir.Text.Trim();
        var copy = WorldCopy.DefaultDirectory;
        if (_copyingWorld || !GameInstall.Inspect(game).Ok || WorldCopy.IsComplete(game, copy)) return;
        _copyingWorld = true;
        RefreshWorldStatus();
        Log($"Making the {WorldCopy.WorldName} world: copying the game data ({WorldCopy.Size(game) >> 20} MB) from {game} to {copy}. This happens once.", LogKind.Info);
        try
        {
            await Task.Run(() => WorldCopy.Install(game, copy, text => Post(() => Log(text, LogKind.Dim))));
            Log($"The {WorldCopy.WorldName} world is ready.", LogKind.Good);
            if (ServerRunning) Log("The running server keeps reading the game folder; stop it and start it again to use the copy.", LogKind.Info);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Log($"Could not make the {WorldCopy.WorldName} world copy: {ex.Message} The server will read the game folder instead.", LogKind.Bad);
        }
        finally
        {
            _copyingWorld = false;
            RefreshWorldStatus();
        }
    }

    private async Task InstallWorldClickedAsync()
    {
        if (_busy) return;
        SetBusy(true);
        try { await EnsureWorldAsync(); }
        finally { SetBusy(false); }
    }

    private async Task StartServerClickedAsync()
    {
        if (_busy) return;
        SetBusy(true);
        try
        {
            await EnsureServerAsync();
        }
        finally { SetBusy(false); }
    }

    private void RefreshServerStatus()
    {
        var running = ServerRunning;
        var selected = File.Exists(_serverPath.Text.Trim());
        UpdateButtons();

        if (!running)
        {
            SetServerStatus(selected ? "Stopped." : "Not running. No server program is selected.", selected ? Palette.Silver : Palette.Ember);
            SetChip(_chipServer, "Server stopped", Palette.SilverDim);
        }
        else
        {
            var port = (int)_port.Value;
            var listeners = Lan.UdpListeners(port);
            var prefix = $"Server process running (PID {_hosting?.ServerPid ?? _server!.Id}).\n";

            if (listeners.Count == 0)
            {
                SetServerStatus(prefix + $"Nothing is listening on UDP {port} yet.", Palette.Silver);
                SetChip(_chipServer, "Server starting", Palette.Silver);
            }
            else if (listeners.Any(a => a.Equals(IPAddress.Any) || a.Equals(IPAddress.IPv6Any) || a.Equals(SelectedIp)))
            {
                SetServerStatus(prefix + $"UDP {port} is open on the LAN address.", Palette.Gold);
                SetChip(_chipServer, "Server running", Palette.Gold);
            }
            else
            {
#if OPEN_EDITION
                SetServerStatus(prefix + $"UDP {port} is open on {listeners[0]} only, so other PCs cannot reach it.", Palette.Ember);
                SetChip(_chipServer, "Server running (this PC only)", Palette.Gold);
#else
                // Kingsland is public, never a LAN server (0.4.41, 0.4.54): it listens on this PC alone and everyone, the host too,
                // joins through www.mod-ac2.net.
                SetServerStatus(prefix + $"Kingsland is public: everyone joins through {TunnelLink.SiteHost}" +
                    (HostingOnline ? " (online now)." : " (going online...)."), Palette.Gold);
                SetChip(_chipServer, HostingOnline ? $"Public at {TunnelLink.SiteHost}" : "Server running, going public...", Palette.Gold);
#endif
            }
        }

    }

    private void UpdateButtons()
    {
        var running = ServerRunning;
        var selected = File.Exists(_serverPath.Text.Trim());
        _play.Enabled = !_busy;
        _start.Enabled = !running && selected && !_busy;
        _stop.Enabled = running && !_busy;
        _stop.Visible = running;
        _openOnline.Enabled = !_busy && !HostingOnline;
#if OPEN_EDITION
        _closeOnline.Enabled = HostingOnline;
        _closeOnline.Visible = HostingOnline;
#else
        // Kingsland is always public (0.4.54): no "stop sharing", only Stop.
        _closeOnline.Enabled = _closeOnline.Visible = false;
#endif
        _copyLink.Enabled = _linkOut.Text.Length > 0;
        _joinOnline.Enabled = !_busy && !_onlineGuest.IsConnected;
        _leaveOnline.Enabled = _onlineGuest.IsConnected;
        _leaveOnline.Visible = _onlineGuest.IsConnected;
        var hostControls = !_busy && (running && (_hosting is not null || _server?.StartInfo.RedirectStandardInput == true) || _cloudWorld is not null);
        _hostAction.Enabled = _hostArgument.Enabled = _sendHostCommand.Enabled = hostControls;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        UpdateButtons();
    }

    private static void SetChip(Label chip, string text, Color color)
    {
        var shown = "●  " + text;
        if (chip.Text != shown) chip.Text = shown;
        chip.ForeColor = color;
    }

    private void SetServerStatus(string text, Color color)
    {
        if (_serverStatus.Text != text) _serverStatus.Text = text;
        _serverStatus.ForeColor = color;
    }

    private void SetOnlineStatus(string text, Color color)
    {
        _onlineStatus.Text = text;
        _onlineStatus.ForeColor = color;
    }

    // ---------- playing ----------

    /// <summary>One click: start the server if it is not running, wait until it listens, then start the game.</summary>
    private async Task PlayNowAsync()
    {
        if (_busy) return;
        SetBusy(true);
        _connectionProgress.Start(ConnectionSteps);
        try
        {
            _connectionProgress.Set("Client files", 1, "Checking native archives");
            if (!CheckReadyToPlay()) { _connectionProgress.Fail("Check the selected game/server folders."); return; }
            var game = _gameDir.Text.Trim();
            // The archive check only looks at a generated Remastery copy, and only warns: the game decides. (0.4.38 build 58
            // stopped Play on its finding, and it refused the installed game's own, unchanged files too.)
            if (!File.Exists(Path.Combine(game, "remaster-grade1.json")))
                _connectionProgress.Set("Client files", 100, "The installed game's own files");
            else
                try { await Task.Run(() => ClientArchiveCheck.Verify(game, (percent, detail) => _connectionProgress.Set("Client files", percent, detail))); }
                catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
                {
                    Log($"The Remastery copy's file check found something to look at ({ex.Message}). Starting anyway: if the game " +
                        "will not load, choose the installed game folder in Settings.", LogKind.Bad);
                    _connectionProgress.Set("Client files", 100, "Checked (see Activity)");
                }
            _connectionProgress.Set("Server startup", 1, "Preparing the local world");
            if (!await EnsureServerAsync()) { _connectionProgress.Fail("The world did not become ready. See Activity."); return; }
            _connectionProgress.Set("Server startup", 100, "Server is listening");
            _connectionProgress.Set("Authentication", 1, "Waiting for the game's login handshake");
#if OPEN_EDITION
            Log("Server is ready. Launching the game...", LogKind.Good);
            if (!LaunchGameAt("127.0.0.1", (int)_port.Value)) _connectionProgress.Fail("The game could not start. See Activity.");
#else
            // Through www.mod-ac2.net, like every other player: the world opens online if it is not yet, then the game joins
            // through the site's bridge.
            Log($"Server is ready. Joining through {TunnelLink.SiteHost}...", LogKind.Good);
            if (!await PlayThroughSiteAsync()) _connectionProgress.Fail($"The game could not join through {TunnelLink.SiteHost}. See Activity.");
#endif
        }
        catch (Exception ex)
        {
            Log("Could not start playing: " + ex.Message, LogKind.Bad);
            _connectionProgress.Fail(ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private bool CheckReadyToPlay()
    {
        var (ok, message) = GameInstall.Inspect(_gameDir.Text.Trim());
        if (!ok)
        {
            Log("The game files are not ready: " + message, LogKind.Bad);
            ShowSettings(true);
            return false;
        }
        if (!File.Exists(_serverPath.Text.Trim()))
        {
            Log("No server program is selected. Choose one under Settings.", LogKind.Bad);
            ShowSettings(true);
            return false;
        }
        return true;
    }

    private async Task<bool> EnsureServerAsync()
    {
#if !OPEN_EDITION
        SaveSettings();
        // Always public (0.4.54, your "force the game server to be public, not LAN, for play tests and live gaming"): Play and Start
        // both open Kingsland at www.mod-ac2.net, also on a host that was running without it.
        _hosting = await BackgroundHost.EnsureAsync(true, text => Post(() => Log(text)), CancellationToken.None);
        RefreshServerStatus();
        return _hosting.Running;
#else
        var port = (int)_port.Value;
        if (!ServerRunning)
        {
            await EnsureWorldAsync();
            Log("Starting the server...", LogKind.Good);
            if (!StartServer()) return false;
        }
        if (!await WaitForAsync(() => ServerRunning && Lan.UdpListeners(port).Count > 0, 30))
        {
            Log($"The server did not open UDP {port} in time. See Activity for details.", LogKind.Bad);
            return false;
        }
        return true;
#endif
    }

    private static async Task<bool> WaitForAsync(Func<bool> condition, double seconds)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < until)
        {
            if (condition()) return true;
            await Task.Delay(250);
        }
        return condition();
    }

    // ---------- server ----------

    private bool StartServer()
    {
        if (ServerRunning) return true;

        var path = _serverPath.Text.Trim();
        if (!File.Exists(path))
        {
            Log("Server program not found.", LogKind.Bad);
            return false;
        }

        var port = (int)_port.Value;
        if (Lan.UdpListeners(port).Count > 0)
        {
            Log($"Not started: UDP port {port} is already in use by another program. " +
                $"If {AppInfo.Name} is already running, use that window.", LogKind.Bad);
            return false;
        }

        var full = Path.GetFullPath(path);
#if OPEN_EDITION
        var bind = SelectedIp?.ToString() ?? "0.0.0.0";
#else
        // Kingsland is reached only through www.mod-ac2.net (0.4.41, your "fix server to only use www.mod-ac2.net"): the server
        // listens on this PC alone, and the site's bridge (and your own Play, through it) reaches it here. No direct LAN entry.
        const string bind = "127.0.0.1";
#endif
        var args = _serverArgs.Text
            .Replace("{ip}", bind)
            .Replace("{port}", port.ToString())
            .Replace("{gamedir}", _gameDir.Text.Trim())
            .Replace("{worlddir}", WorldCopy.Resolve(_gameDir.Text.Trim(), WorldCopy.DefaultDirectory));

        var info = new ProcessStartInfo
        {
            WorkingDirectory = Path.GetDirectoryName(full)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = Settings.IsBundledServer(full),
            StandardInputEncoding = Settings.IsBundledServer(full) ? new System.Text.UTF8Encoding(false) : null,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        if (Path.GetExtension(full).ToLowerInvariant() is ".bat" or ".cmd")
        {
            info.FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            info.Arguments = $"/d /s /c \"\"{full}\" {args}\"";
        }
        else
        {
            info.FileName = full;
            info.Arguments = args;
        }

        var process = new Process { StartInfo = info, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) Post(() => Log("[server] " + e.Data, LogKind.Dim)); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) Post(() => Log("[server] " + e.Data, LogKind.Dim)); };
        process.Exited += (_, _) => Post(() => ServerExited(process));

        try
        {
            process.Start();
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Log("Could not start the server: " + ex.Message, LogKind.Bad);
            process.Dispose();
            return false;
        }

        ChildProcesses.Adopt(process); // the server ends with the launcher, however the launcher ends
        _server?.Dispose();
        _server = process;
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        Log($"Started {Path.GetFileName(full)} (PID {process.Id}).", LogKind.Info);
        SaveSettings();
        RefreshServerStatus();
        return true;
    }

    private void SendHostCommand()
    {
        var local = ServerRunning && (_hosting is not null || _server?.StartInfo.RedirectStandardInput == true);
        if (_busy || !local && _cloudWorld is null) return;
        var action = _hostAction.SelectedIndex switch
        {
            0 => "players", 1 => "broadcast", 2 => "sendhome", 3 => "kick", 4 => "teleport", 5 => "ban", 6 => "unban",
            7 => "bans", 8 => "reset", 9 => "password reset", _ => ""
        };
        var argument = _hostArgument.Text.Trim();
        if (action.Length == 0) return;
        var bare = action is "players" or "bans";
        if (!bare && (argument.Length == 0 || argument.Any(char.IsControl)))
        {
            Log(action switch
            {
                "broadcast" => "Enter a message to broadcast.",
                "teleport" => "Enter NAME to PLACE (another character, a town, a dungeon or home), or NAME CELL X Y Z.",
                "unban" or "password reset" => "Enter the account or character name.",
                _ => "Enter the character's name from Players."
            }, LogKind.Bad);
            return;
        }
        if (action == "reset")
        {
            var sure = MessageBox.Show(this,
                $"Reset {argument}?\n\nThe character keeps its name and look but starts again at level 1, with no experience, " +
                "skills, items or gold. A backup of the saved characters is made first, so it can be put back by hand.",
                AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (sure != DialogResult.Yes) return;
            argument += " confirm";
        }
        var line = bare ? action : action + " " + argument;
        if (_hosting is not null)
        {
            _ = SendBackgroundCommandAsync(line);
            ShowActivity(true);
            return;
        }
        if (!local)
        {
            // The server on this PC is not running: the command goes to the cloud world.
            ShowActivity(true);
            Log($"Sending to the cloud world ({_cloudWorld!.Domain}): {line}", LogKind.Dim);
            _ = SendCloudHostCommandAsync(line);
            return;
        }
        try
        {
            _server!.StandardInput.WriteLine(line);
            _server.StandardInput.Flush();
            ShowActivity(true);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        { Log("Could not send the host command: " + ex.Message, LogKind.Bad); }
    }

    private async Task SendBackgroundCommandAsync(string line)
    {
        if (await BackgroundHost.RequestAsync("command " + line) is null)
            Log("The background host did not answer the command. See host.log.", LogKind.Bad);
    }

    private async Task SendCloudHostCommandAsync(string line)
    {
        try
        {
            var answer = await _cloudWorld!.SendHostCommandAsync(line, CancellationToken.None);
            foreach (var text in answer.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                Log("[cloud] " + text.TrimEnd('\r'), text.StartsWith("The cloud world refused", StringComparison.Ordinal) ? LogKind.Bad : LogKind.Info);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        { Log("Could not reach the cloud world: " + ex.Message, LogKind.Bad); }
    }

    // The watchdog (0.4.44, the 1.0.00 list's "restart behavior"): a server that ends by itself while Kingsland is online (or
    // kept online at sign-in) is started again after a few seconds, at most three times in ten minutes; a stop asked for
    // (Stop, closing the launcher) is never undone. The online connection stays open, so players can come straight back.
    private Process? _stoppedOnPurpose; // its exit arrives after StopServer returns: remembered by the process itself
    private readonly Queue<DateTime> _watchdogRestarts = new();
    internal const int WatchdogRestarts = 3;
    internal static readonly TimeSpan WatchdogWindow = TimeSpan.FromMinutes(10);

    private void ServerExited(Process process)
    {
        int? code = null;
        try { code = process.ExitCode; } catch (InvalidOperationException) { }
        Log($"Server process exited with code {(code is { } c ? c.ToString() : "unknown")}.", LogKind.Info);
        RefreshServerStatus();
        if (ReferenceEquals(process, _stoppedOnPurpose) || !ReferenceEquals(process, _server) || IsDisposed || !(_onlineHost.IsOpen || AutoOnline)) return;
        if (!WatchdogMayRestart(_watchdogRestarts, DateTime.UtcNow))
        {
            Log($"The server stopped unexpectedly {WatchdogRestarts} times in {WatchdogWindow.TotalMinutes:0} minutes, so it is not started again " +
                "automatically. Its last lines are in Activity and in server.log; press Play or Start when it is fixed.", LogKind.Bad);
            return;
        }
        Log($"The server stopped unexpectedly (exit code {(code is { } e ? e.ToString() : "unknown")}). Starting it again in 5 seconds; Kingsland stays online.", LogKind.Bad);
        _ = RestartServerSoonAsync();
    }

    /// <summary>Whether the watchdog may restart once more now, recording it if so (at most <see cref="WatchdogRestarts"/> in the window).</summary>
    internal static bool WatchdogMayRestart(Queue<DateTime> restarts, DateTime now)
    {
        while (restarts.Count > 0 && now - restarts.Peek() > WatchdogWindow) restarts.Dequeue();
        if (restarts.Count >= WatchdogRestarts) return false;
        restarts.Enqueue(now);
        return true;
    }

    private async Task RestartServerSoonAsync()
    {
        var crashed = _server;
        await Task.Delay(TimeSpan.FromSeconds(5));
        // Not if it was stopped, replaced or started meanwhile, or the launcher is closing.
        if (IsDisposed || ServerRunning || !ReferenceEquals(_server, crashed) || ReferenceEquals(crashed, _stoppedOnPurpose)) return;
        if (StartServer()) Log("The watchdog started the server again.", LogKind.Good);
    }

    private void StopServer()
    {
        if (_hosting is not null)
        {
            _ = StopBackgroundAsync();
            return;
        }
        if (!ServerRunning) return;
        _stoppedOnPurpose = _server;
        if (_onlineHost.IsOpen) CloseOnline(); // the online world cannot outlive its server
        try
        {
            if (_server!.StartInfo.RedirectStandardInput)
            {
                try { _server.StandardInput.WriteLine("stop"); _server.StandardInput.Flush(); }
                catch (Exception ex) when (ex is IOException or InvalidOperationException)
                {
                    Log("Could not request a clean shutdown: " + ex.Message, LogKind.Bad);
                }
                _server.WaitForExit(5000);
            }
            if (!_server.HasExited) _server.Kill(entireProcessTree: true);
            Log(_server.WaitForExit(5000) ? "Server stopped." : "The server has not exited yet.");
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or AggregateException)
        {
            Log("Could not stop the server: " + ex.Message, LogKind.Bad);
        }
        RefreshServerStatus();
    }

    private async Task StopBackgroundAsync()
    {
        SetBusy(true);
        try
        {
            if (await BackgroundHost.RequestAsync("stop") is null) { Log("The background host did not answer.", LogKind.Bad); return; }
            await WaitForAsync(() => Lan.UdpListeners((int)_port.Value).Count == 0, 15);
            _hosting = null; _linkOut.Clear();
            Log("Kingsland background hosting stopped.");
            SetOnlineStatus("Not online.", Palette.SilverDim);
        }
        finally { SetBusy(false); RefreshServerStatus(); }
    }

    // ---------- client ----------

    private bool TryClientArguments(string host, int port, out string arguments)
    {
        arguments = "";
        var account = _account.Text.Trim();

        if (Uri.CheckHostName(host) is not (UriHostNameType.IPv4 or UriHostNameType.Dns))
        {
            Log("Enter the server's IPv4 address or computer name.", LogKind.Bad);
            return false;
        }
        if (!Regex.IsMatch(account, @"^[A-Za-z0-9_.\-]{1,32}$"))
        {
            Log("Account name: 1-32 letters, digits, dot, dash or underscore.", LogKind.Bad);
            ShowSettings(true);
            return false;
        }

        arguments = $"--host {host} --port {port} --account {account} {_clientArgs.Text.Trim()}".TrimEnd();
        return true;
    }

    private bool LaunchGameAt(string host, int port)
    {
        var dir = _gameDir.Text.Trim();
        var exe = Path.Combine(dir, "ac2client.exe");
        if (!File.Exists(exe))
        {
            Log("ac2client.exe was not found in the game folder.", LogKind.Bad);
            return false;
        }
        if (!TryClientArguments(host, port, out var arguments)) return false;
        // The 2002 game opens its data files for writing and quits with "Can't open the data files" when another program
        // holds them (the world copy being made from them, World Craft applying climate, a sync tool): say so instead.
        if (_copyingWorld)
        {
            Log("The world copy is still being made from the game folder, and the game cannot open its data files until it is " +
                "done. Press Play: it waits for the copy, then starts the game.", LogKind.Bad);
            return false;
        }
        if (GameFilesInUse(dir) is { } busy)
        {
            Log($"The game's {busy} is in use by another program, so the game could not open it. Close World Craft or any tool " +
                "using the game folder (a OneDrive sync of a large file can also hold it for a while), then try again.", LogKind.Bad);
            return false;
        }

        try
        {
            using var game = Process.Start(new ProcessStartInfo(exe, arguments) { WorkingDirectory = dir, UseShellExecute = true });
            if (game is not null) GameWindowTitle.Track(game, AppInfo.VersionNumber, AppInfo.BuildNumber, WorldCopy.WorldName);
            Log("Launched: ac2client.exe " + arguments, LogKind.Good);
            Log("If the game shows its Configuration window first, press OK. It can take about 30 seconds to connect.", LogKind.Dim);
            SaveSettings();
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Log("Could not launch the game: " + ex.Message, LogKind.Bad);
            return false;
        }
    }

    private void LaunchGame() => LaunchGameAt(_host.Text.Trim(), (int)_port.Value);

    /// <summary>
    /// The first of the game's data files another program holds without letting others write it, or null. A folder under
    /// Program Files refuses writing to everyone (the 2002 game writes Windows' VirtualStore copies there instead), so only a
    /// sharing conflict counts, never a refused permission.
    /// </summary>
    internal static string? GameFilesInUse(string folder)
    {
        foreach (var name in new[] { "portal.dat", "cell_1.dat", "cell_2.dat", "local_English.dat" })
        {
            var path = Path.Combine(folder, name);
            if (!File.Exists(path)) continue;
            try { using var probe = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite); }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { return name; }
        }
        return null;
    }

    private void CopyCommand()
    {
        if (!TryClientArguments(_host.Text.Trim(), (int)_port.Value, out var arguments)) return;
        var command = "ac2client.exe " + arguments;
        try
        {
            Clipboard.SetText(command);
            Log("Copied (run it from the game folder): " + command);
        }
        catch (ExternalException ex)
        {
            Log("Could not copy to the clipboard: " + ex.Message, LogKind.Bad);
        }
    }

    private void MakeShortcut()
    {
        try
        {
            var path = Shortcuts.CreatePlay();
            Log($"Desktop shortcut created: {path}", LogKind.Good);
            Log("Double-click it to start the server and the game together.", LogKind.Dim);
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException or IOException or UnauthorizedAccessException
                                       or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            Log("Could not create the shortcut: " + ex.Message, LogKind.Bad);
        }
    }

    // ---------- online world ----------

    private async Task OpenOnlineAsync()
    {
#if !OPEN_EDITION
        if (_busy || !CheckReadyToPlay()) return;
        await KeepOnlineAsync();
#else
        if (_busy || !CheckReadyToPlay()) return;
        var answer = MessageBox.Show(this,
#if OPEN_EDITION
            "This opens your world to the internet through a temporary Cloudflare address.\n\n" +
            "Anyone who has the join link can connect to your server. Each player's account gets a password the first time " +
            "they join, and accounts that already have characters here (yours too) need Password reset in Host controls before " +
            "a friend can set one. Share the link only with people you trust. The address stops working when you close the " +
            "online world or this window.\n\nOpen it?",
#else
            $"This opens your world to the internet at {TunnelLink.SiteHost}, through your Cloudflare tunnel.\n\n" +
            $"Anyone with the MOD-AC2S Player (downloadable from {TunnelLink.SiteHost}) can create an account and play. Each " +
            "account gets its password at its first sign-in, and accounts that already have characters here (yours too) need " +
            "Password reset in Host controls before someone can set one. The world stays reachable until you close the online " +
            "world or this window; the site itself stays up.\n\nOpen it?",
#endif
            AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (answer != DialogResult.Yes) return;

        SetBusy(true);
        _work = new CancellationTokenSource();
        try
        {
            if (!await EnsureServerAsync()) return;
            var link = await _onlineHost.OpenAsync((int)_port.Value,
                line => Post(() => Log(line, LogKind.Dim)),
                text => Post(() => SetOnlineStatus(text, Palette.Silver)), _work.Token);
            _linkOut.Text = link;
#if OPEN_EDITION
            Log("Your world is open online. Press Copy link and send it to your friends (they paste it in the GH+ AC2 Player).", LogKind.Good);
            SetOnlineStatus("Open. Checking that the address answers...", Palette.Gold);
            var answered = await OnlineHost.IsReachableAsync(_onlineHost.PublicAddress!, _work.Token);
            SetOnlineStatus(answered ? "Online. Friends can join with the link."
                                     : "Open, but the address has not answered yet. Give it a minute, then share the link.",
                answered ? Palette.Gold : Palette.Ember);
#else
            Log($"Your world is open online at {TunnelLink.SiteHost}. Players join with the MOD-AC2S Player from https://{TunnelLink.SiteHost}.", LogKind.Good);
            SetOnlineStatus($"Open. Checking that {TunnelLink.SiteHost} answers...", Palette.Gold);
            var answered = await OnlineHost.IsReachableAsync(_onlineHost.PublicAddress!, _work.Token);
            SetOnlineStatus(answered ? $"Online at {TunnelLink.SiteHost}. Players join with the MOD-AC2S Player."
                                     : $"Open, but {TunnelLink.SiteHost} has not answered yet. Give it a minute.",
                answered ? Palette.Gold : Palette.Ember);
#endif
        }
        catch (OperationCanceledException)
        {
            _onlineHost.Close();
        }
        catch (Exception ex)
        {
            Log("Could not open the world online: " + ex.Message, LogKind.Bad);
            _onlineHost.Close();
            _linkOut.Clear();
            SetOnlineStatus("Not online.", Palette.SilverDim);
        }
        finally
        {
            SetBusy(false);
        }
#endif
    }

    private void CloseOnline()
    {
#if !OPEN_EDITION
        // Kingsland is always public (0.4.54): there is no "local only". Stop ends the world itself.
        Log($"Kingsland stays public at {TunnelLink.SiteHost} while it runs. Use Stop to stop the world.", LogKind.Dim);
#else
        if (_hosting is not null)
        {
            _ = BackgroundHost.RequestAsync("offline");
            Log("Stopping Kingsland online sharing. The local server keeps running.");
            return;
        }
        _work?.Cancel();
        if (_onlineHost.IsOpen) Log("The online world is closed.", LogKind.Good);
        _onlineHost.Close();
        _linkOut.Clear();
        SetOnlineStatus("Not online.", Palette.SilverDim);
        UpdateButtons();
#endif
    }

    private void CopyLink()
    {
        if (_linkOut.Text.Length == 0) return;
        try
        {
            Clipboard.SetText(_linkOut.Text);
            Log("Join link copied. Send it only to people you trust.", LogKind.Good);
        }
        catch (ExternalException ex)
        {
            Log("Could not copy to the clipboard: " + ex.Message, LogKind.Bad);
        }
    }

#if !OPEN_EDITION
    /// <summary>
    /// Play through www.mod-ac2.net (0.4.41): opens the world online when it is not, then joins it through the site's bridge
    /// with the account and the Password box. Your own account has characters and, the first time, no password: as the host,
    /// the launcher allows it to choose one (password reset) and joins again, so the password you typed becomes its password.
    /// </summary>
    private async Task<bool> PlayThroughSiteAsync()
    {
        SaveSettings();
        _work ??= new CancellationTokenSource();
        _hosting = await BackgroundHost.EnsureAsync(true, text => Post(() => SetOnlineStatus(text, Palette.Silver)), _work.Token);
        _linkOut.Text = TunnelLink.SiteLink;
        var account = _account.Text.Trim();
        // The password: typed in Password, else the one remembered on this PC (sealed for this Windows user), else asked for
        // here in the main window's connection panel (0.4.48, your "it does not authenticate": Play used to stop with a line
        // in Activity when Password was empty).
        var password = _joinPassword.Text.Length >= 6 ? _joinPassword.Text : HostSignIn.Load(account);
        if (password is null or { Length: < 6 })
        {
            _connectionProgress.Set("Authentication", 1, "Waiting for your password");
            password = await _connectionProgress.AskSecretAsync($"Kingsland password for {account}",
                "6 or more characters. The first time it becomes the password; it is remembered on this PC.", 6);
            if (password is null) { Log("Play stopped: no password was given.", LogKind.Bad); return false; }
        }
        var askedAgain = false;
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                _connectionProgress.Set("Authentication", 20, $"Signing in to {TunnelLink.SiteHost} as {account}");
                var port = await _onlineGuest.JoinAsync(_linkOut.Text, (int)_port.Value, account, password,
                    line => Post(() => Log(line, LogKind.Dim)), _work.Token);
                try { HostSignIn.Save(account, password); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
                { Log("The password could not be remembered on this PC: " + ex.Message, LogKind.Dim); }
                Log($"Joined through {TunnelLink.SiteHost}; the game uses the bridge on 127.0.0.1, UDP {port}.", LogKind.Good);
                return LaunchGameAt("127.0.0.1", port);
            }
            catch (Exception ex) when (attempt < 2 && ex.Message.Contains("no password yet", StringComparison.OrdinalIgnoreCase))
            {
                // The background host owns the server (0.4.46), so the launcher's own server process is not the test.
                Log($"Your account '{account}' has no password on this world yet: allowing it to choose one now (you are the host).", LogKind.Dim);
                await SendBackgroundCommandAsync($"password reset {account}");
                await Task.Delay(1500);
            }
            catch (Exception ex) when (!askedAgain && ex.Message.Contains("Wrong password", StringComparison.OrdinalIgnoreCase))
            {
                // A remembered or typed password that no longer matches: forget it and ask once, here.
                HostSignIn.Forget(account);
                askedAgain = true;
                Log($"The world refused that password for '{account}'.", LogKind.Bad);
                password = await _connectionProgress.AskSecretAsync($"Kingsland password for {account}",
                    "That password was refused. Type the right one (Host tools → password reset clears it).", 6);
                if (password is null) { Log("Play stopped: no password was given.", LogKind.Bad); return false; }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Log($"Could not join through {TunnelLink.SiteHost}: {ex.Message}", LogKind.Bad);
                return false;
            }
        }
    }
#endif

    private async Task JoinAndPlayAsync()
    {
        if (_busy) return;
        var link = _linkIn.Text.Trim();
        if (!TunnelLink.TryParse(link, out _, out _))
        {
            Log("That does not look like a join link. It starts with wss:// and ends with # and a code.", LogKind.Bad);
            return;
        }
        if (!File.Exists(Path.Combine(_gameDir.Text.Trim(), "ac2client.exe")))
        {
            Log("The game files are not ready. Check the game folder under Settings.", LogKind.Bad);
            ShowSettings(true);
            return;
        }
        var account = _account.Text.Trim();
        if (!Regex.IsMatch(account, @"^[A-Za-z0-9_.\-]{1,32}$"))
        {
            Log("Account name (under Settings): 1-32 letters, digits, dot, dash or underscore.", LogKind.Bad);
            ShowSettings(true);
            return;
        }
        if (_joinPassword.Text.Length is > 0 and < 6)
        {
            Log("The password needs at least 6 characters.", LogKind.Bad);
            return;
        }

        SetBusy(true);
        _work = new CancellationTokenSource();
        try
        {
            Log($"Connecting to the online world as account '{account}'...", LogKind.Good);
            var port = await _onlineGuest.JoinAsync(link, (int)_port.Value, account, _joinPassword.Text,
                line => Post(() => Log(line, LogKind.Dim)), _work.Token);
            Log($"Connected. The game will use 127.0.0.1, UDP {port}.", LogKind.Good);
            LaunchGameAt("127.0.0.1", port);
        }
        catch (OperationCanceledException)
        {
            _onlineGuest.Leave();
        }
        catch (Exception ex)
        {
            Log("Could not join: " + ex.Message, LogKind.Bad);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void LeaveOnline()
    {
        _work?.Cancel();
        if (_onlineGuest.IsConnected) Log("Left the online world.", LogKind.Good);
        _onlineGuest.Leave();
        UpdateButtons();
    }

    // ---------- firewall ----------

    /// <summary>Adds or removes one inbound UDP rule, limited to the local subnet on private/domain networks.</summary>
    private async Task ChangeFirewallAsync(bool add)
    {
        var ports = string.Join(",", GamePorts.Append((int)_port.Value).Distinct().Order());
        var netsh = Path.Combine(Environment.SystemDirectory, "netsh.exe");
        var delete = $"{netsh} advfirewall firewall delete rule name=\"{FirewallRule}\" & " +
                     $"{netsh} advfirewall firewall delete rule name=\"{LegacyFirewallRule}\"";
        var create = $"{netsh} advfirewall firewall add rule name=\"{FirewallRule}\" dir=in action=allow " +
                     $"protocol=UDP localport={ports} remoteip=localsubnet profile=private,domain";

        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
            "/d /c " + (add ? $"{delete} & {create}" : delete))
        {
            UseShellExecute = true,
            Verb = "runas", // Windows asks for administrator approval.
            WindowStyle = ProcessWindowStyle.Hidden
        };

        try
        {
            using var process = Process.Start(info)!;
            await process.WaitForExitAsync();
            if (process.ExitCode != 0)
                Log($"The firewall command failed (code {process.ExitCode}).", LogKind.Bad);
            else if (add)
                Log($"Firewall now allows UDP {ports} from the local subnet on Private/Domain networks. " +
                    "If Windows lists your network as Public, the rule does not apply to it.", LogKind.Good);
            else
                Log("Firewall rule removed.", LogKind.Good);
        }
        catch (Win32Exception ex)
        {
            Log("Firewall unchanged: " + ex.Message);
        }
    }

    // ---------- misc ----------

    private void BrowseGameFolder()
    {
        using var dialog = new FolderBrowserDialog { InitialDirectory = _gameDir.Text };
        if (dialog.ShowDialog(this) == DialogResult.OK) _gameDir.Text = dialog.SelectedPath;
    }

    private void BrowseServer()
    {
        using var dialog = new OpenFileDialog { Filter = "Server programs (*.exe;*.bat;*.cmd)|*.exe;*.bat;*.cmd" };
        if (dialog.ShowDialog(this) == DialogResult.OK) _serverPath.Text = dialog.FileName;
    }

    private void OnClosingForm(object? sender, FormClosingEventArgs e)
    {
        // The background host owns its processes. Closing a launcher only closes this local player's connection.
        var inUse = _server is { HasExited: false } || _onlineHost.IsOpen || _onlineGuest.IsConnected;
        if (inUse && e.CloseReason == CloseReason.UserClosing &&
            MessageBox.Show(this, _hosting is not null ? "Close this window and disconnect your game? Kingsland stays online."
                : $"Stop the server and close {AppInfo.Name}?", AppInfo.Name,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        {
            e.Cancel = true;
            return;
        }
        _work?.Cancel();
        _onlineGuest.Leave();
        _onlineHost.Close();
        if (_server is { HasExited: false }) StopServer();
        _timer.Stop();
        SaveSettings();
    }

    /// <summary>Renders the window to an image without showing it on screen (for checking the design).</summary>
    public void SaveSnapshot(string path, bool withSettings, int clientHeight = 0, bool withActivity = false, bool withHostControls = false,
        bool withConnecting = false)
    {
        _snapshot = true;
        _timer.Stop();
        StartPosition = FormStartPosition.Manual;
        Location = new Point(-32000, -32000);
        ShowInTaskbar = false;
        Show();
        if (withSettings || withHostControls) ShowSettings(true);
        if (withActivity) ShowActivity(true);
        if (withConnecting)
        {
            // A connection under way, where the artwork is (as Play shows it).
            _connectionProgress.Start(ConnectionSteps);
            _connectionProgress.Set("Client files", 100, "The installed game's own files");
            _connectionProgress.Set("Server startup", 100, "Server is listening");
            _connectionProgress.Set("Authentication", 40, "Waiting for the game's login handshake");
            // --asking: the password question Play asks there when none is typed or remembered.
            if (Environment.GetCommandLineArgs().Contains("--asking", StringComparer.OrdinalIgnoreCase))
                _ = _connectionProgress.AskSecretAsync($"Kingsland password for {_account.Text.Trim()}",
                    "6 or more characters. The first time it becomes the password; it is remembered on this PC.", 6);
        }
        if (clientHeight > 0)
        {
            MinimumSize = Size.Empty; // lets a test squeeze the window further than a person could
            ClientSize = new Size(ClientSize.Width, clientHeight);
        }
        PerformLayout();
        Application.DoEvents();
        if (withHostControls) _settingsHost.ScrollControlIntoView(_hostAction.Parent!.Parent!);
        using var bitmap = new Bitmap(Width, Height);
        DrawToBitmap(bitmap, new Rectangle(0, 0, Width, Height));
        bitmap.Save(path, ImageFormat.Png);
    }

    private void Post(Action action)
    {
        if (!IsHandleCreated || IsDisposed) return;
        try { BeginInvoke(action); }
        catch (InvalidOperationException) { /* the window closed in the meantime */ }
    }

    private void Log(string message, LogKind kind = LogKind.Info, DateTime? occurredAt = null)
    {
        _connectionProgress?.ObserveBridge(message);
        var account = _account.Text.Trim();
        if (message.Contains($"'{account}' completed the handshake."))
        { _connectionProgress?.Set("Authentication", 100, "Login handshake accepted"); _connectionProgress?.Set("Client data exchange", 1, "Waiting for client data versions"); }
        if (message.Contains($"'{account}' sent CLIDAT_INTERROGATION_RESPONSE_EVENT"))
        { _connectionProgress?.Set("Client data exchange", 100, "Client data versions received"); _connectionProgress?.Set("Character list", 1, "Loading saved characters"); }
        if (message.Contains($"Sent '{account}'") && message.Contains("character(s)")) _connectionProgress?.Set("Character list", 100, "Character screen delivered to the game");
        if (kind == LogKind.Bad) _connectionProgress?.Fail(message);
        var at = occurredAt ?? DateTime.Now;
        if (kind == LogKind.Bad) ShowActivity(true);
        if (!_log.IsHandleCreated)
        {
            _pendingLog.Add((at, message, kind)); // preserve when it happened while Activity is hidden
            return;
        }
        if (_log.TextLength > 80_000)
        {
            _log.Select(0, 40_000);
            _log.SelectedText = "";
        }
        var color = kind switch
        {
            LogKind.Good => Palette.Gold, LogKind.Bad => Palette.Ember, LogKind.Dim => Palette.SilverDim, _ => Palette.Silver
        };
        _log.SelectionStart = _log.TextLength;
        _log.SelectionLength = 0;
        _log.SelectionColor = Palette.SilverDim;
        _log.AppendText($"{at:HH:mm:ss}  ");
        _log.SelectionColor = color;
        _log.AppendText(message + Environment.NewLine);
        _log.SelectionStart = _log.TextLength;
        _log.ScrollToCaret();
    }

    private void FlushPendingLog()
    {
        var pending = _pendingLog.ToArray();
        _pendingLog.Clear();
        foreach (var (at, text, kind) in pending) Log(text, kind, at);
    }
}
