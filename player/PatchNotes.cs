using System.Drawing;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;

namespace MODAC2.Player;

/// <summary>
/// The patch notes in the Player (2 December 2026, your "add to update of the player, instead of the site that the patches list are on an Admin code, send it to the
/// player under a box dialog, that is logged of what patches are on set, remove this feature from the website"). Each Player download carries <c>patch-notes.json</c>
/// (the patches of Kingsland, newest first, written from the host's site\patches.json by tools\Make-PlayerPackage.ps1); the first time a new version runs, its window
/// shows the patches that came since the version this PC last showed ("What's new"), and the Player writes them to <c>patch-log.txt</c> in its data folder, the
/// record of which patches this PC has been through. The site no longer has the notes.
/// </summary>
internal static class PatchNotes
{
    public sealed record Patch(string Version, string Build, string Date, string Time, string Kind, string Goal)
    {
        /// <summary>"0.4.94 (build 135)".</summary>
        public string Heading => Build.Length > 0 ? $"{Version} (build {Build})" : Version;

        /// <summary>Where the patch stands among the versions (a patch without a build counts as build 0).</summary>
        public (Version Version, int Build)? Key => System.Version.TryParse(Version, out var v) ? (v, int.TryParse(Build, out var b) ? b : 0) : null;
    }

    public const string FileName = "patch-notes.json", LogFileName = "patch-log.txt", SeenFileName = "patches-seen.txt";
    /// <summary>The most patches one window shows; the rest are in the log's history and on the Player's earlier windows.</summary>
    public const int MostShown = 12;
    /// <summary>How many a PC that never showed any is shown (the newest).</summary>
    public const int FirstShown = 5;

    /// <summary>The notes this Player was shipped with, newest first (none when the file is missing or unreadable).</summary>
    public static List<Patch> Load(string programFolder)
    {
        var patches = new List<Patch>();
        try
        {
            var path = Path.Combine(programFolder, FileName);
            if (!File.Exists(path)) return patches;
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            if (document.RootElement.ValueKind != JsonValueKind.Array) return patches;
            string Text(JsonElement row, string name) => row.TryGetProperty(name, out var v) ? v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.ToString() : "";
            foreach (var row in document.RootElement.EnumerateArray())
                if (row.ValueKind == JsonValueKind.Object && Text(row, "version") is { Length: > 0 } version && Text(row, "goal") is { Length: > 0 } goal)
                    patches.Add(new Patch(version, Text(row, "build"), Text(row, "date"), Text(row, "time"), Text(row, "kind"), goal));
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { patches.Clear(); }
        return patches;
    }

    /// <summary>The version and build whose notes this PC showed last (null when none was ever shown).</summary>
    public static (Version Version, int Build)? LastSeen(string dataFolder)
    {
        try
        {
            var path = Path.Combine(dataFolder, SeenFileName);
            if (!File.Exists(path)) return null;
            var parts = File.ReadAllText(path).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return parts.Length == 2 && System.Version.TryParse(parts[0], out var v) && int.TryParse(parts[1], out var b) ? (v, b) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// What the window shows now: the patches newer than what this PC last showed and not newer than the Player that runs (the newest first, at most
    /// <see cref="MostShown"/>); a PC that never showed any gets the newest <see cref="FirstShown"/>. Nothing when the running Player has no notes of its own.
    /// </summary>
    public static List<Patch> Pending(IEnumerable<Patch> all, (Version Version, int Build)? seen, (Version Version, int Build) running)
    {
        var known = all.Select(p => (Patch: p, Key: p.Key)).Where(p => p.Key is { } k && Compare(k, running) <= 0).ToList();
        if (seen is not { } last) return known.Take(FirstShown).Select(p => p.Patch).ToList();
        return known.Where(p => Compare(p.Key!.Value, last) > 0).Take(MostShown).Select(p => p.Patch).ToList();
    }

    private static int Compare((Version Version, int Build) a, (Version Version, int Build) b) => a.Version != b.Version ? a.Version.CompareTo(b.Version) : a.Build.CompareTo(b.Build);

    /// <summary>
    /// A note as the window lays it out: one with its own line breaks keeps them; a long one without is broken into a line a sentence (at a full stop, question or
    /// exclamation mark followed by a capital letter or a quote), so a dense note reads as a short list rather than one block.
    /// </summary>
    public static string Paragraphs(string note)
    {
        var text = note.Trim().Replace("\r\n", "\n");
        if (text.Contains('\n') || text.Length < 240) return text;
        return System.Text.RegularExpressions.Regex.Replace(text, @"(?<=[.!?])\s+(?=[A-Z""])", "\n");
    }

    /// <summary>The window's title: "What's new in MOD-AC2S Player 0.4.94 (build 135)".</summary>
    public static string Title((Version Version, int Build) running) => $"What's new in {PlayerInfo.Name} {running.Version} (build {running.Build})";

    /// <summary>
    /// Writes what is being shown to <c>patch-log.txt</c> (one block a showing: the time, the Player's version, what was last shown, and each patch with its date, kind and note
    /// on one line) and remembers the running version as shown. Returns the log's path (null when the data folder cannot be written: the window is shown anyway).
    /// </summary>
    public static string? Record(string dataFolder, IReadOnlyList<Patch> shown, (Version Version, int Build) running, (Version Version, int Build)? seen, DateTime? now = null)
    {
        try
        {
            Directory.CreateDirectory(dataFolder);
            var log = new StringBuilder();
            log.Append($"[{(now ?? DateTime.Now).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}] {PlayerInfo.Name} {running.Version} build {running.Build} shows {shown.Count} patch note(s)")
               .Append(seen is { } s ? $" (last shown: {s.Version} build {s.Build})" : " (none was shown before)").Append(":\n");
            foreach (var p in shown)
                log.Append("  ").Append(p.Heading).Append(", ").Append(p.Date.Length > 0 ? p.Date : "undated").Append(p.Time.Length > 0 ? " " + p.Time : "")
                   .Append(p.Kind.Length > 0 ? ", " + p.Kind : "").Append(": ").Append(string.Join(' ', p.Goal.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))).Append('\n');
            var path = Path.Combine(dataFolder, LogFileName);
            File.AppendAllText(path, log.ToString(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dataFolder, SeenFileName), $"{running.Version} {running.Build}", new UTF8Encoding(false));
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The window: a title, each patch's version, date and kind over its note, and one OK button. Also drawn by <c>--snapshot-patches FILE.png</c> for the layout check.</summary>
    public static Form BuildDialog(IReadOnlyList<Patch> shown, (Version Version, int Build) running, string? logPath = null, Font? font = null)
    {
        var dialog = new Form
        {
            Text = Title(running), FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
            StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(660, 540), BackColor = Palette.Black, ForeColor = Palette.Silver,
            Font = font ?? new Font("Segoe UI", 10f)
        };
        var notes = new RichTextBox
        {
            ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Palette.Panel, ForeColor = Palette.Silver, Dock = DockStyle.Fill, DetectUrls = false, TabStop = false,
            ScrollBars = RichTextBoxScrollBars.Vertical, Font = dialog.Font, Margin = new Padding(0)
        };
        void Add(string text, Color color, FontStyle style, float size)
        {
            notes.SelectionStart = notes.TextLength; notes.SelectionLength = 0;
            notes.SelectionColor = color; notes.SelectionFont = new Font(dialog.Font.FontFamily, size, style);
            notes.AppendText(text);
        }
        foreach (var p in shown)
        {
            Add(p.Heading, Palette.GoldLight, FontStyle.Bold, 12f);
            Add($"   {(p.Date.Length > 0 ? p.Date : "")}{(p.Time.Length > 0 ? ", " + p.Time : "")}\n", Palette.SilverDim, FontStyle.Regular, 9.5f);
            if (p.Kind.Length > 0) Add(p.Kind + "\n", Palette.Gold, FontStyle.Regular, 9.5f);
            Add(Paragraphs(p.Goal) + "\n\n", Palette.Silver, FontStyle.Regular, 10f);
        }
        notes.Select(0, 0);
        var head = new Label
        {
            Text = shown.Count == 1 ? "This update brings 1 patch:" : $"This update brings {shown.Count} patches, newest first:", Dock = DockStyle.Top, Height = 36,
            Padding = new Padding(14, 10, 14, 0), ForeColor = Palette.SilverBright, Font = new Font(dialog.Font.FontFamily, 10.5f, FontStyle.Bold)
        };
        var foot = new Panel { Dock = DockStyle.Bottom, Height = 72, BackColor = Palette.Black, Padding = new Padding(14, 8, 14, 12) };
        var ok = new Button
        {
            Text = "OK", Width = 120, Dock = DockStyle.Right, FlatStyle = FlatStyle.Flat, BackColor = Palette.GoldDark, ForeColor = Palette.Black, DialogResult = DialogResult.OK,
            Font = new Font("Segoe UI Semibold", 11f), FlatAppearance = { BorderColor = Palette.Gold }
        };
        var logNote = new Label
        {
            Text = logPath is null ? "" : $"Logged in {logPath}", Dock = DockStyle.Fill, ForeColor = Palette.SilverDim, Font = new Font(dialog.Font.FontFamily, 8.5f), AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft
        };
        foot.Controls.Add(logNote); foot.Controls.Add(ok);
        dialog.Controls.Add(notes); dialog.Controls.Add(head); dialog.Controls.Add(foot);
        dialog.AcceptButton = ok;
        return dialog;
    }
}
