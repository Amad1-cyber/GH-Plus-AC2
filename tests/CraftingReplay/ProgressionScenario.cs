using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using GameplayReplay;
using MODAC2.Server;

internal static class ProgressionScenario
{
    internal static int Run(string[] args)
    {
        if (args.Length < 2) throw new ArgumentException("Usage: CraftingReplay --progression <server.exe> <game directory> [port] [--regrowth] [--extraction]");
        var port = args.Length > 2 ? int.Parse(args[2]) : 29940;
        var verifyRegrowth = args.Contains("--regrowth");
        if (port is < 1 or >= 65535) throw new ArgumentOutOfRangeException(nameof(args), "The scratch port must be between 1 and 65534.");
        var network = System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties();
        if (network.GetActiveUdpListeners().Any(p => p.Port == port || p.Port == port + 1) ||
            network.GetActiveTcpListeners().Any(p => p.Port == port || p.Port == port + 1))
            throw new InvalidOperationException($"Scratch ports {port} and {port + 1} must be unused.");
        var scratch = Path.Combine(Path.GetTempPath(), "modac2-craft-xp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        var data = Path.Combine(scratch, "characters.json");
        var failures = 0;
        void Check(bool ok, string description)
        {
            Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {description}");
            if (!ok) failures++;
        }

        using var server = new Process { StartInfo = new ProcessStartInfo(Path.GetFullPath(args[0])) {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true } };
        foreach (var arg in new[] { "--bind", "127.0.0.1", "--port", port.ToString(), "--dats", args[1], "--data", data,
                     "--dev", "--movecheck", "log", "--live-now", "2026-11-01 12:00" })
            server.StartInfo.ArgumentList.Add(arg);
        server.Start();
        var stdout = server.StandardOutput.ReadToEndAsync();
        var stderr = server.StandardError.ReadToEndAsync();
        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (!server.HasExited && !System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties()
                       .GetActiveUdpListeners().Any(p => p.Port == port + 1) && DateTime.UtcNow < deadline)
                Thread.Sleep(100);
            if (server.HasExited || DateTime.UtcNow >= deadline)
                throw new InvalidOperationException("The scratch server did not start listening.");
            using var client = new ReplayClient(port);
            var login = client.Connect();
            if (login is not null) throw new InvalidOperationException($"Scratch login failed: {login}");
            var id = client.CreateCharacter("Craftxp");
            if (id.id == 0 || !client.EnterWorld(id)) throw new InvalidOperationException("Scratch character could not enter.");
            client.SceneRenderingComplete(); client.Collect(1.5);
            void Say(string text) { client.Drain(); client.Script(Wire.SayRequest, Wire.Text(text)); }
            bool Said(string text) => Wire.Chats(client.Inbox).Any(t => t.Contains(text, StringComparison.OrdinalIgnoreCase));
            SavedCharacter Read(string name = "Craftxp") =>
                JsonSerializer.Deserialize<List<SavedCharacter>>(File.ReadAllText(data))!.Single(c => c.Name == name);
            void Require(string text, double seconds = 5)
            {
                if (!client.WaitFor(() => Said(text), seconds))
                    throw new InvalidOperationException($"Expected '{text}'; got: {string.Join(" | ", Wire.Chats(client.Inbox))}");
            }

            Say("@vocations"); Require("Craft experience (CXP): 0"); Require("Butchery level 0");
            Say("@recipes alchemy"); Require("matching recipes");
            var pageInfo = Wire.Chats(client.Inbox).First(t => t.Contains("matching recipes"));
            var pageCount = int.Parse(Regex.Match(pageInfo, @"page 1 of (\d+)").Groups[1].Value);
            var foundVial = Said("Blistering Vial (Basic)") || client.WaitFor(() => Said("Blistering Vial (Basic)"), 0.5);
            for (var page = 2; page <= pageCount && !foundVial; page++)
            {
                Say($"@recipes alchemy /{page}");
                Require($"page {page} of {pageCount}");
                foundVial = client.WaitFor(() => Said("Blistering Vial (Basic)"), 0.5);
            }
            Check(foundVial, "the paged Alchemy list includes the native Basic vial recipe");
            Say("@butcher"); Require("Stand beside a beast");
            Check(Read().CraftExperience == 0, "a refused butchery attempt gives no CXP");
            Say($"@xp {PlayerProgression.ForNumber(50).Experience}"); Require("You reached level");
            Say("@gold 10000"); Require("gold");
            Say("@goto Harald the Trader"); Require("You travel to Harald the Trader");
            client.Collect(5.2);
            var world = WorldPopulation.Load(args[1]);
            var vendor = world.Actors.Values.Single(a => a.IsNpc && a.Name == "Harald the Trader");
            client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(vendor.Id, id.id)); Require("@buy");
            foreach (var (name, amount) in new[] { ("Acid Vial", 52), ("Crystal", 52), ("Brimstone", 10) })
            {
                Say($"@material {name} {amount}"); Require($"Bought {amount} {name}");
            }
            Say("@item 47000F75"); Require("put in your backpack");
            var before = Read();
            Say("@craft 134");
            if (!client.WaitFor(() => Said("Crafted Blistering Vial") || Said("The craft of Blistering Vial"), 5))
                throw new InvalidOperationException($"Vial crafting returned: {string.Join(" | ", Wire.Chats(client.Inbox))}");
            var after = Read();
            Check(after.VocationXp.GetValueOrDefault("Alchemy") >= 10 && after.VocationXp.GetValueOrDefault("Weaponcraft") == 0,
                "crafting the native Basic vial awards Alchemy CXP, not Weaponcraft");
            Check(after.Experience == before.Experience && after.AvailableExperience == before.AvailableExperience && after.SkillCredits == before.SkillCredits,
                "crafting changes no combat experience or combat skill credits");
            Say("@vocations"); Require($"Craft experience (CXP): {after.CraftExperience:#,0}");

            if (args.Contains("--extraction"))
            {
                var vial = after.Items.Single(i => i.CraftedRecipe == 134 && i.CraftQuality > 0);
                var index = after.Items.Where(i => i.Equipped == 0).ToList().IndexOf(vial) + 1;
                var pyrealEntity = world.Crafting.Materials[0x50070000].Entity;
                var choriziteEntity = world.Crafting.Materials[0x50040000].Entity;
                long CountMaterial(SavedCharacter character, uint entity) => character.Items.Where(i => i.Entity == entity).Sum(i => (long)i.Quantity);
                Say("@fill 250"); Require("Your backpack holds 250 of 250", 15);
                before = Read();
                Say($"@extract {index}"); Require("Make room for both kinds of motes");
                Check(JsonSerializer.Serialize(Read().Items) == JsonSerializer.Serialize(before.Items),
                    "extraction with room for only one output leaves the entire backpack intact");
                Say("@fill 249"); Require("Your backpack holds 249 of 250", 15);
                before = Read();
                Say($"@extract {index}"); Require($"You break {vial.Name} down");
                after = Read();
                Check(after.Items.All(i => i.Id != vial.Id) && after.Items.Count(i => i.Equipped == 0) == 250 &&
                      CountMaterial(after, pyrealEntity) == CountMaterial(before, pyrealEntity) + vial.GradeBonus &&
                      CountMaterial(after, choriziteEntity) == CountMaterial(before, choriziteEntity) + 1,
                    "extraction with room for both outputs consumes the item and saves every mote");
                Say("@fill 0"); Require("taken out", 15);
            }

            Say("@wield 47001125 main");
            if (!client.WaitFor(() => Read().Items.Any(i => i.Entity == 0x47001125 && i.Equipped == 0x40), 5))
                throw new InvalidOperationException("Could not equip the scratch pickaxe.");
            Say("@mine"); Require("You travel to a");
            var mineMessage = Wire.Chats(client.Inbox).First(t => t.Contains("object 0x", StringComparison.Ordinal));
            var match = Regex.Match(mineMessage, @"You travel to a (.+) \(development aid; object 0x([0-9A-F]{16})");
            if (!match.Success) throw new InvalidOperationException($"No mining object in: {mineMessage}");
            var mineName = match.Groups[1].Value;
            var mine = Convert.ToUInt64(match.Groups[2].Value, 16);
            client.Collect(5.2);
            Say("@calm 600"); Require("Calm:");
            Say("@survey qjnop"); Require("No resource sites matching 'qjnop' within 250 m");
            Say($"@survey {mineName}"); Require("within reach, 4 uses left");
            before = Read();
            client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(mine, id.id));
            Require("You crack the", 10);
            after = Read();
            Check(after.VocationXp.GetValueOrDefault("Mining") == before.VocationXp.GetValueOrDefault("Mining") + 10,
                "a successful mining action saves exactly 10 Mining CXP");
            Check(after.Experience == before.Experience && after.AvailableExperience == before.AvailableExperience && after.SkillCredits == before.SkillCredits,
                "mining changes no combat experience or combat skill credits");
            Say("@vocations"); Require($"Craft experience (CXP): {after.CraftExperience:#,0}");

            var site = Read().Position!;
            var materialEntities = world.Crafting.Materials.Values.Select(material => material.Entity).ToHashSet();
            long UnitsIn(SavedCharacter character) => character.Items.Where(i => materialEntities.Contains(i.Entity)).Sum(i => (long)i.Quantity);
            for (var swing = 0; swing < 2; swing++)
            {
                client.Drain();
                client.Script(Wire.UseRequest, Wire.UseObject(mine, id.id));
                Require("You crack the", 10);
            }
            using (var peer = new ReplayClient(port))
            {
                if (peer.Connect() is { } refusal) throw new InvalidOperationException(refusal);
                var second = peer.CreateCharacter("Otherminer");
                if (second.id == 0 || !peer.EnterWorld(second)) throw new InvalidOperationException("The second miner could not enter.");
                peer.SceneRenderingComplete(); peer.Collect(1);
                peer.SendPosition(site.Cell, site.X, site.Y, site.Z, exactCell: true);
                peer.Collect(1);
                peer.Script(Wire.SayRequest, Wire.Text("@calm 600"));
                peer.Collect(0.3);
                peer.Script(Wire.SayRequest, Wire.Text("@wield 47001125 main"));
                if (!peer.WaitFor(() => Read("Otherminer").Items.Any(i => i.Entity == 0x47001125 && i.Equipped == 0x40), 5))
                    throw new InvalidOperationException("Could not equip the second miner.");
                client.Collect(1);
                var firstXp = Read().VocationXp.GetValueOrDefault("Mining");
                var firstUnits = UnitsIn(Read());
                var secondUnits = UnitsIn(Read("Otherminer"));
                client.Drain(); peer.Drain();
                client.Script(Wire.UseRequest, Wire.UseObject(mine, id.id));
                peer.Script(Wire.UseRequest, Wire.UseObject(mine, second.id));
                var primary = client.WaitFor(() => Said("You crack the") || Said("worked out before you finished"), 8);
                var secondary = peer.WaitFor(() => Wire.Chats(peer.Inbox).Any(t => t.Contains("You crack the") ||
                    t.Contains("worked out before you finished")), 8);
                var firstGain = Read().VocationXp.GetValueOrDefault("Mining") - firstXp;
                var secondGain = Read("Otherminer").VocationXp.GetValueOrDefault("Mining");
                var firstHarvest = UnitsIn(Read()) - firstUnits;
                var secondHarvest = UnitsIn(Read("Otherminer")) - secondUnits;
                Check(primary && secondary && (firstGain, secondGain, firstHarvest, secondHarvest) is (10, 0, > 0, 0) or (0, 10, 0, > 0) &&
                      new[] { client, peer }.Count(c => Wire.Chats(c.Inbox).Any(t => t.Contains("worked out before you finished"))) == 1,
                    "two miners swing on the last charge and exactly one earns materials and CXP");
                peer.LeaveWorld(); peer.Collect(0.5); peer.Logoff();
            }
            client.Drain();
            client.Script(Wire.UseRequest, Wire.UseObject(mine, id.id));
            Require("cracked open and worked out");
            var depletion = Stopwatch.StartNew();
            Say($"@survey {mineName}"); Require("within reach, worked out for");
            Check(true, "survey filters nearby sites and reports live depletion after the last charge");

            Say("@wield 47001122 main");
            if (!client.WaitFor(() => Read().Items.Any(i => i.Entity == 0x47001122 && i.Equipped == 0x40), 5))
                throw new InvalidOperationException("Could not equip the scratch hatchet.");
            Say("@chop"); Require("You swing your");
            Say("@start"); Require("You stopped cutting wood");
            client.SceneRenderingComplete(); client.Collect(3.4);
            Check(Read().VocationXp.GetValueOrDefault("Woodcutting") == 0 && !Said("You cut "),
                "relocation cancels a woodcutting swing without awarding CXP");
            Say("@chop"); Require("You cut ", 8);
            Check(Read().VocationXp.GetValueOrDefault("Woodcutting") == 10,
                "a completed woodcutting swing saves exactly 10 Woodcutting CXP");

            foreach (var (name, material, tool, vocation) in new[]
                     { ("Acid Spring", "Acid Vial", "4700111F", "Mining"), ("Lumber Camp", "Wood", "47001122", "Woodcutting") })
            {
                var toolEntity = Convert.ToUInt32(tool, 16);
                Say($"@wield {tool} main");
                if (!client.WaitFor(() => Read().Items.Any(i => i.Equipped == 0x40 && i.Entity == toolEntity), 5))
                    throw new InvalidOperationException($"Could not equip the gathering tool for {name}.");
                Say($"@mine {name}"); Require($"You travel to a {name}");
                var travel = Wire.Chats(client.Inbox).First(t => t.Contains($"You travel to a {name}", StringComparison.Ordinal));
                match = Regex.Match(travel, @"object 0x([0-9A-F]{16})");
                if (!match.Success) throw new InvalidOperationException($"No object in: {travel}");
                var gatherId = Convert.ToUInt64(match.Groups[1].Value, 16);
                client.SceneRenderingComplete(); client.Collect(2);
                Say($"@survey {material}"); Require($"{name} ({material}), within reach, 4 uses left");
                before = Read();
                client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(gatherId, id.id));
                Require($"You crack the {name}", 10);
                after = Read();
                Check(after.Items.Where(i => i.Name == material).Sum(i => (long)i.Quantity) > before.Items.Where(i => i.Name == material).Sum(i => (long)i.Quantity) &&
                      after.VocationXp.GetValueOrDefault(vocation) == before.VocationXp.GetValueOrDefault(vocation) + 10,
                    $"survey finds {name} by material, and using it gives {material} and 10 {vocation} CXP");
            }

            Say("@wield sword main");
            if (!client.WaitFor(() => Read().Items.Any(i => i.Equipped == 0x40 && i.Name.Contains("Sword", StringComparison.OrdinalIgnoreCase)), 5))
                throw new InvalidOperationException("Could not equip a scratch sword.");
            Say("@hunt Cutter Beetle"); Require("Hunting grounds:");
            var huntMessage = Wire.Chats(client.Inbox).First(t => t.StartsWith("Hunting grounds:", StringComparison.Ordinal));
            match = Regex.Match(huntMessage, @"Hunting grounds: (.*Cutter Beetle) \(level .*object 0x([0-9A-F]{16})");
            if (!match.Success) throw new InvalidOperationException($"No hunted object in: {huntMessage}");
            var beetleName = match.Groups[1].Value;
            var beetle = Convert.ToUInt64(match.Groups[2].Value, 16);
            client.Collect(1.0); client.Drain();
            client.Script(Wire.SelectRequest, Wire.Identity(beetle)); client.Collect(0.3);
            client.Script(Wire.EnterCombatRequest, Wire.Identity(beetle));
            Require($"You defeated {beetleName}", 30);
            client.Script(Wire.LeaveCombatRequest, []); client.Collect(1.0);
            client.ApproachLastReport(beetle);
            Say("@calm"); Require("Calm:");
            before = Read();
            Say("@butcher"); Require($"You butcher the {beetleName}");
            after = Read();
            Check(after.VocationXp.GetValueOrDefault("Butchery") == before.VocationXp.GetValueOrDefault("Butchery") + 10,
                "successful butchery saves exactly 10 Butchery CXP");
            Check(after.Experience == before.Experience && after.AvailableExperience == before.AvailableExperience && after.SkillCredits == before.SkillCredits,
                "butchery changes no combat experience or combat skill credits");
            Say("@butcher"); Require("Stand beside a beast");
            Check(Read().VocationXp.GetValueOrDefault("Butchery") == after.VocationXp.GetValueOrDefault("Butchery"),
                "an already butchered carcass grants no more CXP");

            if (verifyRegrowth)
            {
                client.SendPosition(site.Cell, site.X, site.Y, site.Z, exactCell: true);
                client.Collect(2);
                Say("@calm 900"); Require("Calm:");
                Say("@wield 47001125 main");
                if (!client.WaitFor(() => Read().Items.Any(i => i.Equipped == 0x40 && i.Entity == 0x47001125), 5))
                    throw new InvalidOperationException("Could not equip the scratch pickaxe after returning to the same mine.");
                Say($"@survey {mineName}"); Require("within reach, worked out for");
                Console.WriteLine("Waiting for the depleted mine to refill after ten real minutes.");
                while (depletion.Elapsed.TotalSeconds < 601)
                {
                    client.Collect(Math.Min(10, 601 - depletion.Elapsed.TotalSeconds));
                    if (client.Disconnected) throw new IOException("The regrowth client disconnected.");
                    client.Drain();
                }
                Say($"@survey {mineName}"); Require("within reach, 4 uses left");
                before = Read();
                client.Drain(); client.Script(Wire.UseRequest, Wire.UseObject(mine, id.id));
                Require($"You crack the {mineName}", 10);
                after = Read();
                Say($"@survey {mineName}"); Require("within reach, 3 uses left");
                Check(after.VocationXp.GetValueOrDefault("Mining") == before.VocationXp.GetValueOrDefault("Mining") + 10 &&
                      UnitsIn(after) > UnitsIn(before), "the same depleted mine refills in ten minutes, then spends one use and grants materials and CXP");
            }

            client.LeaveWorld(); client.Collect(0.5); client.Logoff();
            server.StandardInput.WriteLine("stop"); server.StandardInput.Flush();
            Check(server.WaitForExit(10000) && server.ExitCode == 0, "scratch world stops cleanly");
        }
        finally
        {
            if (!server.HasExited)
            {
                server.StandardInput.WriteLine("stop"); server.StandardInput.Flush();
                if (!server.WaitForExit(10000)) throw new InvalidOperationException($"Scratch server {server.Id} did not stop.");
            }
            File.WriteAllText(Path.Combine(scratch, "server.stdout.log"), stdout.GetAwaiter().GetResult());
            File.WriteAllText(Path.Combine(scratch, "server.stderr.log"), stderr.GetAwaiter().GetResult());
            Console.WriteLine($"Craft progression evidence: {scratch}");
        }
        Check(ReplayClient.CrashRisks.Count == 0, "progression sends no known client crash risks");
        return failures == 0 ? 0 : 1;
    }
}
