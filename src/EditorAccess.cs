using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MODAC2;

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
