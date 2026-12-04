using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MODAC2.Server;

namespace GameplayReplay;

/// <summary>
/// Kingsland's world events and storyline (server/content/events.json; the 2002 game files have none, so they are Kingsland's
/// own). The chapter is told on entering the world and by @news, with when the next raid and roaming boss are due. A roaming
/// boss (@boss) is a creature of the area grown stronger and larger, announced with a rough place; it wanders, vanishes when
/// its time is up (@event end) and is announced when defeated. A raid (@raid N) is the weakest local kind gathering outside
/// the town and walking in; the town is defended when the last raider falls, and the raiders withdraw when the time is up.
/// No event creature comes back after it dies. The rules expected are read from the same events.json with the server's own
/// reader, and each creature's numbers from the world content the server reads.
/// </summary>
internal static class EventsScenario
{
    private const ulong EventIds = 0x8140EE; // the top 24 bits of every raider's and boss's id
    private static bool IsEvent(ulong id) => id >> 40 == EventIds;

    private sealed record Made(ulong Id, uint Entity, uint Cell, float X, float Y, float Z, float Scale, byte[] Raw);

    /// <summary>A world object's CreateObject (entity, selectable, name and scale; the scale is the last field).</summary>
    private static IEnumerable<Made> Created(IEnumerable<byte[]> messages) =>
        // Wire.Description finds the creature's fields past its description (which carries the target light since 0.4.67).
        messages.Where(m => m.Length > 88 && BitConverter.ToUInt32(m, 0) == Wire.CreateObject)
            .Select(m => (Message: m, Body: Wire.Description(m))).Where(x => x.Body is not null)
            .Select(x => new Made(x.Body!.Value.Id, x.Body.Value.Entity, x.Body.Value.Cell, x.Body.Value.X, x.Body.Value.Y, x.Body.Value.Z,
                BitConverter.ToSingle(x.Message, x.Message.Length - 4), x.Message));

    /// <summary>Horizontal metres between two outdoor positions (a landblock is 160 m).</summary>
    private static float Apart(uint cellA, float xa, float ya, uint cellB, float xb, float yb)
    {
        var dx = xa - xb + ((int)(cellA >> 24) - (int)(cellB >> 24)) * 160f;
        var dy = ya - yb + ((int)((cellA >> 16) & 255) - (int)((cellB >> 16) & 255)) * 160f;
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    private static string Squash(string text) => Regex.Replace(text, @"\s+", " ").Trim();
    private static string? S(JsonElement row, string key) => row.TryGetProperty(key, out var v) && v.ValueKind != JsonValueKind.Null ? v.ToString() : null;
    private static uint Hex(string? v) => Convert.ToUInt32((v ?? "0").Replace("0x", ""), 16);
    private static uint U(JsonElement row, string key, uint fallback) => uint.TryParse(S(row, key), out var v) ? v : fallback;

    public static int Run(int port, string worldPath, string gameDirectory)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        void Note(string what) => Console.WriteLine($"      {what}");

        var problems = new List<string>();
        var content = WorldEventsContent.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(worldPath)!, "events.json")), problems.Add);
        var arwic = content.Towns.FirstOrDefault(t => t.Name == "Arwic");
        Check(problems.Count == 0 && content.Raids is not null && content.Bosses is not null && arwic is not null,
            "events.json reads whole, with raids, roaming bosses and Arwic among the towns" + (problems.Count > 0 ? $" ({string.Join("; ", problems)})" : ""));
        if (content.Raids is not { } raids || content.Bosses is not { } bosses || arwic is null) return failures + 1;

        using var world = JsonDocument.Parse(File.ReadAllBytes(worldPath));
        var profiles = world.RootElement.GetProperty("creatures").EnumerateArray().Where(r => S(r, "entity") is { Length: > 0 })
            .GroupBy(r => Hex(S(r, "entity"))).ToDictionary(g => g.Key, g => g.Last());

        using var client = new ReplayClient(port);
        var error = client.Connect();
        Check(error is null, "login and the character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return failures + 1;
        var id = client.CreateCharacter("Herald");
        Check(id.id != 0 && client.EnterWorld(id), "a level 1 character is created and enters the world at Arwic");
        if (id.id == 0) return failures + 1;
        void Say(string text) => client.Script(Wire.SayRequest, Wire.Text(text));
        List<string> Chats() => Wire.Chats(client.Inbox).ToList();

        // ---- the storyline ----------------------------------------------------------------------------------------
        var today = DateOnly.FromDateTime(DateTime.Now);
        var chapter = content.Current(today);
        var next = content.Next(today);
        bool Told(List<string> chats)
        {
            if (chapter is null) return !chats.Any(t => t.StartsWith("[Kingsland] Chapter ") && t.Contains(':'));
            var expected = Squash($"[Kingsland] Chapter {chapter.Number}: {chapter.Title}. {chapter.Text}");
            var start = chats.FindIndex(t => t.StartsWith($"[Kingsland] Chapter {chapter.Number}: "));
            if (start < 0) return false;
            var said = "";
            for (var i = start; i < chats.Count && said != expected; i++)
            {
                var joined = Squash(said.Length == 0 ? chats[i] : said + " " + chats[i]);
                // A line is at most 220 characters, unless it is one sentence that cannot be split.
                if (!expected.StartsWith(joined) || chats[i].Length > 220 && Regex.IsMatch(chats[i], @"[.!?:]\s")) return false;
                said = joined;
            }
            return said == expected;
        }
        client.SceneRenderingComplete();
        client.WaitFor(() => Chats().Any(t => t.StartsWith("[Kingsland]")), 3);
        client.Collect(0.5);
        Check(Told(Chats()), chapter is null
            ? $"no storyline chapter has started by {today:yyyy-MM-dd}, and none is told on entering the world"
            : $"entering the world tells chapter {chapter.Number}, \"{chapter.Title}\" (from {chapter.Starts:yyyy-MM-dd}), in full, in lines of at most 220 characters");

        client.Drain(); Say("@news");
        client.WaitFor(() => Chats().Any(t => t.Contains("next raid")), 3);
        client.Collect(0.3);
        var news = Chats();
        var due = news.FirstOrDefault(t => t.StartsWith("[Kingsland] The next raid"));
        Check(Told(news) && due == $"[Kingsland] The next raid is expected in about {raids.FirstAfterMinutes:0} minutes; " +
                                  $"the next roaming boss in about {bosses.FirstAfterMinutes:0} minutes.",
            $"@news tells the chapter again and when the first raid and roaming boss are due ({raids.FirstAfterMinutes:0} and " +
            $"{bosses.FirstAfterMinutes:0} minutes after the server starts): \"{due}\"");
        Check(next is null ? !news.Any(t => t.Contains("begins on")) :
                news.Contains($"[Kingsland] Chapter {next.Number}, \"{next.Title}\", begins on {next.Starts:d MMMM yyyy}."),
            next is null ? "no later chapter is written, and none is promised" : $"and that chapter {next.Number} begins on {next.Starts:d MMMM yyyy}");
        client.Drain(); Say("@event end");
        Check(client.WaitFor(() => Chats().Contains("No world event is under way."), 3), "@event end with nothing under way says so");

        // ---- a roaming boss ---------------------------------------------------------------------------------------
        Match? Announced(string pattern) => Chats().Select(t => Regex.Match(t, pattern)).FirstOrDefault(m => m.Success);
        var bossPattern = $@"^\[Kingsland\] A (?<name>{Regex.Escape(bosses.Title)} .+?) roams (?<where>near Arwic|about [\d.]+ (?:km|m) [a-z-]+ of Arwic)\. Whoever defeats it earns a great reward\.$";
        (Made? Boss, Match? Said) StartBoss(HashSet<ulong> known)
        {
            client.Drain(); Say("@boss");
            client.WaitFor(() => Announced(bossPattern) is not null && Created(client.Inbox).Any(m => IsEvent(m.Id) && !known.Contains(m.Id)), 4);
            return (Created(client.Inbox).FirstOrDefault(m => IsEvent(m.Id) && !known.Contains(m.Id)), Announced(bossPattern));
        }
        var seenEvents = new HashSet<ulong>();
        var (boss, said) = StartBoss(seenEvents);
        Check(boss is not null && said is not null,
            $"@boss: a roaming boss is announced to everyone and appears: \"{said?.Value ?? Chats().FirstOrDefault(t => t.StartsWith("[Kingsland]"))}\"");
        if (boss is null || said is null) return Finish();
        seenEvents.Add(boss.Id);
        var bossName = said.Groups["name"].Value;
        // The name follows the entity and its kind (64 bytes past the physics flags; offset 84 before a creature's description
        // carried the target light, 0.4.67), as a string the game reads itself (strings are encrypted).
        string? Named(Made m)
        {
            try
            {
                using var r = new AC2RE.Definitions.AC2Reader(new MemoryStream(m.Raw));
                r.BaseStream.Position = Wire.Description(m.Raw) is { } d ? d.At + 64 : 84;
                return new AC2RE.Definitions.StringInfo(r).literalValue;
            }
            catch (Exception) { return null; }
        }
        Check(Named(boss) == bossName, $"the game is given its name, \"{Named(boss)}\"");
        // Grown from the creature nearest the character: the same kind, standing where the boss appeared.
        var template = Created(client.Transcript).FirstOrDefault(m => !IsEvent(m.Id) && m.Entity == boss.Entity &&
            Apart(m.Cell, m.X, m.Y, boss.Cell, boss.X, boss.Y) < 0.5f && MathF.Abs(m.Z - boss.Z) < 0.5f);
        Check(template is not null, template is null ? "the creature it was grown from is in view" :
            $"it was grown from a creature of the area, entity 0x{boss.Entity:X8} (0x{template.Id:X16}), and stands where that one does");
        Wire.Selection? Pick(ulong target)
        {
            client.Drain();
            client.Script(Wire.SelectRequest, Wire.Identity(target));
            client.WaitFor(() => Wire.Selections(client.Inbox).Any(s => s.Id == target), 3);
            return Wire.Selections(client.Inbox).Where(s => s.Id == target).Select(s => (Wire.Selection?)s).FirstOrDefault();
        }
        int? LevelOf(ulong target)
        {
            client.Drain();
            client.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(target));
            client.WaitFor(() => Wire.ExamineProfiles(client.Inbox).Any(), 3);
            var level = Wire.ExamineProfiles(client.Inbox).FirstOrDefault().Texts?.Select(t => Regex.Match(t ?? "", @"^Level (\d+)$")).FirstOrDefault(m => m.Success);
            return level is null ? null : int.Parse(level.Groups[1].Value);
        }
        if (template is not null)
        {
            Check(MathF.Abs(boss.Scale - template.Scale * bosses.Scale) < 0.001f,
                $"it is drawn {bosses.Scale}x the size of its kind (scale {boss.Scale:0.###} against {template.Scale:0.###})");
            var plain = Pick(template.Id); var grown = Pick(boss.Id);
            Check(plain is { } p && grown is { } g && g.Health == g.Maximum && g.Maximum == (uint)Math.Round(p.Maximum * (double)bosses.Health),
                $"selected, it has {bosses.Health}x the health of its kind ({grown?.Maximum} against {plain?.Maximum})");
            var plainLevel = LevelOf(template.Id); var grownLevel = LevelOf(boss.Id);
            Check(plainLevel is { } pl && grownLevel == pl + (int)bosses.Levels,
                $"examined, it is {bosses.Levels} levels above its kind (level {grownLevel} against {plainLevel})");
        }
        client.Drain(); Say("@news");
        client.WaitFor(() => Chats().Any(t => t.StartsWith("[Kingsland] Right now")), 3);
        client.Collect(0.3);
        news = Chats();
        Check(news.Contains($"[Kingsland] Right now a {bossName} roams {said.Groups["where"].Value}.") &&
              news.Any(t => t.StartsWith("[Kingsland] The next raid is expected")) && !news.Any(t => t.Contains("next roaming boss")),
            "@news tells everyone it is roaming, and when the next raid is due (not the next boss, as one is out)");
        // A level 1 character is too far below it to be attacked (the level rule), so it is left free to wander.
        client.Drain();
        var roamed = client.WaitFor(() => Wire.PositionsOf(client.Inbox, boss.Id).Any(p => Apart(p.Cell, p.X, p.Y, boss.Cell, boss.X, boss.Y) > 1), bosses.RoamSeconds + 8);
        var went = Wire.PositionsOf(client.Inbox, boss.Id).LastOrDefault();
        Check(roamed, $"it roams: about {bosses.RoamSeconds:0} s after appearing it sets off for another place within {bosses.RoamMetres:0} m" +
                      (roamed ? $" ({Apart(went.Cell, went.X, went.Y, boss.Cell, boss.X, boss.Y):0.0} m so far)" : ""));
        client.Drain(); Say("@event end");
        Check(client.WaitFor(() => Chats().Contains($"[Kingsland] The {bossName} has vanished.") && Wire.DestroyedIds(client.Inbox).Contains(boss.Id), 3),
            "when its time is up it vanishes: everyone is told, and it leaves the world");

        // The character grows strong enough to fight what comes next (level 40: 88 damage a hit, and rarely hit back).
        client.Drain(); Say($"@xp {PlayerProgression.ForNumber(40).Experience}");
        Check(client.WaitFor(() => Chats().Any(t => t.StartsWith("You reached level 40")), 3), "the character is raised to level 40 to fight (@xp)");
        client.Drain();

        (bool Defeated, bool Died, List<byte[]> Log) Fight(ulong target, (uint Cell, float X, float Y, float Z) at, double seconds)
        {
            var log = new List<byte[]>();
            // Stand 1 m from the creature and keep up with it (a raider is walking), as the real game reports its position.
            void Close() => client.SendPosition(at.Cell, at.X + 1f, at.Y, at.Z);
            Close(); client.Collect(0.4); log.AddRange(client.Drain());
            client.Script(Wire.SelectRequest, Wire.Identity(target));
            client.Script(Wire.EnterCombatRequest, Wire.Identity(target));
            var deadline = DateTime.UtcNow.AddSeconds(seconds);
            var nextPosition = DateTime.UtcNow.AddSeconds(0.6);
            var refusals = 0;
            while (DateTime.UtcNow < deadline)
            {
                client.Collect(0.3);
                log.AddRange(client.Drain());
                var moves = Wire.PositionsOf(log, target).ToList();
                if (moves.Count > 0) at = moves[^1];
                if (DateTime.UtcNow >= nextPosition) { Close(); nextPosition = DateTime.UtcNow.AddSeconds(0.6); }
                var chats = Wire.Chats(log).ToList();
                if (chats.Any(t => t.StartsWith("You defeated "))) return (true, false, log);
                if (chats.Any(t => t.StartsWith("You have died"))) return (false, true, log);
                var refused = chats.Count(t => t.StartsWith("Your target is out of range"));
                if (refused > refusals) { refusals = refused; Close(); client.Script(Wire.EnterCombatRequest, Wire.Identity(target)); }
            }
            return (false, false, log);
        }
        (string Name, uint Xp)? Kill(List<byte[]> log) =>
            Wire.Chats(log).Select(t => Regex.Match(t, @"^You defeated (?<name>.+?)(?:,| and) earned (?<xp>\d+) experience")).Where(m => m.Success)
                .Select(m => ((string, uint)?)(m.Groups["name"].Value, uint.Parse(m.Groups["xp"].Value))).FirstOrDefault();

        var (second, secondSaid) = StartBoss(seenEvents);
        Check(second is not null && secondSaid is not null, "@boss again: another roaming boss appears");
        var corpses = new List<(ulong Id, (uint Cell, float X, float Y, float Z) At, DateTime Died, string What)>();
        if (second is not null && secondSaid is not null)
        {
            seenEvents.Add(second.Id);
            var name = secondSaid.Groups["name"].Value;
            var fight = Fight(second.Id, (second.Cell, second.X, second.Y, second.Z), 60);
            client.Collect(0.5); fight.Log.AddRange(client.Drain());
            var kill = Kill(fight.Log);
            var xp = profiles.TryGetValue(second.Entity, out var profile) ? U(profile, "xp", 10) : 10u;
            var expected = Math.Max(1, (uint)Math.Round(xp * (double)bosses.Experience));
            Check(fight.Defeated && kill?.Name == name && kill?.Xp == expected,
                $"a level 40 character defeats the {name} and earns {bosses.Experience}x its kind's experience ({kill?.Xp} for {xp})" +
                (fight.Died ? " (the character died)" : ""));
            Check(Wire.Chats(fight.Log).Contains($"[Kingsland] Herald has defeated the {name}!"), "everyone is told who defeated it");
            var at = Wire.PositionsOf(fight.Log, second.Id).Select(p => ((uint, float, float, float)?)p).LastOrDefault() ?? (second.Cell, second.X, second.Y, second.Z);
            corpses.Add((second.Id, at, DateTime.UtcNow, $"the defeated {name}"));
            client.Script(Wire.LeaveCombatRequest, []);
            client.Collect(0.5);
            client.Drain(); Say("@news");
            client.WaitFor(() => Chats().Any(t => t.Contains("next raid")), 3);
            client.Collect(0.3);
            Check(Chats().Any(t => t.StartsWith("[Kingsland] The next raid is expected") && t.Contains("the next roaming boss in about")) &&
                  !Chats().Any(t => t.StartsWith("[Kingsland] Right now")),
                "afterwards @news has nothing under way and gives the next raid and roaming boss again");
        }

        // ---- a raid on Arwic --------------------------------------------------------------------------------------
        client.SendPosition(arwic.Cell, arwic.X, arwic.Y, arwic.Z);
        client.Collect(1.5);
        var raidPattern = @"^\[Kingsland\] (?<band>.+) are raiding Arwic! Defend the town\.$";
        List<Made> StartRaid(int count)
        {
            client.Drain(); Say($"@raid {count}");
            client.WaitFor(() => Announced(raidPattern) is not null && Created(client.Inbox).Count(m => IsEvent(m.Id) && !seenEvents.Contains(m.Id)) >= count, 4);
            var made = Created(client.Inbox).Where(m => IsEvent(m.Id) && !seenEvents.Contains(m.Id)).GroupBy(m => m.Id).Select(g => g.First()).ToList();
            foreach (var m in made) seenEvents.Add(m.Id);
            return made;
        }
        var raiders = StartRaid(1);
        var raidSaid = Announced(raidPattern);
        Check(raidSaid is not null && raiders.Count == 1, $"@raid 1: a raid on Arwic is announced to everyone and its raider appears: \"{raidSaid?.Value}\"");
        if (raiders.Count == 1 && raidSaid is not null)
        {
            var raider = raiders[0];
            var band = raidSaid.Groups["band"].Value;
            var startDistance = Apart(raider.Cell, raider.X, raider.Y, arwic.Cell, arwic.X, arwic.Y);
            Check(startDistance >= raids.ApproachFrom - 0.5f && startDistance <= raids.ApproachTo + 0.5f,
                $"it gathers outside the town, {startDistance:0} m from its centre ({raids.ApproachFrom:0}-{raids.ApproachTo:0} m)");
            var locals = world.RootElement.GetProperty("objects").EnumerateArray().Count(r => Hex(S(r, "entity")) == raider.Entity &&
                (Hex(S(r, "cell")) & 0xFFFF) is > 0 and <= 64 && float.TryParse(S(r, "x"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x) &&
                float.TryParse(S(r, "y"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var y) &&
                Apart(Hex(S(r, "cell")), x, y, arwic.Cell, arwic.X, arwic.Y) <= raids.NearbyMetres);
            Check(locals > 0, $"it is a kind that lives near Arwic (entity 0x{raider.Entity:X8}: {locals} placed within {raids.NearbyMetres:0} m)");
            client.Collect(4.5 + raids.GatherSeconds); // the raiders stand gathered for a moment, then march in
            var walk = Wire.PositionsOf(client.Inbox, raider.Id).ToList();
            var nearer = walk.Count > 0 ? Apart(walk[^1].Cell, walk[^1].X, walk[^1].Y, arwic.Cell, arwic.X, arwic.Y) : startDistance;
            Check(walk.Count >= 3 && nearer < startDistance - 2, $"and walks into the town ({walk.Count} steps seen, {startDistance:0} m -> {nearer:0} m from the centre)");
            var from = walk.Count > 0 ? walk[^1] : (raider.Cell, raider.X, raider.Y, raider.Z);
            var fight = Fight(raider.Id, from, 60);
            client.Collect(0.5); fight.Log.AddRange(client.Drain());
            var kill = Kill(fight.Log);
            Check(fight.Defeated && kill is { } k && band == WorldEventsContent.Plural(k.Name),
                $"the raider is defeated ({kill?.Name}; the announcement called them \"{band}\")");
            Check(Wire.Chats(fight.Log).Contains($"[Kingsland] Arwic has been defended: the {band} are beaten."),
                "with the last raider fallen, everyone is told the town has been defended");
            var at = Wire.PositionsOf(fight.Log, raider.Id).Select(p => ((uint, float, float, float)?)p).LastOrDefault() ?? from;
            corpses.Add((raider.Id, at, DateTime.UtcNow, $"the defeated {kill?.Name ?? "raider"}"));
            client.Script(Wire.LeaveCombatRequest, []);
            client.Collect(0.5);
        }

        client.SendPosition(arwic.Cell, arwic.X, arwic.Y, arwic.Z);
        client.Collect(1.5);
        var band2 = StartRaid(2);
        var band2Said = Announced(raidPattern)?.Groups["band"].Value;
        Check(band2.Count == 2 && band2Said is not null, $"@raid 2: another raid, of two ({band2Said})");
        if (band2.Count == 2 && band2Said is not null)
        {
            client.Drain(); Say("@event end");
            Check(client.WaitFor(() => Chats().Contains($"[Kingsland] The {band2Said} withdraw from Arwic.") &&
                                       band2.All(r => Wire.DestroyedIds(client.Inbox).Contains(r.Id)), 3),
                "when its time is up the raiders withdraw: everyone is told, and they leave the world");
        }

        // ---- no event creature comes back ------------------------------------------------------------------------
        foreach (var corpse in corpses)
        {
            while (DateTime.UtcNow < corpse.Died.AddSeconds(31)) client.Collect(0.5);
            client.Drain();
            client.SendPosition(corpse.At.Cell, corpse.At.X + 2f, corpse.At.Y, corpse.At.Z);
            client.Collect(2.5);
            var back = Created(client.Inbox).Any(m => m.Id == corpse.Id) || Pick(corpse.Id) is not null;
            Check(!back && Wire.DestroyedIds(client.Transcript).Contains(corpse.Id),
                $"{corpse.What} is gone after 30 s and does not come back, standing where it fell");
        }
        if (corpses.Count == 0) Note("no event creature was defeated, so their not coming back is not checked");
        return Finish();

        int Finish()
        {
            client.Drain();
            client.LeaveWorld();
            Check(client.WaitFor(() => client.Has(0x10027), 3), "leaving the world is confirmed");
            client.Collect(0.5); client.Drain();
            client.DeleteCharacter(id);
            Check(client.WaitFor(() => client.Has((uint)AC2RE.Definitions.MessageOpcode.Login__CharacterSet), 3), "the character is deleted");
            ScriptLibrary.Audit(client.Transcript, gameDirectory, Check);
            client.Logoff();
            Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
            return failures;
        }
    }
}
