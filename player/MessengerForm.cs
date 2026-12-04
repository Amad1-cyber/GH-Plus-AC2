using System.Drawing;
using System.Globalization;
using System.Media;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Forms;
using MODAC2.Server;

namespace MODAC2.Player;

/// <summary>
/// The Messenger (2 December 2026, your "build the messenger and friends list", "like MSN Gaming Network ... a messaging service created for it"): a window of its own, opened from the
/// Player before the game is started (and kept open while it is played), with the account's friends and whether each is offline, online (its Player's messenger is open) or in the game, a
/// conversation with the friend chosen, and the messages that were sent while this account was away, which wait on the host and arrive at the sign-in. Messages go to any account of the
/// world, in or out of the game. Friends and waiting messages live on the host (MessengerHost.cs); what has been said is kept in this PC's own file, <c>messenger-ACCOUNT.json</c>.
/// </summary>
internal sealed class MessengerForm : Form
{
    private sealed class Friend(string name) { public string Name { get; } = name; public string State { get; set; } = "offline"; public int Unread { get; set; } }
    internal sealed class Line { public DateTimeOffset At { get; set; } public bool Mine { get; set; } public string Text { get; set; } = ""; }

    private const string Notices = "Messenger notices";
    internal const string GameMasterHelp = "Questions or reports for the Game Master? Open Messenger, add the account Muda, then send your message.";
    private const int KeptPerFriend = 300;

    private readonly PlayerVault.Secret _secret;
    private readonly string _account, _historyPath;
    private readonly Dictionary<string, Friend> _friends = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<Line>> _history = new(StringComparer.OrdinalIgnoreCase);
    private readonly ListBox _list = new() { DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 26, BorderStyle = BorderStyle.None, BackColor = Palette.Panel, ForeColor = Palette.Silver, IntegralHeight = false };
    private readonly RichTextBox _view = new() { ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Palette.Panel, ForeColor = Palette.Silver, DetectUrls = false, TabStop = false };
    private readonly TextBox _input = new() { BackColor = Palette.Field, ForeColor = Palette.SilverBright, BorderStyle = BorderStyle.FixedSingle, MaxLength = MessengerLimits.MaxText };
    private readonly Button _send = Make("Send"), _add = Make("Add friend…"), _remove = Make("Remove");
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 26, ForeColor = Palette.SilverDim, BackColor = Palette.Black, Padding = new Padding(10, 5, 0, 0) };
    private readonly Label _title = new() { Dock = DockStyle.Top, Height = 34, ForeColor = Palette.GoldLight, Padding = new Padding(10, 8, 0, 0) };
    private readonly CancellationTokenSource _stop = new();
    private MessengerClient? _client;
    private string? _current;
    private bool _closing, _sample;

    /// <summary>Raised on the window's thread when a message comes in while the window is not the one in front (the Player says so in its own status line).</summary>
    public event Action<string, string>? NewMessage;

    public MessengerForm(PlayerVault.Secret secret, string account, string dataFolder)
    {
        _secret = secret; _account = account;
        _historyPath = Path.Combine(dataFolder, $"messenger-{new string(account.Where(char.IsLetterOrDigit).ToArray())}.json");
        Text = $"{PlayerInfo.Name} Messenger — {account}";
        BackColor = Palette.Black; ForeColor = Palette.Silver; Font = new Font("Segoe UI", 9.5f);
        ClientSize = new Size(780, 520); MinimumSize = new Size(640, 400);
        StartPosition = FormStartPosition.CenterScreen;
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch (Exception) { /* cosmetic */ }
        LoadHistory();

        _title.Font = new Font("Segoe UI Semibold", 11f);
        var left = new Panel { Dock = DockStyle.Left, Width = 250, BackColor = Palette.Panel, Padding = new Padding(0, 0, 1, 0) };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, BackColor = Palette.Black, Padding = new Padding(6, 6, 0, 0) };
        buttons.Controls.Add(_add); buttons.Controls.Add(_remove);
        var friendsLabel = new Label { Text = "Friends", Dock = DockStyle.Top, Height = 30, ForeColor = Palette.GoldLight, Padding = new Padding(10, 8, 0, 0), Font = new Font("Segoe UI Semibold", 11f) };
        _list.Dock = DockStyle.Fill;
        left.Controls.Add(_list); left.Controls.Add(buttons); left.Controls.Add(friendsLabel);

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 44, BackColor = Palette.Black, Padding = new Padding(8, 8, 8, 6) };
        _send.Dock = DockStyle.Right; _send.Width = 90; _input.Dock = DockStyle.Fill;
        bottom.Controls.Add(_input); bottom.Controls.Add(_send);
        _view.Dock = DockStyle.Fill;
        var right = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Black };
        right.Controls.Add(_view); right.Controls.Add(bottom); right.Controls.Add(_title);
        Controls.Add(right); Controls.Add(left); Controls.Add(_status);

        _list.DrawItem += DrawFriend;
        _list.SelectedIndexChanged += SelectionHandler;
        _send.Click += async (_, _) => await SendAsync();
        _input.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter && !e.Shift) { e.SuppressKeyPress = true; await SendAsync(); } };
        _add.Click += async (_, _) => await AddFriendAsync();
        _remove.Click += async (_, _) => await RemoveFriendAsync();
        Shown += async (_, _) => { if (!_sample) await ConnectLoopAsync(); };
        FormClosing += (_, _) => { _closing = true; _stop.Cancel(); };
        FormClosed += (_, _) => { _client?.Dispose(); _stop.Dispose(); SaveHistory(); };
        Say("Connecting…");
        RefreshList();
        ShowConversation(null);
    }

    /// <summary>For the layout check (<c>--snapshot-messenger FILE.png</c>): the window with made-up friends and talk, not connected to anything.</summary>
    internal static MessengerForm Sample()
    {
        var folder = Path.Combine(Path.GetTempPath(), "messenger-sample-" + Guid.NewGuid().ToString("N"));
        var form = new MessengerForm(new PlayerVault.Secret("", ""), "alice", folder) { _sample = true };
        foreach (var (name, state, unread) in new[] { ("bob", "ingame", 0), ("carol", "online", 2), ("dora", "offline", 0), ("erin", "offline", 0) })
            form._friends[name] = new Friend(name) { State = state, Unread = unread };
        var now = DateTimeOffset.Now;
        form.Lines("bob").AddRange([new Line { At = now.AddMinutes(-12), Mine = false, Text = "Heading to the Hovel, want to come?" }, new Line { At = now.AddMinutes(-11), Mine = true, Text = "Give me five minutes, I am in the Player still." },
            new Line { At = now.AddMinutes(-3), Mine = false, Text = "Waiting at the portal hall." }]);
        form.Lines("carol").Add(new Line { At = now.AddMinutes(-2), Mine = false, Text = "Did you get the Obelisk rubbing?" });
        form.Lines(Notices).Add(new Line { At = now.AddHours(-1), Mine = false, Text = "erin added you to their friends list." });
        form._noticeUnread = 1;
        form.Say("Signed in as alice. 4 friends, 2 online.");
        form.RefreshList(); form.SelectFriend("bob");
        return form;
    }

    private static Button Make(string text) => new()
    {
        Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = Palette.Panel, ForeColor = Palette.Silver, Margin = new Padding(3, 0, 3, 0), Padding = new Padding(8, 3, 8, 3),
        FlatAppearance = { BorderColor = Palette.GoldDark }
    };

    private void Say(string text, bool bad = false) { _status.Text = text; _status.ForeColor = bad ? Palette.Ember : Palette.SilverDim; }


    // ---- for the tests (MessengerTest): the window driven without its dialogs ----
    internal string StatusText => _status.Text;
    internal bool Connected => _client is { Connected: true };
    internal Task AddFriendForTestAsync(string name) => AddFriendAsync(name);
    internal Task SendForTestAsync(string to, string text) => SendAsync(to, text);
    internal string StateOf(string name) => _friends.TryGetValue(name, out var f) ? f.State : "";
    internal int UnreadOf(string name) => _friends.TryGetValue(name, out var f) ? f.Unread : name == Notices ? _noticeUnread : 0;
    internal List<string> Said(string name) => Lines(name).Select(l => (l.Mine ? "me: " : "") + l.Text).ToList();
    internal bool Lists(string name) => _friends.ContainsKey(name);
    internal static string NoticesName => Notices;

    // ---- what has been said, kept on this PC ----

    private void LoadHistory()
    {
        try
        {
            if (File.Exists(_historyPath) && JsonSerializer.Deserialize<Dictionary<string, List<Line>>>(File.ReadAllText(_historyPath)) is { } read)
                foreach (var (name, lines) in read) _history[name] = lines;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { /* a damaged file starts afresh */ }
    }

    private void SaveHistory()
    {
        try
        {
            foreach (var key in _history.Keys.ToList()) if (_history[key].Count > KeptPerFriend) _history[key] = _history[key][^KeptPerFriend..];
            Directory.CreateDirectory(Path.GetDirectoryName(_historyPath)!);
            File.WriteAllText(_historyPath, JsonSerializer.Serialize(_history));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* the conversation is only not kept */ }
    }

    private List<Line> Lines(string name) { if (!_history.TryGetValue(name, out var l)) _history[name] = l = new List<Line>(); return l; }

    // ---- the connection ----

    /// <summary>Signs in and loads the friends and what waited; when the connection is lost it is tried again every ten seconds while the window is open.</summary>
    private async Task ConnectLoopAsync()
    {
        while (!_closing)
        {
            Say(_client is null ? "Connecting…" : "Reconnecting…");
            var (client, problem) = await Bridge.OpenMessengerAsync(_secret, _account, _stop.Token);
            if (_closing) { client?.Dispose(); return; }
            if (client is null)
            {
                Say(problem ?? "The messenger could not connect.", bad: true);
                if (problem is not null && (problem.Contains("Wrong password") || problem.Contains("no password") || problem.Contains("updated"))) return; // (trying again will not help)
                try { await Task.Delay(TimeSpan.FromSeconds(10), _stop.Token); } catch (OperationCanceledException) { return; }
                continue;
            }
            _client = client;
            var ended = new TaskCompletionSource();
            client.Closed += _ => ended.TrySetResult();
            client.Pushed += push => { if (!_closing && IsHandleCreated) BeginInvoke(() => OnPush(push)); };
            try { await LoadAsync(client); Say($"Signed in as {_account}. {_friends.Count} friend{(_friends.Count == 1 ? "" : "s")}, {_friends.Values.Count(f => f.State != "offline")} online."); }
            catch (Exception ex) when (ex is IOException or TimeoutException) { Say(ex.Message, bad: true); }
            await Task.WhenAny(ended.Task, Task.Delay(Timeout.Infinite, _stop.Token).ContinueWith(_ => { }));
            if (_closing) return;
            client.Dispose();
            foreach (var f in _friends.Values) f.State = "offline";
            RefreshList();
            Say("The connection to the world was lost. Trying again…", bad: true);
            try { await Task.Delay(TimeSpan.FromSeconds(5), _stop.Token); } catch (OperationCanceledException) { return; }
        }
    }

    private async Task LoadAsync(MessengerClient client)
    {
        var contacts = await client.RequestAsync("contacts");
        _friends.Clear();
        if (contacts.TryGetProperty("contacts", out var list))
            foreach (var c in list.EnumerateArray()) _friends[c.GetProperty("name").GetString() ?? ""] = new Friend(c.GetProperty("name").GetString() ?? "") { State = c.GetProperty("state").GetString() ?? "offline" };
        var waiting = await client.RequestAsync("waiting");
        var got = new List<long>();
        if (waiting.TryGetProperty("messages", out var messages))
            foreach (var m in messages.EnumerateArray())
            {
                Take(m.GetProperty("from").GetString() ?? "", m.GetProperty("text").GetString() ?? "", m.TryGetProperty("at", out var at) && DateTimeOffset.TryParse(at.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var when) ? when : DateTimeOffset.Now, quiet: true);
                got.Add(m.GetProperty("id").GetInt64());
            }
        SaveHistory();
        if (got.Count > 0) await client.RequestAsync("ack", new Dictionary<string, object?> { ["ids"] = got });
        if (got.Count > 0) Say($"{got.Count} message{(got.Count == 1 ? "" : "s")} waited for you.");
        RefreshList();
        ShowConversation(_current);
    }

    // ---- what comes in ----

    private void OnPush(JsonElement push)
    {
        var kind = push.TryGetProperty("push", out var k) ? k.GetString() : "";
        if (kind == "presence")
        {
            var name = push.GetProperty("name").GetString() ?? "";
            if (_friends.TryGetValue(name, out var friend)) { friend.State = push.GetProperty("state").GetString() ?? "offline"; RefreshList(); }
        }
        else if (kind == "message")
        {
            var from = push.GetProperty("from").GetString() ?? "";
            var text = push.GetProperty("text").GetString() ?? "";
            Take(from, text, DateTimeOffset.Now, quiet: false);
            if (push.TryGetProperty("id", out var id) && id.TryGetInt64(out var number) && _client is { Connected: true } client)
                _ = client.RequestAsync("ack", new Dictionary<string, object?> { ["ids"] = new[] { number } });
            SaveHistory();
            RefreshList();
            ShowConversation(_current);
        }
    }

    /// <summary>One incoming message into its conversation (the messenger's own notes, from nobody, into the notices): unread when that conversation is not the one open.</summary>
    private void Take(string from, string text, DateTimeOffset at, bool quiet)
    {
        var name = from.Length == 0 ? Notices : from;
        Lines(name).Add(new Line { At = at, Mine = false, Text = text });
        if (!_friends.ContainsKey(name) && name != Notices) _friends[name] = new Friend(name) { State = "online" }; // (someone who is not a friend yet wrote: shown, so that it can be answered)
        var open = _current is not null && _current.Equals(name, StringComparison.OrdinalIgnoreCase) && ContainsFocus && WindowState != FormWindowState.Minimized;
        if (!open && _friends.TryGetValue(name, out var friend)) friend.Unread++;
        else if (!open && name == Notices) _noticeUnread++;
        if (quiet) return;
        if (!open)
        {
            FlashWindow();
            try { SystemSounds.Asterisk.Play(); } catch (Exception) { /* no sound device */ }
            NewMessage?.Invoke(name, text);
        }
    }

    private int _noticeUnread;

    // ---- what the player does ----

    private async Task SendAsync(string? to = null, string? given = null)
    {
        var target = to ?? _current;
        if (target is null || target == Notices || _client is not { Connected: true } client) { Say(target is null ? "Choose a friend to write to." : "Not connected yet.", bad: true); return; }
        var text = (given ?? _input.Text).Trim();
        if (text.Length == 0) return;
        _send.Enabled = false;
        try
        {
            var answer = await client.RequestAsync("send", new Dictionary<string, object?> { ["to"] = target, ["text"] = text });
            if (answer.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True)
            {
                Lines(target).Add(new Line { At = DateTimeOffset.Now, Mine = true, Text = text });
                _input.Clear(); SaveHistory(); ShowConversation(target);
                var delivered = answer.TryGetProperty("delivered", out var d) && d.ValueKind == JsonValueKind.True;
                Say(delivered ? "Sent." : $"{target} is not signed in: the message waits for them.");
                if (_friends.TryGetValue(target, out var friend) && answer.TryGetProperty("state", out var s)) { friend.State = s.GetString() ?? friend.State; RefreshList(); }
            }
            else Say(answer.TryGetProperty("error", out var e) ? e.GetString() ?? "Not sent." : "Not sent.", bad: true);
        }
        catch (Exception ex) when (ex is IOException or TimeoutException) { Say(ex.Message, bad: true); }
        finally { _send.Enabled = true; _input.Focus(); }
    }

    private async Task AddFriendAsync(string? given = null)
    {
        if (_client is not { Connected: true } client) { Say("Not connected yet.", bad: true); return; }
        var name = given ?? AskName();
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            var answer = await client.RequestAsync("add", new Dictionary<string, object?> { ["name"] = name.Trim() });
            if (answer.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True)
            {
                var added = answer.GetProperty("name").GetString() ?? name.Trim();
                _friends[added] = new Friend(added) { State = answer.GetProperty("state").GetString() ?? "offline" };
                RefreshList(); SelectFriend(added);
                Say($"{added} is on your friends list.");
            }
            else Say(answer.TryGetProperty("error", out var e) ? e.GetString() ?? "Could not add." : "Could not add.", bad: true);
        }
        catch (Exception ex) when (ex is IOException or TimeoutException) { Say(ex.Message, bad: true); }
    }

    private async Task RemoveFriendAsync()
    {
        if (_client is not { Connected: true } client || _current is null || !_friends.ContainsKey(_current)) { Say("Choose a friend to remove.", bad: true); return; }
        var name = _current;
        if (MessageBox.Show(this, $"Remove {name} from your friends list? Your conversation with them stays on this PC.", "Remove friend", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try
        {
            await client.RequestAsync("remove", new Dictionary<string, object?> { ["name"] = name });
            _friends.Remove(name); _current = null; RefreshList(); ShowConversation(null);
            Say($"{name} is no longer on your friends list.");
        }
        catch (Exception ex) when (ex is IOException or TimeoutException) { Say(ex.Message, bad: true); }
    }

    private string? AskName()
    {
        using var ask = new Form
        {
            Text = "Add friend", FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(380, 130), BackColor = Palette.Black, ForeColor = Palette.Silver, Font = Font
        };
        var label = new Label { Text = "The account name of your friend (as they sign in to Kingsland):", AutoSize = false, Location = new Point(14, 12), Size = new Size(352, 34) };
        var box = new TextBox { Location = new Point(14, 50), Size = new Size(352, 26), BackColor = Palette.Field, ForeColor = Palette.SilverBright, BorderStyle = BorderStyle.FixedSingle, MaxLength = 32 };
        var ok = new Button { Text = "Add", DialogResult = DialogResult.OK, Location = new Point(176, 88), Size = new Size(90, 30), FlatStyle = FlatStyle.Flat, BackColor = Palette.GoldDark, ForeColor = Palette.Black };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(276, 88), Size = new Size(90, 30), FlatStyle = FlatStyle.Flat, BackColor = Palette.Panel, ForeColor = Palette.Silver };
        ask.Controls.AddRange([label, box, ok, cancel]);
        ask.AcceptButton = ok; ask.CancelButton = cancel;
        return ask.ShowDialog(this) == DialogResult.OK ? box.Text : null;
    }

    // ---- the lists and the conversation ----

    private void RefreshList()
    {
        var keep = _current;
        var names = _friends.Values.OrderBy(f => f.State == "offline" ? 1 : 0).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase).Select(f => f.Name).ToList();
        if (_history.ContainsKey(Notices)) names.Insert(0, Notices);
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var n in names) _list.Items.Add(n);
        _list.EndUpdate();
        if (keep is not null) { var i = names.FindIndex(n => n.Equals(keep, StringComparison.OrdinalIgnoreCase)); if (i >= 0) { _list.SelectedIndexChanged -= SelectionHandler; _list.SelectedIndex = i; _list.SelectedIndexChanged += SelectionHandler; } }
        _list.Invalidate();
    }

    private void SelectionHandler(object? sender, EventArgs e) { if (_list.SelectedItem is string name) ShowConversation(name); }

    private void SelectFriend(string name) { var i = _list.Items.IndexOf(name); if (i >= 0) _list.SelectedIndex = i; }

    private void DrawFriend(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var name = (string)_list.Items[e.Index];
        var selected = (e.State & DrawItemState.Selected) != 0;
        using (var back = new SolidBrush(selected ? Palette.Field : Palette.Panel)) e.Graphics.FillRectangle(back, e.Bounds);
        _friends.TryGetValue(name, out var friend);
        var state = friend?.State ?? "offline";
        var color = name == Notices ? Palette.Gold : state == "ingame" ? Palette.GoldLight : state == "online" ? Color.FromArgb(120, 200, 120) : Palette.SilverDim;
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var dot = new SolidBrush(color)) { if (state == "offline" && name != Notices) { using var pen = new Pen(color, 1.5f); e.Graphics.DrawEllipse(pen, e.Bounds.Left + 12, e.Bounds.Top + 8, 9, 9); } else e.Graphics.FillEllipse(dot, e.Bounds.Left + 12, e.Bounds.Top + 8, 9, 9); }
        using var text = new SolidBrush(state == "offline" && name != Notices ? Palette.Silver : Palette.SilverBright);
        e.Graphics.DrawString(name, Font, text, e.Bounds.Left + 30, e.Bounds.Top + 4);
        var words = name == Notices ? "" : state == "ingame" ? "in game" : state == "online" ? "online" : "";
        if (words.Length > 0) { using var dim = new SolidBrush(Palette.SilverDim); e.Graphics.DrawString(words, new Font(Font.FontFamily, 8f), dim, e.Bounds.Right - 66, e.Bounds.Top + 6); }
        var unread = name == Notices ? _noticeUnread : friend?.Unread ?? 0;
        if (unread > 0) { using var badge = new SolidBrush(Palette.GoldDark); e.Graphics.FillEllipse(badge, e.Bounds.Right - 28, e.Bounds.Top + 5, 17, 17); using var white = new SolidBrush(Palette.Black); e.Graphics.DrawString(unread > 9 ? "9+" : unread.ToString(), new Font(Font.FontFamily, 7.5f, FontStyle.Bold), white, e.Bounds.Right - 26, e.Bounds.Top + 7); }
    }

    private void ShowConversation(string? name)
    {
        _current = name;
        if (name is not null)
        {
            if (_friends.TryGetValue(name, out var friend)) friend.Unread = 0; else if (name == Notices) _noticeUnread = 0;
        }
        _list.Invalidate();
        _view.Clear();
        _send.Enabled = _input.Enabled = name is not null && name != Notices;
        _remove.Enabled = name is not null && _friends.ContainsKey(name);
        if (name is null)
        {
            _title.Text = "Messenger";
            Add("Choose a friend on the left to talk to them, or press Add friend to add someone by their account name. A message to a friend who is not signed in waits for them and arrives when they next open the Messenger.\n", Palette.SilverDim, FontStyle.Italic);
            if (!MODAC2.Online.TunnelLink.OpenEdition)
                Add("\n" + GameMasterHelp + "\n", Palette.Silver, FontStyle.Regular);
            return;
        }
        var state = _friends.TryGetValue(name, out var f) ? f.State : "";
        _title.Text = name == Notices ? name : $"{name}  ·  {(state == "ingame" ? "in the game" : state == "online" ? "online" : "offline")}";
        foreach (var line in Lines(name))
        {
            Add($"{line.At.ToLocalTime():HH:mm}  ", Palette.SilverDim, FontStyle.Regular);
            Add(line.Mine ? "You" : name == Notices ? "" : name, line.Mine ? Palette.Gold : Palette.GoldLight, FontStyle.Bold);
            Add((line.Mine || name != Notices ? ": " : "") + line.Text + "\n", Palette.Silver, FontStyle.Regular);
        }
        _view.SelectionStart = _view.TextLength; _view.ScrollToCaret();
    }

    private void Add(string text, Color color, FontStyle style)
    {
        _view.SelectionStart = _view.TextLength; _view.SelectionLength = 0;
        _view.SelectionColor = color; _view.SelectionFont = new Font(Font.FontFamily, Font.Size, style);
        _view.AppendText(text);
    }

    // ---- the taskbar button flashes when a message comes in behind another window ----

    [DllImport("user32.dll")] private static extern bool FlashWindowEx(ref FlashInfo info);
    [StructLayout(LayoutKind.Sequential)] private struct FlashInfo { public uint Size; public IntPtr Window; public uint Flags; public uint Count; public uint Timeout; }

    private void FlashWindow()
    {
        if (!IsHandleCreated) return;
        var info = new FlashInfo { Size = (uint)Marshal.SizeOf<FlashInfo>(), Window = Handle, Flags = 0x0000000C /* until the window is in front */ | 0x00000003 /* caption and taskbar */, Count = uint.MaxValue };
        FlashWindowEx(ref info);
    }
}

/// <summary>The messenger's limits as the Player knows them (the host's own are in MessengerStore).</summary>
internal static class MessengerLimits { public const int MaxText = 500; }
