using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;

namespace MODAC2.Player;

internal sealed partial class PlayerForm
{
    private bool _choosingDirectServer;
    private bool _gameUsesBridge;

    private void OpenDirectServers()
    {
        if (_building || _updating || _restarting || _bridge.Running || !_go.Enabled || !_create.Enabled || _game is { HasExited: false })
        {
            Say("Finish the current operation or close the game before joining a direct server.", bad: true);
            return;
        }

        _choosingDirectServer = true;
        try
        {
            using var dialog = new DirectServersForm(new DirectServers(_vault.Folder), _vault.Current?.GameFolder ?? _folder.Text);
            if (dialog.ShowDialog(this) != DialogResult.OK || dialog.SelectedServer is not { } server) return;
            TrackGame(GameClient.StartDirect(server), bridged: false);
            Say($"The game is starting for {server.DisplayName} as {server.Account}.");
            WindowState = FormWindowState.Minimized;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or Win32Exception or UnauthorizedAccessException)
        {
            Say("Could not start the game: " + ex.Message, bad: true);
        }
        finally { _choosingDirectServer = false; }
    }

    private void TrackGame(Process game, bool bridged)
    {
        _game?.Dispose();
        _game = game;
        _gameUsesBridge = bridged;
        _go.Enabled = false;
        game.Exited += (_, _) =>
        {
            if (Disposing || IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke(() =>
                {
                    if (Disposing || IsDisposed || _game != game) return;
                    _game = null;
                    game.Dispose();
                    if (bridged) _bridge.Stop();
                    _go.Enabled = true;
                    Say(bridged ? "The game has closed; you are signed out of the world." : "The game has closed.");
                });
            }
            catch (InvalidOperationException) when (Disposing || IsDisposed || !IsHandleCreated) { }
        };
        game.EnableRaisingEvents = true;
    }

    private sealed class DirectServersForm : Form
    {
        private readonly TextBox _address = Field(), _name = Field(), _username = Field(), _gameFolder = Field();
        private readonly ComboBox _servers = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Palette.Field, ForeColor = Palette.SilverBright };
        private readonly Button _remove = Plain("Remove");
        private readonly Label _feedback = Hint("");
        private readonly DirectServers _store;
        private readonly string _defaultFolder;
        private Guid _id;

        public DirectServer? SelectedServer { get; private set; }

        private sealed record ServerChoice(DirectServer? Server)
        {
            public override string ToString() => Server?.DisplayName ?? "New server";
        }

        public DirectServersForm(DirectServers store, string defaultFolder)
        {
            _store = store;
            _defaultFolder = string.IsNullOrWhiteSpace(defaultFolder) ? GameClient.Find() : defaultFolder;
            Text = "Direct Servers";
            ClientSize = new Size(520, 397);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;
            BackColor = Palette.Black;
            ForeColor = Palette.Silver;
            Font = new Font("Segoe UI", 9.5f);

            var table = Grid();
            table.Padding = new Padding(17, 13, 17, 8);
            var intro = Hint("Join a direct UDP world using the IP address or hostname provided by its host.");
            intro.Margin = new Padding(3, 0, 0, 4);
            table.Controls.Add(intro, 0, 0);
            table.SetColumnSpan(intro, 2);

            var selection = new Panel { Dock = DockStyle.Fill, Height = 31 };
            _remove.Dock = DockStyle.Right;
            selection.Controls.Add(_servers);
            selection.Controls.Add(_remove);
            Row(table, "Saved servers", selection, 1, span: true);
            _servers.AccessibleName = "Saved servers";
            _servers.SelectedIndexChanged += (_, _) => Select((_servers.SelectedItem as ServerChoice)?.Server);
            _remove.Click += (_, _) => ChangeList(() => _store.Remove(_id), Guid.Empty, "Server removed from this PC.");

            _address.AccessibleName = "Server address";
            _address.PlaceholderText = "192.168.1.20:9000";
            _address.MaxLength = 260;
            _name.AccessibleName = "Server name";
            _name.MaxLength = 48;
            _username.AccessibleName = "Game account name";
            _username.MaxLength = 32;
            _gameFolder.AccessibleName = "Game folder";
            Row(table, "IP address or hostname", _address, 3);
            Row(table, "Server name (optional)", _name, 3, column: 1);
            Row(table, "Game account name", _username, 5, span: true);
            var folder = new Panel { Dock = DockStyle.Fill, Height = 28 };
            var browse = Plain("Browse…");
            browse.Dock = DockStyle.Right;
            browse.Click += (_, _) => BrowseForGame();
            folder.Controls.Add(_gameFolder);
            folder.Controls.Add(browse);
            Row(table, "Asheron’s Call 2 game folder", folder, 7, span: true);

            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Margin = new Padding(0, 10, 0, 0) };
            var join = Primary("Join server");
            join.Dock = DockStyle.None; join.Margin = new Padding(3, 0, 8, 0); join.Width = 130;
            var save = Plain("Save server");
            save.Height = join.Height; save.Margin = new Padding(0);
            join.Click += (_, _) => Join();
            save.Click += (_, _) => Save();
            actions.Controls.Add(join);
            actions.Controls.Add(save);
            table.Controls.Add(actions, 0, 9);
            table.SetColumnSpan(actions, 2);
            table.Controls.Add(_feedback, 0, 10);
            table.SetColumnSpan(_feedback, 2);
            AcceptButton = join;
            Controls.Add(table);

            ChangeList(_store.Load, Guid.Empty, "Use the host’s UDP base port. The default is 9000.");
            if (_servers.Items.Count == 0) Select(null);
        }

        private void Select(DirectServer? server)
        {
            _id = server?.Id ?? Guid.NewGuid();
            _address.Text = server?.Address ?? "";
            _name.Text = server?.Name ?? "";
            _username.Text = server?.Account ?? "";
            _gameFolder.Text = server?.GameFolder is { Length: > 0 } saved ? saved : _defaultFolder;
            _remove.Enabled = server is not null;
        }

        private void BrowseForGame()
        {
            using var browse = new FolderBrowserDialog { Description = "Choose your Fallen Kings game folder", ShowNewFolderButton = false };
            if (Directory.Exists(_gameFolder.Text)) browse.SelectedPath = _gameFolder.Text;
            if (browse.ShowDialog(this) == DialogResult.OK) _gameFolder.Text = browse.SelectedPath;
        }

        private DirectServer ReadServer() => DirectServer.Parse(_id, _name.Text, _address.Text, _username.Text, _gameFolder.Text);

        private void Save()
        {
            try
            {
                var server = ReadServer();
                ChangeList(() => _store.Save(server), server.Id, $"Saved {server.DisplayName}.");
            }
            catch (ArgumentException ex) { ShowFeedback(ex.Message, bad: true); }
        }

        private void Join()
        {
            try
            {
                var server = ReadServer();
                if ((PlayerVault.CheckAccount(server.Account) ?? GameClient.Check(server.GameFolder)) is { } problem)
                {
                    ShowFeedback(problem, bad: true);
                    return;
                }
                SelectedServer = server;
                DialogResult = DialogResult.OK;
            }
            catch (ArgumentException ex) { ShowFeedback(ex.Message, bad: true); }
        }

        private void ChangeList(Func<List<DirectServer>> action, Guid select, string message)
        {
            try
            {
                var choices = action().OrderBy(server => server.DisplayName, StringComparer.CurrentCultureIgnoreCase).Select(server => new ServerChoice(server)).ToArray();
                _servers.Items.Clear();
                _servers.Items.Add(new ServerChoice(null));
                _servers.Items.AddRange(choices);
                _servers.SelectedIndex = Array.FindIndex(choices, choice => choice.Server?.Id == select) + 1;
                ShowFeedback(message);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
            {
                ShowFeedback("Could not access saved servers. " + ex.Message, bad: true);
            }
        }

        private void ShowFeedback(string text, bool bad = false)
        {
            _feedback.Text = text;
            _feedback.ForeColor = bad ? Color.Salmon : Palette.SilverBright;
        }
    }
}
