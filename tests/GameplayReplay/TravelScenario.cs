using System.Globalization;
using System.Text.Json;
using AC2RE.Definitions;

namespace GameplayReplay;

/// <summary>
/// Lifestones, recall, portals, death and resurrection through real protocol messages. The lifestones are found by
/// reading each placed object's type from the installed game data (with the same readers the server uses); portals come
/// from the recovered routes. Whether the server has loaded a given placement is for the server to decide, so each
/// scenario step walks the candidates and uses the first one the server actually shows to the player.
/// </summary>
internal static class TravelScenario
{
    private const uint StartCell = 0x75B90031, RecallSkill = 0x343, RecallCompletion = 0x82040019;
    private const float StartX = 131.1f, StartY = 13.5f, StartZ = 126.6f;
    private const string Name = "Wayra";

    internal sealed record Spot(ulong Iid, uint Cell, float X, float Y, float Z);
    internal sealed record Route(Spot Portal, uint DestCell, float DestX, float DestY, float DestZ, uint Level);

    private static string? S(JsonElement row, string key) => row.TryGetProperty(key, out var v) && v.ValueKind != JsonValueKind.Null ? v.ToString() : null;
    private static uint Hex(string? v) => Convert.ToUInt32((v ?? "0").Replace("0x", ""), 16);
    private static ulong LongHex(string? v) => Convert.ToUInt64((v ?? "0").Replace("0x", ""), 16);
    private static float Num(JsonElement row, string key) =>
        float.TryParse(S(row, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : float.NaN;

    internal static (List<Spot> Lifestones, List<Route> Routes, List<Spot> Killers, List<Spot> Chasers) LoadWorld(string worldPath, string gameDirectory)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(worldPath));
        using var portal = new DatReader(Path.Combine(gameDirectory, "portal.dat"));
        using var cells = new DatReader(Path.Combine(gameDirectory, "cell_1.dat"));
        var surfaces = new MODAC2.Server.SurfacePlacement(portal, cells);
        var qualities = new Dictionary<uint, CBaseQualities?>();
        CBaseQualities? Quality(uint entity)
        {
            if (qualities.TryGetValue(entity, out var known)) return known;
            CBaseQualities? quality = null;
            var id = new DataId(0x81000000 | (entity & 0xFFFFFF));
            if (portal.contains(id))
                try { using var reader = new AC2Reader(new MemoryStream(portal.readFileBytes(id))); quality = new CBaseQualities(reader); }
                catch (Exception) { /* an unreadable definition is not usable */ }
            return qualities[entity] = quality;
        }
        bool IsLifestone(uint entity) =>
            Quality(entity) is { } q && q.ints?.TryGetValue((IntStat)0x14, out var type) == true && type > 0 && (uint)type == 0x50081;
        // The server only places an object when its entity, appearance and cell all exist in the installed files. Choosing
        // candidates the same way saves walking through hundreds of placements the 2002 data cannot show; whether the
        // server really shows one is still asked of the server.
        bool Loadable(uint entity, uint visual, uint cell)
        {
            var record = (cell & 0xFFFF) < 0x100 ? (cell & 0xFFFF0000) | 0xFFFF : cell;
            return portal.contains(new DataId(entity)) && portal.contains(new DataId(visual)) && cells.contains(new DataId(record)) && Quality(entity) is not null;
        }
        var profiles = doc.RootElement.GetProperty("creatures").EnumerateArray()
            .Where(r => S(r, "entity") is { Length: > 0 })
            .GroupBy(r => Hex(S(r, "entity"))).ToDictionary(g => g.Key, g => g.Last());

        var objects = new Dictionary<ulong, Spot>();
        var lifestones = new List<Spot>();
        var killers = new List<(Spot Spot, uint Damage, bool Outdoor)>();
        // Creatures a level 1 character cannot kill in a short test, but that hit hard enough to be worth escaping from
        // and not hard enough to kill it in one or two blows.
        var chasers = new List<(Spot Spot, uint Damage, bool Outdoor)>();
        foreach (var row in doc.RootElement.GetProperty("objects").EnumerateArray())
        {
            var x = Num(row, "x"); var y = Num(row, "y"); var z = Num(row, "z");
            if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z)) continue;
            var at = new MODAC2.Server.Placement(Hex(S(row, "cell")), x, y, z, 0);
            at = surfaces.NearestGround(at) ?? at;
            var spot = new Spot(LongHex(S(row, "iid")), at.Cell, at.X, at.Y, at.Z);
            objects.TryAdd(spot.Iid, spot); // the server keeps the first row for an id
            var entity = Hex(S(row, "entity"));
            if (!Loadable(entity, Hex(S(row, "visual")), spot.Cell)) continue;
            if (IsLifestone(entity)) lifestones.Add(spot);
            // A creature a level 1 character (100 health, about 10 damage a swing) cannot beat but that kills it within seconds.
            else if (profiles.TryGetValue(entity, out var profile) &&
                     uint.TryParse(S(profile, "damage"), out var damage) && damage >= 25 &&
                     uint.TryParse(S(profile, "health"), out var health) && health >= 300)
                killers.Add((spot, damage, (spot.Cell & 0xFFFF) is > 0 and <= 64));
            if (profiles.TryGetValue(entity, out var gentler) &&
                uint.TryParse(S(gentler, "damage"), out var gentleDamage) && gentleDamage is >= 25 and <= 60 &&
                uint.TryParse(S(gentler, "health"), out var gentleHealth) && gentleHealth >= 200 &&
                !IsLifestone(entity))
                chasers.Add((spot, gentleDamage, (spot.Cell & 0xFFFF) is > 0 and <= 64));
        }
        var routes = new List<Route>();
        foreach (var row in doc.RootElement.GetProperty("routes").EnumerateArray())
        {
            if (!objects.TryGetValue(LongHex(S(row, "portal")), out var spot)) continue;
            var dx = Num(row, "dest_x"); var dy = Num(row, "dest_y"); var dz = Num(row, "dest_z");
            if (!float.IsFinite(dx) || !float.IsFinite(dy) || !float.IsFinite(dz)) continue;
            var destination = new MODAC2.Server.Placement(Hex(S(row, "dest_cell")), dx, dy, dz, 0);
            destination = surfaces.NearestGround(destination) ?? destination;
            routes.Add(new Route(spot, destination.Cell, destination.X, destination.Y, destination.Z,
                uint.TryParse(S(row, "level"), out var level) ? level : 1));
        }
        return (lifestones, routes,
            killers.OrderByDescending(k => k.Outdoor).ThenByDescending(k => k.Damage).Select(k => k.Spot).Take(8).ToList(),
            chasers.OrderByDescending(k => k.Outdoor).ThenBy(k => k.Damage).Select(k => k.Spot).Take(10).ToList());
    }

    public static int Run(int port, string worldPath, string dataPath, string gameDirectory)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        void Note(string what) => Console.WriteLine($"      {what}");

        var (lifestones, routes, killers, _) = LoadWorld(worldPath, gameDirectory);
        var (skills, _) = SkillsScenario.Load(worldPath, gameDirectory);
        skills.TryGetValue(RecallSkill, out var recall);
        Check(lifestones.Count > 0 && routes.Count > 0 && killers.Count > 0 && recall is not null,
            $"the data gives {lifestones.Count} loadable lifestones, {routes.Count} portal routes, {killers.Count} candidate creatures that outclass a level 1 character, and the recall skill " +
            (recall is null ? "(missing)" : $"(vigor {recall.Vigor}, recharge {recall.Reset:0.#} s)"));
        if (lifestones.Count == 0 || routes.Count == 0 || killers.Count == 0 || recall is null) return 1;

        using var c = new ReplayClient(port);
        var error = c.Connect();
        Check(error is null, "login and the character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return 1;
        var id = c.CreateCharacter(Name);
        Check(id.id != 0, $"character created (id 0x{id.id:X16})");
        if (id.id == 0) return 1;
        Check(c.EnterWorld(id), "the avatar object arrives");
        c.SceneRenderingComplete(); c.Collect(1.5);
        var itemIds = Wire.CreatedIds(c.Drain(), 0x8180).ToList();
        Check(itemIds.Count > 0, $"the character is given items ({itemIds.Count})");

        // The server holds back the use of world objects for a while after it moves the character.
        var lastMove = DateTime.UtcNow;
        void WaitUsable(double seconds = 5.4) { var remain = seconds - (DateTime.UtcNow - lastMove).TotalSeconds; if (remain > 0) c.Collect(remain); }

        JsonElement Saved()
        {
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(dataPath));
                    return doc.RootElement.EnumerateArray().First(x => x.GetProperty("Name").GetString() == Name).Clone();
                }
                catch (IOException) when (attempt < 10) { Thread.Sleep(100); }
            }
        }
        (uint Cell, float X, float Y, float Z)? PlaceOf(string property)
        {
            var element = Saved().GetProperty(property);
            return element.ValueKind != JsonValueKind.Object ? null
                : (element.GetProperty("Cell").GetUInt32(), element.GetProperty("X").GetSingle(), element.GetProperty("Y").GetSingle(), element.GetProperty("Z").GetSingle());
        }
        // The expected place is converted to the cell that really contains it, as the game (and the replay client) reports it.
        bool Near((uint Cell, float X, float Y, float Z)? place, uint cell, float x, float y, float z, float tolerance = 0.05f, float? height = null)
        {
            (cell, x, y) = ReplayClient.Outdoor(cell, x, y);
            return place is { } p && p.Cell == cell && Math.Abs(p.X - x) <= tolerance && Math.Abs(p.Y - y) <= tolerance && Math.Abs(p.Z - z) <= (height ?? tolerance);
        }
        // The server stands a portal's destination on the installed ground nearest the recorded height (SurfacePlacement), so
        // the arrival height may differ a little from the route data; where it stands is exactly the route's.
        const float Grounded = 3f;
        bool Said(string text) => Wire.Chats(c.Inbox).Contains(text);
        bool SaidStart(string prefix) => Wire.Chats(c.Inbox).Any(t => t.StartsWith(prefix));
        IEnumerable<(uint Cell, float X, float Y, float Z)> Own() => Wire.PositionsOf(c.Inbox, id.id);

        // Stand next to an object and wait until the server shows it (a selection is only answered for what is visible).
        bool Approach(Spot s)
        {
            c.Drain();
            c.SendPosition(s.Cell, s.X + 1f, s.Y, s.Z);
            for (var attempt = 0; attempt < 4; attempt++)
            {
                c.Collect(0.8);
                c.Script(Wire.SelectRequest, Wire.Identity(s.Iid));
                if (c.WaitFor(() => Wire.Selections(c.Inbox).Any(x => x.Id == s.Iid), 0.8)) return true;
            }
            return false;
        }
        void Use(ulong iid) => c.Script(Wire.UseRequest, Wire.UseObject(iid, id.id));
        void Recall(uint request) => c.Script(Wire.UseSkillRequest, Wire.UseSkill(request, RecallSkill, id.id));

        Spot? killer = null;
        bool Die()
        {
            var deadline = DateTime.UtcNow.AddSeconds(100);
            foreach (var k in killers)
            {
                if (DateTime.UtcNow > deadline) break;
                if (!Approach(k)) { Note($"creature 0x{k.Iid:X16} is not shown by the server"); continue; }
                c.Drain();
                c.Script(Wire.EnterCombatRequest, Wire.Identity(k.Iid));
                var until = DateTime.UtcNow.AddSeconds(25); var nextReport = DateTime.UtcNow.AddSeconds(2);
                while (DateTime.UtcNow < until)
                {
                    c.Collect(0.3);
                    if (DateTime.UtcNow >= nextReport) { c.SendPosition(k.Cell, k.X + 1f, k.Y, k.Z); nextReport = DateTime.UtcNow.AddSeconds(2); }
                    if (SaidStart("You have died")) { killer = k; return true; }
                }
                Note($"creature 0x{k.Iid:X16} did not kill the character in 25 s: {string.Join(" | ", Wire.Chats(c.Inbox).TakeLast(3))}");
                c.Script(Wire.LeaveCombatRequest, []);
                c.Collect(0.5);
            }
            return false;
        }

        Check(Saved().GetProperty("Skills").TryGetProperty(RecallSkill.ToString(), out _), "the character starts with Lifestone Recall trained");
        Check(Saved().GetProperty("Binding").ValueKind == JsonValueKind.Null, "it starts bound to nothing");

        // ---- recall with nothing to recall to ------------------------------------------------------------
        c.Drain();
        Recall(7);
        Check(c.WaitFor(() => Said("Bind to a lifestone before recalling."), 3), "Lifestone Recall with no lifestone bound is refused");
        Check(c.WaitFor(() => Wire.Calls(c.Inbox).Any(x => x.Function == RecallCompletion), 2), "the skill request is still closed with its completion call");
        c.Collect(0.4);
        Check(!Own().Any() && !Wire.VitalValues(c.Inbox).Any(v => v.Key == 0x103), "the refused recall moves nobody and costs no vigor");

        // ---- death, with nothing bound ---------------------------------------------------------------------
        var died = Die();
        Check(died, died ? $"a creature (0x{killer!.Iid:X16}) kills the level 1 character" : "a creature kills the level 1 character");
        if (died)
        {
            c.Collect(0.4);
            Check(Wire.DeathStates(c.Inbox).Contains(1u), "the client is told it has died");
            Check(Wire.DeathNotices(c.Inbox).Any(t => t.StartsWith("You were defeated by ")) && Wire.DeathLocks(c.Inbox).SequenceEqual([1u]),
                "it is sent the death notice and exactly one interface lock, which is what offers Resurrect");
            Check(Wire.VitalValues(c.Inbox).Any(v => v.Key == 0x102 && v.Value == 0), "health is reported as 0");

            // A dead character can do none of the things below.
            c.Drain();
            var worn = Wire.EquipmentRequest(true, id.id, itemIds[0], 0x40, 0);
            c.Script(Wire.EquipRequest, worn);
            Check(c.WaitFor(() => Said("You cannot change equipment while dead."), 3) &&
                  Wire.EquipmentReplies(c.Inbox).Any(r => r.Error == Wire.EquipRefused), "equipping is refused while dead");
            c.Script(Wire.UseRequest, Wire.UseObject(killer!.Iid, id.id));
            Check(c.WaitFor(() => Said("You cannot use world objects while dead."), 3), "using a world object is refused while dead");
            Recall(8);
            Check(c.WaitFor(() => Said("You cannot use skills while dead."), 3), "using a skill is refused while dead");
            c.Script(Wire.EnterCombatRequest, Wire.Identity(killer.Iid));
            Check(c.WaitFor(() => Said("You cannot fight while dead."), 3), "entering combat is refused while dead");
            c.Script(Wire.SayRequest, Wire.Text("@start"));
            Check(c.WaitFor(() => Said("You must be alive to travel."), 3), "the developer travel command is refused while dead");
            c.Collect(0.4);
            Check(!Own().Any(), "none of these moved the character");

            // A character that is left dead, and logs in again, must be given the same death state again or the game offers no way back.
            c.Drain();
            c.LeaveWorld();
            Check(c.WaitFor(() => c.Has(0x10027), 3), "leaving the world while dead is confirmed");
            c.Collect(0.5); c.Drain();
            Check(c.EnterWorld(id), "the dead character enters the world again");
            c.SceneRenderingComplete(); c.Collect(1.5);
            Check(Wire.DeathNotices(c.Inbox).Any() && Wire.DeathLocks(c.Inbox).SequenceEqual([1u]) && Said("You are dead. Use Resurrect (or type @resurrect) to return to your lifestone."),
                "it is sent the death notice and interface lock again, and told it may type @resurrect");

            // Resurrection with nothing bound returns the character to its species' starting place.
            c.Drain();
            c.Script(Wire.ResurrectRequest, []);
            Check(c.WaitFor(() => Own().Any(), 4), "resurrecting moves the character");
            lastMove = DateTime.UtcNow;
            c.Collect(0.5);
            var back = Own().LastOrDefault();
            Check(Near(back, StartCell, StartX, StartY, StartZ, 0.2f), $"with nothing bound it is the starting place again (cell 0x{back.Cell:X8})");
            Check(Wire.DeathStates(c.Inbox).Contains(0u), "the client is told it is alive again");
            Check(Wire.DeathLocks(c.Inbox).SequenceEqual([0u]), "and its interface is unlocked");
            // One death costs 5 vitae: the maximum the game shows (stat 0x107/0x108) is 95% of the level's (0x100/0x101), on
            // Kingsland's curve (0.4.59): health 10 (9.5 rounds to it), vigor 24 of 25.
            Check(Wire.VitalValues(c.Inbox).Any(v => v.Key == 0x102 && v.Value == 10) && Wire.VitalValues(c.Inbox).Any(v => v.Key == 0x103 && v.Value == 24) &&
                  Wire.VitalValues(c.Inbox).Any(v => v.Key == 0x107 && v.Value == 10) && Wire.VitalValues(c.Inbox).Any(v => v.Key == 0x100 && v.Value == 10),
                "health and vigor are full again, up to what one death's vitae allows (health 10 of 10, vigor 24 of 25)");
            c.Drain();
            c.Script(Wire.ResurrectRequest, []);
            c.Collect(1.0);
            Check(!Own().Any() && !Wire.DeathStates(c.Inbox).Any(), "resurrecting while alive does nothing");
        }

        // ---- the lifestone -----------------------------------------------------------------------------------
        Spot? stone = null;
        foreach (var l in lifestones.Take(10)) if (Approach(l)) { stone = l; break; }
        Check(stone is not null, stone is null ? "a lifestone is shown to the player" : $"a lifestone (0x{stone.Iid:X16}) is shown to the player");
        (uint Cell, float X, float Y, float Z) bound = default;
        if (stone is not null)
        {
            c.SendPosition(stone.Cell, stone.X + 12f, stone.Y, stone.Z);
            c.Collect(0.3); c.Drain();
            Use(stone.Iid);
            Check(c.WaitFor(() => Said("Move closer to use that object."), 3), "a lifestone 12 m away cannot be used");
            Check(Saved().GetProperty("Binding").ValueKind == JsonValueKind.Null, "nothing is bound by the refused use");

            c.SendPosition(stone.Cell, stone.X + 1f, stone.Y, stone.Z);
            c.Collect(0.3);
            WaitUsable();
            c.Drain();
            Use(stone.Iid);
            Check(c.WaitFor(() => SaidStart("You are now bound to this lifestone."), 3), "using a lifestone binds the character to it");
            Check(Wire.Calls(c.Inbox).Any(x => x.Function == Wire.UsedCall), "the client is sent the use animation call");
            bound = (stone.Cell, stone.X + 1f, stone.Y, stone.Z);
            Check(Near(PlaceOf("Binding"), bound.Cell, bound.X, bound.Y, bound.Z), "the binding is saved where the character stood");
            c.Drain();
            Use(stone.Iid);
            Check(c.WaitFor(() => Said("Wait a moment before using another world object."), 3), "a second use straight away is held back");
        }

        // ---- recall --------------------------------------------------------------------------------------------
        if (stone is not null)
        {
            c.SendPosition(StartCell, StartX, StartY, StartZ);
            c.Collect(0.5);
            var teleports = c.TeleportStamp; var forces = c.ForceStamp;
            c.Drain();
            Recall(9);
            Check(c.WaitFor(() => Own().Any(), 4), "Lifestone Recall moves the character");
            lastMove = DateTime.UtcNow;
            c.Collect(0.4);
            Check(Near(Own().LastOrDefault(), bound.Cell, bound.X, bound.Y, bound.Z, height: 2f), "it arrives at the bound place");
            Check(Wire.Calls(c.Inbox).Any(x => x.Function == 0x82120021), "Recall releases movement without waiting for another scene render");
            var landed = Own().LastOrDefault();
            Check(SaidStart("Lifestone Recall returned you"), "it is told so in chat");
            Check(Wire.Calls(c.Inbox).Any(x => x.Function == RecallCompletion), "the skill request is closed with its completion call");
            var crossesBlocks = bound.Cell >> 16 != StartCell >> 16;
            Check(crossesBlocks ? c.TeleportStamp == (ushort)(teleports + 1) && c.ForceStamp == forces : c.ForceStamp == (ushort)(forces + 1) && c.TeleportStamp == teleports,
                $"the {(crossesBlocks ? "teleport" : "force")} stamp advances by exactly one");
            if (recall.Vigor > 0)
            {
                var firstVigor = Wire.VitalValues(c.Inbox).Where(v => v.Key == 0x103).Select(v => (uint?)v.Value).FirstOrDefault();
                Check(firstVigor == 25 - MODAC2.Server.KingslandScale.Vigor(recall.Vigor), $"recall costs the {recall.Vigor} vigor the game data names, a quarter on Kingsland's curve (vigor is {firstVigor})");
            }
            c.Drain();
            c.SendPosition(landed.Cell, landed.X + 0.5f, landed.Y, landed.Z);
            Check(c.WaitFor(() => Wire.Calls(c.Inbox).Any(x => x.Function == 0x82120021), 3), "the first current-stamped step confirms arrival and releases movement again");
            var cooldowns = Saved().GetProperty("SkillCooldowns");
            var ready = cooldowns.TryGetProperty(RecallSkill.ToString(), out var readyAt) ? readyAt.GetDateTimeOffset() : (DateTimeOffset?)null;
            Check(ready is { } at && Math.Abs((at - DateTimeOffset.UtcNow).TotalSeconds - recall.Reset) < 8,
                $"the recharge is saved ({recall.Reset:0.#} s from the game data)");
            if (recall.Reset > 1)
            {
                c.Drain();
                Recall(10);
                Check(c.WaitFor(() => SaidStart("This skill is still recharging. Try again in"), 3), "a second recall straight away is refused as recharging");
                c.Collect(0.4);
                Check(!Own().Any(), "the refused recall moves nobody");
            }
            else Note("the game data gives Lifestone Recall no recharge, so none is checked");
        }

        // ---- a portal --------------------------------------------------------------------------------------------
        Route? used = null; ushort teleportsBefore = 0, forcesBefore = 0; uint cellBefore = 0;
        foreach (var r in routes.Where(r => r.Level <= 1 &&
                     (Math.Abs((int)(r.Portal.Cell >> 24) - (int)(r.DestCell >> 24)) >= 4 ||
                      Math.Abs((int)((r.Portal.Cell >> 16) & 255) - (int)((r.DestCell >> 16) & 255)) >= 4))
                 .OrderByDescending(r => r.Portal.Cell >> 16 == StartCell >> 16).Take(12))
        {
            WaitUsable();
            if (!Approach(r.Portal)) continue;
            c.Drain();
            c.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(r.Portal.Iid));
            Check(c.WaitFor(() => Wire.ExamineProfiles(c.Inbox).Any(), 3), "the portal's examine panel opens before travel");
            teleportsBefore = c.TeleportStamp; forcesBefore = c.ForceStamp; cellBefore = r.Portal.Cell;
            c.Drain();
            Use(r.Portal.Iid);
            if (c.WaitFor(() => Own().Any(p => p.Cell == r.DestCell), 3)) { used = r; lastMove = DateTime.UtcNow; break; }
            Note($"portal 0x{r.Portal.Iid:X16} did not travel: {string.Join(" / ", Wire.Chats(c.Inbox))}");
        }
        Check(used is not null, used is null ? "a portal that is shown and has a destination takes the character through" :
            $"a portal (0x{used.Portal.Iid:X16}, level {used.Level}) takes the character to cell 0x{used.DestCell:X8}");
        if (used is not null)
        {
            c.Collect(0.4);
            var arrived = Own().First(p => p.Cell == used.DestCell);
            Check(Near(arrived, used.DestCell, used.DestX, used.DestY, used.DestZ, 0.0001f, Grounded),
                $"it arrives exactly where the route data says, on the ground there (height {arrived.Z:0.00}, recorded {used.DestZ:0.00})");
            Check(Wire.Calls(c.Inbox).Any(x => x.Function == Wire.UsedCall), "the client is sent the use animation call");
            var crossesBlocks = used.DestCell >> 16 != cellBefore >> 16;
            Check(crossesBlocks ? c.TeleportStamp == (ushort)(teleportsBefore + 1) && c.ForceStamp == forcesBefore
                                : c.ForceStamp == (ushort)(forcesBefore + 1) && c.TeleportStamp == teleportsBefore,
                $"the {(crossesBlocks ? "teleport" : "force")} stamp advances by exactly one");
            Check(Near(PlaceOf("Position"), used.DestCell, used.DestX, used.DestY, arrived.Z, 0.0001f), "the new position is saved");
            c.Collect(6.5);
            Check(!Wire.DestroyedIds(c.Inbox).Contains(used.Portal.Iid), "the selected and examined portal stays after the old scene expires");
            c.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(0, clear: true));
            c.Collect(1.5);
            Check(!Wire.DestroyedIds(c.Inbox).Contains(used.Portal.Iid), "the selected portal stays after examination is cleared");
            c.Drain();
            c.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(used.Portal.Iid));
            Check(c.WaitFor(() => Wire.ExamineProfiles(c.Inbox).Any(), 3), "the retained portal can still be examined");
            c.Script(Wire.SelectRequest, Wire.Identity(0));
            c.Collect(1.5);
            Check(!Wire.DestroyedIds(c.Inbox).Contains(used.Portal.Iid), "the examined portal stays after selection is cleared");
            c.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(0, clear: true));
            Check(c.WaitFor(() => Wire.DestroyedIds(c.Inbox).Contains(used.Portal.Iid), 3),
                "the distant portal leaves after selection and examination are cleared");

            // The client keeps reporting its old position until the forced move arrives, with the old stamps; those must not undo it.
            c.SendPosition(used.DestCell, used.DestX + 30f, used.DestY, used.DestZ, teleportsBefore, forcesBefore);
            c.Collect(0.5);
            c.Drain();
            c.LeaveWorld();
            Check(c.WaitFor(() => c.Has(0x10027), 3), "leaving the world is confirmed");
            c.Collect(0.5);
            Check(Near(PlaceOf("Position"), used.DestCell, used.DestX, used.DestY, arrived.Z, 0.0001f), "a position report with stamps from before the move is ignored");
            Check(Near(PlaceOf("Binding"), bound.Cell, bound.X, bound.Y, bound.Z) || stone is null, "the lifestone binding survives the portal and the world exit");

            c.Drain();
            Check(c.EnterWorld(id), "the character enters the world again");
            c.SceneRenderingComplete(); c.Collect(1.0);
            c.SendPosition(used.DestCell, used.DestX + 5f, used.DestY, used.DestZ);
            c.Collect(0.5);
            c.Drain();
            c.LeaveWorld();
            Check(c.WaitFor(() => c.Has(0x10027), 3), "leaving the world is confirmed again");
            c.Collect(0.5);
            Check(Near(PlaceOf("Position"), used.DestCell, used.DestX + 5f, used.DestY, used.DestZ, 0.0001f), "a position report with the current stamps is accepted");
            c.Drain();
            Check(c.EnterWorld(id), "the character enters the world a third time");
            c.SceneRenderingComplete(); c.Collect(1.0);
        }

        // ---- a portal above the character's level -------------------------------------------------------------
        var gatedRoutes = routes.Where(r => r.Level > 1).Take(12).ToList();
        if (gatedRoutes.Count == 0)
            Note($"every one of the {routes.Count} recovered portal routes is level 1, so the server's level restriction has no real data to be tested with");
        else
        {
            var gated = false;
            foreach (var r in gatedRoutes)
            {
                WaitUsable();
                if (!Approach(r.Portal)) continue;
                c.Drain();
                Use(r.Portal.Iid);
                if (!c.WaitFor(() => SaidStart("This portal requires level") || SaidStart("This portal's destination"), 3)) continue;
                if (SaidStart("This portal's destination")) continue; // no recovered destination: not a level test
                c.Collect(0.5);
                Check(Said($"This portal requires level {r.Level}.") && !Own().Any(), $"a level {r.Level} portal refuses a level 1 character and moves nobody");
                gated = true;
                break;
            }
            Check(gated, "a level-restricted portal was found and refused the character");
        }

        // ---- death with a lifestone bound ----------------------------------------------------------------------
        if (stone is not null)
        {
            var diedBound = Die();
            Check(diedBound, "a creature kills the character again");
            if (diedBound)
            {
                // This time through the chat command, which works when the game's own Resurrect button does not.
                c.Drain();
                c.Script(Wire.SayRequest, Wire.Text("@resurrect"));
                Check(c.WaitFor(() => Own().Any(), 4), "typing @resurrect moves the character");
                c.Collect(0.5);
                Check(Near(Own().LastOrDefault(), bound.Cell, bound.X, bound.Y, bound.Z, height: 2f), "with a lifestone bound it is returned there, not to the starting place");
                Check(Wire.DeathStates(c.Inbox).Contains(0u) && Wire.DeathLocks(c.Inbox).SequenceEqual([0u]), "the client is told it is alive and its interface is unlocked");
                Check(Near(PlaceOf("Position"), bound.Cell, bound.X, bound.Y, bound.Z, height: 2f), "the resurrection place is saved");
                c.Drain();
                c.Script(Wire.SayRequest, Wire.Text("@resurrect"));
                Check(c.WaitFor(() => Said("You are not dead."), 3) && !Own().Any(), "@resurrect while alive only says so");

                // @recall does what the Lifestone Recall skill does, for when the skills window does not respond.
                var readyAt = Saved().GetProperty("SkillCooldowns").TryGetProperty(RecallSkill.ToString(), out var r) ? r.GetDateTimeOffset() : DateTimeOffset.UtcNow;
                c.Collect(Math.Max(0, (readyAt - DateTimeOffset.UtcNow).TotalSeconds + 1));
                c.SendPosition(StartCell, StartX, StartY, StartZ);
                c.Collect(0.5); c.Drain();
                c.Script(Wire.SayRequest, Wire.Text("@recall"));
                var commandRecalled = c.WaitFor(() => Own().Any(p => p.Cell == bound.Cell), 4);
                c.Collect(0.4); // the chat line follows the position report
                Check(commandRecalled && SaidStart("Lifestone Recall returned you"), "@recall returns the character to its bound lifestone");
                c.Drain();
                c.Script(Wire.SayRequest, Wire.Text("@recall"));
                Check(c.WaitFor(() => SaidStart("This skill is still recharging. Try again in"), 3) && !Own().Any(), "and honours the skill's recharge");
            }
        }

        c.Drain();
        c.LeaveWorld();
        Check(c.WaitFor(() => c.Has(0x10027), 3), "leaving the world is confirmed");
        c.Collect(0.5);
        if (stone is not null) Check(Near(PlaceOf("Binding"), bound.Cell, bound.X, bound.Y, bound.Z), "the binding is still saved at the end");
        c.Drain();
        c.DeleteCharacter(id);
        Check(c.WaitFor(() => c.Has((uint)MessageOpcode.Login__CharacterSet), 3), "the character is deleted");
        c.Logoff();
        ScriptLibrary.Audit(c.Transcript, gameDirectory, Check);
        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        return failures;
    }
}
