// SPDX-License-Identifier: AGPL-3.0-only
// PackBuffer framing follows Pyrealium's script.rs/ui.rs. The 6330 layouts below
// were recovered from this client's WLib function bodies and default WStates.
using AC2RE.Definitions;

namespace MODAC2.Server;

internal static class Script2002
{
    internal sealed record Heap(uint Kind, uint[] Native, (uint Value, byte Tag)[] Fields);
    internal static Heap Native(uint kind, params uint[] values) => new(0xFFFF0000 | kind, values, []);
    internal static Heap Object(uint package, params (uint, byte)[] fields) => new(package << 16, [], fields);
    internal static (uint, byte) Int(uint value) => (value, 2);
    internal static (uint, byte) Ref(uint value) => (value, 1);
    internal const uint Null = uint.MaxValue;

    internal static byte[] Build(Action<AC2Writer> write)
    {
        using var buffer = new MemoryStream();
        using var data = new AC2Writer(buffer);
        write(data);
        return buffer.ToArray();
    }

    internal static void Integer(AC2Writer data, uint value) { data.Write(1u); data.Write(value); }
    internal static void Identity(AC2Writer data, ulong value) { data.Write(2u); data.Write(value); }
    internal static void Graph(AC2Writer data, params Heap[] objects)
    {
        data.Write(5u);
        data.Write((uint)objects.Length);
        for (uint i = 1; i <= objects.Length; i++) data.Write(i);
        foreach (var obj in objects)
        {
            data.Write(0x44000100u);
            data.Write(0u);
            data.Write(obj.Kind);
            foreach (var value in obj.Native) data.Write(value);
            data.Write((uint)obj.Fields.Length);
            foreach (var (value, _) in obj.Fields) data.Write(value);
            foreach (var (_, tag) in obj.Fields) data.Write(tag);
            data.Align(4);
        }
    }

    /// <summary>The game's own message window (WM_Player::PostCEvt_DisplayMessage, 0x82120024: topmost, the text).</summary>
    internal static RawMessage MessageWindow(string text, bool topmost = true) =>
        Call(0x82120024, Build(data => { Integer(data, topmost ? 1u : 0u); Text(data, text); }));

    internal static RawMessage Call(uint function, byte[] arguments) =>
        new(0x10066, OrderingType.PRIVATE_ORDERED, Build(data =>
        {
            data.Write(function); data.Write((uint)arguments.Length); data.Write(arguments);
        }));

    internal static void Text(AC2Writer data, string text)
    {
        foreach (var word in new uint[] { 5, 1, 1, 0x44000100, 0, 0xFFFF006A }) data.Write(word);
        new StringInfo(text).write(data);
        data.Write(0u);
    }

    /// <summary>
    /// A line in the chat window (kind: the text category the chat panes filter on). The 2002 game prints the text exactly as
    /// sent, without a line break of its own, so every line ends with one (your screenshot: "…the conversation.Wait a moment…"
    /// ran into each other).
    /// </summary>
    internal static RawMessage Chat(string text, uint kind = 1)
    {
        var message = Call(0x82050011, Build(data => { Text(data, text.EndsWith('\n') ? text : text + "\n"); Integer(data, kind); }));
        message.Text = text; // for a development world's chat log (--log-chat)
        return message;
    }

    internal static string ReadText(AC2Reader data)
    {
        void Expect(uint word) { if (data.ReadUInt32() != word) throw new InvalidDataException("Invalid chat argument."); }
        Expect(5); Expect(1);
        if (data.ReadUInt32() == Null) throw new InvalidDataException("Null chat text.");
        Expect(0x44000100); Expect(0); Expect(0xFFFF006A);
        // Restrict to a literal StringInfo; no arbitrary object graph or substitutions.
        Expect(0); Expect(0);
        if (data.ReadUInt16() != 0 || data.ReadUInt16() != 1) throw new InvalidDataException("Chat must be literal text.");
        var count = data.ReadUInt16();
        if (count is 0 or > 512 || data.BaseStream.Length - data.BaseStream.Position < count * 2 + 4)
            throw new InvalidDataException("Invalid chat length.");
        var bytes = data.ReadBytes(count * 2);
        AC2Crypto.decrypt(bytes, 0, bytes.Length);
        var text = System.Text.Encoding.Unicode.GetString(bytes);
        data.Align(4); Expect(0);
        if (text.Any(char.IsControl)) throw new InvalidDataException("Invalid chat characters.");
        return text;
    }

    internal static void WriteSkills(AC2Writer data, SavedCharacter character)
    {
        var skills = character.Skills.OrderBy(p => p.Key % 47).ThenBy(p => p.Key).ToArray();
        var table = new List<uint> { 0x02000000u | (uint)skills.Length };
        for (var i = 0; i < skills.Length; i++) { table.Add(skills[i].Key); table.Add((uint)i + 3); }
        // The skill being untrained and the experience still to earn before that finishes (the client shows both).
        var untraining = character.UntrainingSkill;
        var untrainingXp = untraining == 0 ? 0u : (uint)Math.Min(uint.MaxValue, character.SkillExperience.GetValueOrDefault(untraining));
        var objects = new List<Heap>
        {
            // 6330 SkillRepository: credits, XP being untrained, untraining skill, hash, reserved.
            Object(0x233, Int(character.SkillCredits), Int(untrainingXp), Int(untraining), Ref(2), Int(0)),
            Native(0x11, table.ToArray())
        };
        // 6330 SkillInfo word 2 is allocated XP, NOT rank. SkillSystem::1D prints its getter followed by " xp ".
        foreach (var (id, _) in skills)
            objects.Add(Object(0x231, (0, 0xC3), (0xBFF00000, 0xCD), Int((uint)Math.Min(uint.MaxValue, character.SkillExperience.GetValueOrDefault(id))), Int(1),
                (0, 0xC3), (0xBFF00000, 0xCD), Int(0), Int(0), Int(0), Int(id)));
        Graph(data, objects.ToArray());
    }

    internal static RawMessage Skills(SavedCharacter character)
    {
        character.SkillDisplayNeedsRefresh = true;
        return Call(0x8214000E, Build(data => WriteSkills(data, character)));
    }

    internal static RawMessage Initialize(SavedCharacter character) => Call(0x82120027, Build(data =>
    {
        character.SkillDisplayNeedsRefresh = true;
        Integer(data, character.Gold);
        Graph(data, ActRegistry(character));
        QuestJournalWire.List(data, character);
        Graph(data, Native(0x9B, OptionsWords(character)));
        WriteSkills(data, character);
        Graph(data, Object(0x14F, Ref(Null), Ref(Null), Int(2), Ref(Null), Ref(Null),
            Ref(Null), Int(1), Ref(Null), Ref(Null), Ref(Null)));
        Integer(data, Backpack.Capacity); // the backpack's size (Backpack: 250 from 0.4.69, 42 before), not a sequence stamp
        InventoryMap(data, character, true);
        InventoryMap(data, character, false);
        Graph(data, Native(0x3B, 0));
        var bag = character.Items.Where(i => i.Equipped == 0).ToArray();
        Graph(data, Native(0x3B, new uint[] { (uint)bag.Length }.Concat(bag.SelectMany(i => new uint[] { (uint)i.Id, (uint)(i.Id >> 32) })).ToArray()));
        Integer(data, 1); Integer(data, 0);
    }));

    /// <summary>
    /// The act registry (package 0x1A4, AC2RE's ActRegistry: the viewing-protection effect, then a hash of act to its list of
    /// scenes): the Story scenes the character has earned, by act, so the Quest panel's Story page lists them checked at every
    /// session start (0.4.64). Empty, it is the object this server always sent.
    /// </summary>
    internal static Heap[] ActRegistry(SavedCharacter character)
    {
        var acts = character.StoryScenes.Where(s => VaultShards.ActOf(s).Act != 0).Distinct()
            .GroupBy(s => VaultShards.ActOf(s).Act).OrderBy(g => g.Key).ToList();
        var table = new List<uint> { acts.Count == 0 ? 0u : 0x02000000u | (uint)acts.Count };
        for (var i = 0; i < acts.Count; i++) { table.Add(acts[i].Key); table.Add((uint)i + 3); }
        var heaps = new List<Heap> { Object(0x1A4, Int(0), Ref(2)), Native(0x11, table.ToArray()) };
        foreach (var act in acts) heaps.Add(Native(0x0A, new uint[] { (uint)act.Count() }.Concat(act.OrderBy(s => s)).ToArray()));
        return heaps.ToArray();
    }

    /// <summary>The three basic attack skills of a species, which a new character's quickslot bar starts with.</summary>
    internal static uint[] StarterSkills(SpeciesType species) => species switch
    {
        SpeciesType.Human => [0xB0, 0xCF, 0x60],
        SpeciesType.Lugian => [0x166, 0x1A0, 0x111],
        _ => [0x2CC, 0x316, 0x2A0]
    };

    public const int HotbarSlots = 100;

    /// <summary>
    /// What the quickslot bar holds in <paramref name="slot"/>: the saved shortcut, or, until the player has changed the bar,
    /// the species' basic attacks in the first slots.
    /// </summary>
    internal static SavedShortcut? ShortcutIn(SavedCharacter character, uint slot)
    {
        if (character.HotbarCustomized) return character.Hotbar.GetValueOrDefault(slot);
        var starters = StarterSkills(character.Species);
        return slot < starters.Length ? new SavedShortcut { Kind = SavedShortcut.Skill, Value = starters[slot] } : null;
    }

    /// <summary>
    /// The 2002 GameplayOptionsProfile (native 0x9B) as the client reads it (ac2client.exe 0x594CF0): a 64-bit mask, then
    /// the parts its bits name, in bit order. Bit 0x02 is the quickslot array (a count, then one entry per slot: 0 for empty,
    /// 0x40000001 and a skill id, 0x40000002 and the item's two id words, 0x40000004 and a value), bit 0x04 the number of
    /// quickslot rows (the client's own default is 0), bit 0x10 the saved window and HUD layout (UiLayout.cs; read at 0x594DFA),
    /// bit 0x20 the radar categories (without them the radar shows nothing).
    /// </summary>
    /// <summary>The game's option flags for a character that has not chosen its own: damage numbers over the one hit, for your
    /// own blows and others' (GameplayOptionsProfile GOP_SHOW_DAMAGE_TEXT 0x04 | GOP_SHOW_DAMAGE_OTHER 0x08), and accepting
    /// allegiance, fellowship and trade requests (<see cref="AcceptOptions"/>).</summary>
    internal const uint DefaultGameOptions = 0x04 | 0x08 | AcceptOptions;

    /// <summary>
    /// GOP_ACCEPT_ALLEGIENCE 0x40, GOP_ACCEPT_FELLOWSHIP 0x80 and GOP_ACCEPT_TRADE 0x100 (0.4.74). Off, the game turns those requests
    /// away by itself: told a trade was registered, it closes it at once (TradeSystem 0x48 asks CPlayer 0x59, which reads the
    /// option; the real-game check of 1 December: the trade window never showed). Until 0.4.74 the default left them off, and the
    /// game kept that off in every character's saved options, so a character saved before then gets them once
    /// (SavedCharacter.OptionsVersion); one turned off in the game's Options afterwards stays off.
    /// </summary>
    internal const uint AcceptOptions = 0x40 | 0x80 | 0x100;

    internal static uint[] OptionsWords(SavedCharacter character)
    {
        var layout = character.UiLayout.Count > 0 || Environment.GetEnvironmentVariable("MODAC2_DIAG_OPEN_WINDOWS") is { Length: > 0 };
        var words = new List<uint> { 0x02 | 0x04 | (layout ? 0x10u : 0) | 0x20 | 0x40 | 0x80, 0, (uint)HotbarSlots };
        for (uint slot = 0; slot < HotbarSlots; slot++)
        {
            switch (ShortcutIn(character, slot))
            {
                case { Kind: SavedShortcut.Item } item: words.Add(item.Kind); words.Add((uint)item.Value); words.Add((uint)(item.Value >> 32)); break;
                case { } other: words.Add(other.Kind); words.Add((uint)other.Value); break;
                default: words.Add(0); break;
            }
        }
        words.Add(1);    // one row of quickslots
        // Bit 0x10 comes before the radar (bit 0x20); the Compass is open unless the character turned it off (@compass off).
        if (layout) words.AddRange(UiLayout.Words(character.UiLayout, !character.CompassOff));
        words.Add(0x1F); // all five native radar categories
        // The 6330 decoder at 0x594E3E reads FILTER_HASH into GameplayOptionsProfile+0x5C.
        // An absent/empty filter map leaves the four chat panes without any text categories.
        // Pane ids are zero based; the buttons in the game are labelled 1 through 4. Each pane shows the text categories its
        // mask names (TextType: Error 1, Combat 2, Admin 4, Standard 8, Say 0x10, Tell 0x20, Emote 0x40, Log 0x80,
        // Broadcast 0x100, Fellowship 0x10000, Allegiance 0x20000, ChatEntry 0x40000, the channels 0x80000-0x400000).
        // Since 0.4.33 (your "message box not to clutter"): tab 1 everything but the blow-by-blow combat lines, tab 2 the
        // combat log, tab 3 conversation and channels only, tab 4 everything. The damage itself floats over the target.
        const uint Combat = 0x2, Log = 0x80, Conversation = 0x10 | 0x20 | 0x40 | 0x10000 | 0x20000 | 0x40000 | 0x80000 | 0x100000 | 0x200000 | 0x400000;
        words.Add(4);
        // Broadcast text (0x100) shows in every tab (0.4.61: a vault shard's vision, your "the shard is ... not use-able").
        const uint Broadcast = 0x100;
        foreach (var (pane, mask) in new (uint, uint)[] { (0, uint.MaxValue & ~(Combat | Log)), (1, Combat | Log | Broadcast), (2, Conversation | Broadcast), (3, uint.MaxValue) })
        { words.Add(pane); words.Add(mask); }
        // Bit 0x80, the game's own option flags (0.4.67, your "add accurate damage floating numbers"): the 2002 reader sets them to
        // 0 at every login (ac2client.exe 0x594D14) and reads them only from this part (0x594E77, into +0x78), so without it the
        // game never showed the numbers floating over the one hit (GOP_SHOW_DAMAGE_TEXT 0x04, and others' blows 0x08). The
        // player's own choice from the game's Options comes back (GameOptions, from its settings upload 0x8212000C).
        words.Add((character.GameOptions ?? DefaultGameOptions) | (character.OptionsVersion < 1 ? AcceptOptions : 0));
        return words.ToArray();
    }

    private static void InventoryMap(AC2Writer data, SavedCharacter character, bool equipment)
    {
        var items = (equipment ? character.Items.Where(i => i.Equipped != 0) : character.Items.Where(i => i.Equipped == 0))
            .OrderBy(i => (equipment ? i.Equipped : i.Id) % 11).ToArray();
        var payload = new List<uint> { (uint)items.Length };
        for (var i = 0; i < items.Length; i++) {
            if (equipment) payload.Add(items[i].Equipped);
            else { payload.Add((uint)items[i].Id); payload.Add((uint)(items[i].Id >> 32)); }
            payload.Add((uint)(2 + i * 5));
        }
        var objects = new List<Heap> { Native(equipment ? 0x11u : 0x40u, payload.ToArray()) };
        foreach (var item in items) {
            var root = (uint)objects.Count + 1;
            objects.Add(Object(0x1F9, Ref(root + 1), Int(item.Mask), Int(item.Equipped), Int(item.Implement), ((uint)item.Id, 0x82), ((uint)(item.Id >> 32), 0xCD)));
            objects.Add(Object(0x1A2, Ref(root + 2), Ref(root + 3), Ref(root + 4)));
            objects.Add(Native(0x70, 0x3F800000, 0x3F800000, 0x3F800000));
            objects.Add(Native(0xF, 0)); objects.Add(Native(0x71, 2, item.Visual));
        }
        Graph(data, objects.ToArray());
    }

    /// <summary>An item definition's icon by its entity (set when the world loads).</summary>
    internal static Func<uint, uint>? IconFor;

    /// <summary>An item's own VisualDesc where it has one (the armoury's swords and shields, 0.4.77: their metal's colour and glow).</summary>
    internal static Func<SavedItem, byte[]?>? ItemLook;

    /// <summary>The item's VisualDesc: its own look, else flags 2 and its visual.</summary>
    private static void WriteLook(AC2Writer data, SavedItem item)
    {
        if (ItemLook?.Invoke(item) is { } look) data.Write(look);
        else { data.Write(2u); data.Write(item.Visual); }
    }

    /// <summary>
    /// The item's icon: its own, else its definition's, kept on the item from then on. The icon is not saved, so an item read
    /// back from the save and sent before anything filled it in drew an hourglass in the pack (30 November, "restore all the
    /// item icon images").
    /// </summary>
    internal static uint IconOf(SavedItem item)
    {
        if (item.Icon == 0 && IconFor?.Invoke(item.Entity) is { } icon and not 0) item.Icon = icon;
        // Still the game's question mark (or nothing): a picture by what the item's name says it is (1.0.1, GameServer.NamedIcon).
        if ((item.Icon == 0 || item.Icon == GameServer.QuestionMarkIcon) && IconByName?.Invoke(item.Name) is { } named and not 0) item.Icon = named;
        return item.Icon;
    }

    /// <summary>A picture by a word of an item's name, or 0 (set when the item icons are lent, GameServer.ActivateItemIcons).</summary>
    internal static Func<string, uint>? IconByName;

    internal static RawMessage Item(SavedCharacter owner, SavedItem item) => new(Op.CreateObject, OrderingType.UNORDERED, Build(data =>
    {
        IconOf(item);
        // Only a held item is parented to its holding location on the body; worn clothing has no object of its own in the
        // world (it shows on the body, Appearance.VisualDesc) and would otherwise be drawn in the hand its location word names.
        var held = Apparel.IsHand(item.Equipped);
        data.Write(item.Id); WriteLook(data, item);
        data.Write(held ? 0xA2u : 0u); data.Write(item.InstanceFor(owner)); data.Write((ushort)0);
        if (held) {
            data.Write(0x40000001u); data.Write(1u); data.Write(0x4000000Au); data.Write(1f); data.Write(0f);
            data.Write(owner.Id); data.Write(item.HeldAt = HoldingLocation(owner, item));
            data.Write(owner.Instance); data.Write((ushort)0);
        }
        else item.HeldAt = 0;
        data.Write(0UL);
        // The weenie description's fields come in the order of its flags: entity, name, icon (0x10), container (0x20) or
        // wielder (0x40), quantity (0x800). The icon is what the pack draws; without it the slot shows an hourglass.
        data.Write(0x02000804u | (item.Equipped != 0 ? 0x40u : 0x20u) | (item.Icon != 0 ? 0x10u : 0u));
        data.Write(item.Entity); (item.NativeName ?? new StringInfo(item.Name)).write(data);
        if (item.Icon != 0) data.Write(item.Icon);
        data.Write(owner.Id); data.Write(item.Quantity);
    }));

    /// <summary>
    /// Where on the body a held item's model hangs (AC2RE HoldingLocation; the 2002 enum 0x2300005E: RHand 1, LHand 2, LHand2
    /// 0x11, RHand2 0x12). In the slot its definition prefers (IntStat 0x11A) an item hangs at its primary location (0x114), in
    /// the other hand at its secondary one (0x115). A sword's primary is the right hand and its secondary the left, so carried in
    /// the off hand it goes to the left; a bow's primary is the left hand. A shield's own slot is the off hand and its primary the
    /// left hand, its secondary the right: the off hand had always taken the secondary location, so a shield was drawn in the
    /// weapon's hand (0.4.66, your "they appear both with sword and shield on one hand").
    /// </summary>
    /// <remarks>
    /// The two hands never share a place (your "solve shield and weapons to be individual and not glued to each other"): a few
    /// weapons are left-handed like a bow (the Monouga Club and the Sclavus Axe: primary the left hand, preferred slot the main
    /// hand), and beside a shield they would take its place. The off hand's item keeps its own location (a shield stays on the
    /// left arm) and the main hand's takes its other one.
    /// </remarks>
    internal static uint HoldingLocation(SavedCharacter owner, SavedItem item)
    {
        var own = OwnHoldingLocation(item);
        if (item.Equipped == 0x40 && owner.Items.FirstOrDefault(other => other != item && other.Equipped == 0x80) is { } offHand &&
            OwnHoldingLocation(offHand) == own)
            foreach (var other in new[] { item.Hand, item.Secondary, own == 1 ? 2u : 1u })
                if (other != 0 && other != own) return other;
        return own;
    }

    /// <summary>An item's location by its own definition alone: its primary one in its preferred slot, else its secondary one.</summary>
    private static uint OwnHoldingLocation(SavedItem item)
    {
        var preferred = item.Preferred is 0x40 or 0x80 ? item.Preferred : 0x40u;
        if (item.Equipped == preferred || item.Equipped is not (0x40 or 0x80)) return item.Hand;
        return item.Secondary != 0 ? item.Secondary : item.Equipped == 0x80 ? 2u : 1u;
    }

    /// <summary>
    /// Puts an item's model in its holder's hand (<c>Physics__Parent</c> 0x10087, AC2RE ParentMsg: the item with its lifetime
    /// stamp, the holder with its lifetime stamp and the item's next position stamp, the holding location, the orientation
    /// 0 Default). The retail server sends it with every equip (AC2RE WorldObject.setParent); only a world entry's
    /// CreateObject carries the parent otherwise, so a weapon equipped during a session stayed invisible (0.4.51).
    /// </summary>
    internal static RawMessage Parent(SavedCharacter owner, SavedItem item) => new(0x10087, OrderingType.UNORDERED, Build(data =>
    {
        data.Write(item.Id); data.Write(item.InstanceFor(owner)); data.Write((ushort)0);
        data.Write(owner.Id); data.Write(owner.Instance); data.Write(++item.PositionStamp);
        data.Write(item.HeldAt = HoldingLocation(owner, item)); data.Write(0u);
    }));

    /// <summary>
    /// Takes an item's model out of its holder's hand (<c>Physics__DeParent</c> 0x100C3, AC2RE DeParentMsg: the holder with
    /// its lifetime stamp, then the item with its lifetime stamp and its next position stamp), as the retail server does with
    /// every unequip.
    /// </summary>
    internal static RawMessage DeParent(SavedCharacter owner, SavedItem item) => new(0x100C3, OrderingType.UNORDERED, Build(data =>
    {
        data.Write(owner.Id); data.Write(owner.Instance); data.Write((ushort)0);
        data.Write(item.Id); data.Write(item.InstanceFor(owner)); data.Write(++item.PositionStamp);
        item.HeldAt = 0;
    }));

    internal static RawMessage CorpseItem(WorldActor corpse, SavedItem item) => new(Op.CreateObject, OrderingType.UNORDERED, Build(data =>
    {
        IconOf(item);
        data.Write(item.Id); WriteLook(data, item);
        data.Write(0u); data.Write((ushort)1); data.Write((ushort)0); data.Write(0UL);
        data.Write(0x02000824u | (item.Icon != 0 ? 0x10u : 0u)); data.Write(item.Entity); (item.NativeName ?? new StringInfo(item.Name)).write(data);
        if (item.Icon != 0) data.Write(item.Icon);
        data.Write(corpse.Id); data.Write(item.Quantity);
    }));

    /// <summary>An item as one another object holds (a trade partner's offer, TradeGameplay.cs): the corpse item's layout with the
    /// holder as its container.</summary>
    internal static RawMessage HeldBy(ulong holder, SavedItem item) => new(Op.CreateObject, OrderingType.UNORDERED, Build(data =>
    {
        IconOf(item);
        data.Write(item.Id); WriteLook(data, item);
        data.Write(0u); data.Write((ushort)1); data.Write((ushort)0); data.Write(0UL);
        data.Write(0x02000824u | (item.Icon != 0 ? 0x10u : 0u)); data.Write(item.Entity); (item.NativeName ?? new StringInfo(item.Name)).write(data);
        if (item.Icon != 0) data.Write(item.Icon);
        data.Write(holder); data.Write(item.Quantity);
    }));

    internal static RawMessage OpenedLoot(ulong container, IEnumerable<ulong> ids) => Call(0x820E005D, Build(data =>
    {
        Integer(data, 0);
        LootList(data, []);
        LootList(data, ids);
        Identity(data, container);
    }));

    internal static RawMessage ClosedLoot(ulong container) => Call(0x820E0060, Build(data =>
    {
        Integer(data, 0); Identity(data, container);
    }));

    /// <summary>The 2002 MoveItem_Done (CInventorySystem fn 2). InvMoveDesc's own dump function names these fields;
    /// the client removes word 35 from its source list and adds word 23 at actualTargetSlot (word 19).</summary>
    internal static RawMessage LootMoved(LootRequest request, SavedItem? owned = null, uint packSlot = 0, uint error = 0)
    {
        var bytes = (byte[])(request.MoveData ?? throw new InvalidOperationException("No 2002 move descriptor.")).Clone();
        void Set(int word, uint value, byte tag = 2)
        { BitConverter.GetBytes(value).CopyTo(bytes, 28 + word * 4); bytes[196 + word] = tag; }
        Set(33, error);
        if (owned is not null)
        {
            Set(1, request.SourceSlot, 4);
            Set(6, 1); // checked by the server
            Set(17, owned.Entity);
            Set(18, 1); // the whole original item leaves the corpse
            Set(19, packSlot, 4);
            Set(20, 0); Set(21, 1, 4);
            Set(23, (uint)owned.Id, 0x84); Set(24, (uint)(owned.Id >> 32), 0xCD);
            Set(25, 1); // complete without waiting for a pickup animation
            Set(31, owned.Visual);
        }
        return Call(0x820E005E, bytes);
    }

    /// <summary>Build the 2002 whole-item move descriptor for a corpse item's use request.</summary>
    internal static byte[] CorpsePickup(ulong player, ulong corpse, ulong item, uint source, uint target)
    {
        var f = Enumerable.Repeat(Int(0), 42).ToArray();
        void Id(int at, ulong id) { f[at] = ((uint)id, 0x84); f[at + 1] = ((uint)(id >> 32), 0xCD); }
        foreach (var at in new[] { 2, 7, 26 }) Id(at, player);
        foreach (var at in new[] { 13, 29 }) Id(at, corpse);
        foreach (var at in new[] { 23, 35 }) Id(at, item);
        f[0] = Int(1); f[1] = (source, 4); f[32] = (source, 4);
        f[9] = (target, 4); f[19] = (target, 4); f[41] = (target, 4);
        f[10] = Int(0x24); f[11] = Int(1); f[12] = (0x1F, 4);
        f[18] = Int(1); f[20] = (1, 4); f[21] = (1, 4);
        f[28] = Int(1); f[38] = Int(1); f[40] = Int(1);
        return Build(data => Graph(data, Object(0x1F8, f)));
    }

    internal static RawMessage SaleResult(ulong owner, uint ordinal) => Call(0x820F0009, Build(data =>
    {
        Identity(data, owner); Integer(data, ordinal); Identity(data, 0);
    }));

    internal static RawMessage ItemRemoved(ulong item) => Call(0x820E0058, Build(data => Identity(data, item)));

    /// <summary>
    /// The game's equip (0x820E0051) or unequip (0x820E0056) acknowledgement in the layout of the real 2002 client's own
    /// equip request (recorded in server.log): the 18-word InvEquipDesc (the item, the slot, the owner twice, the state
    /// word, the error word 0, the slots taken, the actual slot and, for an item that goes back to the pack, its pack
    /// position) and the 6-word EquipItemProfile. Field meanings and the state words (0xCE main hand, 0x8E off hand, 0x9E
    /// unworn) come from Pyrealium's retail captures and AC2RE's InvEquipDesc; the 2002 layout is that one without the
    /// "precluded slots" word. The profile is sent as the client itself sends it, all zero: which of the later client's
    /// seven profile words the 2002 client lacks is not recorded anywhere, and a misplaced hand location would be worse
    /// than none. Without this acknowledgement the game does not finish the equip or draw the slot.
    /// </summary>
    /// <param name="bagPosition">For an unequip, where the item goes in the pack.</param>
    /// <param name="leavesPackAt">For an equip, where the item is in the game's pack list when this arrives (word 17, the
    /// game's own request carries it there too). The 2002 game's EquipItem_Done (CInventorySystem fn 0xC) takes the item out
    /// of its pack list itself and refuses the equip ("Client and server contents lists out of synch", error 1050) when the
    /// position it found the item at is not this word. Null leaves the word 0, as equip styles A-C always sent it.</param>
    internal static RawMessage HandEquipment(ulong owner, SavedItem item, uint slot, uint otherHands, bool equipped, uint bagPosition, uint? leavesPackAt = null)
    {
        var f = new uint[EquipmentRequest.DescriptorWords];
        f[1] = 2; f[2] = 1;
        f[3] = (uint)item.Id; f[4] = (uint)(item.Id >> 32);
        f[6] = slot;
        foreach (var at in new[] { 7, 9 }) { f[at] = (uint)owner; f[at + 1] = (uint)(owner >> 32); }
        f[11] = equipped ? (slot == 0x40 ? 0xCEu : slot == 0x80 ? 0x8Eu : 0xEu) : 0x9Eu;
        f[13] = slot | otherHands; f[14] = slot;
        var tags = new byte[] { 2, 1, 2, 0x84, 0xCD, 2, 4, 0x84, 0xCD, 0x84, 0xCD, 2, 2, 2, 4, 0x82, 0xCD, 2 };
        if (!equipped)
        {
            // UnEquipItem_Done (fn 0x14) inserts the item into the pack list at word 17 (copied into the move's
            // destination by InvMoveDesc fn 0x5); word 5 is where the game's own unequip request names it.
            f[5] = bagPosition; f[17] = bagPosition;
            if (bagPosition != 0) { tags[5] = 4; tags[17] = 4; }
        }
        else if (leavesPackAt is { } position) { f[17] = position; tags[17] = 4; }
        var root = Object(0x1F6, f.Select((value, index) => (value, tags[index])).ToArray());
        var profile = Enumerable.Repeat((0u, (byte)2), EquipmentRequest.ProfileWords).ToArray();
        return Call(equipped ? 0x820E0051u : 0x820E0056u, Build(data => Graph(data, root, Object(0x1F5, profile))));
    }

    /// <summary>
    /// The usage reply (<c>WM_Usage</c> 0x21, the call portals and NPCs are answered with) for an item used from the pack or
    /// the paperdoll. The 2002 game marks an item it sends a use request for as busy, an hourglass over its icon
    /// (CUsageSystem fn 0x4, state 0x40000005); only this reply's handler (CPlayer fn 0x7D, CUsageSystem fn 0xA) sets it
    /// back to normal, for the item in UsageDesc words 2-3 and any target in words 9-10. The descriptor is the one the game
    /// sends with its own request: the 20 words and their tags, and the StringInfo word 0 refers to. Word 11 is the error (0)
    /// and word 17 the flags: the game's 0x13C plus 0x80, which UsageDesc fn 0x1B reads as "no message", since the server
    /// says in chat what the use did.
    /// </summary>
    internal static RawMessage ItemUsed(ulong user, ulong item, ulong target = 0)
    {
        var f = Enumerable.Repeat(Int(0), 20).ToArray();
        f[0] = Ref(2); f[1] = Ref(Null);
        f[2] = ((uint)item, 0x84); f[3] = ((uint)(item >> 32), 0xCD);
        f[4] = Ref(Null);
        f[6] = ((uint)user, 0x84); f[7] = ((uint)(user >> 32), 0xCD);
        f[8] = (0xBF800000, 3);
        f[9] = ((uint)target, 0x82); f[10] = ((uint)(target >> 32), 0xCD);
        f[12] = (0, 0x82); f[13] = (0, 0xCD);
        f[15] = Ref(Null);
        f[17] = Int(0x13C | 0x80);
        return Call(0x82160021, Build(data => Graph(data, Object(0x245, f), Native(0x6A, 0x4E1AEC40, 0x25000014, 0))));
    }

    /// <summary>The death notice the game shows (<c>WM_Death</c> 0x2B): a literal reason.</summary>
    internal static RawMessage DeathNotice(string reason) => Call(0x8207002B, Build(data => Text(data, reason)));

    /// <summary>The death flag (<c>WM_Death</c> 0x33): locks the player's interface while dead, which is also what offers Resurrect, and unlocks it again.</summary>
    internal static RawMessage LockPlayer(bool dead) => Call(0x82070033, Build(data => Integer(data, dead ? 1u : 0u)));

    /// <summary>
    /// Freezes or frees the player's own movement (<c>WM_Player</c> 0x21, AC2RE SetMovementFrozenCEvt: one flag). The 2002 game has
    /// it (WM_Player fn 0x21 calls CPlayer fn 0x81, which sets gmEntity fn 0x78) and nothing in its own scripts calls it, so only the
    /// server freezes or frees. The retail server frees the player at the end of every resurrection; 0.4.51 does the same, so a
    /// resurrected player can always move again (your "let the player move after resurrection").
    /// </summary>
    internal static RawMessage MovementFrozen(bool frozen) => Call(0x82120021, Build(data => Integer(data, frozen ? 1u : 0u)));

    /// <summary>
    /// One of the loot window's id lists: a one-object graph of the native id list 0x3B, the same list Initialize sends
    /// for the backpack: [5][1][1][0x44000100][0][0xFFFF003B][count][count ids][0]. The closing 0 is the field count
    /// <see cref="Graph"/> writes after every native payload; until 0.4.16 this list carried a second one, which the game
    /// read as the start of the next argument, so it could not unpack the reply and never opened the window.
    /// </summary>
    private static void LootList(AC2Writer data, IEnumerable<ulong> itemIds)
    {
        var ids = itemIds.Take(33).ToArray();
        if (ids.Length > 32) throw new InvalidDataException("A corpse cannot display more than 32 items.");
        var values = new List<uint> { (uint)ids.Length };
        foreach (var id in ids) { values.Add((uint)id); values.Add((uint)(id >> 32)); }
        Graph(data, Native(0x3B, values.ToArray()));
    }

    internal static RawMessage Selection(ulong id, uint health, uint maximum, uint vigor = 0, uint maxVigor = 0) =>
        Call(0x8212002C, Build(data =>
        {
            Graph(data, Native(0xAB, 0x40000001, health, 0, maximum, vigor, 0, maxVigor));
            Identity(data, id);
        }));

    internal static void SendVitals(Connection client, SavedCharacter character)
    {
        foreach (var (key, value) in new (uint, uint)[] {
            (0x100, character.RawHealth), (0x101, character.RawVigor),
            (0x102, character.Health), (0x103, character.Vigor),
            (0x107, character.HealthCap), (0x108, character.VigorCap), (0x12E, character.Level), (0xC1C, character.Gold) })
            client.Send(new RawMessage(0x10069, OrderingType.PRIVATE_ORDERED,
                Build(data => { data.Write(key); data.Write(value); })));
    }

    /// <summary>
    /// Total and available experience (stats 300 and 301): as 64-bit numbers (0x100D4), which the experience bar reads, and as
    /// the 32-bit numbers the 2002 game also has under the same keys (later clients call them "OBSOLETE_TotalXP/AvailableXP";
    /// the 2002 skills window asks its own script for the experience it may spend), capped at the largest 32-bit number.
    /// </summary>
    internal static void SendExperience(Connection client, SavedCharacter character)
    {
        foreach (var (key, value) in new (uint, ulong)[] {
            (0x12C, character.Experience), (0x12D, character.AvailableExperience) })
        {
            client.Send(new RawMessage(0x100D4, OrderingType.PRIVATE_ORDERED,
                Build(data => { data.Write(key); data.Write(value); })));
            client.Send(new RawMessage(0x10069, OrderingType.PRIVATE_ORDERED,
                Build(data => { data.Write(key); data.Write((uint)Math.Min(value, uint.MaxValue)); })));
        }
    }
}
