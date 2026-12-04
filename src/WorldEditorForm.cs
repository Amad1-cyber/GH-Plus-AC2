using System.Diagnostics;
using System.Text.Json;
using MODAC2.WorldCraft;

namespace MODAC2;

internal sealed class WorldEditorForm : Form
{
    private readonly string _server, _game, _path;
    private CraftDocument _document;
    private List<CraftActor> _catalog = new(), _rows = new();
    private readonly ListBox _list = new() { Dock = DockStyle.Fill, DisplayMember = "Name", IntegralHeight = false };
    private readonly TextBox _search = new() { Dock = DockStyle.Top, PlaceholderText = "Search world objects…" };
    private readonly ComboBox _kind = new() { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly PropertyGrid _inspector = new() { Dock = DockStyle.Fill, HelpVisible = true, ToolbarVisible = false };
    private readonly PropertyGrid _climate = new() { Dock = DockStyle.Fill, ToolbarVisible = false };
    private readonly PropertyGrid _start = new() { Dock = DockStyle.Fill, ToolbarVisible = false };
    private readonly ComboBox _species = new() { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 36, Padding = new(12, 8, 0, 0) };
    private readonly CraftMap _map = new() { Dock = DockStyle.Fill };
    private readonly Stack<string> _undo = new();
    private CraftActor? _selected;
    private bool _dirty, _loading, _snapshot;

    protected override bool ShowWithoutActivation => _snapshot;

    internal WorldEditorForm(string server, string game)
    {
        _server = server; _game = game; _path = Path.Combine(server, "content", "world-craft.json");
        _document = CraftDocument.Load(_path);
        Text = $"World Craft · {AppInfo.VersionLine}"; ClientSize = new(1320, 820); MinimumSize = new(1080, 680);
        StartPosition = FormStartPosition.CenterScreen; BackColor = Palette.Black; ForeColor = Palette.SilverBright;
        Font = new("Segoe UI", 9);
        _list.BackColor = Palette.Field; _list.ForeColor = Palette.SilverBright;
        _search.BackColor = Palette.Field; _search.ForeColor = Palette.SilverBright;
        foreach (var inspector in new[] { _inspector, _climate, _start })
        {
            inspector.ViewBackColor = Palette.Panel; inspector.ViewForeColor = Palette.SilverBright;
            inspector.HelpBackColor = Palette.Panel; inspector.HelpForeColor = Palette.Silver;
            inspector.CategoryForeColor = Palette.Gold; inspector.LineColor = Palette.Field;
        }
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 53, Padding = new(8), WrapContents = false, BackColor = Palette.Panel };
        void Button(string title, Action action) { var b = new Button { Text = title, AutoSize = true, Height = 31, FlatStyle = FlatStyle.Flat }; b.Click += (_, _) => Safely(action); toolbar.Controls.Add(b); }
        Button("Save world", Save); Button("Undo", Undo); Button("Reload", Reload);
        Button("Duplicate", Duplicate); Button("Remove", Remove); Button("Reset selected", ResetSelected);
        Button("Find player", FindPlayer); Button("Place at player", PlaceAtPlayer);
        var apply = new Button { Text = "Apply climate to client", AutoSize = true, Height = 31, FlatStyle = FlatStyle.Flat };
        apply.Click += async (_, _) => { apply.Enabled = false; try { await ApplyClimate(); } finally { apply.Enabled = true; } };
        toolbar.Controls.Add(apply);
        var main = new SplitContainer { Size = new(1320, 730), Dock = DockStyle.Fill, SplitterDistance = 290, FixedPanel = FixedPanel.Panel1, BackColor = Palette.Line };
        var right = new SplitContainer { Size = new(1020, 730), Dock = DockStyle.Fill, SplitterDistance = 640, FixedPanel = FixedPanel.Panel2 };
        main.Panel2.Controls.Add(right);
        _kind.Items.AddRange(["All", "Prop", "NPC", "Enemy", "Portal", "Lifestone", "Changed"]); _kind.SelectedIndex = 0;
        main.Panel1.Controls.Add(_list); main.Panel1.Controls.Add(_search); main.Panel1.Controls.Add(_kind);
        right.Panel1.Controls.Add(_map);
        var tabs = new TabControl { Dock = DockStyle.Fill };
        var objectTab = new TabPage("Object"); objectTab.Controls.Add(_inspector);
        var climateTab = new TabPage("Climate"); climateTab.Controls.Add(_climate);
        var startsTab = new TabPage("Player starts");
        _species.Items.AddRange(["Human", "Lugian", "Tumerok"]);
        var setStart = new Button { Text = "Set start to selected / player", Dock = DockStyle.Bottom, Height = 40 };
        setStart.Click += (_, _) => Safely(() => {
            var point = _selected?.Point ?? PlayerPoint();
            PushUndo(); _document.PlayerStarts[_species.Text] = CraftDocument.Clone(point); ShowStart(); Dirty();
        });
        var resetStart = new Button { Text = "Use original species start", Dock = DockStyle.Bottom, Height = 34 };
        resetStart.Click += (_, _) => { PushUndo(); _document.PlayerStarts.Remove(_species.Text); ShowStart(); Dirty(); };
        startsTab.Controls.Add(_start); startsTab.Controls.Add(_species); startsTab.Controls.Add(setStart); startsTab.Controls.Add(resetStart);
        tabs.TabPages.AddRange([objectTab, climateTab, startsTab]); right.Panel2.Controls.Add(tabs);
        Controls.Add(main); Controls.Add(toolbar); Controls.Add(_status);
        _search.TextChanged += (_, _) => Filter(); _kind.SelectedIndexChanged += (_, _) => Filter();
        _list.SelectedIndexChanged += (_, _) => SelectActor(_list.SelectedItem as CraftActor);
        _list.DoubleClick += (_, _) => { if (_selected is not null) _map.FocusOn(_selected.Point); };
        _inspector.PropertyValueChanged += (_, _) => Safely(CommitSelected);
        _climate.PropertyValueChanged += (_, e) => Safely(() => {
            // PropertyGrid edits a separate copy, so history keeps the previous complete climate.
            if (_climate.SelectedObject is not CraftClimate climate) return;
            PushUndo(); _document.Climate = CraftDocument.Clone(climate); Dirty();
        });
        _start.PropertyValueChanged += (_, _) => Safely(() => {
            if (_start.SelectedObject is not CraftPoint point) return;
            PushUndo(); _document.PlayerStarts[_species.Text] = CraftDocument.Clone(point); Dirty();
        });
        _species.SelectedIndexChanged += (_, _) => ShowStart(); _species.SelectedIndex = 0;
        _map.Selected += actor => { _list.SelectedItem = _rows.FirstOrDefault(r => r.Id == actor.Id); SelectActor(actor); };
        _map.Moved += actor => { _selected = CraftDocument.Clone(actor); _inspector.SelectedObject = _selected; Safely(CommitSelected); };
        FormClosing += (_, e) => {
            if (_dirty) {
                var answer = MessageBox.Show(this, "Save your world changes before closing?", "World Craft", MessageBoxButtons.YesNoCancel);
                if (answer == DialogResult.Cancel) e.Cancel = true;
                else if (answer == DialogResult.Yes) { try { Save(); } catch (Exception ex) { MessageBox.Show(this, ex.Message); e.Cancel = true; } }
            }
        };
        FormClosed += (_, _) => _map.Land?.Dispose();
        LoadCatalog(); RefreshRows();
        Say(_catalog.Count == 0 ? "Start the local server once, then Reload to load the supported placement catalog." :
            "Double-click a list entry to centre it. Drag to place; right-drag pans; wheel zooms. Save applies in 2 seconds.");
    }

    private void Safely(Action action)
    { try { action(); } catch (Exception e) when (e is IOException or JsonException or ArgumentException or FormatException or OverflowException) { Say(e.Message, true); } }
    private void Say(string text, bool error = false) { _status.Text = text; _status.ForeColor = error ? Palette.Ember : Palette.Silver; }
    private void Dirty() { _dirty = true; Text = $"World Craft * · {AppInfo.VersionLine}"; }
    private void PushUndo() { _undo.Push(JsonSerializer.Serialize(_document, CraftDocument.Json)); }
    private void LoadCatalog()
    {
        var path = Path.Combine(_server, "editor-runtime", "catalog.json");
        _catalog = File.Exists(path) ? JsonSerializer.Deserialize<List<CraftActor>>(File.ReadAllText(path)) ?? new() : new();
        if (_catalog.Count == 0) Say("Start the local server once, then Reload to load its supported object/NPC/enemy catalog.", true);
        // The land under the placements, written by the server beside the catalog (read once; it changes only with the world's data).
        _map.Land ??= CraftLand.Load(Path.Combine(_server, "editor-runtime", "terrain.bin"));
    }
    private void RefreshRows(string? select = null)
    {
        var rows = _catalog.ToDictionary(a => a.Id, a => CraftDocument.Clone(a));
        foreach (var actor in _document.Actors) rows[actor.Id] = CraftDocument.Clone(actor);
        _rows = rows.Values.OrderBy(a => a.Name).ToList(); _climate.SelectedObject = CraftDocument.Clone(_document.Climate);
        Filter(); ShowStart();
        if (select is not null) _list.SelectedItem = _rows.FirstOrDefault(a => a.Id == select);
    }
    private void Filter()
    {
        _loading = true; var id = _selected?.Id;
        var changed = _document.Actors.Select(a => a.Id).ToHashSet();
        var filtered = _rows.Where(a => (_kind.Text == "All" || _kind.Text == a.Kind || _kind.Text == "Changed" && changed.Contains(a.Id)) &&
            (a.Name.Contains(_search.Text, StringComparison.OrdinalIgnoreCase) || a.Id.Contains(_search.Text, StringComparison.OrdinalIgnoreCase))).ToArray();
        _list.BeginUpdate(); _list.Items.Clear(); _list.Items.AddRange(filtered); _list.EndUpdate();
        _map.Actors = filtered; _map.Invalidate(); _loading = false;
        if (id is not null) _list.SelectedItem = filtered.FirstOrDefault(a => a.Id == id);
    }
    private void SelectActor(CraftActor? actor)
    {
        if (_loading || actor is null) return;
        _selected = CraftDocument.Clone(actor); _inspector.SelectedObject = _selected; _map.Highlight = actor.Id;
        if (!_map.HasCenter) _map.FocusOn(actor.Point); else _map.Invalidate();
    }
    private void CommitSelected()
    {
        if (_selected is null) return;
        _selected.Validate(); PushUndo();
        _document.Actors.RemoveAll(a => a.Id == _selected.Id); _document.Actors.Add(CraftDocument.Clone(_selected));
        var id = _selected.Id; Dirty(); RefreshRows(id); Say("Placement changed. Save world to apply.");
    }
    private void Duplicate()
    {
        if (_selected is null) return;
        var copy = CraftDocument.Clone(_selected);
        ulong id;
        do { id = 0x8140FC0000000000UL | (uint)Random.Shared.Next(1, int.MaxValue); }
        while (_rows.Any(a => CraftActor.ParseId(a.Id) == id));
        copy.Id = $"{id:X16}"; copy.Name += " copy"; copy.X = Math.Min(159.9f, copy.X + 3); copy.Enabled = true;
        _selected = copy; CommitSelected(); _map.FocusOn(copy.Point);
    }
    private void Remove() { if (_selected is null) return; _selected.Enabled = false; CommitSelected(); }
    private void ResetSelected()
    {
        if (_selected is null) return; PushUndo(); var id = _selected.Id;
        _document.Actors.RemoveAll(a => a.Id == id); _selected = null; _inspector.SelectedObject = null; Dirty(); RefreshRows(id);
    }
    private void Undo()
    {
        if (!_undo.TryPop(out var previous)) return;
        _document = JsonSerializer.Deserialize<CraftDocument>(previous)!; Dirty(); RefreshRows(); Say("Undone. Save world to apply this version.");
    }
    private void Reload()
    {
        if (_dirty && MessageBox.Show(this, "Discard unsaved changes and reload?", "World Craft", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        _document = CraftDocument.Load(_path); _undo.Clear(); _dirty = false; LoadCatalog(); RefreshRows(); Text = $"World Craft · {AppInfo.VersionLine}";
        Say($"Loaded {_catalog.Count} supported placements and {_document.Actors.Count} edits.");
    }
    private void Save()
    {
        _document.Save(_path); _dirty = false; Text = $"World Craft · {AppInfo.VersionLine}";
        Say("Saved. Placements refresh in 2 seconds. Species starts apply to new characters; start hour applies on server restart.");
    }
    private CraftPoint PlayerPoint()
    {
        using var data = JsonDocument.Parse(File.ReadAllText(Path.Combine(_server, "editor-runtime", "players.json")));
        var player = data.RootElement.EnumerateArray().FirstOrDefault();
        if (player.ValueKind != JsonValueKind.Object) throw new IOException("Enter the local world first to use the player's position.");
        return player.GetProperty("Point").Deserialize<CraftPoint>()!;
    }
    private void FindPlayer() { _map.FocusOn(PlayerPoint()); Say("Map centred on the first player in this local world."); }
    private void PlaceAtPlayer()
    {
        if (_selected is null) return; var at = PlayerPoint();
        _selected.Cell = at.Cell; _selected.X = at.X; _selected.Y = at.Y; _selected.Z = at.Z; _selected.Heading = at.Heading;
        CommitSelected(); _map.FocusOn(at);
    }
    private void ShowStart()
    {
        _start.SelectedObject = _document.PlayerStarts.TryGetValue(_species.Text, out var at) ? CraftDocument.Clone(at) : null;
    }
    private async Task ApplyClimate()
    {
        try
        {
            Save(); var tool = Path.Combine(AppContext.BaseDirectory, "remaster", "Remaster.exe");
            if (!File.Exists(tool)) throw new IOException("The bundled Remaster tool is missing. Rebuild the client.");
            var info = new ProcessStartInfo(tool) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var arg in new[] { "climate", _game, _path }) info.ArgumentList.Add(arg);
            Say("Applying native climate assets. Close the game first; keep this editor open. Archive verification can take a minute.");
            using var process = Process.Start(info)!; var output = process.StandardOutput.ReadToEndAsync(); var errors = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync(); var text = await output; var error = await errors;
            if (process.ExitCode != 0) Say(error.Split('\n').FirstOrDefault(l => l.Contains("Exception")) ?? error, true);
            else Say(text.Split('\n', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "Climate applied. Restart game.");
        }
        catch (Exception e) { Say(e.Message, true); }
    }

    internal void Snapshot(string path)
    {
        // Create and lay out the child windows without taking focus or drawing outside the desktop.
        _snapshot = true;
        ShowInTaskbar = false;
        Opacity = 0;
        Show();
        // Outdoors, where the land shows: Mijeeko at Arwic if present, else the first outdoor placement.
        var items = _list.Items.Cast<CraftActor>().ToList();
        var shown = items.FirstOrDefault(a => a.Name == "Mijeeko") ?? items.FirstOrDefault(a => (a.Point.CellId & 0xFFFF) is > 0 and <= 64) ?? items.FirstOrDefault();
        if (shown is not null) { _list.SelectedItem = shown; _map.FocusOn(shown.Point); }
        PerformLayout();
        using var bitmap = new Bitmap(Width, Height);
        DrawToBitmap(bitmap, new(0, 0, Width, Height));
        bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }
}

internal sealed class CraftMap : Control
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public CraftActor[] Actors { get; set; } = [];
    /// <summary>The land beneath the placements (the server's terrain.bin); null shows placements on the grid alone.</summary>
    [System.ComponentModel.Browsable(false), System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public CraftLand? Land { get; set; }
    public string? Highlight;
    public event Action<CraftActor>? Selected, Moved;
    public bool HasCenter { get; private set; }
    private float _x, _y, _zoom = 1.5f;
    private uint _cell;
    private Point _last;
    private CraftActor? _drag;
    private bool _panning;
    public CraftMap() { DoubleBuffered = true; BackColor = Palette.Ink; }
    private static float WorldX(CraftPoint p) => (p.CellId >> 24) * 160 + p.X;
    private static float WorldY(CraftPoint p) => ((p.CellId >> 16) & 255) * 160 + p.Y;
    public void FocusOn(CraftPoint at) { _x = WorldX(at); _y = WorldY(at); _cell = at.CellId; HasCenter = true; Invalidate(); }
    private PointF Screen(CraftPoint at) => new(Width / 2f + (WorldX(at) - _x) * _zoom, Height / 2f - (WorldY(at) - _y) * _zoom);
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e); var g = e.Graphics;
        // The land first (outdoors only: a dungeon's rooms are not on the landscape).
        var outdoors = (_cell & 0xFFFF) is 0 or <= 64;
        if (outdoors) Land?.Draw(g, _x, _y, _zoom, ClientSize);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Default; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Default;
        using var grid = new Pen(Land is not null && outdoors ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(30, 34, 39));
        var step = 20 * _zoom;
        if (step >= 8) {
            for (var x = Width / 2f - _x * _zoom % step; x < Width; x += step) g.DrawLine(grid, x, 0, x, Height);
            for (var y = Height / 2f + _y * _zoom % step; y < Height; y += step) g.DrawLine(grid, 0, y, Width, y);
        }
        foreach (var actor in Actors)
        {
            if ((_cell & 0xFFFF) > 64 ? actor.Point.CellId != _cell : (actor.Point.CellId & 0xFFFF) > 64) continue;
            var point = Screen(actor.Point); if (point.X < -10 || point.X > Width + 10 || point.Y < -10 || point.Y > Height + 10) continue;
            var color = !actor.Enabled ? Color.DimGray : actor.Kind switch { "Enemy" => Color.Coral, "NPC" => Color.MediumAquamarine, "Portal" => Color.MediumPurple, _ => Palette.Gold };
            using var brush = new SolidBrush(color); var radius = actor.Id == Highlight ? 7 : 4;
            g.FillEllipse(brush, point.X - radius, point.Y - radius, radius * 2, radius * 2);
            if (actor.Id == Highlight) { g.DrawEllipse(Pens.White, point.X - 10, point.Y - 10, 20, 20); g.DrawString(actor.Name, Font, Brushes.White, point.X + 12, point.Y - 10); }
        }
        var land = Land is null ? "Land: start the local server once, then Reload" : $"Land: {Land.ReliefBlocks:N0} landblocks of relief · water blue · cave mouths red";
        using (var backing = new SolidBrush(Color.FromArgb(170, 7, 7, 8))) g.FillRectangle(backing, 8, 8, 410, 78);
        g.DrawString($"WORLD CRAFT  /  20 m grid\nGold props · Green NPCs · Coral enemies · Purple portals\n{land}\nWheel zoom · Right-drag pan · Left-drag place", Font, Brushes.Silver, 14, 14);
        g.DrawString($"Centre {_x:0.0}, {_y:0.0} · zoom {_zoom:0.00} · cell {_cell:X8}", Font, Brushes.Silver, 14, Height - 28);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e); Focus(); _last = e.Location; _panning = e.Button == MouseButtons.Right;
        if (e.Button != MouseButtons.Left) return;
        var nearest = Actors.Where(a => (_cell & 0xFFFF) > 64 ? a.Point.CellId == _cell : (a.Point.CellId & 0xFFFF) <= 64)
            .Select(a => (Actor: a, At: Screen(a.Point))).OrderBy(p => MathF.Pow(p.At.X - e.X, 2) + MathF.Pow(p.At.Y - e.Y, 2)).FirstOrDefault();
        if (nearest.Actor is not null && MathF.Abs(nearest.At.X - e.X) < 12 && MathF.Abs(nearest.At.Y - e.Y) < 12)
        { _drag = CraftDocument.Clone(nearest.Actor); Highlight = _drag.Id; Selected?.Invoke(nearest.Actor); Capture = true; }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var dx = (e.X - _last.X) / _zoom; var dy = -(e.Y - _last.Y) / _zoom; _last = e.Location;
        if (_panning) { _x -= dx; _y -= dy; Invalidate(); }
        else if (_drag is not null)
        {
            _drag.X += dx; _drag.Y += dy;
            var cell = _drag.Point.CellId;
            if ((cell & 0xFFFF) <= 64)
            {
                var bx = (int)(cell >> 24); var by = (int)((cell >> 16) & 255);
                while (_drag.X < 0) { _drag.X += 160; bx--; } while (_drag.X >= 160) { _drag.X -= 160; bx++; }
                while (_drag.Y < 0) { _drag.Y += 160; by--; } while (_drag.Y >= 160) { _drag.Y -= 160; by++; }
                if (bx is < 0 or > 255 || by is < 0 or > 255) return;
                _drag.Cell = $"{((uint)bx << 24 | (uint)by << 16 | (uint)((int)(_drag.X / 20) * 8 + (int)(_drag.Y / 20) + 1)):X8}";
            }
            var index = Array.FindIndex(Actors, a => a.Id == _drag.Id); if (index >= 0) Actors[index] = CraftDocument.Clone(_drag); Invalidate();
        }
    }
    protected override void OnMouseUp(MouseEventArgs e)
    { base.OnMouseUp(e); _panning = false; if (_drag is not null) { var actor = _drag; _drag = null; Capture = false; Moved?.Invoke(actor); } }
    protected override void OnMouseWheel(MouseEventArgs e)
    { base.OnMouseWheel(e); _zoom = Math.Clamp(_zoom * (e.Delta > 0 ? 1.25f : .8f), .05f, 15); Invalidate(); }
}
