using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using AC2RE.Definitions;
using MODAC2.Server;

namespace GameplayReplay;

/// <summary>
/// Kingsland's NPCs at work (0.4.20, content/npc-life.json): a person greets a player who walks up, a resident with nothing
/// else to offer talks, a vendor shows its stock and sells (gold spent, the item in the pack, wearable at once), and a
/// reconstructed hunt giver offers its hunt and counts a kill. The lines expected are read from the same content file with
/// the server's own reader, and the hunts from the world content.
/// </summary>
internal static class NpcLifeScenario
{
    private sealed record Npc(ulong Id, string Name, uint Cell, float X, float Y, float Z);

    /// <summary>Reconstructed NPCs in a scene: the compatible 2002 entity 0x4700083B with a literal name.</summary>
    private static IEnumerable<Npc> Created(IEnumerable<byte[]> messages)
    {
        foreach (var m in messages.Where(m => m.Length > 88 && BitConverter.ToUInt32(m) == Wire.CreateObject))
        {
            Npc? npc = null;
            try
            {
                using var r = new AC2Reader(new MemoryStream(m, 4, m.Length - 4));
                var id = r.ReadUInt64();
                _ = new VisualDesc(r);
                if (r.ReadUInt32() != 0x8080) continue;
                r.ReadUInt16(); r.ReadUInt16(); r.ReadUInt32();
                var cell = r.ReadUInt32(); var x = r.ReadSingle(); var y = r.ReadSingle(); var z = r.ReadSingle();
                for (var i = 0; i < 4; i++) r.ReadSingle();
                r.ReadUInt64();
                if (r.ReadUInt32() != 0x02000086 || r.ReadUInt32() != 0x4700083B || r.ReadUInt32() != 2) continue;
                var name = new AC2RE.Definitions.StringInfo(r).literalValue;
                if (name is not null) npc = new(id, name, cell, x, y, z);
            }
            catch (Exception) { }
            if (npc is not null) yield return npc;
        }
    }

    private static string? S(JsonElement row, string key) => row.TryGetProperty(key, out var v) && v.ValueKind != JsonValueKind.Null ? v.ToString() : null;
    private static uint Hex(string? v) => Convert.ToUInt32((v ?? "0").Replace("0x", ""), 16);
    private static float Num(JsonElement row, string key) => float.TryParse(S(row, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : float.NaN;

    public static int Run(int port, string worldPath, string gameDirectory)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        void Note(string what) => Console.WriteLine($"      {what}");

        var problems = new List<string>();
        var life = NpcLifeContent.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(worldPath)!, "npc-life.json")), problems.Add);
        Check(problems.Count == 0 && life.Shops.Count == 11 && life.GreetingsFor("Arwic").Length > 0 && life.ResidentLines.Length > 0 &&
              life.VendorGreetings.Length > 0 && life.GiverGreetings.Length > 0,
            "npc-life.json reads whole: greetings by town, vendor and giver lines, resident lines and 11 shops" +
            (problems.Count > 0 ? $" ({string.Join("; ", problems)})" : ""));
        using var world = JsonDocument.Parse(File.ReadAllBytes(worldPath));
        var hunts = world.RootElement.GetProperty("huntQuests").EnumerateArray()
            .Select(r => (Giver: S(r, "npc_name") ?? "", Title: S(r, "title") ?? "", Level: uint.Parse(S(r, "level") ?? "1"), Goal: uint.Parse(S(r, "goal") ?? "1"),
                          Targets: r.GetProperty("targets").EnumerateArray().Select(t => uint.Parse(t.ToString())).ToArray()))
            .ToList();
        var vendorNames = life.Shops.Select(s => s.Vendor).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var giverNames = hunts.Select(h => h.Giver).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var courierNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var courierFile = Path.Combine(Path.GetDirectoryName(worldPath)!, "couriers.json");
        if (File.Exists(courierFile))
        {
            using var couriers = JsonDocument.Parse(File.ReadAllText(courierFile));
            foreach (var q in couriers.RootElement.EnumerateArray()) if (S(q, "giver") is { } name) courierNames.Add(name);
        }
        // People of the reference catalog with nothing to tell of their own: what they say comes from npc-life.json.
        var quiet = world.RootElement.GetProperty("npcCatalog").EnumerateArray()
            .GroupBy(r => Regex.Replace(S(r, "name") ?? "", @"\s*\[[A-Za-z]{1,4}\]", "").Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.All(r => !r.TryGetProperty("topics", out var t) || t.GetArrayLength() == 0))
            .Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

        using var client = new ReplayClient(port);
        var error = client.Connect();
        Check(error is null, "login and the character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return failures + 1;
        var id = client.CreateCharacter("Wanderer");
        Check(id.id != 0 && client.EnterWorld(id), "a new character enters the world at Arwic");
        if (id.id == 0) return failures + 1;
        var wanderer = id;
        client.SceneRenderingComplete(); client.Collect(1.5);
        void Say(string text) => client.Script(Wire.SayRequest, Wire.Text(text));
        List<string> Chats() => Wire.Chats(client.Inbox).ToList();
        var npcs = Created(client.Transcript).DistinctBy(n => n.Id).ToList();
        var start = (Cell: 0x75B90031u, X: 131.13f, Y: 13.54f);
        float FromStart(Npc n) => NpcLifeContent.Apart(n.Cell, n.X, n.Y, start.Cell, start.X, start.Y);
        Check(npcs.Count > 10, $"the arrival scene shows {npcs.Count} reconstructed people beside Arwic");
        void Use(Npc n)
        {
            client.Collect(2.1); // the server takes one world use per two seconds after an NPC
            client.Drain();
            client.Script(Wire.UseRequest, Wire.UseObject(n.Id, id.id));
        }
        void StandBy(Npc n) { client.SendPosition(n.Cell, n.X + 1.5f, n.Y, n.Z); }

        // ---- a greeting and a resident's talk -------------------------------------------------------------------
        // The nearest such person that is only a resident: since the culling bounties (RestoredQuestGameplay) a town's bounty keeper is one of its rebuilt
        // people chosen at start-up ("Keeps the town's bounties"), which no content file names, so each candidate is examined and the keepers are passed over.
        Npc? resident = null;
        foreach (var candidate in npcs.Where(n => quiet.Contains(n.Name) && !vendorNames.Contains(n.Name) && !giverNames.Contains(n.Name)).OrderBy(FromStart).Take(8))
        {
            client.Drain();
            client.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(candidate.Id));
            client.WaitFor(() => Wire.ExamineProfiles(client.Inbox).Any(), 3);
            var look = Wire.ExamineProfiles(client.Inbox).FirstOrDefault();
            if (look.WellFormed && look.Texts is not null && !look.Texts.Any(t => t.StartsWith("Keeps the town's bounties"))) { resident = candidate; break; }
        }
        Check(resident is not null, resident is null ? "a resident stands near Arwic" : $"{resident.Name} stands {FromStart(resident):0} m from the arrival point");
        if (resident is not null)
        {
            client.Drain();
            StandBy(resident);
            // Someone near the arrival point may already have greeted; greetings are at least greetGapSeconds apart.
            var greeted = client.WaitFor(() => Chats().Any(t => t.StartsWith($"{resident.Name} says, \"")), life.GreetGapSeconds + 2);
            var greeting = Chats().FirstOrDefault(t => t.StartsWith($"{resident.Name} says, \""));
            var greetingLines = courierNames.Contains(resident.Name) ? life.GiverGreetings : life.GreetingsFor("Arwic");
            var expected = greetingLines.Select(l => $"{resident.Name} says, \"{NpcLifeContent.Fill(l, "Wanderer", resident.Name, "Arwic")}\"").ToHashSet();
            Check(greeted && greeting is not null && expected.Contains(greeting), $"walking up to {resident.Name}, it greets the player by name: {greeting}");
            var greetedAt = DateTime.UtcNow;
            client.Drain();
            client.Collect(2.5);
            Check(!Chats().Any(t => t.Contains(" says, \"")), "and only one person greets at a time: nobody else for a few seconds after it");
            Use(resident);
            var first = $"{resident.Name} says, \"{NpcLifeContent.Fill(life.ResidentLines[0], "Wanderer", resident.Name, "Arwic")}\"";
            Check(client.WaitFor(() => Chats().Contains(first), 3), $"double-clicked, a resident talks: {first}");
            Use(resident);
            var second = $"{resident.Name} says, \"{NpcLifeContent.Fill(life.ResidentLines[1 % life.ResidentLines.Length], "Wanderer", resident.Name, "Arwic")}\"";
            Check(client.WaitFor(() => Chats().Contains(second), 3), "and says the next thing the second time");
            client.Drain();
            client.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(resident.Id));
            client.WaitFor(() => Wire.ExamineProfiles(client.Inbox).Any(), 3);
            var profile = Wire.ExamineProfiles(client.Inbox).FirstOrDefault();
            var description = courierNames.Contains(resident.Name) ? "Has courier work for adventurers. Double-click to ask about it." : "A resident of Kingsland. Double-click to talk.";
            Check(profile.WellFormed && profile.Texts.Contains(description),
                $"examined, it says what it is ({string.Join(" | ", profile.Texts?.Skip(1) ?? [])})");
            // Past the pause between greetings, still beside it: the same person does not greet again (not for minutes).
            while (DateTime.UtcNow < greetedAt.AddSeconds(life.GreetGapSeconds + 2.5)) client.Collect(0.5);
            Check(Wire.Chats(client.Transcript).Count(t => expected.Contains(t)) == 1,
                $"{life.GreetGapSeconds + 2.5:0} s later, standing beside it, it has not greeted the player again");
        }

        // ---- a vendor ---------------------------------------------------------------------------------------------
        // Vendors and hunt givers stand where the reference data put them or beside the Lugian halls: @goto (with --dev) goes there.
        Npc? Find(string name)
        {
            client.Drain(); Say($"@goto {name}");
            if (!client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.StartsWith("You travel to ")), 3)) return null;
            client.Collect(3.5); // after a server-made move, world objects can be used again after 5 s

            var there = Wire.PositionsOf(client.Transcript, id.id).LastOrDefault();
            return Created(client.Transcript).Where(n => n.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                .OrderBy(n => NpcLifeContent.Apart(n.Cell, n.X, n.Y, there.Cell, there.X, there.Y)).FirstOrDefault();
        }
        (string Name, uint Price)? Offer(string line, int number)
        {
            var m = Regex.Match(line, $@"(?:^| \| ){number}\. (?<name>.+?) — (?<price>\d+) gold");
            return m.Success ? (m.Groups["name"].Value, uint.Parse(m.Groups["price"].Value)) : null;
        }
        var weapons = Find("Human Weapon Vendor");
        Check(weapons is not null, "@goto takes the player to the Human Weapon Vendor, who is shown");
        if (weapons is not null)
        {
            client.Drain();
            StandBy(weapons);
            client.Collect(1.2);
            Use(weapons);
            Check(client.WaitFor(() => Chats().Any(t => t.StartsWith("Human Weapon Vendor has ") && t.Contains("item(s) for sale")), 3) &&
                  Chats().Any(t => life.VendorGreetings.Select(l => $"Human Weapon Vendor says, \"{NpcLifeContent.Fill(l, "Wanderer", "Human Weapon Vendor", "Arwic")}\"").Contains(t)),
                $"double-clicked, the vendor welcomes the player and says how to trade: {Chats().FirstOrDefault(t => t.Contains("for sale")) ?? string.Join(" || ", Chats())}");
            client.Drain(); Say("@shop");
            client.WaitFor(() => Chats().Any(t => t.StartsWith("1. ")), 3);
            var listing = Chats().FirstOrDefault(t => t.StartsWith("1. ")) ?? "";
            var first = Offer(listing, 1);
            Check(first is { Price: 40 }, $"@shop lists the stock with prices, a weapon for 40 gold: {listing}");
            if (first is { } offer)
            {
                client.Drain(); Say("@buy 1");
                Check(client.WaitFor(() => Chats().Contains($"You need {offer.Price} gold to buy {offer.Name}."), 3), "without the gold, buying is refused");
                client.Drain(); Say($"@gold {offer.Price + 5}");
                client.WaitFor(() => Chats().Any(t => t.StartsWith("You are given")), 3);
                client.Drain(); Say("@buy 1");
                var bought = client.WaitFor(() => Chats().Contains($"Bought {offer.Name} for {offer.Price} gold."), 3);
                client.Collect(0.4);
                Check(bought && Wire.CreatedIds(client.Inbox, 0x8180).Any(), $"with it, {offer.Name} is bought and put in the pack");
                client.Drain(); Say("@gold 1");
                Check(client.WaitFor(() => Chats().Any(t => t.EndsWith("You have 6.")), 3), "and the price was taken from the gold (5 left, 6 after one more)");
            }
        }

        // A trader in clothing: bought clothes can be worn at once (the item carries its worn look by species).
        var tailor = Find("Sabine the Trader") ?? Find("Brisin");
        Check(tailor is not null, $"@goto takes the player to a clothing trader ({tailor?.Name})");
        if (tailor is null) { }
        else
        {
            client.Drain();
            StandBy(tailor);
            client.Collect(1.2);
            Use(tailor);
            client.WaitFor(() => Chats().Any(t => t.Contains("for sale")), 3);
            (int Number, string Name, uint Price)? boots = null;
            for (var page = 1; page <= 20 && boots is null; page++)
            {
                client.Drain(); Say(page == 1 ? "@shop" : $"@shop {page}");
                if (!client.WaitFor(() => Chats().Any(t => Regex.IsMatch(t, @"^\d+\. ")), 3)) break;
                var line = Chats().First(t => Regex.IsMatch(t, @"^\d+\. "));
                foreach (Match m in Regex.Matches(line, @"(?<n>\d+)\. (?<name>[^|]+?) — (?<price>\d+) gold"))
                    if (m.Groups["name"].Value.Contains("Boots", StringComparison.OrdinalIgnoreCase))
                    { boots = (int.Parse(m.Groups["n"].Value), m.Groups["name"].Value, uint.Parse(m.Groups["price"].Value)); break; }
                if (!line.Contains("for more")) break;
            }
            Check(boots is not null, boots is null ? $"{tailor.Name} sells boots" : $"{tailor.Name} sells {boots.Value.Name} for {boots.Value.Price} gold (offer {boots.Value.Number})");
            if (boots is { } b)
            {
                client.Drain(); Say($"@gold {b.Price}");
                client.WaitFor(() => Chats().Any(t => t.StartsWith("You are given")), 3);
                client.Drain(); Say($"@buy {b.Number}");
                client.WaitFor(() => Chats().Contains($"Bought {b.Name} for {b.Price} gold."), 3);
                client.Collect(0.4);
                var item = Wire.CreatedIds(client.Inbox, 0x8180).LastOrDefault();
                Check(item != 0, $"{b.Name} are bought");
                if (item != 0)
                {
                    client.Collect(2.1); client.Drain();
                    client.Script(Wire.UseRequest, Wire.UseObject(item, id.id));
                    Check(client.WaitFor(() => Chats().Contains($"Equipped {b.Name}."), 3) && client.WaitFor(() => Wire.BodyUpdates(client.Inbox, id.id).Any(), 2),
                        "and double-clicked, they are worn at once and shown on the body (no relog needed)");
                }
            }
        }

        // ---- a hunt giver -----------------------------------------------------------------------------------------
        // A giver of a hunt for creatures the 2002 world has (the low-level ones); the first whose giver is placed.
        Npc? giver = null;
        foreach (var name in hunts.Where(h => h.Level <= 40).Select(h => h.Giver).Distinct(StringComparer.OrdinalIgnoreCase))
            if ((giver = Find(name)) is not null) break;
        Check(giver is not null, $"@goto takes the player to a hunt giver, {giver?.Name}");
        if (giver is not null)
        {
            var own = hunts.Where(h => h.Giver.Equals(giver.Name, StringComparison.OrdinalIgnoreCase)).ToList();
            var level = own.Min(h => h.Level);
            ulong need = PlayerProgression.ForNumber(Math.Max(40u, level)).Experience;
            client.Drain();
            while (need > 0) { var chunk = (uint)Math.Min(need, 4_000_000_000UL); Say($"@xp {chunk}"); need -= chunk; client.Collect(0.3); }
            client.WaitFor(() => Chats().Any(t => t.StartsWith("You reached level")), 3);
            client.Drain();
            StandBy(giver);
            // Greetings are at least greetGapSeconds apart, so the last one (at a vendor) may still hold this one back a little.
            // (It may already have spoken when @goto put the player beside it.)
            List<string> Heard() => Wire.Chats(client.Transcript).ToList();
            client.WaitFor(() => Heard().Any(t => t.StartsWith($"{giver.Name} says, \"")), life.GreetGapSeconds + 2);
            Check(Heard().Any(t => life.GiverGreetings.Select(l => $"{giver.Name} says, \"{NpcLifeContent.Fill(l, "Wanderer", giver.Name, "Arwic")}\"").Contains(t)),
                $"walking up, the giver asks for help: {Heard().FirstOrDefault(t => t.StartsWith($"{giver.Name} says"))}");
            Use(giver);
            client.WaitFor(() => Chats().Any(t => t.StartsWith("Hunt accepted: ")), 3);
            var accepted = Chats().FirstOrDefault(t => t.StartsWith("Hunt accepted: ")) ?? "";
            var hunt = own.FirstOrDefault(h => accepted.StartsWith($"Hunt accepted: {h.Title}"));
            Check(hunt.Title is not null, $"double-clicked, it offers its hunt: {accepted}");
            // Build 200: the offer also opens the game's own message window with the giver's words, and the game's quest-given effect plays.
            client.Collect(0.5);
            var window = Wire.MessageWindows(client.Transcript).LastOrDefault() ?? "";
            if (window.Length == 0)
                Console.WriteLine("      calls after the offer: " + string.Join(", ", Wire.Calls(client.Transcript.TakeLast(40)).Select(x => $"0x{x.Function:X8}").Distinct()) +
                    "; opcodes: " + string.Join(", ", client.Transcript.TakeLast(40).Where(p => p.Length >= 4).Select(p => $"0x{BitConverter.ToUInt32(p, 0):X}").Distinct()));
            Check(hunt.Title is not null && window.StartsWith($"{giver.Name}:") && window.Contains($"Hunt accepted: {hunt.Title}"),
                $"and the game's own message window shows the giver's words and the hunt ({window.Replace("\n", " | ")})");
            Check(client.Transcript.Any(p => p.Length >= 24 && BitConverter.ToUInt32(p, 0) == 0x100A0 && BitConverter.ToUInt32(p, 16) == 0x410004DE),
                "the game's own quest-given effect (QuestBestow_Neutral) plays on the character");
            if (hunt.Title is not null)
            {
                var substitute = accepted.Contains("(in Kingsland: ");
                if (substitute) Check(accepted.Contains("never came to this world") && accepted.Contains("the nearest are"),
                    "a hunt for creatures this world lacks names a stand-in and where the nearest are");
                // Double-clicked again: each double-click adds its next hunt (a chain's next opens once the one before is taken;
                // 0.4.34), and with nothing more to give, it says how far along each is (no kills yet).
                var title = Regex.Match(accepted, @"^Hunt accepted: (?<title>.+?)\. ").Groups["title"].Value;
                var counting = $"{title}: 0/{hunt.Goal} creatures defeated.";
                var added = new List<string>();
                for (var click = 0; click < 6 && !Chats().Contains(counting); click++)
                {
                    Use(giver);
                    client.WaitFor(() => Chats().Any(t => t.StartsWith("Hunt accepted: ")) || Chats().Contains(counting), 3);
                    if (Chats().FirstOrDefault(t => t.StartsWith("Hunt accepted: ")) is { } next)
                        added.Add(Regex.Match(next, @"^Hunt accepted: (?<title>.+?)\. ").Groups["title"].Value);
                    else if (!Chats().Contains(counting)) break;
                }
                var reached = Math.Max(40u, level);
                var others = own.Where(h => h.Title != title && h.Level <= reached).Select(h => h.Title).ToList();
                Check(added.All(others.Contains) && (others.Count == 0 || added.Count > 0),
                    $"double-clicked again, it adds its other hunts one by one ({(added.Count == 0 ? "none" : string.Join(", ", added))}; it has {others.Count} more)");
                Check(Chats().Contains(counting), "and then, with nothing more to give, it counts the kills so far (none)");
                if (substitute) Note("a stand-in hunt; its kill count is checked through a hunt with its own creatures");
                else
                {
                    // The nearest placement of a target creature that the server shows, then a fight.
                    var spots = world.RootElement.GetProperty("objects").EnumerateArray()
                        .Where(r => hunt.Targets.Contains(Hex(S(r, "entity"))) && (Hex(S(r, "cell")) & 0xFFFF) is > 0 and <= 64)
                        .Select(r => (Iid: Convert.ToUInt64((S(r, "iid") ?? "0").Replace("0x", ""), 16), Cell: Hex(S(r, "cell")), X: Num(r, "x"), Y: Num(r, "y"), Z: Num(r, "z")))
                        .Where(p => float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z))
                        .OrderBy(p => NpcLifeContent.Apart(p.Cell, p.X, p.Y, giver.Cell, giver.X, giver.Y)).Take(6).ToList();
                    var killed = false;
                    foreach (var spot in spots)
                    {
                        client.Drain();
                        client.SendPosition(spot.Cell, spot.X + 1f, spot.Y, spot.Z);
                        if (!client.WaitFor(() => Wire.CreatedIds(client.Inbox, (uint)(spot.Iid >> 48)).Contains(spot.Iid) ||
                                                  client.Transcript.Any(m => m.Length > 12 && BitConverter.ToUInt32(m, 0) == Wire.CreateObject && BitConverter.ToUInt64(m, 4) == spot.Iid), 3)) continue;
                        client.Script(Wire.SelectRequest, Wire.Identity(spot.Iid));
                        client.Script(Wire.EnterCombatRequest, Wire.Identity(spot.Iid));
                        var deadline = DateTime.UtcNow.AddSeconds(40);
                        while (DateTime.UtcNow < deadline && !Chats().Any(t => t.StartsWith("You defeated "))) { client.Collect(0.5); client.SendPosition(spot.Cell, spot.X + 1f, spot.Y, spot.Z); }
                        killed = Chats().Any(t => t.StartsWith("You defeated "));
                        client.Script(Wire.LeaveCombatRequest, []);
                        break;
                    }
                    client.Collect(0.5);
                    Check(killed && Chats().Contains($"{title}: 1/{hunt.Goal} creatures defeated."),
                        killed ? $"a target creature is defeated and the hunt counts it ({title}: 1/{hunt.Goal})" : "a target creature of the hunt is found and defeated");
                }
            }
        }

        client.Drain();
        client.LeaveWorld();
        Check(client.WaitFor(() => client.Has(0x10027), 3), "leaving the world is confirmed");

        // ---- a hunt for creatures this world does not have: a stand-in (a second character, with no hunt open) -------
        client.Collect(0.5); client.Drain();
        var seeker = client.CreateCharacter("Seeker");
        Check(seeker.id != 0 && client.EnterWorld(seeker), "a second character enters the world");
        if (seeker.id != 0)
        {
            id = seeker;
            client.SceneRenderingComplete(); client.Collect(1.0);
            Npc? far = null; uint level = 0;
            foreach (var h in hunts.Where(h => h.Level >= 48).OrderBy(h => h.Level))
                if ((far = Find(h.Giver)) is not null) { level = hunts.Where(x => x.Giver == h.Giver).Min(x => x.Level); break; }
            Check(far is not null, $"@goto takes the player to a giver of a hunt for later creatures, {far?.Name}");
            if (far is not null)
            {
                client.Drain();
                ulong more = PlayerProgression.ForNumber(level).Experience;
                while (more > 0) { var chunk = (uint)Math.Min(more, 4_000_000_000UL); Say($"@xp {chunk}"); more -= chunk; client.Collect(0.3); }
                client.Collect(0.5);
                Use(far);
                client.WaitFor(() => Chats().Any(t => t.StartsWith("Hunt accepted: ")), 3);
                var offer = Chats().FirstOrDefault(t => t.StartsWith("Hunt accepted: ")) ?? string.Join(" || ", Chats());
                Check(offer.Contains("(in Kingsland: ") && offer.Contains("never came to this world") && offer.Contains("the nearest are"),
                    $"{far.Name} offers its hunt with a stand-in this world has, and says where the nearest are: {offer}");
            }
            client.Drain();
            client.LeaveWorld();
            Check(client.WaitFor(() => client.Has(0x10027), 3), "the second character leaves the world");
        }
        client.Collect(0.5); client.Drain();
        client.DeleteCharacter(wanderer);
        Check(client.WaitFor(() => client.Has((uint)MessageOpcode.Login__CharacterSet), 3), "the character is deleted");
        if (id.id != wanderer.id)
        {
            client.Drain();
            client.DeleteCharacter(id);
            Check(client.WaitFor(() => client.Has((uint)MessageOpcode.Login__CharacterSet), 3), "and so is the second");
        }
        ScriptLibrary.Audit(client.Transcript, gameDirectory, Check);
        client.Logoff();
        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        return failures;
    }
}
