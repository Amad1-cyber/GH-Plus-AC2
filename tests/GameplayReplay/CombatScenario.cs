using System.Text.Json;
using System.Text.RegularExpressions;
using AC2RE.Definitions;
using MODAC2.Server;

namespace GameplayReplay;

/// <summary>
/// Drives the server's combat, experience, regeneration and corpse-loot code through real protocol messages,
/// against creatures from the packaged world content.
/// </summary>
internal static class CombatScenario
{
    public static int Run(int port, string worldPath, string? dataPath, bool useLootItems = false, string? gameDirectory = null)
    {
        var failures = 0;

        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        void Note(string what) => Console.WriteLine($"      {what}");

        Check(Wire.TakeCorpseItem(0x8140A96BE95A2E22, 0x2000000000000001, 0x8191000000000001)
            .SequenceEqual(Wire.RecordedCorpseTake) && Wire.RecordedCorpseTake.Length == 240,
            "single-item loot uses the real 2002 game's captured 240-byte request, byte for byte");

        using var client = new ReplayClient(port);
        var error = client.Connect();
        Check(error is null, "login, handshake and character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return 1;

        var id = client.CreateCharacter();
        Check(id.id != 0, $"character created (id 0x{id.id:X16})");
        if (id.id == 0) return 1;
        var playerId = id.id;

        Check(client.EnterWorld(id), "the avatar object arrives");
        client.SceneRenderingComplete();
        client.Collect(1.5);
        var entry = client.Drain();
        var entryVitals = Wire.VitalValues(entry).ToList();
        Check(entryVitals.Any(v => v.Key == 0x12E && v.Value == 1) && entryVitals.Any(v => v.Key == 0x100 && v.Value == 10) &&
              entryVitals.Any(v => v.Key == 0x101 && v.Value == 25),
            "enters at level 1 with 10 health and 25 vigor (Kingsland's curve, 0.4.59)");
        var starterItems = Wire.CreatedIds(entry, 0x8180).ToList();
        Check(starterItems.Count > 0, $"starter equipment is sent ({starterItems.Count} item(s))");
        Check(Wire.Calls(entry).Any(c => c.Function == Wire.InitializeCall), "the inventory initialisation call is sent");

        // An item's name is the game data's own string, template and variables, for the game to fill in. A name sent
        // as the literal text "{{item}} " left the pack showing placeholder icons and the examine panel nameless.
        var itemObjects = entry.Where(p => p.Length >= 48 && BitConverter.ToUInt32(p, 0) == Wire.CreateObject &&
                                           BitConverter.ToUInt64(p, 4) >> 48 == 0x8180).ToList();
        // Kingsland's own items (the Beginner's Manual in every starting pack since 0.4.75) are drawn as the Runic Talisman and keep
        // their literal names (InventoryGameplay.HydrateItems); the 2002 game's items carry its own.
        const uint KingslandsOwn = 0x470010D4;
        var nativeObjects = itemObjects.Where(p => Wire.ItemWeenie(p).Entity != KingslandsOwn).ToList();
        var itemNames = nativeObjects.Select(Wire.ItemName).ToList();
        Check(itemObjects.Count == starterItems.Count && itemNames.Count > 0 && itemNames.All(n => n.literalValue is null && n.tableDid.id != 0 && n.variables.Count > 0),
            $"each of the game's starter items is sent with its native name and the variables that complete it ({itemNames.Count} of {itemObjects.Count} item(s))");

        // The examine panel waits for an answer to every request it makes.
        client.Drain();
        var selfRequest = Wire.ExamineRequest(playerId);
        client.Script(Wire.ExamineRequestFunction, selfRequest);
        Check(client.WaitFor(() => Wire.ExamineProfiles(client.Inbox).Any(), 3), "examining yourself is answered");
        var mine = Wire.ExamineProfiles(client.Inbox).FirstOrDefault();
        Check(mine.WellFormed && !mine.Extended && mine.Echo.SequenceEqual(Wire.ExamineNative(selfRequest)),
            "the profile is well formed and echoes the request it answers");
        // The 2002 client reads type, order and appearance for EVERY node, a break included, and nothing after the nodes.
        // (Before 0.4.6 the breaks lacked the appearance word and the game left the panel on "Waiting for response from server".)
        Check(mine.OrdersIncrease, "every node carries its own order, counting up, as the 2002 client's node reader expects");
        // The appearance word is the row's colour to the 2002 client (RGBAColor, ac2client.exe 0x45C180): opaque white, not the
        // faint red (0x33BE4035) and faint green (0x7004964A) that the game showed for the old words.
        Check(mine.Colours is { Count: > 0 } colours && colours.All(c => c == 0xFFFFFFFF),
            $"every row of the examine panel is opaque white ({string.Join(", ", (mine.Colours ?? []).Distinct().Select(c => $"0x{c:X8}"))})");
        Check(mine.Texts.Count > 0 && mine.Texts[0] == "Muda" && new[] { "Human", "Level 1", "Health: 10 / 10", "Vigor: 25 / 25", "Experience: 0 (0 to spend on skills)" }.All(mine.Texts.Contains) &&
              mine.Texts.Any(t => t.StartsWith("Gold: 0; skill credits: ")) &&
              mine.Texts.Contains("Attributes: Strength 1, Intellect 1, Wisdom 1, Coordination 1, Endurance 1, Speed 1, Will 1, Focus 1"),
            $"examining yourself shows your name, species, level, health, experience, gold and your attributes ({string.Join(" | ", mine.Texts)})");
        // The layout the 2002 game really uses, from a recorded session: [kind][object id], not the later [kind][admin][id].
        Check(Wire.ExamineRequest(0x8180000000000102UL, graphId: 0x3BD7).SequenceEqual(Wire.RecordedExamineOfItem) &&
              Wire.ExamineRequest(0, clear: true, graphId: 0x3BE8).SequenceEqual(Wire.RecordedExamineClear) &&
              Wire.RecordedExamineOfItem.Length == 40 && Wire.RecordedExamineClear.Length == 32,
            "the test's examine requests are byte for byte what the real game sent (40 bytes for an object, 32 to clear)");
        client.Drain();
        // The same request from a game that adds an admin word and a tab word is still understood.
        var adminRequest = Wire.ExamineRequest(playerId, legacy: true);
        client.Script(Wire.ExamineRequestFunction, adminRequest);
        client.WaitFor(() => Wire.ExamineProfiles(client.Inbox, 16).Any(), 3);
        var older = Wire.ExamineProfiles(client.Inbox, 16).FirstOrDefault();
        Check(older.WellFormed && !older.Extended && older.Echo.SequenceEqual(Wire.ExamineNative(adminRequest)) && older.Texts.Contains("Level 1"),
            "a request with an admin word is answered about the right object");
        client.Drain();
        var extendedRequest = Wire.ExamineRequest(playerId, extended: true, legacy: true);
        client.Script(Wire.ExamineRequestFunction, extendedRequest);
        client.WaitFor(() => Wire.ExamineProfiles(client.Inbox, 20).Any(), 3);
        var newer = Wire.ExamineProfiles(client.Inbox, 20).FirstOrDefault();
        Check(newer.WellFormed && newer.Extended && newer.Echo.SequenceEqual(Wire.ExamineNative(extendedRequest)) && newer.Texts.Contains("Level 1"),
            "a request with the newer tab word is answered in kind");
        client.Drain();
        client.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(nativeObjects.Select(p => BitConverter.ToUInt64(p, 4)).DefaultIfEmpty(starterItems[0]).First()));
        client.WaitFor(() => Wire.ExamineProfiles(client.Inbox).Any(), 3);
        var item = Wire.ExamineProfiles(client.Inbox).FirstOrDefault();
        Check(item.WellFormed && item.Texts.Skip(1).Any(t => t == "Equipped in your main hand." || t == "In your backpack."),
            $"examining a pack or equipped item says where it is ({string.Join(" | ", item.Texts.Skip(1))})");
        client.Drain();
        client.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(0x8140DEADBEEF0002UL));
        client.WaitFor(() => Wire.ExamineProfiles(client.Inbox).Any(), 3);
        var unknown = Wire.ExamineProfiles(client.Inbox).FirstOrDefault();
        Check(unknown.WellFormed && unknown.Texts.Contains("That object is not available to examine."),
            "examining something that is not there is answered, not left waiting");
        client.Drain();
        client.Script(Wire.ExamineRequestFunction, Wire.RecordedExamineClear);
        Check(!client.WaitFor(() => Wire.ExamineProfiles(client.Inbox).Any(), 0.7), "clearing the examine panel (the real 32-byte request) needs no answer");
        client.Drain();
        client.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(0, clear: true, legacy: true));
        Check(!client.WaitFor(() => Wire.ExamineProfiles(client.Inbox).Any(), 0.7), "so does the longer clear request of later games");
        client.Drain();

        // Requests that must be refused politely, not crash the server.
        client.Script(Wire.EnterCombatRequest, []);
        Check(client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.StartsWith("Select a living enemy")), 3),
            "attacking with nothing selected is refused");
        client.Script(Wire.LeaveCombatRequest, []);
        client.Collect(0.3);
        client.Drain();
        client.Script(Wire.OpenLootRequest, Wire.Identity(0x8140DEADBEEF0001UL));
        Check(client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.StartsWith("This loot request is no longer valid")), 3),
            "opening a corpse that does not exist is refused");
        client.Drain();

        var candidates = Candidate.Load(worldPath);
        Check(candidates.Count > 0, $"the world content has {candidates.Count} creature placements with a combat profile and a loot table");

        // Developer aid (the test server runs with --dev): @hunt moves next to an easy creature that drops loot.
        var everything = Candidate.Load(worldPath, onlyUseful: false);
        client.Drain();
        client.Script(Wire.SayRequest, Wire.Text("@hunt"));
        Check(client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.StartsWith("Hunting grounds:")), 4), "@hunt reports where it moved the character");
        var arrivals = Wire.PositionsOf(client.Inbox, playerId).ToList();
        var arrival = arrivals.LastOrDefault();
        // 2.5 m west of the creature, in the cell that really contains that spot. The server stands creatures on the installed
        // ground (SurfacePlacement), so the height may differ a little from the captured one.
        var easy = everything.FirstOrDefault(c => ReplayClient.Outdoor(c.Cell, c.X - 2.5f, c.Y) is var spot && spot.Cell == arrival.Cell &&
                                                  MathF.Abs(spot.X - arrival.X) < 0.01f && MathF.Abs(spot.Y - arrival.Y) < 0.01f && MathF.Abs(c.Z - arrival.Z) < 3f);
        // An easy creature: 2 to 6 health on Kingsland's curve (the game's 20 to 60 at the first levels), a weak blow.
        Check(arrivals.Count > 0 && easy is not null && KingslandScale.Health(easy.Health, easy.Level) is >= 2 and <= 6 && easy.Damage <= 12,
            easy is null ? "@hunt moves the character next to a creature from the world content"
                         : $"@hunt arrives 2.5 metres from entity 0x{easy.Entity:X8} ({easy.Health} health, {easy.Damage} damage)");
        if (easy is not null)
        {
            Wire.Selection? chosen = null;
            for (var attempt = 0; attempt < 5 && chosen is null; attempt++)
            {
                client.Collect(0.8);
                client.Script(Wire.SelectRequest, Wire.Identity(easy.Iid));
                client.WaitFor(() => Wire.Selections(client.Inbox).Any(s => s.Id == easy.Iid), 0.5);
                if (Wire.Selections(client.Inbox).Any(s => s.Id == easy.Iid))
                    chosen = Wire.Selections(client.Inbox).First(s => s.Id == easy.Iid);
            }
            // Its profile's health on Kingsland's curve at its level (0.4.59).
            Check(chosen is { } picked && picked.Health == KingslandScale.Health(easy.Health, easy.Level),
                $"the creature @hunt chose can be selected right away ({chosen?.Health} health: its profile's {easy.Health} on Kingsland's curve)");
        }
        client.Drain();
        client.Script(Wire.SayRequest, Wire.Text("@start"));
        Check(client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.StartsWith("You return to your starting place")), 4), "@start answers");
        var home = Wire.PositionsOf(client.Inbox, playerId).LastOrDefault();
        Check(home.Cell == 0x75B90031 && MathF.Abs(home.X - 131.13126f) < 0.01f && MathF.Abs(home.Y - 13.535009f) < 0.01f,
            "@start puts the character back at Arwic");
        client.Collect(0.5);
        client.Drain();

        ulong totalXp = 0; uint gold = 0; var kills = 0; var lootFound = false; var lootTaken = 0;
        // Gold a drawn drop pays instead of the item (the moccasins, and since 1.0.4 the Wood Dagger): told as "You find N pyreal gold".
        static uint FoundGold(IEnumerable<byte[]> messages) => (uint)Wire.Chats(messages)
            .Select(t => Regex.Match(t, @"^You find (\d+) pyreal gold")).Where(m => m.Success).Sum(m => long.Parse(m.Groups[1].Value));
        uint goldFoundCounted = 0;
        uint lastHealth = 100; uint lastMax = 100; var regenFrom = 0;
        var killedEntities = new HashSet<uint>(); var unseen = new Dictionary<uint, int>();
        var started = DateTime.UtcNow;
        // Every kill drops treasure (the development aid): the first creature's own drop was often a Wood Dagger, which is pyreal gold since
        // 1.0.4, so its corpse could be empty and the run went on, wounded, into creatures that killed the level-1 character (build 215's
        // runs). An empty corpse's window is DeathReplay's check.
        client.Script(Wire.SayRequest, Wire.Text("@treasure always"));
        client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.Contains("treasure", StringComparison.OrdinalIgnoreCase)), 3);
        client.Drain();

        foreach (var c in candidates)
        {
            if (kills >= 8 || lootFound || (DateTime.UtcNow - started).TotalSeconds > 170) break;
            if (killedEntities.Contains(c.Entity) || unseen.GetValueOrDefault(c.Entity) >= 3) continue;

            // Stand next to the creature (the server takes the client's reported position) and select it.
            client.Drain();
            client.SendPosition(c.Cell, c.X + 1f, c.Y, c.Z);
            Wire.Selection? selected = null;
            for (var attempt = 0; attempt < 5 && selected is null; attempt++)
            {
                client.Collect(0.8);
                client.Script(Wire.SelectRequest, Wire.Identity(c.Iid));
                client.WaitFor(() => Wire.Selections(client.Inbox).Any(s => s.Id == c.Iid), 0.5);
                if (Wire.Selections(client.Inbox).Any(s => s.Id == c.Iid))
                    selected = Wire.Selections(client.Inbox).First(s => s.Id == c.Iid);
            }
            if (selected is not { } sel)
            {
                unseen[c.Entity] = unseen.GetValueOrDefault(c.Entity) + 1;
                Note($"skipped entity 0x{c.Entity:X8}: that placement is not in the world the installed game data allows");
                continue;
            }
            client.Drain();
            // Its profile's health on Kingsland's curve at its level (0.4.59, KingslandScale).
            var health = KingslandScale.Health(c.Health, c.Level);
            Check(sel.Health == health && sel.Maximum == health,
                $"entity 0x{c.Entity:X8} (level {c.Level}) is selected with {sel.Health}/{sel.Maximum} health: its profile's {c.Health} on Kingsland's curve ({health})");

            client.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(c.Iid));
            client.WaitFor(() => Wire.ExamineProfiles(client.Inbox).Any(), 3);
            var creature = Wire.ExamineProfiles(client.Inbox).FirstOrDefault();
            var chance = creature.Texts.Select(t => System.Text.RegularExpressions.Regex.Match(t ?? "", @"^Chance to hit this target: (\d+)%$"))
                .FirstOrDefault(m => m.Success);
            Check(creature.WellFormed && creature.Texts.Contains($"Level {c.Level}") && creature.Texts.Contains($"Health: {health} / {health}") &&
                  chance is not null && int.Parse(chance.Groups[1].Value) is >= 5 and <= 95,
                $"examining the creature shows its level, health and your chance to hit it ({string.Join(" | ", creature.Texts.Skip(1))})");
            client.Drain();

            var before = PlayerProgression.ForExperience(totalXp);
            var fight = Fight(c);

            if (fight.Died)
            {
                Note($"the character died to entity 0x{c.Entity:X8}; resurrecting");
                client.Drain();
                client.Script(Wire.ResurrectRequest, []);
                // Up to the maximum vitae allows (stat 0x107, the game's "cached maximum"), which deaths lower by 5% each.
                Check(client.WaitFor(() => Wire.VitalValues(client.Transcript).LastOrDefault(v => v.Key == 0x107) is { Value: > 0 } cap &&
                                           cap.Value <= KingslandScale.Health(before.Health, before.Number) && Wire.VitalValues(client.Inbox).Any(v => v.Key == 0x102 && v.Value == cap.Value), 4),
                    "resurrecting restores health to the maximum vitae allows, at most the level's own");
                client.Collect(0.5);
                client.Drain();
                killedEntities.Add(c.Entity); // too strong for a level 1 character; try another kind
                continue;
            }
            if (!fight.Defeated)
            {
                Check(false, $"entity 0x{c.Entity:X8} was not defeated within 60 seconds");
                killedEntities.Add(c.Entity);
                client.Script(Wire.LeaveCombatRequest, []);
                client.Collect(0.5);
                client.Drain();
                continue;
            }

            kills++; killedEntities.Add(c.Entity);
            totalXp += c.Xp; gold += Math.Max(1, c.Level);
            var after = PlayerProgression.ForExperience(totalXp);
            CheckKill(c, fight.Log, before, after);

            // A creature that wandered in may still be fighting the character (since 0.4.51 creatures go round what stands in their
            // way, so a passer-by reaches it more often): the development aid @calm lets the character go, so the loot and the
            // regeneration below are seen out of combat. The health to regenerate from is the latest, after any such blow.
            client.Script(Wire.SayRequest, Wire.Text("@calm"));
            client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.StartsWith("Calm:")), 2);
            lastHealth = Wire.VitalValues(fight.Log.Concat(client.Inbox)).Where(v => v.Key == 0x102).Select(v => v.Value).DefaultIfEmpty(lastHealth).Last();
            // The most health can be: the level's own on Kingsland's curve (0.4.59), lowered by vitae (stat 0x107) after a death. A fight
            // whose every blow at the character missed leaves it there, with nothing to regenerate (build 171's suite: 10 of 10).
            var levelMax = KingslandScale.Health(after.Health, after.Number);
            var vitae = Wire.VitalValues(client.Transcript).LastOrDefault(v => v.Key == 0x107);
            lastMax = vitae.Value > 0 ? Math.Min(levelMax, vitae.Value) : levelMax;
            regenFrom = client.Transcript.Count;

            client.Script(Wire.LeaveCombatRequest, []);
            Check(client.WaitFor(() => client.Has(Wire.CombatMode) && Wire.Calls(client.Inbox).Any(x => x.Function == Wire.CombatFlagCall), 2),
                "leaving combat is acknowledged");
            client.Drain();

            var lootDropped = Wire.Chats(fight.Log).Any(t => t.Contains("found loot on its corpse"));
            client.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(c.Iid));
            client.WaitFor(() => Wire.ExamineProfiles(client.Inbox).Any(), 3);
            var corpseProfile = Wire.ExamineProfiles(client.Inbox).FirstOrDefault();
            Check(corpseProfile.WellFormed && corpseProfile.Texts.Contains("Defeated.") &&
                  corpseProfile.Texts.Contains(lootDropped ? "You can loot this corpse." : "There is nothing to loot."),
                $"examining the corpse says it is defeated and whether you can loot it ({string.Join(" | ", corpseProfile.Texts.Skip(1))})");
            client.Drain();

            if (lootDropped)
            {
                lootTaken += LootCorpse(c);
                lootFound = true;
            }
            else
            {
                client.ApproachLastReport(c.Iid); client.Drain();
                client.Script(Wire.UseRequest, Wire.UseObject(c.Iid, playerId));
                // Since 0.4.53 a corpse with nothing in it opens its (empty) loot window all the same.
                Check(client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.StartsWith("This corpse has no items left")) &&
                        Wire.Calls(client.Inbox).Any(x => x.Function == Wire.OpenedLootCall && Wire.TryReadOpenedLoot(x.Args, out _) is { } w && w.Container == c.Iid && w.Items.Count == 0), 3),
                    $"a corpse that dropped nothing opens an empty loot window and says so (entity 0x{c.Entity:X8})");
                client.Collect(1.2); // the server ignores world-use requests for a second after one
                client.Drain();
            }
        }

        Check(kills > 0, $"{kills} creature(s) were defeated");
        Check(lootFound, "a defeated creature dropped loot that could be collected");

        // Health regenerates out of combat: the game's 2 every two seconds on Kingsland's curve (0.4.59), a tenth of it at level 1,
        // so a whole point comes back within ten seconds (the fractions carried from tick to tick).
        if (kills > 0 && lastHealth < lastMax)
        {
            var regen = client.WaitFor(() => Wire.VitalValues(client.Transcript.Skip(regenFrom))
                .Any(v => v.Key == 0x102 && v.Value > lastHealth), 12);
            Check(regen, $"health regenerates out of combat (was {lastHealth} of {lastMax})");
        }
        else Note("regeneration not checked: the character took no damage");

        // Your 0.4.53 report: "the attacks on sword and staff [do nothing], the bow does attack, and the sword is very hard to
        // attack". The game's attack button sends the weapon's own skill (a staff's Mind Lash 0x60, a sword's 0xB0): since 0.4.54 it
        // is the weapon's basic attack (a staff's 20 m bolt), and every attack reaches the 4 m creatures strike from, and more.
        if (dataPath is not null)
        {
            Check(WeaponReaches("Apprentice Staff", 0x60, 15f), "the staff's own attack button reaches a creature 15 m away (its 20 m magic bolt)");
            Check(WeaponReaches("Rusty Sword", 0xB0, 4.2f), "the sword's own attack button reaches a creature 4.2 m away (creatures strike from 4 m)");
        }

        client.Drain();
        client.LeaveWorld();
        Check(client.WaitFor(() => client.Has(0x10027), 3), "leaving the world is confirmed");
        client.Collect(0.5);

        if (dataPath is not null)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(dataPath));
            var saved = doc.RootElement.EnumerateArray().Where(e => e.GetProperty("Name").GetString() == "Muda").ToList();
            if (saved.Count != 1) Check(false, "the character is in the saved file");
            else
            {
                var ch = saved[0];
                gold += FoundGold(client.Transcript) - goldFoundCounted; // gold found on corpses the kills above did not count
                Check(ch.GetProperty("Experience").GetUInt64() == totalXp && ch.GetProperty("Gold").GetUInt32() == gold &&
                      ch.GetProperty("Level").GetUInt32() == PlayerProgression.ForExperience(totalXp).Number,
                    $"experience {totalXp}, gold {gold} and level {PlayerProgression.ForExperience(totalXp).Number} were saved");
                Check(ch.GetProperty("Items").GetArrayLength() == starterItems.Count + lootTaken,
                    $"the saved backpack holds the {starterItems.Count} starter item(s) plus {lootTaken} looted item(s)");
                Check(ch.GetProperty("Items").EnumerateArray().Select(i => i.GetProperty("Name").GetString() ?? "")
                          .All(n => n.Trim().Length > 0 && !n.Contains("{{") && !n.Contains('[')),
                    "every saved item has a readable name, not a template or a grammar tag");
            }
        }

        client.Drain();
        client.DeleteCharacter(id);
        Check(client.WaitFor(() => client.Has((uint)MessageOpcode.Login__CharacterSet), 3), "the character is deleted");

        ScriptLibrary.Audit(client.Transcript, gameDirectory, Check);
        client.Logoff();
        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        return failures;

        // ---- scenario pieces -----------------------------------------------------------------------------

        /// <summary>Equips a starting weapon, stands <paramref name="metres"/> from a living creature and uses the weapon's own skill on it.</summary>
        bool WeaponReaches(string weapon, uint skillId, float metres)
        {
            // The range check should start before creatures can hit the weakened character. A successful attack
            // ends this protection, so release the pursuers again as soon as the attack result arrives.
            if (!CalmCreatures()) return false;
            ulong itemId;
            using (var doc = JsonDocument.Parse(File.ReadAllText(dataPath!)))
                itemId = doc.RootElement.EnumerateArray().Single(ch => ch.GetProperty("Id").GetUInt64() == playerId).GetProperty("Items")
                    .EnumerateArray().Where(i => i.GetProperty("Name").GetString() == weapon).Select(i => i.GetProperty("Id").GetUInt64()).FirstOrDefault();
            if (itemId == 0) { Note($"no {weapon} in the pack"); return false; }
            client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(itemId, playerId));
            client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.StartsWith("Equipped") || t.Contains(" is already ")), 3);
            foreach (var c in candidates.Where(c => !killedEntities.Contains(c.Entity)).Take(12))
            {
                client.Drain();
                client.SendPosition(c.Cell, c.X - metres, c.Y, c.Z);
                client.Collect(1.0);
                client.Script(Wire.SelectRequest, Wire.Identity(c.Iid));
                if (!client.WaitFor(() => Wire.Selections(client.Inbox).Any(s => s.Id == c.Iid && s.Health > 0), 1)) continue;
                client.Collect(2.2); // past the previous attack's wait
                client.Drain();
                client.Script(Wire.UseSkillRequest, Wire.UseSkill(1, skillId, c.Iid));
                client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.StartsWith("You hit") || t.StartsWith("Critical hit") ||
                    t.StartsWith("Your attack misses") || t.Contains("out of range") || t.StartsWith("Equip a weapon") ||
                    t.StartsWith("Select") || t.Contains("while dead")), 3);
                var said = Wire.Chats(client.Inbox).ToList();
                Note($"{weapon} at {metres} m: {string.Join(" | ", said.Take(3))}");
                return CalmCreatures() && said.Any(t => t.StartsWith("You hit") || t.StartsWith("Critical hit") || t.StartsWith("Your attack misses")) &&
                       !said.Any(t => t.Contains("out of range"));
            }
            Note($"no living creature could be selected for the {weapon}");
            return false;
        }

        bool CalmCreatures()
        {
            client.Drain();
            client.Script(Wire.SayRequest, Wire.Text("@calm"));
            if (client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.StartsWith("Calm:")), 2)) return true;
            Note("the server did not confirm that the creature pursuit ended");
            return false;
        }

        (bool Defeated, bool Died, List<byte[]> Log) Fight(Candidate c)
        {
            var log = new List<byte[]>();
            client.Script(Wire.EnterCombatRequest, Wire.Identity(c.Iid));
            var deadline = DateTime.UtcNow.AddSeconds(60);
            var nextPosition = DateTime.UtcNow.AddSeconds(2);
            while (DateTime.UtcNow < deadline)
            {
                client.Collect(0.4);
                log.AddRange(client.Drain());
                if (DateTime.UtcNow >= nextPosition)
                {
                    // The real client keeps reporting its position; the player keeps up with a creature that flees (0.4.53).
                    var at = Wire.PositionsOf(log, c.Iid).LastOrDefault();
                    if (at.Cell != 0) client.SendPosition(at.Cell, at.X + 1f, at.Y, at.Z);
                    else client.SendPosition(c.Cell, c.X + 1f, c.Y, c.Z);
                    nextPosition = DateTime.UtcNow.AddSeconds(Wire.Chats(log).Any(t => t.EndsWith(" turns and flees!")) ? 0.4 : 2);
                }
                var chats = Wire.Chats(log).ToList();
                if (chats.Any(t => t.StartsWith("You defeated "))) return (true, false, log);
                if (chats.Any(t => t.StartsWith("You have died"))) return (false, true, log);
                // Out of reach the auto-attack waits for the target (0.4.53); only a target gone for good ends the fight.
                if (chats.Any(t => t.StartsWith("Select a living enemy"))) break;
            }
            return (false, false, log);
        }

        void CheckKill(Candidate c, List<byte[]> log, PlayerLevel before, PlayerLevel after)
        {
            var chats = Wire.Chats(log).ToList();
            Check(log.Any(p => BitConverter.ToUInt32(p, 0) == Wire.CombatMode) &&
                  Wire.Calls(log).Any(x => x.Function == Wire.CombatFlagCall && BitConverter.ToUInt32(x.Args, 4) == 1),
                "entering combat sends the combat mode and the combat flag");

            // A hit does the normal damage, or 1.5 times it when its own line says it was critical (5% of hits, by chance), on
            // Kingsland's curve at the character's level, in whole points (0.4.60, KingslandScale).
            static uint Critical(uint damage) => Math.Max(damage + 1, (uint)Math.Round(damage * 1.5, MidpointRounding.AwayFromZero));
            var swings = chats.Select(t => Regex.Match(t, @"^(Critical hit! )?You hit .+ for ([\d,]+) damage\.$")).Where(m => m.Success)
                .Select(m => (Critical: m.Groups[1].Success, Damage: (double)uint.Parse(m.Groups[2].Value, System.Globalization.NumberStyles.AllowThousands, System.Globalization.CultureInfo.InvariantCulture))).ToList();
            var hits = swings.Select(s => s.Damage).ToList();
            var strongest = (uint)(8 + before.Number * 2);
            // Each blow rolls within its weapon's damage range (0.4.60, Weapons): between the least any weapon does and the most.
            (uint Low, uint High) Range(bool critical)
            {
                var blow = critical ? Critical(strongest) : strongest;
                return Weapons.Envelope(blow, before.Number);
            }
            bool InRange((bool Critical, double Damage) s) => Range(s.Critical) is var r && s.Damage >= r.Low && s.Damage <= r.High;
            var whole = KingslandScale.Health(c.Health, c.Level);
            // The creature falls on the blow whose running total reaches its health.
            Check(swings.Count > 0 && swings.Take(swings.Count - 1).All(InRange) &&
                  swings[^1].Damage > 0 && swings[^1].Damage <= Range(swings[^1].Critical).High &&
                  hits.Take(hits.Count - 1).Sum() < whole && hits.Sum() == whole,
                $"{hits.Count} hit(s) of {string.Join(", ", hits)} (each {Range(false).Low}-{Range(false).High}, {Range(true).Low}-{Range(true).High} when critical: " +
                $"{swings.Count(s => s.Critical)} were) bring down the creature's {whole} health");

            var series = Wire.ObjectStatValues(log, c.Iid, 0x102).ToList();
            var expected = new List<uint>(); uint left = whole;
            foreach (var h in hits)
            {
                var points = KingslandScale.Points(left, h);
                if (points == 0) continue;
                left -= points; expected.Add(left);
            }
            Check(series.SequenceEqual(expected), $"the creature's health updates follow the hits' whole points: {string.Join(" > ", series)}");

            // The damage number over the creature (0.4.33, your "damage counter points"). Since 0.4.67 the blow's own story carries it:
            // its damage hook's health change (StoryHookData 0x800), which the game tells in its own line ("You hit the X with ... for
            // N points of damage", 0 before) and floats as the blow lands. A blow whose story cannot carry it has the creature's own
            // damage story as before (the 2002 layout: PhysicsStory flags 2 and the attacker, one hook of type 1: the creature,
            // result 0x40000008, minus the damage; 52 bytes). Either way one number per hit, in order.
            var stories = new List<int>();
            foreach (var p in log)
            {
                if (p.Length == 52 && BitConverter.ToUInt32(p, 0) == 0x100A8 && BitConverter.ToUInt64(p, 4) == c.Iid &&
                    BitConverter.ToUInt32(p, 16) == 2 && BitConverter.ToUInt64(p, 20) == playerId && BitConverter.ToUInt32(p, 28) == 1 &&
                    BitConverter.ToUInt32(p, 32) == 0x981 && BitConverter.ToUInt64(p, 36) == c.Iid && BitConverter.ToUInt32(p, 44) == 0x40000008)
                    stories.Add(-BitConverter.ToInt32(p, 48));
                else
                    foreach (var told in Wire.SkillStories([p], playerId).Where(s => s.Target == c.Iid))
                        stories.AddRange(told.Hooks.Where(h => h.Health is not null).Select(h => -h.Health!.Value));
            }
            // The game floats whole numbers: every blow the same number its line tells (KingslandScale.Floating).
            Check(stories.SequenceEqual(hits.Select(KingslandScale.Floating)), $"each hit floats its damage over the creature, once ({string.Join(", ", stories)})");
            var creatureStamps = Wire.VisualStamps(log, c.Iid).ToList();
            Check(creatureStamps.Count >= hits.Count + 1 && creatureStamps.Zip(creatureStamps.Skip(1)).All(p => p.Second == (ushort)(p.First + 1)),
                $"the creature's visual updates (damage stories, health, swings, death) run on one sequence without a gap ({creatureStamps.First()}..{creatureStamps.Last()})");

            // Only the blows of the creature being fought: another creature that wanders in and joins hits for its own damage.
            var kill = chats.Select(t => Regex.Match(t, @"^You defeated (?<name>.+?)(?:,| and) earned (?<xp>\d+) experience")).FirstOrDefault(m => m.Success);
            var foe = kill?.Groups["name"].Value ?? "";
            var own = chats.Where(t => foe.Length > 0 && (t.StartsWith(foe + " ") || t.StartsWith("The " + foe + " "))).ToList();
            var attacks = own.Count(t => t.EndsWith(" misses you.") || Regex.IsMatch(t, @" (critically )?hits you for [\d,]+ damage[.!]$"));
            Check(attacks > 0, $"the creature retaliated ({attacks} attack(s); {chats.Count(t => t.EndsWith(" misses you.") || t.Contains(" hits you for ")) - attacks} by others)");
            // Its profile damage on Kingsland's curve at its own level, in whole points.
            var its = KingslandScale.Shown(KingslandScale.Damage(c.Damage, c.Level));
            var itsCritical = KingslandScale.Shown(KingslandScale.Damage(Critical(c.Damage), c.Level));
            var wrong = own.Select(t => Regex.Match(t, @" hits you for ([\d,]+) damage\.$")).Where(m => m.Success)
                .Any(m => m.Groups[1].Value != its) ||
                own.Select(t => Regex.Match(t, @" critically hits you for ([\d,]+) damage!$")).Where(m => m.Success)
                .Any(m => m.Groups[1].Value != itsCritical);
            Check(!wrong, $"every hit of the creature fought does its profile damage on Kingsland's curve ({c.Damage}: {its}, or {itsCritical} when critical)");

            // 0.4.52: the character's basic attacks are stories naming its race's own auto-attack for the weapon (a Human's bow:
            // Hum_Mi_AutoAttackMissile1-5, 0xC7-0xCB; melee: Hum_Me_AutoAttack1-5, 0x7A-0x7E), carrying its hooks with the roll's
            // result: for the bow the arrow created and fired at the creature, then the damage hook. Since 0.4.67 the damage hook of a
            // hit carries its number (above); a miss's carries none, and no other hook ever does.
            var mine = Wire.SkillStories(log, playerId).Where(s => s.Skill is >= 0xC7 and <= 0xCB or >= 0x7A and <= 0x7E).ToList();
            var missedMine = chats.Count(t => t.StartsWith("Your attack misses "));
            Check(mine.Count > 0 && mine.All(s => s.WellFormed && s.Target == c.Iid && s.Hooks.Count > 0 && s.Hooks.Take(s.Hooks.Count - 1).All(h => h.Health is null) &&
                                                  (s.Hooks[^1].Health is null) == (s.Hooks[^1].Result == 0x40000007) &&
                                                  s.Hooks[^1].Type == 1 && s.Hooks[^1].Target == c.Iid),
                $"each basic attack is a story naming the race's auto-attack for the weapon, ending in a damage hook on the creature " +
                $"({mine.Count} stories: {string.Join(", ", mine.Take(6).Select(s => $"0x{s.Skill:X}:{string.Join("", s.Hooks.Select(h => h.Type))}"))})");
            Check(mine.Count(s => s.Hooks[^1].Result is 0x40000008 or 0x40000009) == swings.Count && mine.Count(s => s.Hooks[^1].Result == 0x40000007) == missedMine,
                $"its stories say hit or critical for each hit the chat reports and miss for each miss ({swings.Count} hit, {missedMine} missed)");
            Check(mine.Where(s => s.Skill is >= 0xC7 and <= 0xCB).All(s => s.Hooks.Select(h => h.Type).SequenceEqual([2u, 3u, 1u])),
                "a bow's attack creates its arrow and fires it at the creature before the damage hook");
            // The creature's blows are told with their results too (the generic melee auto-attack, 0x6): a story with no motion of
            // its own, sent with the swing, so the game draws the character's flinch, or its evade when the blow misses.
            if (!Regex.IsMatch(foe, "Sorcerer|Shaman|Warlock|Mystic|Druid"))
            {
                var blows = Wire.SkillStories(log, c.Iid, hooksOnly: true).ToList();
                var missedMe = own.Count(t => t.EndsWith(" misses you."));
                Check(blows.Count == attacks && blows.All(b => b.WellFormed && b.Skill == 6 && b.Hooks.Count == 1 && b.Hooks[0].Type == 1 && b.Hooks[0].Target == playerId) &&
                      blows.Count(b => b.Hooks[0].Result == 0x40000007) == missedMe,
                    $"each of the creature's blows is told with its result, a miss as a miss ({blows.Count} for {attacks} blow(s), {missedMe} missed)");
            }

            Check(kill is not null && uint.Parse(kill.Groups["xp"].Value) == c.Xp, $"the kill message reports {c.Xp} experience");

            var xp = Wire.ExperienceValues(log).Where(v => v.Key == 0x12C).Select(v => v.Value).DefaultIfEmpty(0UL).Last();
            var available = Wire.ExperienceValues(log).Where(v => v.Key == 0x12D).Select(v => v.Value).DefaultIfEmpty(0UL).Last();
            Check(xp == totalXp && available == totalXp, $"total experience is {totalXp}");
            var foundNow = FoundGold(log); gold += foundNow; goldFoundCounted += foundNow;
            var goldNow = Wire.VitalValues(log).Where(v => v.Key == 0xC1C).Select(v => v.Value).DefaultIfEmpty(0u).Last();
            Check(goldNow == gold, $"gold is {gold} (level {c.Level} creature{(foundNow > 0 ? $", and {foundNow} found on its corpse" : "")})");

            if (after.Number > before.Number)
            {
                Check(chats.Contains($"You reached level {after.Number}!"), $"the level-up to {after.Number} is announced");
                var level = Wire.VitalValues(log).Where(v => v.Key == 0x12E).Select(v => v.Value).DefaultIfEmpty(0u).Last();
                var maxHealth = Wire.VitalValues(log).Where(v => v.Key == 0x100).Select(v => v.Value).DefaultIfEmpty(0u).Last();
                Check(level == after.Number && maxHealth == after.Health, $"level {after.Number} brings {after.Health} maximum health");
                Check(Wire.Calls(log).Any(x => x.Function == 0x8214000E), "the skill panel is refreshed for the new credits");
                Check(!Wire.BehaviorsOf(log, playerId).Any(b => b is >= 0x4100012B and <= 0x4100012E),
                    "level-up keeps its victory cheer without adding a victory dance");
            }
        }

        /// <summary>Opens the corpse, closes/reopens it and collects every item with the recorded 2002 move request.</summary>
        int LootCorpse(Candidate c)
        {
            client.ApproachLastReport(c.Iid); // where it fell (it may have fled first)
            client.Drain();
            client.Script(Wire.UseRequest, Wire.UseObject(c.Iid, playerId));
            bool LootOpened() => Wire.Calls(client.Inbox).Any(x => x.Function == Wire.OpenedLootCall);
            bool UseCoolingDown() => Wire.Chats(client.Inbox).Any(t => t.StartsWith("Wait a moment"));
            client.WaitFor(() => LootOpened() || UseCoolingDown(), 4);
            // A use within 5 s of a server move (a travel: @hunt's arrival) is told to wait; a quick kill can fall inside it (3 December,
            // build 159: killed 4 s after the travel, refused again 1.2 s later). Try again until the wait is over.
            for (var tries = 0; tries < 6 && !LootOpened() && UseCoolingDown(); tries++)
            {
                client.Collect(1.2);
                client.Drain();
                client.Script(Wire.UseRequest, Wire.UseObject(c.Iid, playerId));
                client.WaitFor(() => LootOpened() || UseCoolingDown(), 4);
            }
            var opened = LootOpened();
            var openLog = client.Drain();
            Check(opened, opened ? "using the corpse opens the loot window" :
                $"using the corpse opens the loot window (response: {string.Join(" / ", Wire.Chats(openLog))})");
            if (!opened) return 0;

            var shown = Wire.CreatedIds(openLog, 0x8191).ToList();
            var listed = Wire.TryReadOpenedLoot(Wire.Calls(openLog).First(x => x.Function == Wire.OpenedLootCall).Args, out var problem);
            Check(listed is not null, "the loot window call is in the 2002 layout: status, packs list, items list, container and nothing more" +
                (listed is null ? $" ({problem})" : ""));
            if (listed is not { } loot) return 0;
            Check(loot.Status == 0 && loot.Packs.Count == 0, $"it reports success and no packs (status {loot.Status}, {loot.Packs.Count} pack(s))");
            Check(shown.Count > 0 && loot.Container == c.Iid && loot.Items.Order().SequenceEqual(shown.Order()),
                $"the window lists the {shown.Count} corpse item(s) that were created");

            // The game sends one use per double-click. A second double-click within the server's one-second wait gets the
            // window again, not "Wait a moment before using another world object."
            client.Script(Wire.UseRequest, Wire.UseObject(c.Iid, playerId));
            client.WaitFor(() => Wire.Calls(client.Inbox).Any(x => x.Function == Wire.OpenedLootCall) || Wire.Chats(client.Inbox).Any(), 2);
            var repeatLog = client.Drain();
            Check(Wire.Calls(repeatLog).Any(x => x.Function == Wire.OpenedLootCall && Wire.TryReadOpenedLoot(x.Args, out _) is { } again && again.Container == c.Iid) &&
                  !Wire.Chats(repeatLog).Any(t => t.StartsWith("Wait a moment")),
                "using the corpse again at once re-sends its window instead of a \"Wait a moment\" refusal" +
                (Wire.Chats(repeatLog).FirstOrDefault() is { } said0 ? $" (said '{said0}')" : ""));

            client.Script(Wire.CloseLootRequest, Wire.Identity(c.Iid));
            Check(client.WaitFor(() => Wire.Calls(client.Inbox).Any(x => x.Function == Wire.ClosedLootCall && Wire.ClosedLootContainer(x.Args) == c.Iid), 3),
                "closing the window is acknowledged");
            client.Drain();

            client.Script(Wire.OpenLootRequest, Wire.Identity(c.Iid));
            Check(client.WaitFor(() => Wire.Calls(client.Inbox).Any(x => x.Function == Wire.OpenedLootCall), 3), "the corpse can be reopened");
            var reopenedLoot = Wire.Calls(client.Drain()).Where(x => x.Function == Wire.OpenedLootCall).Select(x => Wire.TryReadOpenedLoot(x.Args, out _)).FirstOrDefault();
            Check(reopenedLoot is { } reopened && reopened.Container == c.Iid && reopened.Items.Order().SequenceEqual(shown.Order()),
                "and the reopened window lists the same items, in the same layout");

            List<ulong> SavedBag()
            {
                if (dataPath is null) return [];
                using var doc = JsonDocument.Parse(File.ReadAllText(dataPath));
                return doc.RootElement.EnumerateArray().Single(ch => ch.GetProperty("Id").GetUInt64() == playerId)
                    .GetProperty("Items").EnumerateArray().Where(i => i.GetProperty("Equipped").GetUInt32() == 0)
                    .Select(i => i.GetProperty("Id").GetUInt64()).ToList();
            }

            void RefusedMove(byte[] request, string reason)
            {
                var before = SavedBag();
                client.Script(Wire.TakeItemRequest, request);
                var answered = client.WaitFor(() => Wire.LootMoveReplies(client.Inbox).Any(), 3);
                var log = client.Drain();
                var replies = Wire.LootMoveReplies(log).ToList();
                Check(answered && replies.Count == 1 && replies[0].WellFormed && replies[0].Error != 0,
                    reason + ": answered with a 2002 move refusal to finish the pending action");
                // Only the corpse's items and the pack's count: a creature's or an old corpse's removal nearby in the same seconds is not
                // the move's (build 174's suite failed on one while the soak and the real-game check ran beside it).
                var destroyed = Wire.DestroyedIds(log).Where(id => shown.Contains(id) || before.Contains(id)).ToList();
                Check(!Wire.CreatedIds(log, 0x8180).Any() && destroyed.Count == 0 && SavedBag().SequenceEqual(before),
                    reason + ": no item granted, removed or saved" + (destroyed.Count == 0 ? "" : $" (removed: {string.Join(", ", destroyed.Select(id => $"0x{id:X16}"))})"));
            }
            RefusedMove(Wire.TakeCorpseItem(c.Iid, playerId + 999, shown[0]), "another player's identity");
            RefusedMove(Wire.TakeCorpseItem(c.Iid, playerId, shown[0], source: 31), "a stale source ordinal");
            RefusedMove(Wire.TakeCorpseItem(c.Iid, playerId, 0x8191FFFFFFFFFFFF), "an item not on this corpse");
            // Where the corpse lies: where the creature fell (it may have fled first, 0.4.53), else its spawn point.
            var fell = Wire.PositionsOf(client.Transcript, c.Iid).LastOrDefault();
            if (fell.Cell == 0) fell = (c.Cell, c.X, c.Y, c.Z);
            client.SendPosition(fell.Cell, fell.X + 10, fell.Y, fell.Z);
            client.Collect(0.3);
            RefusedMove(Wire.TakeCorpseItem(c.Iid, playerId, shown[0]), "a pickup more than four metres away");
            client.SendPosition(fell.Cell, fell.X + 1, fell.Y, fell.Z);
            client.Collect(0.3);

            // A full pack (build 200, the 1.0.00 list's "full packs"): the take is refused with the 2002 move refusal and nothing moves.
            client.Script(Wire.SayRequest, Wire.Text($"@fill {Backpack.Capacity}"));
            client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.StartsWith("Your backpack holds")), 10);
            client.Collect(0.5); client.Drain();
            RefusedMove(Wire.TakeCorpseItem(c.Iid, playerId, shown[0]), "a take into a full pack");
            client.Script(Wire.SayRequest, Wire.Text("@fill 0 47000FDC"));
            client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.StartsWith("Your backpack holds")), 10);
            client.Collect(0.5); client.Drain();

            // Corrupt or truncated descriptors may not grant anything, even though their source looks like a corpse.
            var malformed = Wire.TakeCorpseItem(c.Iid, playerId, shown[0]);
            malformed[196 + 35] = 1; // item id cannot be an object reference
            client.Script(Wire.TakeItemRequest, malformed);
            Check(client.WaitFor(() => Wire.Chats(client.Inbox).Contains("The loot request could not be read."), 3),
                "a corrupt 2002 move tag is refused");
            Check(!Wire.CreatedIds(client.Drain(), 0x8180).Any(), "the corrupt move grants no item");

            var gameCorpse = new List<ulong>(shown);
            var gamePack = SavedBag();
            var allTransfers = new List<byte[]>();
            var collected = 0;
            foreach (var original in shown)
            {
                // The captured drop onto slot 8 appends to a short pack. Also exercise insertion at its beginning.
                var destination = useLootItems ? (uint)gamePack.Count : collected == 0 ? 8u : 0u;
                client.Script(useLootItems ? Wire.UseRequest : Wire.TakeItemRequest, useLootItems
                    ? Wire.UseObject(original, playerId) : Wire.TakeCorpseItem(c.Iid, playerId, original, destination: destination));
                var answered = client.WaitFor(() => Wire.Chats(client.Inbox).Contains("Loot collected."), 3);
                var log = client.Drain();
                allTransfers.AddRange(log);
                var replies = Wire.LootMoveReplies(log).ToList();
                Check(answered && replies.Count == 1 && replies[0].WellFormed && replies[0].Error == 0 &&
                      replies[0].Original == original && replies[0].Corpse == c.Iid && replies[0].Player == playerId,
                    "taking an item receives one successful 42-word MoveItem_Done for the original request");
                if (replies.Count != 1 || !replies[0].WellFormed || replies[0].Error != 0) continue;
                var ack = replies[0];
                var expectedSlot = Math.Min(destination, (uint)gamePack.Count);
                var modelError = Wire.ApplyLootMove(gameCorpse, gamePack, ack);
                Check(modelError is null && ack.PackSlot == expectedSlot && (dataPath is null || SavedBag().SequenceEqual(gamePack)),
                    "the client's corpse/pack lists follow the acknowledgement and match the saved pack order" +
                    (modelError is null ? "" : ": " + modelError));
                // The corpse's copy goes a few seconds after the take since 1.0.4 (late clicks of a triple-click are answered while it exists).
                if (!log.Any(p => p.Length >= 12 && BitConverter.ToUInt32(p, 0) == Wire.DestroyObject && BitConverter.ToUInt64(p, 4) == original))
                { client.WaitFor(() => client.Inbox.Any(p => p.Length >= 12 && BitConverter.ToUInt32(p, 0) == Wire.DestroyObject && BitConverter.ToUInt64(p, 4) == original), 5);
                  var later = client.Drain(); log.AddRange(later); allTransfers.AddRange(later); }
                var createAt = log.FindIndex(p => p.Length >= 12 && BitConverter.ToUInt32(p, 0) == Wire.CreateObject && BitConverter.ToUInt64(p, 4) == ack.Granted);
                var doneAt = log.FindIndex(p => Wire.Calls([p]).Any(call => call.Function == Wire.MoveItemDoneCall));
                var destroyAt = log.FindIndex(p => p.Length >= 12 && BitConverter.ToUInt32(p, 0) == Wire.DestroyObject && BitConverter.ToUInt64(p, 4) == original);
                Check(createAt >= 0 && createAt < doneAt && destroyAt > doneAt,
                    "the new backpack object exists before MoveItem_Done, and the corpse object survives until after it");
                if (useLootItems)
                {
                    var usedAt = log.FindIndex(p => Wire.ItemUses([p]).Any(u => u.WellFormed && u.Item == original && u.Error == 0));
                    Check(usedAt > doneAt && usedAt < destroyAt,
                        "double-click pickup finishes its use after the move, before the original item is removed");
                }
                Check(!Wire.Calls(log).Any(call => call.Function == Wire.InitializeCall),
                    "the game updates its own pack without a full inventory reset");
                collected++;
            }
            Check(collected == shown.Count && gameCorpse.Count == 0, $"all {shown.Count} corpse item(s) move to the pack");
            Check(Wire.Calls(allTransfers).Any(x => x.Function == Wire.ClosedLootCall && Wire.ClosedLootContainer(x.Args) == c.Iid),
                "the empty window is closed after the transfers");
            RefusedMove(Wire.TakeCorpseItem(c.Iid, playerId, shown[0]), "repeating an already completed pickup");
            client.Script(Wire.UseRequest, Wire.UseObject(shown[0], playerId));
            Check(client.WaitFor(() => Wire.ItemUses(client.Inbox).Any(u => u.WellFormed && u.Item == shown[0]) &&
                Wire.Chats(client.Inbox).Contains("That corpse item is no longer available."), 3),
                "double-clicking an expired corpse item finishes the use without granting it again");
            client.Drain();

            client.Script(Wire.TakeAllRequest, Wire.TakeAll(c.Iid, playerId));
            Check(client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.StartsWith("This loot request is no longer valid")), 3),
                "taking from an emptied corpse is refused");
            client.Drain();
            return collected;
        }
    }
}
