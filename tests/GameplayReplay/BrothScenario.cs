using System.Text.RegularExpressions;

namespace GameplayReplay;

/// <summary>
/// The Broth of Tanacha (2 December 2026, your "restore quest Cauldron of Tanacha"): the game's own Cauldron of Tanacha gives the story and its five
/// parts; each part's creature leaves the game's own ingredient item; the five are handed in, and the Broth of Tanacha (a drink) is the story's reward.
/// A scenario of its own: the five hunts cost a character most of its health (nothing regenerates fast in a replay), so the quests scenario's character
/// cannot also do them. The server runs on 5 December 2026, as for the quests scenario.
/// </summary>
internal static class BrothScenario
{
    public static int Run(int port)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        using var c = new ReplayClient(port);
        var error = c.Connect();
        Check(error is null, "login and the character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return failures + 1;
        var id = c.CreateCharacter("Brothcook");
        Check(id.id != 0 && c.EnterWorld(id), "a character is created and enters the world");
        if (id.id == 0) return failures + 1;
        c.SceneRenderingComplete(); c.Collect(1.0);
        void Say(string text) => c.Script(Wire.SayRequest, Wire.Text(text));
        List<string> Chats() => Wire.Chats(c.Inbox).ToList();
        bool Told(string part) => Chats().Any(t => t.Contains(part, StringComparison.Ordinal));
        string First(string part) => Chats().FirstOrDefault(t => t.Contains(part, StringComparison.Ordinal)) ?? "(nothing)";
        static ulong ObjectIn(string line) => Regex.Match(line, @"object 0x(?<id>[0-9A-F]{16})") is { Success: true } m ? Convert.ToUInt64(m.Groups["id"].Value, 16) : 0;
        ulong GoTo(string name)
        {
            c.Drain(); Say($"@goto {name}");
            c.WaitFor(() => Told("You travel to"), 4);
            var npc = ObjectIn(First("You travel to"));
            c.Collect(3.5); // after a server-made move, world objects can be used again after 5 s (with Use's wait below)
            return npc;
        }
        void Use(ulong thing) { c.Collect(2.1); c.Drain(); c.Script(Wire.UseRequest, Wire.UseObject(thing, id.id)); } // one use per 2 s
        string refusal = "";
        var died = false; // a death in a fight: the next attempt comes back to the lifestone first (the test's weak character loses a long fight now and then)
        bool Defeat(ulong creature, string name)
        {
            var until = DateTime.UtcNow.AddSeconds(60);
            while (DateTime.UtcNow < until)
            {
                c.Drain(); c.Script(Wire.SelectRequest, Wire.Identity(creature)); c.Collect(0.3);
                c.Drain(); c.Script(Wire.EnterCombatRequest, Wire.Identity(creature));
                // Refused (not in view yet, out of range): look again shortly.
                c.WaitFor(() => Told($"You defeated {name}") || Told("Select a living enemy") || Told("out of range") || Told("You have died"), (until - DateTime.UtcNow).TotalSeconds);
                if (Told($"You defeated {name}")) { c.Script(Wire.LeaveCombatRequest, []); return true; }
                refusal = Chats().LastOrDefault() ?? "";
                if (Told("You have died")) { died = true; break; }
                c.Collect(1.0);
            }
            c.Script(Wire.LeaveCombatRequest, []);
            return false;
        }

        c.Drain(); Say($"@xp {MODAC2.Server.PlayerProgression.ForNumber(50).Experience}"); c.WaitFor(() => Told("You reached level"), 3);
        c.Collect(10.5); // the arrival protection ends

        // ---- the Broth of Tanacha (2 December 2026, your "restore quest Cauldron of Tanacha"): the game's own cauldron gives the story and its five parts; each part's creature leaves the
        // game's own ingredient; the five are handed in, and the Broth of Tanacha (a drink) is the story's reward ------------------------------------------------------------------------
        {
            var cauldron = GoTo("Cauldron of Tanacha");
            Check(cauldron != 0, "@goto finds the Cauldron of Tanacha at its place on the map");
            string[] creatures = ["Shear Beetle", "Carrion Shreth", "Elder Reedshark", "Fierce Sandy Armoredillo", "Hamekh Scraven"];
            string[] ingredients = ["Shear Beetle Flesh", "Carrion Shreth Blood", "Reedshark Elder Tendon", "Fierce Sandy Armoredillo Scale", "Hamekh Scraven Oil"];
            // Use() clears what the game said before each use, so what each use gave is collected as it comes.
            var accepted = new List<string>();
            for (var i = 0; i < 8 && accepted.Count < 6; i++)
            {
                Use(cauldron); c.Collect(0.6);
                foreach (var line in Chats().Where(t => t.StartsWith("Quest accepted: ", StringComparison.Ordinal))) accepted.Add(line);
            }
            Check(accepted.Any(t => t.StartsWith("Quest accepted: Broth of Tanacha.", StringComparison.Ordinal)) &&
                  ingredients.All(n => accepted.Any(t => t.StartsWith($"Quest accepted: The Broth: {n}.", StringComparison.Ordinal))),
                $"double-clicked, the cauldron gives the story and its five parts ({accepted.Count} accepted: {string.Join(" | ", accepted.Select(t => t.Split('.')[0]))})");
            var gathered = 0;
            for (var k = 0; k < creatures.Length; k++)
            {
                var got = false;
                for (var attempt = 0; attempt < 14 && !got; attempt++)
                {
                    if (died) { c.Drain(); c.Script(Wire.ResurrectRequest, []); c.Collect(3.0); died = false; } // back at the lifestone with full health; the hunts and what is in the pack stay
                    c.Drain(); Say($"@hunt {creatures[k]}");
                    if (!c.WaitFor(() => Told($"Hunting grounds: {creatures[k]}"), 4)) continue;
                    var moved = System.Diagnostics.Stopwatch.StartNew();
                    var beast = ObjectIn(First("Hunting grounds:"));
                    c.Collect(1.0);
                    if (beast == 0 || !Defeat(beast, creatures[k])) continue;
                    var lies = Told($"The Broth: {ingredients[k]}: ") && Told("lies on its corpse.");
                    c.Collect(1.0);
                    if (!lies) continue;
                    if (moved.Elapsed.TotalSeconds < 3.2) c.Collect(3.2 - moved.Elapsed.TotalSeconds);
                    c.ApproachLastReport(beast);
                    Use(beast);
                    if (!c.WaitFor(() => Wire.Calls(c.Inbox).Any(x => x.Function == Wire.OpenedLootCall), 4)) continue;
                    var window = Wire.Calls(c.Inbox).Where(x => x.Function == Wire.OpenedLootCall).Select(x => Wire.TryReadOpenedLoot(x.Args, out _)).FirstOrDefault(w => w is not null);
                    foreach (var item in window?.Items ?? [])
                    {
                        Use(item);
                        if (c.WaitFor(() => Told("Loot collected."), 3)) got = true;
                    }
                }
                if (got) gathered++;
            }
            Check(gathered == 5, $"each of the five creatures left the game's own ingredient for the quest and it was taken into the pack ({gathered} of 5)");
            c.Drain(); Say("@quests");
            Check(c.WaitFor(() => ingredients.All(n => Told($"The Broth: {n}: 1/1 {n} collected")), 3), $"@quests counts the five ingredients in the pack ({First("The Broth:")})");
            cauldron = GoTo("Cauldron of Tanacha");
            for (var i = 0; i < 10 && !Told("Quest complete: Broth of Tanacha."); i++) { Use(cauldron); c.Collect(0.8); }
            Check(Told("Quest complete: Broth of Tanacha.") && First("Quest complete: Broth of Tanacha.").EndsWith(" and Broth of Tanacha.", StringComparison.Ordinal),
                $"the five handed in, the Broth is done and its reward is the Broth of Tanacha ({First("Quest complete: Broth of Tanacha")})");
        }


        c.Drain();
        c.LeaveWorld();
        Check(c.WaitFor(() => c.Has(0x10027), 3), "leaving the world is confirmed");
        c.Collect(0.5); c.Drain();
        c.DeleteCharacter(id);
        Check(c.WaitFor(() => c.Has((uint)AC2RE.Definitions.MessageOpcode.Login__CharacterSet), 3), "the character is deleted");
        c.Logoff();
        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        return failures;
    }
}
