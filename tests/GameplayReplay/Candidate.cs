using System.Globalization;
using System.Text.Json;

namespace GameplayReplay;

/// <summary>A creature placement from the packaged world content that the scenario can try to fight.</summary>
internal sealed record Candidate(ulong Iid, uint Entity, uint Cell, float X, float Y, float Z,
    uint Health, uint Damage, uint Level, uint Xp)
{
    /// <summary>
    /// Placements whose creature has a combat profile and an observed loot table, weakest first, so a
    /// level 1 character can win. Whether the installed game data loads each one is decided by the server.
    /// </summary>
    public static List<Candidate> Load(string worldJson, bool onlyUseful = true)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(worldJson));
        static string? S(JsonElement row, string key) => row.TryGetProperty(key, out var v) && v.ValueKind != JsonValueKind.Null ? v.ToString() : null;
        static uint Hex(string? v) => Convert.ToUInt32((v ?? "0").Replace("0x", ""), 16);
        static uint Dec(JsonElement row, string key, uint fallback) => uint.TryParse(S(row, key), out var v) ? v : fallback;
        static float Num(JsonElement row, string key) => float.Parse(S(row, key)!, CultureInfo.InvariantCulture);

        var loot = doc.RootElement.GetProperty("lootBundles").EnumerateArray().Select(r => Hex(S(r, "monster"))).ToHashSet();
        var profiles = doc.RootElement.GetProperty("creatures").EnumerateArray()
            .Where(r => S(r, "entity") is { Length: > 0 })
            .GroupBy(r => Hex(S(r, "entity"))).ToDictionary(g => g.Key, g => g.Last());

        var list = new List<Candidate>();
        foreach (var row in doc.RootElement.GetProperty("objects").EnumerateArray())
        {
            var entity = Hex(S(row, "entity"));
            if (!loot.Contains(entity) || !profiles.TryGetValue(entity, out var profile)) continue;
            var health = Math.Max(1, Dec(profile, "health", 100));
            var damage = Dec(profile, "damage", 5);
            var xp = Dec(profile, "xp", 10);
            var level = Dec(profile, "level", 0);
            if (onlyUseful && (level == 0 || health < 20 || health > 120 || damage > 20 || xp == 0)) continue;
            var x = Num(row, "x"); var y = Num(row, "y"); var z = Num(row, "z");
            if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z)) continue;
            list.Add(new Candidate(Convert.ToUInt64(S(row, "iid")!.Replace("0x", ""), 16), entity, Hex(S(row, "cell")),
                x, y, z, health, damage, level, xp));
        }
        return list.OrderBy(c => c.Health).ThenBy(c => c.Damage).ThenBy(c => c.Entity).ToList();
    }
}
