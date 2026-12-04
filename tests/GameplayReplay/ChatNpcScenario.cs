using AC2RE.Definitions;

namespace GameplayReplay;

internal static class ChatNpcScenario
{
    public static int Run(int port, string gameDirectory)
    {
        var failures = 0;
        void Check(bool ok, string text) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {text}"); if (!ok) failures++; }
        using var a = new ReplayClient(port); using var b = new ReplayClient(port); using var idle = new ReplayClient(port);
        var error = a.Connect() ?? b.Connect() ?? idle.Connect();
        Check(error is null, "chat clients log in, including one who stays in character selection");
        if (error is not null) return 1;
        var first = a.CreateCharacter("Chat Speaker"); var second = b.CreateCharacter("Chat Listener");
        Check(first.id != 0 && second.id != 0 && a.EnterWorld(first) && b.EnterWorld(second), "two players enter for chat and NPC checks");
        if (first.id == 0 || second.id == 0) return failures + 1;
        a.SceneRenderingComplete(); b.SceneRenderingComplete();
        void Collect(double seconds)
        {
            var until = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < until) { a.Collect(0.05); b.Collect(0.05); idle.Collect(0.05); }
        }
        bool Wait(Func<bool> predicate)
        {
            var until = DateTime.UtcNow.AddSeconds(4);
            while (!predicate() && DateTime.UtcNow < until) Collect(0.1);
            return predicate();
        }
        void Say(ReplayClient c, string text) => c.Script(Wire.SayRequest, Wire.Text(text));
        bool Heard(ReplayClient c, string text) => Wire.Chats(c.Inbox).Any(s => s.Contains(text, StringComparison.Ordinal));
        Collect(1);
        var options = Wire.Calls(a.Transcript).Where(c => c.Function == Wire.InitializeCall).Select(c => Wire.ReadOptions(c.Args)).Last();
        // Since 0.4.33 the panes split the text (your "message box not to clutter"): tab 1 all but combat and log lines, tab 2 the
        // combat log, tab 3 conversation and channels, tab 4 everything; every category still reaches at least one pane.
        // Since 0.4.61 Broadcast text (0x100: a vault shard's vision) shows in every tab.
        var filters = options.ChatFilters;
        Check(options.WellFormed && filters.Count == 4 && filters.GetValueOrDefault(0u) == (uint.MaxValue & ~0x82u) && filters.GetValueOrDefault(1u) == 0x182u && (filters.GetValueOrDefault(2u) & 0x100) != 0 &&
              (filters.GetValueOrDefault(2u) & 0x10) != 0 && (filters.GetValueOrDefault(2u) & 0x2) == 0 && filters.GetValueOrDefault(3u) == uint.MaxValue,
            $"the 6330 options object gives the four chat panes their text categories, combat apart from tab 1, with no trailing words ({string.Join(", ", filters.Select(f => $"{f.Key}:{f.Value:X}"))})");

        (ulong Id, uint Cell, float X, float Y, float Z)? npc = null;
        foreach (var m in a.Transcript.Where(m => m.Length > 88 && BitConverter.ToUInt32(m) == Wire.CreateObject))
        {
            try
            {
                using var r = new AC2Reader(new MemoryStream(m, 4, m.Length - 4));
                var id = r.ReadUInt64(); new VisualDesc(r);
                if (r.ReadUInt32() != 0x8080) continue;
                r.ReadUInt16(); r.ReadUInt16(); r.ReadUInt32();
                var cell = r.ReadUInt32(); var x = r.ReadSingle(); var y = r.ReadSingle(); var z = r.ReadSingle();
                r.ReadBytes(24);
                if (r.ReadUInt32() == 0x02000086 && r.ReadUInt32() == 0x4700083B) { npc = (id, cell, x, y, z); break; }
            }
            catch (IOException) { }
        }
        Check(npc.HasValue, "a compatible NPC is visible for selection and conversation");
        if (npc is { } n)
        {
            a.SendPosition(n.Cell, n.X + 1, n.Y, n.Z); Collect(0.4); a.Drain();
            a.Script(0x82120016, Wire.Identity(n.Id));
            Check(Wait(() => Wire.Calls(a.Inbox).Any(c => c.Function == Wire.SelectionCall && c.Args.Length >= 40 &&
                    BitConverter.ToUInt32(c.Args, 28) > 0)), "selecting a living NPC returns positive health");
            a.Drain(); Say(a, "@topics");
            Check(Wait(() => Heard(a, "@ask about") && Heard(a, "crafting")), "the selected NPC lists gameplay subjects");
            a.Drain(); Say(a, "@ask skills");
            Check(Wait(() => Heard(a, "quickslot bar") && Heard(a, "unfinished")), "NPC advice explains skill use and states unfinished effects accurately");
            a.Drain(); Say(a, "@ask crafting");
            Check(Wait(() => Heard(a, "2002 Craft tab") && Heard(a, "not retail Craft 2.0") && Heard(a, "not been reconstructed")), "NPC crafting advice names the retail Craft tab and excludes unverified Kingsland formulas");
            a.Drain(); Say(a, "@ask about");
            Check(Wait(() => Wire.Chats(a.Inbox).Any(t => !t.Contains("Select an NPC"))), "the NPC's own description remains available");
            a.Drain(); a.Script(Wire.UseRequest, CapturedUse(n.Id, first.id));
            Check(Wait(() => Wire.Calls(a.Inbox).Any(c => c.Function == Wire.UsedCall)), "a recorded 2002 double-click finishes the NPC use action");
            Collect(0.3);
            Check(Wire.Calls(a.Inbox).Count(c => c.Function == Wire.UsedCall) == 1 && Heard(a, "@topics"), "a successful double-click has one completion and offers further questions");
            a.SendPosition(n.Cell, n.X + 100, n.Y, n.Z); Collect(0.4); a.Drain();
            a.Script(Wire.UseRequest, CapturedUse(n.Id, first.id));
            Check(Wait(() => Wire.Calls(a.Inbox).Any(c => c.Function == Wire.UsedCall)), "a refused distant interaction also finishes the use action");
            Check(Heard(a, "Move closer") || Heard(a, "not available"), "a distant NPC cannot grant dialogue or services");
        }
        b.SendPosition(0x75B90031, 131, 13, 126.6f);
        a.SendPosition(0x77B90031, 131, 13, 126.6f); Collect(0.6);
        a.Drain(); b.Drain(); idle.Drain(); Say(a, "local-only-marker"); Collect(0.7);
        Check(Heard(a, "local-only-marker") && !Heard(b, "local-only-marker"), "nearby speech does not leak across the world");
        Say(a, "@general world-room-marker");
        Check(Wait(() => Heard(a, "[general] Chat Speaker: world-room-marker") && Heard(b, "[general] Chat Speaker: world-room-marker")),
            "world chat reaches both distant in-world players, including the sender");
        Check(!Heard(idle, "world-room-marker"), "world chat is not delivered to a character-selection connection");
        b.Drain(); Say(b, "@chat leave general"); Check(Wait(() => Heard(b, "Left")), "a player can leave a room");
        Collect(1.1); b.Drain(); Say(a, "@general membership-marker"); Collect(0.7);
        Check(!Heard(b, "membership-marker"), "leaving a room stops its messages");
        Say(b, "@general blocked-marker"); Check(Wait(() => Heard(b, "Join with")), "a nonmember cannot send to a room");
        a.Drain(); b.Drain(); a.Script(0x82050002, Wire.Tell("private-marker", "Chat Listener"));
        Check(Wait(() => Heard(b, "tells you") && Heard(b, "private-marker") && Heard(a, "You tell Chat Listener")), "private tells still reach their target and echo to the sender");
        Check(!Heard(idle, "private-marker"), "private tells stay private");
        ScriptLibrary.Audit(a.Transcript, gameDirectory, Check);
        foreach (var (client, id) in new[] { (a, first), (b, second) })
        {
            client.LeaveWorld(); client.WaitFor(() => client.Has(0x10027), 3); client.Collect(0.3); client.Drain(); client.DeleteCharacter(id);
            Check(client.WaitFor(() => client.Has((uint)MessageOpcode.Login__CharacterSet), 3), "the chat replay removes its scratch character");
            client.Logoff();
        }
        idle.Logoff();
        Console.WriteLine(failures == 0 ? "ALL CHAT/NPC CHECKS PASSED" : $"{failures} FAILED");
        return failures;
    }

    private static byte[] CapturedUse(ulong item, ulong player)
    {
        // The host's actual double-click on a Teaching Stone, 2026-11-28 08:20:24.721.
        var bytes = Convert.FromHexString("0500000002000000933C0000943C000000010044000000000000450214000000943C0000FFFFFFFF55A34F6C34DC4081FFFFFFFF000000000100000000000020000080BF000000000000000000000000000000000000000000000000FFFFFFFF000000003C0100000000000000000000010184CD010284CD0382CD0282CD02010202020200010044000000006A00FFFF40EC1A4E140000250000000000000000");
        BitConverter.GetBytes(item).CopyTo(bytes, 40); BitConverter.GetBytes(player).CopyTo(bytes, 56);
        return bytes;
    }
}
