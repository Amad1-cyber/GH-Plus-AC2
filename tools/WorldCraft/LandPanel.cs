using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MODAC2.WorldCraft;

namespace MODAC2.WorldCraftApp;

internal sealed partial class MainWindow
{
    private enum LandBrush { Raise, Lower, Level, Smooth, Paint, Restore }
    private enum LandForm { Flat, Hills, Valley }
    private sealed record LandMaterial(byte Type, uint Texture, ImageSource Picture)
    {
        public override string ToString() => $"Terrain {Type} · {Texture:X8}";
    }

    private readonly ComboBox _landMaterial = new();
    private readonly Image _landSwatch = new() { Width = 76, Height = 76, Margin = new Thickness(4), HorizontalAlignment = HorizontalAlignment.Left };

    private UIElement LandPanel()
    {
        var panel = new StackPanel { Margin = new Thickness(8) };
        panel.Children.Add(Theme.Note("Click a point in the viewport to centre the brush or generate terrain around its landblock."));
        var brush = new ComboBox { ItemsSource = Enum.GetValues<LandBrush>(), SelectedIndex = 0 };
        var radius = AuthorField("30", 5);
        var metres = AuthorField("8", 8);
        panel.Children.Add(Row("Brush", brush));
        panel.Children.Add(Row("Radius (m)", radius));
        panel.Children.Add(Row("Height change (m)", metres));
        panel.Children.Add(Row("Texture", _landMaterial));
        panel.Children.Add(_landSwatch);
        _landMaterial.SelectionChanged += (_, _) => _landSwatch.Source = (_landMaterial.SelectedItem as LandMaterial)?.Picture;
        var apply = Theme.Button("Apply brush", (_, _) => Safely(() => ApplyLandBrush((LandBrush)brush.SelectedItem,
            LandNumber(radius.Text, 10, 100, "Radius"),
            brush.SelectedItem is LandBrush.Raise or LandBrush.Lower ? LandNumber(metres.Text, .1, 100, "Height change") : 0)));
        apply.IsEnabled = !_readOnly;
        panel.Children.Add(apply);
        panel.Children.Add(Theme.Heading("Generate terrain"));
        var form = new ComboBox { ItemsSource = Enum.GetValues<LandForm>(), SelectedIndex = 0 };
        var width = AuthorField("2", 1);
        var depth = AuthorField("2", 1);
        var elevation = AuthorField("126", 8);
        var relief = AuthorField("45", 6);
        panel.Children.Add(Row("Landform", form));
        panel.Children.Add(Row("Width (blocks)", width));
        panel.Children.Add(Row("Depth (blocks)", depth));
        panel.Children.Add(Row("Base height (m)", elevation));
        panel.Children.Add(Row("Relief (m)", relief));
        var generate = Theme.Button("Generate terrain", (_, _) => Safely(() => GenerateLand((LandForm)form.SelectedItem,
            (int)LandNumber(width.Text, 1, 8, "Width"), (int)LandNumber(depth.Text, 1, 8, "Depth"),
            LandNumber(elevation.Text, -1000, 10000, "Base height"), LandNumber(relief.Text, 0, 1000, "Relief"))));
        generate.IsEnabled = !_readOnly;
        panel.Children.Add(generate);
        panel.Children.Add(Theme.Heading("Terrain archive"));
        panel.Children.Add(Theme.Note("Export a new cell_1.dat for a separate game copy. Test it with the server and clients using the same archive."));
        var export = Theme.Button("Export cell archive…", async (sender, _) =>
        {
            var button = (Button)sender;
            button.IsEnabled = false;
            try { await ExportLand(); }
            catch (Exception ex) when (NativeModels.CanSkip(ex)) { Say(ex.Message, true); }
            finally { button.IsEnabled = !_readOnly; }
        });
        export.IsEnabled = !_readOnly;
        panel.Children.Add(export);
        return new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private static double LandNumber(string input, double min, double max, string label) =>
        double.TryParse(input, NumberStyles.Float, CultureInfo.CurrentCulture, out var number) && double.IsFinite(number) && number >= min && number <= max
            ? number : throw new InvalidDataException($"{label} must be between {min} and {max}.");

    private void RefreshLandMaterials()
    {
        var selected = (_landMaterial.SelectedItem as LandMaterial)?.Type;
        var materials = _scene.Models?.Landscape.Materials.Select(m => new LandMaterial(m.Type, m.Texture, m.Picture)).ToArray() ?? [];
        _landMaterial.ItemsSource = materials;
        _landMaterial.SelectedItem = materials.FirstOrDefault(m => m.Type == selected) ?? materials.FirstOrDefault();
    }

    private (Terrain Terrain, double X, double Y) LandFocus()
    {
        if (_readOnly || _scene.Land is not { } terrain || _scene.LastGround is not { } point)
            throw new InvalidDataException("Open an editable world with a land map and click the ground first.");
        return (terrain, point.X, point.Y);
    }

    private void ApplyLandBrush(LandBrush brush, double radius, double metres)
    {
        var (terrain, x, y) = LandFocus();
        var material = (_landMaterial.SelectedItem as LandMaterial)?.Type;
        if (brush == LandBrush.Paint && material is null) throw new InvalidDataException("Choose an installed terrain texture.");
        var edits = new Dictionary<int, CraftLandVertex>(_document.Land ?? []);
        var level = terrain.SurfaceHeight(x, y) ?? _scene.LastGround!.Value.Z;
        for (var vx = Math.Max(0, (int)Math.Ceiling((x - radius) / Terrain.Spacing)); vx <= Math.Min(CraftLandVertex.Last, (x + radius) / Terrain.Spacing); vx++)
            for (var vy = Math.Max(0, (int)Math.Ceiling((y - radius) / Terrain.Spacing)); vy <= Math.Min(CraftLandVertex.Last, (y + radius) / Terrain.Spacing); vy++)
            {
                var dx = vx * Terrain.Spacing - x;
                var dy = vy * Terrain.Spacing - y;
                var distance = Math.Sqrt(dx * dx + dy * dy);
                if (distance > radius || !EditableVertex(vx, vy) || terrain.HeightAtVertex(vx, vy) is not { } height) continue;
                var key = CraftLandVertex.Key(vx, vy);
                var previous = edits.GetValueOrDefault(key);
                if (brush == LandBrush.Restore) { edits.Remove(key); continue; }
                if (brush == LandBrush.Paint) { edits[key] = previous with { Material = material }; continue; }
                var weight = 1 - distance / radius;
                var wanted = brush switch
                {
                    LandBrush.Raise => height + metres * weight,
                    LandBrush.Lower => height - metres * weight,
                    LandBrush.Level => level,
                    _ => (height * 2 + (terrain.HeightAtVertex(vx - 1, vy) ?? height) + (terrain.HeightAtVertex(vx + 1, vy) ?? height) +
                        (terrain.HeightAtVertex(vx, vy - 1) ?? height) + (terrain.HeightAtVertex(vx, vy + 1) ?? height)) / 6
                };
                edits[key] = previous with { Height = terrain.ClosestHeight(wanted) };
            }
        CommitLand(edits, $"{brush} brush applied.");
    }

    private bool EditableVertex(int x, int y) => _document.Editor.Extent is not { } area ||
        x >= area.MinX * 16 && x <= (area.MinX + area.Width) * 16 && y >= area.MinY * 16 && y <= (area.MinY + area.Height) * 16;

    private void GenerateLand(LandForm form, int width, int depth, double elevation, double relief)
    {
        var (terrain, x, y) = LandFocus();
        var startX = Math.Clamp((int)(x / Terrain.Block) - width / 2, 0, 256 - width) * 16;
        var startY = Math.Clamp((int)(y / Terrain.Block) - depth / 2, 0, 256 - depth) * 16;
        var endX = startX + width * 16;
        var endY = startY + depth * 16;
        if (!EditableVertex(startX, startY) || !EditableVertex(endX, endY))
            throw new InvalidDataException("The generated area must fit inside the project. Choose fewer blocks or click nearer its centre.");
        var edits = new Dictionary<int, CraftLandVertex>(_document.Land ?? []);
        var material = (_landMaterial.SelectedItem as LandMaterial)?.Type;
        for (var vx = startX + 1; vx < endX; vx++)
            for (var vy = startY + 1; vy < endY; vy++)
            {
                if (terrain.HeightAtVertex(vx, vy) is not { } height) continue;
                var u = (double)(vx - startX) / (endX - startX);
                var v = (double)(vy - startY) / (endY - startY);
                var edge = Math.Min(Math.Min(vx - startX, endX - vx), Math.Min(vy - startY, endY - vy));
                var blend = Math.Min(edge / 4d, 1);
                var profile = form switch
                {
                    LandForm.Hills => .45 + .3 * Math.Sin(Math.Tau * u) * Math.Cos(Math.Tau * v) + .18 * Math.Sin(2 * Math.Tau * (u + v)),
                    LandForm.Valley => Math.Pow(Math.Abs(u * 2 - 1), 1.5),
                    _ => 0
                };
                var key = CraftLandVertex.Key(vx, vy);
                var previous = edits.GetValueOrDefault(key);
                var index = terrain.ClosestHeight(height * (1 - blend) + (elevation + relief * profile) * blend);
                edits[key] = new CraftLandVertex(index, blend == 1 ? material ?? previous.Material : previous.Material);
            }
        CommitLand(edits, $"Generated {form.ToString().ToLowerInvariant()} across {width} × {depth} landblocks.");
    }

    private void CommitLand(Dictionary<int, CraftLandVertex> edits, string message)
    {
        if (edits.Count > CraftLandVertex.Limit) throw new InvalidDataException("This project has reached its terrain edit limit.");
        if (edits.Count == (_document.Land?.Count ?? 0) && edits.All(p => _document.Land?.GetValueOrDefault(p.Key) == p.Value))
        { Say("No terrain vertices changed."); return; }
        PushUndo();
        _document.Land = edits.Count > 0 ? edits : null;
        RefreshLandEdits();
        Dirty($"{message} {edits.Count:N0} edited vertices in this draft.");
    }

    private void RefreshLandEdits()
    {
        if (_scene.Land is not { } terrain || ReferenceEquals(terrain.Edits, _document.Land)) return;
        terrain.Edits = _document.Land;
        _scene.ReloadLandscape();
    }

    private async Task ExportLand()
    {
        if (_document.Land is not { Count: > 0 } edits || !CraftWorld.IsGameFolder(_world.GameFolder))
            throw new InvalidDataException("Make a terrain edit in a world with a known game folder first.");
        var dialog = new Microsoft.Win32.SaveFileDialog { Title = "Export terrain to a new archive", FileName = "cell_1.dat", DefaultExt = ".dat",
            Filter = "AC2 cell archive (*.dat)|*.dat", OverwritePrompt = false };
        if (dialog.ShowDialog(this) != true) return;
        var path = dialog.FileName;
        var count = await Task.Run(() => TerrainArchive.Export(_world.GameFolder, path, edits));
        Say($"Exported and verified {count:N0} landblocks in {Path.GetFileName(path)}.");
    }
}
