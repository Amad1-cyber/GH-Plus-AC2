using System.Text.Json;
using System.Text.RegularExpressions;
using AC2RE.Definitions;

namespace GameplayReplay;

/// <summary>
/// Every species through the same loop (build 200, the 1.0.00 list's "melee ... combat for each species" and "binding, recall, portals,
/// indoor/outdoor transitions and safe arrival protection across species and saved locations"): a Human, a Lugian and a Tumerok, each made
/// by the 2002 creation request, defeat a creature with the species' own starter weapon, bind at the lifestone southeast of Arwic, go into
/// a dungeon (indoors) through the portal hall and are not struck while they arrive, leave by its exit portal (outdoors), then
/// recall to the lifestone from there, the binding saved (the portals since build 201).
/// </summary>
internal static class SpeciesScenario
{
    // The lifestone southeast of Arwic, as the real-game check binds at it.
    private const uint StoneCell = 0x76B80022;
    private const float StoneX = 85.6f, StoneY = 31.5f, StoneZ = 182.5f;

    public static int Run(int port, string? dataPath)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        foreach (var (species, name) in new[] { (SpeciesType.Human, "Kinhuman"), (SpeciesType.Lugian, "Kinlugian"), (SpeciesType.Tumerok, "Kintumerok") })
        {
            using var c = new ReplayClient(port);
            var error = c.Connect();
            Check(error is null, $"{species}: login" + (error is null ? "" : $" ({error})"));
            if (error is not null) continue;
            var id = c.CreateCharacter(name, species);
            var entered = id.id != 0 && c.EnterWorld(id);
            Check(entered, $"{species}: made by the 2002 creation request, it enters the world");
            if (!entered) { c.Logoff(); continue; }
            c.SceneRenderingComplete(); c.Collect(1.5);
            List<string> Chats() => Wire.Chats(c.Inbox).ToList();
            bool Said(string text) => Chats().Any(t => t.Contains(text, StringComparison.Ordinal));
            string First(string text) => Chats().FirstOrDefault(t => t.Contains(text, StringComparison.Ordinal)) ?? "(nothing)";
            void Say(string text) { c.Drain(); c.Script(Wire.SayRequest, Wire.Text(text)); }

            // ---- a fight with the species' own starter weapon ----------------------------------------------------------------------
            Say("@hunt level 1");
            c.WaitFor(() => Said("Hunting grounds: "), 5);
            var target = Regex.Match(First("Hunting grounds: "), @"Hunting grounds: (.+?) \(level").Groups[1].Value;
            Check(target.Length > 0, $"{species}: @hunt finds a level 1 creature ({First("Hunting grounds: ")})");
            c.Collect(4.0); // the arrival grace; then a fair fight
            var defeated = false;
            if (target.Length > 0)
            {
                Say("@calm 900"); c.Collect(0.3);
                Say($"@target {target}"); c.Collect(0.5);
                Say("@weaken 5"); c.Collect(0.5);
                Say($"@attack {target}");
                defeated = c.WaitFor(() => Said($"You defeated {target}"), 40);
                c.Script(Wire.LeaveCombatRequest, []); c.Collect(0.5);
            }
            Check(defeated, $"{species}: its starter weapon defeats the {target} ({First("You defeated")})");

            // ---- missile and magic, each with a weapon its species can hold (build 201, the 1.0.00 list's "melee, missile and magic
            // combat for each species") ------------------------------------------------------------------------------------------------
            Say("@level 10"); c.WaitFor(() => Said("(development aid)"), 3);
            foreach (var (mode, kinds) in new[] { ("missile", new[] { "bow", "crossbow", "cesta", "javelin", "blowgun", "sling" }),
                                                  ("magic", new[] { "staff", "wand", "scepter", "orb" }) })
            {
                string? held = null;
                foreach (var kind in kinds)
                {
                    Say($"@wield {kind}");
                    if (c.WaitFor(() => Said("Equipped "), 3)) { held = First("Equipped ").TrimEnd('.')["Equipped ".Length..]; break; }
                }
                Check(held is not null, $"{species}: holds a {mode} weapon its species can use ({held ?? Chats().LastOrDefault() ?? "(nothing)"})");
                if (held is null) continue;
                Say("@hunt level 1");
                c.WaitFor(() => Said("Hunting grounds: "), 5);
                var prey = Regex.Match(First("Hunting grounds: "), @"Hunting grounds: (.+?) \(level").Groups[1].Value;
                c.Collect(4.0);
                var won = false;
                if (prey.Length > 0)
                {
                    Say("@calm 900"); c.Collect(0.3);
                    Say($"@target {prey}"); c.Collect(0.5);
                    Say("@weaken 5"); c.Collect(0.5);
                    Say($"@attack {prey}");
                    won = c.WaitFor(() => Said($"You defeated {prey}"), 40);
                    c.Script(Wire.LeaveCombatRequest, []); c.Collect(0.5);
                }
                Check(won, $"{species}: its {mode} weapon, the {held}, defeats the {(prey.Length > 0 ? prey : "creature @hunt finds")} ({First("You defeated")})");
            }

            // ---- bound at the lifestone southeast of Arwic ---------------------------------------------------------------------------
            c.SendPosition(StoneCell, StoneX, StoneY, StoneZ, exactCell: true);
            c.Collect(6.0); // world objects answer a few seconds after a journey
            Say("@use Lifestone");
            var bound = c.WaitFor(() => Said("You are now bound to this lifestone."), 6);
            if (!bound) { c.Collect(6.5); Say("@use Lifestone"); bound = c.WaitFor(() => Said("You are now bound to this lifestone."), 8); }
            Check(bound, $"{species}: using the lifestone southeast of Arwic binds it ({Chats().LastOrDefault() ?? "(nothing)"})");

            // ---- through the portal hall into a dungeon (indoors), the arrival grace, and out by its exit portal (build 201) --------
            c.Drain(); Say("@goto the Lugian halls");
            c.WaitFor(() => Said("You travel to the Lugian halls"), 5); c.Collect(3.0);
            var mines = DungeonPortalsScenario.Portals(c.Transcript).DistinctBy(p => p.Id).FirstOrDefault(p => p.Name == "Portal to the Arwic Mines");
            Check(mines is not null, $"{species}: the portal hall beside the Lugian halls shows the portal to the Arwic Mines");
            if (mines is not null)
            {
                c.SendPosition(mines.Cell, mines.X, mines.Y - 2f, mines.Z); c.Collect(5.2); c.Drain();
                c.Script(Wire.UseRequest, Wire.UseObject(mines.Id, id.id));
                var inside = c.WaitFor(() => Wire.PositionsOf(c.Inbox, id.id).Any(p => p.Cell >> 16 == 0x7CB9 && (p.Cell & 0xFFFF) >= 0x100), 5);
                var room = Wire.PositionsOf(c.Inbox, id.id).LastOrDefault();
                if (inside) c.SendPosition(room.Cell, room.X, room.Y, room.Z, exactCell: true);
                c.Collect(8.0);
                var struck = Chats().Where(t => t.Contains(" hits you") || t.Contains(" misses you")).ToList();
                Check(inside && struck.Count == 0, $"{species}: the portal takes it indoors into the mines' rooms (cell 0x{room.Cell:X8}), and nothing strikes it in the 8 s after arriving ({(struck.Count == 0 ? "none struck" : string.Join(" | ", struck.Take(2)))})");
                var exit = DungeonPortalsScenario.Portals(c.Transcript).FirstOrDefault(p => (p.Id & 0xFF00000000UL) == 0xFF00000000UL && (p.Id & 0xFFFF) == 0x7CB9);
                if (exit is not null)
                {
                    Say("@calm 900"); c.Collect(0.3); c.Drain();
                    c.Script(Wire.UseRequest, Wire.UseObject(exit.Id, id.id));
                    var outside = c.WaitFor(() => Wire.PositionsOf(c.Inbox, id.id).Any(p => (p.Cell & 0xFFFF) is > 0 and <= 64), 5);
                    var hall = Wire.PositionsOf(c.Inbox, id.id).LastOrDefault();
                    Check(outside, $"{species}: the exit portal brings it back outdoors to the portal hall (cell 0x{hall.Cell:X8})");
                    if (outside) c.SendPosition(hall.Cell, hall.X, hall.Y, hall.Z, exactCell: true);
                    c.Collect(1.0);
                }
                else Check(false, $"{species}: an exit portal stands where it arrived in the mines");
            }

            // ---- recall to the lifestone, outdoors --------------------------------------------------------------------------------------
            Say("@calm 900"); c.Collect(0.3);
            Say("@recall");
            Check(c.WaitFor(() => Said("Lifestone Recall returned you"), 8), $"{species}: @recall brings it back out to its lifestone ({First("Lifestone Recall")})");
            c.Collect(1.0);
            if (dataPath is not null && File.Exists(dataPath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(dataPath));
                var saved = doc.RootElement.EnumerateArray().FirstOrDefault(ch => ch.GetProperty("Id").GetUInt64() == id.id);
                Check(saved.ValueKind == JsonValueKind.Object && saved.TryGetProperty("Binding", out var binding) && binding.ValueKind == JsonValueKind.Object &&
                      binding.GetProperty("Cell").GetUInt32() >> 16 == StoneCell >> 16,
                    $"{species}: its binding is saved at the lifestone");
            }

            c.Drain(); c.LeaveWorld(); c.Collect(1.0); c.Drain();
            c.DeleteCharacter(id); c.Collect(0.5);
            c.Logoff();
        }
        Console.WriteLine(failures == 0 ? "ALL SPECIES CHECKS PASSED" : $"{failures} FAILED");
        return failures;
    }
}
