using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AC2RE.Definitions;
using MODAC2.WorldCraft;

namespace GameplayReplay;

/// <summary>
/// Armor-Ethics (0.4.77): the armoury against its own scratch server, with a human man, a human woman and a Lugian seeded in a new
/// characters file. The startup log loads every piece, set, recipe and tint and places the adventurers' caches; a better metal's
/// shield has more armour and examines in white; the Fire Elemental Squire Sword and the Steel Knight Shield are held together,
/// sent with their palette (and the sword's glow), and the sword's blows tell their fire; a kill with treasure drops a piece; a
/// cache gives arms and armour; the elemental sword is crafted; the woman wears a set's breastplate and an iron coif, and the
/// Lugian is refused the breastplate.
/// </summary>
internal static class ArmouryScenario
{
    private const uint WeaponPalette = 0x200001C4, ItemEffectTable = 0x200001A6, ItemEffectKey = 0x81000001;

    public static int Run(int port, string serverExe, string dataPath, string gameDirectory)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        if (File.Exists(dataPath)) throw new InvalidOperationException("The armoury test requires a new scratch characters file.");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(dataPath))!);
        var man = new InstanceId(InstanceId.IdType.Player, 1);
        var lady = new InstanceId(InstanceId.IdType.Player, 2);
        var lugian = new InstanceId(InstanceId.IdType.Player, 3);
        object Seed(InstanceId id, string name, SpeciesType species, SexType sex) => new
        {
            Id = id.id, Account = "modactest", Name = name, Species = species, Sex = sex, Class = ClassType.Warrior,
            Health = 100, MaxHealth = 100, Vigor = 100, MaxVigor = 100,
            Position = new { Cell = 0x75B90031u, X = 150f, Y = 30f, Z = 126.6f, Heading = 0 },
        };
        File.WriteAllText(dataPath, JsonSerializer.Serialize(new[] {
            Seed(man, "Armour Man", SpeciesType.Human, SexType.Male), Seed(lady, "Armour Lady", SpeciesType.Human, SexType.Female),
            Seed(lugian, "Armour Lugian", SpeciesType.Lugian, SexType.Male) }));

        var info = new ProcessStartInfo(serverExe)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true, StandardInputEncoding = new UTF8Encoding(false),
        };
        foreach (var arg in new[] { "--bind", "127.0.0.1", "--port", port.ToString(), "--dats", gameDirectory, "--data", dataPath, "--dev", "--live-now", "2026-11-01 12:00" })
            info.ArgumentList.Add(arg);
        using var server = new Process { StartInfo = info };
        var lines = new ConcurrentQueue<string>();
        server.OutputDataReceived += (_, e) => { if (e.Data is not null) lines.Enqueue(e.Data); };
        server.Start();
        server.BeginOutputReadLine();
        _ = server.StandardError.ReadToEndAsync();
        string? Logged(string text) => lines.FirstOrDefault(l => l.Contains(text, StringComparison.Ordinal));
        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(90);
            while (Logged("World 'Kingsland' listening on 127.0.0.1") is null && !server.HasExited && DateTime.UtcNow < deadline) Thread.Sleep(50);
            Check(Logged("World 'Kingsland' listening on 127.0.0.1") is not null, "the armoury's scratch server starts with the three seeded characters");
            if (server.HasExited || Logged("World 'Kingsland' listening") is null) return failures + 1;

            // ---- the startup log ---------------------------------------------------------------------------------------------
            var count = ArmouryCatalog.All.Count;
            var loaded = Logged("Armoury (Armor-Ethics):") ?? "(not logged)";
            Check(loaded.Contains($"{count} of {count} pieces ({ArmouryCatalog.SetNames.Count} sets, {ArmouryCatalog.Headgear.Count} headpieces") &&
                  loaded.Contains($"; {count} recipes (@recipes NAME)"), $"every armoury piece, set and recipe is loaded ({loaded.Trim()})");
            Check(Regex.IsMatch(loaded, @"; \d+ worn looks and 15 swords and shields tinted"), "the worn pieces and the 15 swords and shields are tinted from the native palettes");
            Check(loaded.Contains($"; {count} with the pack icon of their slot;"), "every armoury piece is lent the pack icon of its slot, not the game's question mark (0.4.92)");
            var itemIcons = Logged("Item icons:") ?? "(not logged)";
            Check(Regex.Match(itemIcons, @"Item icons: (\d+) definition") is { Success: true } lent && int.Parse(lent.Groups[1].Value) >= 100, $"the tools, weapons and plain armour that drew the question mark are lent pictures ({itemIcons.Trim()})");
            Check(lines.All(l => !l.Contains("Armoury: ") ||!(l.Contains("no base definition") || l.Contains("no human worn look") || l.Contains("have no recipe"))),
                "no piece lacks a base, a human worn look or a recipe");
            var cacheLine = Logged("Adventurer's caches:") ?? "";
            var caches = Regex.Match(cacheLine, @"Adventurer's caches: (?<n>\d+) placed \((?<camps>\d+) by wilderness camps, (?<dungeons>\d+) in dungeons\)");
            Check(caches.Success && int.Parse(caches.Groups["n"].Value) is >= 120 and <= 320 && int.Parse(caches.Groups["dungeons"].Value) > 0,
                $"about one wilderness camp in eight and every warden's dungeon has an adventurer's cache ({cacheLine.Trim()})");

            var copperShield = ArmouryCatalog.Find("Copper Knight Shield")!;
            var steelShield = ArmouryCatalog.Find("Steel Knight Shield")!;
            var fireSword = ArmouryCatalog.Find("Fire Elemental Squire Sword")!;
            var torso = ArmouryCatalog.All.First(i => i.Set == "Sun-Crested Paladin Plate" && i.Piece == ArmouryPiece.Torso);
            var coif = ArmouryCatalog.Find("Iron Coif")!;

            // ---- the human man: shields, the elemental sword, a drop, a cache and a craft ------------------------------------
            using (var c = new ReplayClient(port))
            {
                var session = Enter(c, man, "Armour Man", Check);
                if (session is null) return failures + 1;
                var (Say, Told, First) = session.Value;
                List<SavedPiece> Pack() => ReadItems(dataPath, "Armour Man");
                Wire.ExamineProfile Examine(ulong item)
                {
                    c.Drain(); c.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(item));
                    c.WaitFor(() => Wire.ExamineProfiles(c.Inbox).Any(), 3);
                    return Wire.ExamineProfiles(c.Inbox).FirstOrDefault();
                }
                static string Lines(Wire.ExamineProfile p) => string.Join(" | ", p.Texts.Skip(1));
                static int ShieldArmour(Wire.ExamineProfile p) =>
                    p.Texts.Select(t => Regex.Match(t ?? "", @"^Armour (\d+) carried in the off hand")).FirstOrDefault(m => m.Success) is { } m ? int.Parse(m.Groups[1].Value) : -1;

                foreach (var shield in new[] { copperShield, steelShield })
                {
                    Say($"@item {shield.Template:X8}");
                    Check(c.WaitFor(() => Told($"{shield.Name} is put in your backpack"), 3), $"@item gives the {shield.Name}");
                }
                var copperId = Pack().FirstOrDefault(i => i.Name == copperShield.Name).Id;
                var steelId = Pack().FirstOrDefault(i => i.Name == steelShield.Name).Id;
                var copperLooks = Examine(copperId);
                var steelLooks = Examine(steelId);
                Check(copperLooks.WellFormed && copperLooks.Texts.Contains("Metal: Copper, +2 armour (copper +2, iron +3, silver +4, steel +5, gold +6)."),
                    $"the Copper Knight Shield examines with its metal ({Lines(copperLooks)})");
                Check(steelLooks.WellFormed && steelLooks.Texts.Contains("Metal: Steel, +5 armour (copper +2, iron +3, silver +4, steel +5, gold +6)."),
                    $"the Steel Knight Shield examines with its metal ({Lines(steelLooks)})");
                Check(ShieldArmour(copperLooks) == ArmouryCatalog.ShieldArmour + 2 && ShieldArmour(steelLooks) == ShieldArmour(copperLooks) + 3,
                    $"the better metal gives more armour: copper {ShieldArmour(copperLooks)}, steel {ShieldArmour(steelLooks)}");
                Check(new[] { copperLooks, steelLooks }.All(p => p.Colours is { Count: > 0 } colours && colours.All(colour => colour == 0xFFFFFFFF)),
                    "every examine line is white (0xFFFFFFFF)");

                Say($"@wield {fireSword.Template:X8} main");
                Check(c.WaitFor(() => Pack().Any(i => i.Name == fireSword.Name && i.Equipped == 0x40), 4), "the Fire Elemental Squire Sword is held in the main hand");
                Say($"@wield {steelShield.Template:X8} off");
                Check(c.WaitFor(() => Pack().Any(i => i.Id == steelId && i.Equipped == 0x80), 4) &&
                      Pack().Any(i => i.Name == fireSword.Name && i.Equipped == 0x40), "the Steel Knight Shield is carried in the off hand beside it");
                var swordId = Pack().FirstOrDefault(i => i.Name == fireSword.Name).Id;
                var swordLook = Looks(c.Transcript, swordId).LastOrDefault();
                var shieldLook = Looks(c.Transcript, steelId).LastOrDefault();
                Check(swordLook is { } sl && (uint)sl.Flags == 0x102 && sl.Tables.ContainsKey(WeaponPalette) &&
                      sl.Tables.TryGetValue(ItemEffectTable, out var glow) && glow.TryGetValue(ItemEffectKey, out var fireGlow) && fireGlow == 0.5f,
                    $"the sword is sent with its own look: flags 0x102, the weapon palette and the fire glow ({Describe(swordLook)})");
                Check(shieldLook is { } hl && (uint)hl.Flags == 0x102 && hl.Tables.ContainsKey(WeaponPalette) && !hl.Tables.ContainsKey(ItemEffectTable),
                    $"the shield is sent with its metal's palette and no glow ({Describe(shieldLook)})");
                var swordLooks = Examine(swordId);
                Check(swordLooks.Texts.Contains("Element: fire. Every blow also does a fifth more (at least 1 point) as fire damage.") &&
                      swordLooks.Texts.Contains("Metal: Steel, +5 damage a blow (copper +2, iron +3, silver +4, steel +5, gold +6)."),
                    $"the sword examines with its element and its steel ({Lines(swordLooks)})");

                // A kill with treasure: the fire in every blow, and a piece of the armoury on the corpse.
                c.Collect(10.5); // the arrival protection ends
                Say("@treasure always"); c.WaitFor(() => Told("Treasure: every kill"), 3);
                var fought = false; var fireTold = ""; var dropped = new List<string>();
                for (var attempt = 0; attempt < 3 && !fought; attempt++)
                {
                    Say("@hunt level 10");
                    c.WaitFor(() => Told("Hunting grounds:"), 4);
                    var hunted = First("Hunting grounds:");
                    var creature = ObjectIn(hunted);
                    var name = Regex.Match(hunted, @"^Hunting grounds: (?<name>.+?) \(level").Groups["name"].Value;
                    if (creature == 0) continue;
                    var arrived = DateTime.UtcNow;
                    c.Collect(2.0);
                    var mark = c.Transcript.Count;
                    fought = Defeat(c, creature, name);
                    fireTold = Wire.Chats(c.Transcript.Skip(mark)).FirstOrDefault(t => Regex.IsMatch(t, @"You hit .+ for \d+ damage \(\d+ fire\)\.$")) ?? "";
                    if (!fought) continue;
                    c.Collect(1.0);
                    c.ApproachLastReport(creature);
                    // A move the server makes (@hunt) holds world objects back for five seconds (TravelGameplay.Relocate).
                    c.Collect(Math.Max(1.2, 5.5 - (DateTime.UtcNow - arrived).TotalSeconds));
                    for (var use = 0; use < 2; use++)
                    {
                        c.Drain();
                        c.Script(Wire.UseRequest, Wire.UseObject(creature, man.id));
                        c.WaitFor(() => Wire.Calls(c.Inbox).Any(x => x.Function == Wire.OpenedLootCall) || Told("Wait a moment"), 4);
                        if (!Told("Wait a moment")) break;
                        c.Collect(2.0);
                    }
                    dropped = LootNames(c.Transcript, creature);
                    if (dropped.Count == 0) dropped.Add("no item; the server said: " + string.Join(" / ", Wire.Chats(c.Inbox)));
                    c.Script(Wire.CloseLootRequest, Wire.Identity(creature)); c.Collect(0.5);
                }
                Check(fought, "a level 10 creature is defeated with the fire sword");
                Check(fireTold.Length > 0, $"its blows tell their fire in the chat ({(fireTold.Length > 0 ? fireTold : "no \"(N fire)\" line")})");
                Check(dropped.Any(n => ArmouryCatalog.Find(n) is not null), $"its corpse holds a piece of the armoury ({string.Join(", ", dropped)})");
                Say("@treasure off"); c.Collect(0.5);

                // An adventurer's cache.
                Say("@goto cache");
                c.WaitFor(() => Told("You travel to Adventurer's Cache"), 4);
                var cache = ObjectIn(First("You travel to"));
                Check(cache != 0, $"@goto cache finds an adventurer's cache ({First("You travel to")})");
                c.Collect(5.6); c.Drain();
                c.Script(Wire.UseRequest, Wire.UseObject(cache, man.id));
                c.WaitFor(() => Told("You open the Adventurer's Cache") && Wire.Calls(c.Inbox).Any(x => x.Function == Wire.OpenedLootCall), 4);
                var opened = First("You open the Adventurer's Cache");
                var found = LootNames(c.Transcript, cache);
                Check(Regex.IsMatch(opened, @"^You open the Adventurer's Cache: \d+ pyreals and [12] piece\(s\) of arms and armour\.$") &&
                      found.Count is 1 or 2 && found.All(n => ArmouryCatalog.Find(n) is not null),
                    $"the cache gives pyreals and one or two pieces of arms and armour ({opened}: {string.Join(", ", found)})");
                c.Script(Wire.CloseLootRequest, Wire.Identity(cache)); c.Collect(0.5);

                // The elemental sword crafted at a vendor: steel's iron, brimstone to harden it and two more for its fire, wood for the hilt.
                var recipe = 60000 + fireSword.Index;
                Say("@gold 100000"); c.WaitFor(() => Told("You are given 100000 gold"), 3);
                Say("@goto Harald the Trader"); c.WaitFor(() => Told("You travel to Harald the Trader"), 4);
                var vendor = ObjectIn(First("You travel to Harald the Trader"));
                c.Collect(5.6); c.Drain();
                c.Script(Wire.UseRequest, Wire.UseObject(vendor, man.id));
                Check(c.WaitFor(() => Told("@buy"), 3), "Harald opens his shop to craft beside");
                Say($"@recipe {recipe}");
                c.WaitFor(() => Told("Ingredients:"), 3);
                Check(First($"Recipe {recipe}:") == $"Recipe {recipe}: Fire Elemental Squire Sword, level 14, {10 + 14 * 5} gold. Unlocked." &&
                      First("Ingredients:") == "Ingredients: 1 Iron; 1 Brimstone; 1 Wood. Only items in the backpack count.",
                    $"@recipe {recipe} explains the fire sword ({First($"Recipe {recipe}:")} {First("Ingredients:")})");
                foreach (var (material, amount) in new[] { ("Iron", 30), ("Brimstone", 30), ("Wood", 10) })
                {
                    Say($"@material {material} {amount}");
                    c.WaitFor(() => Told($"Bought {amount} {material}"), 3);
                }
                var crafted = false;
                for (var attempt = 0; attempt < 8 && !crafted; attempt++)
                {
                    c.Collect(2.2);
                    Say($"@craft {recipe}");
                    c.WaitFor(() => Told("Crafted Fire Elemental Squire Sword") || Told("The craft of Fire Elemental Squire Sword failed"), 4);
                    crafted = Told("Crafted Fire Elemental Squire Sword");
                }
                var made = Pack().FirstOrDefault(i => i.CraftedRecipe == recipe);
                Check(crafted && made.Id != 0, $"the Fire Elemental Squire Sword is crafted ({First("Crafted")}{First("The craft of")})");
                var madeLooks = made.Id != 0 ? Examine(made.Id) : default;
                Check(madeLooks.Texts?.Contains("Element: fire. Every blow also does a fifth more (at least 1 point) as fire damage.") == true,
                    $"the crafted sword is an elemental sword too ({(madeLooks.Texts is null ? "" : Lines(madeLooks))})");
                Leave(c, Check);
            }

            // ---- the human woman: a set's breastplate and an iron coif -------------------------------------------------------
            using (var c = new ReplayClient(port))
            {
                var session = Enter(c, lady, "Armour Lady", Check);
                if (session is null) return failures + 1;
                var (Say, Told, First) = session.Value;
                List<SavedPiece> Pack() => ReadItems(dataPath, "Armour Lady");
                Say($"@wear {torso.Template:X8}");
                Check(c.WaitFor(() => Pack().Any(i => i.Name == torso.Name && i.Equipped == 0x2), 4),
                    $"the woman wears the {torso.Name} ({First(torso.Name)})");
                Say($"@wear {coif.Template:X8}");
                Check(c.WaitFor(() => Pack().Any(i => i.Name == coif.Name && i.Equipped == 0x1), 4), $"and the Iron Coif on her head ({First(coif.Name)})");
                var worn = Pack().FirstOrDefault(i => i.Name == torso.Name);
                c.Drain(); c.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(worn.Id));
                c.WaitFor(() => Wire.ExamineProfiles(c.Inbox).Any(), 3);
                var looks = Wire.ExamineProfiles(c.Inbox).FirstOrDefault();
                Check(looks.Texts?.Contains("Set: Sun-Crested Paladin Plate. Made for Human men and women.") == true,
                    $"the breastplate examines as a piece of its set ({(looks.Texts is null ? "" : string.Join(" | ", looks.Texts.Skip(1)))})");
                Leave(c, Check);
            }

            // ---- the Lugian: refused -----------------------------------------------------------------------------------------
            using (var c = new ReplayClient(port))
            {
                var session = Enter(c, lugian, "Armour Lugian", Check);
                if (session is null) return failures + 1;
                var (Say, Told, First) = session.Value;
                Say($"@wear {torso.Template:X8}");
                Check(c.WaitFor(() => Told($"{torso.Name} is made for Human men and women only."), 4) &&
                      !ReadItems(dataPath, "Armour Lugian").Any(i => i.Name == torso.Name && i.Equipped != 0),
                    $"the Lugian is refused the set's breastplate ({First(torso.Name)})");
                Leave(c, Check);
            }
        }
        finally
        {
            if (!server.HasExited) { server.Kill(entireProcessTree: true); server.WaitForExit(5000); }
        }
        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        return failures;
    }

    private readonly record struct SavedPiece(ulong Id, string Name, uint Equipped, uint CraftedRecipe);

    private readonly record struct ItemLook(VisualDesc.PackFlag Flags, Dictionary<uint, Dictionary<uint, float>> Tables);

    private static (Action<string> Say, Func<string, bool> Told, Func<string, string> First)? Enter(ReplayClient c, InstanceId id, string name, Action<bool, string> check)
    {
        var error = c.Connect();
        check(error is null && c.EnterWorld(id), $"{name} logs in and enters the world" + (error is null ? "" : $": {error}"));
        if (error is not null) return null;
        c.SceneRenderingComplete(); c.Collect(1.0);
        void Say(string text) { c.Drain(); c.Script(Wire.SayRequest, Wire.Text(text)); }
        bool Told(string part) => Wire.Chats(c.Inbox).Any(t => t.Contains(part, StringComparison.Ordinal));
        string First(string part) => Wire.Chats(c.Inbox).FirstOrDefault(t => t.Contains(part, StringComparison.Ordinal)) ?? "";
        Say($"@xp {MODAC2.Server.PlayerProgression.ForNumber(50).Experience}");
        c.WaitFor(() => Told("You reached level"), 3);
        return (Say, Told, First);
    }

    private static void Leave(ReplayClient c, Action<bool, string> check)
    {
        c.Drain(); c.LeaveWorld();
        check(c.WaitFor(() => c.Has(0x10027), 3), "leaving the world is confirmed");
        c.Collect(0.5); c.Logoff();
    }

    private static ulong ObjectIn(string line) =>
        Regex.Match(line, @"object 0x(?<id>[0-9A-F]{16})") is { Success: true } m ? Convert.ToUInt64(m.Groups["id"].Value, 16) : 0;

    private static bool Defeat(ReplayClient c, ulong creature, string name)
    {
        bool Told(string part) => Wire.Chats(c.Inbox).Any(t => t.Contains(part, StringComparison.Ordinal));
        var until = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < until)
        {
            c.Drain(); c.Script(Wire.SelectRequest, Wire.Identity(creature)); c.Collect(0.3);
            c.Drain(); c.Script(Wire.EnterCombatRequest, Wire.Identity(creature));
            c.WaitFor(() => Told($"You defeated {name}") || Told("Select a living enemy") || Told("out of range") || Told("You have died"), (until - DateTime.UtcNow).TotalSeconds);
            if (Told($"You defeated {name}")) { c.Script(Wire.LeaveCombatRequest, []); return true; }
            if (Told("You have died")) break;
            c.Collect(1.0);
        }
        c.Script(Wire.LeaveCombatRequest, []);
        return false;
    }

    /// <summary>The names of the items the loot window of <paramref name="container"/> lists, read from their CreateObjects.</summary>
    private static List<string> LootNames(List<byte[]> inbox, ulong container)
    {
        var call = Wire.Calls(inbox).LastOrDefault(x => x.Function == Wire.OpenedLootCall && Wire.TryReadOpenedLoot(x.Args, out _) is { } w && w.Container == container);
        if (call.Args is null || Wire.TryReadOpenedLoot(call.Args, out _) is not { } loot) return [];
        return loot.Items.Select(id => inbox.Where(p => p.Length >= 12 && BitConverter.ToUInt32(p, 0) == Wire.CreateObject && BitConverter.ToUInt64(p, 4) == id)
            .Select(ReadItem).LastOrDefault(i => i is not null)?.Name ?? $"0x{id:X16} (not created)").ToList();
    }

    /// <summary>An item's CreateObject read whole: its VisualDesc (any length: the armoury's 0x102 looks too), then the held block
    /// when it is held, then its weenie description's flags, entity and name (Script2002.Item and CorpseItem).</summary>
    private static (VisualDesc Look, uint Entity, string Name)? ReadItem(byte[] createObject)
    {
        try
        {
            using var r = new AC2Reader(new MemoryStream(createObject));
            r.ReadUInt32(); r.ReadUInt64();
            var look = new VisualDesc(r);
            var held = r.ReadUInt32() != 0; r.ReadUInt16(); r.ReadUInt16();
            if (held) r.ReadBytes(36);
            r.ReadUInt64(); r.ReadUInt32();
            var entity = r.ReadUInt32();
            return (look, entity, new StringInfo(r).literalValue ?? "");
        }
        catch (Exception ex) when (ex is EndOfStreamException or IOException or InvalidDataException or ArgumentException) { return null; }
    }

    private static IEnumerable<ItemLook> Looks(IEnumerable<byte[]> messages, ulong id) =>
        messages.Where(p => p.Length >= 12 && BitConverter.ToUInt32(p, 0) == Wire.CreateObject && BitConverter.ToUInt64(p, 4) == id)
            .Select(ReadItem).Where(i => i is not null).Select(i => new ItemLook(i!.Value.Look.packFlags,
                i.Value.Look.globalAppearanceModifiers?.appearanceInfos?.ToDictionary(t => t.Key.id, t => t.Value.ToDictionary(v => (uint)v.Key, v => v.Value)) ?? []));

    private static string Describe(ItemLook? look) => look is not { } l ? "never created"
        : $"flags 0x{(uint)l.Flags:X}; " + string.Join("; ", l.Tables.Select(t => $"0x{t.Key:X8}: " + string.Join(", ", t.Value.Select(v => $"0x{v.Key:X} = {v.Value:0.##}"))));

    private static List<SavedPiece> ReadItems(string dataPath, string character)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(dataPath));
                var c = doc.RootElement.EnumerateArray().FirstOrDefault(x => x.GetProperty("Name").GetString() == character);
                if (c.ValueKind != JsonValueKind.Object || !c.TryGetProperty("Items", out var items)) return [];
                return items.EnumerateArray().Select(i => new SavedPiece(i.GetProperty("Id").GetUInt64(), i.GetProperty("Name").GetString() ?? "",
                    i.GetProperty("Equipped").GetUInt32(), i.TryGetProperty("CraftedRecipe", out var r) ? r.GetUInt32() : 0)).ToList();
            }
            catch (Exception ex) when (ex is IOException or JsonException && attempt < 10) { Thread.Sleep(100); }
        }
    }
}
