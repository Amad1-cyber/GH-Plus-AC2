using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Text.Json;
using AC2RE.Definitions;
using GameplayReplay;
using MODAC2;
using MODAC2.WorldCraft;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        var failed = 0;
        void Check(bool ok, string message) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {message}"); if (!ok) failed++; }
        var sequence = new EditorSequence();
        Check(!Enumerable.Range(0, 9).Any(i => sequence.Press(0x30, i * 100)) && sequence.Press(0x30, 1000), "exactly ten zero releases unlock the PIN prompt");
        sequence = new(); sequence.Press(0x30, 0); sequence.Press(0x41, 100);
        Check(!Enumerable.Range(0, 9).Any(i => sequence.Press(0x30, 200 + i * 100)), "another key resets the sequence");
        Check(!sequence.Press(0x30, 20000), "a long gap resets the sequence");
        // The editor PIN is never written in the source (a plain hash of an 8-digit PIN is reversed in seconds): Mod-AC2's own is
        // checked only when given in MODAC2_EDITOR_PIN; the comparison and a host's own PIN (GH+ AC2) are checked with test PINs.
        Check(!EditorSequence.VerifyPin("00000000") && !EditorSequence.VerifyPin("12345678") && !EditorSequence.VerifyPin(""), "wrong PINs are refused");
        if (Environment.GetEnvironmentVariable("MODAC2_EDITOR_PIN") is { Length: > 1 } configured)
            Check(EditorSequence.VerifyPin(configured) && !EditorSequence.VerifyPin(configured[..^1]), "the configured PIN is required; a partial PIN is refused");
        var testHash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("2580"));
        Check(EditorSequence.Matches("2580", testHash) && !EditorSequence.Matches("2581", testHash) && !EditorSequence.Matches("258", testHash),
            "the PIN comparison accepts only the exact PIN");
        var hostPin = Path.Combine(Path.GetTempPath(), "modac2-editor-pin-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            Check(HostEditorPin.Check("12") is not null && HostEditorPin.Check("12ab") is not null && HostEditorPin.Check("123456789") is not null &&
                  HostEditorPin.Check("2580") is null, "a host's own editor PIN is 4-8 digits");
            HostEditorPin.ChooseAt(hostPin, "2580");
            Check(HostEditorPin.MatchesAt(hostPin, "2580") && !HostEditorPin.MatchesAt(hostPin, "2581") && !HostEditorPin.MatchesAt(hostPin, "258") &&
                  !File.ReadAllText(hostPin).Contains("\"2580\""), "a host's own editor PIN is kept salted and slow-hashed, and only that PIN opens the editor");
        }
        finally { File.Delete(hostPin); }
        var doc = new CraftDocument();
        try { doc.Climate.RainAmount = 2; doc.Validate(); Check(false, "invalid rain refused"); }
        catch (InvalidDataException) { Check(true, "invalid climate values are refused before writing"); }
        // 0.5.4: respawn times, conversation pages and the editor's own state; a schema 1 document still loads.
        {
            var temp = Path.Combine(Path.GetTempPath(), "modac2-craft-schema-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(temp, "{\"Schema\":1,\"Actors\":[],\"PlayerStarts\":{},\"Climate\":{}}");
                var old = CraftDocument.Load(temp);
                var edited = new CraftActor { Id = "8140FC0000000002", TemplateId = "8140FC0000000002", Name = "Camp Guard", Kind = "Enemy", RespawnSeconds = 45,
                    Lines = ["First page.", "Second page."] };
                old.Actors.Add(edited); old.Editor.Hidden.Add(edited.Id); old.Editor.Groups["Camp"] = [edited.Id];
                old.Editor.Prefabs.Add(new CraftPrefab { Name = "Camp", Parts = [new CraftPrefabPart { TemplateId = edited.Id, Name = "Camp Guard", DX = 4, DY = -3 }] });
                old.Save(temp);
                var back = CraftDocument.Load(temp);
                Check(back.Schema == 2 && back.Actors[0].RespawnSeconds == 45 && back.Actors[0].Lines.SequenceEqual(["First page.", "Second page."]) &&
                      back.Editor.Hidden.SequenceEqual([edited.Id]) && back.Editor.Groups["Camp"].SequenceEqual([edited.Id]) && back.Editor.Prefabs[0].Parts[0].DX == 4,
                    "a schema 1 world loads, and respawn times, conversation pages, hidden placements, groups and prefabs survive a save as schema 2");
                foreach (var (bad, what) in new (Action<CraftActor>, string)[] { (a => a.RespawnSeconds = -1, "a negative respawn time"),
                             (a => a.Lines = ["line\u0001"], "a control character in a page"), (a => a.Lines = Enumerable.Repeat("x", 41).ToList(), "41 pages") })
                {
                    var copy = CraftDocument.Clone(edited); bad(copy);
                    try { copy.Validate(); Check(false, $"{what} is refused"); } catch (InvalidDataException) { Check(true, $"{what} is refused before writing"); }
                }
            }
            finally { File.Delete(temp); }
        }
        // World Craft 1's world registry (0.5.4): a world other than Kingsland registers its own admin account and password.
        {
            var dir = Path.Combine(Path.GetTempPath(), "modac2-craft-admin-" + Guid.NewGuid().ToString("N"));
            try
            {
                var admin = new MODAC2.WorldCraftApp.WorldAdmin(Path.Combine(dir, "world-craft.json"));
                Check(!admin.Registered && MODAC2.WorldCraftApp.WorldAdmin.Check("ab", "long enough 1", "long enough 1") is not null &&
                      MODAC2.WorldCraftApp.WorldAdmin.Check("Host One", "short", "short") is not null &&
                      MODAC2.WorldCraftApp.WorldAdmin.Check("Host One", "host one", "host one") is not null &&
                      MODAC2.WorldCraftApp.WorldAdmin.Check("Host One", "long enough 1", "long enough 2") is not null &&
                      MODAC2.WorldCraftApp.WorldAdmin.Check("Host One", "long enough 1", "long enough 1") is null,
                    "a world's registration refuses a short account or password, the account as password and two different passwords");
                admin.Register("Host One", "long enough 1");
                var stored = File.ReadAllText(Path.Combine(dir, "world-admin.json"));
                Check(admin.Registered && admin.Verify("Host One", "long enough 1") && admin.Verify("host one", "long enough 1") &&
                      !admin.Verify("Host One", "long enough 2") && !admin.Verify("Host Two", "long enough 1") && !stored.Contains("long enough"),
                    "the registered account and password open the world, a wrong one does not, and only a salted hash is kept");
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }
        // Send to world (0.5.5): one world's edits into another's document; the same placement replaced, new ones added, the target's own kept,
        // species starts merged, and a placement whose template the target lacks found before anything is written.
        {
            var source = new CraftDocument(); var target = new CraftDocument();
            source.Actors.Add(new CraftActor { Id = "8140FC0000000009", TemplateId = "8140000000010015", Name = "Portal copy", Kind = "Portal" });
            source.Actors.Add(new CraftActor { Id = "8140000000010015", TemplateId = "8140000000010015", Name = "Portal moved", Kind = "Portal", X = 10 });
            source.PlayerStarts["Human"] = new CraftPoint { Cell = "75B90031", X = 140, Y = 15, Z = 126 };
            target.Actors.Add(new CraftActor { Id = "8140000000010015", TemplateId = "8140000000010015", Name = "Old edit", Kind = "Portal" });
            target.Actors.Add(new CraftActor { Id = "8140FC0000000001", TemplateId = "8140000000010015", Name = "Kept", Kind = "Portal" });
            source.Regions.Add(new CraftRegion { Name = "Market", Kind = CraftRegionKind.Safe });
            target.Regions.Add(new CraftRegion { Id = source.Regions[0].Id, Name = "Old Market", Kind = CraftRegionKind.Safe });
            var (added, replaced, starts, regions) = MODAC2.WorldCraftApp.CraftMerge.Into(source, target);
            Check(added == 1 && replaced == 1 && starts == 1 && regions == 1 && target.Regions.Single().Name == "Market" &&
                  target.Actors.Count == 3 && target.Actors.Any(a => a.Name == "Portal moved") &&
                  !target.Actors.Any(a => a.Name == "Old edit") && target.Actors.Any(a => a.Name == "Kept") && target.PlayerStarts.ContainsKey("Human"),
                "Send to world puts one world's edits into another: the same placement replaced, a new one added, the target's own kept, starts merged");
            var catalog = Path.Combine(Path.GetTempPath(), "modac2-merge-catalog-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(catalog, "[{\"Id\":\"8140000000099999\"}]");
                Check(MODAC2.WorldCraftApp.CraftMerge.MissingTemplates(source, catalog).Count == 2 &&
                      MODAC2.WorldCraftApp.CraftMerge.MissingTemplates(source, catalog + ".none").Count == 0,
                    "a placement whose template the target world lacks is found before anything is sent (the target's server would refuse the whole document)");
            }
            finally { File.Delete(catalog); }

            // All 29 geological landforms sample finite elevations; subdiv 2 and subdiv 4 vertex keys round-trip without colliding.
            foreach (var form in Enum.GetValues<CraftLandForm>())
            {
                var peak = double.MinValue;
                var valley = double.MaxValue;
                for (var uy = 0; uy <= 8; uy++)
                    for (var ux = 0; ux <= 8; ux++)
                    {
                        var (h, _) = LandFormations.Sample(form, ux / 8.0, uy / 8.0, 0.45, 7);
                        if (!double.IsFinite(h)) throw new InvalidDataException($"Non-finite landform height for {form}.");
                        peak = Math.Max(peak, h);
                        valley = Math.Min(valley, h);
                    }
                if (form != CraftLandForm.Flat && peak - valley < 0.05)
                    throw new InvalidDataException($"Landform {form} produced flat relief ({peak - valley:0.###}).");
            }
            var key2 = CraftLandVertex.Key(4096, 4096, 2);
            var key4 = CraftLandVertex.Key(8192, 8192, 4);
            var (x2, y2) = CraftLandVertex.Coordinates(key2, 2);
            var (x4, y4) = CraftLandVertex.Coordinates(key4, 4);
            Check(key2 != key4 && x2 == 4096 && y2 == 4096 && x4 == 8192 && y4 == 8192,
                "all 29 World Craft geological landforms produce finite contours and subdiv 2 / 4 vertex keys stay isolated");
        }
        if (args.Length < 2) return failed == 0 ? 0 : 1;
        var exe = Path.GetFullPath(args[0]); var folder = Path.GetDirectoryName(exe)!; var game = args[1];
        // A MOD-AC2Server Tool world's layout (0.5.4): its own world-craft.json and editor-runtime in its world folder, given to the
        // server with --world-craft and --editor-runtime, and opened in World Craft with --world.
        var worldFolder = Path.Combine(folder, "craft-world");
        var runtime = Path.Combine(worldFolder, "editor-runtime");
        var path = Path.Combine(worldFolder, "world-craft.json");
        if (File.Exists(path) || File.Exists(Path.Combine(folder, "content", "world-craft.json")))
            throw new IOException("Use an isolated server folder without existing world craft overrides.");
        Directory.CreateDirectory(worldFolder);
        File.WriteAllText(Path.Combine(worldFolder, "profile.json"), JsonSerializer.Serialize(new { Title = "Craft Test", GameFolder = game }));
        doc = new(); doc.PlayerStarts["Human"] = new() { Cell = "75B90031", X = 146, Y = 15, Z = 126.5f };
        doc.Climate.OverrideStartHour = true; doc.Climate.StartHour = 12; doc.Save(path);
        var save = Path.Combine(folder, "craft-test-characters.json");
        var usedPorts = IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Select(e => e.Port).ToHashSet();
        var gamePort = Enumerable.Range(29470, 29).First(port => !usedPorts.Contains(port) && !usedPorts.Contains(port + 1));
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in new[] { "--bind", "127.0.0.1", "--port", gamePort.ToString(System.Globalization.CultureInfo.InvariantCulture), "--dats", game, "--data", save, "--dev", "--movecheck", "log",
                     "--world-craft", path, "--editor-runtime", runtime }) info.ArgumentList.Add(arg);
        using var server = Process.Start(info)!; var stdout = server.StandardOutput.ReadToEndAsync(); var stderr = server.StandardError.ReadToEndAsync();
        try
        {
            var until = DateTime.UtcNow.AddSeconds(40);
            while ((!IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(e => e.Port == gamePort + 1) ||
                !File.Exists(Path.Combine(runtime, "catalog.json"))) && !server.HasExited && DateTime.UtcNow < until) Thread.Sleep(100);
            var catalog = JsonSerializer.Deserialize<List<CraftActor>>(File.ReadAllText(Path.Combine(runtime, "catalog.json")))!;
            Check(catalog.Count > 5000 && catalog.Any(a => a.Kind == "NPC") && catalog.Any(a => a.Kind == "Enemy") && catalog.Any(a => a.Kind == "Prop"), "runtime catalog contains supported props, NPCs and enemy templates");
            Check(catalog.Any(a => a.Kind == "NPC" && a.Lines.Count > 0) && !File.Exists(Path.Combine(folder, "content", "world-craft.json")) &&
                  File.Exists(Path.Combine(runtime, "terrain.bin")) || WaitTerrain(runtime),
                "the world's own --world-craft and --editor-runtime are used: the catalog (with NPCs' conversation pages) and the land map are written there");
            using var client = new ReplayClient(gamePort);
            Check(MODAC2.ServerTool.WanCheck.AnswersAsync(System.Net.IPAddress.Loopback, gamePort, TimeSpan.FromSeconds(2), CancellationToken.None)
                .GetAwaiter().GetResult(), "the direct connectivity probe recognizes the isolated server's native login reply");
            Check(client.Connect() is null, "editor test client logs in");
            var id = client.CreateCharacter("Craft Walker"); Check(id.id != 0 && client.EnterWorld(id), "new character enters the edited world");
            client.SceneRenderingComplete(); client.Collect(1);
            byte[]? Created(ulong target) => client.Inbox.LastOrDefault(p => p.Length >= 12 && BitConverter.ToUInt32(p) == 0x10058 && BitConverter.ToUInt64(p, 4) == target);
            (uint Cell, float X, float Y, float Z) At(byte[] packet)
            {
                using var r = new AC2Reader(new MemoryStream(packet)); r.ReadUInt32(); r.ReadUInt64(); _ = new VisualDesc(r);
                r.ReadUInt32(); r.ReadUInt16(); r.ReadUInt16(); r.ReadUInt32();
                return (r.ReadUInt32(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            }
            var avatar = Created(id.id);
            Check(avatar is not null && At(avatar) == (0x75B90031u, 146f, 15f, 126.5f), "authored Human start controls the new player's native position");
            // Build 172: the game adds the calendar's zero time (4,893 s) before taking the hour, so start hour 12 is server time 6,127.5
            // (noon as the game draws it), not half a day.
            Check(client.ServerTime is { } time && Math.Abs(time.Time % 7347 - MODAC2.Server.WorldClock.ServerTimeAt(12)) < 30,
                "authored start hour drives the native day/night clock (12 is the server time the game draws as noon)");
            var actor = CraftDocument.Clone(catalog.First(a => a.Kind == "NPC" && a.Cell.StartsWith("75B9")));
            actor.Id = "8140FC0000000001"; actor.Name = "Craft Test Resident"; actor.Cell = "75B90031"; actor.X = 140; actor.Y = 15; actor.Z = 126.5f;
            actor.Lines = ["The first craft test page.", "The second craft test page."];
            doc.Actors.Add(actor); doc.Save(path); client.Drain();
            var actorId = CraftActor.ParseId(actor.Id);
            Check(client.WaitFor(() => Created(actorId) is not null, 7), "saved duplicate appears live without restarting the server");
            var receipt = Path.Combine(runtime, "craft-applied.json");
            using (var applied = File.Exists(receipt) ? JsonDocument.Parse(File.ReadAllText(receipt)) : null)
                Check(applied is not null && applied.RootElement.GetProperty("Applied").GetBoolean() &&
                      applied.RootElement.GetProperty("Stamp").GetInt64() == File.GetLastWriteTimeUtc(path).Ticks,
                    "the running world writes its receipt for the very document saved (what World Craft's Update world shows as live)");
            client.Script(Wire.SayRequest, Wire.Text("@talk Craft Test Resident")); client.Collect(1); client.Drain();
            client.Script(Wire.SayRequest, Wire.Text("@ask 2"));
            Check(client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.Contains("Page 2/2: The second craft test page.")), 5),
                "the NPC's conversation pages written in World Craft are what it says (@ask 2: " + Wire.Chats(client.Inbox).LastOrDefault() + ")");
            actor.X = 143; doc.Save(path); client.Drain();
            Check(client.WaitFor(() => Created(actorId) is { } p && At(p).X == 143, 7), "changing a placement recreates it at the authored position");
            actor.Cell = "85B90031"; doc.Save(path); client.Drain();
            Check(client.WaitFor(() => Wire.DestroyedIds(client.Inbox).Contains(actorId), 7), "moving to another landblock removes it from the old scene index");
            actor.Cell = "75B90031"; doc.Save(path); client.Drain();
            Check(client.WaitFor(() => Created(actorId) is not null, 7), "moving back reindexes and restores visibility");
            actor.Enabled = false; doc.Save(path); client.Drain();
            Check(client.WaitFor(() => Wire.DestroyedIds(client.Inbox).Contains(actorId), 7), "disabling an authored placement removes it live");
            actor.Enabled = true; doc.Save(path); client.Drain();
            Check(client.WaitFor(() => Created(actorId) is not null, 7), "reenabling restores the same authored identity");
            var good = File.ReadAllText(path); actor.TemplateId = "8140FFFFFFFFFFFF"; doc.Save(path); client.Drain(); client.Collect(3);
            Check(!Wire.DestroyedIds(client.Inbox).Contains(actorId) && !server.HasExited, "an unavailable template is rejected without clearing the running world");
            File.WriteAllText(path, good); client.Collect(3);
            Check(Directory.EnumerateFiles(Path.Combine(worldFolder, "craft-backups")).Count() >= 6, "world saves retain previous documents for rollback");
            var wares = JsonSerializer.Deserialize<CraftMerchantCatalog>(File.ReadAllText(Path.Combine(runtime, "merchant-items.json")))!;
            var draught = wares.Items.First(pair => pair.Value == "Healing Draught");
            Check(wares.Items.Count > 100 && wares.Details?.Count == wares.Items.Count && wares.Details.ContainsKey(draught.Key),
                "the item database exports the same definitions as merchant stock, with detail records");
            doc = CraftDocument.Load(path);
            doc.Actors.Single().MerchantStock = [new CraftStockOffer(draught.Key, 1, 1)];
            doc.Save(path); client.Drain();
            Check(client.WaitFor(() => Created(actorId) is not null, 7), "an NPC accepts authored stock without a server restart");
            client.Drain();
            client.Script(Wire.UseRequest, Wire.UseObject(actorId, id.id));
            var opened = client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.Contains("1 item(s) for sale")), 5);
            Check(opened, "the NPC's normal shop opens with the authored catalog" +
                (opened ? "" : $" ({string.Join(" | ", Wire.Chats(client.Inbox))})"));
            client.Drain();
            client.Script(Wire.SayRequest, Wire.Text("@buy 1"));
            Check(client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.Contains("Bought Healing Draught for 1 gold")), 5), "the authored item sells at its own price");
            doc = CraftDocument.Load(path);
            doc.Actors.Single().Name = "Craft Test Merchant";
            doc.Save(path); client.Drain();
            Check(client.WaitFor(() => Created(actorId) is not null, 7), "a cosmetic edit reapplies the merchant");
            client.Drain();
            client.Script(Wire.UseRequest, Wire.UseObject(actorId, id.id));
            client.Collect(1);
            client.Drain();
            client.Script(Wire.SayRequest, Wire.Text("@buy 1"));
            Check(client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.Contains("sold out")), 5), "an unchanged quantity stays depleted after an unrelated placement edit");
            var person = CraftDocument.Clone(doc.Actors.Single());
            person.Id = "8140FC0000000004"; person.Name = "Grade One Guide"; person.X = 144;
            person.Role = CraftPlacementRole.Person; person.Lines = ["The river path is clear."];
            person.MerchantStock = null;
            var sign = CraftDocument.Clone(catalog.First(a => a.Kind == "Prop" && a.Name.Contains("sign", StringComparison.OrdinalIgnoreCase)));
            sign.Id = "8140FC0000000005"; sign.Name = "Riverside Sign"; sign.Role = CraftPlacementRole.Sign;
            sign.Description = "Follow the river to the east gate."; sign.Cell = "75B90039"; sign.X = 145; sign.Y = 15; sign.Z = 126.5f;
            var creature = CraftDocument.Clone(catalog.First(a => a.Kind == "Enemy" && a.Name == "Cutter Beetle"));
            creature.Id = "8140FC0000000006"; creature.Cell = "75B90039"; creature.X = 147; creature.Y = 15; creature.Z = 126.5f;
            creature.Health = 1; creature.Perception = 0; creature.Loot = [draught.Key];
            var chest = CraftDocument.Clone(catalog.First(a => a.ChestTemplate));
            chest.Id = "8140FC0000000007"; chest.Name = "Riverside Chest"; chest.Cell = "75B90039";
            chest.X = 148; chest.Y = 15; chest.Z = 126.5f; chest.Role = CraftPlacementRole.Chest; chest.Loot = [draught.Key, draught.Key];
            var ground = new CraftActor { Id = "8140FC0000000008", TemplateId = $"{draught.Key:X16}", Name = draught.Value, Kind = "Item",
                Cell = "75B90039", X = 146, Y = 17, Z = 126.5f, Role = CraftPlacementRole.GroundItem };
            doc.Actors.AddRange([person, sign, creature, chest, ground]); doc.Save(path); client.Drain();
            var personId = CraftActor.ParseId(person.Id); var signId = CraftActor.ParseId(sign.Id); var creatureId = CraftActor.ParseId(creature.Id);
            var chestId = CraftActor.ParseId(chest.Id); var groundId = CraftActor.ParseId(ground.Id);
            Check(CraftDocument.Load(path).Schema == 5 && client.WaitFor(() => Created(personId) is not null && Created(signId) is not null && Created(creatureId) is not null, 8),
                "a Grade 1 person, sign and creature appear live from a schema 5 document");
            Check(client.WaitFor(() => Created(chestId) is not null && Created(groundId) is not null, 5), "an authored chest and database item appear live");
            void UseAuthored(ulong target)
            {
                client.Collect(1.25); client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(target, id.id));
            }
            bool Heard(string value) => Wire.Chats(client.Inbox).Any(line => line.Contains(value, StringComparison.Ordinal));
            ulong[] OpenedItems() => Wire.Calls(client.Inbox).Where(call => call.Function == Wire.OpenedLootCall)
                .Select(call => Wire.TryReadOpenedLoot(call.Args, out _)).LastOrDefault(w => w is not null)?.Items.ToArray() ?? [];
            bool IsDraught(ulong itemId)
            {
                if (Created(itemId) is not { } packet) return false;
                using var reader = new AC2Reader(new MemoryStream(packet));
                reader.ReadUInt32(); reader.ReadUInt64(); _ = new VisualDesc(reader);
                reader.BaseStream.Position += 16; // physics header and instance, followed by the container item's descriptor
                var descriptor = reader.ReadUInt32();
                _ = reader.ReadUInt32(); // an authored draught uses the native potion model's entity on the wire
                return (descriptor & 0x800) != 0 && new StringInfo(reader).literalValue == draught.Value;
            }
            UseAuthored(groundId);
            Check(client.WaitFor(() => Heard("Picked up Healing Draught.") && Wire.DestroyedIds(client.Inbox).Contains(groundId), 5),
                "using a placed item adds it to the pack and removes it from the scene");
            UseAuthored(groundId);
            Check(client.WaitFor(() => Heard("That world object is not available."), 5) && !Heard("Picked up"), "a stale ground pickup cannot grant a second item");
            UseAuthored(chestId);
            Check(client.WaitFor(() => OpenedItems().Length == 2 && OpenedItems().All(IsDraught), 5),
                "the authored chest opens with exactly the two chosen item definitions");
            foreach (var itemId in OpenedItems())
            {
                UseAuthored(itemId);
                Check(client.WaitFor(() => Heard("Loot collected."), 5), "the chosen chest item can be taken with normal loot use");
            }
            UseAuthored(chestId);
            Check(client.WaitFor(() => Heard("Riverside Chest is empty"), 5), "an authored chest remains empty after its contents are taken");
            UseAuthored(personId);
            Check(client.WaitFor(() => Heard("The river path is clear."), 5), "a created person uses its own greeting");
            UseAuthored(signId);
            Check(client.WaitFor(() => Heard("Riverside Sign: Follow the river to the east gate."), 5), "a created sign can be read with the normal world use request");
            doc.Quests = [new CraftQuest(CraftQuest.FirstId, "Riverside Patrol", "Defeat a Cutter Beetle near the crossing.",
                person.Id, creature.TemplateId, 1, 1, 321, true, draught.Key)];
            doc.Save(path); client.Collect(2.5);
            UseAuthored(personId);
            Check(client.WaitFor(() => Heard("Hunt accepted: Riverside Patrol"), 5), "a created person offers its authored hunt");
            client.Drain(); client.Script(Wire.SelectRequest, Wire.Identity(creatureId)); client.Collect(.3);
            client.Script(Wire.EnterCombatRequest, Wire.Identity(creatureId));
            Check(client.WaitFor(() => Heard("Riverside Patrol: 1/1 creatures defeated."), 20), "a native combat defeat advances the authored hunt");
            client.Script(Wire.LeaveCombatRequest, []);
            UseAuthored(creatureId);
            Check(client.WaitFor(() => OpenedItems().Length == 1 && IsDraught(OpenedItems()[0]), 5),
                "a defeated creature carries exactly its authored item");
            UseAuthored(personId);
            Check(client.WaitFor(() => Heard("Hunt complete: Riverside Patrol. You receive 321 experience and Healing Draught"), 5),
                "normal hand-in awards the selected experience and catalog item");
            UseAuthored(personId);
            Check(client.WaitFor(() => Heard("You have done Riverside Patrol; it is given once."), 5), "the once-per-character hunt cannot pay twice");
            doc.Quests = null;
            doc.Actors.RemoveAll(a => new[] { person.Id, sign.Id, creature.Id, chest.Id, ground.Id }.Contains(a.Id));
            doc.Save(path); client.Collect(2.5);
            var portalEdit = CraftDocument.Clone(catalog.First(a => a.Kind == "Portal" && a.Name == "Exit to the portal hall"));
            portalEdit.Id = "8140FC0000000003";
            portalEdit.Name = "Craft Test Portal";
            portalEdit.Cell = "75B90039"; portalEdit.X = 145; portalEdit.Y = 15; portalEdit.Z = 126.5f;
            portalEdit.PortalDestination = new() { Cell = "75B90031", X = 131.13f, Y = 13.54f, Z = 126.6f, Heading = 32 };
            doc = CraftDocument.Load(path);
            doc.Actors.Add(portalEdit);
            doc.Save(path);
            var portalId = CraftActor.ParseId(portalEdit.Id);
            client.Drain();
            Check(CraftDocument.Load(path).Schema == 3 && client.WaitFor(() => Created(portalId) is not null, 7),
                "an authored destination saves as schema 3 and the edited portal appears in the running world");
            client.Drain();
            client.Script(Wire.UseRequest, Wire.UseObject(portalId, id.id));
            var arrived = client.WaitFor(() => Wire.PositionsOf(client.Inbox, id.id).Any(p =>
                p.Cell == 0x75B90031 && Math.Abs(p.X - 131.13f) < .1f && Math.Abs(p.Z - 126.6f) < .1f), 6);
            Check(arrived, "normal portal use arrives at the authored point" +
                (arrived ? "" : $" ({string.Join(" | ", Wire.Chats(client.Inbox))})"));
            portalEdit.PortalDestination.Z += 40;
            doc.Save(path);
            var badDestinationStamp = File.GetLastWriteTimeUtc(path).Ticks;
            Check(client.WaitFor(() =>
            {
                using var applied = JsonDocument.Parse(File.ReadAllText(receipt));
                return applied.RootElement.GetProperty("Stamp").GetInt64() == badDestinationStamp &&
                    !applied.RootElement.GetProperty("Applied").GetBoolean();
            }, 7), "a destination suspended above its cell is rejected and the running world keeps its accepted route");
            portalEdit.PortalDestination = null;
            doc.Actors.Single(a => a.Id == actor.Id).MerchantStock = null;
            doc.Save(path);
            Check(CraftDocument.Load(path).Schema == 2, "clearing the destination restores the template route and schema 2 compatibility");
            CraftRegion Region(string name, CraftRegionKind kind, float x, float y, float halfWidth = 1) => new()
            {
                Name = name, Kind = kind, Centre = new CraftPoint { Cell = "75B90031", X = x, Y = y, Z = 126.6f },
                HalfWidth = halfWidth, HalfDepth = 1, Message = "The region trigger fired."
            };
            var crossing = Region("Narrow wall", CraftRegionKind.Barrier, 138, 13.54f, .25f);
            var boundary = new MODAC2.Server.WorldCraftRegion(crossing);
            Check(boundary.Enters(new(0x75B90031, 134, 13.54f, 126.6f, 0), new(0x75B90039, 144, 13.54f, 126.6f, 0)) &&
                  !boundary.Enters(new(0x75B90031, 134, 13.54f, 135, 0), new(0x75B90039, 144, 13.54f, 135, 0)) &&
                  !boundary.Enters(new(0x75B90031, 138, 13.54f, 126.6f, 0), new(0x75B90039, 144, 13.54f, 126.6f, 0)),
                "a barrier blocks entry across an entire move, permits passing above it and lets players already inside leave");
            doc.Regions.AddRange([crossing, Region("Market shelter", CraftRegionKind.Safe, 134, 13.54f),
                Region("Market bounds", CraftRegionKind.Conflict, 134, 13.54f), Region("Market greeting", CraftRegionKind.Trigger, 134, 13.54f),
                Region("Test pit", CraftRegionKind.Kill, 132, 18)]);
            doc.Save(path);
            var regionStamp = File.GetLastWriteTimeUtc(path).Ticks;
            Check(CraftDocument.Load(path).Schema == 4 && client.WaitFor(() =>
            {
                using var applied = JsonDocument.Parse(File.ReadAllText(receipt));
                return applied.RootElement.GetProperty("Stamp").GetInt64() == regionStamp && applied.RootElement.GetProperty("Applied").GetBoolean();
            }, 7), "all five region kinds save as schema 4 and apply to the running world");
            client.SceneRenderingComplete(); client.Collect(1);
            client.Drain(); client.SendPosition(0x75B90031, 134, 13.54f, 126.6f);
            Check(client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t == "The region trigger fired."), 5), "entering the edited region produces its chat trigger");
            client.Drain(); client.Script(Wire.SayRequest, Wire.Text("@pvp"));
            Check(client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.Contains("safe zone of Market shelter")), 5), "the authored safe zone takes precedence over an overlapping conflict region");
            client.Drain(); client.SendPosition(0x75B90039, 144, 13.54f, 126.6f);
            Check(client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.Contains("cannot enter Narrow wall")) &&
                Wire.PositionsOf(client.Inbox, id.id).Any(p => p.Cell == 0x75B90031 && Math.Abs(p.X - 134) < .1), 5),
                "a native position report crossing the barrier is put back at the valid side");
            client.Drain(); client.SendPosition(0x75B90031, 132, 18, 126.6f);
            Check(client.WaitFor(() => Wire.DeathNotices(client.Inbox).Any(t => t.Contains("defeated by Test pit")), 5), "entering the kill zone uses normal death handling");
            // The standalone 3D editor (MOD-AC2 World Craft.exe: the third argument, or dist\worldcraft of this tree) draws this world.
            var editor = args.Length > 2 ? Path.GetFullPath(args[2]) : FindEditor();
            var snapshot = Path.Combine(folder, "world-editor.png");
            if (editor is null || !File.Exists(editor)) Check(false, "MOD-AC2 World Craft.exe was found (give it as the third argument, or build dist\\worldcraft)");
            else
            {
                var draw = new ProcessStartInfo(editor) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
                foreach (var arg in new[] { "--world", worldFolder, "--snapshot", snapshot }) draw.ArgumentList.Add(arg);
                string preview;
                using (var drawing = Process.Start(draw)!)
                {
                    var output = drawing.StandardOutput.ReadToEndAsync();
                    if (!drawing.WaitForExit(120000)) { drawing.Kill(true); drawing.WaitForExit(); }
                    preview = output.GetAwaiter().GetResult().Trim();
                }
                var colors = new HashSet<Color>();
                if (File.Exists(snapshot))
                {
                    using var picture = new Bitmap(snapshot);
                    for (var x = 32; x < picture.Width - 32; x += 32)
                        for (var y = 96; y < picture.Height - 48; y += 32)
                            colors.Add(picture.GetPixel(x, y));
                }
                Check(colors.Count > 16 && !File.Exists(Path.ChangeExtension(path, ".lock")),
                    $"World Craft draws this world's land, placements and panels in 3D ({colors.Count} colours) and a picture takes no edit lock");
                Check(System.Text.RegularExpressions.Regex.IsMatch(preview, @"Preview: [1-9]\d* game models, [1-9]\d* textured parts\."),
                    $"World Craft uses real game models and base textures ({preview})");
                Check(System.Text.RegularExpressions.Regex.IsMatch(preview, @"Landscape: [1-9]\d* textured landblocks, [1-9]\d* archived scenery objects, [1-9]\d* grass tufts\.") &&
                    preview.Contains("Audio: game wave readable."), "the packaged viewport renders native terrain and scenery, grass, and reads a native game wave");
                UpdaterChecks(editor, Check);
            }
            client.LeaveWorld(); client.Collect(.5); client.Logoff();
        }
        finally
        {
            server.StandardInput.WriteLine("stop"); server.StandardInput.Flush();
            if (!server.WaitForExit(15000)) { server.Kill(true); server.WaitForExit(); }
            File.WriteAllText(Path.Combine(folder, "craft-test-server.log"), stdout.Result + stderr.Result);
        }
        // --craft-export (0.5.4): a world never started is read for World Craft from its game data alone; it ends by itself, answers on no
        // network address and writes its log beside the editor's files.
        {
            var exported = Path.Combine(folder, "craft-export"); var exportRuntime = Path.Combine(exported, "editor-runtime");
            var run = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var arg in new[] { "--craft-export", "--dats", game, "--editor-runtime", exportRuntime, "--world-craft", Path.Combine(exported, "world-craft.json") })
                run.ArgumentList.Add(arg);
            var watch = Stopwatch.StartNew();
            using var export = Process.Start(run)!;
            var said = export.StandardOutput.ReadToEndAsync(); var errors = export.StandardError.ReadToEndAsync();
            var ended = export.WaitForExit(240000);
            if (!ended) export.Kill(true);
            var exportedCatalog = File.Exists(Path.Combine(exportRuntime, "catalog.json"))
                ? JsonSerializer.Deserialize<List<CraftActor>>(File.ReadAllText(Path.Combine(exportRuntime, "catalog.json")))! : new();
            var visualFile = Path.Combine(exportRuntime, "visuals.json");
            var visuals = File.Exists(visualFile)
                ? JsonSerializer.Deserialize<Dictionary<string, uint>>(File.ReadAllText(visualFile))! : new();
            Check(exportedCatalog.Count > 0 && new[] { "Prop", "NPC", "Enemy", "Portal", "Lifestone" }.All(kind =>
                    exportedCatalog.Any(a => a.Kind == kind && visuals.TryGetValue(a.TemplateId, out var visual) && visual != 0)),
                "the world export maps props, NPCs, enemies, portals and lifestones to game model records");
            Check(ended && export.ExitCode == 0 && exportedCatalog.Count > 5000 && File.Exists(Path.Combine(exportRuntime, "terrain.bin")) &&
                  File.Exists(Path.Combine(exportRuntime, "craft-export.log")) && !File.Exists(Path.Combine(exported, "world-craft.json")),
                $"--craft-export reads a world never started from its game data ({exportedCatalog.Count:N0} placements and the land map in " +
                $"{watch.Elapsed.TotalSeconds:0} s), writes its log beside them, and ends");
        }
        TestTerrainArchive(game, folder, Check);
        Console.WriteLine(failed == 0 ? "ALL WORLD CRAFT CHECKS PASSED" : $"{failed} FAILED");
        return failed == 0 ? 0 : 1;
    }

    private static void TestTerrainArchive(string game, string folder, Action<bool, string> check)
    {
        var sourcePath = Path.Combine(game, "cell_1.dat");
        var output = Path.Combine(folder, "terrain-test.dat");
        using var portal = new DatReader(Path.Combine(game, "portal.dat"));
        var lattice = portal.readFileBytes(new DataId(0x36000000));
        var subdiv = (int)BitConverter.ToUInt32(lattice, 12);
        var mask = (1u << (int)BitConverter.ToUInt32(lattice, 28)) - 1;
        var cells = 8 * subdiv;
        var side = cells + 1;
        var infoOffset = 16 + side * side + 4;
        var north = new DataId(0x75B9FFFF);
        var south = new DataId(0x75B8FFFF);
        int northIndex = 5 * side, southIndex = northIndex + cells;
        byte[] before;
        using (var source = new DatReader(sourcePath)) before = source.readFileBytes(north);
        var height = (byte)(before[16 + northIndex] ^ 1);
        var edits = new Dictionary<int, CraftLandVertex> { [CraftLandVertex.Key(0x75 * cells + 5, 0xB9 * cells, subdiv)] = new(height, 2) };
        var document = new CraftDocument { Land = edits };
        var path = Path.Combine(folder, "terrain-test.json");
        document.Save(path);
        var draft = CraftDocument.Load(path);
        check(draft.Schema == 5 && draft.Land?.Single().Equals(edits.Single()) == true, "height and texture edits round-trip in a schema 5 world draft");
        var blocks = MODAC2.WorldCraftApp.TerrainArchive.Export(game, output, draft.Land!);
        using var archive = new DatReader(output);
        using var original = new DatReader(sourcePath);
        bool Matches(DataId id, int index)
        {
            var exported = archive.readFileBytes(id);
            var field = BitConverter.ToUInt32(exported, infoOffset + index * 4);
            var originalField = BitConverter.ToUInt32(original.readFileBytes(id), infoOffset + index * 4);
            return exported[16 + index] == height && (field & mask) == 2 && (field & ~mask) == (originalField & ~mask);
        }
        check(blocks == 2 && Matches(north, northIndex) && Matches(south, southIndex) && original.readFileBytes(north).SequenceEqual(before),
            "export changes both copies of a shared vertex and preserves source data and non-material flags");
        try { MODAC2.WorldCraftApp.TerrainArchive.Export(game, output, edits); check(false, "terrain export refuses an existing file"); }
        catch (IOException) { check(true, "terrain export refuses an existing file"); }
    }

    /// <summary>
    /// The apps' updater (tools\AppUpdater.cs, 0.5.4: your "add update app feature for the WorldCraft1, and ServerTool"), end to end against a
    /// site on this PC: a package found newer, downloaded, checked and put in (its source left out), the files set aside removed at the next
    /// start; a tampered download and a package with a path outside its folder refused, the installed copy unchanged.
    /// </summary>
    private static void UpdaterChecks(string editor, Action<bool, string> check)
    {
        var work = Path.Combine(Path.GetTempPath(), "modac2-updater-" + Guid.NewGuid().ToString("N"));
        var installed = Path.Combine(work, "installed"); var site = Path.Combine(work, "site", "download");
        Directory.CreateDirectory(Path.Combine(installed, "worldcraft")); Directory.CreateDirectory(site);
        var marker = JsonSerializer.Serialize(new { Product = "MOD-AC2-World-Craft", Manifest = "https://www.mod-ac2.net/world-craft-update.json", Program = "worldcraft\\MOD-AC2 World Craft.exe" });
        File.WriteAllText(Path.Combine(installed, "world-craft-package.json"), marker);
        File.WriteAllText(Path.Combine(installed, "worldcraft", "MOD-AC2 World Craft.exe"), "an older program");
        var info = FileVersionInfo.GetVersionInfo(editor);
        var version = $"{info.FileMajorPart}.{info.FileMinorPart}.{info.FileBuildPart}"; var build = info.FilePrivatePart;
        string Package(string name, bool escape)
        {
            var zip = Path.Combine(site, name);
            using var archive = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create);
            System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(archive, editor, "worldcraft/MOD-AC2 World Craft.exe");
            using (var w = new StreamWriter(archive.CreateEntry("world-craft-package.json").Open())) w.Write(marker);
            using (var w = new StreamWriter(archive.CreateEntry("source/left-out.cs").Open())) w.Write("// source");
            if (escape) using (var w = new StreamWriter(archive.CreateEntry("../escaped.txt").Open())) w.Write("outside");
            return zip;
        }
        var good = Package($"MOD-AC2-World-Craft-{version}-build{build}.zip", false);
        string Manifest(string file, string sha) =>
            JsonSerializer.Serialize(new { version, build, file = Path.GetFileName(file), sha256 = sha, size = new FileInfo(file).Length });
        string Sha(string file) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file))).ToLowerInvariant();
        var manifest = Manifest(good, Sha(good));
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0); listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        using var stop = new CancellationTokenSource();
        var serving = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                using var client = await listener.AcceptTcpClientAsync(stop.Token);
                using var stream = client.GetStream(); using var reader = new StreamReader(stream);
                var line = await reader.ReadLineAsync() ?? ""; while (!string.IsNullOrEmpty(await reader.ReadLineAsync())) { }
                var target = line.Split(' ').ElementAtOrDefault(1) ?? "/";
                byte[] body = target == "/world-craft-update.json" ? System.Text.Encoding.UTF8.GetBytes(manifest)
                    : target.StartsWith("/download/") && File.Exists(Path.Combine(site, target[10..])) ? File.ReadAllBytes(Path.Combine(site, target[10..])) : [];
                var head = System.Text.Encoding.ASCII.GetBytes($"HTTP/1.1 {(body.Length > 0 ? "200 OK" : "404 Not Found")}\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(head); await stream.WriteAsync(body);
            }
        });
        Environment.SetEnvironmentVariable(MODAC2.Updates.AppUpdater.TestManifestVariable, $"http://127.0.0.1:{port}/world-craft-update.json");
        try
        {
            var updater = new MODAC2.Updates.AppUpdater(Path.Combine(installed, "worldcraft"), "world-craft-package.json", "MOD-AC2-World-Craft");
            var published = updater.FetchAsync(CancellationToken.None).GetAwaiter().GetResult();
            check(updater.Enabled && updater.Root == installed && published is not null && MODAC2.Updates.AppUpdater.IsNewer(published, updater.Current),
                $"a copy downloaded from the site finds the newer World Craft it publishes ({published?.Text})");
            var staged = updater.DownloadAsync(published!, null, CancellationToken.None).GetAwaiter().GetResult();
            var files = updater.Apply(staged);
            var exe = Path.Combine(installed, "worldcraft", "MOD-AC2 World Craft.exe");
            check(files == 2 && File.ReadAllBytes(exe).SequenceEqual(File.ReadAllBytes(editor)) && File.Exists(exe + ".old") &&
                  !Directory.Exists(Path.Combine(installed, "source")),
                "the update is downloaded, checked and put in with the replaced program set aside, and the package's source is not installed");
            updater.CleanUp();
            check(!File.Exists(exe + ".old"), "the program set aside is removed at the next start");

            var before = File.ReadAllBytes(exe);
            manifest = Manifest(good, new string('0', 64));
            var tampered = false;
            try { updater.DownloadAsync(updater.FetchAsync(CancellationToken.None).GetAwaiter().GetResult()!, null, CancellationToken.None).GetAwaiter().GetResult(); }
            catch (InvalidDataException) { tampered = true; }
            var escaping = Package($"MOD-AC2-World-Craft-{version}-build{build + 1}.zip", true);
            manifest = JsonSerializer.Serialize(new { version, build = build + 1, file = Path.GetFileName(escaping), sha256 = Sha(escaping), size = new FileInfo(escaping).Length });
            var escaped = false;
            try { updater.DownloadAsync(updater.FetchAsync(CancellationToken.None).GetAwaiter().GetResult()!, null, CancellationToken.None).GetAwaiter().GetResult(); }
            catch (InvalidDataException) { escaped = true; }
            check(tampered && escaped && File.ReadAllBytes(exe).SequenceEqual(before) && !File.Exists(Path.Combine(work, "escaped.txt")),
                "a download that is not the published SHA-256, and a package with a path outside its folder, are refused and change nothing");
        }
        finally
        {
            Environment.SetEnvironmentVariable(MODAC2.Updates.AppUpdater.TestManifestVariable, null);
            stop.Cancel(); listener.Stop();
            try { serving.Wait(2000); } catch (AggregateException) { }
            try { Directory.Delete(work, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>The land map is written in the background after start-up: wait up to 20 s for it.</summary>
    private static bool WaitTerrain(string runtime)
    {
        var until = DateTime.UtcNow.AddSeconds(20);
        while (DateTime.UtcNow < until) { if (File.Exists(Path.Combine(runtime, "terrain.bin"))) return true; Thread.Sleep(200); }
        return false;
    }

    /// <summary>dist\worldcraft\MOD-AC2 World Craft.exe of the tree this test was built in.</summary>
    private static string? FindEditor()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "build.cmd")))
                return Path.Combine(dir.FullName, "dist", "worldcraft", "MOD-AC2 World Craft.exe");
        return null;
    }
}
