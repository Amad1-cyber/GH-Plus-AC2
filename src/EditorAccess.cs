using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MODAC2;

internal sealed class EditorSequence
{
    private int _count;
    private long _last;
    internal bool Press(ushort key, long milliseconds)
    {
        if (key is not (0x30 or 0x60)) { _count = 0; return false; }
        if (milliseconds - _last > 10000) _count = 0;
        _last = milliseconds;
        if (++_count < 10) return false;
        _count = 0; return true;
    }
    /// <summary>
    /// The editor PIN. Mod-AC2's own is kept only as its SHA-256, in src\EditorPin.cs, which the public source never carries
    /// (a plain hash of an 8-digit PIN is reversed in seconds). A build without that file (GH+ AC2) uses the host's own PIN,
    /// chosen at the first opening and kept on this PC (<see cref="HostEditorPin"/>).
    /// </summary>
    internal static bool VerifyPin(string pin)
    {
#if HAS_EDITOR_PIN
        return Matches(pin, Convert.FromBase64String(EditorPin.Sha256));
#else
        return HostEditorPin.Matches(pin);
#endif
    }

    /// <summary>True when the PIN is still to be chosen: a build without Mod-AC2's, at its first opening on this PC.</summary>
    internal static bool PinToChoose =>
#if HAS_EDITOR_PIN
        false;
#else
        !HostEditorPin.IsSet;
#endif

    internal static bool Matches(string pin, byte[] sha256) =>
        CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(pin)), sha256);
}

/// <summary>
/// The host's own editor PIN (GH+ AC2, or any build without Mod-AC2's src\EditorPin.cs): chosen at the first opening and kept
/// as a salted PBKDF2-SHA256 hash in %LOCALAPPDATA%\MOD-AC2S\editor-pin.json. Deleting that file lets the host choose again.
/// </summary>
internal static class HostEditorPin
{
    private const int Iterations = 210_000;
    private sealed record Stored(string Salt, string Hash, int Iterations);

    internal static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppInfo.Name, "editor-pin.json");
    internal static bool IsSet => File.Exists(FilePath);
    internal static bool Matches(string pin) => MatchesAt(FilePath, pin);
    internal static void Choose(string pin) => ChooseAt(FilePath, pin);

    /// <summary>Null when <paramref name="pin"/> can be chosen; otherwise why not.</summary>
    internal static string? Check(string pin) => pin.Length is >= 4 and <= 8 && pin.All(char.IsAsciiDigit) ? null : "Choose 4 to 8 digits.";

    internal static void ChooseAt(string path, string pin)
    {
        if (Check(pin) is { } problem) throw new ArgumentException(problem, nameof(pin));
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(pin, salt, Iterations, HashAlgorithmName.SHA256, 32);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(new Stored(Convert.ToBase64String(salt), Convert.ToBase64String(hash), Iterations)));
    }

    internal static bool MatchesAt(string path, string pin)
    {
        try
        {
            if (JsonSerializer.Deserialize<Stored>(File.ReadAllText(path)) is not { Iterations: >= 1000 } stored) return false;
            var hash = Convert.FromBase64String(stored.Hash);
            return hash.Length == 32 && CryptographicOperations.FixedTimeEquals(
                Rfc2898DeriveBytes.Pbkdf2(pin, Convert.FromBase64String(stored.Salt), stored.Iterations, HashAlgorithmName.SHA256, hash.Length), hash);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or FormatException or ArgumentException) { return false; }
    }
}

/// <summary>Receives key releases without intercepting the game's normal input. Only the zero sequence is retained.</summary>
internal static class EditorKeyboard
{
    [StructLayout(LayoutKind.Sequential)] private struct Device { public ushort Page, Usage; public uint Flags; public IntPtr Target; }
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterRawInputDevices([In] Device[] devices, uint count, uint size);
    [DllImport("user32.dll")] private static extern uint GetRawInputData(IntPtr input, uint command, IntPtr data, ref uint size, uint header);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    internal static void Register(IntPtr window) => RegisterRawInputDevices([new() { Page = 1, Usage = 6, Flags = 0x100, Target = window }], 1, (uint)Marshal.SizeOf<Device>());
    internal static ushort? ReleasedKey(IntPtr input, string gameFolder)
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var pid);
        try
        {
            using var process = Process.GetProcessById((int)pid);
            if (!process.ProcessName.Equals("ac2client", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Path.GetDirectoryName(process.MainModule?.FileName), Path.GetFullPath(gameFolder), StringComparison.OrdinalIgnoreCase)) return null;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return null; }
        uint size = 0; var header = (uint)(IntPtr.Size == 8 ? 24 : 16);
        GetRawInputData(input, 0x10000003, IntPtr.Zero, ref size, header);
        if (size < header + 16 || size > 1024) return null;
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (GetRawInputData(input, 0x10000003, buffer, ref size, header) != size || Marshal.ReadInt32(buffer) != 1) return null;
            var flags = (ushort)Marshal.ReadInt16(buffer, (int)header + 2);
            return (flags & 1) != 0 ? (ushort)Marshal.ReadInt16(buffer, (int)header + 6) : null;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    internal static bool Unlock(IWin32Window owner)
    {
        // A build without Mod-AC2's PIN asks the host to choose one at the first opening (entered twice).
        var choose = EditorSequence.PinToChoose;
        var shift = choose ? 36 : 0;
        using var prompt = new Form { Text = "World Craft · Editor PIN", ClientSize = new(350, 156 + shift), StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, BackColor = Palette.Panel, ForeColor = Palette.SilverBright };
        var label = new Label { Text = choose ? "Choose an editor PIN for this PC (4-8 digits)" : "Enter the editor PIN", Location = new(20, 16), AutoSize = true };
        var input = new TextBox { Location = new(20, 44), Width = 306, UseSystemPasswordChar = true, MaxLength = 8 };
        var again = new TextBox { Location = new(20, 80), Width = 306, UseSystemPasswordChar = true, MaxLength = 8, Visible = choose, PlaceholderText = "Repeat the PIN" };
        var error = new Label { Location = new(20, 77 + shift), Width = 300, ForeColor = Palette.Ember };
        var enter = new Button { Text = choose ? "Set and open" : "Open editor", Location = new(216, 111 + shift), Width = 110 };
        var cancel = new Button { Text = "Cancel", Location = new(126, 111 + shift), Width = 80, DialogResult = DialogResult.Cancel };
        var attempts = 0;
        enter.Click += (_, _) => {
            if (choose)
            {
                if (HostEditorPin.Check(input.Text) is { } problem) { error.Text = problem; input.Focus(); return; }
                if (input.Text != again.Text) { again.Clear(); error.Text = "The two PINs differ."; again.Focus(); return; }
                try { HostEditorPin.Choose(input.Text); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { error.Text = e.Message; return; }
                input.Clear(); again.Clear(); prompt.DialogResult = DialogResult.OK; return;
            }
            if (EditorSequence.VerifyPin(input.Text)) { input.Clear(); prompt.DialogResult = DialogResult.OK; }
            else { input.Clear(); error.Text = "PIN did not match."; if (++attempts >= 5) prompt.DialogResult = DialogResult.Cancel; input.Focus(); }
        };
        prompt.Controls.AddRange([label, input, again, error, enter, cancel]); prompt.AcceptButton = enter; prompt.CancelButton = cancel;
        return prompt.ShowDialog(owner) == DialogResult.OK;
    }
}
