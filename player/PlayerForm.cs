using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using MODAC2.Online;
using MODAC2.UI;
using MODAC2.WorldCraft;

namespace MODAC2.Player;

/// <summary>
/// MOD-AC2S Player: the program a player downloads (from www.mod-ac2.net) to play on Kingsland. No hosting, no host controls,
/// no world: it creates the player's account on the world (account name, password, PIN), keeps the sign-in sealed on this PC,
/// signs in over the encrypted connection to www.mod-ac2.net and starts the game pointed at its bridge.
/// </summary>
internal sealed class PlayerForm : Form
{
    private readonly PlayerVault _vault;
    private readonly Bridge _bridge = new();
    /// <summary>The world: Kingsland at www.mod-ac2.net (or, for the host's own tests, one on this PC).</summary>
    private readonly string _worldLink;
    private readonly Label _worldName = Value();
    /// <summary>GH+ AC2, the open edition: the host's world link, pasted.</summary>
    private readonly TextBox _link = Field();
    private string WorldLink => TunnelLink.OpenEdition ? _link.Text.Trim() : _worldLink;
    private readonly Panel _setup = new() { Dock = DockStyle.Fill, BackColor = Palette.Black, Padding = new Padding(24, 8, 24, 8) };
    private readonly Panel _play = new() { Dock = DockStyle.Fill, BackColor = Palette.Black, Padding = new Padding(24, 8, 24, 8) };
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 54, ForeColor = Palette.Silver, BackColor = Palette.Panel, Padding = new Padding(14, 8, 14, 6) };
    private readonly TextBox _log = new() { Dock = DockStyle.Bottom, Height = 0, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Palette.Ink, ForeColor = Palette.Silver, BorderStyle = BorderStyle.None };

    // Setting up.
    private readonly TextBox _account = Field(), _password = Field(secret: true), _password2 = Field(secret: true),
        _pin = Field(secret: true), _pin2 = Field(secret: true), _folder = Field();
    private readonly Label _setupTitle = Heading("Create your Kingsland account");
    private readonly Button _create = Primary("Create account and sign in");

    // Playing.
    private readonly Label _who = Value(), _world = Value(), _last = Value();
    private readonly TextBox _playPin = Field(secret: true);
    private readonly Button _go = Primary("Play");
    private Process? _game;
    // The connection's progress, over the play page inside this window (0.4.44: no separate window).
    private readonly ConnectionProgressView _connectionProgress = new() { Dock = DockStyle.Fill };
    private static readonly string[] ConnectionSteps = ["Client files", "Local PIN", "Encrypted connection", "Account authentication", "Game startup"];

    // Keeping up to date (Updater): a newer Player published at www.mod-ac2.net is downloaded at start, put in place once nothing
    // is going on (no sign-in under way, the game not running, nothing typed) and started in place of this one.
    private readonly bool _autoUpdate;
    private readonly int? _updatedFrom;
    private readonly string[] _restartArgs;
    private string? _staged;
    private Updater.Manifest? _published;
    private bool _applied, _restarting;
    private string UpdateFolder => Path.Combine(_vault.Folder, "updates");

    public PlayerForm(PlayerVault? vault = null, string? world = null, bool autoUpdate = false, int? updatedFrom = null, string[]? restartArgs = null)
    {
        _vault = vault ?? new PlayerVault();
        _bridge.Disconnected += reason =>
        {
            if (IsDisposed || Disposing || !IsHandleCreated) return;
            BeginInvoke(() =>
            {
                if (IsDisposed || Disposing) return;
                WindowState = FormWindowState.Normal;
                Say(reason + " Close the disconnected game, then press Play to sign in again.", bad: true);
            });
        };
        _autoUpdate = autoUpdate && Updater.Enabled;
        _updatedFrom = updatedFrom;
        _restartArgs = restartArgs ?? [];
        _worldLink = world is not null && PlayerVault.CheckLink(world, out _) is null ? world : TunnelLink.SiteLink;
        TunnelLink.TryParse(_worldLink, out var worldEndpoint, out _);
        _worldName.Text = worldEndpoint.IsLoopback ? $"A world on this PC ({worldEndpoint.Authority})" : $"Kingsland at {TunnelLink.SiteHost} · encrypted";
        if (TunnelLink.OpenEdition && world is not null) _link.Text = world.Trim();
        Text = $"{PlayerInfo.Name} — Version {VersionText}";
        BackColor = Palette.Black; ForeColor = Palette.Silver;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new Size(560, 750);
        FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch (Exception) { /* cosmetic */ }

        var header = new Panel { Dock = DockStyle.Top, Height = 118, BackColor = Palette.Ink };
        header.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            Crest.Draw(e.Graphics, new RectangleF(22, 12, 78, 94), detailed: true);
            using var title = new Font("Segoe UI Semibold", 19f);
            using var small = new Font("Segoe UI", 9.5f);
            using var gold = Palette.GoldBrush(new RectangleF(116, 16, 300, 34));
            e.Graphics.DrawString(PlayerInfo.Name, title, gold, 114, 14);
            using var silver = new SolidBrush(Palette.Silver);
            e.Graphics.DrawString($"Version {VersionText}", small, silver, 118, 54);
            e.Graphics.DrawString(PlayerInfo.Tagline, small, silver, 118, 76);
        };

        BuildSetup();
        BuildPlay();
        var logToggle = new LinkLabel { Text = "Details", Dock = DockStyle.Bottom, Height = 22, LinkColor = Palette.GoldDark, ActiveLinkColor = Palette.Gold, Padding = new Padding(14, 2, 0, 0), BackColor = Palette.Black };
        logToggle.LinkClicked += (_, _) => _log.Height = _log.Height == 0 ? 120 : 0;
        Controls.Add(_play); Controls.Add(_setup); Controls.Add(_log); Controls.Add(logToggle); Controls.Add(_status); Controls.Add(header);
        var moved = !TunnelLink.OpenEdition && _vault.Current is { } saved && !SameWorld(saved.World);
        ShowView(_vault.Current is { Sealed.Length: > 0 } && !moved ? View.Play : View.Setup);
        if (moved) Say($"Kingsland is now at {TunnelLink.SiteHost}: sign in once more with your password (your account is kept).");
        FormClosing += OnClosing;
        if (_autoUpdate || _updatedFrom is not null)
            Shown += async (_, _) =>
            {
                try { await KeepUpToDateAsync(); }
                catch (Exception ex) { Note($"The update check stopped: {ex.Message}", true); } // never more than a note: the Player carries on
            };
    }

    // ---------- keeping up to date ----------

    private async Task KeepUpToDateAsync()
    {
        if (!Updater.Enabled) return;
        if (_updatedFrom is { } previous)
        {
            Say($"{PlayerInfo.Name} updated itself to version {VersionText}, the newest published at {TunnelLink.SiteHost}.");
            await Task.Run(() =>
            {
                try { using var old = Process.GetProcessById(previous); old.WaitForExit(15000); }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { /* already gone */ }
            });
        }
        var work = UpdateFolder;
        await Task.Run(() => Updater.CleanUp(Updater.ProgramFolder, work));
        if (!_autoUpdate) return;

        Updater.Manifest? published;
        try { published = await Updater.FetchAsync(CancellationToken.None); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        { Note($"Could not ask {TunnelLink.SiteHost} for a newer Player ({ex.Message}); trying again at the next start.", true); return; }
        if (published is null) { Note($"{TunnelLink.SiteHost} gave no usable update information.", true); return; }
        if (!Updater.IsNewer(published, Updater.Current)) { Note($"This is the newest Player published at {TunnelLink.SiteHost} ({published.Text}).", false); return; }

        Say($"A newer Player is published at {TunnelLink.SiteHost}: version {published.Text}. Downloading it…");
        try { _staged = await Updater.DownloadAsync(published, work, CancellationToken.None); _published = published; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or InvalidDataException or UnauthorizedAccessException)
        { Say($"The newer Player could not be taken: {ex.Message}. This one carries on and tries again at the next start.", bad: true); return; }
        Note($"Version {published.Text} is downloaded and its SHA-256 and version are checked.", false);
        if (Busy) Say($"Version {published.Text} is ready: it is put in place as soon as you are not playing or signing in (or when you close this window).");
        while (Busy) await Task.Delay(1000);
        if (IsDisposed || _applied || !ApplyUpdate()) return;
        Restart();
    }

    /// <summary>Not to be interrupted: a sign-in under way, the game running through this window, or something typed.</summary>
    private bool Busy => _game is { HasExited: false } || !_go.Enabled || !_create.Enabled || _bridge.Running ||
                         _password.Text.Length > 0 || _password2.Text.Length > 0 || _pin.Text.Length > 0 || _pin2.Text.Length > 0 ||
                         _playPin.Text.Length > 0 || _setup.Visible && !_account.ReadOnly && _account.Text.Length > 0;

    /// <summary>The downloaded Player's files over this one's (all put back if any step fails).</summary>
    private bool ApplyUpdate()
    {
        if (_staged is null || _applied) return false;
        try
        {
            var files = Updater.Apply(_staged, Updater.ProgramFolder, UpdateFolder);
            _applied = true;
            Note($"Version {_published?.Text} is in place ({files} files).", false);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _staged = null;
            Say($"Version {_published?.Text} could not be put in this folder ({ex.Message}); download it from {TunnelLink.SiteHost} instead.", bad: true);
            return false;
        }
    }

    /// <summary>Starts the new version (in this window's state, with this one's arguments) and closes this one.</summary>
    private void Restart()
    {
        var start = new ProcessStartInfo(Path.Combine(Updater.ProgramFolder, Updater.ProgramFile))
        {
            UseShellExecute = true,
            WorkingDirectory = Updater.ProgramFolder,
            WindowStyle = WindowState == FormWindowState.Minimized ? ProcessWindowStyle.Minimized : ProcessWindowStyle.Normal,
            Arguments = string.Join(" ", _restartArgs.Concat(["--updated", Environment.ProcessId.ToString()]).Select(QuoteArgument)),
        };
        try { Process.Start(start)?.Dispose(); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Say($"Updated to version {_published?.Text}: start {PlayerInfo.Name} again to use it ({ex.Message}).", bad: true);
            return;
        }
        _restarting = true;
        Close();
    }

    /// <summary>One argument for a Windows command line (the rules CommandLineToArgvW reads them by).</summary>
    private static string QuoteArgument(string argument)
    {
        if (argument.Length > 0 && argument.IndexOfAny([' ', '\t', '\n', '\v', '"']) < 0) return argument;
        var quoted = new System.Text.StringBuilder("\"");
        for (var i = 0; i < argument.Length; i++)
        {
            var slashes = 0;
            while (i < argument.Length && argument[i] == '\\') { slashes++; i++; }
            if (i == argument.Length) { quoted.Append('\\', slashes * 2); break; }
            if (argument[i] == '"') quoted.Append('\\', slashes * 2 + 1).Append('"');
            else quoted.Append('\\', slashes).Append(argument[i]);
        }
        return quoted.Append('"').ToString();
    }

    /// <summary>Whether a saved sign-in's world (its host name) is this program's world.</summary>
    private bool SameWorld(string savedHost) =>
        TunnelLink.TryParse(_worldLink, out var endpoint, out _) && endpoint.Host.Equals(savedHost, StringComparison.OrdinalIgnoreCase);

    private enum View { Setup, Play }

    private static string VersionText
    {
        get
        {
            var informational = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0";
            var parts = informational.Split("+build.");
            return parts.Length == 2 ? $"{parts[0]} and BUILD {parts[1]}" : informational;
        }
    }

    // ---------- the two views ----------

    private void BuildSetup()
    {
        var table = Grid();
        table.Controls.Add(_setupTitle, 0, 0); table.SetColumnSpan(_setupTitle, 2);
        if (TunnelLink.OpenEdition) Row(table, "World link from your host (wss://…)", _link, 1, span: true);
        else Row(table, "World", _worldName, 1, span: true);
        Row(table, "Account name", _account, 3, span: true);
        Row(table, "Password (8+ letters and digits)", _password, 5);
        Row(table, "Repeat password", _password2, 5, column: 1);
        Row(table, "PIN for this PC (4-8 digits)", _pin, 7);
        Row(table, "Repeat PIN", _pin2, 7, column: 1);
        Row(table, "Asheron's Call 2 folder", _folder, 9);
        var browse = Plain("Choose…");
        browse.Click += (_, _) => { if (ChooseFolder(_folder.Text) is { } chosen) _folder.Text = chosen; };
        table.Controls.Add(browse, 1, 10);
        table.Controls.Add(_create, 0, 11); table.SetColumnSpan(_create, 2);
        var note = Hint("A new account name is created on the world at its first sign-in; an existing one signs in with its password. " +
                        "The password never leaves this PC: the world checks a proof made from it. The PIN unlocks the sign-in saved here " +
                        "(sealed for your Windows account). " + (TunnelLink.OpenEdition
                            ? "Only encrypted worlds (wss://) are joined."
                            : $"The Player joins only Kingsland at {TunnelLink.SiteHost}, over an encrypted connection."));
        table.Controls.Add(note, 0, 12); table.SetColumnSpan(note, 2);
        _create.Click += async (_, _) => await CreateAsync();
        _folder.Text = GameClient.Find();
        _setup.Controls.Add(table);
    }

    private void BuildPlay()
    {
        var table = Grid();
        var heading = Heading("Welcome back");
        table.Controls.Add(heading, 0, 0); table.SetColumnSpan(heading, 2);
        Pair(table, "Account", _who, 1);
        Pair(table, "World", _world, 2);
        Pair(table, "Last played", _last, 3);
        Row(table, "PIN", _playPin, 4);
        table.Controls.Add(_go, 0, 6); table.SetColumnSpan(_go, 2);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, BackColor = Palette.Black, Margin = new Padding(0, 14, 0, 0) };
        var changePin = Plain("Change PIN"); var folder = Plain("Game folder…"); var forget = Plain("Sign out of this PC");
        buttons.Controls.AddRange([changePin, folder, forget]);
        table.Controls.Add(buttons, 0, 7); table.SetColumnSpan(buttons, 2);
        var note = Hint("The game connects to the world through this window: keep it open while you play (it can stay minimised).");
        table.Controls.Add(note, 0, 8); table.SetColumnSpan(note, 2);
        _go.Click += async (_, _) => await PlayAsync();
        _playPin.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await PlayAsync(); } };
        changePin.Click += (_, _) => ChangePin();
        folder.Click += (_, _) =>
        {
            if (ChooseFolder(_vault.Current?.GameFolder ?? "") is not { } chosen) return;
            if (GameClient.Check(chosen) is { } problem) { Say(problem, bad: true); return; }
            _vault.SetGameFolder(chosen); Say("Game folder saved.");
        };
        forget.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "Forget the saved sign-in on this PC? Your account and characters stay on the world.", "Sign out of this PC",
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            _bridge.Stop(); _vault.Forget(); ShowView(View.Setup); Say("Signed out of this PC.");
        };
        _play.Controls.Add(table);
        // Over the play page while connecting, hidden otherwise; the page's own fields are out of reach meanwhile (no Enter
        // in a covered PIN box), and come back with Close or when the game has started.
        _play.Controls.Add(_connectionProgress);
        _connectionProgress.BringToFront();
        _connectionProgress.VisibleChanged += (_, _) => table.Visible = !_connectionProgress.Visible;
    }

    /// <summary>For the layout check (<c>--snapshot FILE.png [DATA] --connecting</c>): a sign-in under way, as Play shows it.</summary>
    internal void ShowConnectingSample()
    {
        ShowView(View.Play);
        _connectionProgress.Start(ConnectionSteps);
        _connectionProgress.Set("Client files", 100, "The installed game's own files");
        _connectionProgress.Set("Local PIN", 100, "Saved sign-in unlocked");
        _connectionProgress.Set("Encrypted connection", 100, "Encrypted world connection established");
        _connectionProgress.Set("Account authentication", 40, "Account challenge received");
    }

    private void ShowView(View view)
    {
        var profile = _vault.Current;
        var reseal = view == View.Setup && profile is not null;
        _setupTitle.Text = reseal ? "Set up the sign-in again" : TunnelLink.OpenEdition ? "Create your account" : "Create your Kingsland account";
        _create.Text = reseal ? "Sign in and save" : "Create account and sign in";
        _account.ReadOnly = reseal;
        if (reseal) { _account.Text = profile!.Account; _folder.Text = profile.GameFolder; }
        _setup.Visible = view == View.Setup; _play.Visible = view == View.Play;
        if (view == View.Play && profile is not null)
        {
            _who.Text = profile.Account;
            var local = Uri.CheckHostName(profile.World) is UriHostNameType.IPv4 && profile.World.StartsWith("127.") || profile.World == "localhost";
            _world.Text = $"{profile.World} · {(local ? "this PC" : "encrypted (TLS)")}";
            _last.Text = profile.LastPlayed is { } when ? when.ToLocalTime().ToString("d MMM yyyy, HH:mm") : "not yet";
            _playPin.Text = ""; ActiveControl = _playPin;
        }
        else if (TunnelLink.OpenEdition) ActiveControl = reseal || _link.Text.Length == 0 ? _link : _account;
        else ActiveControl = reseal ? _password : _account;
    }

    // ---------- what the buttons do ----------

    private async Task CreateAsync()
    {
        var reseal = _vault.Current is not null;
        var account = _account.Text.Trim(); var link = WorldLink;
        var problem = PlayerVault.CheckLink(link, out _) ?? PlayerVault.CheckAccount(account) ?? PlayerVault.CheckPassword(_password.Text, account) ??
                      (_password.Text != _password2.Text ? "The two passwords differ." : null) ?? PlayerVault.CheckPin(_pin.Text) ??
                      (_pin.Text != _pin2.Text ? "The two PINs differ." : null) ?? GameClient.Check(_folder.Text.Trim());
        if (problem is not null) { Say(problem, bad: true); return; }
        _create.Enabled = false; Say("Signing in to the world…");
        try
        {
            // The first sign-in creates the account on the world (or proves an existing one); only then is it saved here.
            var failure = await _bridge.ConnectAsync(new PlayerVault.Secret(_password.Text, link), account, 9010, Note, CancellationToken.None);
            _bridge.Stop();
            if (failure is not null) { Say(failure, bad: true); return; }
            if (reseal) _vault.Reseal(_password.Text, _pin.Text, link);
            else _vault.Create(account, _password.Text, _pin.Text, link, _folder.Text.Trim());
            _password.Text = _password2.Text = _pin.Text = _pin2.Text = "";
            ShowView(View.Play);
            Say($"Signed in as {account}. Your account is ready on the world; enter your PIN and press Play.");
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or System.Security.Cryptography.CryptographicException)
        { Say(ex.Message, bad: true); }
        finally { _create.Enabled = true; }
    }

    private async Task PlayAsync()
    {
        if (!_go.Enabled || _vault.Current is not { } profile) return;
        if (_game is { HasExited: false }) { Say("The game is already running."); return; }
        // What the player fixes on the play page itself (the game folder, the PIN) is said in the status line, and the
        // progress does not cover that page: it shows only once the sign-in is under way.
        if (GameClient.Check(profile.GameFolder) is { } missing) { Say(missing + " Use Game folder… below.", bad: true); return; }
        PlayerVault.Secret secret;
        try { secret = _vault.Unlock(_playPin.Text); }
        catch (Exception ex) when (ex is PlayerVault.WrongPinException or PlayerVault.LockedException)
        {
            _playPin.Text = "";
            Say(ex.Message, bad: true);
            if (_vault.Current is { Sealed.Length: 0 }) ShowView(View.Setup);
            return;
        }
        _playPin.Text = "";
        _go.Enabled = false; // one sign-in at a time, until it fails or the game has closed
        try
        {
            _connectionProgress.Start(ConnectionSteps);
            _connectionProgress.Set("Client files", 1, "Checking native client data");
            // The archive check only looks at a generated Remastery copy, and only warns: it refuses the installed game's own,
            // unchanged files (0.4.39), so it must never stop a player from playing.
            if (!File.Exists(Path.Combine(profile.GameFolder, "remaster-grade1.json")))
                _connectionProgress.Set("Client files", 100, "The installed game's own files");
            else
                try { await Task.Run(() => ClientArchiveCheck.Verify(profile.GameFolder, (percent, detail) => _connectionProgress.Set("Client files", percent, detail))); }
                catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
                {
                    Say($"The Remastery copy's file check found something to look at ({ex.Message}). Starting anyway.", bad: true);
                    _connectionProgress.Set("Client files", 100, "Checked (see the message below)");
                }
            _connectionProgress.Set("Local PIN", 100, "Saved sign-in unlocked");
            _connectionProgress.Set("Encrypted connection", 1, "Connecting to the world");
            Say($"Signing in to {profile.World} as {profile.Account}…");
            if (await _bridge.ConnectAsync(secret, profile.Account, 9010, Note, CancellationToken.None) is { } failure)
            { _connectionProgress.Fail(failure + " Close this to try again."); Say(failure, bad: true); return; }
            _connectionProgress.Set("Encrypted connection", 100, "World bridge ready");
            _connectionProgress.Set("Account authentication", 100, "Sign-in accepted by the world");
            _connectionProgress.Set("Game startup", 1, "Starting the client process");
            _game = GameClient.Start(profile.GameFolder, _bridge.Port, profile.Account);
            _connectionProgress.Set("Game startup", 100, "Game process started");
            _game.EnableRaisingEvents = true;
            _game.Exited += (_, _) => BeginInvoke(() =>
            {
                _bridge.Stop(); _go.Enabled = true;
                Say("The game has closed; you are signed out of the world.");
            });
            _vault.Played();
            Say("Signed in. The game is starting (if it shows its Configuration window first, press OK). Keep this window open while you play.");
            WindowState = FormWindowState.Minimized;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            _bridge.Stop();
            _connectionProgress.Fail(ex.Message + " Close this to try again.");
            Say("Could not start the game: " + ex.Message, bad: true);
        }
        finally { if (_game is not { HasExited: false }) _go.Enabled = true; }
    }

    private void ChangePin()
    {
        using var dialog = new Form
        {
            Text = "Change PIN", FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(380, 250), BackColor = Palette.Black, ForeColor = Palette.Silver, Font = Font
        };
        var table = Grid();
        TextBox old = Field(secret: true), fresh = Field(secret: true), again = Field(secret: true);
        Row(table, "Current PIN", old, 0); Row(table, "New PIN (4-8 digits)", fresh, 2); Row(table, "Repeat the new PIN", again, 4);
        var ok = Primary("Change"); table.Controls.Add(ok, 0, 6); table.SetColumnSpan(ok, 2);
        dialog.Controls.Add(table);
        ok.Click += (_, _) =>
        {
            if (fresh.Text != again.Text) { MessageBox.Show(dialog, "The two new PINs differ."); return; }
            try { _vault.ChangePin(old.Text, fresh.Text); dialog.DialogResult = DialogResult.OK; }
            catch (Exception ex) when (ex is ArgumentException or PlayerVault.WrongPinException or PlayerVault.LockedException)
            { MessageBox.Show(dialog, ex.Message); }
        };
        if (dialog.ShowDialog(this) == DialogResult.OK) Say("PIN changed.");
        else if (_vault.Current is { Sealed.Length: 0 }) ShowView(View.Setup);
    }

    private void OnClosing(object? sender, FormClosingEventArgs e)
    {
        if (!_restarting && _game is { HasExited: false } &&
            MessageBox.Show(this, "The game is still connected through this window. Close it and disconnect?", PlayerInfo.Name,
                MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) { e.Cancel = true; return; }
        _bridge.Stop();
        // A downloaded update not yet in place goes in now: the next start is the new version.
        if (!_restarting && _staged is not null && !_applied) ApplyUpdate();
    }

    // ---------- messages ----------

    private void Say(string text, bool bad = false)
    {
        _status.Text = text;
        _status.ForeColor = bad ? Color.FromArgb(235, 120, 110) : Palette.SilverBright;
        Note(text, bad);
    }

    /// <summary>A line for the Details box (also from the bridge's thread).</summary>
    private void Note(string text, bool warning)
    {
        if (IsDisposed || Disposing) return;
        if (InvokeRequired) { BeginInvoke(() => Note(text, warning)); return; }
        _connectionProgress?.ObserveBridge(text);
        _log.AppendText($"{DateTime.Now:HH:mm:ss} {(warning ? "! " : "")}{text}{Environment.NewLine}");
    }

    private string? ChooseFolder(string start)
    {
        using var dialog = new FolderBrowserDialog { Description = "The folder Asheron's Call 2 is installed in", SelectedPath = Directory.Exists(start) ? start : "" };
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.SelectedPath : null;
    }

    // ---------- the look ----------

    private static TableLayoutPanel Grid()
    {
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, BackColor = Palette.Black };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        return table;
    }

    private static void Row(TableLayoutPanel table, string label, Control field, int row, int column = 0, bool span = false)
    {
        var caption = new Label { Text = label, ForeColor = Palette.Gold, AutoSize = true, Margin = new Padding(3, 10, 3, 2) };
        table.Controls.Add(caption, column, row); table.Controls.Add(field, column, row + 1);
        if (span) { table.SetColumnSpan(caption, 2); table.SetColumnSpan(field, 2); }
    }

    private static void Pair(TableLayoutPanel table, string label, Label value, int row)
    {
        table.Controls.Add(new Label { Text = label, ForeColor = Palette.Gold, AutoSize = true, Margin = new Padding(3, 8, 3, 2) }, 0, row);
        table.Controls.Add(value, 1, row);
    }

    private static TextBox Field(bool secret = false) => new()
    {
        Dock = DockStyle.Fill, BackColor = Palette.Field, ForeColor = Palette.SilverBright, BorderStyle = BorderStyle.FixedSingle,
        UseSystemPasswordChar = secret, Margin = new Padding(3, 0, 8, 2)
    };

    private static Label Heading(string text) => new()
    {
        Text = text, ForeColor = Palette.GoldLight, AutoSize = true, Font = new Font("Segoe UI Semibold", 13f), Margin = new Padding(3, 6, 3, 6)
    };

    private static Label Value() => new() { ForeColor = Palette.SilverBright, AutoSize = true, Margin = new Padding(3, 8, 3, 2) };

    private static Label Hint(string text) => new()
    {
        Text = text, ForeColor = Palette.Silver, AutoSize = true, MaximumSize = new Size(500, 0), Margin = new Padding(3, 14, 3, 3)
    };

    private static Button Primary(string text) => new()
    {
        Text = text, Height = 40, Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat, BackColor = Palette.GoldDark, ForeColor = Palette.Black,
        Font = new Font("Segoe UI Semibold", 11f), Margin = new Padding(3, 18, 8, 3), FlatAppearance = { BorderColor = Palette.Gold }
    };

    private static Button Plain(string text) => new()
    {
        Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = Palette.Panel, ForeColor = Palette.Silver,
        Margin = new Padding(3, 4, 8, 3), FlatAppearance = { BorderColor = Palette.Line }
    };
}
