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
    client.Collect(5.2);
    Approach(entrance);
    Check(client.Transcript.Any(m => m.Length > 12 && BitConverter.ToUInt32(m, 0) == Wire.CreateObject && BitConverter.ToUInt64(m, 4) == entrance.Id),
        "the surface vault entrance appears in the scene");
    Use(entrance);
    Check(client.WaitFor(() => Said("is sealed"), 3) && !Wire.PositionsOf(client.Inbox, id.id).Any(),
        "a sealed vault refuses entry without a glyph");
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
Console.WriteLine(failures == 0 ? "ALL GLYPH REPLAY CHECKS PASSED" : $"{failures} FAILED");
return failures;
