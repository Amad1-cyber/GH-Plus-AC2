using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace MODAC2.Player;

/// <summary>
/// How many players are in Kingsland right now (2 December 2026, your "add players online addition to the player, how many are online"): the site's <c>/status</c> says
/// whether the world answers and, from the host's bridge, how many accounts are signed in. The Player shows it beside the world's name and asks again each minute.
/// </summary>
internal static class OnlineStatus
{
    public sealed record Status(bool Online, int? Players);

    /// <summary>Reads the site's answer ({"world":"Kingsland","online":true,"players":3}); null when it is not one.</summary>
    public static Status? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("online", out var online) || online.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return null;
            int? players = root.TryGetProperty("players", out var count) && count.ValueKind == JsonValueKind.Number && count.TryGetInt32(out var n) && n is >= 0 and < 10000 ? n : null;
            return new Status(online.GetBoolean(), players);
        }
        catch (JsonException) { return null; }
    }

    /// <summary>The world's connection status or online count, displayed beside its name.</summary>
    public static string Describe(Status? status) => status switch
    {
        null => "Status unavailable",
        { Online: false } => "Offline right now",
        { Players: 0 } => "Nobody online yet",
        { Players: 1 } => "1 player online",
        { Players: { } n } => $"{n} players online",
        _ => "Online"
    };

    /// <summary>Asks the site (null when it cannot be reached or does not answer in time).</summary>
    public static async Task<Status?> FetchAsync(string siteHost, CancellationToken cancel)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 16 * 1024 };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://{siteHost}/status");
            request.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };
            using var response = await http.SendAsync(request, cancel);
            return response.IsSuccessStatusCode ? Parse(await response.Content.ReadAsStringAsync(cancel)) : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or IOException) { return null; }
    }
}
