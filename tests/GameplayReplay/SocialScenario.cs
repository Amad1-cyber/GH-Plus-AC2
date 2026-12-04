using System.Text;
using AC2RE.Definitions;

namespace GameplayReplay;

internal static class SocialScenario
{
    private const uint Query = 0x82030005, Profile = 0x8203002E, Create = 0x820C001B, Update = 0x820C002B, Clear = 0x820C0028;
    private sealed record Heap(uint Kind, uint[] Words, byte[] Tags, string? Text = null);

    // 2002 decoder: do not use AC2RE's later-client AllegianceProfile/Fellowship/FellowVitals classes.
    private static List<Heap> Graph(byte[] bytes)
    {
        using var r = new AC2Reader(new MemoryStream(bytes));
        if (r.ReadUInt32() != 5) throw new InvalidDataException("No graph.");
        var count = r.ReadUInt32();
        if (count is 0 or > 128) throw new InvalidDataException("Graph size.");
        for (uint i = 1; i <= count; i++) if (r.ReadUInt32() != i) throw new InvalidDataException("Graph identity.");
        var objects = new List<Heap>();
        for (var i = 0; i < count; i++)
        {
            if (r.ReadUInt32() != 0x44000100 || r.ReadUInt32() != 0) throw new InvalidDataException("Object header.");
            var kind = r.ReadUInt32();
            string? text = null;
            var words = Array.Empty<uint>();
            if (kind == 0xFFFF0040)
            {
                // The member table: [entries][capacity], then per member its identity (two words) and its Fellow's reference.
                var entries = r.ReadUInt16(); var capacity = r.ReadUInt16();
                if (entries is 0 or > 9 || capacity < entries) throw new InvalidDataException("Member table.");
                words = [entries, capacity, .. Enumerable.Range(0, entries * 3).Select(_ => r.ReadUInt32())];
            }
            else if (kind == 0xFFFF0065)
            {
                var entries = r.ReadUInt32();
                if (entries > 50) throw new InvalidDataException("Roster size.");
                words = [entries, .. Enumerable.Range(0, (int)entries).Select(_ => r.ReadUInt32())];
            }
            else if (kind == 0xFFFF006A) text = new AC2RE.Definitions.StringInfo(r).literalValue;
            else if (kind == 0xFFFF0076) text = new WPString(r).contents;
            else if ((kind & 0xFFFF) != 0) throw new InvalidDataException("Unknown native.");
            var fields = r.ReadUInt32();
            if (fields > 32 || (kind >> 16 == 0xFFFF && fields != 0)) throw new InvalidDataException("Field count.");
            var tags = Array.Empty<byte>();
            if (fields > 0)
            {
                words = Enumerable.Range(0, (int)fields).Select(_ => r.ReadUInt32()).ToArray();
                tags = r.ReadBytes((int)fields); r.Align(4);
            }
            objects.Add(new Heap(kind, words, tags, text));
        }
        if (r.BaseStream.Position != bytes.Length) throw new InvalidDataException("Trailing graph data.");
        return objects;
    }

    private static byte[] CreateRequest(string name, bool social = false, uint graphId = 0x3585)
    {
        using var m = new MemoryStream();
        using var w = new AC2Writer(m);
        foreach (var word in new uint[] { 1, social ? 1u : 0u, 5, 1, graphId, 0x44000100, 0, 0xFFFF0076 }) w.Write(word);
        w.Write(name, Encoding.Unicode); w.Write(0u);
        return m.ToArray();
    }

    public static int Run(int port, string gameDirectory)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        using var portal = new DatReader(Path.Combine(gameDirectory, "portal.dat"));
        using var libReader = portal.getFileReader(new DataId(0x56000005));
        var lib = new WLib(libReader, SectionType.Opcode, SectionType.VTable);
        var ctor = lib.byteStream.vTable.funcMapper[0x1B5][0x10];
        var offset = (int)lib.byteStream.vTable.vTable[ctor.packageNum][ctor.funcNum];
        uint[] expectedConstructor = [9, 0xFFFF0103, 0x23, 0x20026, 4, 0xFFFF0103, 0x23, 0x26, 4,
            0xFFFF0103, 0x23, 0x10026, 4, 0xFFFF0103, 0x23, 0x30026, 4, 0x203, 0x23, 0x40026, 4, 0xA];
        Check(expectedConstructor.Select((word, i) => BitConverter.ToUInt32(lib.byteStream.opcodeStream.opcodeBytes, offset + i * 4) == word).All(x => x),
            "the installed 2002 allegiance constructor sets fields 0–3 to null references and field 4 to integer zero");
        var slots = ScriptLibrary.Slots(gameDirectory);
        Check(slots[0x1B5] == 5 && slots[0x1F0] == 6 && slots[0x1EE] == 5 && slots[0x1EF] == 4,
            "the installed library confirms the four social object sizes (5/6/5/4 words)");

        using var a = new ReplayClient(port);
        using var b = new ReplayClient(port);
        var error = a.Connect() ?? b.Connect();
        Check(error is null, "two clients log in");
        if (error is not null) return failures + 1;
        var idA = a.CreateCharacter("Socia"); var idB = b.CreateCharacter("Socialb");
        Check(idA.id != 0 && idB.id != 0 && a.EnterWorld(idA) && b.EnterWorld(idB), "two characters enter the world");
        if (idA.id == 0 || idB.id == 0) return failures + 1;
        a.SceneRenderingComplete(); b.SceneRenderingComplete();
        void Settle(double seconds)
        {
            var until = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < until) { a.Collect(0.05); b.Collect(0.05); }
        }
        Settle(1.5); a.Drain(); b.Drain();
        List<byte[]> Ask(ReplayClient client, uint function, byte[] args, Func<List<byte[]>, bool> answered)
        {
            client.Drain(); client.Script(function, args);
            client.WaitFor(() => answered(client.Inbox), 3); client.Collect(0.1);
            return client.Drain();
        }
        bool HasCall(List<byte[]> messages, uint function) => Wire.Calls(messages).Any(c => c.Function == function);
        List<Heap> Read(List<byte[]> messages, uint function) => Graph(Wire.Calls(messages).Last(c => c.Function == function).Args);
        bool Chat(List<byte[]> messages, string text) => Wire.Chats(messages).Any(t => t.Contains(text, StringComparison.OrdinalIgnoreCase));
        List<byte[]> QueryTarget(ulong id) => Ask(a, Query, Wire.Identity(id), m => HasCall(m, Profile) || Wire.Chats(m).Any());
        var m = QueryTarget(0);
        var unaffiliated = Read(m, Profile);
        Check(unaffiliated.Count == 1 && unaffiliated[0].Kind == 0x01B50000 &&
              unaffiliated[0].Words.SequenceEqual(new uint[] { uint.MaxValue, uint.MaxValue, uint.MaxValue, uint.MaxValue, 0 }) &&
              unaffiliated[0].Tags.SequenceEqual(new byte[] { 1, 1, 1, 1, 2 }), "the captured automatic allegiance query gets the 2002 unaffiliated profile and exact constructor tags");
        Check(HasCall(QueryTarget(idA.id), Profile), "an explicit self-profile query is answered");
        Check(HasCall(QueryTarget(idB.id), Profile), "a visible other player's unaffiliated profile can be queried");
        m = QueryTarget(ulong.MaxValue);
        Check(Chat(m, "not available") && HasCall(m, Profile) && Read(m, Profile).Count == 1,
            "an invalid identity restores the player's own panel and clears the waiting state");
        m = QueryTarget(0x81400000DEADBEEF);
        Check(Chat(m, "not available") && HasCall(m, Profile) && Read(m, Profile).Count == 1,
            "an unknown target restores the player's own panel");
        m = Ask(a, Query, Wire.Identity(idA.id).Concat(new byte[4]).ToArray(), x => Wire.Chats(x).Any());
        Check(Chat(m, "could not be read") && HasCall(m, Profile) && Read(m, Profile).Count == 1,
            "a malformed request gets an explanation and returns the player to their own panel");

        // A successful oath must populate the native panel for both players, including on a later query.
        string? RowName(List<Heap> graph, uint row)
        {
            if (row == 0 || row > graph.Count || graph[(int)row - 1] is not { Kind: 0x01B10000, Words.Length: 8 } entry) return null;
            var name = entry.Words[7];
            return name > 0 && name <= graph.Count ? graph[(int)name - 1].Text : null;
        }
        bool ShowsVassal(List<byte[]> messages, string name, uint xp)
        {
            if (!HasCall(messages, Profile)) return false;
            var graph = Read(messages, Profile);
            return graph.Count > 2 && graph[1].Words.Length == 2 && graph[1].Words[1] is var row &&
                RowName(graph, row) == name && graph[(int)row - 1].Words[0] == xp;
        }
        b.Script(0x8203000A, Wire.Identity(idA.id));
        Check(a.WaitFor(() => HasCall(a.Inbox, 0x8203002F), 3), "the vassal's oath opens the patron's dialog");
        a.Drain(); b.Drain();
        a.Script(0x8203001C, Wire.Identity(idB.id));
        var patronUpdated = a.WaitFor(() => HasCall(a.Inbox, Profile), 3);
        var vassalUpdated = b.WaitFor(() => HasCall(b.Inbox, Profile), 3);
        var patronProfile = patronUpdated ? Read(a.Drain(), Profile) : [];
        var vassalProfile = vassalUpdated ? Read(b.Drain(), Profile) : [];
        Check(patronProfile.Count == 6 && patronProfile[0].Words[4] == 1 && patronProfile[1].Words[0] == 1 &&
              RowName(patronProfile, patronProfile[1].Words[1]) == "Socialb" && RowName(patronProfile, patronProfile[0].Words[2]) == "Socia",
            "the patron's native panel updates immediately with the new vassal and member names");
        Check(vassalProfile.Count == 6 && RowName(vassalProfile, vassalProfile[0].Words[0]) == "Socia" &&
              RowName(vassalProfile, vassalProfile[0].Words[1]) == "Socia" && RowName(vassalProfile, vassalProfile[0].Words[2]) == "Socialb",
            "the vassal's native panel updates immediately with the patron and monarch");
        m = QueryTarget(idB.id);
        Check(HasCall(m, Profile) && Read(m, Profile)[0].Words.SequenceEqual(vassalProfile.Count > 0 ? vassalProfile[0].Words : []),
            "querying the visible vassal returns the same saved allegiance");
        QueryTarget(0);
        b.Script(Wire.SayRequest, Wire.Text("@xp 10"));
        Check(a.WaitFor(() => ShowsVassal(a.Inbox, "Socialb", 1), 3) && Chat(a.Inbox, "passes up 1 experience"),
            "the native XP up row updates immediately and matches chat");
        a.Drain();
        b.LeaveWorld();
        Check(b.WaitFor(() => b.Has(0x10027), 3), "the vassal signs out of the world");
        Check(a.WaitFor(() => ShowsVassal(a.Inbox, "Offline: Socialb", 1), 3),
            "the vassal stays on the native panel with their saved XP and an offline label");
        m = QueryTarget(idB.id);
        var offline = HasCall(m, Profile) ? Read(m, Profile) : [];
        Check(offline.Count > 1 && RowName(offline, offline[0].Words[2]) == "Offline: Socialb" && !Chat(m, "not available"),
            "clicking an offline member answers from the saved allegiance");
        b.Drain();
        Check(b.EnterWorld(idB), "the vassal can re-enter");
        b.SceneRenderingComplete();
        Check(b.WaitFor(() => HasCall(b.Inbox, Profile), 3), "the returning vassal is sent their profile without reopening the panel");
        m = QueryTarget(0);
        Check(ShowsVassal(m, "Socialb", 1), "the panel shows the vassal online after they return and retains their XP");
        a.LeaveWorld();
        Check(a.WaitFor(() => a.Has(0x10027), 3), "the patron signs out of the world");
        b.Drain();
        b.Script(Wire.SayRequest, Wire.Text("@xp 10"));
        Check(b.WaitFor(() => HasCall(b.Inbox, Profile), 3), "the vassal's profile refreshes when XP goes to an offline patron");
        a.Drain();
        Check(a.EnterWorld(idA), "the patron can return after receiving offline XP");
        a.SceneRenderingComplete();
        Check(a.WaitFor(() => ShowsVassal(a.Inbox, "Socialb", 2), 3), "the returning patron sees both online and offline contributions");
        a.Drain(); b.Drain();
        b.Script(0x82030009, Wire.Identity(idA.id));
        bool Cleared(ReplayClient client) => Wire.Calls(client.Inbox).Any(call => call.Function == Profile && Graph(call.Args).Count == 1);
        patronUpdated = a.WaitFor(() => Cleared(a), 3);
        vassalUpdated = b.WaitFor(() => Cleared(b), 3);
        Check(patronUpdated && vassalUpdated,
            "breaking the only oath immediately clears both native panels");

        var recorded = Convert.FromHexString("010000000000000005000000010000008535000000010044000000007600FFFF03002B92A7E5330000000000");
        Check(recorded.AsSpan().SequenceEqual(CreateRequest("123")), "the rebuilt fellowship-create request is byte-identical to Tumy's recorded 44-byte request");
        m = Ask(a, Create, recorded, x => HasCall(x, Update) || Wire.Chats(x).Any());
        Check(HasCall(m, Update), "Tumy's recorded create request is accepted: its encrypted name reads as \"123\"" +
            (HasCall(m, Update) ? "" : $" (the server answered: {string.Join(" | ", Wire.Chats(m))})"));
        if (!HasCall(m, Update)) { Console.WriteLine($"{failures} FAILED"); return failures; }
        var group = Read(m, Update);
        Check(group.Count == 6 && group[0].Kind == 0x01F00000 && group[0].Words.Length == 6,
            "creating a fellowship returns the 2002 six-word Fellowship with its six-object graph");
        Check(group[0].Words.SequenceEqual(new uint[] { 0, 0, 2, (uint)idA.id, (uint)(idA.id >> 32), 6 }) &&
              group[0].Tags.SequenceEqual(new byte[] { 2, 2, 1, 0x82, 0xCD, 1 }), "the fellowship flags, member-table reference, leader identity and name reference have the recovered field layout");
        Check(group[1].Kind == 0xFFFF0040 && group[1].Words[0] == 1 && group[1].Words[2] == (uint)idA.id &&
              group[1].Words[3] == (uint)(idA.id >> 32) && group[1].Words[4] == 3, "the member table contains the creator exactly once and points to its Fellow");
        Check(group[2].Kind == 0x01EE0000 && group[2].Words[2] == 1 && group[2].Words[3] == 4 && group[2].Words[4] == 5 &&
              group[2].Tags.SequenceEqual(new byte[] { 0xC3, 0xCD, 2, 1, 1 }), "the five-word Fellow carries join time, level, vitals and name");
        // New characters roll their own caps. Compare the fellowship values with those sent to this character's HUD.
        uint Cap(uint key) => Wire.VitalValues(a.Transcript).Where(value => value.Key == key).Select(value => value.Value).LastOrDefault();
        var fellowVitals = group[3].Words;
        Check(group[3].Kind == 0x01EF0000 && fellowVitals.Length == 4 &&
              fellowVitals[1] == Cap(0x107) && fellowVitals[3] == Cap(0x108) &&
              fellowVitals[0] <= fellowVitals[1] && fellowVitals[2] <= fellowVitals[3] &&
              group[3].Tags.All(tag => tag == 2), $"the 2002 FellowVitals has four words rather than the later client's seven ({string.Join(", ", group[3].Words)})");
        Check(group[4].Text == "Socia" && group[5].Text == "123", "the member and fellowship names use the right native string formats");
        Check(Chat(m, "Invite others with @invite NAME"), "the creator is told how to invite others");
        b.Collect(0.2);
        Check(!HasCall(b.Drain(), Update), "a player outside the fellowship receives no membership update");
        m = Ask(a, Create, CreateRequest("Replacement"), x => Wire.Chats(x).Any());
        Check(Chat(m, "already belong") && Read(m, Update)[5].Text == "123", "a repeated create preserves the existing fellowship");
        m = Ask(b, Create, recorded, x => Wire.Chats(x).Any());
        Check(Chat(m, "already in use") && !HasCall(m, Update), "another player cannot take the same active fellowship name");
        m = Ask(a, 0x820C001C, [], x => HasCall(x, Clear));
        Check(Wire.Calls(m).Any(c => c.Function == Clear && c.Args.Length == 0), "the 2002 leave request clears the fellowship with its zero-argument native reply");
        m = Ask(b, Create, CreateRequest("123", true), x => HasCall(x, Update));
        Check(Read(m, Update)[0].Words[0] == 1, "the dissolved name can be reused and the captured social flag is preserved");
        m = Ask(b, 0x820C0003, [], x => HasCall(x, Clear));
        Check(HasCall(m, Clear), "the leader's disband request clears a founding-member fellowship");
        foreach (var bad in new[] { CreateRequest("bad/name"), CreateRequest(new string('x', 33)), recorded[..^4], recorded.Concat(new byte[4]).ToArray() })
        {
            m = Ask(a, Create, bad, x => Wire.Chats(x).Any());
            Check(!HasCall(m, Update) && Wire.Chats(m).Any(), "an invalid name or malformed fellowship request is refused");
        }
        var invalidSocial = (byte[])recorded.Clone(); BitConverter.GetBytes(2u).CopyTo(invalidSocial, 4);
        m = Ask(a, Create, invalidSocial, x => Wire.Chats(x).Any());
        Check(!HasCall(m, Update) && Wire.Chats(m).Any(), "the social boolean cannot contain an arbitrary value");
        m = Ask(a, Create, CreateRequest("Departed"), x => HasCall(x, Update));
        Check(HasCall(m, Update), "a fresh fellowship can be created before logout");
        a.LeaveWorld();
        Check(a.WaitFor(() => a.Has(0x10027), 3), "leaving the world is confirmed");
        a.Collect(0.2); a.Drain();
        Check(a.EnterWorld(idA), "the character re-enters"); a.SceneRenderingComplete(); a.Collect(0.5); a.Drain();
        m = Ask(b, Create, CreateRequest("Departed"), x => HasCall(x, Update) || Wire.Chats(x).Any());
        Check(HasCall(m, Update), "logging out dissolves the last member's session fellowship and releases its name");

        // ---- two players in one fellowship (0.4.23) ---------------------------------------------------------------------
        void Say(ReplayClient c, string text) => c.Script(Wire.SayRequest, Wire.Text(text));
        bool Both(Func<bool> done) { var until = DateTime.UtcNow.AddSeconds(4); while (!done() && DateTime.UtcNow < until) Settle(0.1); return done(); }
        a.Drain(); b.Drain();
        Say(b, "@invite Socia");
        Check(Both(() => Chat(a.Inbox, "Socialb invites you to join the fellowship Departed")), "the leader invites another player (@invite), who is asked to @accept or @decline");
        // Networking grade 3 (2 December 2026): the game's own Accept and Decline dialog opens too (RequestRecruitment: the fellowship's name, the leader's name, the leader's identity).
        Check(Both(() => Wire.Calls(a.Inbox).Any(c => c.Function == 0x820C002E)), "the invitation also opens the game's own Accept and Decline dialog (RequestRecruitment, 0x820C002E)");
        var recruitment = Wire.Calls(a.Inbox).Where(c => c.Function == 0x820C002E).Select(c => c.Args).FirstOrDefault();
        Check(recruitment is { Length: >= 8 } && BitConverter.ToUInt64(recruitment, recruitment.Length - 8) == idB.id,
            "...and its last argument is the leader's identity");
        a.Drain(); b.Drain();
        Say(a, "@accept");
        Check(Both(() => Wire.Calls(a.Inbox).Any(c => c.Function == 0x820C0031)), "answering in the chat closes the dialog (ExpireRecruitment, 0x820C0031)");
        Check(Both(() => HasCall(a.Inbox, Update) && HasCall(b.Inbox, Update)), "on @accept both members are sent the fellowship");
        var two = HasCall(a.Inbox, Update) ? Read(a.Inbox, Update) : [];
        Check(two.Count == 9 && two[1].Words[0] == 2 && two[1].Words.Skip(2).Where((_, i) => i % 3 == 0).ToHashSet().SetEquals(new[] { (uint)idA.id, (uint)idB.id }),
            $"the member table holds both, each pointing to its own Fellow, vitals and name ({two.Count} objects)");
        Check(two.Count == 9 && two[0].Words[3] == (uint)idB.id && two[8].Text == "Departed" && two.Where(h => h.Kind == 0xFFFF006A).Select(h => h.Text).ToHashSet().SetEquals(["Socia", "Socialb"]),
            "the fellowship names its leader (the founder) and both members by name");
        a.Drain(); b.Drain();
        Say(a, "@f hello fellows");
        Check(Both(() => Chat(a.Inbox, "[Departed] Socia: hello fellows") && Chat(b.Inbox, "[Departed] Socia: hello fellows")), "@f speaks to the fellowship");

        // Shared experience: both stand by an easy creature (@hunt), the leader kills it. At level 1 the creature can win (a
        // suite run lost Socialb to a Cutter Beetle), so the killer is raised to level 5 first.
        Say(b, $"@xp {MODAC2.Server.PlayerProgression.ForNumber(5).Experience}");
        Both(() => Wire.Chats(b.Inbox).Any(t => t.StartsWith("You reached level 5")));
        Say(b, "@hunt"); Say(a, "@hunt");
        Both(() => Wire.Chats(a.Inbox).Any(t => t.StartsWith("Hunting grounds:")) && Wire.Chats(b.Inbox).Any(t => t.StartsWith("Hunting grounds:")));
        Settle(1.5);
        var here = Wire.PositionsOf(b.Transcript, idB.id).LastOrDefault();
        var prey = b.Transcript.Select(Wire.Description).OfType<Wire.Described>().Where(d => d.Id >> 48 == 0x8140)
            .Select(d => (d.Id, d.Cell, d.X, d.Y))
            .Where(c => c.Cell >> 16 == here.Cell >> 16).OrderBy(c => MathF.Abs(c.X - here.X) + MathF.Abs(c.Y - here.Y)).Select(c => c.Id).FirstOrDefault();
        a.Drain(); b.Drain();
        b.Script(Wire.EnterCombatRequest, Wire.Identity(prey));
        var shared = false;
        var deadline = DateTime.UtcNow.AddSeconds(40);
        while (!shared && DateTime.UtcNow < deadline) { Settle(0.3); shared = Chat(a.Inbox, "You share") && Chat(b.Inbox, "Your fellowship shares the experience"); }
        Check(prey != 0 && shared, "a kill's experience is shared with the fellow nearby: \"You share N experience from Socialb's defeat of …\"");
        b.Script(Wire.LeaveCombatRequest, []); Settle(0.5);

        a.Drain(); b.Drain();
        Say(b, "@lead Socia");
        Check(Both(() => Chat(a.Inbox, "Socia now leads Departed") && HasCall(a.Inbox, Update) && Read(a.Inbox, Update)[0].Words[3] == (uint)idA.id),
            "the leader passes the lead (@lead), and the fellowship names the new leader");
        a.Drain(); b.Drain();
        Say(b, "@dismiss Socia");
        Check(Both(() => Chat(b.Inbox, "Only the fellowship's leader can dismiss")), "only the leader can dismiss");
        a.Drain(); b.Drain();
        Say(a, "@dismiss Socialb");
        Check(Both(() => HasCall(b.Inbox, Clear) && Chat(b.Inbox, "Socia dismissed you from Departed") && HasCall(a.Inbox, Update) && Read(a.Inbox, Update)[1].Words[0] == 1),
            "the leader dismisses a member: the fellowship ends for them, and the rest see one member");
        a.Drain(); b.Drain();
        Say(a, "@invite Socialb");
        Both(() => Chat(b.Inbox, "invites you to join the fellowship Departed"));
        Say(b, "@decline");
        Check(Both(() => Chat(a.Inbox, "Socialb declines to join Departed")), "an invitation can be declined, and the leader is told");
        b.Drain();
        Say(b, "@accept");
        Check(Both(() => Chat(b.Inbox, "no fellowship invitation to answer")), "there is nothing to accept once declined");
        a.Drain(); b.Drain();
        Say(a, "@invite Socialb"); Both(() => Chat(b.Inbox, "invites you")); Say(b, "@accept");
        Both(() => HasCall(b.Inbox, Update));
        a.Drain(); b.Drain();
        a.Script(0x820C0003, []);
        Check(Both(() => HasCall(a.Inbox, Clear) && HasCall(b.Inbox, Clear) && Chat(b.Inbox, "Socia disbanded Departed")),
            "the leader's disband ends the fellowship for every member");

        // Friends (0.4.47): a saved list by name, who is online, and word when a friend leaves.
        a.Drain();
        Say(a, "@friends add Nobodyatall");
        Check(Both(() => Chat(a.Inbox, "There is no character named Nobodyatall")), "a name that is not a character cannot be added");
        a.Drain(); Say(a, "@friends add socialb");
        Check(Both(() => Chat(a.Inbox, "Socialb is now on your friends list (online now)")), "a friend is added by name, any case, and shown online");
        a.Drain(); Say(a, "@friends add Socialb");
        Check(Both(() => Chat(a.Inbox, "Socialb is already on your friends list")), "a friend is listed once");
        a.Drain(); Say(a, "@friends");
        Check(Both(() => Chat(a.Inbox, "Friends and family (1): Socialb (online).")), "@friends lists them with who is online");
        a.Drain(); b.Drain(); Say(a, "@friends panel");
        Check(Both(() => Chat(a.Inbox, "The 2002 client has no native friends list")) && !HasCall(a.Inbox, Profile) && !HasCall(b.Inbox, Profile),
            "the legacy panel command directs the player to Messenger without replacing Allegiance");

        // Friends and family reaching each other (0.4.70): telepathy and meeting, only between two who each have the other listed.
        a.Drain(); Say(a, "@telepathy Socialb hello there");
        Check(Both(() => Chat(a.Inbox, "must each have the other on your friends or family list")) && !Chat(b.Inbox, "hello there"),
            "telepathy does not reach someone who has not listed you");
        b.Drain(); Say(b, "@family add socia");
        Check(Both(() => Chat(b.Inbox, "Socia is now on your family list") && Chat(b.Inbox, "You have each other")), "@family adds a character as family, and says when you have each other");
        a.Drain(); b.Drain(); Say(a, "@telepathy Socialb hello there");
        Check(Both(() => Chat(b.Inbox, "[Telepathy] Socia (family) speaks in your mind: hello there") && Chat(a.Inbox, "[Telepathy] to Socialb: hello there")),
            "telepathy reaches someone who has you too, marked as they marked you (family)");
        a.Drain(); b.Drain(); Say(b, "@telepathy Socia and back");
        Check(Both(() => Chat(a.Inbox, "[Telepathy] Socialb (friend) speaks in your mind: and back")), "and back the other way");
        b.Drain(); Say(b, "@family");
        Check(Both(() => Chat(b.Inbox, "Family (1): Socia (online)")), "@family lists the family");
        // Creatures hunt on sight (0.4.53) and a meeting is refused in a fight: both calmed first (a development aid).
        Say(a, "@calm 120"); Say(b, "@calm 120"); Settle(0.5);
        a.Drain(); b.Drain(); Say(b, "@meet Socia");
        Check(Both(() => Chat(a.Inbox, "Socialb (friend) wishes to meet you") && Chat(b.Inbox, "You ask Socia to meet")),
            $"a meeting is asked by telepathy (Socialb was told: {string.Join(" / ", Wire.Chats(b.Inbox).TakeLast(2))})");
        a.Drain(); b.Drain(); Say(a, "@meet accept");
        Check(Both(() => Chat(b.Inbox, "Socia draws you to their side") && Chat(a.Inbox, "You draw Socialb to your side")), "accepting brings the asker to your side");
        a.Drain(); Say(a, "@meet accept");
        Check(Both(() => Chat(a.Inbox, "Nobody is asking to meet you now")), "a meeting is accepted once");
        b.Drain(); Say(b, "@family remove Socia");
        Check(Both(() => Chat(b.Inbox, "no longer marked as family")), "@family remove keeps them a friend");
        a.Drain(); b.LeaveWorld();
        Check(Both(() => Chat(a.Inbox, "Your friend Socialb has gone offline.")), "a friend leaving the world is announced");
        a.Drain(); Say(a, "@friends");
        Check(Both(() => Chat(a.Inbox, "Friends and family (1): Socialb (offline).")), "the list then shows the friend offline");
        a.Drain(); Say(a, "@friends remove SOCIALB");
        Check(Both(() => Chat(a.Inbox, "Socialb is no longer on your friends list")), "a friend can be removed");
        a.LeaveWorld(); Settle(0.4);
        a.DeleteCharacter(idA); b.DeleteCharacter(idB); Settle(0.5);
        a.Logoff(); b.Logoff();
        ScriptLibrary.Audit(a.Transcript.Concat(b.Transcript), gameDirectory, Check);
        Console.WriteLine(failures == 0 ? "ALL SOCIAL CHECKS PASSED" : $"{failures} FAILED");
        return failures;
    }
}
