using System.Globalization;
using System.Text.Json;
using AC2RE.Definitions;
using StringInfo = AC2RE.Definitions.StringInfo;

namespace GameplayReplay;

/// <summary>
/// Towns and dungeons on the 2002 data. The 2002 release has no vendors, trainers or citizens; its NPCs are teaching stones,
/// kingdom stones, altars, shrines and a few named characters, placed now where the captures saw them and saying their own
/// text from the game data. A dungeon is the rooms of one landblock, which share its frame: a creature in one room is shown
/// to, notices and chases a player in another room it can see (its room's stab list in cell_1.dat), and not one in a room it
/// cannot see. Everything the scenario expects is read from the installed data with the server's own readers.
/// </summary>
internal static class PlacesScenario
{
    private static string? S(JsonElement row, string key) => row.TryGetProperty(key, out var v) && v.ValueKind != JsonValueKind.Null ? v.ToString() : null;
    private static uint Hex(string? v) => Convert.ToUInt32((v ?? "0").Replace("0x", ""), 16);
    private static ulong LongHex(string? v) => Convert.ToUInt64((v ?? "0").Replace("0x", ""), 16);
    private static float Num(JsonElement row, string key) =>
        float.TryParse(S(row, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : float.NaN;

    private sealed record Spot(ulong Iid, uint Entity, uint Cell, float X, float Y, float Z, string Name);

    public static int Run(int port, string worldPath, string gameDirectory)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        void Note(string what) => Console.WriteLine($"      {what}");

        using var portal = new DatReader(Path.Combine(gameDirectory, "portal.dat"));
        using var cells = new DatReader(Path.Combine(gameDirectory, "cell_1.dat"));
        using var language = new DatReader(Path.Combine(gameDirectory, "local_English.dat"));
        var tables = new Dictionary<uint, StringTable?>();
        string Text(StringInfo? info)
        {
            if (info is null) return "";
            if (info.literalValue is not null) return info.literalValue;
            if (!tables.TryGetValue(info.tableDid.id, out var table))
            {
                table = null;
                if (language.contains(info.tableDid))
                    try { using var r = new AC2Reader(new MemoryStream(language.readFileBytes(info.tableDid))); table = new StringTable(r); } catch { }
                tables[info.tableDid.id] = table;
            }
            var text = table?.strings.GetValueOrDefault(info.stringId)?.strings.FirstOrDefault() ?? "";
            return System.Text.RegularExpressions.Regex.Replace(text, @"\s*\[[A-Za-z]{1,4}\]", "").Trim();
        }
        var qualities = new Dictionary<uint, CBaseQualities?>();
        CBaseQualities? Quality(uint entity)
        {
            if (qualities.TryGetValue(entity, out var q)) return q;
            q = null;
            var id = new DataId(0x81000000 | (entity & 0xFFFFFF));
            if (portal.contains(id)) try { using var r = new AC2Reader(new MemoryStream(portal.readFileBytes(id))); q = new CBaseQualities(r); } catch { }
            return qualities[entity] = q;
        }
        uint TypeOf(uint entity) => Quality(entity)?.ints?.TryGetValue((IntStat)0x14, out var t) == true && t > 0 ? (uint)t : 1;
        bool CellExists(uint cell) => cells.contains(new DataId((cell & 0xFFFF) < 0x100 ? (cell & 0xFFFF0000) | 0xFFFF : cell));

        using var doc = JsonDocument.Parse(File.ReadAllBytes(worldPath));
        var seen = new HashSet<ulong>();
        IEnumerable<Spot> Rows(string key)
        {
            foreach (var row in doc.RootElement.GetProperty(key).EnumerateArray())
            {
                var entity = Hex(S(row, "entity")); var cell = Hex(S(row, "cell"));
                var x = Num(row, "x"); var y = Num(row, "y"); var z = Num(row, "z");
                if (!portal.contains(new DataId(entity)) || !CellExists(cell) || Quality(entity) is null ||
                    !float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z)) continue;
                yield return new Spot(LongHex(S(row, "iid")), entity, cell, x, y, z, Text(Quality(entity)!.weenieDesc?.name));
            }
        }
        static float Dist(Spot a, float x, float y, float z) => MathF.Sqrt((a.X - x) * (a.X - x) + (a.Y - y) * (a.Y - y) + (a.Z - z) * (a.Z - z));

        // ---- a kingdom stone near the Lugian start, from the captures ------------------------------------------------
        const uint LugianStart = 0x58740039; const float StartX = 147.7f, StartY = 15.1f;
        float FromStart(Spot s) => MathF.Sqrt(MathF.Pow(s.X - StartX + ((int)(s.Cell >> 24) - (int)(LugianStart >> 24)) * 160, 2) +
                                              MathF.Pow(s.Y - StartY + ((int)((s.Cell >> 16) & 255) - (int)((LugianStart >> 16) & 255)) * 160, 2));
        // The server keeps the first row for an id and the first object of a kind at a place (3 m), in file order.
        var places = new HashSet<(uint, uint, int, int, int)>();
        var stones = Rows("capturedObjects").Where(s => seen.Add(s.Iid) && places.Add((s.Entity, s.Cell, (int)(s.X / 3), (int)(s.Y / 3), (int)(s.Z / 3))))
            .Where(s => s.Name == "Kingdom Stone" && (s.Cell & 0xFFFF) is > 0 and <= 64)
            .Where(s => (TypeOf(s.Entity) & 0xFFFF) == 0x4F && (TypeOf(s.Entity) & 0xFFFF0000) != 0x10000).OrderBy(FromStart).ToList();
        var stone = stones.FirstOrDefault();
        var lore = stone is null ? "" : Quality(stone.Entity)?.stringInfos?.TryGetValue((StringInfoStat)258, out var info) == true ? Text(info) : "";
        Check(stone is not null && lore.Length > 0,
            stone is null ? "the captures place a Kingdom Stone the 2002 data has" :
                $"the captures place a Kingdom Stone {FromStart(stone):0} m from the Lugian start (0x{stone.Iid:X16}), whose installed text is \"{lore}\"");

        // ---- an NPC whose captured look the 2002 data lacks: the server draws it with its own installed look ----------
        // (A later client drew some 2002 objects with models the 2002 game does not have.) Its id must be its row's own: the
        // first row for an id wins, and the first object of a kind at a place.
        var idCounts = doc.RootElement.GetProperty("capturedObjects").EnumerateArray().Concat(doc.RootElement.GetProperty("objects").EnumerateArray())
            .GroupBy(r => LongHex(S(r, "iid"))).ToDictionary(g => g.Key, g => g.Count());
        Spot? stranger = null;
        foreach (var row in doc.RootElement.GetProperty("capturedObjects").EnumerateArray())
        {
            var entity = Hex(S(row, "entity")); var cell = Hex(S(row, "cell")); var iid = LongHex(S(row, "iid"));
            var x = Num(row, "x"); var y = Num(row, "y"); var z = Num(row, "z");
            if (idCounts.GetValueOrDefault(iid) != 1 || (cell & 0xFFFF) is 0 or > 64 || !float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z)) continue;
            if (portal.contains(new DataId(Hex(S(row, "visual")))) || !portal.contains(new DataId(entity)) || !CellExists(cell) || Quality(entity) is null) continue;
            var type = TypeOf(entity);
            if ((type & 0xFFFF) != 0x4F || (type & 0xFFFF0000) == 0x10000) continue;
            stranger = new Spot(iid, entity, cell, x, y, z, Text(Quality(entity)!.weenieDesc?.name));
            break;
        }
        Check(stranger is not null, stranger is null ? "the captures place an NPC whose captured look the 2002 data lacks" :
            $"the captures place {stranger.Name} (0x{stranger.Iid:X16}) with a look the 2002 data lacks");

        // ---- a dungeon creature, a room it sees and one it does not --------------------------------------------------
        var profiles = doc.RootElement.GetProperty("creatures").EnumerateArray().Where(r => S(r, "entity") is { Length: > 0 })
            .GroupBy(r => Hex(S(r, "entity"))).ToDictionary(g => g.Key, g => g.Last());
        var rooms = new Dictionary<uint, MODAC2.Server.DungeonCells.Room?>();
        MODAC2.Server.DungeonCells.Room? Room(uint cell)
        {
            if (rooms.TryGetValue(cell, out var room)) return room;
            room = cells.contains(new DataId(cell)) ? MODAC2.Server.DungeonCells.Read(cells.readFileBytes(new DataId(cell)), cell) : null;
            return rooms[cell] = room;
        }
        bool Sees(uint a, uint b) => a == b || Room(a)?.Visible.Contains(b) == true || Room(b)?.Visible.Contains(a) == true;
        // The chase: a creature that would attack a level 1 character, and a room its room sees, within its perception and
        // on about the same floor. The control: any such creature and a room its room does not see, within its perception
        // at any height (above or below, through rock); the dungeon's records decide which rooms see which.
        (Spot Creature, float Perception, MODAC2.Server.DungeonCells.Room Seen)? plan = null;
        (Spot Creature, float Perception, MODAC2.Server.DungeonCells.Room Unseen)? control = null;
        seen.Clear();
        foreach (var c in Rows("objects"))
        {
            if (plan is not null && control is not null) break;
            if (!seen.Add(c.Iid) || !MODAC2.Server.OutdoorGrid.IsIndoor(c.Cell) || TypeOf(c.Entity) is var t && !((t & 0xFFFF0000) == 0x10000 && (t & 0xFFFF) == 0x4F)) continue;
            if (!profiles.TryGetValue(c.Entity, out var profile) || !uint.TryParse(S(profile, "level"), out var level) || level > 3) continue;
            var perception = Num(profile, "perception");
            if (!(perception >= 8) || Room(c.Cell) is not { } home) continue;
            if (plan is null && perception >= 12 &&
                home.Visible.Where(v => v != c.Cell).Select(Room).OfType<MODAC2.Server.DungeonCells.Room>()
                    .FirstOrDefault(r => Dist(c, r.X, r.Y, r.Z) is var d && d > 7 && d < perception - 2 && MathF.Abs(r.Z - c.Z) < 4) is { } seenRoom)
                plan = (c, perception, seenRoom);
            if (control is null &&
                cells.dids.Where(d => d.id >> 16 == c.Cell >> 16 && MODAC2.Server.OutdoorGrid.IsIndoor(d.id) && !Sees(c.Cell, d.id))
                    .Select(d => Room(d.id)).OfType<MODAC2.Server.DungeonCells.Room>()
                    .FirstOrDefault(r => Dist(c, r.X, r.Y, r.Z) is var d && d > 5 && d < perception - 1) is { } unseenRoom)
                control = (c, perception, unseenRoom);
        }
        Check(plan is not null, plan is not { } p0 ? "the data has a dungeon creature with a room it can see in its perception" :
            $"dungeon creature {p0.Creature.Name} 0x{p0.Creature.Iid:X16} in room 0x{p0.Creature.Cell:X8} (perception {p0.Perception} m); " +
            $"room 0x{p0.Seen.Cell:X8} is seen from it, {Dist(p0.Creature, p0.Seen.X, p0.Seen.Y, p0.Seen.Z):0.0} m away");
        if (control is { } k0)
            Note($"control: {k0.Creature.Name} 0x{k0.Creature.Iid:X16} in room 0x{k0.Creature.Cell:X8} (perception {k0.Perception} m) does not see room 0x{k0.Unseen.Cell:X8}, {Dist(k0.Creature, k0.Unseen.X, k0.Unseen.Y, k0.Unseen.Z):0.0} m away");
        else Note("no dungeon creature in the installed data has a room it cannot see within its perception (their rooms' sight " +
                  "lists cover everything that near), so the sight rule changes nothing with this data and is not exercised here");

        using var client = new ReplayClient(port);
        var error = client.Connect();
        Check(error is null, "login and the character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return failures + 1;
        var id = client.CreateCharacter("Wayfarer");
        Check(id.id != 0 && client.EnterWorld(id), "a level 1 character is created and enters the world");
        if (id.id == 0) return failures + 1;
        var arrived = DateTime.UtcNow;
        client.SceneRenderingComplete(); client.Collect(0.5); client.Drain();
        bool Created(ulong iid) => client.Inbox.Any(m => m.Length > 80 && BitConverter.ToUInt32(m, 0) == Wire.CreateObject && BitConverter.ToUInt64(m, 4) == iid);

        if (stone is not null)
        {
            client.SendPosition(stone.Cell, stone.X + 2f, stone.Y, stone.Z);
            Check(client.WaitFor(() => Created(stone.Iid), 5), "walking up to it, the server shows the stone");
            var made = client.Inbox.LastOrDefault(m => m.Length > 80 && BitConverter.ToUInt32(m, 0) == Wire.CreateObject && BitConverter.ToUInt64(m, 4) == stone.Iid);
            if (made is not null)
                Check(BitConverter.ToUInt32(made, 76) == stone.Entity && portal.contains(new DataId(BitConverter.ToUInt32(made, 16))),
                    $"as the 2002 Kingdom Stone (entity 0x{BitConverter.ToUInt32(made, 76):X8}), drawn with a model the 2002 data has (0x{BitConverter.ToUInt32(made, 16):X8})");
            client.Drain();
            client.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(stone.Iid));
            client.WaitFor(() => Wire.ExamineProfiles(client.Inbox).Any(), 3);
            var profile = Wire.ExamineProfiles(client.Inbox).FirstOrDefault();
            Check(profile.WellFormed && profile.Texts.Contains(lore), $"examining it shows its own text ({string.Join(" | ", profile.Texts?.Skip(1) ?? [])})");
            client.Drain();
            client.Script(Wire.UseRequest, Wire.UseObject(stone.Iid, id.id));
            // Since 0.4.75 a stone also offers an unpledged character its kingdom (KingdomGameplay.UseKingdomShrine), after its own words; a character under level 10 is told what the 2002 game says (0.4.93).
            Check(client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.StartsWith($"Kingdom Stone: {lore} ") && (t.Contains("Say @pledge here") || t.Contains("You must be at least level 10 to join a Kingdom."))), 3),
                $"using it says it, in the stone's own words, then offers its kingdom (\"{Wire.Chats(client.Inbox).FirstOrDefault()}\")");
        }

        if (stranger is not null)
        {
            client.Drain();
            client.SendPosition(stranger.Cell, stranger.X + 2f, stranger.Y, stranger.Z);
            Check(client.WaitFor(() => Created(stranger.Iid), 5), $"walking up to {stranger.Name}, the server shows it");
            var made = client.Inbox.LastOrDefault(m => m.Length > 80 && BitConverter.ToUInt32(m, 0) == Wire.CreateObject && BitConverter.ToUInt64(m, 4) == stranger.Iid);
            if (made is not null)
                Check(BitConverter.ToUInt32(made, 76) == stranger.Entity && portal.contains(new DataId(BitConverter.ToUInt32(made, 16))),
                    $"drawn with its own installed look, a model the 2002 data has (0x{BitConverter.ToUInt32(made, 16):X8})");
            client.Drain();
        }

        // ---- stepping into a building: the street stays in sight ------------------------------------------------------
        // A building's rooms are indoor cells of the town's own landblock and share its frame (unlike a dungeon's), so going in
        // must not take away the people, creatures and portals outside (until 0.4.24 it took away everything).
        client.SendPosition(0x75B90031, 131f, 13.5f, 126.6f);
        client.Collect(2.0); client.Drain();
        var arwic = client.Transcript.Select(Wire.Description).OfType<Wire.Described>().Where(d => d.Cell >> 16 == 0x75B9).ToArray();
        var guard = arwic.LastOrDefault(d => d.Id == 0x8140D80000000001);
        var spring = arwic.LastOrDefault(d => d.Id == 0x8140F60000010000);
        Check(guard.Cell == 0x75B90031 && MODAC2.Server.OutdoorGrid.IsOutdoor(spring.Cell) && spring.Cell != guard.Cell &&
            MathF.Pow(spring.X - guard.X, 2) + MathF.Pow(spring.Y - guard.Y, 2) > 6 * 6,
            "Arwic still shows the Shelter Guard at human arrival and the harvestable Acid Spring outside that cell, more than six metres from the guard");
        var outsideShown = client.Transcript.Where(m => m.Length > 80 && BitConverter.ToUInt32(m, 0) == Wire.CreateObject)
            .Select(m => BitConverter.ToUInt64(m, 4)).Where(i => i >> 48 == 0x8140).Distinct().Count();
        client.SendPosition(0x75B90100, 131f, 13.5f, 126.6f, exactCell: true);
        client.Collect(2.5);
        var dropped = Wire.DestroyedIds(client.Inbox).Distinct().Count();
        Check(outsideShown > 0 && dropped == 0,
            $"stepping into a building at Arwic (room 0x75B90100, in the town's own frame), nothing outside is taken away ({dropped} of {outsideShown} removed)");
        client.SendPosition(0x75B90031, 131f, 13.5f, 126.6f);
        client.Collect(1.0); client.Drain();

        // A level 1 character is protected for 10 s after arriving; every creature check below waits that out.
        // The chase's dungeon has residents of its own: a Drudge Outcast also comes to the player's room, and at level 1 (10 health,
        // its blows 3 or a critical 5) it could end the fight before the watched creature's first blow (the places phase failed
        // so on 3 December, 18:14, and passed on the beetle's last-moment blow at 146 and on rerun). Level 10 (51 health) outlasts
        // the 20 seconds the chase is given; creatures start fights at any level (CreatureAggression, since 0.4.53).
        if (plan is not null)
        {
            client.Script(Wire.SayRequest, Wire.Text($"@xp {MODAC2.Server.PlayerProgression.ForNumber(10).Experience}"));
            client.Collect(1.0); client.Drain();
        }
        if (plan is not null || control is not null)
            while (DateTime.UtcNow < arrived.AddSeconds(10.5)) client.Collect(0.3);
        if (control is { } k)
        {
            client.Drain();
            client.SendPosition(k.Unseen.Cell, k.Unseen.X, k.Unseen.Y, k.Unseen.Z, exactCell: true);
            client.Collect(1.5);
            var shown = Created(k.Creature.Iid);
            client.Collect(5.0);
            Check(!Wire.PositionsOf(client.Inbox, k.Creature.Iid).Any(),
                $"in room 0x{k.Unseen.Cell:X8}, which the creature's room does not see, it does not come{(shown ? " (though it is shown: the rooms are near)" : "")}");
            // Leave it alone again before the chase, so the two checks cannot mix.
            client.SendPosition(0x75B90031, 131f, 13.5f, 126.6f);
            client.Collect(1.5);
        }
        if (plan is { } p)
        {
            var c = p.Creature;
            client.Drain();
            // On the room's floor, as the game reports a player standing there (its origin can lie under the floor: 1.0.00 judges
            // creatures' sight against the rooms' polygons, and a line from below the floor goes through it).
            var floorZ = new MODAC2.Server.SurfacePlacement(portal, cells).Ground(new MODAC2.Server.Placement(p.Seen.Cell, p.Seen.X, p.Seen.Y, p.Seen.Z, 0))?.Z ?? p.Seen.Z;
            client.SendPosition(p.Seen.Cell, p.Seen.X, p.Seen.Y, floorZ, exactCell: true);
            // Shown: created now, or already created in the room before and not removed since.
            var shownNow = client.WaitFor(() => Created(c.Iid), 4) ||
                           client.Transcript.Any(m => m.Length > 80 && BitConverter.ToUInt32(m, 0) == Wire.CreateObject && BitConverter.ToUInt64(m, 4) == c.Iid) &&
                           !Wire.DestroyedIds(client.Inbox).Contains(c.Iid);
            Check(shownNow, $"in room 0x{p.Seen.Cell:X8}, another room of the same dungeon, the server shows the creature (the rooms share the landblock's frame)");
            var attacked = client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.StartsWith($"{c.Name} hits you") || t.StartsWith($"{c.Name} misses you") || t.StartsWith($"{c.Name} critically hits you")), 20);
            var moves = Wire.PositionsOf(client.Inbox, c.Iid).ToList();
            // Each step stands on the floor under it (SurfacePlacement), so the room a step names is the one whose floor is there:
            // the walk starts at the creature's own place and ends in the player's room.
            Check(moves.Count > 0 && Dist(c, moves[0].X, moves[0].Y, moves[0].Z) <= 6 && moves[^1].Cell == p.Seen.Cell,
                $"it comes through into the player's room: {moves.Count} moves, from {(moves.Count > 0 ? Dist(c, moves[0].X, moves[0].Y, moves[0].Z) : 0):0.0} m " +
                $"from its own place, ending in room 0x{(moves.Count > 0 ? moves[^1].Cell : 0):X8}");
            Check(attacked, "and attacks when it is in reach");
            var last = moves.LastOrDefault();
            Check(moves.Count > 0 && MathF.Sqrt((last.X - p.Seen.X) * (last.X - p.Seen.X) + (last.Y - p.Seen.Y) * (last.Y - p.Seen.Y)) <= MODAC2.Server.OutdoorGrid.RoomReach,
                $"from within {MODAC2.Server.OutdoorGrid.RoomReach} m of the player");
        }
        else Note("no dungeon creature fits the test, so chases underground are not checked");

        client.Drain();
        client.LeaveWorld();
        Check(client.WaitFor(() => client.Has(0x10027), 3), "leaving the world is confirmed");
        client.Collect(0.5); client.Drain();
        client.DeleteCharacter(id);
        Check(client.WaitFor(() => client.Has((uint)MessageOpcode.Login__CharacterSet), 3), "the character is deleted");
        client.Logoff();
        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        return failures;
    }
}
