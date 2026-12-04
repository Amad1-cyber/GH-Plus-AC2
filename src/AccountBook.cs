using System.Text.Json;
using System.Text.Json.Serialization;

namespace MODAC2;

/// <summary>
/// The accounts this PC has played with (0.4.67, your "add to the MODAC2 GUI launcher, what accounts have been used in the past,
/// dialog, pick which one to use, with saved password or unsaved passwords + saved usernames"). Only the names, when each was
/// last used and whether its password is to be remembered are kept here, in %LOCALAPPDATA%\MOD-AC2S\accounts.json (never in
/// OneDrive); a remembered password stays sealed for this Windows user in <see cref="HostSignIn"/>. The account in the
/// launcher's settings is always one of them.
/// </summary>
internal static class AccountBook
{
    internal sealed class Entry
    {
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("lastUsed")] public DateTimeOffset? LastUsed { get; set; }
        /// <summary>Whether a password that signs in is remembered on this PC (the launcher always did, so: yes unless chosen otherwise).</summary>
        [JsonPropertyName("rememberPassword")] public bool RememberPassword { get; set; } = true;
    }

    internal sealed class Book
    {
        [JsonPropertyName("accounts")] public List<Entry> Accounts { get; set; } = new();
        /// <summary>Whether Play asks which account to use when there is more than one.</summary>
        [JsonPropertyName("askAtPlay")] public bool AskAtPlay { get; set; } = true;
    }

    private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppInfo.Name, "accounts.json");

    /// <summary>The book, most recently used first (an unreadable file gives an empty one rather than a guess).</summary>
    internal static Book Load() => Load(FilePath);

    internal static Book Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new Book();
            var book = JsonSerializer.Deserialize<Book>(File.ReadAllText(path)) ?? new Book();
            book.Accounts = book.Accounts.Where(a => IsName(a.Name))
                .GroupBy(a => a.Name.Trim(), StringComparer.OrdinalIgnoreCase).Select(g => g.OrderByDescending(a => a.LastUsed).First())
                .OrderByDescending(a => a.LastUsed ?? DateTimeOffset.MinValue).ToList();
            return book;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new Book(); }
    }

    internal static void Save(Book book) => Save(FilePath, book);

    internal static void Save(string path, Book book)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(book, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>An account name the launcher accepts (1-32 letters, digits, dot, dash or underscore).</summary>
    internal static bool IsName(string? name) =>
        name is not null && System.Text.RegularExpressions.Regex.IsMatch(name.Trim(), @"^[A-Za-z0-9_.\-]{1,32}$");

    /// <summary>The account's entry, added when it is new.</summary>
    internal static Entry Of(Book book, string name)
    {
        var entry = book.Accounts.FirstOrDefault(a => a.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
        if (entry is null) { entry = new Entry { Name = name.Trim() }; book.Accounts.Add(entry); }
        return entry;
    }

    /// <summary>Notes that an account was just used (signed in, or chosen to play), saving the book; a failure only means the
    /// list misses it.</summary>
    internal static void Used(string name)
    {
        if (!IsName(name)) return;
        try { var book = Load(); Of(book, name).LastUsed = DateTimeOffset.Now; Save(book); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Whether a password that signs this account in is remembered on this PC.</summary>
    internal static bool RemembersPassword(string name) =>
        Load().Accounts.FirstOrDefault(a => a.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase))?.RememberPassword ?? true;
}
