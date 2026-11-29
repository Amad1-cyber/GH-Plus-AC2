using System.Drawing;
using System.Windows.Forms;

namespace MODAC2.UI;

internal sealed class ConnectionProgressForm : Form
{
    private sealed record Row(ProgressBar Bar, Label Percent, Label Detail);
    private readonly Dictionary<string, Row> _rows = new();
    private readonly Label _state = new() { Dock = DockStyle.Bottom, Height = 54, Padding = new(18, 8, 18, 8), ForeColor = Color.Silver };
    private readonly System.Windows.Forms.Timer _close = new() { Interval = 1600 };
    internal ConnectionProgressForm(params string[] subjects)
    {
        Text = "Connecting to the world"; ClientSize = new(560, 112 + subjects.Length * 81); FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent; MaximizeBox = false; MinimizeBox = false;
        BackColor = Color.FromArgb(10, 10, 12); ForeColor = Color.WhiteSmoke; Font = new("Segoe UI", 10);
        var title = new Label { Text = "AUTHENTICATION & CONNECTION", Dock = DockStyle.Top, Height = 54, Padding = new(18, 17, 0, 0), ForeColor = Color.FromArgb(212, 175, 55) };
        var panel = new Panel { Dock = DockStyle.Fill, Padding = new(18, 0, 18, 0) };
        var top = 0;
        foreach (var subject in subjects)
        {
            var label = new Label { Text = subject, Location = new(18, top), Width = 420, Height = 24 };
            var percent = new Label { Text = "Waiting", Location = new(446, top), Width = 76, TextAlign = ContentAlignment.TopRight };
            var bar = new ProgressBar { Location = new(18, top + 26), Size = new(504, 14), Minimum = 0, Maximum = 100, Style = ProgressBarStyle.Continuous };
            var detail = new Label { Text = "", Location = new(18, top + 43), Width = 510, Height = 26, Font = new("Segoe UI", 8.5f), ForeColor = Color.Silver };
            panel.Controls.AddRange([label, percent, bar, detail]); _rows.Add(subject, new(bar, percent, detail)); top += 81;
        }
        Controls.Add(panel); Controls.Add(title); Controls.Add(_state);
        _state.Text = "Each bar follows completed checks and connection milestones.";
        _close.Tick += (_, _) => { _close.Stop(); Close(); };
        FormClosed += (_, _) => _close.Dispose();
    }
    internal void Set(string subject, int value, string detail = "")
    {
        if (IsDisposed || Disposing) return;
        if (InvokeRequired) { BeginInvoke(() => Set(subject, value, detail)); return; }
        if (!_rows.TryGetValue(subject, out var row)) return;
        row.Bar.Value = Math.Max(row.Bar.Value, Math.Clamp(value, 1, 100)); row.Percent.Text = $"{row.Bar.Value}%";
        if (detail.Length > 0) row.Detail.Text = detail;
        if (_rows.Values.All(r => r.Bar.Value == 100)) { _state.Text = "Completed. The game is ready to take over."; _close.Start(); }
    }
    internal void Fail(string detail)
    {
        if (IsDisposed || Disposing) return;
        if (InvokeRequired) { BeginInvoke(() => Fail(detail)); return; }
        _close.Stop(); _state.ForeColor = Color.Salmon; _state.Text = detail; Text = "Connection stopped";
    }
    internal void ObserveBridge(string line)
    {
        if (line.Contains("[progress:transport]")) { Set("Encrypted connection", 100, "Encrypted world connection established"); Set("Account authentication", 1, "Waiting for the account challenge"); }
        if (line.Contains("[progress:challenge]")) Set("Account authentication", 40, "Account challenge received");
        if (line.Contains("[progress:proof]")) Set("Account authentication", 70, "Proof sent; waiting for server approval");
        if (line.Contains("[progress:authenticated]")) Set("Account authentication", 100, "World accepted the sign-in");
    }
}
