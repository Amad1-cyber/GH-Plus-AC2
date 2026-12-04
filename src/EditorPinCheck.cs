using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

// The World Craft editor PIN (0.5.4: shared by the launcher and the standalone World Craft app, which links this file).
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
    /// Kingsland's admin password (0.5.4; before it, an 8-digit PIN). Mod-AC2's own is kept only as a salted PBKDF2-SHA256 hash in
    /// src\EditorPin.cs, which the public source, the Server Tool and World Craft 1's download never carry. A build without that file
    /// (GH+ AC2) uses the host's own PIN, chosen at the first opening and kept on this PC (<see cref="HostEditorPin"/>).
    /// </summary>
    internal static bool VerifyPin(string pin)
    {
#if HAS_EDITOR_PIN
        try
        {
            var hash = Convert.FromBase64String(EditorPin.Hash);
            return hash.Length == 32 && pin.Length is > 0 and <= 128 && CryptographicOperations.FixedTimeEquals(
                Rfc2898DeriveBytes.Pbkdf2(pin, Convert.FromBase64String(EditorPin.Salt), EditorPin.Iterations, HashAlgorithmName.SHA256, 32), hash);
        }
        catch (FormatException) { return false; }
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
