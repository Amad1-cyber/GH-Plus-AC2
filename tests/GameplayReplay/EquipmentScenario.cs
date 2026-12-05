using System.Text.Json;

namespace GameplayReplay;

/// <summary>
/// Equipping and unequipping through the real request layout: a weapon swap puts the old weapon in the bag slot the new
/// one came from, a second player sees every change, bad requests are refused without changing anything, the saved
/// items follow along, and the equipment survives leaving and re-entering the world.
/// </summary>
internal static class EquipmentScenario
{
    private const uint Main = 0x40, Off = 0x80;

    private sealed record Saved(ulong Id, string Name, uint Mask, uint Equipped, uint Entity);

    /// <summary>The character's saved items in saved order. The server writes through a temporary file, so a read can briefly collide.</summary>
    private static List<Saved> ReadItems(string dataPath, string character)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(dataPath));
                var c = doc.RootElement.EnumerateArray().FirstOrDefault(x => x.GetProperty("Name").GetString() == character);
                if (c.ValueKind != JsonValueKind.Object) return [];
                return c.GetProperty("Items").EnumerateArray().Select(i => new Saved(i.GetProperty("Id").GetUInt64(),
                    i.GetProperty("Name").GetString()!, i.GetProperty("Mask").GetUInt32(), i.GetProperty("Equipped").GetUInt32(),
                    i.GetProperty("Entity").GetUInt32())).ToList();
            }
            catch (IOException) when (attempt < 10) { Thread.Sleep(100); }
        }
    }

    public static int Run(int port, string dataPath, string? gameDirectory = null)
    {
        var failures = 0;
        using var icons = gameDirectory is null ? null : new ItemIcons(gameDirectory);
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        void Note(string what) => Console.WriteLine($"      {what}");

        using var a = new ReplayClient(port);
        using var b = new ReplayClient(port);
        void Settle(double seconds)
        {
            var until = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < until) { a.Collect(0.05); b.Collect(0.05); }
        }
        bool WaitBoth(Func<bool> done, double timeout)
        {
            var until = DateTime.UtcNow.AddSeconds(timeout);
            while (true)
            {
                if (done()) return true;
                if (DateTime.UtcNow >= until) return false;
                a.Collect(0.05); b.Collect(0.05);
            }
        }

        // The layout the real 2002 game sends (recorded from a play session). The server rejected every request in it until
        // 0.4.5 because it had been written for a later client's 19-word descriptor.
        Check(Wire.RecordedEquipRequest.Length == 172 &&
              Wire.EquipmentRequest(true, 0x2000000000000001UL, 0x8180000000000103UL, 0x40, 0, graphId: 0x2E1B).SequenceEqual(Wire.RecordedEquipRequest),
            "the test's equip request is byte for byte what the real 2002 game sent (172 bytes: an 18-word descriptor and a 6-word profile)");
        var login = a.Connect() ?? b.Connect();
        Check(login is null, "two clients log in" + (login is null ? "" : $": {login}"));
        if (login is not null) return 1;
        var idA = a.CreateCharacter("Equipa"); var idB = b.CreateCharacter("Equipb");
        Check(idA.id != 0 && idB.id != 0, "two characters are created");
        if (idA.id == 0 || idB.id == 0) return 1;
        Check(a.EnterWorld(idA) && b.EnterWorld(idB), "both enter the world");
        a.SceneRenderingComplete(); Settle(1.2);
        b.SceneRenderingComplete();
        bool Owns(ulong item, AC2RE.Definitions.InstanceId who) => ((item >> 8) & 0xFFFFFFFF) == (who.id & 0xFFFFFFFF);
        IEnumerable<ulong> ItemsOf(IEnumerable<byte[]> messages, AC2RE.Definitions.InstanceId who) =>
            Wire.CreatedIds(messages, 0x8180).Where(i => Owns(i, who));
        Check(WaitBoth(() => ItemsOf(b.Transcript, idA).Any(), 4), "B is shown A's equipped weapon");
        Settle(1.0);

        // ---- what the character starts with ------------------------------------------------------------
        var items = ReadItems(dataPath, "Equipa");
        var bow = items.FirstOrDefault(i => i.Equipped == Main);
        var bagAtStart = items.Where(i => i.Equipped == 0).ToList();
        var sword = bagAtStart.FirstOrDefault(i => (i.Mask & Main) != 0 && (i.Mask & Off) != 0);
        var staff = bagAtStart.FirstOrDefault(i => (i.Mask & Off) == 0);
        Check(bow is not null && sword is not null && staff is not null && items.Count == 3,
            $"the character starts with a worn main-hand weapon ({bow?.Name}), a one-or-two-handed weapon in the bag ({sword?.Name}) and a main-hand-only one ({staff?.Name})");
        if (bow is null || sword is null || staff is null) return 1;
        var starterIds = ItemsOf(a.Transcript, idA).ToHashSet();
        Check(starterIds.SetEquals(items.Select(i => i.Id)), "A is sent all three of its items on entering");
        var bShownAtStart = ItemsOf(b.Transcript, idA).ToHashSet();
        Check(bShownAtStart.SetEquals([bow.Id]), "B is shown only the weapon A wears, not what is in the bag");
        if (icons is not null)
        {
            // The game draws the pack icon from the icon the item's own definition names; without it the slot shows an hourglass.
            var (ownChecked, ownWrong) = icons.Verify(a.Transcript, 0x8180);
            Check(ownChecked >= 3 && ownWrong == 0, $"every item sent to its owner carries the icon its installed definition names ({ownChecked} item packets)");
            var (seenChecked, seenWrong) = icons.Verify(b.Transcript.Where(p => p.Length >= 12 && Owns(BitConverter.ToUInt64(p, 4), idA)), 0x8180);
            Check(seenChecked >= 1 && seenWrong == 0, $"so does the weapon another player is shown ({seenChecked} item packet)");
        }

        List<Saved> Bag() => ReadItems(dataPath, "Equipa").Where(i => i.Equipped == 0).ToList();
        // The holding location the server saved for an item (its definition's main one: 1 the right hand, 2 the left).
        uint HandOf(ulong id)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(dataPath));
            var c = doc.RootElement.EnumerateArray().First(x => x.GetProperty("Name").GetString() == "Equipa");
            var item = c.GetProperty("Items").EnumerateArray().First(i => i.GetProperty("Id").GetUInt64() == id);
            return item.TryGetProperty("Hand", out var hand) ? hand.GetUInt32() : 1;
        }
        Saved Item(ulong id) => ReadItems(dataPath, "Equipa").Single(i => i.Id == id);
        string Describe(IEnumerable<Saved> list) => string.Join(", ", list.Select(i => $"{i.Name}:{(i.Equipped == 0 ? "bag" : "0x" + i.Equipped.ToString("X"))}"));

        // ---- a valid swap ------------------------------------------------------------------------------
        var swordIndex = bagAtStart.IndexOf(sword);
        // The lifetime stamp each of A's items was last sent with, before anything changes.
        Dictionary<ulong, uint> StampsSent(IEnumerable<byte[]> messages, AC2RE.Definitions.InstanceId who) => Wire.ItemEvents(messages, 0x8180)
            .Where(e => e.Kind == "create" && Owns(e.Id, who)).GroupBy(e => e.Id).ToDictionary(g => g.Key, g => g.Last().Detail);
        var stampsBefore = StampsSent(a.Transcript, idA);
        // The default (style D, since 0.4.16) leaves moving the items to the game: its own pack list holds what the server
        // last told it (Initialize sends the bag in saved order) and must end each change holding the saved bag.
        List<ulong> GamePack() => Bag().Select(i => i.Id).ToList();
        void GameKeepsUp(List<ulong> before, string what)
        {
            var pack = before.ToList();
            var problem = Wire.ApplyToPack(pack, Wire.EquipAcks(a.Inbox));
            var saved = GamePack();
            string Ids(IEnumerable<ulong> ids) => string.Join(",", ids.Select(i => $"{i & 0xFF:X}"));
            Check(problem is null && pack.SequenceEqual(saved),
                $"{what}: the game's own pack list, moved the way its scripts move it, ends up as the saved bag" +
                (problem is not null ? $" ({problem})" : pack.SequenceEqual(saved) ? "" : $" (game {Ids(pack)}, saved {Ids(saved)})"));
        }
        var packBefore = GamePack();
        a.Drain(); b.Drain();
        var swap = Wire.EquipmentRequest(true, idA.id, sword.Id, Main, (uint)swordIndex);
        a.Script(Wire.EquipRequest, swap);
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains($"Equipped {sword.Name}."), 3), $"equipping {sword.Name} in the main hand is confirmed in chat");
        Settle(0.4);
        // A swap is two acknowledgements: the weapon going back to the pack (unequip) first, then the one going into the hand
        // (equip). The game keys its worn list by hand and does not record an item put into a hand that is still held.
        var reply = Wire.EquipmentReplies(a.Inbox).ToList();
        Check(reply.Select(r => (r.Function, r.Error)).SequenceEqual([(Wire.UnequipReply, 0u), (Wire.EquipReply, 0u)]),
            "the swap is answered with an unequip acknowledgement, then an equip one, both with error 0");
        var acks = Wire.EquipAcks(a.Inbox).ToList();
        Check(acks.Count == 2 && acks.All(x => x.WellFormed), "both acknowledgements are the game's two-object descriptor, not an echo of the request");
        if (acks.Count == 2 && acks.All(x => x.WellFormed))
        {
            Check(acks[1].Item == sword.Id && acks[1].Owner == idA.id && acks[1].Slot == Main && acks[1].State == 0xCE && acks[1].OtherHands == 0,
                "the equip one names the item, its owner, the main-hand slot, the worn state and no other hand");
            Check(acks[0].Item == bow.Id && acks[0].Slot == Main && acks[0].State == 0x9E && acks[0].PackPosition == (uint)swordIndex && acks[0].PackSlot == (uint)swordIndex,
                $"the unequip one names the weapon going back, the unworn state and the pack position it goes to ({swordIndex}, words 5 and 17)");
            Check(acks[1].PackSlot == (uint)swordIndex + 1,
                $"the equip one names where the game has {sword.Name} by then: position {swordIndex + 1}, behind the weapon just put in front of it (word 17 is {acks[1].PackSlot})");
            Check(acks.All(x => x.ProfileEmpty), "the profile object is sent as the 2002 client itself sends it, six zero words");
        }
        GameKeepsUp(packBefore, "the swap");
        Check(!Wire.Calls(a.Inbox).Any(c => c.Function == Wire.InitializeCall), "the inventory is not re-initialised by an equipment change");
        Check(!Wire.DestroyedIds(a.Inbox).Any() && !ItemsOf(a.Inbox, idA).Any(),
            "nothing is destroyed or created again for A: the game moves the items itself, so its pack shows the change at once");
        Check(!Wire.ItemUses(a.Inbox).Any(), "a dragged equip gets no usage reply (a double-click is a use, and gets one)");
        // The weapons' models (0.4.51, style E): the 2002 game's scripts move the items between its lists but not the 3D model,
        // so the one leaving the hand is taken out of it and the one entering is put into it, each before its acknowledgement,
        // as the retail server does it (your "the weapons are not showing").
        var swapOrder = Wire.ItemEvents(a.Inbox, 0x8180).Select(e => (e.Kind, e.Id)).ToList();
        Check(swapOrder.SequenceEqual([("deparent", bow.Id), ("ack", bow.Id), ("parent", sword.Id), ("ack", sword.Id)]),
            "the default style takes the old weapon's model out of the hand and puts the new one in, each just before its acknowledgement (" +
            string.Join(", ", swapOrder.Select(e => $"{e.Kind} {e.Id & 0xFF:X}")) + ")");
        var swapParents = Wire.Parentings(a.Inbox).ToList();
        Check(swapParents.Count == 2 && swapParents.All(x => x.WellFormed && x.Holder == idA.id && x.ItemStamp == stampsBefore.GetValueOrDefault(x.Item) &&
                                                             x.PositionStamp > 0),
            "both are the retail layout, name A as the holder and the lifetime stamps A's game knows, with a position stamp newer than the object's first (0)");
        Check(swapParents.Count == 2 && swapParents[1].Location == HandOf(sword.Id) && swapParents[1].Orientation == 0,
            $"the new weapon hangs at its own holding location ({HandOf(sword.Id)}), default orientation");
        Check(!Wire.Parentings(b.Inbox).Any(), "B is not sent parent changes: it is shown the weapon created again in the hand");
        Check(Wire.DestroyedIds(b.Inbox).ToHashSet().SetEquals([bow.Id]) && ItemsOf(b.Inbox, idA).ToHashSet().SetEquals([sword.Id]),
            "B sees the old weapon removed and the new one shown");
        Check(Wire.ItemEvents(b.Inbox, 0x8180).Where(e => e.Kind == "destroy").All(e => e.Id != bow.Id || e.Detail == stampsBefore[bow.Id]) &&
              StampsSent(b.Inbox, idA).GetValueOrDefault(sword.Id) == stampsBefore.GetValueOrDefault(sword.Id),
            "B is told the lifetime stamps A's game knows (nothing was re-created)");
        Check(!Wire.Chats(b.Inbox).Any(t => t.StartsWith("Equipped")), "B is not told what A equipped");
        var afterSwap = ReadItems(dataPath, "Equipa");
        Check(Item(sword.Id).Equipped == Main && Item(bow.Id).Equipped == 0 && Item(staff.Id).Equipped == 0,
            $"saved: the new weapon is worn and the old one is in the bag ({Describe(afterSwap)})");
        Check(Bag().FindIndex(i => i.Id == bow.Id) == swordIndex,
            $"the old weapon takes the bag slot the new one came from (slot {swordIndex})");

        // ---- refusals: the server must change nothing --------------------------------------------------
        void Refused(string what, uint function, byte[] request, string chat, uint answer)
        {
            var before = ReadItems(dataPath, "Equipa");
            a.Drain(); b.Drain();
            a.Script(function, request);
            var heard = WaitBoth(() => Wire.Chats(a.Inbox).Contains(chat), 3);
            Settle(0.4);
            var replies = Wire.EquipmentReplies(a.Inbox).ToList();
            Check(heard && replies.Count == 1 && replies[0].Function == answer && replies[0].Error == Wire.EquipRefused,
                $"{what}: refused with \"{chat}\" and error {Wire.EquipRefused}");
            Check(!Wire.CreatedIds(a.Inbox, 0x8180).Any() && !Wire.DestroyedIds(a.Inbox).Any() &&
                  !Wire.CreatedIds(b.Inbox, 0x8180).Any() && !Wire.DestroyedIds(b.Inbox).Any(),
                $"{what}: no item is created or removed for either player");
            Check(ReadItems(dataPath, "Equipa").SequenceEqual(before), $"{what}: the saved items are unchanged");
        }
        var bagNow = Bag();
        var staffIndex = bagNow.FindIndex(i => i.Id == staff.Id);
        Refused("equipping from the wrong bag position", Wire.EquipRequest,
            Wire.EquipmentRequest(true, idA.id, staff.Id, Main, (uint)(staffIndex == 0 ? 1 : 0)),
            "That item cannot be equipped in the requested slot.", Wire.EquipReply);
        Refused("equipping into a slot the item does not fit", Wire.EquipRequest,
            Wire.EquipmentRequest(true, idA.id, staff.Id, Off, (uint)staffIndex),
            "That item cannot be equipped in the requested slot.", Wire.EquipReply);
        Refused("equipping what is already worn", Wire.EquipRequest,
            Wire.EquipmentRequest(true, idA.id, sword.Id, Main, 0),
            "That item cannot be equipped in the requested slot.", Wire.EquipReply);
        Refused("equipping a weapon into a ring slot", Wire.EquipRequest,
            Wire.EquipmentRequest(true, idA.id, staff.Id, 0x100, (uint)staffIndex),
            "That item cannot be equipped in the requested slot.", Wire.EquipReply);
        Refused("equipping into a slot the game does not have", Wire.EquipRequest,
            Wire.EquipmentRequest(true, idA.id, staff.Id, 0x800, (uint)staffIndex),
            "That is not an equipment slot.", Wire.EquipReply);
        Refused("equipping in another player's name", Wire.EquipRequest,
            Wire.EquipmentRequest(true, idB.id, staff.Id, Main, (uint)staffIndex),
            "You can only change your own equipment.", Wire.EquipReply);
        var itemOfB = ItemsOf(b.Transcript, idB).First();
        Refused("equipping another player's item", Wire.EquipRequest,
            Wire.EquipmentRequest(true, idA.id, itemOfB, Main, 0),
            "That item is not in your inventory.", Wire.EquipReply);
        Refused("unequipping from the wrong slot", Wire.UnequipRequest,
            Wire.EquipmentRequest(false, idA.id, sword.Id, Off, 0),
            "That item is not equipped in the requested slot.", Wire.UnequipReply);
        Refused("unequipping something that is in the bag", Wire.UnequipRequest,
            Wire.EquipmentRequest(false, idA.id, bow.Id, Main, 0),
            "That item is not equipped in the requested slot.", Wire.UnequipReply);
        Refused("unequipping to a bag position past the end", Wire.UnequipRequest,
            Wire.EquipmentRequest(false, idA.id, sword.Id, Main, (uint)bagNow.Count + 1),
            "That item is not equipped in the requested slot.", Wire.UnequipReply);

        // A request that is not a well-formed one is not answered as an equip at all, and does not harm the next one.
        var unreadable = new (string What, uint Function, byte[] Request)[]
        {
            ("garbage", Wire.EquipRequest, new byte[100]),
            ("a slot that is not a single bit", Wire.EquipRequest, Wire.EquipmentRequest(true, idA.id, staff.Id, 0xC0, (uint)staffIndex)),
            ("a bag position beyond the pack", Wire.EquipRequest, Wire.EquipmentRequest(true, idA.id, staff.Id, Main, (uint)MODAC2.Server.Backpack.Capacity)),
            ("a truncated request", Wire.UnequipRequest, Wire.EquipmentRequest(false, idA.id, sword.Id, Main, 1)[..120]),
        };
        foreach (var (what, function, request) in unreadable)
        {
            var before = ReadItems(dataPath, "Equipa");
            a.Drain(); b.Drain();
            a.Script(function, request);
            Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains("The inventory request could not be read."), 3), $"{what}: reported as unreadable");
            Settle(0.3);
            Check(!Wire.EquipmentReplies(a.Inbox).Any() && ReadItems(dataPath, "Equipa").SequenceEqual(before),
                $"{what}: no equip reply is sent and nothing changes");
        }

        // ---- unequip, then equip again ------------------------------------------------------------------
        a.Drain(); b.Drain();
        const uint put = 1; // between the two items now in the bag (the old weapon and the staff)
        Check(Bag().Count == 2, "the bag holds two items before the unequip");
        packBefore = GamePack();
        a.Script(Wire.UnequipRequest, Wire.EquipmentRequest(false, idA.id, sword.Id, Main, put));
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains($"Unequipped {sword.Name}."), 3), $"unequipping {sword.Name} is confirmed in chat");
        Settle(0.4);
        reply = Wire.EquipmentReplies(a.Inbox).ToList();
        Check(reply.Count == 1 && reply[0].Function == Wire.UnequipReply && reply[0].Error == 0, "the unequip request is answered with error 0");
        Check(Wire.EquipAcks(a.Inbox).FirstOrDefault().PackSlot == put, $"naming the pack position the game is to put the weapon at ({put})");
        GameKeepsUp(packBefore, "the unequip");
        Check(!Wire.DestroyedIds(a.Inbox).Any() && !ItemsOf(a.Inbox, idA).Any(), "A has nothing removed or sent again");
        var unequipParents = Wire.Parentings(a.Inbox).ToList();
        Check(unequipParents.Count == 1 && !unequipParents[0].Attach && unequipParents[0].WellFormed && unequipParents[0].Item == sword.Id &&
              unequipParents[0].Holder == idA.id && unequipParents[0].PositionStamp > swapParents.LastOrDefault().PositionStamp &&
              Wire.ItemEvents(a.Inbox, 0x8180).Select(e => e.Kind).SequenceEqual(["deparent", "ack"]),
            "the unequip takes the sword's model out of the hand before its acknowledgement, with a newer position stamp");
        Check(Wire.DestroyedIds(b.Inbox).ToHashSet().SetEquals([sword.Id]) && !ItemsOf(b.Inbox, idA).Any(),
            "B sees the weapon removed and nothing shown in its place");
        Check(Item(sword.Id).Equipped == 0 && Bag().FindIndex(i => i.Id == sword.Id) == (int)put,
            $"saved: the weapon is in the bag at position {put}");

        a.Drain(); b.Drain();
        packBefore = GamePack();
        var bowIndex = Bag().FindIndex(i => i.Id == bow.Id);
        a.Script(Wire.EquipRequest, Wire.EquipmentRequest(true, idA.id, bow.Id, Main, (uint)bowIndex));
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains($"Equipped {bow.Name}."), 3), $"equipping {bow.Name} into the empty main hand is confirmed");
        Settle(0.4);
        Check(Wire.EquipAcks(a.Inbox).Select(x => (x.Function, x.PackSlot)).SequenceEqual([(Wire.EquipReply, (uint)bowIndex)]),
            $"one equip acknowledgement, naming the bow's pack position ({bowIndex})");
        GameKeepsUp(packBefore, "equipping into an empty hand");
        Check(Wire.ItemEvents(a.Inbox, 0x8180).Select(e => (e.Kind, e.Id)).SequenceEqual([("parent", bow.Id), ("ack", bow.Id)]) &&
              Wire.Parentings(a.Inbox).All(x => x.WellFormed && x.Location == HandOf(bow.Id) && x.PositionStamp > 1),
            $"equipping into an empty hand puts the bow's model there first (holding location {HandOf(bow.Id)}), nothing taken out");
        Check(Wire.DestroyedIds(b.Inbox).Count() == 0 && ItemsOf(b.Inbox, idA).ToHashSet().SetEquals([bow.Id]),
            "B is shown the weapon and sees nothing removed (the hand was empty)");
        Check(Item(bow.Id).Equipped == Main, "saved: the bow is worn again");

        a.Drain(); b.Drain();
        packBefore = GamePack();
        a.Script(Wire.UnequipRequest, Wire.EquipmentRequest(false, idA.id, bow.Id, Main, uint.MaxValue));
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains($"Unequipped {bow.Name}."), 3), "unequip accepts the native automatic pack destination (-1)");
        Check(Wire.EquipAcks(a.Inbox).Any(x => x.Item == bow.Id && x.PackSlot == (uint)packBefore.Count), "the acknowledgement gives the concrete last pack slot");
        GameKeepsUp(packBefore, "unequipping to the automatic destination");
        a.Drain(); b.Drain();
        a.Script(Wire.EquipRequest, Wire.EquipmentRequest(true, idA.id, bow.Id, Main, (uint)Bag().FindIndex(i => i.Id == bow.Id)));
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains($"Equipped {bow.Name}."), 3), "the weapon returned to the pack can be re-equipped immediately");

        // ---- the off hand --------------------------------------------------------------------------------
        a.Drain(); b.Drain();
        packBefore = GamePack();
        a.Script(Wire.EquipRequest, Wire.EquipmentRequest(true, idA.id, sword.Id, Off, (uint)Bag().FindIndex(i => i.Id == sword.Id)));
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains($"Equipped {sword.Name}."), 3), $"equipping {sword.Name} in the off hand is confirmed");
        Settle(0.4);
        GameKeepsUp(packBefore, "equipping the off hand");
        var offParent = Wire.Parentings(a.Inbox).ToList();
        var swordPut = offParent.Where(p => p.Item == sword.Id).ToList(); var bowMoved = offParent.Where(p => p.Item == bow.Id).ToList();
        // 0.4.66 (your "solve shield and weapons to be individual and not glued to each other"): the two hands never share a place.
        // The off-hand sword goes to the left hand (its secondary location); the bow, which the data holds at the left hand too (its
        // primary), moves to the right, for A and for B, who sees it.
        Check(offParent.Select(p => (p.Item, p.Attach)).SequenceEqual([(bow.Id, false), (sword.Id, true), (bow.Id, true)]) &&
              offParent.All(p => p.WellFormed) && swordPut[0].Location == 2 && bowMoved[1].Location == 1 &&
              Wire.Parentings(b.Inbox).Where(p => p.Item == bow.Id).Select(p => (p.Attach, p.Location)).SequenceEqual([(false, 0u), (true, 1u)]),
            $"the off-hand sword's model goes to the left hand (location {swordPut.FirstOrDefault().Location}) and the bow, held at the left hand " +
            $"by the data too, releases the left anchor before being moved to the right (location {bowMoved.LastOrDefault().Location}) for both players");
        Check(Item(sword.Id).Equipped == Off && Item(bow.Id).Equipped == Main, $"saved: both hands are filled ({Describe(ReadItems(dataPath, "Equipa"))})");
        Check(ItemsOf(b.Inbox, idA).ToHashSet().SetEquals([sword.Id]), "B is shown the off-hand item as well");

        // ---- double-clicking in the pack ------------------------------------------------------------------
        // The real game sends a use request for a double-click on a pack item (it answered "This item's effect is not
        // supported" before): using a weapon from the pack wields it, swapping with what is held in that hand.
        a.Drain(); b.Drain();
        packBefore = GamePack();
        a.Script(Wire.UseRequest, Wire.UseObject(staff.Id, idA.id));
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains($"Equipped {staff.Name}."), 3), $"using {staff.Name} from the pack wields it");
        Settle(0.4);
        Check(!Wire.Chats(a.Inbox).Any(t => t.Contains("not supported")), "it is not answered as an unsupported item");
        Check(Item(staff.Id).Equipped == Main && Item(bow.Id).Equipped == 0 && Item(sword.Id).Equipped == Off,
            $"saved: the staff is in the main hand, the bow went to the pack, the off hand is untouched ({Describe(ReadItems(dataPath, "Equipa"))})");
        Check(Wire.DestroyedIds(b.Inbox).ToHashSet().SetEquals([bow.Id]) && ItemsOf(b.Inbox, idA).ToHashSet().SetEquals([staff.Id]),
            "B sees the bow removed and the staff shown");
        var useAcks = Wire.EquipAcks(a.Inbox).ToList();
        Check(useAcks.Count == 2 && useAcks.All(x => x.WellFormed) && useAcks[1].Function == Wire.EquipReply && useAcks[1].Item == staff.Id &&
              useAcks[1].OtherHands == Off && useAcks[0].Function == Wire.UnequipReply && useAcks[0].Item == bow.Id,
            "a use is acknowledged exactly as an equip request is, naming the off hand that stays occupied");
        GameKeepsUp(packBefore, "the double-click swap");
        Check(Wire.ItemEvents(a.Inbox, 0x8180).Where(e => e.Kind is "parent" or "deparent").Select(e => (e.Kind, e.Id))
                  .SequenceEqual([("deparent", bow.Id), ("parent", staff.Id)]),
            "the double-click swap moves the models too: the bow out of the hand, the staff into it");
        // The game puts an hourglass over an item it sends a use request for, and only the usage reply takes it off.
        var uses = Wire.ItemUses(a.Inbox).ToList();
        Check(uses.Count == 1 && uses[0].WellFormed && uses[0].Item == staff.Id && uses[0].User == idA.id && uses[0].Target == 0 &&
              uses[0].Error == 0 && (uses[0].Flags & 0x80) != 0,
            "the use is finished with one usage reply naming the staff, error 0 and the no-message flag, which takes the hourglass off it" +
            (uses.Count == 1 ? $" (flags 0x{uses[0].Flags:X})" : $" ({uses.Count} replies)"));
        var callOrder = Wire.Calls(a.Inbox).Select(c => c.Function).ToList();
        Check(callOrder.LastIndexOf(Wire.EquipReply) >= 0 && callOrder.IndexOf(Wire.UsedCall) > callOrder.LastIndexOf(Wire.EquipReply),
            "it comes after the acknowledgements, so the game finds the staff in the hand when it clears it");
        a.Drain(); b.Drain();
        a.Script(Wire.UseRequest, Wire.UseObject(staff.Id, idA.id));
        // Since 0.4.39 double-clicking something worn takes it off, into the pack (your "moving equipment back to inventory").
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains($"Unequipped {staff.Name}."), 3), "double-clicking the worn staff takes it off, into the pack");
        Settle(0.3);
        Check(Wire.ItemUses(a.Inbox).Any(u => u.WellFormed && u.Item == staff.Id && u.Error == 0),
            "and finishes the use, so the staff does not keep an hourglass");
        a.Drain(); b.Drain();
        a.Script(Wire.UseRequest, Wire.UseObject(staff.Id, idA.id));
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains($"Equipped {staff.Name}."), 3), "double-clicked again in the pack, it is wielded again");
        Settle(0.3);

        // ---- the other three ways of answering an equip (@equipstyle), for comparing them in the real game --------------
        // Now: the staff is in the main hand, the sword in the off hand, the bow in the bag.
        a.Drain(); b.Drain();
        a.Script(Wire.SayRequest, Wire.Text("@equipstyle B"));
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Any(t => t.StartsWith("Equip style B:")), 3), "@equipstyle B is confirmed in chat");
        a.Drain(); b.Drain();
        var stampsB = StampsSent(a.Transcript, idA);
        var bowAt = Bag().FindIndex(i => i.Id == bow.Id);
        a.Script(Wire.EquipRequest, Wire.EquipmentRequest(true, idA.id, bow.Id, Main, (uint)bowAt));
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains($"Equipped {bow.Name}."), 3), $"style B: equipping {bow.Name} over the staff is confirmed");
        Settle(0.4);
        Check(Wire.ItemEvents(a.Inbox, 0x8180).Select(e => (e.Kind, e.Id)).SequenceEqual(
                [("destroy", bow.Id), ("create", bow.Id), ("ack", bow.Id), ("destroy", staff.Id), ("create", staff.Id), ("ack", staff.Id)]),
            "style B tells the weapon entering the hand first, then the one leaving it, each destroyed, created again and acknowledged");
        var newB = StampsSent(a.Inbox, idA);
        Check(new[] { bow.Id, staff.Id }.All(i => newB.GetValueOrDefault(i) != 0 && newB[i] != stampsB[i]), "style B also gives both items new lifetime stamps");
        Check(Item(bow.Id).Equipped == Main && Item(staff.Id).Equipped == 0 && Bag().FindIndex(i => i.Id == staff.Id) == bowAt,
            "style B saves the same result: the bow worn, the staff in the bow's old bag slot");
        Check(Wire.DestroyedIds(b.Inbox).ToHashSet().SetEquals([staff.Id]) && ItemsOf(b.Inbox, idA).ToHashSet().SetEquals([bow.Id]),
            "style B: the second player sees the same as in the other styles");

        a.Drain(); b.Drain();
        a.Script(Wire.SayRequest, Wire.Text("@equipstyle C"));
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Any(t => t.StartsWith("Equip style C:")), 3), "@equipstyle C is confirmed in chat");
        a.Drain(); b.Drain();
        var stampsC = StampsSent(a.Transcript, idA);
        var staffAt = Bag().FindIndex(i => i.Id == staff.Id);
        var requestC = Wire.EquipmentRequest(true, idA.id, staff.Id, Main, (uint)staffAt, graphId: 0x3A21);
        a.Script(Wire.EquipRequest, requestC);
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains($"Equipped {staff.Name}."), 3), $"style C: equipping {staff.Name} over the bow is confirmed");
        Settle(0.4);
        Check(!Wire.CreatedIds(a.Inbox, 0x8180).Any() && !Wire.DestroyedIds(a.Inbox).Any(), "style C destroys and re-creates nothing for the player");
        var repliesC = Wire.EquipmentReplies(a.Inbox).ToList();
        Check(repliesC.Count == 2 && repliesC[0].Function == Wire.EquipReply && repliesC[0].Args.SequenceEqual(requestC),
            "style C answers the equip with the game's own request, unchanged (error 0)");
        var acksC = Wire.EquipAcks(a.Inbox).ToList();
        Check(repliesC.Count == 2 && repliesC[1].Function == Wire.UnequipReply && acksC.Count == 2 && acksC[1].Item == bow.Id && acksC[1].State == 0x9E &&
              acksC[1].PackPosition == (uint)staffAt && acksC[1].Error == 0,
            "...then sends an unequip acknowledgement for the bow, naming the pack position it goes to");
        a.Drain();
        a.Script(Wire.EquipRequest, Wire.EquipmentRequest(true, idA.id, bow.Id, Main, (uint)Bag().FindIndex(i => i.Id == bow.Id)));
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains($"Equipped {bow.Name}."), 3) &&
              Wire.EquipAcks(a.Inbox).Any(x => x.Function == Wire.UnequipReply && x.Item == staff.Id),
            "style C: swapping back works too (the items keep the lifetime stamps the game knows)");
        Check(StampsSent(a.Transcript, idA).All(s => !stampsC.ContainsKey(s.Key) || s.Value == stampsC[s.Key]), "style C leaves every lifetime stamp unchanged");
        Check(Item(bow.Id).Equipped == Main && Item(staff.Id).Equipped == 0, "style C saves the same result as the other styles");
        Check(Wire.DestroyedIds(b.Inbox).ToHashSet().SetEquals([bow.Id, staff.Id]) && ItemsOf(b.Inbox, idA).ToHashSet().SetEquals([staff.Id, bow.Id]),
            "style C: the second player still sees each weapon leave and arrive in the hand");
        var shownToB = Wire.ItemEvents(b.Inbox, 0x8180).Where(e => e.Id == staff.Id || e.Id == bow.Id).ToList();
        Check(shownToB.Count > 0 && shownToB.All(e => e.Detail == stampsC[e.Id]),
            "style C: the second player is told the same lifetime stamps the first player's game knows (" +
            string.Join(", ", shownToB.Select(e => $"{e.Kind} {e.Detail} vs {stampsC.GetValueOrDefault(e.Id)}")) + ")");

        // ---- style A, the default until 0.4.15: each changed item destroyed, created again and acknowledged -------------
        // Now: the bow is in the main hand, the sword in the off hand, the staff in the bag.
        a.Drain(); b.Drain();
        a.Script(Wire.SayRequest, Wire.Text("@equipstyle A"));
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Any(t => t.StartsWith("Equip style A:")), 3), "@equipstyle A is confirmed in chat");
        a.Drain(); b.Drain();
        var stampsA = StampsSent(a.Transcript, idA);
        var staffAtA = Bag().FindIndex(i => i.Id == staff.Id);
        a.Script(Wire.EquipRequest, Wire.EquipmentRequest(true, idA.id, staff.Id, Main, (uint)staffAtA));
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains($"Equipped {staff.Name}."), 3), $"style A: equipping {staff.Name} over the bow is confirmed");
        Settle(0.4);
        Check(Wire.ItemEvents(a.Inbox, 0x8180).Select(e => (e.Kind, e.Id)).SequenceEqual(
                [("destroy", bow.Id), ("create", bow.Id), ("ack", bow.Id), ("destroy", staff.Id), ("create", staff.Id), ("ack", staff.Id)]),
            "style A tells each item in order: destroy, create, acknowledge (the weapon leaving the hand first, then the one entering it)");
        var destroyedStamps = Wire.ItemEvents(a.Inbox, 0x8180).Where(e => e.Kind == "destroy").ToDictionary(e => e.Id, e => e.Detail);
        var createdStamps = StampsSent(a.Inbox, idA);
        Check(new[] { staff.Id, bow.Id }.All(i => stampsA.ContainsKey(i) && destroyedStamps.GetValueOrDefault(i) == stampsA[i] &&
                                                  createdStamps.GetValueOrDefault(i) is var made && made != 0 && made != stampsA[i]),
            "style A destroys each item with the stamp it was sent with and creates it again with a new one, so the game cannot mistake it for the dead object");
        Check(Wire.ItemEvents(b.Inbox, 0x8180).Where(e => e.Kind == "destroy").All(e => e.Id != bow.Id || e.Detail == stampsA[bow.Id]) &&
              StampsSent(b.Inbox, idA).GetValueOrDefault(staff.Id) == createdStamps.GetValueOrDefault(staff.Id),
            "style A: the second player is told the same stamps");
        if (icons is not null)
        {
            var (resentChecked, resentWrong) = icons.Verify(a.Inbox, 0x8180);
            Check(resentChecked == 2 && resentWrong == 0, "style A: the two items sent again carry their icons too (the one that went into the pack as well)");
        }
        Check(Item(staff.Id).Equipped == Main && Item(bow.Id).Equipped == 0 && Bag().FindIndex(i => i.Id == bow.Id) == staffAtA,
            "style A saves the same result: the staff worn, the bow in the staff's old bag slot");
        a.Drain(); b.Drain();
        a.Script(Wire.SayRequest, Wire.Text("@equipstyle"));
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Any(t => t.StartsWith("Equip style A.")), 3), "@equipstyle alone says which style is in use");
        Check(!Wire.Parentings(a.Inbox).Any(), "style A sends no parent changes: its CreateObject puts the model in the hand");
        a.Drain(); b.Drain();
        a.Script(Wire.SayRequest, Wire.Text("@equipstyle D"));
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Any(t => t.StartsWith("Equip style D:") && t.Contains("before 0.4.51")), 3),
            "@equipstyle D is the style before 0.4.51 (the model is not moved), kept for comparison");
        a.Drain(); b.Drain();
        var bowAtD = Bag().FindIndex(i => i.Id == bow.Id);
        a.Script(Wire.EquipRequest, Wire.EquipmentRequest(true, idA.id, bow.Id, Main, (uint)bowAtD));
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains($"Equipped {bow.Name}."), 3), $"style D: equipping {bow.Name} over the staff is confirmed");
        Settle(0.4);
        Check(!Wire.Parentings(a.Inbox).Any() && Wire.EquipAcks(a.Inbox).Count() == 2, "style D answers with the two acknowledgements and no parent changes");
        a.Drain(); b.Drain();
        a.Script(Wire.SayRequest, Wire.Text("@equipstyle E"));
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Any(t => t.StartsWith("Equip style E:") && t.Contains("(the default)")), 3),
            "@equipstyle E goes back to the default");
        a.Drain(); b.Drain();
        var staffAtE = Bag().FindIndex(i => i.Id == staff.Id);
        a.Script(Wire.EquipRequest, Wire.EquipmentRequest(true, idA.id, staff.Id, Main, (uint)staffAtE));
        Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains($"Equipped {staff.Name}."), 3), $"back in style E, equipping {staff.Name} over the bow is confirmed");
        Settle(0.4);
        Check(Wire.ItemEvents(a.Inbox, 0x8180).Select(e => (e.Kind, e.Id)).SequenceEqual([("deparent", bow.Id), ("ack", bow.Id), ("parent", staff.Id), ("ack", staff.Id)]),
            "and the models move again");

        // ---- clothing and armour -------------------------------------------------------------------------
        // An item's worn table (its weenie state) names the bodies it fits; worn, its record for this body shows on the body
        // marked worn, as the starter clothes do, and the starter clothes of that slot come off. The game does not redraw the
        // body by itself, so the server sends it again (0x1009F) to the owner and to whoever can see it.
        const uint Feet = 0x10, HumanMale = 0x1001, StarterBoots = 0x20000019, StarterShirt = 0x20000016;
        const uint TumerokMoccasins = 0x47001009, HumanBoots = 0x47000FDC;
        Dictionary<uint, uint>? WornTable(uint entity)
        {
            if (gameDirectory is null) return null;
            using var portal = new AC2RE.Definitions.DatReader(Path.Combine(gameDirectory, "portal.dat"));
            var state = new AC2RE.Definitions.DataId(0x71000000 | (entity & 0xFFFFFF));
            return portal.contains(state) ? MODAC2.Server.Apparel.ReadWornTable(portal.readFileBytes(state), state.id) : null;
        }
        var moccasinsTable = WornTable(TumerokMoccasins); var bootsTable = WornTable(HumanBoots);
        Check(moccasinsTable is not null && moccasinsTable.Keys.All(k => (k & 7) == 4) && bootsTable?.ContainsKey(HumanMale) == true,
            "the installed data's worn tables: the Initiate Moccasins fit only Tumeroks, the leather boots a Human male");
        Saved? Granted(uint entity)
        {
            a.Drain(); b.Drain();
            a.Script(Wire.SayRequest, Wire.Text($"@item {entity:X8}"));
            WaitBoth(() => Wire.Chats(a.Inbox).Any(t => t.Contains("is put in your backpack")), 3);
            Settle(0.3);
            return ReadItems(dataPath, "Equipa").LastOrDefault(i => i.Entity == entity);
        }
        if (bootsTable is { } table && moccasinsTable is not null && Granted(TumerokMoccasins) is { } moccasins)
        {
            var bootsLook = table[HumanMale];
            Check(moccasins.Equipped == 0 && Bag().Any(i => i.Id == moccasins.Id), $"{moccasins.Name} are put in A's pack (development aid)");
            // The 0.4.17 session: a Human character looted these and could not wear them; the game's own data says why.
            Refused("wearing Tumerok moccasins as a Human", Wire.EquipRequest,
                Wire.EquipmentRequest(true, idA.id, moccasins.Id, Feet, (uint)Bag().FindIndex(i => i.Id == moccasins.Id)),
                $"{moccasins.Name} can only be worn by Tumeroks.", Wire.EquipReply);
            Check(!Wire.BodyUpdates(a.Inbox, idA.id).Any(), "and A's body is not sent again");
            a.Drain();
            a.Script(Wire.UseRequest, Wire.UseObject(moccasins.Id, idA.id));
            Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains($"{moccasins.Name} can only be worn by Tumeroks."), 3) &&
                  WaitBoth(() => Wire.ItemUses(a.Inbox).Any(u => u.Item == moccasins.Id), 2),
                "double-clicking them says the same and still finishes the use, so they keep no hourglass");
            a.Drain();
            a.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(moccasins.Id));
            WaitBoth(() => Wire.ExamineProfiles(a.Inbox).Any(), 3);
            var examined = Wire.ExamineProfiles(a.Inbox).FirstOrDefault();
            Check(examined.WellFormed && examined.Texts.Contains("Made for Tumeroks.") && examined.Texts.Contains("Worn in: Feet"),
                $"examining them says who they are made for ({string.Join(" | ", examined.Texts?.Skip(1) ?? [])})");

            if (Granted(HumanBoots) is { } boots)
            {
                var packNow = GamePack();
                var bootsAt = Bag().FindIndex(i => i.Id == boots.Id);
                a.Drain(); b.Drain();
                a.Script(Wire.EquipRequest, Wire.EquipmentRequest(true, idA.id, boots.Id, Feet, (uint)bootsAt));
                Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains($"Equipped {boots.Name}."), 3), $"wearing {boots.Name} on the feet is confirmed in chat");
                Settle(0.4);
                var bootAcks = Wire.EquipAcks(a.Inbox).ToList();
                Check(bootAcks.Count == 1 && bootAcks[0].Function == Wire.EquipReply && bootAcks[0].Error == 0 && bootAcks[0].Item == boots.Id &&
                      bootAcks[0].Slot == Feet && bootAcks[0].OtherHands == 0 && bootAcks[0].PackSlot == (uint)bootsAt,
                    $"one equip acknowledgement: the boots, the feet, no hand, from pack position {bootsAt}");
                GameKeepsUp(packNow, "wearing boots");
                Check(!Wire.DestroyedIds(a.Inbox).Any() && !ItemsOf(a.Inbox, idA).Any(), "nothing is destroyed or created again for A");
                var bodyA = Wire.BodyUpdates(a.Inbox, idA.id); var bodyB = Wire.BodyUpdates(b.Inbox, idA.id);
                Check(bodyA.Count == 1 && Wire.ShownWorn(bodyA[0].Records, bootsLook) && !Wire.ShownWorn(bodyA[0].Records, StarterBoots) &&
                      Wire.ShownWorn(bodyA[0].Records, StarterShirt),
                    $"A's body is sent again with the boots' own look (0x{bootsLook:X8}) worn, the starter boots taken off and the starter shirt still on");
                Check(bodyB.Count == 1 && bodyB[0].Stamp == bodyA[0].Stamp && Wire.ShownWorn(bodyB[0].Records, bootsLook),
                    "and B, who can see A, is sent the same body");
                Check(!Wire.CreatedIds(b.Inbox, 0x8180).Contains(boots.Id), "B is not sent the boots as an object of their own (they are part of the body)");
                Check(Item(boots.Id).Equipped == Feet, "saved: the boots are worn on the feet");
                a.Drain();
                a.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(boots.Id));
                WaitBoth(() => Wire.ExamineProfiles(a.Inbox).Any(), 3);
                var bootsProfile = Wire.ExamineProfiles(a.Inbox).FirstOrDefault();
                Check(bootsProfile.WellFormed && bootsProfile.Texts.Contains("Worn on your feet.") && bootsProfile.Texts.Contains("Made for Humans."),
                    $"examining them says where they are worn and who they are made for ({string.Join(" | ", bootsProfile.Texts?.Skip(1) ?? [])})");

                packNow = GamePack();
                a.Drain(); b.Drain();
                a.Script(Wire.UnequipRequest, Wire.EquipmentRequest(false, idA.id, boots.Id, Feet, 0));
                Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains($"Unequipped {boots.Name}."), 3), "taking the boots off is confirmed");
                Settle(0.4);
                GameKeepsUp(packNow, "taking boots off");
                var offA = Wire.BodyUpdates(a.Inbox, idA.id);
                Check(offA.Count == 1 && !Wire.ShownWorn(offA[0].Records, bootsLook) && Wire.ShownWorn(offA[0].Records, StarterBoots) &&
                      Wire.BodyUpdates(b.Inbox, idA.id).Count == 1,
                    "the body is sent again to both players with the starter boots back on");
                Check(Item(boots.Id).Equipped == 0 && Bag().FindIndex(i => i.Id == boots.Id) == 0, "saved: the boots are in the pack, at the position asked for");

                packNow = GamePack();
                a.Drain(); b.Drain();
                a.Script(Wire.UseRequest, Wire.UseObject(boots.Id, idA.id));
                Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains($"Equipped {boots.Name}."), 3), "double-clicking the boots in the pack wears them");
                Settle(0.4);
                GameKeepsUp(packNow, "double-clicking boots");
                Check(Item(boots.Id).Equipped == Feet && Wire.BodyUpdates(a.Inbox, idA.id).Count == 1 && Wire.ItemUses(a.Inbox).Any(u => u.Item == boots.Id),
                    "on the feet, with the body sent again and the use finished");
            }
            else Check(false, "the leather boots are put in A's pack (development aid)");
        }
        else Note("the installed game's worn tables could not be read, so clothing is not checked");

        // Shield placement and restrictions use the real item definitions.
        if (Granted(0x47000FFA) is { } shield)
        {
            a.Drain();
            a.Script(Wire.UnequipRequest, Wire.EquipmentRequest(false, idA.id, sword.Id, Off, (uint)Bag().Count));
            Check(WaitBoth(() => Item(sword.Id).Equipped == 0, 3), "the off-hand sword can be put away");
            a.Drain();
            a.Script(Wire.UnequipRequest, Wire.EquipmentRequest(false, idA.id, staff.Id, Main, (uint)Bag().Count));
            Check(WaitBoth(() => Item(staff.Id).Equipped == 0, 3), "the main hand can be emptied");
            Refused("a shield without a weapon", Wire.EquipRequest,
                Wire.EquipmentRequest(true, idA.id, shield.Id, Off, (uint)Bag().FindIndex(i => i.Id == shield.Id)),
                "Equip a one-handed weapon before equipping a shield.", Wire.EquipReply);
            a.Drain();
            a.Script(Wire.EquipRequest, Wire.EquipmentRequest(true, idA.id, sword.Id, Main, (uint)Bag().FindIndex(i => i.Id == sword.Id)));
            Check(WaitBoth(() => Item(sword.Id).Equipped == Main, 3), "a one-handed sword equips in the main hand");
            a.Drain(); b.Drain();
            a.Script(Wire.UseRequest, Wire.UseObject(shield.Id, idA.id));
            a.Script(Wire.UseRequest, Wire.UseObject(shield.Id, idA.id));
            Check(WaitBoth(() => Wire.Chats(a.Inbox).Contains($"Equipped {shield.Name}."), 3), "using a shield equips it with the sword");
            Settle(0.3);
            Check(Item(shield.Id).Equipped == Off && Item(sword.Id).Equipped == Main &&
                  Wire.Parentings(a.Inbox).Any(p => p.Item == shield.Id && p.Attach && p.Location == 2),
                "a rapid repeated use does not undo the shield; the sword and shield remain in separate hands");
            Refused("removing the weapon while a shield is worn", Wire.UnequipRequest,
                Wire.EquipmentRequest(false, idA.id, sword.Id, Main, (uint)Bag().Count),
                "Take off your shield before unequipping your weapon.", Wire.UnequipReply);
            Refused("replacing the sword with a two-handed staff", Wire.EquipRequest,
                Wire.EquipmentRequest(true, idA.id, staff.Id, Main, (uint)Bag().FindIndex(i => i.Id == staff.Id)),
                "Take off your shield before equipping that item.", Wire.EquipReply);
            a.Drain();
            a.Script(Wire.UseRequest, Wire.UseObject(shield.Id, idA.id));
            Check(WaitBoth(() => Item(shield.Id).Equipped == 0, 3), "a later intentional use can still remove the shield");
            a.Drain();
            a.Script(Wire.UseRequest, Wire.UseObject(shield.Id, idA.id));
            Check(WaitBoth(() => Item(shield.Id).Equipped == Off, 3), "the shield can be equipped again");
        }
        else Check(false, "the Hide Shield can be added to the pack");

        // ---- leaving and coming back ---------------------------------------------------------------------
        var worn = ReadItems(dataPath, "Equipa").Where(i => i.Equipped != 0).Select(i => (i.Id, i.Equipped)).OrderBy(x => x.Id).ToList();
        var held = worn.Where(w => (w.Equipped & 0xC0) != 0).ToList();
        var wornBoots = ReadItems(dataPath, "Equipa").FirstOrDefault(i => i.Entity == HumanBoots && i.Equipped == Feet);
        var everything = ReadItems(dataPath, "Equipa").Select(i => i.Id).ToHashSet();
        a.Drain(); b.Drain();
        a.LeaveWorld(waitForExit: false);
        bool LogoutMotion(IEnumerable<byte[]> inbox) => inbox.Any(p => p.Length >= 24 && BitConverter.ToUInt32(p, 0) == 0x1007F &&
            BitConverter.ToUInt64(p, 4) == idA.id && BitConverter.ToUInt32(p, 20) == 0x41000083);
        Check(WaitBoth(() => LogoutMotion(a.Inbox) && LogoutMotion(b.Inbox), 3), "the player and observer receive the native Logout behaviour");
        Check(!a.Has(0x10027) && !Wire.DestroyedIds(b.Inbox).Contains(idA.id), "the character remains visible while the logout motion plays");
        Check(WaitBoth(() => a.Has(0x10027) && Wire.DestroyedIds(b.Inbox).Contains(idA.id), 6), "A leaves after the motion and B is told to remove it");
        Check(Wire.DestroyedIds(b.Inbox).ToHashSet().IsSupersetOf(held.Select(w => w.Id)), "both held items leave B's view with A");
        a.Collect(0.5); a.Drain(); b.Drain();
        var mark = a.Transcript.Count; // only what the second entry sends counts
        Check(a.EnterWorld(idA), "A enters the world again");
        a.SceneRenderingComplete(); Settle(1.5);
        Check(ItemsOf(a.Transcript.Skip(mark), idA).ToHashSet().SetEquals(everything), $"A is sent all {everything.Count} of its items again");
        Check(ItemsOf(b.Inbox, idA).ToHashSet().SetEquals(held.Select(w => w.Id)), "B is shown exactly the two held items as objects");
        var wornAgain = ReadItems(dataPath, "Equipa").Where(i => i.Equipped != 0).Select(i => (i.Id, i.Equipped)).OrderBy(x => x.Id).ToList();
        Check(wornAgain.SequenceEqual(worn), "the same items are worn, in the same slots, after the round trip");
        if (wornBoots is not null && bootsTable is { } bootsAgain)
        {
            Check(Wire.ShownWorn(Wire.AvatarRecords(a.Transcript.Skip(mark), idA.id), bootsAgain[HumanMale]) &&
                  !Wire.ShownWorn(Wire.AvatarRecords(a.Transcript.Skip(mark), idA.id), StarterBoots),
                "A's body on entering again shows the boots, not the starter boots");
            Check(Wire.ShownWorn(Wire.AvatarRecords(b.Inbox, idA.id), bootsAgain[HumanMale]), "so does the body B is shown");
            // [opcode][id][2][visual][physics flags]: 0xA2 parents a held item to its holding location.
            var bootsObject = a.Transcript.Skip(mark).LastOrDefault(p => p.Length > 24 && BitConverter.ToUInt32(p, 0) == Wire.CreateObject && BitConverter.ToUInt64(p, 4) == wornBoots.Id);
            Check(bootsObject is not null && BitConverter.ToUInt32(bootsObject, 20) == 0,
                "the worn boots are sent to A without the hand-holding physics a weapon has, so they are not drawn in a hand");
        }
        Note($"final order: {Describe(ReadItems(dataPath, "Equipa"))}");

        a.Drain(); b.Drain();
        a.LeaveWorld(); b.LeaveWorld(); Settle(1.0);
        a.Drain(); b.Drain();
        a.DeleteCharacter(idA); b.DeleteCharacter(idB);
        Check(WaitBoth(() => a.Has((uint)AC2RE.Definitions.MessageOpcode.Login__CharacterSet) &&
                             b.Has((uint)AC2RE.Definitions.MessageOpcode.Login__CharacterSet), 3), "both characters are deleted");
        a.Logoff(); b.Logoff();
        // Every script object the server sent either player, against the installed game's own script library.
        ScriptLibrary.Audit(a.Transcript.Concat(b.Transcript), gameDirectory, Check);
        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        return failures;
    }
}
