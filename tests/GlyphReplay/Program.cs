using System.Text;
using System.Diagnostics;
using System.Text.Json;
using GameplayReplay;
using MODAC2.Server;

if (args.Length < 2) { Console.WriteLine("Usage: GlyphReplay <server.exe> <game directory> [port]"); return 2; }
var port = args.Length > 2 ? int.Parse(args[2]) : 29380;
var scratch = Path.Combine(Path.GetTempPath(), "modac2-glyphs-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(scratch);
var data = Path.Combine(scratch, "characters.json");
// The catalogue and the isolated server must load the same content update. Otherwise the
// replay chooses a hoarder that is absent on the server and expects a different vault route.
LiveWorld.SetNow(new DateTime(2026, 11, 1, 12, 0, 0));
var world = WorldPopulation.Load(args[1]);
var failures = 0;
void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
using var server = new Process { StartInfo = new ProcessStartInfo(Path.GetFullPath(args[0])) {
    UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true } };
foreach (var arg in new[] { "--bind", "127.0.0.1", "--port", port.ToString(), "--dats", args[1], "--data", data, "--dev", "--movecheck", "log", "--live-now", "2026-11-01 12:00" })
    server.StartInfo.ArgumentList.Add(arg);
server.Start();
var stdout = server.StandardOutput.ReadToEndAsync();
var stderr = server.StandardError.ReadToEndAsync();
try
{
    var deadline = DateTime.UtcNow.AddSeconds(20);
    while (!server.HasExited && !System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(p => p.Port == port + 1) && DateTime.UtcNow < deadline)
        Thread.Sleep(100);
    using var client = new ReplayClient(port);
    var error = client.Connect();
    Check(error is null, "glyph replay logs in to its isolated scratch server");
    if (error is not null) throw new InvalidOperationException(error);
    var id = client.CreateCharacter("Glyphwalker");
    Check(id.id != 0 && client.EnterWorld(id), "a new character enters the world");
    client.SceneRenderingComplete(); client.Collect(1.5);
    void Say(string text) { client.Drain(); client.Script(Wire.SayRequest, Wire.Text(text)); }
    bool Said(string text) => Wire.Chats(client.Inbox).Any(t => t.Contains(text, StringComparison.OrdinalIgnoreCase));
    List<SavedItem> Items()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(data));
        return JsonSerializer.Deserialize<List<SavedItem>>(doc.RootElement.EnumerateArray().Single(c => c.GetProperty("Name").GetString() == "Glyphwalker").GetProperty("Items"))!;
    }
    void Give(string key)
    {
        Say("@glyph " + key);
        Check(client.WaitFor(() => Said("You are given"), 3), $"development aid grants {key}'s glyph");
    }
    void Approach(WorldActor actor)
    {
        client.SendPosition(actor.At.Cell, actor.At.X, actor.At.Y - 1, actor.At.Z, exactCell: true);
        client.Collect(1.3); client.Drain();
    }
    void Use(WorldActor actor) => client.Script(Wire.UseRequest, Wire.UseObject(actor.Id, id.id));
    var vault = world.Glyphs.Vaults.Single(v => v.Key == "Arwic");
    var entrance = vault.Entrance!;
    Console.WriteLine($"NOTE  the Arwic Vault's door leads to {vault.Dungeon?.Name ?? "?"} (0x{vault.Dungeon?.Landblock ?? 0:X4}), level {entrance.RequiredLevel}; " +
        $"its creatures: {string.Join(", ", world.Actors.Values.Where(a => a.IsCreature && vault.Dungeon is not null && a.At.Cell >> 16 == vault.Dungeon.Landblock && OutdoorGrid.IsIndoor(a.At.Cell)).GroupBy(a => (a.Name, a.Level)).Select(g => $"{g.Count()} {g.Key.Name} L{g.Key.Level}"))}");
    // The door asks the level of the dungeon it leads to (the Arwic Mines' 3 since 0.4.58 restored their Drudge Outcasts), before
    // its glyph: the character reaches it first, so what is tested here is the seal.
    if (entrance.RequiredLevel > 1)
    {
        Say($"@xp {PlayerProgression.ForNumber(entrance.RequiredLevel).Experience}");
        Check(client.WaitFor(() => Said($"reached level {entrance.RequiredLevel}"), 4), $"the character reaches the door's level {entrance.RequiredLevel}");
    }
    client.Collect(5.2);
    Approach(entrance);
    Check(client.Transcript.Any(m => m.Length > 12 && BitConverter.ToUInt32(m, 0) == Wire.CreateObject && BitConverter.ToUInt64(m, 4) == entrance.Id),
        "the surface vault entrance appears in the scene");
    Use(entrance);
    Check(client.WaitFor(() => Said("is sealed"), 3) && !Wire.PositionsOf(client.Inbox, id.id).Any(),
        $"a sealed vault refuses entry without a glyph ({string.Join(" | ", Wire.Chats(client.Inbox).TakeLast(5))}; {Wire.PositionsOf(client.Inbox, id.id).Count()} move(s))");
    Give("Oriad");
    Approach(entrance); Use(entrance);
    Check(client.WaitFor(() => Said("is sealed"), 3) && Items().Any(i => i.Name == "Oriad Glyph"),
        "another vault's glyph is refused and retained");
    Give("Arwic"); Give("Arwic");
    var deep = world.Glyphs.Vaults.First(v => v.Key is not ("Oriad" or "Arwic") && v.Entrance!.RequiredLevel > 10);
    Give(deep.Key);
    Approach(deep.Entrance!); Use(deep.Entrance!);
    Check(client.WaitFor(() => Said("requires level"), 3) && Items().Any(i => i.Name == deep.Glyph),
        "a level-gated vault retains its matching glyph when entry is refused");
    Say($"@xp {PlayerProgression.ForNumber(50).Experience}");
    Check(client.WaitFor(() => Said("You reached level 50"), 3), "the traveller reaches the vault route's required level");
    client.Drain(); client.LeaveWorld();
    Check(client.WaitFor(() => client.Has(0x10027), 3), "leaving before using a glyph succeeds");
    client.Collect(0.5); client.Drain();
    Check(client.EnterWorld(id), "the character logs back in with its saved glyphs");
    client.SceneRenderingComplete(); client.Collect(5.2);
    Say("@glyphs Arwic");
    Check(client.WaitFor(() => Said("Kingsland route; original destination unavailable"), 3),
        "vault advice identifies the authored route and its entrance");
    Check(Items().Count(i => i.Name == "Arwic Glyph") == 2, "both identical glyphs survive relogging with their own names");
    var carriedKeys = Items().Where(i => i.Name == "Arwic Glyph").Select(i => i.Id).ToArray();
    Approach(entrance); Use(entrance);
    Check(client.WaitFor(() => Wire.PositionsOf(client.Inbox, id.id).Any(p => p.Cell == entrance.Destination!.Cell), 4),
        "the matching glyph opens its vault and travels to the announced dungeon");
    Check(Items().Count(i => i.Name == "Arwic Glyph") == 1 && Items().Count(i => i.Name == "Oriad Glyph") == 1,
        "opening consumes exactly one matching glyph and preserves the other vault's glyph");
    var consumedKey = carriedKeys.Except(Items().Select(i => i.Id)).Single();
    var keyCreate = client.Transcript.Last(m => m.Length > 28 && BitConverter.ToUInt32(m, 0) == Wire.CreateObject && BitConverter.ToUInt64(m, 4) == consumedKey);
    Check(client.Inbox.Any(m => m.Length >= 16 && BitConverter.ToUInt32(m, 0) == Wire.DestroyObject && BitConverter.ToUInt64(m, 4) == consumedKey &&
        BitConverter.ToUInt16(m, 12) == BitConverter.ToUInt16(keyCreate, 24)), "a glyph consumed after relogging is removed with its current lifetime stamp");
    // The vault's story shard (0.4.60, your "Arwic glyph does not have a crystal at the end of it, that tells the story"): at the
    // far end of the place the glyph opens. Coming near reveals it only; using it shows its vision and rewards once.
    var shard = world.Shards.ForGlyph(vault.Glyph);
    // Where the retail game had it: the Arwic Vault's inner chamber (0x00BD, reached from the Drudge Keeper's room), in the beam of
    // light between its two flames (your screenshot), as the captures saw it.
    Check(shard is { Name: "Arwic Shard", Retail: true } && shard.Actor.At.Cell == 0x00BD0100 && Math.Abs(shard.Actor.At.Y - 136.33f) < 0.5f &&
          world.Actors.Values.Any(a => a.IsPortal && a.Destination?.Cell >> 16 == 0x00BD),
        $"the Arwic Shard stands where the retail game had it, in the vault's inner chamber (0x{shard?.Actor.At.Cell:X8} ({shard?.Actor.At.X:0.0}, {shard?.Actor.At.Y:0.0}, {shard?.Actor.At.Z:0.0})), reached by a portal");
    if (shard is not null)
    {
        var level = Math.Max(1u, entrance.RequiredLevel);
        var reward = PlayerProgression.ForNumber(level + world.Shards.RewardLevels).Experience - PlayerProgression.ForNumber(level).Experience;
        client.Collect(5.2); client.Drain();
        var traveller = JsonSerializer.Deserialize<List<SavedCharacter>>(File.ReadAllText(data))!.Single(c => c.Name == "Glyphwalker");
        reward += reward * (uint)CharacterAttributes.ExperiencePercent(traveller.Attributes) / 100;
        client.SendPosition(shard.Actor.At.Cell, shard.Actor.At.X, shard.Actor.At.Y - 1, shard.Actor.At.Z, exactCell: true);
        Check(client.WaitFor(() => client.Transcript.Any(m => m.Length > 12 && BitConverter.ToUInt32(m, 0) == Wire.CreateObject && BitConverter.ToUInt64(m, 4) == shard.Actor.Id), 4),
            "the shard appears in the scene at the far end");
        client.Collect(1.2);
        Check(!Said("The Arwic Shard glows") && !Said("witnessed a secret from Dereth's past") && !Wire.Calls(client.Inbox).Any(c => c.Function == 0x82130021),
            "walking within reach reveals the shard without interrupting movement with its vision");
        Use(shard.Actor);
        Check(client.WaitFor(() => Said("The Arwic Shard glows") && Said("witnessed a secret from Dereth's past"), 4) && Said("Cragstone's Fall") &&
              Said("The story of the rise of the Drudges, and the fall of Cragstone.") && Said($"gain {reward:#,0} experience") && Said("protected by the Shard's magic"),
            $"using it shows its vision: Cragstone's Fall, the Shard's protection and {reward:#,0} experience ({string.Join(" | ", Wire.Chats(client.Inbox).TakeLast(5))})");
        // In the game itself (your "the shard is suppose to fill in the story GUI in the game" and "the circle must be checked"):
        // its Story scene (OstethScene1, 0x40000009) played by the game's scene player (WM_Quest 0x82130021, a gmSceneInfoList
        // whose keyframes tell the vision's lines) and added to the Quest panel's Story page (0x82130023: 0, add, the scene).
        const uint Scene = 0x40000009;
        byte[] Int(uint v) => [.. BitConverter.GetBytes(1u), .. BitConverter.GetBytes(v)];
        client.WaitFor(() => Wire.Calls(client.Inbox).Any(c => c.Function == 0x82130021) && Wire.Calls(client.Inbox).Any(c => c.Function == 0x82130023), 3);
        var played = Wire.Calls(client.Inbox).FirstOrDefault(c => c.Function == 0x82130021);
        Check(played.Args is { Length: > 40 } scene && BitConverter.ToUInt32(scene, 20) == 0xFFFF00A4 && BitConverter.ToUInt32(scene, 24) == 1 &&
              BitConverter.ToUInt32(scene, 28) == Scene,
            $"the game is sent the Story scene to play: a gmSceneInfoList of one scene, 0x{Scene:X8} ({played.Args?.Length ?? 0} bytes)");
        // As the data keeps it (0.4.65: ActOsteth's OstethScene1): its own name (Cragstone's Fall, 0xD41385E6 in table 0x25000A57),
        // its 20 keyframes with their pictures (800x450 JPEG surfaces such as 0x410052B9, Cragstone at sunset) and its music, and
        // its text keyframes told with the shard's subtitles (the 2002 English data left them empty).
        var sceneWords = played.Args is { } sw ? Enumerable.Range(0, sw.Length / 4).Select(i => BitConverter.ToUInt32(sw, i * 4)).ToList() : [];
        Check(sceneWords.Count > 12 && sceneWords[8] == 0xD41385E6 && sceneWords[9] == 0x25000A57 && sceneWords[11] == 0x40000005 && sceneWords[12] == 1 &&
              sceneWords[15] == 20 && sceneWords.Contains(0x410052B9) && sceneWords.Contains(0x4100513B) && sceneWords.Contains(0x2C0001D5),
            "the scene is the data's own: Cragstone's Fall, act Osteth, 20 keyframes with their pictures and music");
        Check(Encoding.Unicode.GetString(played.Args ?? []).Length > 0 && world.Shards.ForGlyph(vault.Glyph)!.Film.Subtitles.Count == 10,
            "and its ten text keyframes have the shard's subtitles");
        var granted = Wire.Calls(client.Inbox).FirstOrDefault(c => c.Function == 0x82130023);
        Check(granted.Args is { } add && add.SequenceEqual([.. Int(0), .. Int(1), .. Int(Scene)]), "and the scene is added to the Story page: UpdateStoryQuest_Done(0, add, 0x40000009)");
        client.Collect(2.5); client.Drain(); Use(shard.Actor);
        Check(client.WaitFor(() => Said("The Arwic Shard glows") && Wire.Calls(client.Inbox).Any(c => c.Function == 0x82130021), 3) && !Said("witnessed a secret") &&
              client.Inbox.Any(m => m.Length >= 20 && BitConverter.ToUInt32(m, 0) == 0x1007F && BitConverter.ToUInt64(m, 4) == id.id && m.Skip(16).Chunk(4).Any(w => BitConverter.ToUInt32(w) == 0x4100011C)) &&
              Wire.Calls(client.Inbox).Any(c => c.Function == 0x82130021),
            $"using it plays its vision again, the character praying, without a second reward ({string.Join(" | ", Wire.Chats(client.Inbox).TakeLast(3))}; " +
            $"reward {Said("witnessed a secret")}, prayer {client.Inbox.Any(m => m.Length >= 20 && BitConverter.ToUInt32(m, 0) == 0x1007F && BitConverter.ToUInt64(m, 4) == id.id && m.Skip(16).Chunk(4).Any(w => BitConverter.ToUInt32(w) == 0x4100011C))}, " +
            $"behaviours {string.Join(",", client.Inbox.Where(m => m.Length >= 20 && BitConverter.ToUInt32(m, 0) == 0x1007F && BitConverter.ToUInt64(m, 4) == id.id).Select(m => Convert.ToHexString(m, 16, Math.Min(16, m.Length - 16))))}, scene {Wire.Calls(client.Inbox).Any(c => c.Function == 0x82130021)})");
        client.Collect(2.5); client.Drain();
        client.Script(Wire.EnterCombatRequest, Wire.Identity(shard.Actor.Id));
        Check(client.WaitFor(() => Said("The Arwic Shard glows"), 3) && !Said("Select a living enemy"),
            $"attacking it shows its vision too ({string.Join(" | ", Wire.Chats(client.Inbox).TakeLast(3))})");
        // The scene is kept: saved with the character, and in the act registry of every session start (Story page: Osteth, 0x40000005).
        using (var saved = JsonDocument.Parse(File.ReadAllText(data)))
            Check(saved.RootElement.EnumerateArray().Single(c => c.GetProperty("Name").GetString() == "Glyphwalker").GetProperty("StoryScenes").EnumerateArray().Any(v => v.GetUInt32() == Scene),
                "the Story scene is saved with the character");
        client.Drain(); client.LeaveWorld(); client.WaitFor(() => client.Has(0x10027), 3); client.Collect(0.5); client.Drain();
        Check(client.EnterWorld(id), "the character logs back in");
        client.SceneRenderingComplete(); client.Collect(3);
        var session = Wire.Calls(client.Transcript).Last(c => c.Function == Wire.InitializeCall);
        var words = Enumerable.Range(0, session.Args.Length / 4).Select(i => BitConverter.ToUInt32(session.Args, i * 4)).ToList();
        var hash = words.IndexOf(0x02000001);
        Check(hash > 0 && words[hash + 1] == 0x40000005 && words.Skip(hash).Take(16).Contains(Scene) && words.Contains(0xFFFF000A),
            "at the next session start the act registry lists it under Osteth, so the Story page shows it checked");
    }
    var exit = vault.Dungeon!.Exit;
    client.Collect(5.2); Approach(exit); Use(exit);
    Check(client.WaitFor(() => Wire.PositionsOf(client.Inbox, id.id).Any(p => !DungeonCells.IsIndoor(p.Cell)), 4),
        "the destination dungeon has a working exit to the surface");

    // A real creature death, corpse window and recorded 2002 pickup request, rather than only the grant command.
    Say("@glyphs always");
    Check(client.WaitFor(() => Said("Every hoarding creature"), 3), "development mode makes glyph drops deterministic");
    var hoarder = world.Actors.Values.Where(a => a.Glyph is not null && !DungeonCells.IsIndoor(a.At.Cell)).OrderBy(a => a.Maximum).First();
    client.Collect(5.2); Approach(hoarder);
    client.Script(Wire.EnterCombatRequest, Wire.Identity(hoarder.Id));
    Check(client.WaitFor(() => Said("You defeated"), 60), "a hoarding creature is defeated through combat");
    Check(client.WaitFor(() => Said("It hoarded"), 3), "the kill announces a glyph on the corpse");
    client.ApproachLastReport(hoarder.Id); // where it fell (since 0.4.53 a creature low on health may flee first)
    client.Drain(); Use(hoarder);
    Check(client.WaitFor(() => Wire.Calls(client.Inbox).Any(c => c.Function == Wire.OpenedLootCall), 3), "the hoarder's corpse opens in the 2002 loot layout");
    var loot = Wire.Calls(client.Inbox).Where(c => c.Function == Wire.OpenedLootCall).Select(c => Wire.ReadOpenedLoot(c.Args)).FirstOrDefault();
    var before = Items().Count(i => i.Entity == VaultGlyphs.GlyphEntity);
    foreach (var item in loot.Items ?? [])
    {
        client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(item, id.id));
        Check(client.WaitFor(() => Said("Loot collected."), 3), "a corpse item is collected by double-click");
    }
    Check(Items().Count(i => i.Entity == VaultGlyphs.GlyphEntity) == before + 1 && Items().Any(i => i.Name == hoarder.Glyph),
        "corpse pickup saves exactly one correctly named vault glyph");
    client.Drain(); client.Script(0x820E000C, Wire.Identity(hoarder.Id));
    Check(client.WaitFor(() => Wire.Calls(client.Inbox).Any(c => c.Function == Wire.OpenedLootCall), 3) &&
        Wire.Calls(client.Inbox).Where(c => c.Function == Wire.OpenedLootCall).Select(c => Wire.ReadOpenedLoot(c.Args)).All(c => c.Items.Count == 0),
        "opening an emptied corpse completes the native request with an empty item list");
    ScriptLibrary.Audit(client.Transcript, args[1], Check);
    client.LeaveWorld(); client.Collect(0.5); client.Logoff();
    server.StandardInput.WriteLine("stop"); server.StandardInput.Flush();
    Check(server.WaitForExit(5000) && server.ExitCode == 0, "the scratch server shuts down cleanly");
}
finally
{
    if (!server.HasExited) { server.Kill(); server.WaitForExit(); }
    File.WriteAllText(Path.Combine(scratch, "server.log.txt"), stdout.GetAwaiter().GetResult());
    File.WriteAllText(Path.Combine(scratch, "server.err.txt"), stderr.GetAwaiter().GetResult());
    Console.WriteLine($"Glyph replay evidence: {scratch}");
}
Check(stderr.Result.Length == 0 && !stdout.Result.Contains("WARNING"), "the server reports no warnings or errors");
Check(ReplayClient.CrashRisks.Count == 0, "nothing the 2002 game would crash on was sent" + string.Concat(ReplayClient.CrashRisks.Distinct().Select(r => $"; {r}")));
Console.WriteLine(failures == 0 ? "ALL GLYPH REPLAY CHECKS PASSED" : $"{failures} FAILED");
return failures;
