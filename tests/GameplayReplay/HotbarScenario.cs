using System.Text.Json;

namespace GameplayReplay;

/// <summary>
/// The quickslot bar. The 2002 client builds its bar from the options object in the login data (a count of slots, then a
/// shortcut per slot) and tells the server each change with SetShortcut. A new character's bar starts with the species'
/// three basic attacks; every change is kept, with the starters the player did not touch, and comes back at the next login;
/// requests that make no sense (a slot past the bar, an item that is not the player's, a skill it has not trained, something
/// unreadable) change nothing. The options object is read here with the rules of the 2002 client's own reader.
/// </summary>
internal static class HotbarScenario
{
    private const uint Skill = 0x40000001, Item = 0x40000002, Enumeration = 0x40000004;

    private static JsonElement Saved(string dataPath, string name)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(dataPath));
                return doc.RootElement.EnumerateArray().First(x => x.GetProperty("Name").GetString() == name).Clone();
            }
            catch (IOException) when (attempt < 10) { Thread.Sleep(100); }
        }
    }

    public static int Run(int port, string dataPath)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }

        using var c = new ReplayClient(port);
        var error = c.Connect();
        Check(error is null, "login and the character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return 1;
        var id = c.CreateCharacter("Quicka");
        Check(id.id != 0 && c.EnterWorld(id), "a character is created and enters the world");
        if (id.id == 0) return 1;
        c.SceneRenderingComplete(); c.Collect(1.5);

        Wire.Options OptionsOf(IEnumerable<byte[]> messages) => Wire.Calls(messages).Where(x => x.Function == Wire.InitializeCall)
            .Select(x => Wire.ReadOptions(x.Args)).LastOrDefault();
        List<int> Filled(Wire.Options o) => Enumerable.Range(0, o.Hotbar.Count).Where(i => o.Hotbar[i] is not null).ToList();

        // ---- a new character's bar ---------------------------------------------------------------------------
        var first = OptionsOf(c.Transcript);
        Check(first.WellFormed && first.Mask == 0xE6,
            "the login's options object reads cleanly by the 2002 client's rules: the mask names the hotbar, the row count, the radar, the chat filters and the option flags, and nothing is left over");
        Check(first.Flags == 0x1CC, $"the game's damage numbers are on for a new character, its own blows and others' (0x04, 0x08), and it accepts allegiance, fellowship and trade requests (0x40, 0x80, 0x100, since 0.4.74) (option flags 0x{first.Flags:X}; the 2002 game takes 0, no numbers, when they are not sent)");
        Check(first.Hotbar.Count == 100, $"the bar has 100 slots ({first.Hotbar.Count})");
        Check(first.Hotbar.Count >= 3 && first.Hotbar[0] == (Skill, 0xB0UL) && first.Hotbar[1] == (Skill, 0xCFUL) && first.Hotbar[2] == (Skill, 0x60UL) &&
              Filled(first).SequenceEqual([0, 1, 2]), "a new character's bar starts with its species' three basic attacks and nothing else");
        Check(first.Rows == 1 && first.Radar == 0x1F, "one row of quickslots is shown (the client's own default is none) and all five radar categories are on");
        var items = Wire.CreatedIds(c.Transcript, 0x8180).Distinct().ToList();
        Check(items.Count > 0, $"the character has items to put on the bar ({items.Count})");

        // ---- changes ------------------------------------------------------------------------------------------
        c.Drain();
        c.Script(Wire.SetShortcutRequest, Wire.SetShortcut(Skill, 0xCF, 5, 0x30A1));
        c.Script(Wire.SetShortcutRequest, Wire.SetShortcut(Item, items[0], 6, 0x30A2));
        c.Script(Wire.SetShortcutRequest, Wire.SetShortcut(Enumeration, 0x1234, 7, 0x30A3));
        c.Script(Wire.SetShortcutRequest, Wire.SetShortcut(0, 0, 0, 0x30A4)); // empties the first starter slot
        c.Collect(0.6);

        // ---- requests that must change nothing -----------------------------------------------------------------
        c.Drain();
        c.Script(Wire.SetShortcutRequest, Wire.SetShortcut(Skill, 0xCF, 100, 0x30B1));
        c.Script(Wire.SetShortcutRequest, Wire.SetShortcut(Item, 0x8180000000009999UL, 8, 0x30B2));
        Check(c.WaitFor(() => Wire.Chats(c.Inbox).Contains("That item is not in your inventory."), 3), "an item that is not the player's cannot go on the bar");
        c.Script(Wire.SetShortcutRequest, Wire.SetShortcut(Skill, 0x999, 9, 0x30B3));
        Check(c.WaitFor(() => Wire.Chats(c.Inbox).Contains("Train that skill before putting it on the quickslot bar."), 3), "neither can a skill the player has not trained");
        c.Script(Wire.SetShortcutRequest, Wire.SetShortcut(0x40000003, 5, 10, 0x30B4));   // a text macro: not stored
        c.Script(Wire.SetShortcutRequest, Wire.SetShortcut(Skill, 0xCF, 11, 0x30B5)[..20]);  // cut off
        c.Script(Wire.SetShortcutRequest, new byte[40]);                                       // nonsense
        c.Collect(0.6);

        // ---- the level the game shows: the object's own (visual) stat 0x12E ------------------------------------------------
        // The 2002 target panel and experience bar read it from the object, which starts from a player record with no level.
        Check(Wire.ObjectStatValues(c.Transcript, id.id, 0x12E).Contains(1u), "at world entry the player's object is told its level (visual stat 0x12E = 1)");
        c.Drain();
        c.Script(Wire.SayRequest, Wire.Text($"@xp {MODAC2.Server.PlayerProgression.ForNumber(5).Experience}"));
        Check(c.WaitFor(() => Wire.ObjectStatValues(c.Inbox, id.id, 0x12E).Contains(5u), 3),
            "reaching level 5 tells the object its new level too, so the experience bar starts on the next level");
        // One visual sequence (0.4.33, your report "when the bar is full, level up and start again from 0"): the object's
        // description has a single visual ordering stamp, and every visual update about the character takes the next number:
        // behaviours, modes, attack stories and the level alike. 0.4.27-0.4.31 counted the level apart, so after a fight a
        // level-up's number looked old to the game, the level stayed and the bar stood full. Nothing about the object goes out
        // before the scene is drawn (the game may not have it yet), so the sequence starts at 1 and has no gap or repeat.
        c.Drain();
        c.Script(Wire.EnterCombatRequest, []); c.Collect(0.6);
        c.Script(Wire.LeaveCombatRequest, []); c.Collect(0.6);
        c.Script(Wire.SayRequest, Wire.Text($"@xp {MODAC2.Server.PlayerProgression.ForNumber(6).Experience - MODAC2.Server.PlayerProgression.ForNumber(5).Experience}"));
        c.WaitFor(() => Wire.ObjectStatValues(c.Inbox, id.id, 0x12E).Contains(6u), 3); c.Collect(1.2);
        var ordered = Wire.VisualStamps(c.Transcript, id.id).ToList();
        Check(ordered.Count >= 5 && ordered.SequenceEqual(Enumerable.Range(1, ordered.Count).Select(i => (ushort)i)) &&
              Wire.CreatedVisualStamps(c.Transcript, id.id).FirstOrDefault() == 0,
            $"every visual update about the character, level-ups among fights, runs 1, 2, 3… from its description's 0, with no gap or repeat ({string.Join(", ", ordered)})");
        var levelSix = c.Inbox.FindIndex(m => m.Length >= 24 && BitConverter.ToUInt32(m, 0) == 0x1006A && BitConverter.ToUInt32(m, 16) == 0x12E && BitConverter.ToUInt32(m, 20) == 6);
        var experienceAfter = levelSix >= 0 && c.Inbox.Skip(levelSix + 1).Any(m => m.Length >= 16 && BitConverter.ToUInt32(m, 0) == 0x100D4 && BitConverter.ToUInt32(m, 4) == 0x12C);
        Check(experienceAfter, "after the level-up's new level, the experience is sent again, so the bar is drawn against the new level (from 0)");

        // ---- the window and HUD layout: kept, and returned at the next login ---------------------------------------------
        c.Drain();
        c.Script(Wire.LayoutUploadRequest, Wire.LayoutUploadFirst);
        c.Script(Wire.LayoutUploadRequest, Wire.LayoutUploadSixth);
        c.Script(Wire.LayoutUploadRequest, Wire.LayoutUploadSixth[..^8]); // cut off: must change nothing
        c.Collect(0.8);
        // The game's Options changed (its settings upload 0x8212000C: packed Int flags, Int radar categories, Float damage-text
        // range): map coordinates on the radar (0x10), damage numbers off. They must come back at the next login.
        c.Script(0x8212000C, ReplayClient.Words(1, 0x10, 1, 0x1F, 3, 0xBF800000));
        c.Collect(0.5);

        // ---- the bar comes back at the next login --------------------------------------------------------------
        c.Drain();
        c.LeaveWorld();
        Check(c.WaitFor(() => c.Has(0x10027), 3), "leaving the world is confirmed");
        c.Collect(0.5);
        var saved = Saved(dataPath, "Quicka");
        Check(saved.GetProperty("HotbarCustomized").GetBoolean() &&
              saved.GetProperty("Hotbar").EnumerateObject().Select(p => int.Parse(p.Name)).Order().SequenceEqual([1, 2, 5, 6, 7]),
            "the changes are saved with the character: the slots 1, 2, 5, 6 and 7 are filled");
        // The six windows of the sixth upload, as the game sent them (key, four position values, open).
        var uploaded = Enumerable.Range(0, 6).ToDictionary(i => BitConverter.ToUInt32(Wire.LayoutUploadSixth, 36 + 24 * i),
            i => Enumerable.Range(1, 5).Select(k => BitConverter.ToUInt32(Wire.LayoutUploadSixth, 36 + 24 * i + 4 * k)).ToArray());
        var savedLayout = saved.TryGetProperty("UiLayout", out var ui) && ui.TryGetProperty("0", out var layout0)
            ? layout0.EnumerateObject().ToDictionary(p => uint.Parse(p.Name), p => p.Value.EnumerateArray().Select(v => v.GetUInt32()).ToArray()) : new();
        Check(savedLayout.Count == 6 && uploaded.All(u => savedLayout.TryGetValue(u.Key, out var w) && w.SequenceEqual(u.Value)),
            $"the game's window layout is saved with the character: the six windows of its last upload, the cut-off one ignored ({savedLayout.Count} saved)");
        var mark = c.Transcript.Count;
        Check(c.EnterWorld(id), "the character enters the world again");
        c.SceneRenderingComplete(); c.Collect(1.5);
        var second = OptionsOf(c.Transcript.Skip(mark));
        Check(second.WellFormed && second.Mask == 0xF6 && second.Hotbar.Count == 100,
            "the second login's options object also reads cleanly, now with the saved window layout (bit 0x10) between the rows and the radar");
        Check(second.Flags == 0x10, $"the game's own options come back as it uploaded them: map coordinates on the radar, damage numbers off (option flags 0x{second.Flags:X})");
        Check(second.Layout.Count == 1 && second.Layout.TryGetValue(0, out var back) && back.Count == 6 &&
              uploaded.All(u => back.TryGetValue(u.Key, out var w) && w.SequenceEqual(u.Value)),
            "the layout comes back exactly as the game uploaded it, in the game's own bucket order: the HUD is restored");
        Check(Wire.ObjectStatValues(c.Transcript.Skip(mark), id.id, 0x12E).Contains(6u), "and the object is told its level, 6, at this login too");
        Check(Filled(second).SequenceEqual([1, 2, 5, 6, 7]), $"the bar has the five filled slots and nothing else ({string.Join(", ", Filled(second))})");
        Check(second.Hotbar[0] is null, "the starter slot the player emptied stays empty");
        Check(second.Hotbar[1] == (Skill, 0xCFUL) && second.Hotbar[2] == (Skill, 0x60UL), "the starter slots the player did not touch are kept");
        Check(second.Hotbar[5] == (Skill, 0xCFUL) && second.Hotbar[6] == (Item, items[0]) && second.Hotbar[7] == (Enumeration, 0x1234UL),
            "the skill, the item and the other entry are in the slots they were put in");

        // ---- changing it again ----------------------------------------------------------------------------------
        c.Drain();
        c.Script(Wire.SetShortcutRequest, Wire.SetShortcut(Skill, 0xB0, 0, 0x30C1));
        c.Script(Wire.SetShortcutRequest, Wire.SetShortcut(0, 0, 5, 0x30C2));
        c.Collect(0.6);
        c.LeaveWorld();
        Check(c.WaitFor(() => c.Has(0x10027), 3), "leaving the world is confirmed again");
        c.Collect(0.5); c.Drain();
        mark = c.Transcript.Count;
        Check(c.EnterWorld(id), "the character enters the world a third time");
        c.SceneRenderingComplete(); c.Collect(1.5);
        var third = OptionsOf(c.Transcript.Skip(mark));
        Check(third.WellFormed && Filled(third).SequenceEqual([0, 1, 2, 6, 7]) && third.Hotbar[0] == (Skill, 0xB0UL) && third.Hotbar[5] is null,
            "putting a skill in a slot and emptying another is kept too");
        Check(third.Layout.TryGetValue(0, out var kept) && kept.Count == 6, "and the window layout is still there at the third login");

        // ---- the Compass (0.4.59, your "fix compass to show also") ----------------------------------------------
        // The game's radar in the top right, window 0x6433C3C7: closed once (its Radar key), it was kept closed at every login.
        // Now it comes back open, unless the character turned it off with @compass off.
        const uint Compass = 0x6433C3C7;
        var closed = (byte[])Wire.LayoutUploadSixth.Clone();
        var compassAt = Enumerable.Range(0, 6).Select(i => 36 + 24 * i).First(at => BitConverter.ToUInt32(closed, at) == Compass);
        BitConverter.GetBytes(0u).CopyTo(closed, compassAt + 20);
        bool? CompassOpen(IEnumerable<byte[]> messages) =>
            OptionsOf(messages) is var o && o.WellFormed && o.Layout.TryGetValue(0, out var windows) && windows.TryGetValue(Compass, out var w) ? w[4] == 1 : null;
        c.Drain(); c.Script(Wire.LayoutUploadRequest, closed); c.Collect(0.5);
        c.LeaveWorld(); c.WaitFor(() => c.Has(0x10027), 3); c.Collect(0.5); c.Drain();
        mark = c.Transcript.Count;
        Check(c.EnterWorld(id), "with the Compass closed in its saved layout, the character enters again");
        c.SceneRenderingComplete(); c.Collect(1.5);
        Check(CompassOpen(c.Transcript.Skip(mark)) == true, "and the Compass comes back open in the top right");
        void Say(string text) => c.Script(Wire.SayRequest, Wire.Text(text));
        c.Drain(); Say("@compass off");
        Check(c.WaitFor(() => Wire.Chats(c.Inbox).Any(t => t.StartsWith("The Compass is off", StringComparison.Ordinal)), 3), "@compass off turns it off");
        c.LeaveWorld(); c.WaitFor(() => c.Has(0x10027), 3); c.Collect(0.5); c.Drain();
        mark = c.Transcript.Count;
        Check(c.EnterWorld(id) && true, "the character enters again");
        c.SceneRenderingComplete(); c.Collect(1.5);
        Check(CompassOpen(c.Transcript.Skip(mark)) == false, "and the Compass stays closed, as chosen");
        c.Drain(); Say("@compass on");
        Check(c.WaitFor(() => Wire.Chats(c.Inbox).Any(t => t.StartsWith("The Compass is on", StringComparison.Ordinal)), 3) && CompassOpen(c.Inbox) == true,
            "@compass on brings it back, sent at once with the layout");

        // ---- an attack technique the character trains goes on the bar by itself (0.4.60, your "enable to drag skills to the
        // quickslot of what the attacks are available techniques") ----------------------------------------------------------
        const ulong UnpredictableBlow = 0xB2;
        c.Drain(); c.Script(Wire.TrainRequest, Wire.Integer((uint)UnpredictableBlow));
        Check(c.WaitFor(() => Wire.Chats(c.Inbox).Any(t => t.StartsWith("On your quickslot bar: Unpredictable Blow (slot ", StringComparison.Ordinal)), 3) &&
              OptionsOf(c.Inbox) is { WellFormed: true } trained && trained.Hotbar.Contains((Skill, UnpredictableBlow)) &&
              trained.Hotbar[1] == (Skill, 0xCFUL) && trained.Hotbar[6] == (Item, items[0]),
            $"training Unpredictable Blow puts it in the first empty quickslot and sends the bar again, the other slots as they were ({string.Join(" | ", Wire.Chats(c.Inbox).TakeLast(2))})");
        // Taken off the bar, it stays off at the next login; @quickslots puts it back.
        var at = (uint)OptionsOf(c.Inbox).Hotbar.IndexOf((Skill, UnpredictableBlow));
        c.Drain(); c.Script(Wire.SetShortcutRequest, Wire.SetShortcut(0, 0, at, 0x30C1)); c.Collect(0.5);
        c.LeaveWorld(); c.WaitFor(() => c.Has(0x10027), 3); c.Collect(0.5); c.Drain();
        mark = c.Transcript.Count;
        Check(c.EnterWorld(id), "the character enters again after taking the technique off the bar");
        c.SceneRenderingComplete(); c.Collect(1.5);
        Check(!OptionsOf(c.Transcript.Skip(mark)).Hotbar.Contains((Skill, UnpredictableBlow)), "a technique taken off the bar stays off at the next login");
        c.Drain(); Say("@quickslots");
        Check(c.WaitFor(() => Wire.Chats(c.Inbox).Any(t => t.Contains("Put back on the bar: Unpredictable Blow")), 3) &&
              OptionsOf(c.Inbox).Hotbar.Contains((Skill, UnpredictableBlow)), "@quickslots lists the techniques and puts it back on the bar");

        c.Drain();
        c.LeaveWorld();
        Check(c.WaitFor(() => c.Has(0x10027), 3), "leaving the world is confirmed once more");
        c.Collect(0.5); c.Drain();
        c.DeleteCharacter(id);
        Check(c.WaitFor(() => c.Has((uint)AC2RE.Definitions.MessageOpcode.Login__CharacterSet), 3), "the character is deleted");
        c.Logoff();
        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        return failures;
    }
}
