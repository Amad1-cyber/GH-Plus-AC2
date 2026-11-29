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
        if (count is 0 or > 32) throw new InvalidDataException("Graph size.");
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
        Check(Chat(m, "not available") && !HasCall(m, Profile), "an invalid identity cannot query a profile");
        m = QueryTarget(0x81400000DEADBEEF);
        Check(Chat(m, "not available") && !HasCall(m, Profile), "an unknown identity does not receive a fabricated profile");
        m = Ask(a, Query, Wire.Identity(idA.id).Concat(new byte[4]).ToArray(), x => Wire.Chats(x).Any());
        Check(Chat(m, "could not be read") && !HasCall(m, Profile), "an allegiance query with trailing data is refused");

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
        Check(group[3].Kind == 0x01EF0000 && group[3].Words.SequenceEqual(new uint[] { 100, 100, 100, 100 }) &&
              group[3].Tags.All(tag => tag == 2), "the 2002 FellowVitals has four words rather than the later client's seven");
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
        a.Drain(); b.Drain();
        Say(a, "@accept");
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
        var prey = b.Transcript.Where(x => x.Length > 80 && BitConverter.ToUInt32(x, 0) == Wire.CreateObject && BitConverter.ToUInt64(x, 4) >> 48 == 0x8140)
            .Select(x => (Id: BitConverter.ToUInt64(x, 4), Cell: BitConverter.ToUInt32(x, 32), X: BitConverter.ToSingle(x, 36), Y: BitConverter.ToSingle(x, 40)))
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
        Check(Both(() => Chat(a.Inbox, "Friends (1): Socialb (online).")), "@friends lists them with who is online");
        a.Drain(); b.LeaveWorld();
        Check(Both(() => Chat(a.Inbox, "Your friend Socialb has gone offline.")), "a friend leaving the world is announced");
        a.Drain(); Say(a, "@friends");
        Check(Both(() => Chat(a.Inbox, "Friends (1): Socialb (offline).")), "the list then shows the friend offline");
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
