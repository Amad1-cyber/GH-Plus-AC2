using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MODAC2.Online;
using MODAC2.Server;

namespace MODAC2.Player;

/// <summary>
/// The player's saved sign-in, on this PC only (<c>%LOCALAPPDATA%\MOD-AC2S Player\profile.json</c>). The account name, the world's
/// address and the game folder are kept plain; the password and the join link (which holds the world's access code) are sealed
/// twice: with AES-GCM under a key made from the PIN (PBKDF2-SHA256, <see cref="PinRounds"/> rounds), then with Windows' own
/// protection for this Windows user (DPAPI), so the file is useless on another PC or account, and on this one without the PIN.
/// <see cref="LockAfter"/> wrong PINs in a row lock it for <see cref="LockFor"/>; <see cref="ForgetAfter"/> forget the password
/// (the account itself lives on the world's server and is kept). Nothing here is ever sent anywhere: the server sees only the
/// sign-in proof the bridge makes from the password (see <see cref="AccountPasswords"/>).
/// </summary>
internal sealed class PlayerVault
{
    public const int PinMin = 4, PinMax = 8, PasswordMin = 8, PasswordMax = AccountPasswords.MaxLength;
    public const int PinRounds = 300_000, LockAfter = 5, ForgetAfter = 10;
    public static readonly TimeSpan LockFor = TimeSpan.FromMinutes(5);

    public sealed class Profile
    {
        public string Account { get; set; } = "";
        /// <summary>The world's address, for showing only (the link with its code is in the seal).</summary>
        public string World { get; set; } = "";
        public string GameFolder { get; set; } = "";
        public string Salt { get; set; } = "";
        /// <summary>The sealed password and link; empty after too many wrong PINs.</summary>
        public string Sealed { get; set; } = "";
        public DateTimeOffset Created { get; set; }
        public DateTimeOffset? LastPlayed { get; set; }
        public int FailedPins { get; set; }
        public DateTimeOffset? LockedUntil { get; set; }
    }

    /// <summary>What the seal holds.</summary>
    public sealed record Secret(string Password, string Link);

    public sealed class LockedException(string message) : Exception(message);
    public sealed class WrongPinException(string message) : Exception(message);

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };
    private readonly string _path;
    private readonly Func<DateTimeOffset> _now;

    public Profile? Current { get; private set; }

    /// <summary>The folder the sign-in is kept in (the Player's updates are downloaded into its "updates" folder).</summary>
    public string Folder => Path.GetDirectoryName(_path)!;

    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), PlayerInfo.Name);

    public PlayerVault(string? folder = null, Func<DateTimeOffset>? now = null)
    {
        _path = Path.Combine(folder ?? DefaultFolder, "profile.json");
        _now = now ?? (() => DateTimeOffset.UtcNow);
        if (File.Exists(_path))
            try { Current = JsonSerializer.Deserialize<Profile>(File.ReadAllText(_path)); }
            catch (JsonException) { Current = null; } // an unreadable profile is set up again
    }

    // ---------- what may be chosen ----------

    /// <summary>Null when the account name is usable (the game's own rule: 1-32 letters, digits, dot, dash, underscore; here at least 3).</summary>
    public static string? CheckAccount(string account) =>
        Regex.IsMatch(account, @"^[A-Za-z0-9_.\-]{3,32}$") ? null : "Account name: 3 to 32 letters, digits, dots, dashes or underscores.";

    public static string? CheckPassword(string password, string account)
    {
        if (password.Length is < PasswordMin or > PasswordMax) return $"Password: {PasswordMin} to {PasswordMax} characters.";
        if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit)) return "Password: use letters and at least one digit.";
        if (account.Length >= 3 && password.Contains(account, StringComparison.OrdinalIgnoreCase)) return "Password: do not include the account name.";
        return null;
    }

    public static string? CheckPin(string pin)
    {
        if (pin.Length is < PinMin or > PinMax || !pin.All(char.IsAsciiDigit)) return $"PIN: {PinMin} to {PinMax} digits.";
        if (pin.Distinct().Count() == 1) return "PIN: not one digit repeated.";
        var steps = pin.Zip(pin.Skip(1), (a, b) => b - a).Distinct().ToList();
        if (steps.Count == 1 && steps[0] is 1 or -1) return "PIN: not a run like 1234 or 4321.";
        return null;
    }

    /// <summary>
    /// Null when the world's link is usable: Kingsland at www.mod-ac2.net (<see cref="TunnelLink.SiteLink"/>), over an encrypted
    /// connection (TLS), or a world on this PC itself (for the host's own tests).
    /// </summary>
    public static string? CheckLink(string link, out Uri? endpoint)
    {
        endpoint = null;
        if (!TunnelLink.TryParse(link, out var parsed, out _))
            return TunnelLink.OpenEdition ? "World link: paste the whole link your host gave you (wss://…/b#code)." : "The world's link is not usable (wss://…/b#code).";
        if (!TunnelLink.IsAllowedWorld(parsed))
            return TunnelLink.OpenEdition ? "World link: only encrypted links (wss:// or https://) are accepted."
                                          : $"Encrypted sign-in uses Kingsland at {TunnelLink.SiteHost}. Use Direct Servers for an IP address.";
        endpoint = parsed;
        return null;
    }

    // ---------- the profile ----------

    public void Create(string account, string password, string pin, string link, string gameFolder)
    {
        if (CheckAccount(account) is { } a) throw new ArgumentException(a);
        if (CheckPassword(password, account) is { } p) throw new ArgumentException(p);
        if (CheckPin(pin) is { } n) throw new ArgumentException(n);
        if (CheckLink(link, out var endpoint) is { } l) throw new ArgumentException(l);
        var salt = RandomNumberGenerator.GetBytes(16);
        Current = new Profile
        {
            Account = account, World = endpoint!.Host, GameFolder = gameFolder, Salt = Convert.ToBase64String(salt),
            Sealed = Seal(new Secret(password, link.Trim()), pin, salt), Created = _now()
        };
        Save();
    }

    /// <summary>The password and link, for the PIN; throws <see cref="LockedException"/> or <see cref="WrongPinException"/>.</summary>
    public Secret Unlock(string pin)
    {
        var profile = Current ?? throw new InvalidOperationException("There is no saved sign-in.");
        var now = _now();
        if (profile.LockedUntil is { } until && until > now)
            throw new LockedException($"Too many wrong PINs. Try again in {Math.Ceiling((until - now).TotalMinutes):0} minute(s).");
        if (profile.Sealed.Length == 0) throw new LockedException("The saved password was forgotten after too many wrong PINs. Set up the sign-in again.");
        byte[] inner;
        try { inner = Dpapi.Unprotect(Convert.FromBase64String(profile.Sealed)); }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        { throw new LockedException("This sign-in was saved by another Windows user or on another PC. Set it up again."); }
        try
        {
            var secret = Open(inner, pin, Convert.FromBase64String(profile.Salt));
            profile.FailedPins = 0; profile.LockedUntil = null;
            Save();
            return secret;
        }
        catch (AuthenticationTagMismatchException)
        {
            profile.FailedPins++;
            if (profile.FailedPins >= ForgetAfter)
            {
                profile.Sealed = ""; profile.LockedUntil = null; Save();
                throw new WrongPinException($"Wrong PIN {ForgetAfter} times: the saved password is forgotten. Your account is kept; set up the sign-in again with your password.");
            }
            if (profile.FailedPins % LockAfter == 0) profile.LockedUntil = now + LockFor;
            Save();
            throw new WrongPinException(profile.FailedPins % LockAfter == 0
                ? $"Wrong PIN. Locked for {LockFor.TotalMinutes:0} minutes."
                : $"Wrong PIN ({LockAfter - profile.FailedPins % LockAfter} more before a {LockFor.TotalMinutes:0}-minute lock).");
        }
    }

    public void ChangePin(string oldPin, string newPin)
    {
        if (CheckPin(newPin) is { } problem) throw new ArgumentException(problem);
        var secret = Unlock(oldPin);
        var salt = RandomNumberGenerator.GetBytes(16);
        Current!.Salt = Convert.ToBase64String(salt);
        Current.Sealed = Seal(secret, newPin, salt);
        Save();
    }

    /// <summary>
    /// After the world changed the account's password (account grade 3): the saved sign-in holds the new password from now on, sealed with the same PIN
    /// again (the world's link stays). Throws like <see cref="Unlock"/> for a wrong PIN, and <see cref="ArgumentException"/> for a password the Player does not accept.
    /// </summary>
    public void ReplacePassword(string pin, string newPassword)
    {
        var profile = Current ?? throw new InvalidOperationException("There is no saved sign-in.");
        if (CheckPassword(newPassword, profile.Account) is { } problem) throw new ArgumentException(problem);
        var secret = Unlock(pin);
        var salt = RandomNumberGenerator.GetBytes(16);
        var sealedSecret = Seal(secret with { Password = newPassword }, pin, salt); // made before anything is changed: a failure leaves the old sign-in as it was
        profile.Salt = Convert.ToBase64String(salt);
        profile.Sealed = sealedSecret;
        Save();
    }

    /// <summary>After a forgotten password: seal it again (the account and world stay).</summary>
    public void Reseal(string password, string pin, string link)
    {
        var profile = Current ?? throw new InvalidOperationException("There is no saved sign-in.");
        if (CheckPassword(password, profile.Account) is { } p) throw new ArgumentException(p);
        if (CheckPin(pin) is { } n) throw new ArgumentException(n);
        if (CheckLink(link, out var endpoint) is { } l) throw new ArgumentException(l);
        var salt = RandomNumberGenerator.GetBytes(16);
        profile.Salt = Convert.ToBase64String(salt);
        profile.Sealed = Seal(new Secret(password, link.Trim()), pin, salt);
        profile.World = endpoint!.Host; profile.FailedPins = 0; profile.LockedUntil = null;
        Save();
    }

    public void Played() { if (Current is { } profile) { profile.LastPlayed = _now(); Save(); } }

    public void SetGameFolder(string folder) { if (Current is { } profile) { profile.GameFolder = folder; Save(); } }

    /// <summary>Forgets the saved sign-in on this PC (the account on the server is not touched).</summary>
    public void Forget()
    {
        Current = null;
        if (File.Exists(_path)) File.Delete(_path);
    }

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(Current, Indented));
        File.Move(temporary, _path, overwrite: true);
    }

    // ---------- the seal ----------

    private static byte[] PinKey(string pin, byte[] salt) => Rfc2898DeriveBytes.Pbkdf2(pin, salt, PinRounds, HashAlgorithmName.SHA256, 32);

    private static string Seal(Secret secret, string pin, byte[] salt)
    {
        var plain = JsonSerializer.SerializeToUtf8Bytes(secret);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var tag = new byte[16];
        var cipher = new byte[plain.Length];
        using (var aes = new AesGcm(PinKey(pin, salt), 16)) aes.Encrypt(nonce, plain, cipher, tag);
        CryptographicOperations.ZeroMemory(plain);
        return Convert.ToBase64String(Dpapi.Protect([.. nonce, .. tag, .. cipher]));
    }

    /// <summary>The PIN's layer: a wrong PIN fails the AES-GCM tag (<see cref="AuthenticationTagMismatchException"/>).</summary>
    private static Secret Open(byte[] inner, string pin, byte[] salt)
    {
        if (inner.Length < 28) throw new AuthenticationTagMismatchException();
        var plain = new byte[inner.Length - 28];
        using (var aes = new AesGcm(PinKey(pin, salt), 16)) aes.Decrypt(inner.AsSpan(0, 12), inner.AsSpan(28), inner.AsSpan(12, 16), plain);
        try { return JsonSerializer.Deserialize<Secret>(plain) ?? throw new AuthenticationTagMismatchException(); }
        finally { CryptographicOperations.ZeroMemory(plain); }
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
                    ? CryptProtectData(ref input, "MOD-AC2S Player", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, out var output)
                    : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, out output);
                if (!ok) throw new CryptographicException(protect ? "Windows could not protect the sign-in." : "This sign-in was saved by another Windows user or PC.");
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
