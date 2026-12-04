using System.Text.Json;
using System.Text.RegularExpressions;
using AC2RE.Definitions;

namespace GameplayReplay;

/// <summary>
/// Every species through the same loop (build 200, the 1.0.00 list's "melee ... combat for each species" and "binding, recall, portals,
/// indoor/outdoor transitions and safe arrival protection across species and saved locations"): a Human, a Lugian and a Tumerok, each made
/// by the 2002 creation request, defeat a creature with the species' own starter weapon, bind at the lifestone southeast of Arwic, go into
/// a dungeon (indoors) and are not struck while they arrive, then recall to the lifestone (outdoors), the binding saved.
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

            // ---- bound at the lifestone southeast of Arwic ---------------------------------------------------------------------------
            c.SendPosition(StoneCell, StoneX, StoneY, StoneZ, exactCell: true);
            c.Collect(6.0); // world objects answer a few seconds after a journey
            Say("@use Lifestone");
            var bound = c.WaitFor(() => Said("You are now bound to this lifestone."), 6);
            if (!bound) { c.Collect(6.5); Say("@use Lifestone"); bound = c.WaitFor(() => Said("You are now bound to this lifestone."), 8); }
            Check(bound, $"{species}: using the lifestone southeast of Arwic binds it ({Chats().LastOrDefault() ?? "(nothing)"})");

            // ---- into a dungeon, and the arrival grace ---------------------------------------------------------------------------------
            Say("@hunt dungeon Mines");
            var inside = c.WaitFor(() => Said("Hunting grounds: ") || Said("You travel to"), 8);
            var answer = string.Join(" | ", Chats().Take(3));
            c.Drain(); c.Collect(8.0);
            var struck = Chats().Where(t => t.Contains(" hits you") || t.Contains(" misses you")).ToList();
            Check(inside && struck.Count == 0, $"{species}: indoors in a dungeon, nothing strikes it in the 8 s after arriving ({(inside ? "" : $"the hunt said: {answer}; ")}{(struck.Count == 0 ? "none struck" : string.Join(" | ", struck.Take(2)))})");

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
