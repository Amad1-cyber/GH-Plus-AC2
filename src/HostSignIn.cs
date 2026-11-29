using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MODAC2;

/// <summary>
/// The host's own Play password (0.4.48, your "it does not authenticate"): Play signs in through www.mod-ac2.net like every
/// player, and the password typed once is remembered here, per account, sealed for this Windows user with Windows' data
/// protection (the same as MOD-AC2S Player's saved sign-in). It lives in %LOCALAPPDATA%\MOD-AC2S, never in OneDrive, and a
/// wrong one is forgotten at once. Settings → Forget saved password removes it.
/// </summary>
internal static class HostSignIn
{
    private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppInfo.Name, "play-signin.json");

    /// <summary>The remembered password for this account, or null.</summary>
    public static string? Load(string account) => Load(FilePath, account);

    public static void Save(string account, string password) => Save(FilePath, account, password);

    public static void Forget(string account) => Forget(FilePath, account);

    public static bool Has(string account) => Load(account) is not null;

    internal static string? Load(string path, string account)
    {
        try
        {
            if (!File.Exists(path) || Read(path).GetValueOrDefault(Key(account)) is not { Length: > 0 } sealedText) return null;
            return Encoding.UTF8.GetString(Dpapi.Unprotect(Convert.FromBase64String(sealedText)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or FormatException or CryptographicException) { return null; }
    }

    internal static void Save(string path, string account, string password)
    {
        var all = File.Exists(path) ? Read(path) : new Dictionary<string, string>();
        all[Key(account)] = Convert.ToBase64String(Dpapi.Protect(Encoding.UTF8.GetBytes(password)));
        Write(path, all);
    }

    internal static void Forget(string path, string account)
    {
        if (!File.Exists(path)) return;
        var all = Read(path);
        if (all.Remove(Key(account))) Write(path, all);
    }

    private static string Key(string account) => account.Trim().ToLowerInvariant();

    private static Dictionary<string, string> Read(string path) =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? new();

    private static void Write(string path, Dictionary<string, string> all)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(all));
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>Windows' data protection for the current user (crypt32), without a package.</summary>
    private static class Dpapi
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Blob { public int Size; public IntPtr Data; }

        private const int UiForbidden = 0x1;

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptProtectData(ref Blob input, string? description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptUnprotectData(ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr memory);

        public static byte[] Protect(byte[] data) => Run(data, protect: true);
        public static byte[] Unprotect(byte[] data) => Run(data, protect: false);

        private static byte[] Run(byte[] data, bool protect)
        {
            var handle = GCHandle.Alloc(data, GCHandleType.Pinned);
            try
            {
                var input = new Blob { Size = data.Length, Data = handle.AddrOfPinnedObject() };
                var ok = protect
                    ? CryptProtectData(ref input, "MOD-AC2S Play", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, out var output)
                    : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, out output);
                if (!ok) throw new CryptographicException(protect ? "Windows could not protect the password." : "This password was saved by another Windows user or PC.");
                try
                {
                    var result = new byte[output.Size];
                    Marshal.Copy(output.Data, result, 0, output.Size);
                    return result;
                }
                finally { LocalFree(output.Data); }
            }
            finally { handle.Free(); }
        }
    }
}
