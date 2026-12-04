using System.Text.Json;
using System.Text.RegularExpressions;
using AC2RE.Definitions;

namespace GameplayReplay;

/// <summary>
/// Trading, allegiance, duels and the kingdoms, by chat command (0.4.23): an item offered and taken (it leaves one pack and
/// enters the other), gold paid, an oath of allegiance accepted with the patron's share of the vassal's experience, allegiance
/// chat, breaking it; no attack on a player outside a duel, then an agreed duel that ends with a yield at 1 health; and a pledge
/// at a kingdom's stone (found with @kingdom) with kingdom chat. Two players at the start.
/// </summary>
internal static class SocietyScenario
{
    private static (int Pack, uint Gold, string Kingdom, ulong Patron, List<uint> Entities, List<bool> Attuned) Saved(string dataPath, string name)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(dataPath));
                var c = doc.RootElement.EnumerateArray().First(x => x.GetProperty("Name").GetString() == name);
                var items = c.GetProperty("Items").EnumerateArray().Where(i => i.GetProperty("Equipped").GetUInt32() == 0).ToList();
                return (items.Count, c.GetProperty("Gold").GetUInt32(), c.TryGetProperty("Kingdom", out var k) ? k.GetString() ?? "" : "",
                    c.TryGetProperty("Patron", out var p) ? p.GetUInt64() : 0, items.Select(i => i.GetProperty("Entity").GetUInt32()).ToList(),
                    items.Select(i => i.TryGetProperty("Bonded", out var b) && b.GetBoolean()).ToList());
            }
            catch (IOException) when (attempt < 10) { Thread.Sleep(100); }
        }
    }

    public static int Run(int port, string dataPath)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        using var a = new ReplayClient(port);
        using var b = new ReplayClient(port);
        var error = a.Connect() ?? b.Connect();
        Check(error is null, "two clients log in");
        if (error is not null) return failures + 1;
        var idA = a.CreateCharacter("Tradea"); var idB = b.CreateCharacter("Tradeb");
        Check(idA.id != 0 && idB.id != 0 && a.EnterWorld(idA) && b.EnterWorld(idB), "two characters enter the world at the same starting place");
        if (idA.id == 0 || idB.id == 0) return failures + 1;
        a.SceneRenderingComplete(); b.SceneRenderingComplete();
        void Settle(double seconds) { var until = DateTime.UtcNow.AddSeconds(seconds); while (DateTime.UtcNow < until) { a.Collect(0.05); b.Collect(0.05); } }
        bool Wait(Func<bool> done, double seconds = 4) { var until = DateTime.UtcNow.AddSeconds(seconds); while (!done() && DateTime.UtcNow < until) Settle(0.1); return done(); }
        bool Heard(ReplayClient c, string text) => Wire.Chats(c.Inbox).Any(t => t.Contains(text, StringComparison.Ordinal));
        void Say(ReplayClient c, string text) => c.Script(Wire.SayRequest, Wire.Text(text));
        Settle(1.5); a.Drain(); b.Drain();

        // ---- trading ------------------------------------------------------------------------------------------------
        // A new character's pack holds only its spare starting weapons, which are attuned since 0.4.53: something to trade first
        // (a pair of boots, made as loot is, with the development aid @item).
        Say(a, "@item 47000FDC");
        Check(Wait(() => Heard(a, "is put in your backpack")), "the giver is given something it may trade (@item)");
        Settle(0.3); a.Drain();
        var before = (A: Saved(dataPath, "Tradea"), B: Saved(dataPath, "Tradeb"));
        Say(a, "@items");
        Check(Wait(() => Heard(a, "Your pack: 1 ")), "@items lists the pack with numbers");
        a.Drain();
        // The starting weapons are attuned (0.4.53): they cannot be given away. The first pack item that is not attuned is offered.
        var attuned = before.A.Attuned.IndexOf(true); var given = before.A.Attuned.IndexOf(false);
        Check(attuned >= 0 && given >= 0, $"the pack holds attuned starting weapons ({before.A.Attuned.Count(x => x)}) and other items ({before.A.Attuned.Count(x => !x)})");
        if (attuned >= 0)
        {
            Say(a, $"@give Tradeb {attuned + 1}");
            Check(Wait(() => Heard(a, "is attuned to you and cannot be given away")) && !Heard(b, "Tradea offers you"), "an attuned starting weapon cannot be given away");
            a.Drain(); b.Drain();
        }
        if (given < 0) given = 0;
        Say(a, $"@give Tradeb {given + 1}");
        Check(Wait(() => Heard(b, "Tradea offers you") && Heard(b, "@take")), "@give offers an item to a player nearby, who is asked to @take it");
        b.Drain(); a.Drain();
        Say(b, "@take");
        Check(Wait(() => Heard(b, "You take ") && Heard(a, "Tradeb takes your ")), "@take accepts it; both are told");
        Settle(0.5);
        var after = (A: Saved(dataPath, "Tradea"), B: Saved(dataPath, "Tradeb"));
        var entity = before.A.Entities[given];
        Check(after.A.Pack == before.A.Pack - 1 && after.B.Pack == before.B.Pack + 1 && after.B.Entities.Count(e => e == entity) == before.B.Entities.Count(e => e == entity) + 1,
            "the item left the giver's saved pack and is in the taker's");
        Check(Wire.DestroyedIds(a.Inbox).Any() && b.Inbox.Any(m => m.Length > 8 && BitConverter.ToUInt32(m, 0) == Wire.CreateObject),
            "the giver's game loses the item and the taker's game is given it");
        b.Drain();
        Say(b, "@take");
        Check(Wait(() => Heard(b, "Nobody is offering you anything")), "an offer is taken only once");
        a.Drain(); b.Drain();
        Say(a, "@gold 50"); Wait(() => Heard(a, "gold"));
        a.Drain();
        Say(a, "@pay Tradeb 20");
        Check(Wait(() => Heard(a, "You pay Tradeb 20 gold") && Heard(b, "Tradea pays you 20 gold")), "@pay hands over gold");
        Settle(0.3);
        Check(Saved(dataPath, "Tradeb").Gold == after.B.Gold + 20, "the gold is saved with the receiver");
        a.Drain();
        Say(a, "@pay Tradeb 999");
        Check(Wait(() => Heard(a, "You have 30 gold")), "nobody can pay more than they have");

        // ---- allegiance ---------------------------------------------------------------------------------------------
        a.Drain(); b.Drain();
        Say(b, "@swear Tradea");
        Check(Wait(() => Heard(a, "Tradeb offers you allegiance") && Heard(a, "@patron Tradeb")), "@swear offers allegiance; the patron is asked to accept");
        a.Drain(); b.Drain();
        Say(a, "@patron Tradeb");
        Check(Wait(() => Heard(b, "You swear allegiance to Tradea") && Heard(a, "Tradeb is now your vassal")), "@patron accepts the vassal");
        Settle(0.3);
        Check(Saved(dataPath, "Tradeb").Patron == idA.id, "the oath is saved with the vassal");
        a.Drain(); b.Drain();
        Say(b, "@xp 1000");
        Check(Wait(() => Heard(a, "Your vassal Tradeb passes up 100 experience")), "the patron receives 10% on top of the vassal's experience");
        a.Drain(); b.Drain();
        Say(a, "@allegiance");
        Check(Wait(() => Heard(a, "Vassals: Tradeb") && Heard(a, "Monarch: Tradea")), "@allegiance names the vassals and the monarch");
        Say(b, "@a for the crown");
        Check(Wait(() => Heard(a, "[allegiance of Tradea] Tradeb: for the crown") && Heard(b, "[allegiance of Tradea] Tradeb: for the crown")), "@a speaks to the whole allegiance");
        a.Drain(); b.Drain();
        Say(b, "@break");
        Check(Wait(() => Heard(b, "You break your allegiance to Tradea") && Heard(a, "Tradeb breaks their allegiance to you")), "@break leaves the patron, who is told");
        Settle(0.3);
        Check(Saved(dataPath, "Tradeb").Patron == 0, "and it is saved");

        // ---- the game's own Allegiance window (2 December 2026, your "fix allegiances so swearing to another works"): the requests it sends, and what it is sent back ----
        bool Called(ReplayClient client, uint function) => Wire.Calls(client.Inbox).Any(call => call.Function == function);
        a.Drain(); b.Drain();
        b.Script(0x8203000A, Wire.Identity(idA.id)); // SwearAllegiance: Tradea chosen as the patron
        Check(Wait(() => Heard(b, "You offer your allegiance to Tradea") && Heard(a, "Tradeb offers you allegiance")), "the window's Swear Allegiance offers the oath, in chat to both");
        Check(Wait(() => Called(a, 0x8203002F)), "the patron's game is sent its own Accept and Decline dialog (RequestVassal)");
        a.Drain(); b.Drain();
        a.Script(0x8203001C, Wire.Identity(idB.id)); // AcceptVassal
        Check(Wait(() => Heard(b, "You swear allegiance to Tradea") && Heard(a, "Tradeb is now your vassal")), "the dialog's Accept makes the vassal");
        Check(Wait(() => Called(a, 0x8203002D) && Called(b, 0x82030033)), "and each game is told the oath is sworn (Patron_SwearDone, Vassal_SwearDone)");
        Settle(0.3);
        Check(Saved(dataPath, "Tradeb").Patron == idA.id, "the window's oath is saved with the vassal");
        a.Drain(); b.Drain();
        b.Script(0x82030009, Wire.Identity(idA.id)); // BreakAllegiance
        Check(Wait(() => Heard(b, "You break your allegiance to Tradea") && Heard(a, "Tradeb breaks their allegiance to you")), "the window's Break leaves the patron");
        a.Drain(); b.Drain();
        b.Script(0x8203000A, Wire.Identity(idA.id));
        Wait(() => Called(a, 0x8203002F));
        a.Drain(); b.Drain();
        a.Script(0x82030029, Wire.Identity(idB.id)); // DeclineVassal
        Check(Wait(() => Heard(a, "You decline Tradeb's allegiance") && Heard(b, "Tradea declines your allegiance")), "the dialog's Decline refuses the oath, and the one who offered it is told");
        Settle(0.3);
        Check(Saved(dataPath, "Tradeb").Patron == 0, "and nobody has sworn");
        a.Drain(); b.Drain();
        a.Script(0x8203000A, Wire.Identity(idA.id));
        Check(Wait(() => Heard(a, "another player")), "choosing oneself as the patron is refused");

        // ---- player against player: only in a duel both agree to -------------------------------------------------------
        a.Drain(); b.Drain();
        a.Script(Wire.SelectRequest, Wire.Identity(idB.id)); Settle(0.3);
        a.Script(Wire.UseSkillRequest, Wire.UseSkill(77, 0x60, idB.id));
        // Since 0.4.30 the PvP rules answer (content/pvp.json): at the start, in Arwic's safe zone, only agreed duels.
Check(Wait(() => Heard(a, "Select a living enemy") || Heard(a, "safe zone") || Heard(a, "peaceful between players") || Heard(a, "conflict zone")) &&
      !Heard(b, "hits you"), "without a duel, a player cannot attack another");
        // Level 10 hits for 28: the duel is over in about 20 s however the other one regenerates.
        Say(a, $"@xp {MODAC2.Server.PlayerProgression.ForNumber(10).Experience}"); Wait(() => Heard(a, "You reached level"));
        a.Drain(); b.Drain();
        Say(a, "@duel Tradeb");
        Check(Wait(() => Heard(b, "Tradea challenges you to a duel")), "@duel challenges a player nearby");
        Say(b, "@duel Tradea");
        Check(Wait(() => Heard(a, "The duel with Tradeb begins") && Heard(b, "The duel with Tradea begins")), "the same command back accepts, and both are told");
        a.Drain(); b.Drain();
        a.Script(Wire.EnterCombatRequest, Wire.Identity(idB.id));
        // Within the duel's own 3 minutes (a duel that runs out ends with "time is up", which fails this).
        var ended = Wait(() => Heard(b, "The duel ends: Tradeb yields. Tradea wins.") && Heard(a, "The duel ends: Tradeb yields. Tradea wins."), 170);
        Settle(0.3);
        var lasted = Wire.Chats(b.Inbox).Count(t => t.StartsWith("Tradea hits you for") || t.StartsWith("Tradea critically hits you for"));
        Check(lasted > 0, $"in the duel the challenger's blows land on the other player ({lasted} blows)");
        // The winner's selection of the loser follows each blow; the last one is the health the loser is left with.
        var left = Wire.Selections(a.Inbox).Where(x => x.Id == idB.id).Select(x => (uint?)x.Health).LastOrDefault();
        Check(ended && left == 1 && !Heard(b, "You have died"),
            $"the duel ends when one is down to 1 health: they yield, nobody dies; both are told who won (left with {left?.ToString() ?? "?"} health)");
        a.Script(Wire.LeaveCombatRequest, []); Settle(0.5);
        a.Drain(); b.Drain();
        Say(a, "@duel");
        Check(Wait(() => Heard(a, "peaceful between players except in duels")), "after the duel the world is peaceful again");

        // ---- kingdoms ------------------------------------------------------------------------------------------------
        a.Drain();
        Say(a, "@kingdom");
        Check(Wait(() => Heard(a, "You are pledged to no kingdom.")), "@kingdom says you are pledged to none");
        var answer = Wire.Chats(a.Inbox).FirstOrDefault(t => t.StartsWith("You are pledged to no kingdom.")) ?? "";
        // Every stone is a "Kingdom Stone"; the kingdom to expect is the one whose stone is nearest (where @goto goes).
        var stones = Regex.Matches(answer, @"(Order of Dereth|Shadow|Dominion): ([^,]+), ([\d.]+) (m|km) away")
            .Select(x => (Kingdom: x.Groups[1].Value, Name: x.Groups[2].Value.Trim(),
                Metres: float.Parse(x.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture) * (x.Groups[4].Value == "km" ? 1000 : 1)))
            .OrderBy(x => x.Metres).ToList();
        Check(stones.Count > 0, $"and names the nearest stone of each kingdom ({answer})");
        if (stones.Count > 0)
        {
            var kingdom = stones[0].Kingdom;
            a.Drain();
            Say(a, "@goto " + stones[0].Name);
            Wait(() => Heard(a, "You travel to"), 5); Settle(3.5);
            // Level 10 is asked again (2 December 2026, your "if the kingdoms was at 10 levels and up, re-enable it"; the 2002 text: "You must be at least level N to join a Kingdom").
            // The first character is level 10 by now (the duel above); the second is still level 1: it goes to the same stone and is refused.
            b.Drain(); Say(b, "@goto " + stones[0].Name);
            Wait(() => Heard(b, "You travel to"), 5); Settle(3.5);
            b.Drain(); Say(b, "@pledge");
            Check(Wait(() => Heard(b, "You must be at least level 10 to join a Kingdom.")) && !Heard(b, "You pledge yourself") && Saved(dataPath, "Tradeb").Kingdom.Length == 0,
                "a level 1 character is refused at the stone: \"You must be at least level 10 to join a Kingdom.\"");
            a.Drain();
            Say(a, "@pledge");
            Check(Wait(() => Heard(a, $"You pledge yourself to the {kingdom}")), $"at level 10, @pledge beside a {kingdom} stone joins that kingdom");
            Settle(0.3);
            Check(Saved(dataPath, "Tradea").Kingdom == kingdom, "the pledge is saved");
            a.Drain(); b.Drain();
            Say(a, "@k for the kingdom");
            Check(Wait(() => Heard(a, $"[{kingdom}] Tradea: for the kingdom")) && !Heard(b, "for the kingdom"), "@k reaches the kingdom's members only");
            a.Drain();
            Say(a, "@renounce");
            Check(Wait(() => Heard(a, $"You renounce the {kingdom}")), "@renounce leaves it");
        }

        // ---- "@goto kingdom": a kingdom's stones, shrines and forts by name (1 December 2026, your "teleport to kingdom statues") ----
        a.Drain(); Say(a, "@goto kingdom list");
        Check(Wait(() => Heard(a, "The Order of Dereth (") && Heard(a, "The Shadow (") && Heard(a, "The Dominion (")),
            "@goto kingdom list tells every kingdom's places to pledge, numbered, with where they stand");
        foreach (var full in new[] { "Order of Dereth", "Shadow", "Dominion" })
        {
            a.Drain(); Say(a, $"@goto kingdom {full.Split(' ')[0]}");
            Check(Wait(() => Heard(a, "You teleport to") && Wire.Chats(a.Inbox).Any(t => System.Text.RegularExpressions.Regex.IsMatch(t, $@"the {full}'s place \d+ of \d+"))),
                $"@goto kingdom {full.Split(' ')[0]} takes you to the {full}'s nearest place to pledge (named by its number in @goto kingdom list)");
        }
        a.Drain(); Say(a, "@goto statues Dominion 2");
        Check(Wait(() => Heard(a, "the Dominion's place 2 of")), "@goto statues Dominion 2 goes to its second (\"statues\" is \"kingdom\", the number picks one)");
        a.Drain(); Say(a, "@goto kingdom");
        Check(Wait(() => Heard(a, "(the nearest of ")), "@goto kingdom alone goes to the nearest of all three");
        a.Drain(); Say(a, "@goto kingdom Atlantis");
        Check(Wait(() => Heard(a, "No kingdom is called \"Atlantis\"")), "a kingdom that is not one is refused, naming the three");
        a.Drain(); Say(a, "@goto kingdom 3");
        Check(Wait(() => Heard(a, "Say which kingdom's stone")), "a number without a kingdom is refused");
        Settle(3.5);

        // ---- level 10 asked at a kingdom's shrine again (2 December 2026; it was lifted on 1 December 2026, "remove level restriction on kingdom stones"); the character is level 10 by now ----
        a.Drain(); Say(a, "@goto Shrine of the Shadow");
        Wait(() => Heard(a, "You travel to"), 5); Settle(3.5);
        a.Drain(); Say(a, "@pledge");
        Check(Wait(() => Heard(a, "You pledge yourself to the Shadow")), "a level 10 character pledges at the Shadow's shrine");
        a.Drain(); Say(a, "@use Shrine of the Shadow");
        Check(Wait(() => Heard(a, "Kingdom Points with the Shadow")) && !Heard(a, "answers its members of level") && !Heard(a, "come back at level"),
            "and the shrine answers it at once with its Kingdom Points and the next skill (level 10 is enough)");
        a.Drain(); Say(a, "@renounce"); Wait(() => Heard(a, "You renounce the Shadow"));

        foreach (var (c, id) in new[] { (a, idA), (b, idB) })
        {
            c.LeaveWorld(); c.WaitFor(() => c.Has(0x10027), 3); c.Collect(0.3); c.Drain(); c.DeleteCharacter(id);
            Check(c.WaitFor(() => c.Has((uint)MessageOpcode.Login__CharacterSet), 3), "the replay removes its scratch character");
            c.Logoff();
        }
        Console.WriteLine(failures == 0 ? "ALL SOCIETY CHECKS PASSED" : $"{failures} FAILED");
        return failures;
    }
}
