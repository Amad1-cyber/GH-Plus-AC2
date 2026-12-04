using AC2RE.Definitions;

namespace GameplayReplay;

/// <summary>
/// The icon each item's installed definition names (its weenie description's IconID), read from the game's own files, so a
/// test can check what the server sends against the data and not against a copy kept in the test.
/// </summary>
internal sealed class ItemIcons : IDisposable
{
    private const uint QuestionMark = 0x4100034B;
    private readonly DatReader _portal;
    private readonly Dictionary<uint, uint> _cache = new();

    public ItemIcons(string gameDirectory) => _portal = new DatReader(Path.Combine(gameDirectory, "portal.dat"));

    /// <summary>The icon data id of an item entity, or 0 when its definition has none.</summary>
    public uint For(uint entity)
    {
        if (_cache.TryGetValue(entity, out var icon)) return icon;
        icon = 0;
        var id = new DataId(0x81000000 | (entity & 0xFFFFFF));
        if (_portal.contains(id))
            try { icon = new CBaseQualities(new AC2Reader(new MemoryStream(_portal.readFileBytes(id)))).weenieDesc?.iconDid.id ?? 0; }
            catch (Exception) { /* an unreadable definition has no icon to expect */ }
        return _cache[entity] = icon;
    }

    /// <summary>The hand profile an item's installed definition gives: valid slots (0x113), preferred slot (0x11A), primary and secondary holding locations (0x114, 0x115).</summary>
    public (uint Valid, uint Preferred, uint Primary, uint Secondary) Hand(uint entity)
    {
        var id = new DataId(0x81000000 | (entity & 0xFFFFFF));
        if (!_portal.contains(id)) return default;
        var ints = new CBaseQualities(new AC2Reader(new MemoryStream(_portal.readFileBytes(id)))).ints;
        uint Stat(uint key) => ints != null && ints.TryGetValue((IntStat)key, out var v) ? (uint)v : 0;
        return (Stat(0x113), Stat(0x11A), Stat(0x114), Stat(0x115));
    }

    /// <summary>Whether every item packet in <paramref name="messages"/> (with ids in <paramref name="idSpace"/>) carries exactly the icon its definition names.</summary>
    public (int Checked, int Wrong) Verify(IEnumerable<byte[]> messages, uint idSpace)
    {
        int checkedCount = 0, wrong = 0;
        foreach (var p in messages.Where(p => p.Length >= 48 && BitConverter.ToUInt32(p, 0) == Wire.CreateObject && BitConverter.ToUInt64(p, 4) >> 48 == idSpace))
        {
            var (flags, entity, icon) = Wire.ItemWeenie(p);
            checkedCount++;
            var expected = For(entity);
            // Where the definition has only the game's question mark, the server lends a look-alike's picture (0.4.92, ItemIcons.cs):
            // any other picture the installed data holds.
            var lent = expected == QuestionMark && icon != QuestionMark && icon != 0 && _portal.contains(new DataId(icon));
            if (expected == 0 || (flags & 0x10) == 0 || (icon != expected && !lent)) wrong++;
        }
        return (checkedCount, wrong);
    }

    public void Dispose() => _portal.Dispose();
}
