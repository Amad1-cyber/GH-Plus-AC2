using System.Text.RegularExpressions;

namespace GameplayReplay;

/// <summary>
/// The quest system (0.4.30, your "solve/add all those specifications"): update 1 brings, besides Teltawa's hunts, a collect
/// quest (Thorsten Cragstone: Cutter Beetle mandibles from the beetles' corpses, rewarded with Hard Leather Boots), a storyline
/// warden quest (Shi Kenarea, Master of the Hunt: defeat the Elder Carrion Shreth of the Sunken Cellars, chapter 1, rewarded
/// with Studded Gauntlets) and a kingdom quest (Maera Torvaeya: only for those pledged to a kingdom). The server runs on
/// 5 December 2026. Each quest is taken from its giver, followed with @quests, done in the world, and handed in.
/// </summary>
internal static class QuestsScenario
{
    public static int Run(int port)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        using var c = new ReplayClient(port);
        var error = c.Connect();
        Check(error is null, "login and the character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return failures + 1;
        var id = c.CreateCharacter("Questwright");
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
        var died = false; // a death in a fight (see the warden's, below)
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

        // ---- a collect quest ------------------------------------------------------------------------------------------------
        var thorsten = GoTo("Thorsten Cragstone");
        Check(thorsten != 0, "@goto finds Thorsten Cragstone near Arwic");
        Use(thorsten);
        Check(c.WaitFor(() => Told("Quest accepted: Mandibles for the Mason."), 3), $"double-clicked, he gives his collect quest ({First("accepted")})");
        Use(thorsten);
        Check(c.WaitFor(() => Told("Mandibles for the Mason: 0/4 Cutter Beetle Mandibles collected."), 3), "asked again, he counts the mandibles in the pack (none yet)");
        var picked = 0; var kills = 0; var refused = 0;
        const string mandible = "Cutter Beetle Mandible";
        // The six beetles at Arwic can all die before four mandibles drop. Wait for that camp
        // to respawn if @hunt jumps to a distant creature or matches a longer name.
        for (var attempt = 0; attempt < 24 && picked < 4; attempt++)
        {
            c.Drain(); Say("@hunt Cutter Beetle");
            c.WaitFor(() => Told("Hunting grounds:") || Told("No living creature named"), 4);
            var hunt = First("Hunting grounds:");
            var local = Regex.Match(hunt, @"^Hunting grounds: Cutter Beetle \(.*\) was (?<metres>\d+) metres away");
            if (!local.Success || !int.TryParse(local.Groups["metres"].Value, out var metres) || metres > 250)
            {
                if (GoTo("Thorsten Cragstone") == 0) break;
                c.Collect(30);
                continue;
            }
            var moved = System.Diagnostics.Stopwatch.StartNew(); // world objects can be used 5 s after a server-made move
            var beetle = ObjectIn(hunt);
            c.Collect(1.0);
            if (beetle == 0 || !Defeat(beetle, "Cutter Beetle"))
            {
                if (died || GoTo("Thorsten Cragstone") == 0) break;
                continue;
            }
            kills++;
            if (!Told($"Mandibles for the Mason: a {mandible} lies on its corpse.")) continue;
            if (moved.Elapsed.TotalSeconds < 3.2) c.Collect(3.2 - moved.Elapsed.TotalSeconds); // with Use's 2.1 s: past the 5 s
            c.ApproachLastReport(beetle); // where it fell (it may have fled first)
            Use(beetle); // open the corpse
            ulong item = 0;
            if (c.WaitFor(() =>
                {
                    var window = Wire.Calls(c.Inbox).Where(call => call.Function == Wire.OpenedLootCall)
                        .Select(call => Wire.TryReadOpenedLoot(call.Args, out _)).FirstOrDefault(w => w?.Container == beetle);
                    if (window is not { } corpse) return false;
                    var created = c.Inbox.FirstOrDefault(packet => packet.Length >= 12 && BitConverter.ToUInt32(packet, 0) == Wire.CreateObject &&
                        corpse.Items.Contains(BitConverter.ToUInt64(packet, 4)) && Wire.ItemName(packet).literalValue == mandible);
                    if (created is null) return false;
                    item = BitConverter.ToUInt64(created, 4);
                    return true;
                }, 4))
            {
                Use(item);
                if (c.WaitFor(() => Told("Loot collected."), 3)) { picked++; continue; }
            }
            refused++;
        }
        Check(picked == 4, $"{kills} Cutter Beetle(s) defeated; {picked} mandibles taken from their corpses, {refused} announced drops could not be collected");
        c.Drain(); Say("@quests");
        Check(c.WaitFor(() => Told("Mandibles for the Mason: 4/4 Cutter Beetle Mandibles collected. Return to Thorsten Cragstone."), 3),
            $"@quests counts the mandibles in the pack and names the giver ({First("Mandibles for the Mason:")})");
        thorsten = GoTo("Thorsten Cragstone");
        Use(thorsten);
        Check(c.WaitFor(() => Told("Quest complete: Mandibles for the Mason."), 3), $"handed in, the quest is complete ({First("Quest complete")})");
        Check(First("Quest complete: Mandibles for the Mason.").EndsWith(" and Hard Leather Boots.", StringComparison.Ordinal), "and its reward is Hard Leather Boots");
        c.Collect(0.5);
        var destroyed = c.Transcript.Count(m => m.Length >= 12 && BitConverter.ToUInt32(m, 0) == Wire.DestroyObject && (BitConverter.ToUInt64(m, 4) >> 48) == 0x8180);
        Check(destroyed >= 4, $"the giver takes the four mandibles out of the pack ({destroyed} pack item(s) removed)");

        // ---- a storyline warden quest -----------------------------------------------------------------------------------------
        var master = GoTo("Shi Kenarea");
        Check(master != 0, "@goto finds Shi Kenarea, Master of the Hunt");
        Use(master);
        Check(c.WaitFor(() => Told("Quest accepted: The Warden Below."), 3), $"the Master of the Hunt gives the chapter's warden quest ({First("accepted")})");
        var wardenDown = false;
        // A warden (its creature's health since 1.0.2, 4x before; 1.5x damage) can still outlast a lone starter; the test hits critically every time (--dev).
        c.Drain(); Say("@crit always"); c.WaitFor(() => Told("Critical hits: always"), 3);
        for (var attempt = 0; attempt < 4 && !wardenDown; attempt++)
        {
            c.Drain(); Say("@hunt Elder Carrion Shreth");
            if (!c.WaitFor(() => Told("Hunting grounds: Elder Carrion Shreth"), 4)) continue;
            var warden = ObjectIn(First("Hunting grounds:"));
            c.Collect(2.0); // the dungeon's rooms
            if (warden != 0 && Defeat(warden, "Elder Carrion Shreth"))
                wardenDown = c.WaitFor(() => Told("The Warden Below: the warden of the Sunken Cellars is defeated."), 3);
        }
        Check(wardenDown, "down in the Sunken Cellars, the Elder Carrion Shreth (its warden) is defeated and the quest says so" +
                          (wardenDown ? "" : $" (last: {refusal})"));
        // With MODAC2_CLASSIC_START=1 (how the replays are meant to run) this fight is won. A rolled character (without it) can lose it: its weapon hits for 2-3 against the warden's
        // 188 health, which takes longer than the warden needs to kill it. Resurrect then, so that the quests after it are still tried (and the warden check says so).
        if (died) { c.Drain(); c.Script(Wire.ResurrectRequest, []); c.Collect(3.0); died = false; }
        c.Drain(); Say("@crit normal"); c.Collect(0.5);
        master = GoTo("Shi Kenarea");
        Use(master);
        Check(c.WaitFor(() => Told("Quest complete: The Warden Below.") && First("Quest complete").EndsWith(" and Studded Gauntlets.", StringComparison.Ordinal), 3),
            $"handed in: experience and Studded Gauntlets ({First("Quest complete: The Warden Below")})");

        // ---- a kingdom quest --------------------------------------------------------------------------------------------------
        var maera = GoTo("Maera Torvaeya");
        Check(maera != 0, "@goto finds Maera Torvaeya");
        // Maera also gives the wiki's Eradicate the Skyport Controllers (level 46, for the Wilds of Knorr), which a level 50 takes at once: whatever else she gives is taken first, so that what is left
        // to her is the kingdom quest. (Like Teltawa below, a giver of the game's own quests may have more work from the wiki.)
        var maeraExtras = new HashSet<string>();
        for (var offerIndex = 0; offerIndex < 4; offerIndex++)
        {
            Use(maera);
            if (c.WaitFor(() => Told("For the Kingdoms' Peace is for those who have pledged to a kingdom (@kingdom)."), 3)) break;
            var taken = Regex.Match(First("accepted:"), @"^(?:Hunt|Quest) accepted: (?<title>[^.]+)\.");
            if (taken.Success) maeraExtras.Add(taken.Groups["title"].Value);
        }
        Check(Told("For the Kingdoms' Peace is for those who have pledged to a kingdom (@kingdom)."),
            $"without a kingdom, her quest is refused ({First("Peace")}; she also gave {maeraExtras.Count}: {string.Join(" | ", maeraExtras)})");
        c.Drain(); Say("@kingdom");
        c.WaitFor(() => Told("You are pledged to no kingdom."), 3);
        var stone = Regex.Match(First("You are pledged to no kingdom."), @"(Order of Dereth|Shadow|Dominion): (?<stone>[^,]+), ");
        if (stone.Success)
        {
            c.Drain(); Say("@goto " + stone.Groups["stone"].Value.Trim());
            c.WaitFor(() => Told("You travel to"), 4); c.Collect(3.5);
            c.Drain(); Say($"@xp {MODAC2.Server.PlayerProgression.ForNumber(10).Experience}"); c.WaitFor(() => Told("You reached level"), 3); c.Collect(0.5); // level 10 to join a kingdom (0.4.93)
            c.Drain(); Say("@pledge");
            c.WaitFor(() => Told("You pledge yourself to the"), 3);
        }
        Check(Told("You pledge yourself to the"), "pledged at a kingdom stone");
        maera = GoTo("Maera Torvaeya");
        Use(maera);
        Check(c.WaitFor(() => Told("Hunt accepted: For the Kingdoms' Peace."), 3), $"pledged, she gives the kingdom quest ({First("accepted")})");
        c.Drain(); Say("@quests");
        Check(c.WaitFor(() => Told("For the Kingdoms' Peace: 0/5 creatures defeated."), 3), "@quests shows it, none defeated yet");

        // ---- a giver with several quests: each double-click adds the next (0.4.34) -------------------------------------------
        var teltawa = GoTo("Teltawa");
        Check(teltawa != 0, "@goto finds Teltawa, who has two quests in update 1");
        Use(teltawa);
        Check(c.WaitFor(() => Told("Hunt accepted: Beetles at the Door.") && Chats().Any(t => Regex.IsMatch(t, @"Teltawa has (another quest|\d+ more quests) for you: double-click again\.")), 3),
            $"double-clicked, Teltawa gives quest 1 and says there is another ({First("accepted")} | {First("Teltawa has")})");
        Use(teltawa);
        Check(c.WaitFor(() => Told("Hunt accepted: Into the Sunken Cellars."), 3), $"double-clicked again, quest 2 is added ({First("accepted")})");
        var extraQuests = new HashSet<string>();
        for (var offerIndex = 0; offerIndex < 10; offerIndex++)
        {
            Use(teltawa);
            c.WaitFor(() => Told("accepted:") || Told("Beetles at the Door: 0/6"), 3);
            var accepted = Regex.Match(First("accepted:"), @"^(?:Hunt|Quest) accepted: (?<title>[^.]+)\.");
            if (!accepted.Success) break;
            extraQuests.Add(accepted.Groups["title"].Value);
        }
        Check(Told("Beetles at the Door: 0/6 creatures defeated.") && Told("Into the Sunken Cellars: 0/8 creatures defeated.") && !Told("accepted:"),
            $"after accepting any additional work, Teltawa reports progress on both original hunts ({string.Join(" | ", Chats())})");
        c.Drain(); Say("@quests");
        Check(c.WaitFor(() => Told($"You are on {3 + extraQuests.Count + maeraExtras.Count} quests (of 12 at most):") && Told("Beetles at the Door: 0/6") && Told("Into the Sunken Cellars: 0/8") &&
                              Told("For the Kingdoms' Peace: 0/5") && extraQuests.All(q => Told(q)) && maeraExtras.All(q => Told(q)), 3),
            $"@quests lists the original hunts and every additional quest ({string.Join(" | ", Chats())})");
        c.Drain(); Say("@quests abandon Beetles");
        Check(c.WaitFor(() => Told("You give up Beetles at the Door."), 3), $"@quests abandon gives one up ({First("give up")})");
        Use(teltawa);
        Check(c.WaitFor(() => Told("Hunt accepted: Beetles at the Door."), 3), $"and Teltawa gives it again ({First("accepted")})");

        // ---- Mijeeko and her Drudge Spellcurr are gone (0.4.94, your "remove Mijooki"; she stood beside the Arwic Explorer from update 1) ------------------------
        Check(GoTo("Mijeeko") == 0 && !Told("Hunt accepted: Drudge Spellcurr"), "@goto finds no Mijeeko: she and her Drudge Spellcurr are no longer in Arwic");

        // ---- one of Asheron's Call 2's own quests (0.4.34): its name and journal from the game's data --------------------------
        c.Drain(); Say("@quests retail Armoredillo");
        c.WaitFor(() => Told("Armoredillo Doom (level "), 3);
        var offer = Regex.Match(First("Armoredillo Doom (level "), @"^Armoredillo Doom \(level (?<level>\d+)\): (?<giver>[^,]+), (?<town>[^.]+)\.$");
        Check(offer.Success, $"@quests retail names who offers Armoredillo Doom, someone living in a town ({First("Armoredillo Doom")})");
        if (offer.Success)
        {
            var name = offer.Groups["giver"].Value;
            var giver = GoTo(name);
            var took = false;
            for (var click = 0; click < 4 && giver != 0 && !took; click++) // (a giver of several quests gives them in turn)
            {
                Use(giver);
                took = c.WaitFor(() => Told("Hunt accepted: Armoredillo Doom."), 3);
            }
            Check(took && First("Hunt accepted: Armoredillo Doom.").EndsWith("Hunt accepted: Armoredillo Doom. The Armoredilloes are a menace in this region. " +
                "The Ancestor will reward those who help to stop their infestation. Kill 10 Sandy Armoredilloes.", StringComparison.Ordinal),
                $"double-clicked, {name} gives it in the game's own words ({First("Armoredillo Doom")})");
            var counted = false;
            for (var attempt = 0; attempt < 4 && took && !counted; attempt++)
            {
                c.Drain(); Say("@hunt Sandy Armoredillo");
                if (!c.WaitFor(() => Told("Hunting grounds: Sandy Armoredillo"), 4)) continue;
                var dillo = ObjectIn(First("Hunting grounds:"));
                c.Collect(1.0);
                if (dillo != 0 && Defeat(dillo, "Sandy Armoredillo")) counted = c.WaitFor(() => Told("Armoredillo Doom: 1/10 creatures defeated."), 3);
            }
            Check(counted, "a Sandy Armoredillo defeated counts for it (1/10)" + (counted ? "" : $" (last: {refusal})"));
        }

        // ---- Wasp Bane (0.5.3): the one retail hunt whose creatures the 2002 world does not place (green wasps) is offered with a
        // stand-in kin sharing their name, said in its title, by a townsperson.
        c.Drain(); Say("@quests retail Wasp Bane");
        c.WaitFor(() => Told("Wasp Bane (in Kingsland: "), 3);
        var wasp = Regex.Match(First("Wasp Bane (in Kingsland: "), @"^Wasp Bane \(in Kingsland: (?<kin>[^)]*Wasps?)\) \(level (?<level>\d+)\): (?<giver>[^,]+), (?<town>[^.]+)\.$");
        Check(wasp.Success, $"Wasp Bane is offered with a wasp kin standing in for its green wasps, by someone living in a town ({First("Wasp Bane")})");

        // ---- an escort (0.4.52) ---------------------------------------------------------------------------------------------
        // Wenna Thistlebrook, at the edge of Arwic, asks to be walked to the slope beside the Arwic Explorer (update 1). She follows
        // a few paces behind, is done when she stands within 8 m of the place, is handed in there, and then goes home.
        var wenna = GoTo("Wenna Thistlebrook");
        Check(wenna != 0, "@goto finds Wenna Thistlebrook at the edge of Arwic");
        if (wenna != 0)
        {
            var start = Wire.PositionsOf(c.Transcript, id.id).LastOrDefault();
            Use(wenna);
            Check(c.WaitFor(() => Told("Quest accepted: The Pilgrim's Road."), 3) && c.WaitFor(() => Told("Wenna Thistlebrook falls in beside you"), 2),
                $"double-clicked, she gives her escort and falls in beside the character ({First("Pilgrim")})");
            const float goalX = 93.98f, goalY = 115.45f, goalZ = 123.04f;
            var trail = new List<(float X, float Y)>();
            void Gather() { foreach (var p in Wire.PositionsOf(c.Drain(), wenna)) trail.Add((p.X, p.Y)); }
            float x = start.X, y = start.Y, z = start.Z;
            for (var steps = 0; steps < 60; steps++)
            {
                var dx = goalX - x; var dy = goalY - y; var left = MathF.Sqrt(dx * dx + dy * dy);
                if (left < 1) break;
                var stride = MathF.Min(3f, left);
                x += dx / left * stride; y += dy / left * stride; z += (goalZ - z) * stride / MathF.Max(left, 1);
                c.SendPosition(MODAC2.Server.OutdoorGrid.CellAt(0x75B9, x, y), x, y, z);
                c.Collect(0.5); Gather();
            }
            var arrived = false; var arrival = "(nothing)";
            for (var wait = 0; wait < 80 && !arrived; wait++)
            {
                c.SendPosition(MODAC2.Server.OutdoorGrid.CellAt(0x75B9, goalX, goalY), goalX, goalY, goalZ); // the real client keeps reporting
                c.Collect(0.5);
                arrived = Told("Wenna Thistlebrook has arrived safely at the Arwic Explorer's slope.");
                if (arrived) arrival = First("arrived safely");
                Gather();
            }
            var near = trail.Count > 0 ? MathF.Sqrt((trail[^1].X - goalX) * (trail[^1].X - goalX) + (trail[^1].Y - goalY) * (trail[^1].Y - goalY)) : float.MaxValue;
            Check(trail.Count >= 10, $"she walks with the character: {trail.Count} steps seen");
            Check(arrived && near <= 8.5f, $"she arrives within 8 m of the slope and says so ({near:0.0} m; {arrival})");
            Use(wenna);
            Check(c.WaitFor(() => Told("Quest complete: The Pilgrim's Road."), 3), $"spoken to there, the escort is handed in ({First("Pilgrim's Road")})");
            c.Drain(); c.Collect(6.5);
            var back = Wire.PositionsOf(c.Inbox, wenna).LastOrDefault();
            Check(back.Cell != 0 && MathF.Abs(back.X - goalX) + MathF.Abs(back.Y - goalY) > 20, $"then she goes home to Arwic ({back.X:0.0}, {back.Y:0.0})");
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
