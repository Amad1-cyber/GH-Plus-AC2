using AC2RE.Definitions;

namespace GameplayReplay;

/// <summary>Builders for what the 2002 client sends, and readers for what the server answers.</summary>
internal static partial class Wire
{
    // Messages
    public const uint CreateObject = 0x10058, DestroyObject = 0x100C2, Vitals = 0x10069, ObjectStat = 0x1006A,
        Experience = 0x100D4, CombatMode = 0x10082, PrivateCall = 0x10066;

    // Scripted calls the server makes (0x10066) and the client makes (0x10053)
    public const uint ChatCall = 0x82050011, SelectionCall = 0x8212002C, OpenedLootCall = 0x820E005D,
        ClosedLootCall = 0x820E0060, InitializeCall = 0x82120027, CombatFlagCall = 0x8204001B;

    public const uint SelectRequest = 0x82120016, EnterCombatRequest = 0x82040008, LeaveCombatRequest = 0x82040010,
        UseRequest = 0x82160016, OpenLootRequest = 0x820E000C, CloseLootRequest = 0x820E0047,
        TakeAllRequest = 0x820E0068, ResurrectRequest = 0x8207000E;

    public readonly record struct Call(uint Function, byte[] Args);
    public readonly record struct Selection(ulong Id, uint Health, uint Maximum);
    public readonly record struct OpenedLoot(uint Status, List<ulong> Packs, List<ulong> Items, ulong Container);

    private static uint U32(byte[] b, int at) => BitConverter.ToUInt32(b, at);
    private static ulong U64(byte[] b, int at) => BitConverter.ToUInt64(b, at);

    public const uint SayRequest = 0x82050006, TellRequest = 0x82050002, AttackAnimation = 0x100A8, PositionReport = 0x10086;
    public const uint ExamineRequestFunction = 0x820A0007, ExamineProfileCall = 0x820A0009;

    private static uint _requestIds = 0x3BD7;

    /// <summary>
    /// The examine request as the 2002 game sends it, byte for byte as captured from build 6330: a native-object graph
    /// holding [kind][object id], or just [0] to clear the panel. The graph's own id counts up with each request.
    /// <paramref name="legacy"/> puts an admin word after the kind (later clients), and <paramref name="extended"/> adds
    /// the tab word the newest clients end with.
    /// </summary>
    public static byte[] ExamineRequest(ulong target, bool extended = false, bool clear = false, bool legacy = false, uint? graphId = null)
    {
        var m = new MemoryStream();
        using (var w = new BinaryWriter(m))
        {
            foreach (var v in new uint[] { 5, 1, graphId ?? _requestIds++, 0x44000100, 0, 0xFFFF009A }) w.Write(v);
            if (clear) { w.Write(0u); if (legacy) w.Write(0u); }
            else
            {
                w.Write(0x40000002u);
                if (legacy) w.Write(0u);
                w.Write((uint)target); w.Write((uint)(target >> 32));
                if (extended) w.Write(0x203u);
            }
            w.Write(0u);
        }
        return m.ToArray();
    }

    /// <summary>The first examine request the real game sent in a recorded session: the starter bow, item 0x8180000000000102.</summary>
    public static readonly byte[] RecordedExamineOfItem = Convert.FromHexString(
        "0500000001000000D73B000000010044000000009A00FFFF02000040020100000000808100000000");

    /// <summary>The 32-byte request the real game sent next: clear the panel.</summary>
    public static readonly byte[] RecordedExamineClear = Convert.FromHexString(
        "0500000001000000E83B000000010044000000009A00FFFF0000000000000000");

    /// <summary>The request's own words inside <see cref="ExamineRequest"/>: what the reply must echo.</summary>
    public static byte[] ExamineNative(byte[] request) => request[24..^4];

    /// <summary>A read profile: the echoed request, whether it ends with the tab word, the text rows (name first) and each text
    /// row's appearance word (the 2002 client reads it as its colour, alpha red green blue).</summary>
    public readonly record struct ExamineProfile(byte[] Echo, bool Extended, int Nodes, List<string?> Texts, bool WellFormed, bool OrdersIncrease = false,
        List<uint>? Colours = null);

    /// <summary>The profiles in <paramref name="messages"/>; <paramref name="echoBytes"/> is the length of the request words each one echoes (12 for the 2002 layout).</summary>
    public static IEnumerable<ExamineProfile> ExamineProfiles(IEnumerable<byte[]> messages, int echoBytes = 12)
    {
        foreach (var call in Calls(messages).Where(c => c.Function == ExamineProfileCall))
        {
            var a = call.Args;
            if (a.Length < 24 + echoBytes + 8 || U32(a, 0) != 5 || U32(a, 4) != 1 || U32(a, 12) != 0x44000100 || U32(a, 20) != 0xFFFF0099)
            {
                yield return new ExamineProfile([], false, 0, [], false);
                continue;
            }
            var echo = a[24..(24 + echoBytes)];
            var extended = false;
            var at = 24 + echo.Length;
            var nodes = (int)U32(a, at); at += 4;
            var texts = new List<string?>();
            var colours = new List<uint>();
            var good = nodes is > 0 and < 64;
            var lastOrder = 0u; var increasing = true;
            for (var i = 0; i < nodes && good; i++)
            {
                if (at + 12 > a.Length) { good = false; break; }
                // The 2002 client's node reader (ac2client.exe 0x59B720): every node is type, order and appearance, then its value.
                var type = U32(a, at); var order = U32(a, at + 4); var appearance = U32(a, at + 8); at += 12;
                if (order <= lastOrder) increasing = false;
                lastOrder = order;
                if (type == 0x40000004)
                {
                    using var reader = new AC2Reader(new MemoryStream(a[at..]));
                    texts.Add(new AC2RE.Definitions.StringInfo(reader).literalValue);
                    colours.Add(appearance);
                    at += (int)reader.BaseStream.Position;
                }
                else if (type != 0x40000006) good = false; // a break has no value after its appearance word
            }
            if (good && at + 8 <= a.Length && U32(a, at) == 0x203) { extended = true; at += 4; }
            good = good && at + 4 == a.Length && U32(a, at) == 0;
            yield return new ExamineProfile(echo, extended, nodes, texts, good, increasing, colours);
        }
    }

    private static (uint Flags, uint Entity, AC2RE.Definitions.StringInfo Name, uint Icon) ReadItemPacket(byte[] createObject)
    {
        using var reader = new AC2Reader(new MemoryStream(createObject));
        reader.ReadUInt32();
        reader.ReadUInt64();
        new VisualDesc(reader);
        var held = reader.ReadUInt32() != 0;
        reader.ReadUInt16();
        reader.ReadUInt16();
        if (held) reader.ReadBytes(36);
        reader.ReadUInt64();
        var flags = reader.ReadUInt32();
        var entity = reader.ReadUInt32();
        var name = new AC2RE.Definitions.StringInfo(reader);
        var icon = (flags & 0x10) != 0 ? reader.ReadUInt32() : 0u;
        return (flags, entity, name, icon);
    }

    /// <summary>The name an item object is created with, reading past any variable-length VisualDesc or held block.</summary>
    public static AC2RE.Definitions.StringInfo ItemName(byte[] createObject) => ReadItemPacket(createObject).Name;

    /// <summary>
    /// The weenie description's flags, entity and icon in an item's CreateObject (the entity follows the flags; the name
    /// follows the entity; the icon, when flag 0x10 is set, follows the name).
    /// </summary>
    public static (uint Flags, uint Entity, uint Icon) ItemWeenie(byte[] createObject)
    {
        var (flags, entity, _, icon) = ReadItemPacket(createObject);
        return (flags, entity, icon);
    }

    public static byte[] Identity(ulong id) => ReplayClient.Words(2, (uint)id, (uint)(id >> 32));

    /// <summary>A literal text argument, as chat requests carry it.</summary>
    public static byte[] Text(string text)
    {
        var m = new MemoryStream();
        using (var w = new AC2Writer(m))
        {
            foreach (var word in new uint[] { 5, 1, 1, 0x44000100, 0, 0xFFFF006A }) w.Write(word);
            new AC2RE.Definitions.StringInfo(text).write(w);
            w.Write(0u);
        }
        return m.ToArray();
    }

    public static byte[] Tell(string message, string recipient) => Text(message).Concat(Text(recipient)).ToArray();

    // ---- skills ----------------------------------------------------------------------------------

    public const uint SkillBookCall = 0x8214000E, TrainRequest = 0x82140002, UntrainRequest = 0x82140007,
        RaiseRequest = 0x8214000C, CancelUntrainRequest = 0x82140001, UseSkillRequest = 0x8204000B;

    /// <summary>
    /// The 6330 client's WM_Skill handlers (1.0.4 build 216): 0x8214000D UpdateInfo takes one SkillInfo and redraws that
    /// skill's row in the Skills window; 0x82140014 RemoveInfo takes a skill id off it; 0x82140011 UpdateRepository takes
    /// only a repository header (it keeps the client's old skill table), so a SkillInfo must never be sent there.
    /// </summary>
    public const uint SkillInfoCall = 0x8214000D, SkillRemoveCall = 0x82140014, SkillRepositoryHeaderCall = 0x82140011;

    /// <summary>One skill's SkillInfo as UpdateInfo sends it: the skill, its allocated XP (field 2), flags and last-used time.</summary>
    public readonly record struct SkillInfoUpdate(uint Skill, uint AllocatedXp, uint Flags, double LastUsed);

    public static IEnumerable<SkillInfoUpdate> SkillInfos(IEnumerable<byte[]> messages) =>
        Calls(messages).Where(c => c.Function == SkillInfoCall && c.Args.Length >= 68)
            .Select(c => new SkillInfoUpdate(U32(c.Args, 64), U32(c.Args, 36), U32(c.Args, 40), BitConverter.ToDouble(c.Args, 28)));

    /// <summary>The skills RemoveInfo took off the Skills window.</summary>
    public static IEnumerable<uint> SkillRemovals(IEnumerable<byte[]> messages) =>
        Calls(messages).Where(c => c.Function == SkillRemoveCall && c.Args.Length >= 8 && U32(c.Args, 0) == 1).Select(c => U32(c.Args, 4));

    /// <summary>A scripted integer argument.</summary>
    public static byte[] Integer(uint value) => ReplayClient.Words(1, value);

    /// <summary>Use a skill: a request number, the skill and the target.</summary>
    public static byte[] UseSkill(uint request, uint skill, ulong target) => Integer(request).Concat(Integer(skill)).Concat(Identity(target)).ToArray();

    /// <summary>The skill repository the server sends: skill credits, the skill being untrained and what is left to earn, and the ranks.</summary>
    public readonly record struct SkillBook(uint Credits, uint UntrainingXp, uint UntrainingSkill, Dictionary<uint, uint> Ranks, bool WellFormed)
    { public Dictionary<uint, uint> AllocatedExperience { get; init; } = new(); }
    public static Func<uint, uint, uint> RankFromAllocatedExperience { get; set; } = (_, _) => 1;

    /// <summary>
    /// Every skill repository the server sent, in order: the ones in the skills call itself, and the one inside the
    /// inventory initialisation call (which is how the game receives it on entering the world).
    /// </summary>
    public static IEnumerable<SkillBook> SkillBooks(IEnumerable<byte[]> messages)
    {
        foreach (var call in Calls(messages))
        {
            if (call.Function == SkillBookCall) yield return ReadSkillBook(call.Args, 0, exact: true);
            else if (call.Function == InitializeCall)
            {
                // The repository is the first object of a graph: [5][n][1..n][0x44000100][0][0x02330000][5].
                var a = call.Args;
                for (var at = 0; at + 24 <= a.Length; at += 4)
                {
                    if (U32(a, at) != 0x44000100 || U32(a, at + 4) != 0 || U32(a, at + 8) != 0x02330000 || U32(a, at + 12) != 5) continue;
                    var objects = (int)U32(a, at - 4);
                    var start = at - 8 - 4 * objects;
                    if (objects >= 2 && start >= 0 && U32(a, start) == 5 && U32(a, start + 4) == objects)
                        yield return ReadSkillBook(a, start, exact: false);
                    break;
                }
            }
        }
    }

    private static SkillBook ReadSkillBook(byte[] a, int start, bool exact)
    {
        var bad = new SkillBook(0, 0, 0, [], false);
        try
        {
            var at = start;
            uint Word() { var v = U32(a, at); at += 4; return v; }
            void Align() { at = (at + 3) & ~3; }
            if (Word() != 5) return bad;
            var count = (int)Word();
            if (count < 2 || count > 2000) return bad;
            at += 4 * count; // the object ids
            // the repository
            if (Word() != 0x44000100 || Word() != 0 || Word() != 0x02330000 || Word() != 5) return bad;
            var repository = Enumerable.Range(0, 5).Select(_ => Word()).ToArray();
            at += 5; Align();
            // the table of skills
            if (Word() != 0x44000100 || Word() != 0 || Word() != 0xFFFF0011) return bad;
            var entries = (int)(Word() & 0xFFFFFF);
            var table = new List<(uint Skill, uint Object)>();
            for (var i = 0; i < entries; i++) table.Add((Word(), Word()));
            if (Word() != 0) return bad;
            Align();
            var ranks = new Dictionary<uint, uint>();
            var allocated = new Dictionary<uint, uint>();
            for (var i = 0; i < count - 2; i++)
            {
                if (Word() != 0x44000100 || Word() != 0 || Word() != 0x02310000 || Word() != 10) return bad;
                var fields = Enumerable.Range(0, 10).Select(_ => Word()).ToArray();
                at += 10; Align();
                allocated[fields[9]] = fields[2];
                ranks[fields[9]] = RankFromAllocatedExperience(fields[9], fields[2]);
            }
            var listed = table.Select(t => t.Skill).Order().SequenceEqual(ranks.Keys.Order());
            return new SkillBook(repository[0], repository[1], repository[2], ranks, listed && (!exact || at == a.Length)) { AllocatedExperience = allocated };
        }
        catch (Exception) { return bad; }
    }

    /// <summary>Position reports (0x10086) about one character, as other players are sent them.</summary>
    public static IEnumerable<(uint Cell, float X, float Y, float Z)> PositionsOf(IEnumerable<byte[]> messages, ulong id) =>
        messages.Where(p => p.Length >= 56 && U32(p, 0) == PositionReport && U64(p, 4) == id)
            .Select(p => (U32(p, 24), BitConverter.ToSingle(p, 28), BitConverter.ToSingle(p, 32), BitConverter.ToSingle(p, 36)));

    /// <summary>
    /// The position stamps of an object's position reports (0x10086: the position pack's first stamp, at byte 48 of a 56-byte
    /// message), with each message's length. The game applies a position only when its stamp is newer than the last.
    /// </summary>
    public static IEnumerable<(int Length, ushort Stamp)> PositionStampsOf(IEnumerable<byte[]> messages, ulong id) =>
        messages.Where(p => p.Length >= 56 && U32(p, 0) == PositionReport && U64(p, 4) == id).Select(p => (p.Length, BitConverter.ToUInt16(p, 48)));

    /// <summary>
    /// The pack flags and jump velocity of an object's position reports (0x10086; the flag word at byte 44 of the message: JUMP 0x2, CONTACT 0x4; a jump's velocity, three floats, after the
    /// stamps at byte 54 of a 68-byte message), in the order they were told.
    /// </summary>
    public static IEnumerable<(uint Flags, (float X, float Y, float Z)? Jump)> PositionFlagsOf(IEnumerable<byte[]> messages, ulong id) =>
        messages.Where(p => p.Length >= 56 && U32(p, 0) == PositionReport && U64(p, 4) == id)
            .Select(p => (U32(p, 44), (U32(p, 44) & 2) != 0 && p.Length >= 66 ? ((float X, float Y, float Z)?)(BitConverter.ToSingle(p, 54), BitConverter.ToSingle(p, 58), BitConverter.ToSingle(p, 62)) : null));

    /// <summary>The modes an object was put in (0x10082: id, instance, stamp, mode), e.g. a creature's fighting stance 0x41000012.</summary>
    public static IEnumerable<uint> ModesOf(IEnumerable<byte[]> messages, ulong id) =>
        messages.Where(p => p.Length >= 20 && U32(p, 0) == CombatMode && U64(p, 4) == id).Select(p => U32(p, 16));

    /// <summary>The behaviours an object played (0x1007F: id, instance, stamp, flags, behaviour), e.g. Melee_Taunt1 0x41000102.</summary>
    public static IEnumerable<uint> BehaviorsOf(IEnumerable<byte[]> messages, ulong id) =>
        messages.Where(p => p.Length >= 24 && U32(p, 0) == 0x1007F && U64(p, 4) == id).Select(p => U32(p, 20));

    // ---- what the server sends -----------------------------------------------------------------

    public static IEnumerable<Call> Calls(IEnumerable<byte[]> messages)
    {
        foreach (var p in messages)
        {
            if (p.Length < 12 || U32(p, 0) != PrivateCall) continue;
            var size = (int)U32(p, 8);
            if (size < 0 || 12 + size > p.Length) continue;
            yield return new Call(U32(p, 4), p[12..(12 + size)]);
        }
    }

    /// <summary>The texts of the game's own message windows (DisplayMessage 0x82120024: the topmost integer, then the text; build 200).</summary>
    public static IEnumerable<string> MessageWindows(IEnumerable<byte[]> messages)
    {
        foreach (var call in Calls(messages))
        {
            if (call.Function != 0x82120024) continue;
            string? text = null;
            try
            {
                using var r = new AC2Reader(new MemoryStream(call.Args));
                r.ReadBytes(8 + 24); // the topmost flag (tag 1, value), then the object-graph header that wraps the string
                text = new AC2RE.Definitions.StringInfo(r).literalValue;
            }
            catch (Exception ex) when (ex is EndOfStreamException or InvalidDataException or ArgumentException) { }
            if (text is not null) yield return text;
        }
    }

    public static IEnumerable<string> Chats(IEnumerable<byte[]> messages)
    {
        foreach (var call in Calls(messages))
        {
            if (call.Function != ChatCall) continue;
            string? text = null;
            try
            {
                using var r = new AC2Reader(new MemoryStream(call.Args));
                r.ReadBytes(24); // the object-graph header that wraps the string
                text = new AC2RE.Definitions.StringInfo(r).literalValue;
                // Each line ends with a line break for the game's chat window (0.4.33); the checks read the line itself.
                if (text is not null && text.EndsWith('\n')) text = text[..^1];
            }
            catch (Exception) { }
            if (text is not null) yield return text;
        }
    }

    public static IEnumerable<(uint Key, uint Value)> VitalValues(IEnumerable<byte[]> messages) =>
        messages.Where(p => p.Length >= 12 && U32(p, 0) == Vitals).Select(p => (U32(p, 4), U32(p, 8)));

    public static IEnumerable<(uint Key, ulong Value)> ExperienceValues(IEnumerable<byte[]> messages) =>
        messages.Where(p => p.Length >= 16 && U32(p, 0) == Experience).Select(p => (U32(p, 4), U64(p, 8)));

    /// <summary>Stat updates for one object, e.g. a creature's health (stat 0x102).</summary>
    public static IEnumerable<uint> ObjectStatValues(IEnumerable<byte[]> messages, ulong id, uint key) =>
        messages.Where(p => p.Length >= 24 && U32(p, 0) == ObjectStat && U64(p, 4) == id && U32(p, 16) == key).Select(p => U32(p, 20));

    public static IEnumerable<Selection> Selections(IEnumerable<byte[]> messages) =>
        Calls(messages).Where(c => c.Function == SelectionCall && c.Args.Length >= 68)
            .Select(c => new Selection(U64(c.Args, 60), U32(c.Args, 28), U32(c.Args, 36)));

    /// <summary>Ids of created objects in one id namespace, e.g. 0x8191 for corpse items, 0x8180 for the backpack.</summary>
    public static IEnumerable<ulong> CreatedIds(IEnumerable<byte[]> messages, uint namespacePrefix) =>
        messages.Where(p => p.Length >= 12 && U32(p, 0) == CreateObject && U64(p, 4) >> 48 == namespacePrefix).Select(p => U64(p, 4));

    public static IEnumerable<ulong> DestroyedIds(IEnumerable<byte[]> messages) =>
        messages.Where(p => p.Length >= 12 && U32(p, 0) == DestroyObject).Select(p => U64(p, 4));

    /// <summary>
    /// The loot window call, read strictly as the 2002 game's handler (WM_Inventory 0x5D, CInventorySystem fn 0xF) takes it:
    /// four arguments and nothing else. [1][status]; the packs list; the items list; [2][container]. Each list is a
    /// one-object graph of the native id list 0x3B, [5][1][1][0x44000100][0][0xFFFF003B][count][count ids][0], the closing 0
    /// being the field count every native payload ends with (Pyrealium's retail captures, and the server's own Initialize).
    /// Returns null and says which word is wrong when the layout is anything else: one stray word is enough for the game
    /// to drop the reply, and then the loot window never opens.
    /// </summary>
    public static OpenedLoot? TryReadOpenedLoot(byte[] args, out string problem)
    {
        var at = 0;
        var wrong = "";
        bool Next(out uint value, string what)
        {
            value = 0;
            if (wrong.Length > 0) return false;
            if (at + 4 > args.Length) { wrong = $"the call ends at byte {at}, before {what}"; return false; }
            value = U32(args, at); at += 4; return true;
        }
        bool Expect(uint word, string what)
        {
            var start = at;
            if (!Next(out var value, what)) return false;
            if (value == word) return true;
            wrong = $"{what} is 0x{value:X} at byte {start}, not 0x{word:X}"; return false;
        }
        List<ulong> List(string name)
        {
            var ids = new List<ulong>();
            var header = new uint[] { 5, 1, 1, 0x44000100, 0, 0xFFFF003B };
            for (var i = 0; i < header.Length; i++) if (!Expect(header[i], $"word {i} of the {name} list's header")) return ids;
            if (!Next(out var count, $"the {name} count")) return ids;
            if (count > 32) { wrong = $"the {name} list claims {count} entries (at most 32)"; return ids; }
            for (var i = 0; i < count; i++)
            {
                if (!Next(out var low, $"{name} id {i}") || !Next(out var high, $"{name} id {i}")) return ids;
                ids.Add(low | (ulong)high << 32);
            }
            Expect(0, $"the {name} list's field count");
            return ids;
        }
        Expect(1, "the status argument's type");
        Next(out var status, "the status");
        var packs = List("packs");
        var items = List("items");
        Expect(2, "the container argument's type");
        Next(out var containerLow, "the container"); Next(out var containerHigh, "the container");
        if (wrong.Length == 0 && at != args.Length) wrong = $"{args.Length - at} byte(s) left over after the container (byte {at} of {args.Length})";
        problem = wrong;
        return wrong.Length > 0 ? null : new OpenedLoot(status, packs, items, containerLow | (ulong)containerHigh << 32);
    }

    public static OpenedLoot ReadOpenedLoot(byte[] args) =>
        TryReadOpenedLoot(args, out var problem) ?? throw new InvalidDataException("The loot window call is not in the 2002 layout: " + problem);

    public static ulong ClosedLootContainer(byte[] args) => U64(args, 12);

    // ---- what the client sends -----------------------------------------------------------------

    /// <summary>The 20-field "use object" graph; only the item and player fields matter to the server.</summary>
    public static byte[] UseObject(ulong item, ulong player)
    {
        var f = new uint[20];
        f[2] = (uint)item; f[3] = (uint)(item >> 32); f[6] = (uint)player; f[7] = (uint)(player >> 32);
        var m = new MemoryStream();
        using var w = new BinaryWriter(m);
        foreach (var v in new uint[] { 5, 1, 1, 0x44000100, 0, 0x02450000, 20 }) w.Write(v);
        foreach (var v in f) w.Write(v);
        w.Write(new byte[] { 1, 1, 0x84, 0xCD, 2, 2, 0x84, 0xCD, 3, 0x82, 0xCD, 2, 0x82, 0xCD, 2, 1, 2, 2, 2, 2 });
        w.Flush();
        return m.ToArray();
    }

    // ---- equipment and travel ------------------------------------------------------------------

    public const uint EquipRequest = 0x820E004F, UnequipRequest = 0x820E0015, EquipReply = 0x820E0051, UnequipReply = 0x820E0056,
        UsedCall = 0x82160021, DeathStateMessage = 0x1006B;

    /// <summary>The error word the server writes into an equip/unequip reply on refusal (the descriptor's error field is 0 on success).</summary>
    public const uint EquipRefused = 1032;

    /// <summary>
    /// The first equip request the real 2002 game sent in a recorded session (server.log, 2026-11-27): put item
    /// 0x8180000000000103 of character 0x2000000000000001 in the main hand (slot 0x40) from pack position 0. 172 bytes: a
    /// two-object graph of an 18-word InvEquipDesc and a 6-word profile. Everything before this was built from a later
    /// client's 19/7-word layout, which the real game never sends.
    /// </summary>
    public static readonly byte[] RecordedEquipRequest = Convert.FromHexString(
        "05000000020000001B2E00001C2E000000010044000000000000F60112000000000000001C2E00000100000003010000000080810000000040000000010000000000002001000000000000209E00000000000000000000004000000000000000000000000000000002010284CD020484CD84CD0202020482CD04000000010044000000000000F501060000000000000000000000000000000000000000000000000000000202020202020000");

    /// <summary>
    /// An equip or unequip request in the real 2002 layout (see <see cref="RecordedEquipRequest"/>): a two-object graph, the
    /// 18-word descriptor (item words 3-4, slot word 6, owner words 7-8 and 9-10, state word 11, slot again in word 14) and a
    /// 6-word profile of zeros. The pack position is word 17 when equipping and word 5 when unequipping. With
    /// <paramref name="graphId"/> 0x2E1B, the recorded game's own counter, equipping that item reproduces the recording byte for byte.
    /// </summary>
    public static byte[] EquipmentRequest(bool equip, ulong owner, ulong item, uint slot, uint bagIndex, uint graphId = 1)
    {
        var m = new MemoryStream();
        using var w = new BinaryWriter(m);
        foreach (var v in new uint[] { 5, 2, graphId, graphId + 1 }) w.Write(v);
        void Object(uint package, uint[] values, byte[] tags)
        {
            foreach (var v in new uint[] { 0x44000100, 0, package, (uint)values.Length }) w.Write(v);
            foreach (var v in values) w.Write(v);
            w.Write(tags);
            while (m.Position % 4 != 0) w.Write((byte)0);
        }
        var f = new uint[18]; var t = new byte[] { 2, 1, 2, 0x84, 0xCD, 2, 4, 0x84, 0xCD, 0x84, 0xCD, 2, 2, 2, 4, 0x82, 0xCD, 4 };
        f[1] = graphId + 1; f[2] = 1; // word 1 refers to the second object of the graph
        f[3] = (uint)item; f[4] = (uint)(item >> 32);
        f[6] = slot;
        f[7] = (uint)owner; f[8] = (uint)(owner >> 32); f[9] = (uint)owner; f[10] = (uint)(owner >> 32);
        f[11] = equip ? 0x9Eu : (slot == 0x40 ? 0xCEu : 0x8Eu);
        f[14] = slot;
        if (equip) f[17] = bagIndex; else { f[5] = bagIndex; if (bagIndex != 0) t[5] = 4; }
        Object(0x01F60000, f, t);
        Object(0x01F50000, new uint[6], Enumerable.Repeat((byte)2, 6).ToArray());
        return m.ToArray();
    }

    /// <summary>Equip/unequip replies in order: which call answered and the error word (descriptor word 12) it carries (0 means it worked).</summary>
    public static IEnumerable<(uint Function, uint Error, byte[] Args)> EquipmentReplies(IEnumerable<byte[]> messages) =>
        Calls(messages).Where(c => (c.Function == EquipReply || c.Function == UnequipReply) && c.Args.Length >= 84)
            .Select(c => (c.Function, U32(c.Args, 32 + 4 * 12), c.Args));

    /// <summary>An equip (0x820E0051) or unequip (0x820E0056) acknowledgement read field by field. <see cref="PackPosition"/> is
    /// word 5 (where the game's own unequip request names the destination), <see cref="PackSlot"/> word 17: the position the
    /// 2002 game's scripts use, for an unequip the one it inserts the item at and for an equip the one it expects to take
    /// the item out of.</summary>
    public readonly record struct EquipAck(uint Function, ulong Item, ulong Owner, uint Slot, uint OtherHands, uint State, uint Error,
        uint PackPosition, bool ProfileEmpty, bool WellFormed, uint PackSlot = 0);

    /// <summary>
    /// The acknowledgements in <paramref name="messages"/>: a 172-byte two-object graph in the real 2002 layout, the action
    /// descriptor (18 typed words, package 0x1F6) and the item profile (6 words, package 0x1F5). The hands other than the
    /// item's own that stay occupied are the slots-taken word (13) without the item's slot.
    /// </summary>
    public static IEnumerable<EquipAck> EquipAcks(IEnumerable<byte[]> messages)
    {
        foreach (var call in Calls(messages).Where(c => c.Function == EquipReply || c.Function == UnequipReply))
        {
            var a = call.Args;
            var good = a.Length == 172 && U32(a, 0) == 5 && U32(a, 4) == 2 && U32(a, 16) == 0x44000100 && U32(a, 24) == 0x01F60000 && U32(a, 28) == 18 &&
                       U32(a, 124) == 0x44000100 && U32(a, 132) == 0x01F50000 && U32(a, 136) == 6;
            if (!good) { yield return default; continue; }
            uint F(int i) => U32(a, 32 + 4 * i);
            var profileEmpty = Enumerable.Range(0, 6).All(i => U32(a, 140 + 4 * i) == 0);
            yield return new EquipAck(call.Function, F(3) | ((ulong)F(4) << 32), F(7) | ((ulong)F(8) << 32), F(6), F(13) & ~F(6), F(11), F(12), F(5),
                profileEmpty, true, F(17));
        }
    }

    /// <summary>
    /// Runs equip acknowledgements through the 2002 game's own pack list the way its scripts keep it, and returns what went
    /// wrong, or null. An unequip (UnEquipItem_Done, CInventorySystem fn 0x14) inserts the item at word 17
    /// (InventorySystem fn 0x1F AddToContents, appending when that is past the end); an equip (EquipItem_Done, fn 0xC) takes
    /// the item out where it finds it (fn 0x26 RemoveFromContents, error 1038 when it is not there) and refuses the equip
    /// when that is not word 17 ("Client and server contents lists out of synch", error 1050). A refusal changes nothing.
    /// </summary>
    public static string? ApplyToPack(List<ulong> pack, IEnumerable<EquipAck> acks)
    {
        foreach (var ack in acks)
        {
            if (!ack.WellFormed) return "an acknowledgement is not in the 2002 layout";
            if (ack.Error != 0) continue;
            if (ack.Function == UnequipReply)
            {
                if (pack.Contains(ack.Item)) return $"item 0x{ack.Item:X16} is unequipped into the pack, where the game already has it";
                if (ack.PackSlot >= pack.Count) pack.Add(ack.Item); else pack.Insert((int)ack.PackSlot, ack.Item);
            }
            else
            {
                var found = pack.IndexOf(ack.Item);
                if (found < 0) return $"item 0x{ack.Item:X16} is equipped, but the game's pack list does not have it (error 1038)";
                if (found != ack.PackSlot) return $"item 0x{ack.Item:X16} is equipped from pack position {ack.PackSlot}, but the game finds it at {found} (out of synch, error 1050)";
                pack.RemoveAt(found);
            }
        }
        return null;
    }

    // ---- the body's look ---------------------------------------------------------------------------------------

    public const uint UpdateVisualDesc = 0x1009F;

    /// <summary>A VisualDesc's appearance records: record, then key (0x10 worn, 0x2 colour, ...) and value.</summary>
    public static Dictionary<uint, Dictionary<uint, float>> AppearanceRecords(VisualDesc desc) =>
        desc.globalAppearanceModifiers?.appearanceInfos?.ToDictionary(p => p.Key.id, p => p.Value.ToDictionary(v => (uint)v.Key, v => v.Value)) ?? new();

    /// <summary>The body updates (0x1009F) for object <paramref name="id"/>, in order: its lifetime and visual stamps and
    /// the appearance records of the VisualDesc that follows them. A VisualDesc that does not read whole is left out.</summary>
    public static List<(ushort Instance, ushort Stamp, Dictionary<uint, Dictionary<uint, float>> Records)> BodyUpdates(IEnumerable<byte[]> messages, ulong id)
    {
        var updates = new List<(ushort, ushort, Dictionary<uint, Dictionary<uint, float>>)>();
        foreach (var p in messages.Where(p => p.Length > 16 && U32(p, 0) == UpdateVisualDesc && U64(p, 4) == id))
            try
            {
                using var stream = new MemoryStream(p, 16, p.Length - 16);
                using var r = new AC2Reader(stream);
                var desc = new VisualDesc(r);
                if (stream.Position == stream.Length) updates.Add((BitConverter.ToUInt16(p, 12), BitConverter.ToUInt16(p, 14), AppearanceRecords(desc)));
            }
            catch (Exception) { }
        return updates;
    }

    /// <summary>The appearance records of the last avatar object (CreateObject) sent for <paramref name="id"/>, or null.</summary>
    public static Dictionary<uint, Dictionary<uint, float>>? AvatarRecords(IEnumerable<byte[]> messages, ulong id)
    {
        var p = messages.LastOrDefault(m => m.Length > 12 && U32(m, 0) == CreateObject && U64(m, 4) == id);
        if (p is null) return null;
        using var r = new AC2Reader(new MemoryStream(p, 12, p.Length - 12));
        return AppearanceRecords(new VisualDesc(r));
    }

    /// <summary>Whether appearance record <paramref name="record"/> is shown as worn (key 0x10 is 1).</summary>
    public static bool ShownWorn(Dictionary<uint, Dictionary<uint, float>>? records, uint record) =>
        records?.TryGetValue(record, out var keys) == true && keys.TryGetValue(0x10, out var worn) && worn == 1;

    /// <summary>The usage reply (0x82160021) read as the 2002 game's UseDone reads it: the UsageDesc's item (words 2-3), user
    /// (6-7), target (9-10), error (11) and flags (17), and whether the call is the 20-word descriptor plus the StringInfo its
    /// word 0 refers to.</summary>
    public readonly record struct ItemUse(ulong Item, ulong User, ulong Target, uint Error, uint Flags, bool WellFormed);

    public static IEnumerable<ItemUse> ItemUses(IEnumerable<byte[]> messages)
    {
        foreach (var call in Calls(messages).Where(c => c.Function == UsedCall))
        {
            var a = call.Args;
            // [5][2][id][id], then the UsageDesc: [0x44000100][0][0x02450000][20], 20 words, 20 tags, then the StringInfo.
            if (a.Length < 16 + 16 + 80 + 20 + 28 || U32(a, 0) != 5 || U32(a, 4) != 2 || U32(a, 16) != 0x44000100 ||
                U32(a, 24) != 0x02450000 || U32(a, 28) != 20) { yield return default; continue; }
            uint F(int i) => U32(a, 32 + 4 * i);
            var stringInfo = 32 + 80 + 20;
            var good = U32(a, stringInfo) == 0x44000100 && U32(a, stringInfo + 8) == 0xFFFF006A && F(0) == U32(a, 12) && a[32 + 80] == 1;
            yield return new ItemUse(F(2) | ((ulong)F(3) << 32), F(6) | ((ulong)F(7) << 32), F(9) | ((ulong)F(10) << 32), F(11), F(17), good);
        }
    }

    public const uint ParentEvent = 0x10087, DeParentEvent = 0x100C3;

    /// <summary>One hook of a story: its type (0 plain, 1 damage, 2 create missiles, 3 fire missile), target, result, attack hook number.</summary>
    public readonly record struct StoryHook(uint Type, ulong Target, ulong Weapon, uint Result, uint Number, int? Health);

    /// <summary>
    /// A story whose sender is <paramref name="sender"/> with flags 0x16 (attacker, behaviour, skill), read in the 2002 PhysicsStory
    /// layout: the attacker, the BehaviorParams the server sends (0x2601: behaviour, target, two flags), the skill, then the hooks in
    /// the StoryHookData layout (the type in the low four bits; 0x100 target, 0x20 weapon, 0x80 result, 0x200 animation hook,
    /// 0x400 attack hook, 0x800 target health, 0x1000 attacker health). WellFormed: every byte accounted for.
    /// </summary>
    public readonly record struct SkillStory(ulong Attacker, uint Behavior, ulong Target, uint Skill, List<StoryHook> Hooks, bool WellFormed);

    /// <param name="hooksOnly">The stories with no motion of their own (flags 0x12: the attacker and the skill, then the hooks),
    /// sent with a creature's swing since 0.4.52; Behavior and Target are then 0.</param>
    public static IEnumerable<SkillStory> SkillStories(IEnumerable<byte[]> messages, ulong sender, bool hooksOnly = false)
    {
        foreach (var p in messages)
        {
            if (p.Length < 36 || U32(p, 0) != AttackAnimation || U64(p, 4) != sender) continue;
            int at; uint behavior = 0, skill; ulong target = 0;
            if (hooksOnly)
            {
                if (U32(p, 16) != 0x12) continue;
                at = 28; skill = U32(p, at); at += 4;
            }
            else
            {
                if (p.Length < 60 || U32(p, 16) != 0x16 || U32(p, 28) != 0x2601) continue;
                at = 32;
                behavior = U32(p, at); target = U64(p, at + 4); at += 12 + 8;
                skill = U32(p, at); at += 4;
            }
            var count = U32(p, at); at += 4;
            var hooks = new List<StoryHook>();
            var good = count <= 32;
            for (var i = 0; good && i < count; i++)
            {
                if (at + 4 > p.Length) { good = false; break; }
                var flags = U32(p, at); at += 4;
                ulong hookTarget = 0, weapon = 0; uint result = 0, number = 0; int? health = null;
                int Need(int bytes) { if (at + bytes > p.Length) good = false; return good ? at : 0; }
                if ((flags & 0x100) != 0) { Need(8); if (good) hookTarget = U64(p, at); at += 8; }
                if ((flags & 0x20) != 0) { Need(8); if (good) weapon = U64(p, at); at += 8; }
                if ((flags & 0x80) != 0) { Need(4); if (good) result = U32(p, at); at += 4; }
                if ((flags & 0x200) != 0) { Need(4); at += 4; }
                if ((flags & 0x400) != 0) { Need(4); if (good) number = U32(p, at); at += 4; }
                if ((flags & 0x800) != 0) { Need(4); if (good) health = BitConverter.ToInt32(p, at); at += 4; }
                if ((flags & 0x1000) != 0) { Need(4); at += 4; }
                if ((flags & ~0x1FAFu) != 0) good = false;
                hooks.Add(new StoryHook(flags & 0xF, hookTarget, weapon, result, number, health));
            }
            yield return new SkillStory(U64(p, 20), behavior, target, skill, hooks, good && at == p.Length);
        }
    }

    /// <summary>
    /// A held item's model put into a hand (<c>Physics__Parent</c> 0x10087: the item and its lifetime stamp, the holder and
    /// its lifetime stamp, the item's position stamp, the holding location, the orientation) or taken out of it
    /// (<c>Physics__DeParent</c> 0x100C3: the holder and its stamp, then the item, its lifetime stamp and position stamp), read
    /// in AC2RE's ParentMsg and DeParentMsg layouts. WellFormed: exactly that many bytes.
    /// </summary>
    public readonly record struct Parenting(bool Attach, ulong Item, ushort ItemStamp, ulong Holder, ushort HolderStamp,
        ushort PositionStamp, uint Location, uint Orientation, bool WellFormed);

    public static IEnumerable<Parenting> Parentings(IEnumerable<byte[]> messages)
    {
        foreach (var p in messages)
        {
            if (p.Length >= 36 && U32(p, 0) == ParentEvent)
                yield return new(true, U64(p, 4), BitConverter.ToUInt16(p, 12), U64(p, 16), BitConverter.ToUInt16(p, 24),
                    BitConverter.ToUInt16(p, 26), U32(p, 28), U32(p, 32), p.Length == 36 && BitConverter.ToUInt16(p, 14) == 0);
            else if (p.Length >= 28 && U32(p, 0) == DeParentEvent)
                yield return new(false, U64(p, 16), BitConverter.ToUInt16(p, 24), U64(p, 4), BitConverter.ToUInt16(p, 12),
                    BitConverter.ToUInt16(p, 26), 0, 0, p.Length == 28 && BitConverter.ToUInt16(p, 14) == 0);
        }
    }

    /// <summary>
    /// What an item's CreateObject, DestroyObject, parent changes and equip acknowledgement messages say, in the order they
    /// arrived: ("create", id, lifetime stamp), ("destroy", id, lifetime stamp), ("parent", id, holding location),
    /// ("deparent", id, position stamp) and ("ack", id, function).
    /// </summary>
    public static IEnumerable<(string Kind, ulong Id, uint Detail)> ItemEvents(IEnumerable<byte[]> messages, uint idSpace)
    {
        foreach (var p in messages)
        {
            if (p.Length >= 28 && U32(p, 0) == CreateObject && U64(p, 4) >> 48 == idSpace) yield return ("create", U64(p, 4), BitConverter.ToUInt16(p, 24));
            else if (p.Length >= 14 && U32(p, 0) == DestroyObject && U64(p, 4) >> 48 == idSpace) yield return ("destroy", U64(p, 4), BitConverter.ToUInt16(p, 12));
            else if (p.Length >= 36 && U32(p, 0) == ParentEvent && U64(p, 4) >> 48 == idSpace) yield return ("parent", U64(p, 4), U32(p, 28));
            else if (p.Length >= 28 && U32(p, 0) == DeParentEvent && U64(p, 16) >> 48 == idSpace) yield return ("deparent", U64(p, 16), BitConverter.ToUInt16(p, 26));
            else if (p.Length >= 12 && U32(p, 0) == PrivateCall)
            {
                var ack = EquipAcks([p]).FirstOrDefault();
                if (ack.WellFormed) yield return ("ack", ack.Item, ack.Function);
            }
        }
    }

    // ---- quickslots ------------------------------------------------------------------------------

    public const uint SetShortcutRequest = 0x82120018;

    /// <summary>
    /// A SetShortcut request: a ShortcutInfo graph (native 0xAC: kind 0 for empty, 0x40000001 and a skill id, 0x40000002 and an
    /// item id as two words, 0x40000004 and a value), a zero field count and the slot as an integer (layout from Pyrealium; the
    /// 2002 client's ShortcutInfo reader at ac2client.exe 0x59B450 has the same kinds).
    /// </summary>
    public static byte[] SetShortcut(uint kind, ulong value, uint slot, uint graphId = 1)
    {
        var words = new List<uint> { 5, 1, graphId, 0x44000100, 0, 0xFFFF00AC, kind };
        if (kind == 0x40000002) { words.Add((uint)value); words.Add((uint)(value >> 32)); }
        else if (kind != 0) words.Add((uint)value);
        words.AddRange([0u, 1u, slot]);
        return words.SelectMany(BitConverter.GetBytes).ToArray();
    }

    /// <summary>The gameplay options object a login sends, read by the rules of the 2002 client's reader.</summary>
    public readonly record struct Options(bool WellFormed, ulong Mask, List<(uint Kind, ulong Value)?> Hotbar, uint Rows, uint Radar)
    {
        public Dictionary<uint, uint> ChatFilters { get; init; } = new();
        /// <summary>The saved window and HUD layout (bit 0x10): by layout, by window, its five words.</summary>
        public Dictionary<uint, Dictionary<uint, uint[]>> Layout { get; init; } = new();
        /// <summary>The game's own option flags (bit 0x80; 0x04 damage numbers, 0x08 others' damage numbers), 0 when not sent.</summary>
        public uint Flags { get; init; }
    }

    /// <summary>
    /// The visual ordering stamps of an object's behaviours, modes, attack stories, revival and body updates (0x1007F, 0x10080,
    /// 0x10082, 0x1009F, 0x100A8, 0x100A9: id, instance, stamp), in the order they came. The game orders these by that one stamp.
    /// </summary>
    /// <summary>
    /// The visual ordering stamps of every visual update about an object, in order: behaviours, modes, its body, attack stories
    /// and its public stats (0x1006A, such as the level), and its effects started and stopped (Physics__DoFX 0x100A0, StopFX 0x100A1:
    /// the target glow). They are one sequence (the object description's single stamp).
    /// </summary>
    public static IEnumerable<ushort> VisualStamps(IEnumerable<byte[]> messages, ulong id) =>
        messages.Where(p => p.Length >= 16 && U32(p, 0) is 0x1006A or 0x1007F or 0x10080 or 0x10082 or 0x1009F or 0x100A0 or 0x100A1 or 0x100A8 or 0x100A9 && U64(p, 4) == id)
            .Select(p => BitConverter.ToUInt16(p, 14));

    /// <summary>
    /// What a world object's CreateObject says after its body description, whatever that description's length (a creature's carries
    /// the target light since 0.4.67, a person's its rebuilt look): [opcode][id][body][0x8080][lifetime][visual stamp][mode][cell]
    /// [x][y][z][turn: 4 floats][0: 8 bytes][0x02000086][entity]. Null for a message that is not one.
    /// </summary>
    public readonly record struct Described(ulong Id, int At, ushort Instance, ushort Stamp, uint Mode, uint Cell, float X, float Y, float Z, uint Entity);

    public static Described? Description(byte[] p)
    {
        if (p.Length < 24 || U32(p, 0) != CreateObject) return null;
        for (var at = 12; at + 60 <= p.Length; at += 2)
            if (U32(p, at) == 0x8080u && U32(p, at + 8) >> 24 is 0x40 or 0x41 && U32(p, at + 52) == 0x02000086u)
                return new(U64(p, 4), at, BitConverter.ToUInt16(p, at + 4), BitConverter.ToUInt16(p, at + 6), U32(p, at + 8), U32(p, at + 12),
                    BitConverter.ToSingle(p, at + 16), BitConverter.ToSingle(p, at + 20), BitConverter.ToSingle(p, at + 24), U32(p, at + 56));
        return null;
    }

    /// <summary>The visual ordering stamp an object's description (CreateObject) starts it at, for each description of it.</summary>
    public static IEnumerable<ushort> CreatedVisualStamps(IEnumerable<byte[]> messages, ulong id) =>
        messages.Where(p => p.Length >= 16 && U32(p, 0) == CreateObject && U64(p, 4) == id).Select(p => PlayerCreationStamp(p)).OfType<ushort>();

    /// <summary>A player's CreateObject: id, body (VisualDesc), then physics flags 0x8080, instance, visual ordering stamp.</summary>
    private static ushort? PlayerCreationStamp(byte[] p)
    {
        // The physics flags, then the instance and the stamp, then a combat mode (peace 0x40000001 or a 0x41… mode).
        for (var at = 12; at + 12 <= p.Length; at += 2)
            if (U32(p, at) == 0x8080u && (U32(p, at + 8) == 0x40000001u || U32(p, at + 8) >> 24 == 0x41)) return BitConverter.ToUInt16(p, at + 6);
        return null;
    }

    /// <summary>The window layout upload the 2002 game sends (0x8212000E), as recorded from it: a graph with UISaveLocations.</summary>
    public const uint LayoutUploadRequest = 0x8212000E;

    /// <summary>
    /// Two of the real game's layout uploads at a login (11:00:45 on 2026-11-28): the first piece (two windows) and the sixth
    /// (all six, the first now open).
    /// </summary>
    public static readonly byte[] LayoutUploadFirst = Convert.FromHexString(
        "0500000001000000EF29000000010044000000006F00FFFF010000020000000002000002956B5CA00080AABE55551CBF0080A83E55556ABF00000000" +
        "C7C333640040353FABAA573F00407C3FAAAAC43E0100000000000000");
    public static readonly byte[] LayoutUploadSixth = Convert.FromHexString(
        "0500000001000000BC2A000000010044000000006F00FFFF010000020000000006000002956B5CA00080AABE55551CBF0080A83E55556ABF01000000" +
        "C7C333640040353FABAA573F00407C3FAAAAC43E01000000956B74A0002080BF5555B53C0080ADBEABAA90BE00000000956B44A0002080BF56552C3F" +
        "0080ADBEAAAABC3E00000000956B4CA0002080BF0000B23E0080ADBE0000303D00000000C992F7A00080893EAAAAF43E0040283F555525BD00000000" +
        "00000000");

    /// <summary>
    /// The options object (native 0x9B) in an inventory initialisation call, read the way the 2002 client reads it
    /// (ac2client.exe 0x594CF0): a 64-bit mask, then, in bit order, the hotbar array for bit 0x02 (a count, then per slot a kind
    /// word and its value words), the shortcut row count for 0x04 and the radar categories for 0x20. It must end exactly where
    /// the object does (a zero field count, then the next graph's 5).
    /// </summary>
    public static Options ReadOptions(byte[] args)
    {
        var bad = new Options(false, 0, [], 0, 0);
        var words = Enumerable.Range(0, args.Length / 4).Select(i => U32(args, i * 4)).ToArray();
        var at = Array.IndexOf(words, 0xFFFF009Bu);
        if (at < 5 || at + 3 > words.Length) return bad;
        var mask = words[at + 1] | ((ulong)words[at + 2] << 32);
        var c = at + 3;
        var hotbar = new List<(uint, ulong)?>();
        uint rows = 0, radar = 0;
        var layout = new Dictionary<uint, Dictionary<uint, uint[]>>();
        if ((mask & ~0xF6UL) != 0) return bad; // only the parts this server writes
        if ((mask & 0x02) != 0)
        {
            var count = (int)words[c++];
            if (count is < 0 or > 200) return bad;
            for (var i = 0; i < count; i++)
            {
                var kind = words[c++];
                switch (kind)
                {
                    case 0: hotbar.Add(null); break;
                    case 0x40000001 or 0x40000004: hotbar.Add((kind, words[c++])); break;
                    case 0x40000002: hotbar.Add((kind, words[c] | ((ulong)words[c + 1] << 32))); c += 2; break;
                    default: return bad;
                }
            }
        }
        if ((mask & 0x04) != 0) rows = words[c++];
        if ((mask & 0x10) != 0)
        {
            // UISaveLocations (read at 0x594DFA): [0x02000000 | layouts], per layout its key and [0x02000000 | windows], per window
            // its key and five words; each table in the order of its 47 buckets, as the game itself writes it.
            static bool InBucketOrder(IReadOnlyList<uint> keys) => keys.Zip(keys.Skip(1)).All(p => p.First % 47 <= p.Second % 47);
            var header = words[c++];
            if (header >> 24 != 2 || (header & 0xFFFFFF) > 16) return bad;
            var layoutKeys = new List<uint>();
            for (var i = 0; i < (header & 0xFFFFFF); i++)
            {
                var key = words[c++]; var windows = words[c++];
                if (windows >> 24 != 2 || (windows & 0xFFFFFF) > 256 || c + (windows & 0xFFFFFF) * 6 > words.Length) return bad;
                var table = new Dictionary<uint, uint[]>();
                var windowKeys = new List<uint>();
                for (var j = 0; j < (windows & 0xFFFFFF); j++) { var window = words[c++]; windowKeys.Add(window); table[window] = words[c..(c + 5)]; c += 5; }
                if (!InBucketOrder(windowKeys)) return bad;
                layout[key] = table; layoutKeys.Add(key);
            }
            if (!InBucketOrder(layoutKeys)) return bad;
        }
        if ((mask & 0x20) != 0) radar = words[c++];
        var filters = new Dictionary<uint, uint>();
        if ((mask & 0x40) != 0)
        {
            var entries = words[c++] & 0xFFFFFF;
            if (entries > 32 || c + entries * 2 > words.Length) return bad;
            for (var i = 0; i < entries; i++) { var key = words[c++]; filters[key] = words[c++]; }
        }
        // The game's option flags (bit 0x80, read last at 0x594E77 into +0x78; without it the game takes 0: no damage numbers).
        uint flags = 0;
        if ((mask & 0x80) != 0) { if (c >= words.Length) return bad; flags = words[c++]; }
        var endsHere = c + 1 < words.Length && words[c] == 0 && words[c + 1] == 5;
        return new Options(endsHere, mask, hotbar, rows, radar) { ChatFilters = filters, Layout = layout, Flags = flags };
    }

    /// <summary>The death-state messages the server sends the player: 1 when it dies, 0 when it is revived.</summary>
    public static IEnumerable<uint> DeathStates(IEnumerable<byte[]> messages) =>
        messages.Where(p => p.Length >= 12 && U32(p, 0) == DeathStateMessage && U32(p, 4) == 0x117).Select(p => U32(p, 8));

    public const uint DeathNoticeCall = 0x8207002B, DeathLockCall = 0x82070033;

    /// <summary>The interface lock calls (<c>WM_Death</c> 0x33) in order: 1 locks a dead player's interface, 0 unlocks it.</summary>
    public static IEnumerable<uint> DeathLocks(IEnumerable<byte[]> messages) =>
        Calls(messages).Where(c => c.Function == DeathLockCall && c.Args.Length == 8 && U32(c.Args, 0) == 1).Select(c => U32(c.Args, 4));

    /// <summary>The text of each death notice (<c>WM_Death</c> 0x2B): a literal string graph.</summary>
    public static IEnumerable<string> DeathNotices(IEnumerable<byte[]> messages)
    {
        foreach (var call in Calls(messages).Where(c => c.Function == DeathNoticeCall))
        {
            string? text = null;
            try
            {
                using var r = new AC2Reader(new MemoryStream(call.Args));
                r.ReadBytes(24);
                text = new AC2RE.Definitions.StringInfo(r).literalValue;
            }
            catch (Exception) { }
            if (text is not null) yield return text;
        }
    }

    /// <summary>The 100-byte "take everything" request, laid out exactly as the server validates it.</summary>
    public static byte[] TakeAll(ulong container, ulong player)
    {
        var f = new uint[14];
        f[2] = 1; f[8] = uint.MaxValue; f[11] = uint.MaxValue;
        f[6] = (uint)container; f[7] = (uint)(container >> 32);
        f[12] = (uint)player; f[13] = (uint)(player >> 32);
        var m = new MemoryStream();
        using var w = new BinaryWriter(m);
        foreach (var v in new uint[] { 5, 1, 1, 0x44000100, 0, 0x20EF0000, 14 }) w.Write(v);
        foreach (var v in f) w.Write(v);
        w.Write(new byte[] { 2, 2, 2, 2, 2, 2, 0x82, 0xCD, 1, 2, 2, 1, 0x82, 0xCD, 0, 0 });
        w.Flush();
        return m.ToArray();
    }
}
