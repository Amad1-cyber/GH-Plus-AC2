using System.Text.Json;
using AC2RE.Definitions;
using MODAC2.Server;

namespace GameplayReplay;

/// <summary>
/// Training, raising and untraining skills through real protocol messages. The skills, their prerequisites and the
/// experience each rank costs are read from the installed game files with the server's own readers, so the expected
/// numbers come from the data and not from a copy kept in this test.
/// </summary>
internal static class SkillsScenario
{
    private static readonly uint[] Starters = [0xB0, 0xCF, 0x60, 0x343];

    public static int Run(int port, string worldPath, string gameDirectory)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        void Note(string what) => Console.WriteLine($"      {what}");

        // ---- what the installed data says ------------------------------------------------------------
        var (skills, tables) = Load(worldPath, gameDirectory);
        Wire.RankFromAllocatedExperience = (id, xp) => skills.TryGetValue(id, out var s) && tables.TryGetValue(s.Curve, out var curve)
            ? curve.RankFor(xp, s.Cap) : 1;
        Check(skills.Count > 800 && tables.Count == 12, $"the game data defines {skills.Count} skills and {tables.Count} advancement tables");
        bool EasyHumanSkill(SkillDefinition s) =>
            s.Species is 0 or 1 && s.Untrainable && !s.NotTrainableByPlayer && !s.CannotRaise && s.Level == 2 && s.Credits == 1 &&
            s.Required.Keys.All(Starters.Contains) && s.Forbidden.Count == 0 && tables.ContainsKey(s.Curve) && s.Cap >= 8;
        var easy = skills.Values.Where(EasyHumanSkill).OrderBy(s => s.Id).ToList();
        Check(easy.Count >= 2, $"the data has level-2, one-credit skills a human can train and raise ({string.Join(", ", easy.Take(4).Select(s => "0x" + s.Id.ToString("X")))}...)");
        if (easy.Count < 2) return 1;
        var a = easy[0]; var b = easy[1];
        var table = tables[a.Curve];

        // A skill that needs another: the parent must be trainable now, and the child trainable at level 3.
        SkillDefinition? parent = null, child = null;
        foreach (var candidate in skills.Values.OrderBy(s => s.Id))
        {
            if (candidate.Species is not (0 or 1) || candidate.NotTrainableByPlayer || candidate.Level > 3 || candidate.Credits != 1 || !candidate.Untrainable ||
                candidate.Required.Count != 1 || candidate.Forbidden.Count != 0) continue;
            var needed = candidate.Required.Keys.Single();
            if (Starters.Contains(needed) || !skills.TryGetValue(needed, out var p) || !EasyHumanSkill(p) || p.Id == a.Id || p.Id == b.Id) continue;
            parent = p; child = candidate; break;
        }
        Check(parent is not null && child is not null, parent is null ? "the data has a skill that needs another" : $"0x{child!.Id:X} needs 0x{parent.Id:X} first");

        // The level 15 skills each bar the other five.
        var specializations = skills.Values.Where(s => s.Species is 0 or 1 && s.Level == 15 && s.Credits == 5 && s.Forbidden.Count >= 5 && s.Untrainable &&
                                                       !s.NotTrainableByPlayer && s.Required.Count == 0).OrderBy(s => s.Id).ToList();
        Check(specializations.Count >= 2, $"the data has level 15 skills that bar each other ({specializations.Count})");

        // ---- in the world ------------------------------------------------------------------------------
        using var client = new ReplayClient(port);
        var error = client.Connect();
        Check(error is null, "login, handshake and character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return 1;
        var id = client.CreateCharacter("Skilla");
        Check(id.id != 0, $"character created (id 0x{id.id:X16})");
        if (id.id == 0) return 1;
        Check(client.EnterWorld(id), "the avatar object arrives");
        client.SceneRenderingComplete();
        client.Collect(1.5);
        var entry = client.Drain();

        // The last skill repository in these messages; one with no skills at all when the server sent none.
        Wire.SkillBook Book(List<byte[]> messages) => Wire.SkillBooks(messages).LastOrDefault(new Wire.SkillBook(0, 0, 0, [], false));
        var opening = Book(entry);
        Check(opening.WellFormed && opening.Credits == 0 && opening.UntrainingSkill == 0 && Starters.All(opening.Ranks.ContainsKey) && opening.Ranks.Values.All(r => r == 1),
            $"enters with the human starter skills at rank 1 and no credits ({string.Join(" ", opening.Ranks.Keys.Order().Select(k => k.ToString("X")))})");

        List<byte[]> Ask(uint function, byte[] args, Func<Wire.SkillBook, bool>? expectBook = null)
        {
            client.Drain();
            client.Script(function, args);
            client.WaitFor(() => Wire.Chats(client.Inbox).Any() &&
                (expectBook is null || Wire.SkillBooks(client.Inbox).Any(b => b.WellFormed && expectBook(b))), 5);
            client.Collect(0.2);
            return client.Drain();
        }
        bool Said(List<byte[]> messages, string text) => Wire.Chats(messages).Any(t => t.Contains(text, StringComparison.OrdinalIgnoreCase));
        string Heard(List<byte[]> messages) => string.Join(" / ", Wire.Chats(messages));
        (ulong Total, ulong Available) Experience(List<byte[]> messages, (ulong, ulong) fallback)
        {
            var values = Wire.ExperienceValues(messages).ToList();
            return (values.LastOrDefault(v => v.Key == 0x12C) is { Key: 0x12C } t ? t.Value : fallback.Item1,
                    values.LastOrDefault(v => v.Key == 0x12D) is { Key: 0x12D } av ? av.Value : fallback.Item2);
        }

        // ---- requirements are checked ----------------------------------------------------------------------
        var m = Ask(Wire.TrainRequest, Wire.Integer(a.Id));
        Check(Said(m, "needs level 2") && !Book(m).Ranks.ContainsKey(a.Id), $"a level 1 character cannot train a level 2 skill ({Heard(m)})");

        // ---- experience, levels and credits -----------------------------------------------------------------
        m = Ask(Wire.SayRequest, Wire.Text("@xp 100"));
        var level3 = PlayerProgression.ForExperience(100);
        var book = Book(m);
        var (total, available) = Experience(m, (0, 0));
        Check(level3.Number == 3 && Said(m, "reached level 3") && book.Credits == level3.SkillCredits && total == 100 && available == 100,
            $"100 experience makes level 3 with {level3.SkillCredits} skill credits ({Heard(m)})");

        // ---- training --------------------------------------------------------------------------------------
        m = Ask(Wire.TrainRequest, Wire.Integer(a.Id));
        book = Book(m);
        Check(Said(m, "You have trained") && book.WellFormed && book.Ranks.GetValueOrDefault(a.Id) == 1 && book.Credits == level3.SkillCredits - a.Credits,
            $"training 0x{a.Id:X} costs its {a.Credits} credit and starts it at rank 1 ({Heard(m)})");
        m = Ask(Wire.TrainRequest, Wire.Integer(a.Id));
        Check(Said(m, "already know"), "training a skill twice is refused");
        m = Ask(Wire.TrainRequest, Wire.Integer(0x7FFFFFFF));
        Check(Said(m, "unavailable"), "an unknown skill is refused");

        // ---- @raise: the same raise by chat (0.4.33, your "fix raising skills": the 2002 Skills window never sent one) -------
        var firstRaise = table.CostToRaise(0, a.Cap)!.Value;
        // The name the game shows: @skills lists it with the price of its next rank (the other trained skills cannot be raised).
        m = Ask(Wire.SayRequest, Wire.Text("@skills"));
        var aName = System.Text.RegularExpressions.Regex.Match(Heard(m), @"[:,] ([^:,(]+?) 1 \(next rank " + firstRaise + @" xp\)").Groups[1].Value;
        Check(aName.Length > 0, $"@skills lists the trained skill at rank 1 with its next rank's price, {firstRaise} ({Heard(m)})");
        m = Ask(Wire.SayRequest, Wire.Text($"@raise {aName}"));
        var viaChat = Experience(m, (total, available));
        Check(Said(m, $"{aName} is now rank 2") && Book(m).Ranks.GetValueOrDefault(a.Id) == 2 && viaChat.Available == available - firstRaise && viaChat.Total == total,
            $"@raise {aName} raises it to rank 2 for the table's {firstRaise} experience, like the Skills window's Raise ({Heard(m)})");
        available -= firstRaise;
        Check(Book(m).AllocatedExperience.GetValueOrDefault(a.Id) == firstRaise,
            "the full skill repository sends invested XP rather than rank in SkillInfo field 2");

        // ---- raising: each rank costs what the advancement table says ---------------------------------------
        ulong spent = firstRaise; uint rank = 2; var raised = 1;
        var costsMatch = true; var liveRows = true;
        while (true)
        {
            var cost = table.CostToRaise(spent, a.Cap);
            if (cost is null || cost.Value > available) break;
            m = Ask(Wire.RaiseRequest, Wire.Integer(a.Id));
            book = Book(m);
            var after = Experience(m, (total, available));
            var expectedAvailable = available - cost.Value;
            costsMatch &= Said(m, "is now rank") && book.Ranks.GetValueOrDefault(a.Id) == rank + 1 &&
                book.AllocatedExperience.GetValueOrDefault(a.Id) == spent + cost.Value && after.Available == expectedAvailable && after.Total == total;
            // The Skills window's row: WM_Skill::UpdateInfo with the raised skill's new XP, never a SkillInfo in UpdateRepository (build 216).
            liveRows &= Wire.SkillInfos(m).Any(i => i.Skill == a.Id && i.AllocatedXp == spent + cost.Value) &&
                !Wire.Calls(m).Any(c => c.Function == Wire.SkillRepositoryHeaderCall);
            if (!costsMatch) { Note($"raise {raised + 1}: {Heard(m)}; rank {book.Ranks.GetValueOrDefault(a.Id)} (wanted {rank + 1}), available {after.Available} (wanted {expectedAvailable}), total {after.Total} (wanted {total})"); break; }
            spent += cost.Value; available = expectedAvailable; rank++; raised++;
        }
        Check(costsMatch && raised >= 3, $"each raise costs the table's price and shows the new rank: {raised} raises to rank {rank} for {spent} experience, {available} left");
        Check(liveRows, "each raise redraws the skill's row in the open Skills window (WM_Skill::UpdateInfo 0x8214000D with its new XP; nothing sent to UpdateRepository)");
        Check(spent == table.SpentAt(rank), $"the experience spent equals the table's total for rank {rank} ({table.SpentAt(rank)})");

        var next = table.CostToRaise(spent, a.Cap)!.Value;
        m = Ask(Wire.RaiseRequest, Wire.Integer(a.Id));
        Check(Said(m, $"costs {next} experience") && Book(m).Ranks.GetValueOrDefault(a.Id) == rank &&
            Experience(m, (total, available)) == (total, available), $"a raise you cannot afford refreshes the unchanged rank and XP ({Heard(m)})");
        m = Ask(Wire.RaiseRequest, Wire.Integer(0xB0));
        Check(Said(m, "cannot be raised"), $"a skill that cannot be raised is refused ({Heard(m)})");
        m = Ask(Wire.RaiseRequest, Wire.Integer(b.Id));
        Check(Said(m, "Train this skill"), "a skill that is not trained cannot be raised");
        m = Ask(Wire.UntrainRequest, Wire.Integer(0xB0));
        Check(Said(m, "cannot be untrained"), $"a skill that cannot be untrained is refused ({Heard(m)})");
        m = Ask(Wire.SayRequest, Wire.Text("@skills"));
        Check(Said(m, $"{aName} {rank} (next rank {next} xp)") && Said(m, $"{available} experience to spend"),
            $"@skills lists the trained skills with their rank and the next rank's price ({Heard(m)})");
        m = Ask(Wire.SayRequest, Wire.Text($"@raise {aName}"));
        Check(Said(m, $"costs {next} experience") && Book(m).Ranks.Count == 0, $"@raise refuses what you cannot afford, as the window does ({Heard(m)})");
        m = Ask(Wire.SayRequest, Wire.Text("@raise Nothing Like It"));
        Check(Said(m, "no skill named like"), $"@raise names only a trained skill ({Heard(m)})");

        // ---- untraining: it takes experience, which pays back what was spent -------------------------------------
        m = Ask(Wire.UntrainRequest, Wire.Integer(a.Id));
        book = Book(m);
        Check(Said(m, "begin untraining") && book.UntrainingSkill == a.Id && book.UntrainingXp == spent && book.Ranks.GetValueOrDefault(a.Id) == rank,
            $"untraining a raised skill starts a countdown of the {spent} experience spent on it ({Heard(m)})");
        m = Ask(Wire.UseSkillRequest, Wire.UseSkill(5, a.Id, ulong.MaxValue));
        Check(Said(m, "being untrained"), $"a skill being untrained cannot be used ({Heard(m)})");
        m = Ask(Wire.RaiseRequest, Wire.Integer(a.Id));
        Check(Said(m, "being untrained"), "a skill being untrained cannot be raised");
        m = Ask(Wire.UntrainRequest, Wire.Integer(a.Id));
        Check(Said(m, "already being untrained"), "untraining it again is refused");
        m = Ask(Wire.TrainRequest, Wire.Integer(b.Id));
        Check(Said(m, "You have trained") && Book(m).Ranks.ContainsKey(b.Id), $"another skill can be trained meanwhile ({Heard(m)})");
        m = Ask(Wire.UntrainRequest, Wire.Integer(b.Id));
        Check(Said(m, "only one skill") && Book(m).UntrainingSkill == a.Id && Book(m).Ranks.ContainsKey(b.Id), $"only one skill can be untrained at a time ({Heard(m)})");

        const uint partial = 30;
        m = Ask(Wire.SayRequest, Wire.Text($"@xp {partial}"));
        book = Book(m);
        var repaying = Experience(m, (total, available));
        var expectedSpent = spent - partial;
        Check(book.UntrainingSkill == a.Id && book.UntrainingXp == expectedSpent && book.Ranks.GetValueOrDefault(a.Id) == table.RankFor(expectedSpent, a.Cap),
            $"{partial} experience earned pays back {partial}: {book.UntrainingXp} left, rank {book.Ranks.GetValueOrDefault(a.Id)}");
        Check(repaying.Total == total && repaying.Available == available + partial,
            $"the paid-back experience can be spent again but is not new experience (total {repaying.Total}, available {repaying.Available})");
        available += partial; spent = expectedSpent; rank = table.RankFor(spent, a.Cap);

        bool CancelledBook(Wire.SkillBook state) => state.UntrainingSkill == 0 && state.UntrainingXp == 0 &&
            state.Ranks.GetValueOrDefault(a.Id) == rank && state.AllocatedExperience.GetValueOrDefault(a.Id) == spent;
        m = Ask(Wire.CancelUntrainRequest, [], CancelledBook);
        book = Book(m);
        Check(Said(m, "stop untraining") && book.WellFormed && CancelledBook(book),
            $"cancelling stops the countdown and keeps rank {rank} and {spent} invested XP " +
            $"(received skill 0x{book.UntrainingSkill:X}, remaining {book.UntrainingXp}, rank {book.Ranks.GetValueOrDefault(a.Id)}, " +
            $"invested {book.AllocatedExperience.GetValueOrDefault(a.Id)}. {Heard(m)})");
        m = Ask(Wire.CancelUntrainRequest, []);
        Check(Said(m, "No skill is being untrained"), "cancelling with nothing to cancel is answered");

        var step = table.CostToRaise(spent, a.Cap)!.Value;
        m = Ask(Wire.RaiseRequest, Wire.Integer(a.Id));
        Check(Said(m, "is now rank") && Book(m).Ranks.GetValueOrDefault(a.Id) == rank + 1 && Experience(m, (total, available)).Available == available - step,
            $"after a cancel the next rank costs only the {step} still missing ({Heard(m)})");
        spent += step; available -= step; rank++;

        // Untrain again and earn everything that is owed, and more.
        m = Ask(Wire.UntrainRequest, Wire.Integer(a.Id));
        Check(Book(m).UntrainingXp == spent, $"untraining restarts with the {spent} experience now spent");
        var creditsBefore = Book(m).Credits;
        const uint surplus = 25;
        var earn = (uint)spent + surplus;
        m = Ask(Wire.SayRequest, Wire.Text($"@xp {earn}"));
        book = Book(m);
        var finished = Experience(m, (total, available));
        Check(Said(m, "is untrained") && !book.Ranks.ContainsKey(a.Id) && book.UntrainingSkill == 0 && book.Credits == creditsBefore + a.Credits,
            $"when everything is paid back the skill is gone and its credit returns ({Heard(m)})");
        Check(Wire.SkillRemovals(m).Contains(a.Id), "the untrained skill leaves the open Skills window at once (WM_Skill::RemoveInfo 0x82140014)");
        Check(finished.Total == total + surplus && finished.Available == available + earn,
            $"only the surplus {surplus} counts as new experience (total {finished.Total}, available {finished.Available})");
        total += surplus; available += earn;

        // A skill nothing was spent on is untrained at once.
        creditsBefore = Book(m).Credits;
        m = Ask(Wire.UntrainRequest, Wire.Integer(b.Id));
        book = Book(m);
        Check(Said(m, "is untrained") && !book.Ranks.ContainsKey(b.Id) && book.Credits == creditsBefore + b.Credits && book.UntrainingSkill == 0,
            $"an unraised skill is untrained at once and its credit returns ({Heard(m)})");
        Check(Wire.SkillRemovals(m).Contains(b.Id) && !Wire.SkillInfos(m).Any(i => i.Skill == b.Id),
            "an unraised skill untrained at once is taken off the Skills window (RemoveInfo) and not sent again");

        // ---- prerequisites and dependents -------------------------------------------------------------------
        if (parent is not null && child is not null)
        {
            m = Ask(Wire.SayRequest, Wire.Text("@xp 400"));
            total += 400; available += 400;
            Check(Book(m).Credits >= 3, $"more experience brings more credits ({Book(m).Credits})");
            m = Ask(Wire.TrainRequest, Wire.Integer(child.Id));
            Check(Said(m, "Train ") && Said(m, " before ") && !Book(m).Ranks.ContainsKey(child.Id), $"a skill whose parent is not trained is refused ({Heard(m)})");
            m = Ask(Wire.TrainRequest, Wire.Integer(parent.Id));
            Check(Said(m, "You have trained"), "the parent can be trained");
            m = Ask(Wire.RaiseRequest, Wire.Integer(parent.Id));
            Check(Said(m, "is now rank"), "the parent can be raised before testing respec prerequisites");
            available = Experience(m, (total, available)).Available;
            m = Ask(Wire.UntrainRequest, Wire.Integer(parent.Id));
            Check(Book(m).UntrainingSkill == parent.Id, "the raised parent starts untraining");
            m = Ask(Wire.TrainRequest, Wire.Integer(child.Id));
            Check(Said(m, "being untrained") && !Book(m).Ranks.ContainsKey(child.Id) && Book(m).UntrainingSkill == parent.Id,
                "a child cannot be trained while its prerequisite is being untrained");
            Ask(Wire.CancelUntrainRequest, []);
            m = Ask(Wire.TrainRequest, Wire.Integer(child.Id));
            Check(Said(m, "You have trained") && Book(m).Ranks.ContainsKey(child.Id), $"then the child can ({Heard(m)})");
            m = Ask(Wire.UntrainRequest, Wire.Integer(parent.Id));
            Check(Said(m, "depends on") && Book(m).Ranks.ContainsKey(parent.Id) && Book(m).Ranks.ContainsKey(child.Id), $"a skill another trained skill depends on cannot be untrained ({Heard(m)})");
            m = Ask(Wire.UntrainRequest, Wire.Integer(child.Id));
            Check(Said(m, "is untrained"), "the child is untrained first");
            m = Ask(Wire.UntrainRequest, Wire.Integer(parent.Id));
            Check(Said(m, "begin untraining"), "and then the raised parent starts untraining");
            Ask(Wire.CancelUntrainRequest, []);
        }

        // ---- the highest rank --------------------------------------------------------------------------------
        {
            var bTable = tables[b.Curve];
            var topRank = Math.Min(b.Cap, bTable.MaxRank);
            Ask(Wire.SayRequest, Wire.Text("@xp 6000"));
            total += 6000; available += 6000;
            m = Ask(Wire.TrainRequest, Wire.Integer(b.Id));
            Check(Said(m, "You have trained"), $"0x{b.Id:X} is trained again to be raised all the way ({Heard(m)})");
            var raises = 0;
            while (raises < 100)
            {
                m = Ask(Wire.RaiseRequest, Wire.Integer(b.Id));
                if (!Said(m, "is now rank")) break;
                raises++;
            }
            var topBook = Wire.SkillBooks(client.Transcript).Last();
            var lastAvailable = Wire.ExperienceValues(client.Transcript).Last(v => v.Key == 0x12D).Value;
            Check(raises == topRank - 1 && topBook.Ranks.GetValueOrDefault(b.Id) == topRank && Said(m, "highest rank"),
                $"raising stops at the highest rank, {topRank}, after {raises} raises ({Heard(m)})");
            Check(lastAvailable == available - bTable.SpentAt(topRank),
                $"reaching rank {topRank} cost exactly the table's {bTable.SpentAt(topRank)} experience ({lastAvailable} left)");
            available = lastAvailable;
        }

        // ---- skills that bar each other ---------------------------------------------------------------------
        if (specializations.Count >= 2)
        {
            var first = specializations[0]; var second = specializations[1];
            Ask(Wire.SayRequest, Wire.Text("@xp 12000"));
            m = Ask(Wire.TrainRequest, Wire.Integer(first.Id));
            Check(Said(m, "You have trained") && Book(m).Ranks.ContainsKey(first.Id), $"the first level 15 skill (0x{first.Id:X}) can be trained even though it bars others ({Heard(m)})");
            m = Ask(Wire.TrainRequest, Wire.Integer(second.Id));
            Check(Said(m, "cannot be trained together") && !Book(m).Ranks.ContainsKey(second.Id), $"the one it bars is refused ({Heard(m)})");
        }

        // ---- it is all kept ---------------------------------------------------------------------------------
        var kept = Wire.SkillBooks(client.Transcript).Last();
        client.LeaveWorld();
        client.Collect(0.5);
        client.Drain();
        Check(client.EnterWorld(id), "the character enters the world again");
        client.SceneRenderingComplete();
        bool SameBook(Wire.SkillBook current) => current.WellFormed && current.Credits == kept.Credits &&
            current.Ranks.OrderBy(p => p.Key).SequenceEqual(kept.Ranks.OrderBy(p => p.Key)) &&
            current.AllocatedExperience.OrderBy(p => p.Key).SequenceEqual(kept.AllocatedExperience.OrderBy(p => p.Key)) &&
            current.UntrainingSkill == kept.UntrainingSkill && current.UntrainingXp == kept.UntrainingXp;
        client.WaitFor(() => Wire.SkillBooks(client.Inbox).Any(SameBook), 6);
        var again = Book(client.Drain());
        Check(SameBook(again), $"credits, ranks and invested XP are the same on the next entry " +
            $"(received {again.Credits} credits and {again.Ranks.Count} skills, expected {kept.Credits} credits and {kept.Ranks.Count} skills)");

        // Leave a partial respec saved for a second scenario after the runner restarts the server.
        m = Ask(Wire.UntrainRequest, Wire.Integer(b.Id));
        Check(Book(m).UntrainingSkill == b.Id && Book(m).UntrainingXp > 7,
            "a raised skill starts a respec that will cross a server restart");
        m = Ask(Wire.SayRequest, Wire.Text("@xp 7"));
        var pending = Book(m);
        client.LeaveWorld();
        Check(client.WaitFor(() => client.Has(0x10027), 3), "the partially untrained character leaves cleanly");
        Check(pending.UntrainingSkill == b.Id && pending.UntrainingXp > 0,
            $"partial respec is saved with {pending.UntrainingXp} experience still to repay");
        client.Logoff();
        ScriptLibrary.Audit(client.Transcript, gameDirectory, Check);

        Console.WriteLine(failures == 0 ? "ALL SKILL CHECKS PASSED" : $"{failures} SKILL CHECK(S) FAILED");
        return failures == 0 ? 0 : 1;
    }

    internal static (Dictionary<uint, SkillDefinition> Skills, Dictionary<uint, SkillAdvancement> Tables) Load(string worldPath, string gameDirectory)
    {
        using var portal = new DatReader(Path.Combine(gameDirectory, "portal.dat"));
        using var document = JsonDocument.Parse(File.ReadAllBytes(worldPath));
        static string? S(JsonElement row, string key) => row.TryGetProperty(key, out var v) && v.ValueKind != JsonValueKind.Null ? v.ToString() : null;
        static uint Hex(string? v) => Convert.ToUInt32((v ?? "0").Replace("0x", ""), 16);
        var skills = new Dictionary<uint, SkillDefinition>();
        foreach (var row in document.RootElement.GetProperty("skills").EnumerateArray())
        {
            var id = Hex(S(row, "id")); var record = new DataId(Hex(S(row, "record")));
            if (!portal.contains(record) || skills.ContainsKey(id)) continue;
            if (SkillDefinition.Read(portal.readFileBytes(record), id, _ => "") is { } definition) skills[id] = definition;
        }
        var tables = new Dictionary<uint, SkillAdvancement>();
        foreach (var curve in skills.Values.Select(s => s.Curve).Where(c => c != 0).Distinct())
            if (portal.contains(new DataId(curve)) && SkillAdvancement.Read(curve, portal.readFileBytes(new DataId(curve))) is { } table) tables[curve] = table;
        return (skills, tables);
    }
}
