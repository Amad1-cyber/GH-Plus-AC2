using System.Text.Json;
using System.Text.Json.Serialization;

namespace MODAC2;

/// <summary>
/// The host's Teleport window (0.4.59, your "add to @tp a dialog window that pops up to enter where to go and save the location
/// below it as it goes places, indicating what place nearby is where it goes to mainly"). When the host's own character types
/// <c>@tp</c> alone in the game, the server writes <c>teleport-dialog.json</c> beside the saved characters; this launcher, on the
/// same PC, sees it and opens this window over the game: a box for where to go (the map's coordinates as it shows them where you
/// hover, a town, a person, home) and below it the places teleported to before, each with the named place nearest it. Go, Enter
/// or a double-click on a saved place writes <c>teleport-order.json</c>, which the server carries out as that character's
/// <c>@tp</c> (only for a character teleporters.json allows, as in chat).
/// </summary>
internal sealed class TeleportDialog : Form
{
    internal sealed class Place
    {
        [JsonPropertyName("to")] public string To { get; set; } = "";
        [JsonPropertyName("label")] public string Label { get; set; } = "";
        [JsonPropertyName("near")] public string Near { get; set; } = "";
    }

    internal sealed class Request
    {
        [JsonPropertyName("account")] public string Account { get; set; } = "";
        [JsonPropertyName("character")] public string Character { get; set; } = "";
        [JsonPropertyName("here")] public string Here { get; set; } = "";
        [JsonPropertyName("hereNear")] public string HereNear { get; set; } = "";
        [JsonPropertyName("asked")] public DateTimeOffset Asked { get; set; }
        [JsonPropertyName("places")] public List<Place> Places { get; set; } = new();
    }

    private readonly Request _request;
    private readonly string _orderPath;
    private readonly TextBox _where = new() { Dock = DockStyle.Top, PlaceholderText = "Where to? 30.5N 5.6W, a town, a person, or home" };
    private readonly ListBox _places = new() { Dock = DockStyle.Fill, IntegralHeight = false };

    internal TeleportDialog(Request request, string orderPath)
    {
        _request = request; _orderPath = orderPath;
        Text = $"Teleport · {request.Character}";
        FormBorderStyle = FormBorderStyle.FixedToolWindow; TopMost = true; ShowInTaskbar = false; KeyPreview = true;
        StartPosition = FormStartPosition.CenterScreen; ClientSize = new(460, 360);
        BackColor = Palette.Black; ForeColor = Palette.SilverBright; Font = new("Segoe UI", 9.5f);
        var here = new Label
        {
            Dock = DockStyle.Top, Height = 44, Padding = new(10, 8, 10, 0), ForeColor = Palette.Silver,
            Text = request.Here.Length == 0 ? "Type where to go, or pick a saved place below." :
                $"You are at {request.Here}{(request.HereNear.Length > 0 ? ", " + request.HereNear : "")}."
        };
        _where.BackColor = Palette.Field; _where.ForeColor = Palette.SilverBright; _where.Margin = new(10);
        var go = new Button { Text = "Go", Dock = DockStyle.Right, Width = 70, FlatStyle = FlatStyle.Flat, ForeColor = Palette.Gold };
        go.Click += (_, _) => Go(_where.Text);
        var entry = new Panel { Dock = DockStyle.Top, Height = 34, Padding = new(10, 4, 10, 4) };
        entry.Controls.Add(_where); entry.Controls.Add(go);
        var saved = new Label { Dock = DockStyle.Top, Height = 26, Padding = new(10, 6, 0, 0), ForeColor = Palette.Gold, Text = "Saved places (double-click to go back):" };
        _places.BackColor = Palette.Field; _places.ForeColor = Palette.SilverBright; _places.BorderStyle = BorderStyle.None;
        foreach (var place in request.Places) _places.Items.Add(place);
        _places.Format += (_, e) => e.Value = e.ListItem is Place p ? $"{p.Label}   —   {(p.Near.Length > 0 ? p.Near : "open land")}" : e.ListItem?.ToString();
        _places.DoubleClick += (_, _) => { if (_places.SelectedItem is Place p) Go(p.To); };
        if (request.Places.Count == 0) _places.Items.Add("(none yet: each place you teleport to is kept here)");
        var list = new Panel { Dock = DockStyle.Fill, Padding = new(10, 0, 10, 10) };
        list.Controls.Add(_places);
        Controls.Add(list); Controls.Add(saved); Controls.Add(entry); Controls.Add(here);
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) Close();
            else if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Go(_places.Focused && _places.SelectedItem is Place p ? p.To : _where.Text); }
        };
        Shown += (_, _) => { Activate(); _where.Focus(); };
    }

    /// <summary>Hands the place to the server (teleport-order.json) and closes.</summary>
    private void Go(string where)
    {
        where = where.Trim();
        if (where.Length == 0) { _where.Focus(); return; }
        try
        {
            var order = JsonSerializer.Serialize(new { account = _request.Account, character = _request.Character, to = where, written = DateTimeOffset.UtcNow });
            var temporary = _orderPath + ".tmp";
            File.WriteAllText(temporary, order);
            File.Move(temporary, _orderPath, true);
            Close();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, "The teleport could not be handed to the world: " + ex.Message, "Teleport", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}

/// <summary>
/// Watches the world's data folder (the server's own, beside characters.json) for a Teleport request from the game and opens the
/// <see cref="TeleportDialog"/> on the launcher's window thread. Only for this launcher's own account: another player's
/// <c>@tp</c> never opens a window on the host's screen.
/// </summary>
internal sealed class TeleportWatcher : IDisposable
{
    internal const string RequestFile = "teleport-dialog.json", OrderFile = "teleport-order.json";
    private readonly FileSystemWatcher _watcher;
    private readonly Control _owner;
    private readonly Func<string> _account;
    private readonly string _folder;
    private DateTimeOffset _lastShown;
    private TeleportDialog? _open;

    internal TeleportWatcher(Control owner, string folder, Func<string> account)
    {
        _owner = owner; _folder = folder; _account = account;
        Directory.CreateDirectory(folder);
        _watcher = new FileSystemWatcher(folder, RequestFile) { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.CreationTime };
        _watcher.Changed += (_, _) => Seen(); _watcher.Created += (_, _) => Seen(); _watcher.Renamed += (_, _) => Seen();
        _watcher.EnableRaisingEvents = true;
    }

    private void Seen()
    {
        TeleportDialog.Request? request = null;
        for (var attempt = 0; attempt < 5 && request is null; attempt++)
        {
            try { request = JsonSerializer.Deserialize<TeleportDialog.Request>(File.ReadAllText(Path.Combine(_folder, RequestFile))); }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { Thread.Sleep(60); }
        }
        if (request is null || request.Asked <= _lastShown || DateTimeOffset.UtcNow - request.Asked > TimeSpan.FromSeconds(30)) return;
        if (!request.Account.Equals(_account().Trim(), StringComparison.OrdinalIgnoreCase)) return;
        _lastShown = request.Asked;
        if (_owner.IsDisposed || !_owner.IsHandleCreated) return;
        _owner.BeginInvoke(() =>
        {
            _open?.Close();
            _open = new TeleportDialog(request, Path.Combine(_folder, OrderFile));
            _open.FormClosed += (_, _) => _open = null;
            _open.Show();
        });
    }

    public void Dispose() => _watcher.Dispose();
}
