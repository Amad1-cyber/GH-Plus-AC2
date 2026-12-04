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
    private static readonly HashSet<uint> ArmouryBases = MODAC2.WorldCraft.ArmouryCatalog.All.Select(a => a.Base).ToHashSet();
    /// <summary>The slot pictures the armoury lends its pieces (ArmouryGameplay.ActivateArmoury: helm, pauldron, breastplate, leggings,
    /// boots, gauntlet, kite shield, sword, and the vest for soft hauberks).</summary>
    private static readonly HashSet<uint> ArmouryIcons = [0x41005347, 0x41005348, 0x41000694, 0x41000682, 0x410048D0, 0x410005C1, 0x410009C6, 0x41004430, 0x41001A98];

    /// <summary>Each wrong picture found by <see cref="Verify"/>: the entity, the icon sent and the one its definition names.</summary>
    public List<string> Problems { get; } = new();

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
            // Kingsland's armoury (0.4.77) makes its pieces on a native base entity (its helms, hoods and hats on the Toadfang Earring,
            // ArmouryCatalog.HeadgearBase) and gives each the picture of its slot (ArmouryGameplay.cs, 0.4.92); a corpse can drop one.
            var armoury = ArmouryBases.Contains(entity) && ArmouryIcons.Contains(icon);
            if (expected == 0 || (flags & 0x10) == 0 || (icon != expected && !lent && !armoury))
            {
                wrong++;
                Problems.Add($"entity 0x{entity:X8}: icon 0x{icon:X8}, its definition names 0x{expected:X8}{((flags & 0x10) == 0 ? ", no icon flag" : "")}");
            }
        }
        return (checkedCount, wrong);
    }

    public void Dispose() => _portal.Dispose();
}
