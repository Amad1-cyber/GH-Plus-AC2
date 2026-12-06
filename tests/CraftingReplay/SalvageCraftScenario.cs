using System.Diagnostics;
using System.Text.Json;
using AC2RE.Definitions;
using GameplayReplay;
using MODAC2.Server;

/// <summary>
/// Salvaged materials in a native recipe (5 December 2026, your picture of Peasant's Sword (Basic) refused with "One or more of your
/// ingredients is invalid" after salvaging): two Broadswords salvaged into Iron (the second onto the first's stack), then that Iron put
/// into the recipe's native ingredient slot (0x82060006) and crafted at the workbench (0x82060012), as the game sends them.
/// <c>CraftingReplay --salvage-craft SERVER GAME [PORT]</c>.
/// </summary>
internal static class SalvageCraftScenario
{
    public static int Run(string[] args)
    {
        if (args.Length < 2) { Console.WriteLine("Usage: CraftingReplay --salvage-craft <server.exe> <game directory> [port]"); return 2; }
        var port = args.Length > 2 ? int.Parse(args[2]) : 29960;
        var scratch = Path.Combine(Path.GetTempPath(), "modac2-salvage-craft-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        var data = Path.Combine(scratch, "characters.json");
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        using var server = new Process { StartInfo = new ProcessStartInfo(Path.GetFullPath(args[0])) {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true } };
        foreach (var arg in new[] { "--bind", "127.0.0.1", "--port", port.ToString(), "--dats", args[1], "--data", data, "--dev", "--movecheck", "log", "--live-now", "2026-11-01 12:00" })
            server.StartInfo.ArgumentList.Add(arg);
        server.StartInfo.Environment["MODAC2_STEADY_CRAFT"] = "1"; // no failure roll: the craft either works or is refused
        server.Start();
        var stdout = server.StandardOutput.ReadToEndAsync();
        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (!server.HasExited && !System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(p => p.Port == port + 1) && DateTime.UtcNow < deadline)
                Thread.Sleep(100);
            using var client = new ReplayClient(port);
            Check(client.Connect() is null, "the salvager logs in to its own scratch world");
            var id = client.CreateCharacter("Salvager");
            Check(id.id != 0 && client.EnterWorld(id), "a new character enters the world");
            client.SceneRenderingComplete(); client.Collect(1.5);
            void Say(string text) { client.Drain(); client.Script(Wire.SayRequest, Wire.Text(text)); }
            bool Said(string text) => Wire.Chats(client.Inbox).Any(t => t.Contains(text, StringComparison.OrdinalIgnoreCase));
            SavedCharacter Read() => JsonSerializer.Deserialize<List<SavedCharacter>>(File.ReadAllText(data))!.Single(c => c.Name == "Salvager");

            for (var n = 1; n <= 2; n++)
            {
                Say("@item 47000F1B"); client.WaitFor(() => Said("is put in your backpack"), 3);
                Say("@salvage Broadsword"); client.WaitFor(() => Said("Salvaging Broadsword gives"), 3);
                Say("@salvage"); Check(client.WaitFor(() => Said("You salvage Broadsword into"), 3), $"Broadsword {n} is salvaged");
                client.Collect(0.5);
            }
            var iron = Read().Items.FirstOrDefault(i => i.Name == "Iron" && i.Equipped == 0);
            Check(iron is not null, $"the salvaged Iron is one stack in the pack ({iron?.Quantity} units, item 0x{iron?.Id:X16})");
            if (iron is null) return 1;
            // The native ingredient slot, as the game sends it: the item, the slot's ordinal 1, recipe 127 (Peasant's Sword (Basic)).
            client.Drain();
            client.Script(0x82060006, Script2002.Build(w => { Script2002.Identity(w, iron.Id); Script2002.Integer(w, 1); Script2002.Integer(w, 127); }));
            client.WaitFor(() => client.Inbox.Any(m => m.Length >= 20 && BitConverter.ToUInt32(m, 4) == 0x82060016), 3);
            var reply = client.Inbox.FirstOrDefault(m => m.Length >= 20 && BitConverter.ToUInt32(m, 4) == 0x82060016);
            var error = reply is null ? uint.MaxValue : BitConverter.ToUInt32(reply, 16);
            Check(error == 0, $"the salvaged Iron is accepted in Peasant's Sword's native ingredient slot (error {(error == uint.MaxValue ? "none received" : $"{error} {(ErrorType)error}")})");

            // The Craft button at a workbench, byte for byte as the game sent it at 06:55: its selection (the Iron, clicked last) first, then
            // the slot table (ordinal 1, the Iron) and the recipe. Until build 219 the server wanted the player's identity first and refused it.
            var world = MODAC2.Server.WorldPopulation.Load(args[1]);
            var vendor = world.Actors.Values.Single(a => a.IsNpc && a.Name == "Harald the Trader");
            var level = Math.Max(2, PlayerProgression.Reachable(world.Crafting.Recipes[127].Level));
            Say($"@xp {PlayerProgression.ForNumber(level).Experience}"); client.WaitFor(() => Said($"You reached level {level}"), 3);
            Say("@goto Harald the Trader"); client.WaitFor(() => Said("You travel to Harald the Trader"), 3);
            client.SceneRenderingComplete(); client.Collect(5.2);
            client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(vendor.Id, id.id));
            Check(client.WaitFor(() => Said("@buy"), 3), "Harald opens the workbench");
            uint CraftError()
            {
                var done = client.Inbox.LastOrDefault(m => m.Length >= 28 && BitConverter.ToUInt32(m, 4) == 0x8206001C);
                return done is null ? uint.MaxValue : BitConverter.ToUInt32(done, 24);
            }
            byte[] Craft(ulong selected, ulong slotted) => Script2002.Build(w =>
            {
                Script2002.Identity(w, selected);
                Script2002.Graph(w, Script2002.Native(8, 0x02000001, 1, (uint)slotted, (uint)(slotted >> 32)));
                Script2002.Integer(w, 127);
            });
            var before = iron.Quantity;
            client.Drain(); client.Script(0x82060012, Craft(iron.Id, iron.Id));
            client.WaitFor(() => CraftError() != uint.MaxValue, 3);
            var crafted = CraftError();
            Check(crafted == 0 && Said("Crafted Peasant"), $"the Craft button makes Peasant's Sword (Basic) with the game's selection first (error {(crafted == uint.MaxValue ? "none received" : $"{crafted} {(ErrorType)crafted}")})");
            // Build 221's sound pass: the 2002 game's own craft_success effect (0x4100051D-0x4100051F) plays on the crafter.
            var craftFx = client.Inbox.Where(m => m.Length >= 20 && BitConverter.ToUInt32(m, 0) == 0x100A0 && BitConverter.ToUInt64(m, 4) == id.id)
                .Select(m => BitConverter.ToUInt32(m, 16)).ToList();
            Check(craftFx.Any(e => e is 0x4100051D or 0x4100051E or 0x4100051F),
                $"the crafter is shown the game's own craft_success effect ({string.Join(", ", craftFx.Select(e => $"0x{e:X8}").DefaultIfEmpty("none"))})");
            var after = Read();
            Check(after.Items.Any(i => i.CraftedRecipe == 127 && i.Equipped == 0), "the sword is in the pack");
            Check(after.Items.FirstOrDefault(i => i.Name == "Iron" && i.Equipped == 0)?.Quantity == before - 1, $"one Iron is spent ({before} before)");
            // With nothing selected the game sends an empty identity first (its 06:49 and 01:32 requests): the slots still count.
            var left = after.Items.First(i => i.Name == "Iron" && i.Equipped == 0);
            client.Collect(2.2);
            client.Drain(); client.Script(0x82060012, Craft(0, left.Id));
            client.WaitFor(() => CraftError() != uint.MaxValue, 3);
            Check(CraftError() == 0 && Read().Items.Count(i => i.CraftedRecipe == 127) == 2, $"with nothing selected the Craft button crafts too (error {CraftError()})");

            // A kit double-clicked and then left (build 219): after its 20 seconds the next pack click only selects the item.
            Say("@item 47000F1B"); client.WaitFor(() => Said("is put in your backpack"), 3);
            var sword = Read().Items.Last(i => i.Entity == 0x47000F1B && i.Equipped == 0);
            var kit = Read().Items.Single(GameServer.IsSalvagingKit);
            client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(kit.Id, id.id));
            Check(client.WaitFor(() => Said("Within 20 seconds, click a weapon"), 3), "double-clicking the kit readies it for 20 seconds");
            client.Collect(21);
            client.Drain(); client.Script(Wire.SelectRequest, Wire.Identity(sword.Id));
            Check(client.WaitFor(() => Said("Salvaging Kit was put away"), 3) && Read().Items.Any(i => i.Id == sword.Id),
                "a click 21 seconds later leaves the Broadsword in the pack and says the kit was put away");
            client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(kit.Id, id.id)); client.WaitFor(() => Said("Within 20 seconds"), 3);
            client.Drain(); client.Script(Wire.SelectRequest, Wire.Identity(sword.Id));
            Check(client.WaitFor(() => Said("You salvage Broadsword into"), 3) && Read().Items.All(i => i.Id != sword.Id),
                "within the 20 seconds the click salvages it");

            // A stalled game's queue of double-clicks (07:11: 57 uses of one sword in three bursts 1.4 seconds apart): one change, not
            // equipped, unequipped and equipped again (build 219).
            var weapon = Read().Items.FirstOrDefault(i => i.Implement != 0 && !GameServer.IsSalvagingKit(i));
            Check(weapon is not null, $"the character has a weapon to double-click ({weapon?.Name})");
            if (weapon is not null)
            {
                var wasWorn = weapon.Equipped != 0;
                for (var burst = 0; burst < 3; burst++)
                {
                    for (var n = 0; n < 6; n++) client.Script(Wire.UseRequest, Wire.UseObject(weapon.Id, id.id));
                    client.Collect(1.4);
                }
                var now = Read().Items.Single(i => i.Id == weapon.Id);
                Check((now.Equipped != 0) != wasWorn, $"three bursts of six double-clicks on {weapon.Name} change it once ({(wasWorn ? "taken off" : "wielded")}, now {(now.Equipped != 0 ? "wielded" : "in the pack")})");
                client.Collect(2.2);
                client.Script(Wire.UseRequest, Wire.UseObject(weapon.Id, id.id)); client.Collect(1.0);
                Check((Read().Items.Single(i => i.Id == weapon.Id).Equipped != 0) == wasWorn, "after two quiet seconds a double-click changes it back");
            }
            return failures == 0 ? 0 : 1;
        }
        finally
        {
            if (!server.HasExited) { server.StandardInput.WriteLine("stop"); server.WaitForExit(5000); }
            if (!server.HasExited) server.Kill();
            File.WriteAllText(Path.Combine(scratch, "server-stdout.log"), stdout.Result);
            Console.WriteLine($"SCRATCH={scratch}");
        }
    }
}
