// SPDX-License-Identifier: AGPL-3.0-only
// The field names follow AC2RE's CEnvCell; the 2002 layout was read from the installed cell_1.dat (see CLIENT-NOTES-2002.md).
using AC2RE.Definitions;

namespace MODAC2.Server;

/// <summary>
/// The rooms of the dungeons, from the installed cell_1.dat. A dungeon is the indoor cells (0x100 and up) of one landblock;
/// their positions share the landblock's frame (placements lie a median 21 m from their own room's origin, 120 m from the
/// frame's), so two rooms of one dungeon can be measured against each other. Each room's record names the rooms seen from
/// it (its stab list), which stands in for line of sight: a creature notices a player in another room only if it can see
/// that room. The 2002 record is <c>[cell id][origin x y z][rotation w x y z][flags][environment][n doorways, each
/// [polygon][other room | other doorway &lt;&lt; 16]][n visible rooms, u16 each, aligned][n shared rooms, u16 each,
/// aligned]</c>, then the room's static objects (flag 2) and properties (flag 4), which are not needed here.
/// </summary>
internal sealed class DungeonCells
{
    private readonly Dictionary<uint, Room> _rooms = new();

    /// <summary>One room: its origin in the landblock's frame, the rooms its doorways open into and the rooms seen from it.</summary>
    internal sealed record Room(uint Cell, float X, float Y, float Z, HashSet<uint> Doorways, HashSet<uint> Visible);

    public int Count => _rooms.Count;

    public static bool IsIndoor(uint cell) => OutdoorGrid.IsIndoor(cell);

    /// <summary>Both cells are rooms of the same dungeon (indoor cells of one landblock).</summary>
    public static bool SameDungeon(uint a, uint b) => OutdoorGrid.SameDungeon(a, b);

    public Room? this[uint cell] => _rooms.GetValueOrDefault(cell);

    /// <summary>Whether <paramref name="to"/> can be seen from <paramref name="from"/>: the same room, or a room of the same
    /// dungeon that the room's record lists as seen from it (either way round).</summary>
    public bool Sees(uint from, uint to)
    {
        if (from == to) return true;
        if (!SameDungeon(from, to)) return false;
        return _rooms.TryGetValue(from, out var room) && room.Visible.Contains(to)
               || _rooms.TryGetValue(to, out var other) && other.Visible.Contains(from);
    }

    /// <summary>Reads every room of the given landblocks (the top 16 bits of a cell id) that the installed data has.</summary>
    public static DungeonCells Load(DatReader cells, IEnumerable<uint> landblocks)
    {
        var wanted = landblocks.ToHashSet();
        var dungeons = new DungeonCells();
        foreach (var id in cells.dids.Where(d => wanted.Contains(d.id >> 16) && IsIndoor(d.id)).Select(d => d.id).ToList())
            if (Read(cells.readFileBytes(new DataId(id)), id) is { } room) dungeons._rooms[id] = room;
        return dungeons;
    }

    /// <summary>One room record in the 2002 layout, or null when it is not laid out that way.</summary>
    internal static Room? Read(byte[] record, uint expectedId)
    {
        try
        {
            using var data = new BinaryReader(new MemoryStream(record));
            if (data.ReadUInt32() != expectedId) return null;
            float x = data.ReadSingle(), y = data.ReadSingle(), z = data.ReadSingle();
            for (var i = 0; i < 4; i++) data.ReadSingle();
            data.ReadUInt32(); data.ReadUInt32(); // flags, environment
            var block = expectedId & 0xFFFF0000;
            var doorwayCount = data.ReadUInt32();
            if (doorwayCount > 64) return null;
            var doorways = new HashSet<uint>();
            for (var i = 0; i < doorwayCount; i++)
            {
                data.ReadUInt32();
                var other = data.ReadUInt32() & 0xFFFF;
                if (other >= 0x100) doorways.Add(block | other);
            }
            var visibleCount = data.ReadUInt32();
            if (visibleCount > 4096) return null;
            var visible = new HashSet<uint>();
            for (var i = 0; i < visibleCount; i++) visible.Add(block | data.ReadUInt16());
            while (data.BaseStream.Position % 4 != 0) data.ReadByte();
            if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z)) return null;
            return new Room(expectedId, x, y, z, doorways, visible);
        }
        catch (EndOfStreamException) { return null; }
    }
}
