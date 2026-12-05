using System.Diagnostics;
using System.Runtime.InteropServices;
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
internal sealed partial class PlayerForm : Form
{
    private readonly PlayerVault _vault;
    private readonly Bridge _bridge = new();
    /// <summary>The world: Kingsland at www.mod-ac2.net (or, for the host's own tests, one on this PC).</summary>
    private readonly string _worldLink;
    private readonly Label _worldName = Value();
    /// <summary>GH+ AC2, the open edition: the host's world link, pasted.</summary>
    private readonly TextBox _link = Field();
    private string WorldLink => TunnelLink.OpenEdition ? _link.Text.Trim() : _worldLink;
    private readonly Panel _setup = new BackdropPanel { Dock = DockStyle.Fill, BackColor = Palette.Black, Padding = new Padding(24, 8, 24, 8) };
    private readonly Panel _play = new BackdropPanel { Dock = DockStyle.Fill, BackColor = Palette.Black, Padding = new Padding(24, 8, 24, 8) };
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
    // Remastery off, or a grade (4 December 2026, your "add disable remastery and enable remastery grade 1 to 10"): kept in the copy
    // (ui\GamePreferences.cs ChoiceFile), applied at Play (Grade7.ApplyChoiceAsync).
    private readonly ComboBox _remastery = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private bool _remasteryFilling;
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
    /// <summary>The Update button (0.4.88), top right of the window on both pages: the start-up check's work done when the player asks for it.</summary>
    private readonly Button _update = Plain("Update");
    /// <summary>The start-up check is asking the site or downloading (so the button waits), or the button's own update is under way.</summary>
    private bool _checking, _updating;
    private readonly bool _pressUpdate;
    private string UpdateFolder => Path.Combine(_vault.Folder, "updates");

    // Remastery Grade 7 (0.4.90, Grade7.cs): the copy is made from the player's own installed game, with the graphics layer pack from the site.
    private readonly Button _grade7Setup = Plain("Get Grade 10…"), _grade7Play = Plain("Get Grade 10…");
    private bool _building, _closeAfterBuild;
    private CancellationTokenSource? _buildCancel;
    private string _buildNote = "";
    private readonly string? _pressGrade7, _grade7Output;
    /// <summary>Show the "What's new" window of the patches this PC has not seen (PatchNotes.cs): on a player's own start, never in the tests.</summary>
    private readonly bool _showPatchNotes;

    public PlayerForm(PlayerVault? vault = null, string? world = null, bool autoUpdate = false, int? updatedFrom = null, string[]? restartArgs = null, bool pressUpdate = false,
        string? pressGrade7 = null, string? grade7Output = null, bool showPatchNotes = false)
    {
        _showPatchNotes = showPatchNotes;
        _pressUpdate = pressUpdate && Updater.Enabled; // --press-update: the tests press the Update button once the window is shown
        _pressGrade7 = Grade7.Enabled && !string.IsNullOrEmpty(pressGrade7) ? pressGrade7 : null; // --press-grade7 SOURCE: likewise the Grade 7 button
        _grade7Output = string.IsNullOrEmpty(grade7Output) ? null : grade7Output;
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
        _worldName.Text = _worldBase = worldEndpoint.IsLoopback ? $"A world on this PC ({worldEndpoint.Authority})" : $"Kingsland at {TunnelLink.SiteHost} · encrypted";
        // How many players are in (OnlineStatus.cs): asked of the site at start and each minute, for Kingsland itself (not for a world on this PC, which the tests use).
        if (!TunnelLink.OpenEdition && worldEndpoint.Host.Equals(TunnelLink.SiteHost, StringComparison.OrdinalIgnoreCase))
        {
            _worldName.Text += " · " + _worldStatus;
            _onlineTimer.Tick += async (_, _) => await RefreshOnlineAsync();
            Shown += async (_, _) => { await RefreshOnlineAsync(); _onlineTimer.Start(); };
            FormClosed += (_, _) => _onlineTimer.Dispose();
        }
        if (TunnelLink.OpenEdition && world is not null) _link.Text = world.Trim();
        Text = $"{PlayerInfo.Name} — Version {VersionText}";
        BackColor = Palette.Black; ForeColor = Palette.Silver;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new Size(560, 750);
        FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch (Exception) { /* cosmetic */ }

        var header = new Panel { Dock = DockStyle.Top, Height = 122, BackColor = Palette.Ink };
        header.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            // Kingsland background art (Art\header.jpg): a player raising a glowing staff into golden sunbeams, framed in the
            // open header zone between the title and the right-side controls, fading smoothly into dark ink behind text.
            if (HeaderArt is { } art)
            {
                var area = new Rectangle(header.Width - 310, 0, 310, header.Height);
                var source = new RectangleF(art.Width * 0.34f, art.Height * 0.03f, art.Width * 0.62f, art.Height * 0.49f);
                e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                e.Graphics.DrawImage(art, area, source, GraphicsUnit.Pixel);
                using var leftFade = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(area.Left - 1, 0, 140, header.Height), Palette.Ink, Color.FromArgb(0, Palette.Ink), 0f);
                e.Graphics.FillRectangle(leftFade, new Rectangle(area.Left - 1, 0, 140, header.Height));
                using var bottomFade = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(area.Left - 1, 64, 195, header.Height - 64), Color.FromArgb(0, Palette.Ink), Color.FromArgb(195, Palette.Ink), 90f);
                e.Graphics.FillRectangle(bottomFade, new Rectangle(area.Left - 1, 64, 195, header.Height - 64));
                using var rightVeil = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(header.Width - 145, 0, 146, header.Height), Color.FromArgb(0, Palette.Ink), Color.FromArgb(95, Palette.Ink), 0f);
                e.Graphics.FillRectangle(rightVeil, new Rectangle(header.Width - 145, 0, 146, header.Height));
            }
            Crest.DrawInsignia(e.Graphics, new RectangleF(22, 12, 78, 94), detailed: true); // the MOD-AC2 insignia (0.4.59), as the icon
            using var title = new Font("Segoe UI Semibold", 19f);
            using var small = new Font("Segoe UI", 9.5f);
            using var gold = Palette.GoldBrush(new RectangleF(116, 16, 300, 34));
            e.Graphics.DrawString(PlayerInfo.Name, title, gold, 114, 14);
            using var silver = new SolidBrush(Palette.Silver);
            e.Graphics.DrawString($"Version {VersionText}", small, silver, 118, 52);
            e.Graphics.DrawString(PlayerInfo.Tagline, small, silver, new RectangleF(118, 72, 235, 42));
        };
        // The Update button (0.4.88): asks www.mod-ac2.net for a newer Player now (the start-up check does it by itself at each start), downloads it, checks it, puts it in place
        // and starts it; says plainly when this is the newest, or why it cannot (the game running, the site not answering). Not in the open edition, which does not update from the site.
        _update.AutoSize = false; _update.Size = new Size(110, 30); _update.Location = new Point(ClientSize.Width - 24 - 110, 10);
        _update.Margin = new Padding(0); _update.Visible = Updater.Enabled; // (no Anchor: the window has a fixed size, and a right anchor is measured against the panel's width before it is docked)
        var headerTips = new ToolTip();
        Disposed += (_, _) => headerTips.Dispose();
        headerTips.SetToolTip(_update, $"Ask {TunnelLink.SiteHost} for a newer Player and update now");
        _update.Click += async (_, _) => await UpdateNowAsync();
        header.Controls.Add(_update);
        // The Messenger button (0.4.94, MessengerForm.cs), under the Update button: friends and messages, before the game is started and while it is played.
        _messengerButton.AutoSize = false; _messengerButton.Size = new Size(110, 30); _messengerButton.Location = new Point(ClientSize.Width - 24 - 110, 46); _messengerButton.Margin = new Padding(0);
        _messengerButton.Click += async (_, _) => await OpenMessengerAsync();
        headerTips.SetToolTip(_messengerButton, TunnelLink.OpenEdition ? "Open your friends list and messages" : MessengerForm.GameMasterHelp);
        header.Controls.Add(_messengerButton);
        var directServers = Plain("Direct Servers…");
        directServers.AutoSize = false; directServers.Size = new Size(110, 30);
        directServers.Location = new Point(ClientSize.Width - 24 - directServers.Width, 82);
        directServers.Margin = new Padding(0);
        directServers.Click += (_, _) => OpenDirectServers();
        header.Controls.Add(directServers);

        BuildSetup();
        BuildPlay();
        var logToggle = new LinkLabel { Text = "Details", Dock = DockStyle.Bottom, Height = 22, LinkColor = Palette.GoldDark, ActiveLinkColor = Palette.Gold, Padding = new Padding(14, 2, 0, 0), BackColor = Palette.Black };
        logToggle.LinkClicked += (_, _) => _log.Height = _log.Height == 0 ? 120 : 0;
        Controls.Add(_play); Controls.Add(_setup); Controls.Add(_log); Controls.Add(logToggle); Controls.Add(_status); Controls.Add(header);
        var moved = !TunnelLink.OpenEdition && _vault.Current is { } saved && !SameWorld(saved.World);
        ShowView(_vault.Current is { Sealed.Length: > 0 } && !moved ? View.Play : View.Setup);
        if (moved) Say($"Kingsland is now at {TunnelLink.SiteHost}: sign in once more with your password (your account is kept).");
        FormClosing += OnClosing;
        // An Xbox controller plays the game while its window is in front (0.4.70, ui/ControllerBridge.cs).
        Shown += (_, _) =>
        {
            var controller = new MODAC2.UI.ControllerBridge();
            controller.Changed += message => { if (IsHandleCreated && !IsDisposed) BeginInvoke(() => Note(message, false)); };
            FormClosed += (_, _) => controller.Dispose();
        };
        if (_autoUpdate || _updatedFrom is not null)
            Shown += async (_, _) =>
            {
                try { await KeepUpToDateAsync(); }
                catch (Exception ex) { Note($"The update check stopped: {ex.Message}", true); } // never more than a note: the Player carries on
                ShowPatchNotes(); // (after the check: a Player that updated itself and restarted shows its notes, once, in the new one)
            };
        else if (_showPatchNotes)
            Shown += (_, _) => BeginInvoke(ShowPatchNotes);
        if (_pressUpdate)
            Shown += async (_, _) =>
            {
                try { await UpdateNowAsync(); }
                catch (Exception ex) { Note($"The update stopped: {ex.Message}", true); }
            };
        if (_pressGrade7 is not null)
            Shown += async (_, _) =>
            {
                try { await GetGrade7Async(_pressGrade7, _grade7Output, ask: false); }
                catch (Exception ex) { Note($"The Grade 10 build stopped: {ex.Message}", true); }
            };
    }

    // ---------- Remastery Grade 7 ----------

    /// <summary>
    /// The Get Grade 7 button (0.4.90): makes Remastery Grade 7 from the player's own installed game (<see cref="Grade7.BuildAsync"/>: the game is not changed, the copy is made beside it at
    /// <see cref="Grade7.DefaultFolder"/>, with the graphics layer pack from the site) and takes the copy as this Player's game folder. Nothing of the game is downloaded: the site has only the
    /// layer. A finished copy already at that place is taken as it is. Never while another one is being made.
    /// </summary>
    internal async Task GetGrade7Async(string? sourceFolder = null, string? output = null, bool ask = true)
    {
        if (!Grade7.Enabled) { Say("This edition does not make Grade 10 copies from the site.", bad: true); return; }
        if (_building || _restarting) return;
        var current = (sourceFolder ?? (_setup.Visible ? _folder.Text : _vault.Current?.GameFolder ?? "")).Trim();
        var target = output ?? (Grade7.IsFinished(current) ? current : Grade7.DefaultFolder);
        var finished = Grade7.IsFinished(target);
        // The installed game to make it from: the folder shown, else the usual one.
        var source = new[] { current, GameClient.Find() }.FirstOrDefault(candidate => candidate.Length > 0 && Grade7.CheckSource(candidate) is null);
        if (source is null && !finished)
        {
            var why = current.Length > 0 ? Grade7.CheckSource(current) : "Choose the folder Asheron's Call 2 is installed in.";
            Say($"{why} Use Choose… (or Game folder…) for the game's own folder, then press Get Grade 10 again.", bad: true);
            return;
        }
        if (ask && !finished)
        {
            var gb = Grade7.CopyBytes(source!) / (1024.0 * 1024 * 1024);
            if (MessageBox.Show(this, $"Remastery Grade 10 makes a separate copy of your game at\n{target}\n(about {gb:0.0} GB) with sharper textures, better lighting, rounder models, grass and flowers on the ground and the graphics layer. " +
                    $"Your installed game is not changed.\n\nThe Player downloads a small graphics layer from {TunnelLink.SiteHost} (the game itself is never downloaded). It takes several minutes. Make it now?",
                    "Get Grade 10", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        }
        _building = true; _buildCancel = new CancellationTokenSource();
        _grade7Setup.Enabled = _grade7Play.Enabled = _update.Enabled = false; UseWaitCursor = true;
        var clock = Stopwatch.StartNew(); _buildNote = "Starting…";
        using var timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += (_, _) => { _status.ForeColor = Palette.SilverBright; _status.Text = $"{_buildNote} ({clock.Elapsed:m\\:ss})"; };
        timer.Start();
        try
        {
            var outcome = await Grade7.BuildAsync(source ?? "", target, Path.Combine(_vault.Folder, "grade7"), line =>
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke(() => { _buildNote = line; Note(line, line.StartsWith('!')); });
            }, _buildCancel.Token);
            _folder.Text = outcome.Folder;
            if (_vault.Current is not null) _vault.SetGameFolder(outcome.Folder);
            Say((outcome.Warnings.Count == 0 ? $"The Player is using the Remastery Grade 10 copy at {outcome.Folder}. " : $"The Player is using the Remastery copy at {outcome.Folder}. ") +
                (outcome.Warnings.Count > 0 ? $"Not added: {string.Join("; ", outcome.Warnings)}. " : "") + (_setup.Visible ? "Create your account, then Play." : "Enter your PIN and press Play."),
                bad: outcome.Warnings.Count > 0);
        }
        catch (Grade7Exception ex) { Say(ex.Message, bad: true); }
        catch (OperationCanceledException) { Say("The Grade 10 build was stopped; nothing of it was kept."); }
        finally
        {
            timer.Stop(); _building = false; _buildCancel?.Dispose(); _buildCancel = null;
            if (!IsDisposed)
            {
                UseWaitCursor = false; _grade7Setup.Enabled = _grade7Play.Enabled = _update.Enabled = true;
                if (_closeAfterBuild) BeginInvoke(Close);
            }
        }
    }

    /// <summary>The header's picture (Art\header.jpg, embedded); null when it cannot be read.</summary>
    private static readonly Image? HeaderArt = LoadHeaderArt();

    private static Image? LoadHeaderArt()
    {
        try
        {
            using var stream = typeof(PlayerForm).Assembly.GetManifestResourceStream("header.jpg");
            if (stream is null) return null;
            using var loaded = Image.FromStream(stream);
            return new Bitmap(loaded); // (a copy: the stream goes)
        }
        catch (Exception ex) when (ex is ArgumentException or ExternalException or IOException) { return null; }
    }

    // ---------- the messenger ----------

    private readonly Button _messengerButton = Plain("Messenger");
    private MessengerForm? _messenger;

    /// <summary>Opens the Messenger window (once: a second press brings it forward). It needs the account's password, so the PIN is asked for unless it is typed on the play page already.</summary>
    private async Task OpenMessengerAsync()
    {
        if (_messenger is { IsDisposed: false } open)
        {
            if (open.WindowState == FormWindowState.Minimized) open.WindowState = FormWindowState.Normal;
            open.Activate();
            return;
        }
        if (_vault.Current is not { Sealed.Length: > 0 } profile) { Say("Create your account first: the Messenger is for the account you play with.", bad: true); return; }
        var pin = _playPin.Text.Length > 0 ? _playPin.Text : AskPin();
        if (string.IsNullOrEmpty(pin)) return;
        PlayerVault.Secret secret;
        try { secret = await Task.Run(() => _vault.Unlock(pin)); }
        catch (Exception ex) when (ex is PlayerVault.WrongPinException or PlayerVault.LockedException) { Say(ex.Message, bad: true); return; }
        _playPin.Text = "";
        var window = new MessengerForm(secret, profile.Account, _vault.Folder);
        window.NewMessage += (from, text) => Note($"Messenger: {from}: {(text.Length > 80 ? text[..80] + "…" : text)}", false);
        window.FormClosed += (_, _) => _messenger = null;
        _messenger = window;
        window.Show();
    }

    private string? AskPin()
    {
        using var ask = new Form
        {
            Text = "Messenger", FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(360, 124), BackColor = Palette.Black, ForeColor = Palette.Silver, Font = Font
        };
        var label = new Label { Text = "Your PIN opens the saved sign-in for the Messenger:", AutoSize = false, Location = new Point(14, 12), Size = new Size(332, 24) };
        var box = new TextBox { Location = new Point(14, 42), Size = new Size(332, 26), UseSystemPasswordChar = true, BackColor = Palette.Field, ForeColor = Palette.SilverBright, BorderStyle = BorderStyle.FixedSingle, MaxLength = 16 };
        var ok = new Button { Text = "Open", DialogResult = DialogResult.OK, Location = new Point(156, 82), Size = new Size(90, 30), FlatStyle = FlatStyle.Flat, BackColor = Palette.GoldDark, ForeColor = Palette.Black };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(256, 82), Size = new Size(90, 30), FlatStyle = FlatStyle.Flat, BackColor = Palette.Panel, ForeColor = Palette.Silver };
        ask.Controls.AddRange([label, box, ok, cancel]);
        ask.AcceptButton = ok; ask.CancelButton = cancel;
        return ask.ShowDialog(this) == DialogResult.OK ? box.Text : null;
    }

    // ---------- players online ----------

    private readonly System.Windows.Forms.Timer _onlineTimer = new() { Interval = 60000 };
    private string _worldBase = "";
    private string _worldStatus = "Checking status…";

    private async Task RefreshOnlineAsync()
    {
        if (IsDisposed || Disposing) return;
        var status = await OnlineStatus.FetchAsync(TunnelLink.SiteHost, CancellationToken.None);
        if (IsDisposed || Disposing) return;
        var worldStatus = OnlineStatus.Describe(status);
        if (worldStatus == _worldStatus) return;
        _worldStatus = worldStatus;
        _worldName.Text = _worldBase + " · " + _worldStatus;
        if (_vault.Current is { } profile) UpdateSavedWorldLabel(profile.World);
    }

    private void UpdateSavedWorldLabel(string host)
    {
        var local = Uri.CheckHostName(host) is UriHostNameType.IPv4 && host.StartsWith("127.", StringComparison.Ordinal) ||
            host.Equals("localhost", StringComparison.OrdinalIgnoreCase);
        var status = !TunnelLink.OpenEdition && host.Equals(TunnelLink.SiteHost, StringComparison.OrdinalIgnoreCase)
            ? "\n" + _worldStatus : "";
        _world.Text = $"{host} · {(local ? "this PC" : "encrypted (TLS)")}{status}";
    }

    // ---------- the patch notes ----------

    /// <summary>
    /// The window of the patches this PC has not been shown yet (PatchNotes.cs), once, when a new version first runs; what it showed is logged in patch-log.txt in the data folder.
    /// Not while an update is about to restart the Player, and never in the tests (they start the Player with --data).
    /// </summary>
    private void ShowPatchNotes()
    {
        if (!_showPatchNotes || _restarting || _applied || IsDisposed || Disposing || !IsHandleCreated) return;
        try
        {
            var running = Updater.Current;
            var seen = PatchNotes.LastSeen(_vault.Folder);
            var pending = PatchNotes.Pending(PatchNotes.Load(Updater.ProgramFolder), seen, running);
            if (pending.Count == 0) return;
            var log = PatchNotes.Record(_vault.Folder, pending, running, seen);
            using var dialog = PatchNotes.BuildDialog(pending, running, log, Font);
            dialog.ShowDialog(this);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Note($"The patch notes could not be shown: {ex.Message}", true); } // never more than a note
    }

    /// <summary>For the layout check (<c>--snapshot-patches FILE.png</c>): the "What's new" window of the notes beside the program.</summary>
    internal static Form PatchNotesSample() =>
        PatchNotes.BuildDialog(PatchNotes.Load(Updater.ProgramFolder).Take(PatchNotes.MostShown).ToList(), Updater.Current, Path.Combine(PlayerVault.DefaultFolder, PatchNotes.LogFileName));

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
        _checking = true; // the Update button waits while this asks and downloads
        try
        {
            try { published = await Updater.FetchAsync(CancellationToken.None); }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
            { Note($"Could not ask {TunnelLink.SiteHost} for a newer Player ({ex.Message}); trying again at the next start (or press Update).", true); return; }
            if (published is null) { Note($"{TunnelLink.SiteHost} gave no usable update information.", true); return; }
            if (!Updater.IsNewer(published, Updater.Current)) { Note($"This is the newest Player published at {TunnelLink.SiteHost} ({published.Text}).", false); return; }

            Say($"A newer Player is published at {TunnelLink.SiteHost}: version {published.Text}. Downloading it…");
            try { _staged = await Updater.DownloadAsync(published, work, CancellationToken.None); _published = published; }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or InvalidDataException or UnauthorizedAccessException)
            { Say($"The newer Player could not be taken: {ex.Message}. This one carries on and tries again at the next start (or press Update).", bad: true); return; }
        }
        finally { _checking = false; }
        Note($"Version {published.Text} is downloaded and its SHA-256 and version are checked.", false);
        if (Busy) Say($"Version {published.Text} is ready: it is put in place as soon as you are not playing or signing in (or when you close this window).");
        while (Busy) await Task.Delay(1000);
        if (IsDisposed || _applied || !ApplyUpdate()) return;
        Restart();
    }

    /// <summary>
    /// The Update button (0.4.88): what the start-up check does, when the player asks. The newest Player is read from the site; if it is newer it is downloaded, its size, SHA-256
    /// and version are checked, its files go over this program's own (all put back if a step fails) and the new Player starts in this one's place. Never while the game plays
    /// through this window (its bridge signs in again after a dropped connection) or a sign-in is under way. A Player the start-up check already downloaded is put in place at once.
    /// </summary>
    internal async Task UpdateNowAsync()
    {
        if (!Updater.Enabled) { Say("This edition does not update from the site.", bad: true); return; }
        if (_restarting || _updating) return;
        if (_game is { HasExited: false } || _bridge.Running || !_go.Enabled)
        { Say("Close the game first, then press Update: the Player is never replaced while the game plays through it.", bad: true); return; }
        if (_checking) { Say($"The start-up check is still asking {TunnelLink.SiteHost}; press Update again in a moment."); return; }
        _updating = true; _update.Enabled = false; UseWaitCursor = true;
        try
        {
            if (_staged is null || _published is null || _applied)
            {
                Say($"Asking {TunnelLink.SiteHost} for the newest Player…");
                Updater.Manifest? published;
                try { published = await Updater.FetchAsync(CancellationToken.None); }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
                { Say($"Could not ask {TunnelLink.SiteHost} for the newest Player ({ex.Message}). Check the connection and press Update again.", bad: true); return; }
                if (published is null) { Say($"{TunnelLink.SiteHost} gave no usable update information.", bad: true); return; }
                if (!Updater.IsNewer(published, Updater.Current))
                { Say($"This is the newest Player published at {TunnelLink.SiteHost}: version {published.Text}. Nothing to update."); return; }
                Say($"Version {published.Text} is published (this is version {VersionText}). Downloading it…");
                try { _staged = await Updater.DownloadAsync(published, UpdateFolder, CancellationToken.None); _published = published; }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or InvalidDataException or UnauthorizedAccessException)
                { Say($"The newer Player could not be taken: {ex.Message}. This one carries on; press Update to try again.", bad: true); return; }
                Note($"Version {published.Text} is downloaded and its SHA-256 and version are checked.", false);
            }
            if (!ApplyUpdate()) return;
            Say($"Updated to version {_published?.Text}. Starting it…");
            Restart();
        }
        finally
        {
            _updating = false;
            if (!IsDisposed && !_restarting) { UseWaitCursor = false; _update.Enabled = true; }
        }
    }

    /// <summary>Not to be interrupted: a sign-in under way, the game running through this window, or something typed.</summary>
    private bool Busy => _building || _choosingDirectServer || _game is { HasExited: false } || !_go.Enabled || !_create.Enabled || _bridge.Running ||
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
        // Choose… and, since 0.4.90, Get Grade 7…: the sharper, better-lit copy of the player's own game, made on this PC (Grade7.cs).
        var folderButtons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, BackColor = Color.Transparent, Margin = new Padding(0) };
        folderButtons.Controls.Add(browse);
        if (Grade7.Enabled)
        {
            new ToolTip().SetToolTip(_grade7Setup, "Make Remastery Grade 10 (sharper textures, better lighting, rounder models, grass and flowers) from your installed game, on this PC");
            _grade7Setup.Click += async (_, _) => await GetGrade7Async();
            folderButtons.Controls.Add(_grade7Setup);
        }
        table.Controls.Add(folderButtons, 1, 10);
        table.Controls.Add(_create, 0, 11); table.SetColumnSpan(_create, 2);
        var note = Hint((Grade7.Enabled ? "Get Grade 10… makes the sharper, better-lit copy of your own game on this PC (your installed game is not changed). " : "") +
                        "A new account name is created on the world at its first sign-in; an existing one signs in with its password. " +
                        "The password never leaves this PC: the world checks a proof made from it. The PIN unlocks the sign-in saved here " +
                        "(sealed for your Windows account). " + (TunnelLink.OpenEdition
                            ? "Only encrypted worlds (wss://) are joined."
                            : $"Sign in to Kingsland at {TunnelLink.SiteHost} or open Direct Servers to join by IP."));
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
        _remastery.Items.Add("Off: the 2002 game as it was");
        for (var grade = 1; grade <= 10; grade++) _remastery.Items.Add($"Remastery Grade {grade}");
        Row(table, "Remastery", _remastery, 6);
        new ToolTip().SetToolTip(_remastery, "Off plays your installed game itself. A grade plays your Remastery copy with that grade's switchable parts: " +
            "the graphics layer from Grade 6, the far grass and the Very High landscape at Grade 10. Its textures, models and ground stay as the copy was made " +
            "(the game's own Options still pick the original textures at their lower settings).");
        _remastery.SelectedIndexChanged += (_, _) => ChooseRemastery();
        table.Controls.Add(_go, 0, 8); table.SetColumnSpan(_go, 2);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, BackColor = Color.Transparent, Margin = new Padding(0, 14, 0, 0) };
        var changePin = Plain("Change PIN"); var folder = Plain("Game folder…"); var forget = Plain("Sign out of this PC");
        var changePassword = Plain("Change password…"); // account grade 3 (0.4.84): the account's own password, on the world and here
        var manual = Plain("Beginner's Manual"); // every key of the game on a parchment (0.4.75, ui/BeginnersManualForm.cs)
        manual.Click += (_, _) => MODAC2.UI.BeginnersManualForm.ShowManual(this);
        buttons.Controls.AddRange([changePin, changePassword, folder, forget, manual]);
        if (Grade7.Enabled)
        {
            // Remastery Grade 7 (0.4.90): the same button as on the setup page.
            new ToolTip().SetToolTip(_grade7Play, "Make Remastery Grade 10 (sharper textures, better lighting, rounder models, grass and flowers) from your installed game, on this PC");
            _grade7Play.Click += async (_, _) => await GetGrade7Async();
            buttons.Controls.Add(_grade7Play);
        }
        table.Controls.Add(buttons, 0, 9); table.SetColumnSpan(buttons, 2);
        var note = Hint("The game connects to the world through this window: keep it open while you play (it can stay minimised).");
        table.Controls.Add(note, 0, 10); table.SetColumnSpan(note, 2);
        _go.Click += async (_, _) => await PlayAsync();
        _playPin.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await PlayAsync(); } };
        changePin.Click += (_, _) => ChangePin();
        changePassword.Click += async (_, _) => await ChangePasswordAsync();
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
        if (view == View.Play && profile is not null)
        {
            _who.Text = profile.Account;
            UpdateSavedWorldLabel(profile.World);
            _last.Text = profile.LastPlayed is { } when ? when.ToLocalTime().ToString("d MMM yyyy, HH:mm") : "not yet";
            ShowRemasteryChoice(profile.GameFolder);
            _playPin.Text = "";
        }
        _setup.Visible = view == View.Setup; _play.Visible = view == View.Play;
        if (view == View.Play && profile is not null) ActiveControl = _playPin;
        else if (TunnelLink.OpenEdition) ActiveControl = reseal || _link.Text.Length == 0 ? _link : _account;
        else ActiveControl = reseal ? _password : _account;
    }

    /// <summary>The list shows the copy's chosen grade (Off for the installed game, or a copy set to Off); without a choice, the grade it was made to.</summary>
    private void ShowRemasteryChoice(string folder)
    {
        _remasteryFilling = true;
        try
        {
            var made = MODAC2.UI.GamePreferences.RemasteryGrade(folder);
            _remastery.SelectedIndex = made == 0 ? 0 : Math.Clamp(MODAC2.UI.GamePreferences.ChosenGrade(folder) ?? Math.Max(made, GradeLabelOf(folder)), 0, 10);
        }
        finally { _remasteryFilling = false; }
    }

    /// <summary>The copy's own grade as its Options label names it (a Grade 10 copy whose first manifest still says 7).</summary>
    private static int GradeLabelOf(string folder)
    {
        try
        {
            var layer = Path.Combine(folder, "graphics-layer.json");
            return File.Exists(layer) && System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(layer))?["grade"]?.GetValue<int>() is int grade ? grade : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException or FormatException) { return 0; }
    }

    private void ChooseRemastery()
    {
        if (_remasteryFilling || _vault.Current is not { } profile) return;
        var grade = _remastery.SelectedIndex;
        var copy = MODAC2.UI.GamePreferences.RemasteryGrade(profile.GameFolder) > 0 ? profile.GameFolder
            : Grade7.IsFinished(Grade7.DefaultFolder) ? Grade7.DefaultFolder : null;
        if (copy is null)
        {
            if (grade > 0) Say("There is no Remastery copy yet: Get Grade 10… makes it from your installed game, then choose a grade here.", bad: true);
            ShowRemasteryChoice(profile.GameFolder);
            return;
        }
        try
        {
            MODAC2.UI.GamePreferences.Choose(copy, grade);
            if (grade > 0 && !copy.Equals(profile.GameFolder, StringComparison.OrdinalIgnoreCase)) _vault.SetGameFolder(copy);
            Say(grade == 0 ? "Remastery is off: Play starts your installed game itself." : $"Remastery Grade {grade}: it is set at the next Play.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Say($"The choice could not be saved ({ex.Message}).", bad: true); }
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
        MODAC2.UI.BeginnersManualForm.ShowOnce(this); // the first game on this PC starts with the Beginner's Manual open (0.4.75)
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
            // Remastery off (the Player's list): the installed game itself, wherever it is found.
            var folder = profile.GameFolder;
            if (MODAC2.UI.GamePreferences.ChosenGrade(folder) == 0 && MODAC2.UI.GamePreferences.RemasteryGrade(folder) > 0)
            {
                var installed = GameClient.Find();
                if (installed.Length == 0)
                { _connectionProgress.Fail("Remastery is Off, but the installed game was not found."); Say("Remastery is Off, but the installed game was not found in its usual folders. Choose a Remastery grade, or use Game folder… for the installed game.", bad: true); return; }
                folder = installed;
            }
            if (!File.Exists(Path.Combine(folder, "remaster-grade1.json")))
                _connectionProgress.Set("Client files", 100, "The installed game's own files");
            else
            {
                // A copy made by an earlier release lacks the newest records (0.4.93: the Grade 8 models): brought up to date first, as the launcher does at its Play.
                if (await Grade7.EnsureArmorEthicsAsync(profile.GameFolder, text => _connectionProgress.Set("Client files", 1, text), CancellationToken.None) is { } note)
                    Say(note, bad: true);
                // The grade chosen in the list: the copy's switchable parts set for it (the game's options follow at its start).
                var (switched, problem) = await Grade7.ApplyChoiceAsync(folder, MODAC2.UI.GamePreferences.PlayedGrade(folder), CancellationToken.None);
                if (problem is not null) Say(problem, bad: true);
                else if (switched.Count > 0) Note($"Remastery Grade {MODAC2.UI.GamePreferences.PlayedGrade(folder)}: {string.Join(", ", switched)}.", false);
                try { await Task.Run(() => ClientArchiveCheck.Verify(folder, (percent, detail) => _connectionProgress.Set("Client files", percent, detail))); }
                catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
                {
                    Say($"The Remastery copy's file check found something to look at ({ex.Message}). Starting anyway.", bad: true);
                    _connectionProgress.Set("Client files", 100, "Checked (see the message below)");
                }
            }
            _connectionProgress.Set("Local PIN", 100, "Saved sign-in unlocked");
            _connectionProgress.Set("Encrypted connection", 1, "Connecting to the world");
            Say($"Signing in to {profile.World} as {profile.Account}…");
            if (await _bridge.ConnectAsync(secret, profile.Account, 9010, Note, CancellationToken.None) is { } failure)
            { _connectionProgress.Fail(failure + " Close this to try again."); Say(failure, bad: true); return; }
            _connectionProgress.Set("Encrypted connection", 100, "World bridge ready");
            _connectionProgress.Set("Account authentication", 100, "Sign-in accepted by the world");
            _connectionProgress.Set("Game startup", 1, "Starting the client process");
            TrackGame(GameClient.Start(folder, _bridge.Port, profile.Account, profile.World), bridged: true);
            _connectionProgress.Set("Game startup", 100, "Game process started");
            _vault.Played();
            Say($"Signed in to Kingsland at {profile.World}. The game is starting and connects to {profile.World} (if it shows its " +
                "Configuration window first, press OK). Keep this window open while you play.");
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

    /// <summary>
    /// A new password for the account (account grade 3), on the world and in the sign-in saved here. The PIN opens the current password, which the Player proves to
    /// the world (it is never sent); the world then keeps a check value of the new one. A wrong PIN or a wrong current password changes nothing.
    /// </summary>
    private async Task ChangePasswordAsync()
    {
        if (_vault.Current is not { } profile) return;
        // The bridge of a game in play signs in again, after a dropped connection, with the password it started with: changing it now would leave that game unable to come back.
        if (_game is { HasExited: false })
        { Say("Close the game first, then change the password (a game in play signs in again with the password it started with).", bad: true); return; }
        using var dialog = BuildChangePasswordDialog(profile.Account, out var pin, out var fresh, out var again, out var ok);
        ok.Click += async (_, _) =>
        {
            if (fresh.Text != again.Text) { MessageBox.Show(dialog, "The two new passwords differ."); return; }
            if (PlayerVault.CheckPassword(fresh.Text, profile.Account) is { } weak) { MessageBox.Show(dialog, weak); return; }
            PlayerVault.Secret secret;
            try { secret = _vault.Unlock(pin.Text); }
            catch (Exception ex) when (ex is PlayerVault.WrongPinException or PlayerVault.LockedException) { MessageBox.Show(dialog, ex.Message); return; }
            if (secret.Password == fresh.Text) { MessageBox.Show(dialog, "That is the password you have now. Choose a different one."); return; }
            ok.Enabled = false; dialog.UseWaitCursor = true;
            try
            {
                if (await Bridge.ChangePasswordAsync(secret, profile.Account, fresh.Text, CancellationToken.None) is { } failure)
                { MessageBox.Show(dialog, failure); return; }
                try { _vault.ReplacePassword(pin.Text, fresh.Text); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.Cryptography.CryptographicException)
                {
                    // The world has the new password already; only the copy on this PC is behind. Signing out and in again with the new password sets it right.
                    MessageBox.Show(dialog, $"The world changed your password, but this PC could not save it ({ex.Message}). Press Sign out of this PC, then sign in again with the new password.");
                    dialog.DialogResult = DialogResult.Cancel;
                    return;
                }
                dialog.DialogResult = DialogResult.OK;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { MessageBox.Show(dialog, "The password could not be changed: " + ex.Message); }
            finally { dialog.UseWaitCursor = false; ok.Enabled = true; }
        };
        if (dialog.ShowDialog(this) == DialogResult.OK) Say("Password changed: the world and this PC have the new one.");
    }

    /// <summary>The Change password window with its fields and button (also drawn by <c>--snapshot FILE.png DATA --change-password</c> for the layout check).</summary>
    private Form BuildChangePasswordDialog(string account, out TextBox pin, out TextBox fresh, out TextBox again, out Button ok)
    {
        var dialog = new Form
        {
            Text = "Change password", FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(430, 330), BackColor = Palette.Black, ForeColor = Palette.Silver, Font = Font
        };
        var table = Grid();
        pin = Field(secret: true); fresh = Field(secret: true); again = Field(secret: true);
        Row(table, "Your PIN (opens the saved password)", pin, 0, span: true);
        Row(table, $"New password for {account} ({PlayerVault.PasswordMin}+ characters, letters and a digit)", fresh, 2, span: true);
        Row(table, "Repeat the new password", again, 4, span: true);
        var note = new Label
        {
            Text = "Your password never leaves this PC: the world is sent only a proof of the current one and a check value of the new one. " +
                   "Forgot it instead? Your host can reset it (see Safety in the manual).",
            ForeColor = Palette.Silver, AutoSize = true, MaximumSize = new Size(390, 0), Margin = new Padding(3, 12, 3, 3)
        };
        table.Controls.Add(note, 0, 6); table.SetColumnSpan(note, 2);
        ok = Primary("Change password"); table.Controls.Add(ok, 0, 7); table.SetColumnSpan(ok, 2);
        dialog.Controls.Add(table);
        return dialog;
    }

    /// <summary>For the layout check (<c>--snapshot FILE.png DATA --change-password</c>): the Change password window.</summary>
    internal Form ChangePasswordSample() => BuildChangePasswordDialog(_vault.Current?.Account ?? "account", out _, out _, out _, out _);

    private void OnClosing(object? sender, FormClosingEventArgs e)
    {
        // A Grade 7 copy being made: closing stops it (the tool is ended, what was made is removed), and the window closes once that is done.
        if (_building)
        {
            if (!_closeAfterBuild && MessageBox.Show(this, "The Grade 10 copy is still being made. Stop it and close? (Nothing of it is kept.)", PlayerInfo.Name,
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) { e.Cancel = true; return; }
            _closeAfterBuild = true; e.Cancel = true;
            try { _buildCancel?.Cancel(); } catch (ObjectDisposedException) { }
            Say("Stopping the Grade 10 build…");
            return;
        }
        if (!_restarting && _game is { HasExited: false } && _gameUsesBridge &&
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

    private static void PaintBodyBackdrop(Graphics g, int width, int height)
    {
        if (HeaderArt is not { } art || width < 2 || height < 2) return;
        var scale = Math.Max((float)width / art.Width, (float)height / art.Height);
        var w = art.Width * scale;
        var h = art.Height * scale;
        var x = (width - w) * 0.72f;
        var y = (height - h) * 0.35f;
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.DrawImage(art, x, y, w, h);
        using var vertical = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, width, height), Color.FromArgb(204, Palette.Black), Color.FromArgb(215, Palette.Black), 90f)
        {
            InterpolationColors = new System.Drawing.Drawing2D.ColorBlend
            {
                Colors = [Color.FromArgb(204, Palette.Black), Color.FromArgb(168, Palette.Black), Color.FromArgb(175, Palette.Black), Color.FromArgb(222, Palette.Black)],
                Positions = [0f, 0.38f, 0.72f, 1f]
            }
        };
        g.FillRectangle(vertical, 0, 0, width, height);
        using var side = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, Math.Max(2, (int)(width * 0.58f)), height), Color.FromArgb(95, Palette.Black), Color.FromArgb(0, Palette.Black), 0f);
        g.FillRectangle(side, 0, 0, width * 0.58f, height);
    }

    private sealed class BackdropPanel : Panel
    {
        private const int WsExComposited = 0x02000000;
        private Bitmap? _backdrop;

        public BackdropPanel() => SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                // Paint the page and its child controls together when a label or field changes.
                parameters.ExStyle |= WsExComposited;
                return parameters;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var size = ClientSize;
            if (size.Width == 0 || size.Height == 0) return;
            // Transparent child controls ask for this background again during their own paints.
            if (_backdrop?.Size != size)
            {
                _backdrop?.Dispose();
                _backdrop = new Bitmap(size.Width, size.Height);
                using var graphics = Graphics.FromImage(_backdrop);
                graphics.Clear(BackColor);
                PaintBodyBackdrop(graphics, size.Width, size.Height);
            }
            e.Graphics.DrawImageUnscaled(_backdrop, Point.Empty);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _backdrop?.Dispose();
            base.Dispose(disposing);
        }
    }

    private static TableLayoutPanel Grid()
    {
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, BackColor = Color.Transparent };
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
        Text = text, ForeColor = Palette.SilverBright, BackColor = Color.Transparent, AutoSize = true, MaximumSize = new Size(500, 0), Margin = new Padding(3, 14, 3, 3)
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
