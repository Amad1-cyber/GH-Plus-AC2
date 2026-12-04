using System.Text.Json;
using AC2RE.Definitions;

namespace GameplayReplay;

/// <summary>
/// No duplicate items from repeated requests, disconnects or a restart (build 201, the 1.0.00 list's "no duplicate items or currency from
/// simultaneous requests, retries, disconnects, repeated corpse use, trade cancellation or restart"). 'dupes': two players trade a
/// Broadsword in the game's own trade window, both accepting at once and the receiver's accept sent three times; the asker logs off with
/// a trade open (the partner's window closes at once and nothing moves); the asker comes back, a sword is dropped and picked up with the
/// pickup sent twice. 'dupes-resume', after a server restart: every sword is where the last move left it, once, and none is back on the
/// ground. Counts come from the saved characters, as the server keeps them.
/// </summary>
internal static class DupeScenario
{
    // Beside the lifestone southeast of Arwic (as the species loop binds there): open land, both players at one place.
    private const uint Cell = 0x76B80022;
    private const float X = 85.6f, Y = 31.5f, Z = 182.5f;
    private const uint Broadsword = 0x47000F1B;
    private const string Seller = "Dupeseller", Buyer = "Dupebuyer";

    private sealed record Item(ulong Id, uint Entity, uint Equipped, uint Quantity, bool Bonded);

    private static (List<Item> Pack, List<Item> Ground) Saved(string dataPath, string name)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(dataPath));
        var who = doc.RootElement.EnumerateArray().First(c => c.GetProperty("Name").GetString() == name);
        static Item Of(JsonElement e) => new(e.GetProperty("Id").GetUInt64(), e.GetProperty("Entity").GetUInt32(),
            e.TryGetProperty("Equipped", out var q) ? q.GetUInt32() : 0, e.TryGetProperty("Quantity", out var n) ? n.GetUInt32() : 1,
            e.TryGetProperty("Bonded", out var bonded) && bonded.ValueKind == JsonValueKind.True);
        var pack = who.GetProperty("Items").EnumerateArray().Select(Of).ToList();
        var ground = who.TryGetProperty("GroundItems", out var g) && g.ValueKind == JsonValueKind.Array
            ? g.EnumerateArray().Select(d => Of(d.GetProperty("Item"))).ToList() : [];
        return (pack, ground);
    }

    // The Broadswords made for the test: in a pack or on the ground, never a starting weapon (worn, attuned).
    private static int Swords(List<Item> items) => items.Count(i => i.Entity == Broadsword && i.Equipped == 0 && !i.Bonded);

    private static byte[] Offer(ulong item) => [.. ReplayClient.Words(1, 1), .. Wire.Identity(item)];

    /// <summary>The game's own drop request (the pack's move request with no container and the landblock as the place).</summary>
    private static byte[] Drop(ulong owner, ulong item, int bagIndex)
    {
        var b = Wire.TakeCorpseItem(owner, owner, item, (uint)bagIndex, 0);
        BitConverter.GetBytes(1u).CopyTo(b, 28 + 21 * 4);
        foreach (var word in new[] { 2, 7, 26 }) BitConverter.GetBytes((ulong)(Cell & 0xFFFF0000u)).CopyTo(b, 28 + word * 4);
        return b;
    }

    private static (ReplayClient Client, InstanceId Id)? Enter(int port, string name, bool create, Action<bool, string> check)
    {
        var c = new ReplayClient(port);
        var error = c.Connect();
        check(error is null, $"{name} logs in" + (error is null ? "" : $" ({error})"));
        if (error is not null) { c.Dispose(); return null; }
        var id = create ? c.CreateCharacter(name) : c.Characters.FirstOrDefault(x => x.name == name)?.id ?? default;
        var entered = id.id != 0 && c.EnterWorld(id);
        check(entered, $"{name} enters the world");
        if (!entered) { c.Dispose(); return null; }
        c.SceneRenderingComplete(); c.Collect(1.5);
        c.SendPosition(Cell, X, Y, Z, exactCell: true); c.Collect(1.0);
        return (c, id);
    }

    public static int Run(int port, string? dataPath)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        if (dataPath is null) { Check(false, "the saved characters' file is given"); return failures; }
        var sellerEntry = Enter(port, Seller, true, Check); var buyerEntry = Enter(port, Buyer, true, Check);
        if (sellerEntry is not { } s || buyerEntry is not { } b) return failures;
        var (a, aId) = s; var (c, bId) = b;
        a.Collect(5.2); c.Collect(0.2); // world objects and requests answer once the arrival pause is over
        bool Heard(ReplayClient who, string text) => Wire.Chats(who.Inbox).Any(t => t.Contains(text, StringComparison.Ordinal));
        int Count(ReplayClient who, string text) => Wire.Chats(who.Inbox).Count(t => t.Contains(text, StringComparison.Ordinal));
        void Say(ReplayClient who, string text) { who.Drain(); who.Script(Wire.SayRequest, Wire.Text(text)); }
        bool Opened(ReplayClient who) => Wire.Calls(who.Inbox).Any(call => call.Function == 0x8215004E);
        bool Closed(ReplayClient who) => Wire.Calls(who.Inbox).Any(call => call.Function == 0x82150053);
        void OpenTrade()
        {
            a.Drain(); c.Drain();
            a.Script(0x8215002F, Wire.Identity(bId.id)); c.Collect(0.5);
            c.Script(0x8215002F, Wire.Identity(aId.id)); // the one asked answers Yes: the game sends the request back
            a.WaitFor(() => Opened(a), 3); c.WaitFor(() => Opened(c), 3);
        }

        Say(a, $"@item {Broadsword:X8}"); a.WaitFor(() => Heard(a, "Broadsword"), 3); a.Collect(0.3);
        Say(a, $"@item {Broadsword:X8}"); a.WaitFor(() => Heard(a, "Broadsword"), 3); a.Collect(0.5);
        var swords = Saved(dataPath, Seller).Pack.Where(i => i.Entity == Broadsword && i.Equipped == 0 && !i.Bonded).ToList();
        Check(swords.Count == 2, $"{Seller} holds two Broadswords to trade ({swords.Count})");
        if (swords.Count < 2) return failures;
        int Total() => Swords(Saved(dataPath, Seller).Pack) + Swords(Saved(dataPath, Seller).Ground) + Swords(Saved(dataPath, Buyer).Pack) + Swords(Saved(dataPath, Buyer).Ground);
        var total = Total();

        // ---- both accept in the same moment, and the receiver's accept arrives three times (a retry) ----------------------------
        OpenTrade();
        Check(Opened(a) && Opened(c), "the game's own trade window opens on both screens");
        a.Script(0x82150015, Offer(swords[0].Id)); a.Collect(0.4);
        a.Script(0x82150035, []); c.Script(0x82150035, []); c.Script(0x82150035, []); c.Script(0x82150035, []);
        a.Collect(1.5); c.Collect(0.3);
        Check(Count(a, "Trade made with") == 1 && Count(c, "Trade made with") == 1 && Swords(Saved(dataPath, Buyer).Pack) == 1 &&
              Swords(Saved(dataPath, Seller).Pack) == total - 1 && Total() == total,
            $"accepted by both at once and by the receiver three times, the Broadsword changes hands once ({Count(a, "Trade made with")} trade; " +
            $"{Seller} {Swords(Saved(dataPath, Seller).Pack)}, {Buyer} {Swords(Saved(dataPath, Buyer).Pack)})");
        Check(Wire.Chats(c.Inbox).Any(t => t.Contains("Nothing is offered yet")) || Count(c, "Trade made with") == 1,
            "the repeated accepts find nothing left to trade");
        a.Script(0x8215003E, []); a.Collect(0.5); c.Collect(0.2);

        // ---- the asker logs off with a trade open: the partner's window closes at once, nothing moves -----------------------------
        OpenTrade();
        var buyerSword = Saved(dataPath, Buyer).Pack.First(i => i.Entity == Broadsword && i.Equipped == 0 && !i.Bonded);
        c.Script(0x82150015, Offer(buyerSword.Id)); c.Collect(0.3);
        c.Script(0x82150035, []); a.Collect(0.4);
        var before = (Swords(Saved(dataPath, Seller).Pack), Swords(Saved(dataPath, Buyer).Pack));
        c.Drain();
        a.Logoff(); a.Collect(0.3);
        var closed = c.WaitFor(() => Closed(c), 2.0);
        Check(closed && Heard(c, "The trade ended: one of you left."),
            $"the asker logs off with a trade open: the partner's window closes at once ({(closed ? "closed" : "still open")})");
        c.Script(0x82150035, []); c.Collect(1.0);
        Check((Swords(Saved(dataPath, Seller).Pack), Swords(Saved(dataPath, Buyer).Pack)) == before && Total() == total && !Heard(c, "Trade made with"),
            "and nothing moves, even when the partner accepts again afterwards");
        a.Dispose();

        // ---- the asker comes back; a sword dropped and picked up, the pickup sent twice ------------------------------------------
        var back = Enter(port, Seller, false, Check);
        if (back is not { } again) return failures;
        (a, aId) = again;
        a.Collect(5.2);
        var bag = Saved(dataPath, Buyer).Pack.Where(i => i.Equipped == 0).ToList();
        var dropped = bag.First(i => i.Entity == Broadsword && !i.Bonded);
        c.Drain(); c.Script(0x820E0036, Drop(bId.id, dropped.Id, bag.FindIndex(i => i.Id == dropped.Id)));
        Check(c.WaitFor(() => Heard(c, "Dropped "), 3) && Swords(Saved(dataPath, Buyer).Ground) == 1, $"{Buyer} drops the Broadsword");
        a.Collect(1.5); a.Drain();
        a.Script(Wire.UseRequest, Wire.UseObject(dropped.Id, aId.id)); a.Script(Wire.UseRequest, Wire.UseObject(dropped.Id, aId.id));
        a.Collect(1.5);
        Check(Count(a, "Picked up Broadsword") == 1 && Swords(Saved(dataPath, Buyer).Ground) == 0 && Swords(Saved(dataPath, Buyer).Pack) == 0 &&
              Swords(Saved(dataPath, Seller).Pack) == total && Total() == total,
            $"{Seller} double-clicks it twice: picked up once, none left on the ground ({Count(a, "Picked up Broadsword")} pickup)");
        foreach (var who in new[] { a, c }) { who.Drain(); who.LeaveWorld(); who.Collect(0.8); who.Logoff(); who.Dispose(); }
        Console.WriteLine(failures == 0 ? "ALL DUPE CHECKS PASSED" : $"{failures} FAILED");
        return failures;
    }

    /// <summary>After the restart: each sword once, where the last move left it; both come back and leave again with the same.</summary>
    public static int Resume(int port, string? dataPath)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        if (dataPath is null) { Check(false, "the saved characters' file is given"); return failures; }
        (int, int, int, int) State() => (Swords(Saved(dataPath, Seller).Pack), Swords(Saved(dataPath, Seller).Ground),
                                          Swords(Saved(dataPath, Buyer).Pack), Swords(Saved(dataPath, Buyer).Ground));
        var start = State();
        Check(start.Item2 == 0 && start.Item3 == 0 && start.Item4 == 0 && start.Item1 >= 2,
            $"after the restart the swords are all in {Seller}'s pack and none on the ground ({start})");
        var entries = new[] { Enter(port, Seller, false, Check), Enter(port, Buyer, false, Check) };
        foreach (var e in entries) if (e is { } x) { x.Client.Collect(1.0); }
        foreach (var e in entries) if (e is { } x) { x.Client.Drain(); x.Client.LeaveWorld(); x.Client.Collect(0.8); }
        Check(State() == start, $"logging in and out again after the restart changes no count ({State()})");
        foreach (var e in entries) if (e is { } x) { x.Client.DeleteCharacter(x.Id); x.Client.Collect(0.5); x.Client.Logoff(); x.Client.Dispose(); }
        Console.WriteLine(failures == 0 ? "ALL DUPE RESUME CHECKS PASSED" : $"{failures} FAILED");
        return failures;
    }
}
