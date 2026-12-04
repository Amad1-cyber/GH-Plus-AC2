using System.Text.Json;
using System.Text.RegularExpressions;

namespace GameplayReplay;

/// <summary>
/// The two rules chosen for Kingsland on 2026-11-28. Vitae: every death costs 5 vitae points, down to at most 40 below full;
/// each point is 1% off the maximum health and vigor the game shows (stats 0x107/0x108, the "cached maximum", while the
/// level's own 0x100/0x101 stay); a point comes back for each 1% of the level's experience span earned; it is saved. Critical
/// hits: 5% of hits (yours and creatures') do 1.5 times the damage. The test server runs with --dev, so @die runs the normal
/// death sequence and @crit always / never / normal forces the roll.
/// </summary>
internal static class PenaltiesScenario
{
    private static uint Stat(IEnumerable<byte[]> messages, uint key) =>
        Wire.VitalValues(messages).Where(v => v.Key == key).Select(v => v.Value).DefaultIfEmpty(0u).Last();

    private static JsonElement Saved(string dataPath, string name)
    {
        for (var attempt = 0; ; attempt++)
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(dataPath));
                return doc.RootElement.EnumerateArray().First(x => x.GetProperty("Name").GetString() == name).Clone();
            }
            catch (IOException) when (attempt < 10) { Thread.Sleep(100); }
    }

    public static int Run(int port, string worldPath, string dataPath)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }

        using var c = new ReplayClient(port);
        var error = c.Connect();
        Check(error is null, "login and the character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return 1;
        var id = c.CreateCharacter("Vitara");
        Check(id.id != 0 && c.EnterWorld(id), "a character is created and enters the world");
        if (id.id == 0) return 1;
        c.SceneRenderingComplete(); c.Collect(1.5);
        // On Kingsland's curve (0.4.59): a level 1 character has 10 health and 25 vigor; vitae takes its share of the level's
        // own maximum (the game's 100) before the curve, so one death's 5% (95: 9.5) still shows 10, and 60% shows 6.
        var max = Stat(c.Transcript, 0x100);
        Check(max == 10 && Stat(c.Transcript, 0x107) == 10, $"a new character starts at full vitae: its shown maximum health is the level's ({max})");
        c.Drain();
        bool Said(string text) => Wire.Chats(c.Inbox).Contains(text);
        void Say(string text) => c.Script(Wire.SayRequest, Wire.Text(text));
        void Resurrect() { c.Drain(); c.Script(Wire.ResurrectRequest, []); c.WaitFor(() => Wire.VitalValues(c.Inbox).Any(v => v.Key == 0x102 && v.Value > 0), 4); c.Collect(0.3); }

        // ---- a death --------------------------------------------------------------------------------------------
        Say("@die");
        Check(c.WaitFor(() => Said("You have lost 5 vitae. Your Vitae is at 95%."), 4), "a death costs 5 vitae, and the chat says so");
        c.Collect(0.3);
        Check(Stat(c.Inbox, 0x107) == 10 && Stat(c.Inbox, 0x108) == 24 && Stat(c.Inbox, 0x100) == 10 && Stat(c.Inbox, 0x102) == 0,
            $"the maximum vigor the game shows drops to 24 of 25 and health keeps 10 (95% of 10 rounds to it) (0x107 {Stat(c.Inbox, 0x107)}, " +
            $"0x108 {Stat(c.Inbox, 0x108)}); the level's own maximum stays 10");
        Resurrect();
        Check(Stat(c.Inbox, 0x102) == 10 && Stat(c.Inbox, 0x103) == 24, $"resurrecting fills health and vigor to what vitae allows ({Stat(c.Inbox, 0x102)}, {Stat(c.Inbox, 0x103)})");
        c.Collect(5.0);
        Check(Stat(c.Transcript, 0x103) <= 24, "and regeneration does not go past it");

        // ---- at most 40 points --------------------------------------------------------------------------------
        for (var death = 2; death <= 9; death++)
        {
            c.Drain(); Say("@die");
            c.WaitFor(() => Wire.Chats(c.Inbox).Any(t => t.Contains("Your Vitae is at")), 4);
            if (death == 8) Check(Said("You have lost 5 vitae. Your Vitae is at 60%."), "the eighth death brings vitae to 60%");
            if (death == 9) Check(Said("Your Vitae is at 60%, as low as it goes."), "a ninth death costs nothing more: 60% is as low as it goes");
            Resurrect();
        }
        Check(Stat(c.Transcript, 0x107) == 6 && Stat(c.Inbox, 0x102) == 6, $"at 60% the shown maximum and a resurrection's health are 6 of 10 ({Stat(c.Transcript, 0x107)})");

        // ---- earned back with experience -----------------------------------------------------------------------
        // A point costs 1% of the experience between this level and the next (here, level 1 to 2).
        var span = MODAC2.Server.PlayerProgression.ForNumber(2).Experience - MODAC2.Server.PlayerProgression.ForNumber(1).Experience;
        var cost = Math.Max(1UL, span / 100);
        c.Drain(); Say($"@xp {3 * cost}");
        Check(c.WaitFor(() => Said("Your Vitae is at 63%."), 4), $"earning {3 * cost} experience ({cost} a point) wins back 3 points: 63%");
        c.Collect(0.3);
        Check(Stat(c.Inbox, 0x108) == 16 && Stat(c.Inbox, 0x100) == 10, $"the shown maximum rises with it (vigor 16: 63% of 25; health {Stat(c.Inbox, 0x107)})");
        if (cost > 1)
        {
            c.Drain(); Say($"@xp {cost - 1}");
            c.WaitFor(() => Wire.Chats(c.Inbox).Any(t => t.Contains("development aid")), 4); c.Collect(0.3);
            Check(!Wire.Chats(c.Inbox).Any(t => t.Contains("Your Vitae is at")), "experience short of a whole point is carried, not lost or rounded up");
        }

        // ---- saved with the character -------------------------------------------------------------------------
        c.Drain(); c.LeaveWorld();
        Check(c.WaitFor(() => c.Has(0x10027), 3), "leaving the world is confirmed");
        c.Collect(0.5);
        var saved = Saved(dataPath, "Vitara");
        Check(saved.TryGetProperty("VitaePenalty", out var savedPenalty) && savedPenalty.GetUInt32() == 37 && saved.GetProperty("MaxHealth").GetUInt32() == 100,
            "the penalty is saved with the character (37 points), the level's maximum as it was" +
            (saved.TryGetProperty("VitaePenalty", out _) ? "" : " (the saved character has no VitaePenalty at all)"));
        var mark = c.Transcript.Count;
        Check(c.EnterWorld(id), "the character enters the world again");
        c.SceneRenderingComplete(); c.Collect(1.5);
        Check(Stat(c.Transcript.Skip(mark), 0x108) == 16, "and comes back at 63%");
        c.Drain(); Say($"@xp {37 * cost}");
        Check(c.WaitFor(() => Said("Your Vitae is at 100%. You are currently at full vitae."), 4), "earning the rest brings it back to full, and the chat says so");
        c.Collect(0.3);
        Check(Stat(c.Inbox, 0x107) == Stat(c.Transcript, 0x100) && Stat(c.Inbox, 0x107) > 0,
            $"the shown maximum is the level's own again ({Stat(c.Inbox, 0x107)}; the experience may have raised the level too)");

        // ---- critical hits ------------------------------------------------------------------------------------
        var everything = Candidate.Load(worldPath, onlyUseful: false);
        c.Drain(); Say("@hunt");
        Check(c.WaitFor(() => Wire.Chats(c.Inbox).Any(t => t.StartsWith("Hunting grounds:")), 4), "@hunt moves next to an easy creature");
        var arrival = Wire.PositionsOf(c.Inbox, id.id).LastOrDefault();
        var prey = everything.FirstOrDefault(k => ReplayClient.Outdoor(k.Cell, k.X - 2.5f, k.Y) is var spot && spot.Cell == arrival.Cell &&
                                                   MathF.Abs(spot.X - arrival.X) < 0.01f && MathF.Abs(spot.Y - arrival.Y) < 0.01f);
        Check(prey is not null, prey is null ? "the creature @hunt chose is in the world content" : $"it is entity 0x{prey.Entity:X8} ({prey.Health} health, {prey.Damage} damage)");
        if (prey is null) return failures;
        var selected = false;
        for (var attempt = 0; attempt < 5 && !selected; attempt++)
        {
            c.Collect(0.8); c.Script(Wire.SelectRequest, Wire.Identity(prey.Iid));
            selected = c.WaitFor(() => Wire.Selections(c.Inbox).Any(s => s.Id == prey.Iid), 0.6);
        }
        var preyName = Regex.Match(Wire.Chats(c.Transcript).Last(t => t.StartsWith("Hunting grounds:")), @"^Hunting grounds: (.+?) \(level").Groups[1].Value;
        var level = Stat(c.Transcript, 0x12E);
        var normal = 8 + (int)level * 2;
        static int Crit(int damage) => (int)Math.Max(damage + 1, Math.Round(damage * 1.5, MidpointRounding.AwayFromZero));
        // Blows on Kingsland's curve at the striker's level, in whole points (0.4.60): ours at the character's, the creature's at its own.
        // Ours roll within the weapon's damage range (0.4.60, Weapons): between the least any weapon does and the most.
        string Mine(int damage) => $"{Least(damage)}-{Most(damage)}";
        uint Least(int damage) => MODAC2.Server.Weapons.Envelope(damage, level).Low;
        uint Most(int damage) => MODAC2.Server.Weapons.Envelope(damage, level).High;
        bool Mines(string? line, string prefix, int damage) => Regex.Match(line ?? "", $@"^{Regex.Escape(prefix)}You hit {Regex.Escape(preyName)} for ([\d,]+) damage\.$") is { Success: true } m &&
            uint.Parse(m.Groups[1].Value, System.Globalization.NumberStyles.AllowThousands, System.Globalization.CultureInfo.InvariantCulture) is var n && n >= Least(damage) && n <= Most(damage);
        string Its(int damage) => MODAC2.Server.KingslandScale.Shown(MODAC2.Server.KingslandScale.Damage(damage, prey.Level));
        // Only this creature's lines count: others nearby may join in.
        string? MyHit() => Wire.Chats(c.Inbox).FirstOrDefault(t => t.Contains($"You hit {preyName} for"));
        string? ItsHit() => Wire.Chats(c.Inbox).FirstOrDefault(t => t.StartsWith($"{preyName} hits you for") || t.StartsWith($"{preyName} critically hits you for"));
        void Force(string mode) { c.Drain(); Say($"@crit {mode}"); c.WaitFor(() => Wire.Chats(c.Inbox).Any(t => t.StartsWith("Critical hits:")), 3); c.Drain(); }
        string? OneHit()
        {
            // One swing of ours (a miss is retried), then out of combat, so the creature lives through every phase.
            c.Script(Wire.EnterCombatRequest, Wire.Identity(prey.Iid));
            c.WaitFor(() => MyHit() is not null, 12);
            c.Script(Wire.LeaveCombatRequest, []); c.Collect(0.3);
            return MyHit();
        }
        Force("always");
        var crit = OneHit();
        Check(Mines(crit, "Critical hit! ", Crit(normal)),
            $"with critical hits forced, your hit is critical: 1.5 times the normal {Mine(normal)} ({crit})");
        // The creature fights back (it is still after us) whatever we do.
        c.WaitFor(() => ItsHit() is not null, 12);
        Check(ItsHit() == $"{preyName} critically hits you for {Its(Crit((int)prey.Damage))} damage!",
            $"and so is the creature's blow: {Its(Crit((int)prey.Damage))} instead of {Its((int)prey.Damage)} ({ItsHit()})");
        Force("never");
        c.WaitFor(() => ItsHit() is not null, 12);
        Check(ItsHit() == $"{preyName} hits you for {Its((int)prey.Damage)} damage.", $"with critical hits off, the creature's blow does its normal {Its((int)prey.Damage)} ({ItsHit()})");
        c.Drain();
        var plain = OneHit();
        // Passers-by can join in and fell the low-level character before this swing (the build 157 suite of 3 December: a Sharp Cutter
        // Beetle and a Cutter Beetle of the hunting grounds killed it while the creature's blows were awaited). It then rises and swings
        // at the creature @hunt finds next, critical hits still off: the swing, not the fight, is what is checked here.
        if (plain is null && Wire.Chats(c.Inbox).Any(t => t.StartsWith("You have lost")))
        {
            Resurrect(); c.Collect(1.0);
            c.Drain(); Say("@hunt");
            c.WaitFor(() => Wire.Chats(c.Inbox).Any(t => t.StartsWith("Hunting grounds:")), 4);
            var again = Wire.PositionsOf(c.Inbox, id.id).LastOrDefault();
            if (everything.FirstOrDefault(k => ReplayClient.Outdoor(k.Cell, k.X - 2.5f, k.Y) is var spot && spot.Cell == again.Cell &&
                                               MathF.Abs(spot.X - again.X) < 0.01f && MathF.Abs(spot.Y - again.Y) < 0.01f) is { } next)
            {
                prey = next;
                preyName = Regex.Match(Wire.Chats(c.Transcript).Last(t => t.StartsWith("Hunting grounds:")), @"^Hunting grounds: (.+?) \(level").Groups[1].Value;
                for (var attempt = 0; attempt < 5 && !Wire.Selections(c.Inbox).Any(s => s.Id == prey.Iid); attempt++)
                { c.Collect(0.8); c.Script(Wire.SelectRequest, Wire.Identity(prey.Iid)); c.WaitFor(() => Wire.Selections(c.Inbox).Any(s => s.Id == prey.Iid), 0.6); }
                c.Drain();
                plain = OneHit();
            }
        }
        Check(Mines(plain, "", normal), $"and so does yours: {Mine(normal)} ({plain})");
        c.Drain(); Say("@crit normal");
        Check(c.WaitFor(() => Said("Critical hits: by chance (development aid)."), 3), "@crit normal puts the 5% chance back");

        c.Drain(); c.LeaveWorld();
        Check(c.WaitFor(() => c.Has(0x10027), 3), "leaving the world is confirmed");
        c.Collect(0.5); c.Drain();
        c.DeleteCharacter(id);
        Check(c.WaitFor(() => c.Has((uint)AC2RE.Definitions.MessageOpcode.Login__CharacterSet), 3), "the character is deleted");
        c.Logoff();
        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        return failures;
    }
}
