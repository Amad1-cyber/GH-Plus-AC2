using System.Text.RegularExpressions;
using AC2RE.Definitions;

namespace GameplayReplay;

/// <summary>
/// Kingsland's dungeon portals (0.4.20, content/dungeons.json): the 2002 data has no portal from the surface into a dungeon,
/// so a portal hall beside Arwic (and the Lugian halls) holds a portal to every dungeon, each with an exit back. A newcomer
/// walks to the Arwic Mines' portal, goes in (the dungeon's rooms and creatures appear), and comes out by the exit; a
/// portal to a dungeon far above their level turns them away; @dungeons lists what suits them.
/// </summary>
internal static class DungeonPortalsScenario
{
    internal const ulong PortalIds = 0x8140EC;
    internal sealed record Portal(ulong Id, string Name, uint Cell, float X, float Y, float Z);

    internal static IEnumerable<Portal> Portals(IEnumerable<byte[]> messages)
    {
        foreach (var m in messages.Where(m => m.Length > 88 && BitConverter.ToUInt32(m, 0) == Wire.CreateObject && BitConverter.ToUInt64(m, 4) >> 40 == PortalIds))
        {
            string? name = null;
            try { using var r = new AC2Reader(new MemoryStream(m)); r.BaseStream.Position = 84; name = new AC2RE.Definitions.StringInfo(r).literalValue; }
            catch (Exception) { }
            if (name is not null)
                yield return new Portal(BitConverter.ToUInt64(m, 4), name, BitConverter.ToUInt32(m, 32), BitConverter.ToSingle(m, 36), BitConverter.ToSingle(m, 40), BitConverter.ToSingle(m, 44));
        }
    }

    public static int Run(int port, string gameDirectory)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        using var portal = new DatReader(Path.Combine(gameDirectory, "portal.dat"));
        using var client = new ReplayClient(port);
        var error = client.Connect();
        Check(error is null, "login and the character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return failures + 1;
        var id = client.CreateCharacter("Delver");
        Check(id.id != 0 && client.EnterWorld(id), "a new character enters the world at Arwic");
        if (id.id == 0) return failures + 1;
        client.SceneRenderingComplete(); client.Collect(1.5);
        void Say(string text) => client.Script(Wire.SayRequest, Wire.Text(text));
        List<string> Chats() => Wire.Chats(client.Inbox).ToList();

        // Since 0.4.32 (your report: "at Arwic remove … the portals as well") Arwic has no portal hall; the hall is beside the Lugian halls.
        static bool InHall(Portal p) => (p.Id & 0xFF00000000UL) < 0xFE00000000UL;
        var atArwic = Portals(client.Transcript).DistinctBy(p => p.Id).Where(InHall).ToList();
        Check(atArwic.Count == 0, $"no portal hall stands beside Arwic any more ({atArwic.Count} hall portal(s) in view)");
        client.Drain(); Say("@goto the Lugian halls");
        client.WaitFor(() => Chats().Any(t => t.StartsWith("You travel to the Lugian halls")), 4);
        client.Collect(3.0); // the scene around the Lugian halls
        var hall = Portals(client.Transcript).DistinctBy(p => p.Id).Where(InHall).ToList();
        Check(hall.Count >= 30 && hall.All(p => p.Name.StartsWith("Portal to ")),
            $"beside the Lugian halls stands the portal hall: {hall.Count} portals, one to each dungeon ({string.Join(", ", hall.Take(4).Select(p => p.Name))}, …)");
        var made = client.Transcript.FirstOrDefault(m => m.Length > 88 && BitConverter.ToUInt32(m, 0) == Wire.CreateObject && BitConverter.ToUInt64(m, 4) >> 40 == PortalIds);
        Check(made is not null && portal.contains(new DataId(BitConverter.ToUInt32(made, 16))) && portal.contains(new DataId(BitConverter.ToUInt32(made, 76))),
            made is null ? "the hall's portals are drawn with a 2002 portal model" :
                $"drawn with a 2002 portal model (visual 0x{BitConverter.ToUInt32(made, 16):X8}, entity 0x{BitConverter.ToUInt32(made, 76):X8})");

        // The New Arwic Mines and Isle of Tears have local entrances that open at level 1.
        client.Drain(); Say("@dungeons");
        client.WaitFor(() => Chats().Any(), 3); client.Collect(0.3);
        Check(Chats().Any(t => t.Contains("Local entrance at 45.6N, 2.6W, level 1+")), "a new character can find the level 1 New Arwic Mines entrance");
        client.Drain(); Say("@xp 300");
        client.WaitFor(() => Chats().Any(t => t.StartsWith("You are given 300 experience")), 3);
        client.Drain(); Say("@dungeons");
        client.WaitFor(() => Chats().Count >= 2, 3); client.Collect(0.4);
        var listed = Chats();
        Check(listed.Count >= 2 && listed[0].Contains("dungeons have portals in the halls beside the Lugian halls") &&
              listed.Skip(1).All(t => Regex.IsMatch(t, @": (levels \d+-\d+, mostly \d+|level \d+), \d+ creature\(s\); its portal stands in the hall beside ")),
            $"at level 5 @dungeons lists the dungeons that suit it, with where their portals stand: {listed.Skip(1).FirstOrDefault()}");

        // Each dungeon's strongest creature is its warden, an Elder one (Kingsland's dungeon bosses).
        client.Drain(); Say("@dungeons Arwic Mines");
        client.WaitFor(() => Chats().Any(t => t.StartsWith("The Arwic Mines:")), 3);
        var mineLine = Chats().FirstOrDefault(t => t.StartsWith("The Arwic Mines:")) ?? "";
        Check(Regex.IsMatch(mineLine, @"Its warden: Elder .+, level \d+\.$"), $"@dungeons names the dungeon's warden, its strongest creature made an Elder one ({mineLine})");

        // ---- into the Arwic Mines and out again ---------------------------------------------------------------
        var mines = hall.FirstOrDefault(p => p.Name == "Portal to the Arwic Mines");
        Check(mines is not null, "the hall has a portal to the Arwic Mines");
        if (mines is not null)
        {
            client.Drain();
            client.SendPosition(mines.Cell, mines.X, mines.Y - 2f, mines.Z);
            client.Collect(5.2); // a fresh character may use world objects once the arrival pause is over
            client.Drain();
            client.Script(Wire.UseRequest, Wire.UseObject(mines.Id, id.id));
            client.WaitFor(() => Wire.PositionsOf(client.Inbox, id.id).Any(p => p.Cell >> 16 == 0x7CB9 && (p.Cell & 0xFFFF) >= 0x100), 4);
            var inside = Wire.PositionsOf(client.Inbox, id.id).LastOrDefault();
            Check(inside.Cell >> 16 == 0x7CB9 && (inside.Cell & 0xFFFF) >= 0x100,
                $"using it takes the character into the mines' rooms (cell 0x{inside.Cell:X8})");
            client.SendPosition(inside.Cell, inside.X, inside.Y, inside.Z, exactCell: true);
            client.Collect(2.0);
            // Where each object stands, read past its description (a creature's carries the target light since 0.4.67, so the cell
            // is no longer at a fixed place: Wire.Description finds it).
            var shown = client.Inbox.Select(Wire.Description).OfType<Wire.Described>()
                .Where(d => d.Cell >> 16 == 0x7CB9 && (d.Cell & 0xFFFF) >= 0x100).Select(d => d.Id).Distinct().ToList();
            var exit = Portals(client.Inbox).FirstOrDefault(p => (p.Id & 0xFF00000000UL) == 0xFF00000000UL && (p.Id & 0xFFFF) == 0x7CB9);
            var creatures = shown.Count(i => i >> 40 != PortalIds);
            Check(creatures >= 1, $"down there the dungeon's own creatures are shown ({creatures} in its rooms)");
            Check(exit is not null && exit.Name == "Exit to the portal hall", "and an exit portal stands where the character arrived");
            if (exit is not null)
            {
                client.Collect(5.2);
                client.Drain();
                client.Script(Wire.UseRequest, Wire.UseObject(exit.Id, id.id));
                client.WaitFor(() => Wire.PositionsOf(client.Inbox, id.id).Any(p => (p.Cell & 0xFFFF) is > 0 and <= 64), 4);
                var back = Wire.PositionsOf(client.Inbox, id.id).LastOrDefault();
                var apart = MODAC2.Server.NpcLifeContent.Apart(back.Cell, back.X, back.Y, mines.Cell, mines.X, mines.Y);
                Check((back.Cell & 0xFFFF) is > 0 and <= 64 && apart < 4,
                    $"the exit brings the character back to the portal hall, {apart:0.0} m from the mines' portal");
            }
        }

        // ---- a portal far above a newcomer's level ----------------------------------------------------------------
        client.Collect(5.2);
        client.Drain(); Say("@dungeons the");
        client.WaitFor(() => Chats().Any(), 3); client.Collect(0.3);
        // The typical level ("mostly N", or the one level) decides who may go in: at least N minus the margin of 3.
        var deep = hall.Select(p => (Portal: p, Level: Chats().Select(t => Regex.Match(t, $@"^{Regex.Escape(p.Name[10..])}: (levels \d+-\d+, mostly (?<low>\d+)|level (?<low>\d+))",
                RegexOptions.IgnoreCase)).FirstOrDefault(m => m.Success)))
            .Where(x => x.Level is not null).Select(x => (x.Portal, Low: int.Parse(x.Level!.Groups["low"].Value))).OrderByDescending(x => x.Low).FirstOrDefault();
        if (deep.Portal is not null && deep.Low > 4)
        {
            client.Drain();
            client.SendPosition(deep.Portal.Cell, deep.Portal.X, deep.Portal.Y - 2f, deep.Portal.Z);
            client.Collect(0.5); client.Drain();
            client.Script(Wire.UseRequest, Wire.UseObject(deep.Portal.Id, id.id));
            Check(client.WaitFor(() => Chats().Any(t => Regex.IsMatch(t, @"^This portal requires level \d+\.$")), 3) &&
                  !Wire.PositionsOf(client.Inbox, id.id).Any(p => (p.Cell & 0xFFFF) >= 0x100),
                $"{deep.Portal.Name} (its creatures mostly level {deep.Low}) turns a level 5 character away: {Chats().FirstOrDefault(t => t.StartsWith("This portal"))}");
        }
        else Check(false, "@dungeons NAME finds a dungeon far above a newcomer's level");

        ulong Visit(string name)
        {
            client.Drain(); Say($"@goto {name}");
            client.WaitFor(() => Chats().Any(t => t.StartsWith($"You travel to {name}")), 4);
            var line = Chats().FirstOrDefault(t => t.StartsWith($"You travel to {name}")) ?? "";
            var match = Regex.Match(line, @"object 0x(?<id>[0-9A-F]{16})");
            client.Collect(5.2);
            return match.Success ? Convert.ToUInt64(match.Groups["id"].Value, 16) : 0;
        }

        var explorer = Visit("Arwic Explorer");
        var dispatch = false;
        for (var attempt = 0; explorer != 0 && attempt < 5 && !dispatch; attempt++)
        {
            client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(explorer, id.id));
            dispatch = client.WaitFor(() => Chats().Any(t => t.StartsWith("Quest accepted: Find the Arwic Mines Overseer.")), 1);
            if (!dispatch) client.Collect(0.4);
        }
        Check(dispatch, "the Arwic Explorer offers the mine dispatch");
        var overseer = Visit("Arwic Mines Overseer");
        client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(overseer, id.id));
        Check(client.WaitFor(() => Chats().Any(t => t.StartsWith("Quest complete: Find the Arwic Mines Overseer.")), 3),
            "delivering the dispatch to the Overseer completes the handoff");

        client.Drain(); Say("@hunt Elder Drudge Keeper");
        client.WaitFor(() => Chats().Any(t => t.StartsWith("Hunting grounds: Elder Drudge Keeper")), 4);
        var hunt = Chats().FirstOrDefault(t => t.StartsWith("Hunting grounds: Elder Drudge Keeper")) ?? "";
        var wardenId = Regex.Match(hunt, @"object 0x([0-9A-F]{16})");
        Check(wardenId.Success && Wire.PositionsOf(client.Inbox, id.id).Any(p => p.Cell == 0x7CB9010D),
            "the New Arwic Mines warden spawns inside the Arwic Mines hub");
        if (wardenId.Success)
        {
            var relocatedWarden = Convert.ToUInt64(wardenId.Groups[1].Value, 16);
            Check(client.WaitFor(() => client.Inbox.Select(Wire.Description).Any(d => d is { Cell: 0x7CB9010D } shown && shown.Id == relocatedWarden), 4),
                "the relocated warden is shown to players in the hub");
            client.Drain();
            client.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(relocatedWarden));
            Check(client.WaitFor(() => Wire.ExamineProfiles(client.Inbox).Any(p => p.Texts?.Any(t => t?.Contains("Warden of the New Arwic Mines", StringComparison.OrdinalIgnoreCase) == true) == true), 3),
                "examining the relocated warden identifies the dungeon it guards");
        }

        Visit("Isle of Tears Battle Map");
        var island = Portals(client.Transcript).FirstOrDefault(p => (p.Id & 0xFF00000000UL) == 0xFE00000000UL && (p.Id & 0xFFFF) == 0x99C4);
        Check(island is not null, "the Isle of Tears fort has a local dungeon portal");
        if (island is not null)
        {
            client.Drain(); client.SendPosition(island.Cell, island.X, island.Y - 2, island.Z); client.Collect(0.5);
            client.Script(Wire.UseRequest, Wire.UseObject(island.Id, id.id));
            Check(client.WaitFor(() => Wire.PositionsOf(client.Inbox, id.id).Any(p => p.Cell >> 16 == 0x99C4 && (p.Cell & 0xFFFF) >= 0x100), 4),
                "the local Isle of Tears portal takes the character into the correct dungeon");
        }

        client.Drain();
        client.LeaveWorld();
        Check(client.WaitFor(() => client.Has(0x10027), 3), "leaving the world is confirmed");
        client.Collect(0.5); client.Drain();
        client.DeleteCharacter(id);
        Check(client.WaitFor(() => client.Has((uint)MessageOpcode.Login__CharacterSet), 3), "the character is deleted");
        ScriptLibrary.Audit(client.Transcript, gameDirectory, Check);
        client.Logoff();
        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        return failures;
    }
}
