using System.Text.RegularExpressions;

namespace GameplayReplay;

/// <summary>
/// The wiki's quests (2 December 2026, your "restore all quests of the world ... add all content using AI + the internet + the files of Fallen Kings and online resources"):
/// content/wiki-quests.json and wiki-places.json, made by tools/WikiQuests from the old guides. A plain kill quest of an NPC the game already has (Grey Ondaros of Arwic, five
/// Tanglefoot Vermin) is taken, done and handed in; a giver the wiki places and the game never did (Jlorryen of Shoushi, at 10.1N 21.0E) stands where the guide has him and gives his
/// story with its three parts; a story with a collect part and a kill part (Bartholis of Ankoro) and a chain (Shimatar's two culls: the second waits for the first). The server runs
/// on 5 December 2026, as for the quests scenario.
/// </summary>
internal static class WikiScenario
{
    public static int Run(int port)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        using var c = new ReplayClient(port);
        var error = c.Connect();
        Check(error is null, "login and the character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return failures + 1;
        var id = c.CreateCharacter("Wikihunter");
        Check(id.id != 0 && c.EnterWorld(id), "a character is created and enters the world");
        if (id.id == 0) return failures + 1;
        c.SceneRenderingComplete(); c.Collect(1.0);
        void Say(string text) => c.Script(Wire.SayRequest, Wire.Text(text));
        List<string> Chats() => Wire.Chats(c.Inbox).ToList();
        bool Told(string part) => Chats().Any(t => t.Contains(part, StringComparison.Ordinal));
        string First(string part) => Chats().FirstOrDefault(t => t.Contains(part, StringComparison.Ordinal)) ?? "(nothing)";
        static ulong ObjectIn(string line) => Regex.Match(line, @"object 0x(?<id>[0-9A-F]{16})") is { Success: true } m ? Convert.ToUInt64(m.Groups["id"].Value, 16) : 0;
        // The scene in steps (Networking grade 4, 2 December 2026, your "after fix the loading issue of its zoning in the game, it freezes momentarily"): on arrival the game is told the nearest 16
        // objects, and the rest follow a tenth of a second apart, not all of up to 256 in one burst (what it builds in one frame). The objects told at the arrival and after 3.5 s are counted.
        int sceneEarly = 0, sceneLater = 0;
        int CreatesSoFar() => c.Inbox.Count(p => p.Length >= 4 && BitConverter.ToUInt32(p, 0) == Wire.CreateObject);
        ulong GoTo(string name)
        {
            c.Drain(); Say($"@goto {name}");
            c.WaitFor(() => Told("You travel to"), 4);
            sceneEarly = CreatesSoFar();
            var npc = ObjectIn(First("You travel to"));
            c.Collect(3.5); // after a server-made move, world objects can be used again after 5 s (with Use's wait below)
            sceneLater = CreatesSoFar();
            return npc;
        }
        void Use(ulong thing) { c.Collect(2.1); c.Drain(); c.Script(Wire.UseRequest, Wire.UseObject(thing, id.id)); } // one use per 2 s
        string refusal = "";
        var died = false;
        bool Defeat(ulong creature, string name)
        {
            var until = DateTime.UtcNow.AddSeconds(60);
            while (DateTime.UtcNow < until)
            {
                c.Drain(); c.Script(Wire.SelectRequest, Wire.Identity(creature)); c.Collect(0.3);
                c.Drain(); c.Script(Wire.EnterCombatRequest, Wire.Identity(creature));
                c.WaitFor(() => Told($"You defeated {name}") || Told("Select a living enemy") || Told("out of range") || Told("You have died"), (until - DateTime.UtcNow).TotalSeconds);
                if (Told($"You defeated {name}")) { c.Script(Wire.LeaveCombatRequest, []); return true; }
                refusal = Chats().LastOrDefault() ?? "";
                if (Told("You have died")) { died = true; break; }
                c.Collect(1.0);
            }
            c.Script(Wire.LeaveCombatRequest, []);
            return false;
        }
        // Takes whatever the giver gives, one double-click each, until nothing more comes: what was accepted, in order.
        List<string> TakeAll(ulong giver, int most = 8)
        {
            var taken = new List<string>();
            for (var i = 0; i < most; i++)
            {
                Use(giver); c.Collect(0.6);
                var got = Chats().Where(t => t.StartsWith("Quest accepted: ", StringComparison.Ordinal) || t.StartsWith("Hunt accepted: ", StringComparison.Ordinal)).ToList();
                if (got.Count == 0) break;
                taken.AddRange(got);
            }
            return taken;
        }
        static string Names(IEnumerable<string> accepted) => string.Join(" | ", accepted.Select(t => t.Split('.')[0]));

        c.Drain(); Say($"@xp {MODAC2.Server.PlayerProgression.ForNumber(50).Experience}"); c.WaitFor(() => Told("You reached level"), 3);
        c.Collect(10.5); // the arrival protection ends

        // ---- the scene in steps (Networking grade 4, 2 December 2026, your "after fix the loading issue of its zoning in the game, it freezes momentarily"): on arrival the game is told the
        // nearest 16 objects, and the rest follow a tenth of a second apart, not all of up to 256 in one burst (what it builds in one frame) --------------------------------------
        // ---- a plain kill quest of an NPC the game already has ---------------------------------------------------------------------
        var grey = GoTo("Grey Ondaros");
        Check(grey != 0, "@goto finds Grey Ondaros of Arwic");
        Check(sceneEarly <= 16 + 16 && sceneLater >= sceneEarly, $"on arrival the game is told at most a step or two of the scene at once ({sceneEarly} objects in the first beat, {sceneLater} after 3.5 s)");
        var greys = TakeAll(grey);
        Check(greys.Any(t => t.StartsWith("Hunt accepted: Destroy the Tanglefoot Vermin.", StringComparison.Ordinal)),
            $"double-clicked, Grey Ondaros gives the wiki's Destroy the Tanglefoot Vermin ({Names(greys)})");
        var killed = 0;
        for (var attempt = 0; attempt < 14 && killed < 5; attempt++)
        {
            if (died) { c.Drain(); c.Script(Wire.ResurrectRequest, []); c.Collect(3.0); died = false; }
            c.Drain(); Say("@hunt Tanglefoot Vermin");
            if (!c.WaitFor(() => Told("Hunting grounds: Tanglefoot Vermin"), 4)) continue;
            var vermin = ObjectIn(First("Hunting grounds:"));
            c.Collect(1.0);
            if (vermin != 0 && Defeat(vermin, "Tanglefoot Vermin") && c.WaitFor(() => Told($"Destroy the Tanglefoot Vermin: {killed + 1}/5 creatures defeated."), 3)) killed++;
        }
        Check(killed == 5, $"five Tanglefoot Vermin defeated, each counted ({killed}/5)" + (killed == 5 ? "" : $" (last: {refusal})"));
        grey = GoTo("Grey Ondaros");
        Use(grey);
        Check(c.WaitFor(() => Told("Hunt complete: Destroy the Tanglefoot Vermin. You receive 150 experience."), 3),
            $"handed in, the wiki's 150 experience is paid ({First("Hunt complete")})");
        Use(grey);
        Check(c.WaitFor(() => Told("You can repeat Destroy the Tanglefoot Vermin in"), 3), $"and it comes round again after the wiki's 20 hours ({First("repeat")})");

        // ---- a giver the wiki places and the game never did ---------------------------------------------------------------------------
        var jlorryen = GoTo("Jlorryen");
        Check(jlorryen != 0, $"@goto finds Jlorryen of Shoushi, whom the game never placed ({First("You travel to")})");
        var crones = TakeAll(jlorryen);
        Check(crones.Count == 4 && crones.Any(t => t.StartsWith("Quest accepted: A Calamity of Crones.", StringComparison.Ordinal)) &&
              new[] { "Pain Crone", "Torment Crone", "Beldam Crone" }.All(k => crones.Any(t => t.StartsWith($"Hunt accepted: A Calamity of Crones: {k}.", StringComparison.Ordinal))),
            $"double-clicked, Jlorryen gives the story and its three parts ({crones.Count}: {Names(crones)})");
        c.Drain(); Say("@quests");
        Check(c.WaitFor(() => Told("A Calamity of Crones: Pain Crone: 0/6") && Told("A Calamity of Crones: Torment Crone: 0/8") && Told("A Calamity of Crones: Beldam Crone: 0/9") &&
                              Told("A Calamity of Crones: 0/3 parts of the story done"), 3),
            $"@quests counts the three hunts and the story ({First("A Calamity of Crones")})");
        Use(jlorryen); // nothing finished, nothing more to give: he tells how it stands
        Check(c.WaitFor(() => Told("A Calamity of Crones: Pain Crone: 0/6 creatures defeated."), 3), $"asked again, Jlorryen tells how the hunts stand ({First("Pain Crone")})");
        c.Drain(); c.Script(Wire.SelectRequest, Wire.Identity(jlorryen)); c.Collect(0.4);
        c.Drain(); Say("@ask 1");
        Check(c.WaitFor(() => Told("Jlorryen: Page 1/1: I am Jlorryen of Shoushi."), 3), $"his own words are his, and he has just the one page ({First("Page 1")})");

        // The quest log holds twelve: the stories below need room, so Jlorryen's four are given up (by their exact titles).
        foreach (var title in new[] { "A Calamity of Crones: Pain Crone", "A Calamity of Crones: Torment Crone", "A Calamity of Crones: Beldam Crone", "A Calamity of Crones" })
        { c.Drain(); Say($"@quests abandon {title}"); c.WaitFor(() => Told($"You give up {title}."), 3); }
        Check(Told("You give up A Calamity of Crones."), "the four of Jlorryen's story can be given up, and he offers them again");

        // ---- a story with a collect part and a kill part ---------------------------------------------------------------------------------
        var bartholis = GoTo("Bartholis");
        var rangers = TakeAll(bartholis);
        Check(rangers.Count == 2 && rangers[0].StartsWith("Quest accepted: Ranger's Best Friend.", StringComparison.Ordinal) &&
              rangers.Any(t => t.StartsWith("Quest accepted: Ranger's Best Friend: Mucor Claws.", StringComparison.Ordinal)),
            $"Bartholis of Ankoro gives the story and the first part, the claws ({Names(rangers)})");
        c.Drain(); Say("@quests");
        Check(c.WaitFor(() => Told("Ranger's Best Friend: Mucor Claws: 0/6 Mucor Claws collected") && Told("Ranger's Best Friend: 0/2 parts of the story done"), 3),
            $"@quests counts the claws and the story ({First("Mucor Claws")})");
        Use(bartholis);
        Check(c.WaitFor(() => Told("Ranger's Best Friend: Devolved Mucor comes after Ranger's Best Friend: Mucor Claws."), 3),
            $"the Devolved Mucor wait until the claws are handed in ({First("comes after")})");

        // ---- a chain: the second cull waits for the first ----------------------------------------------------------------------------------
        var shimatar = GoTo("Shimatar");
        var culls = TakeAll(shimatar);
        Check(culls.Count == 1 && culls[0].StartsWith("Hunt accepted: Cull the Degenerate Mucor.", StringComparison.Ordinal), $"Shimatar of Hakata gives the first cull alone ({Names(culls)})");
        Use(shimatar);
        Check(c.WaitFor(() => Told("Cull the Devolved Mucor comes after Cull the Degenerate Mucor."), 3), $"the second waits for the first ({First("comes after")})");

        // ---- an errand with a repeat time, from one person the game has to another ---------------------------------------------------------------------------
        // The log holds twelve, and Kanten has twelve entries of his own (his three newest errands among them): the three of the checks above are given up first, so that what is left is his wait.
        foreach (var title in new[] { "Ranger's Best Friend: Mucor Claws", "Ranger's Best Friend", "Cull the Degenerate Mucor" })
        { c.Drain(); Say($"@quests abandon {title}"); c.WaitFor(() => Told($"You give up {title}."), 3); }
        var kanten = GoTo("Kanten");
        var kantens = TakeAll(kanten, 6);
        Check(kantens.Any(t => t.StartsWith("Quest accepted: Gambling Debt.", StringComparison.Ordinal)), $"Kanten of Cavendo gives the wiki's errand Gambling Debt ({Names(kantens)})");
        var orven = GoTo("Orven");
        Use(orven);
        Check(c.WaitFor(() => Told("Quest complete: Gambling Debt. You receive 1000 experience."), 3), $"handed to Orven in Arwic, the wiki's 1000 experience is paid ({First("Gambling Debt")})");
        kanten = GoTo("Kanten");
        var others = TakeAll(kanten, 8); // Kanten has other work too (the wiki's Glyph Swap, Attack Preparation, You've Got to Be Kidding): take it all, so that what is left is the wait
        Use(kanten);
        Check(c.WaitFor(() => Told("More work later: You can repeat Gambling Debt in"), 3), $"and the errand comes round again after its two hours, as the wiki has it ({First("repeat")}; he also gave {others.Count} other quests)");

        // The quest log holds twelve: the rest is played by a second character.
        c.Drain(); c.LeaveWorld(); c.WaitFor(() => c.Has(0x10027), 3); c.Collect(0.5); c.Drain(); c.DeleteCharacter(id); c.WaitFor(() => c.Has((uint)AC2RE.Definitions.MessageOpcode.Login__CharacterSet), 3);
        id = c.CreateCharacter("Wikihuntress"); // (a name is letters only)
        Check(id.id != 0 && c.EnterWorld(id), "a second character is created and enters the world");
        c.SceneRenderingComplete(); c.Collect(1.0);
        c.Drain(); Say($"@xp {MODAC2.Server.PlayerProgression.ForNumber(50).Experience}"); c.WaitFor(() => Told("You reached level"), 3);
        c.Collect(10.5);

        // ---- a chain of errands round a farm: people the game has, and a place it never had ------------------------------------------------------------------------------------
        var mayala = GoTo("Mayala Olvidan");
        var hare = TakeAll(mayala, 3);
        Check(hare.Count == 1 && hare[0].StartsWith("Quest accepted: Wild Hare.", StringComparison.Ordinal), $"Mayala Olvidan gives Wild Hare, and only its first leg ({Names(hare)})");
        var matto = GoTo("Matto Olvidan");
        Use(matto);
        Check(c.WaitFor(() => Told("Quest complete: Wild Hare. You receive 1 experience."), 3), $"Matto takes the first leg ({First("Wild Hare")})");
        Use(matto);
        Check(c.WaitFor(() => Told("Quest accepted: Wild Hare: Lop-eared Brown Rabbit."), 3), $"and gives the next, to the rabbit ({First("accepted")})");
        var rabbit = GoTo("Lop-eared Brown Rabbit");
        Check(rabbit != 0, "@goto finds the lop-eared rabbit, a place the game never had");
        Use(rabbit);
        Check(c.WaitFor(() => Told("Quest complete: Wild Hare: Lop-eared Brown Rabbit."), 3), $"caught, the rabbit counts ({First("complete")})");
        Use(rabbit);
        Check(c.WaitFor(() => Told("Quest accepted: Wild Hare: Mayala Olvidan."), 3), $"and the rabbit gives the last leg, home to Mayala ({First("accepted")})");
        mayala = GoTo("Mayala Olvidan");
        Use(mayala);
        Check(c.WaitFor(() => Told("Quest complete: Wild Hare: Mayala Olvidan. You receive 6352899 experience."), 3), $"home again, the family's reward is paid ({First("Mayala Olvidan.")})");

        // ---- a story of errands to people the game never placed ---------------------------------------------------------------------------------------------------
        var rivet = GoTo("Top Secret Agent Rivet");
        var recon = TakeAll(rivet, 10);
        Check(rivet != 0 && recon.Count == 5 && recon[0].StartsWith("Quest accepted: Top Secret Drudge Reconnaissance.", StringComparison.Ordinal) &&
              new[] { "Stapeltin", "Dowel", "Tackety", "Bradlor" }.All(a => recon.Any(t => t.StartsWith($"Quest accepted: Top Secret Drudge Reconnaissance: Secret Agent {a}.", StringComparison.Ordinal))),
            $"Rivet gives the story and an errand to each of his four agents ({recon.Count}: {Names(recon)})");
        var dowel = GoTo("Secret Agent Dowel");
        Use(dowel);
        Check(c.WaitFor(() => Told("Quest complete: Top Secret Drudge Reconnaissance: Secret Agent Dowel.") && Told("Top Secret Drudge Reconnaissance: 1/4 parts done."), 3),
            $"found where the guide has him, Secret Agent Dowel takes the errand and the story moves on ({First("parts done")})");

        // ---- objective points: a story of six tombs ---------------------------------------------------------------------------------------------------------------------------
        var tima = GoTo("Tima Drokh");
        var tombs = TakeAll(tima, 5);
        Check(tombs.Count == 2 && tombs[0].StartsWith("Quest accepted: Tombs of Artefon.", StringComparison.Ordinal) &&
              tombs[1].StartsWith("Quest accepted: Tombs of Artefon: Tomb of a Knight of the Dragon.", StringComparison.Ordinal),
            $"Tima Drokh gives the Tombs of Artefon and the way to the first tomb, and no more ({tombs.Count}: {Names(tombs)})");
        var tomb = GoTo("Tomb of a Knight of the Dragon");
        Check(tomb != 0, $"@goto finds the Tomb of a Knight of the Dragon, an objective point the game never placed ({First("You travel to")})");
        Use(tomb);
        Check(c.WaitFor(() => Told("Quest complete: Tombs of Artefon: Tomb of a Knight of the Dragon.") && Told("Tombs of Artefon: 1/6 parts done."), 3), $"touched, the tomb counts ({First("parts done")})");
        Use(tomb);
        Check(c.WaitFor(() => Told("Quest accepted: Tombs of Artefon: Tomb of a Knight of the Flame."), 3), $"and the tomb shows the way to the next ({First("accepted")})");

        // ---- batch 8: a chest as an objective point in the Skyport's Siege Stores, and hunts of givers moved to the places the guides give them -------------------------------------------
        var torgara = GoTo("Torgara");
        var stores = TakeAll(torgara, 4);
        Check(torgara != 0 && stores.Count == 1 && stores[0].StartsWith("Quest accepted: Siege Stores.", StringComparison.Ordinal), $"Torgara of the Skyport gives Siege Stores, and only its first leg ({Names(stores)})");
        var cache = GoTo("Seed Storage Cache");
        Check(cache != 0, $"@goto finds the Seed Storage Cache, a chest the game never placed ({First("You travel to")})");
        Use(cache);
        Check(c.WaitFor(() => Told("Quest complete: Siege Stores. You receive 1 experience."), 3), $"opened, the cache counts ({First("Siege Stores")})");
        Use(cache);
        Check(c.WaitFor(() => Told("Quest accepted: Siege Stores: Quatrid Plot."), 3), $"and shows the way to the dirt patch where the seeds are planted ({First("accepted")})");
        var gerald = GoTo("Gerald Maquail");
        var finiel = TakeAll(gerald, 3);
        Check(gerald != 0 && finiel.Count == 1 && finiel[0].StartsWith("Hunt accepted: Release Uncle Finiel (in Kingsland: ", StringComparison.Ordinal),
            $"Gerald Maquail, moved to Jethric's Outpost, asks for Uncle Finiel with a kind that stands in for the skeleton ({Names(finiel)})");
        c.Drain(); Say("@xp 3000000000"); c.WaitFor(() => Told("You reached level"), 3); // Yorikhe's hunt is written for level 55; with the cap at 50 it asks for the cap (PlayerProgression.Reachable)
        var yorikhe = GoTo("Yorikhe");
        var chromu = TakeAll(yorikhe, 3);
        Check(yorikhe != 0 && chromu.Count == 1 && chromu[0].StartsWith("Hunt accepted: Kill the Chromu Sclavus (in Kingsland: ", StringComparison.Ordinal),
            $"Yorikhe of Greenstone, whom the game never placed, asks for fifteen Sclavus of the Gardens, stood in for ({Names(chromu)})");

        // ---- batch 9: a one-leg errand between two people the game never placed (Arramora's Orulaan), and a plot to plant a bean in (the gypsies' Golden Bean) ---------------------------------------------
        var menaluc = GoTo("Menaluc");
        var alms = TakeAll(menaluc, 2);
        Check(menaluc != 0 && alms.Count == 1 && alms[0].StartsWith("Quest accepted: Alms Giving.", StringComparison.Ordinal), $"Menaluc of Southern Arramora, whom the game never placed, gives Alms Giving ({Names(alms)})");
        var disciple = GoTo("Disciple of Orulaan");
        Use(disciple);
        Check(disciple != 0 && c.WaitFor(() => Told("Quest complete: Alms Giving. You receive 2503673 experience."), 3), $"the Disciple of Orulaan takes the alms, and the guide's 1% of a level 50 is paid ({First("Alms Giving")})");
        // Earlier batches intentionally fill this character's twelve quest slots. Free several before the next story; the
        // Ancient Periapt is offered first at Elenura, and the replay must make room for its three parts before the bean.
        foreach (var title in new[] { "Release Uncle Finiel", "Kill the Chromu Sclavus", "Siege Stores: Quatrid Plot",
                     "Tombs of Artefon: Tomb of a Knight of the Flame", "Top Secret Drudge Reconnaissance: Secret Agent Stapeltin" })
        { c.Drain(); Say($"@quests abandon {title}"); c.WaitFor(() => Told($"You give up {title}."), 3); }
        var elenura = GoTo("Elenura");
        var bean = TakeAll(elenura, 8);
        Check(elenura != 0 && bean.Any(t => t.StartsWith("Quest accepted: Golden Bean.", StringComparison.Ordinal)), $"Elenura of the wandering folk gives Golden Bean ({Names(bean)})");
        var plot = GoTo("Garden Plot");
        Use(plot);
        Check(plot != 0 && c.WaitFor(() => Told("Quest complete: Golden Bean. You receive 1 experience."), 3), $"the bean is planted in the garden plot, an objective point the game never placed ({First("Golden Bean")})");
        Use(plot);
        Check(c.WaitFor(() => Told("Quest accepted: Golden Bean: Elenura."), 3), $"and the plot sends the grown bean home ({First("accepted")})");

        // ---- the game's own Obelisk Ancestor Heads (0.4.88, your "the first obelisk doesnt appear in Arwic"): the monument of Arwic (46.0N 7.9W, "Use this to receive a quest") gives the Obelisk Search that the
        // Arwic Explorer gives, and its first step names the ringway to the Ruby Obelisk. The quest log of this character is full by now (twelve): a third character takes it up. ---------------------------
        c.Drain(); c.LeaveWorld(); c.WaitFor(() => c.Has(0x10027), 3); c.Collect(0.5); c.Drain(); c.DeleteCharacter(id); c.WaitFor(() => c.Has((uint)AC2RE.Definitions.MessageOpcode.Login__CharacterSet), 3);
        id = c.CreateCharacter("Wikiancestor");
        Check(id.id != 0 && c.EnterWorld(id), "a third character is created and enters the world");
        c.SceneRenderingComplete(); c.Collect(1.0);
        c.Drain(); Say("@xp 100"); c.WaitFor(() => Told("You reached level"), 3);
        c.Collect(10.5);
        var ancestor = GoTo("0x47000871");
        var search = TakeAll(ancestor, 4);
        Check(ancestor != 0 && search.Count == 2 && search[0].StartsWith("Quest accepted: Obelisk Search: Arwic.", StringComparison.Ordinal) &&
              search[1].StartsWith("Quest accepted: Obelisk Search: the Ruby Obelisk of Arwic. Find the Ruby Obelisk and double-click it to take its rubbing. It does not stand in the town: take the Arwic Ringway", StringComparison.Ordinal) &&
              search[1].Contains("45.5N, 7.5W") && search[1].Contains("46.9N, 0.2W"),
            $"the Ancestor of Arwic, a monument the game never placed, gives the Obelisk Search and its first step, which names the ringway to the Ruby Obelisk ({Names(search)})");
        var ruby = GoTo("0x47000872");
        Use(ruby);
        Check(ruby != 0 && c.WaitFor(() => Told("Quest complete: Obelisk Search: the Ruby Obelisk of Arwic."), 3), $"the Ruby Obelisk, 51 m from where the ringway puts a player, takes the first rubbing ({First("Ruby Obelisk of Arwic")})");
        Use(ruby);
        Check(c.WaitFor(() => Told("Quest accepted: Obelisk Search: the Sapphire Obelisk of Arwic."), 3), $"and sends the way to the Sapphire Obelisk ({First("accepted")})");
        var sapphire = GoTo("0x47000877");
        Use(sapphire);
        Check(sapphire != 0 && c.WaitFor(() => Told("Quest complete: Obelisk Search: the Sapphire Obelisk of Arwic."), 3),
            $"the Sapphire Obelisk accepts the Ruby rubbing ({First("Sapphire Obelisk of Arwic")})");
        Use(sapphire);
        Check(c.WaitFor(() => Told("Quest accepted: Obelisk Search: the Emerald Obelisk of Arwic."), 3),
            $"the Sapphire Obelisk gives the final Emerald step ({First("accepted")})");
        var emerald = GoTo("0x4700087B");
        Use(emerald);
        Check(emerald != 0 && c.WaitFor(() => Told("Quest complete: Obelisk Search: the Emerald Obelisk of Arwic.") &&
              Told("Obelisk Search: Arwic: every part is done."), 3),
            $"the Emerald Obelisk accepts the Sapphire rubbing and advances the story to 3/3 ({string.Join(" | ", Chats().TakeLast(5))})");
        c.Drain(); Say("@quests");
        Check(c.WaitFor(() => Told("Obelisk Search: Arwic: 3/3 parts of the story done."), 3),
            $"the quest log shows all three Obelisk Search parts complete ({First("3/3 parts")})");
        var explorer = GoTo("Arwic Explorer");
        Use(explorer);
        Check(explorer != 0 && c.WaitFor(() => Told("Quest complete: Obelisk Search: Arwic.") && Told("Arwic Obelisk Rubbing"), 3),
            $"returning the three completed steps to the Explorer finishes the story and grants its rubbing ({string.Join(" | ", Chats().TakeLast(4))})");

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
