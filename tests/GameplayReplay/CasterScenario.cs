using System.Globalization;
using System.Text.RegularExpressions;

namespace GameplayReplay;

/// <summary>
/// Casters (0.4.47, Kingsland's creature roles, content/creature-roles.json): a Drudge Mystic, provoked and then left at a
/// distance, stays where it is and casts at the character from range, instead of walking up to strike as other creatures do.
/// </summary>
internal static class CasterScenario
{
    public static int Run(int port, string? dataPath = null)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        using var c = new ReplayClient(port);
        var error = c.Connect();
        Check(error is null, "login and the character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return failures + 1;
        var id = c.CreateCharacter("Spellward");
        Check(id.id != 0 && c.EnterWorld(id), "a character is created and enters the world");
        if (id.id == 0) return failures + 1;
        c.SceneRenderingComplete(); c.Collect(1.0);
        void Say(string text) => c.Script(Wire.SayRequest, Wire.Text(text));
        List<string> Chats() => Wire.Chats(c.Inbox).ToList();

        // Sturdy enough to take a few spells.
        c.Drain(); Say($"@xp {MODAC2.Server.PlayerProgression.ForNumber(15).Experience}"); c.WaitFor(() => Chats().Any(t => t.StartsWith("You reached level")), 3);
        c.Collect(10.5); // the arrival protection ends
        c.Drain(); Say("@hunt Drudge Mystic");
        Check(c.WaitFor(() => Chats().Any(t => t.StartsWith("Hunting grounds: Drudge Mystic")), 4), "@hunt brings the character beside a Drudge Mystic");
        var found = Regex.Match(Chats().FirstOrDefault(t => t.StartsWith("Hunting grounds:")) ?? "", @"object 0x([0-9A-F]{16})");
        var at = Wire.PositionsOf(c.Inbox, id.id).LastOrDefault();
        if (!found.Success || at.Cell == 0) { Check(false, "the hunted Drudge Mystic and the character's place are known"); return failures; }
        var mystic = ulong.Parse(found.Groups[1].Value, NumberStyles.HexNumber);
        c.Collect(1.5);

        // Provoke it at arm's length, then step 9 m away from it (it stands 2.5 m east of the arrival point).
        c.Drain(); c.Script(Wire.SelectRequest, Wire.Identity(mystic));
        c.WaitFor(() => Wire.Selections(c.Inbox).Any(s => s.Id == mystic), 2);
        c.Script(Wire.EnterCombatRequest, Wire.Identity(mystic));
        Check(c.WaitFor(() => Chats().Any(t => t.Contains("Drudge Mystic") && (t.StartsWith("You hit") || t.StartsWith("Your attack misses") || t.StartsWith("Critical hit"))), 6),
            "the character attacks the mystic at arm's length");
        var awayX = at.X >= 7 ? at.X - 6.5f : at.X + 11.5f; // 9 m from the mystic either way
        var log = new List<byte[]>();
        var until = DateTime.UtcNow.AddSeconds(14);
        while (DateTime.UtcNow < until)
        {
            c.SendPosition(at.Cell, awayX, at.Y, at.Z); // the real client keeps reporting its position
            c.Collect(1.0);
            log.AddRange(c.Drain());
            if (Wire.Chats(log).Any(t => t.StartsWith("Drudge Mystic casts a spell at you") || t.StartsWith("Drudge Mystic's spell misses you"))) break;
        }
        var chats = Wire.Chats(log).ToList();
        Check(chats.Any(t => t.StartsWith("Drudge Mystic casts a spell at you") || t.StartsWith("Drudge Mystic's spell misses you")),
            $"from 9 m away the mystic casts at the character ({string.Join(" | ", chats.Where(t => t.Contains("Mystic")).Take(3))})");
        var closest = Wire.PositionsOf(log, mystic).Select(p => MathF.Abs(p.X - awayX)).DefaultIfEmpty(9f).Min();
        Check(closest > 6, $"it keeps its distance instead of walking up to strike (closest {closest:0.0} m)");
        Check(!chats.Any(t => t.StartsWith("Drudge Mystic hits you")), "its blows are spells, not melee hits");
        // 0.4.48: each spell is a story (Physics__DoStory 0x100A8) from the mystic naming its spell's skill (0x60, the basic
        // magic bolt), from which the game draws the spell's own effect, not just a line of text.
        Check(log.Any(m => m.Length >= 48 && BitConverter.ToUInt32(m, 0) == 0x100A8 && BitConverter.ToUInt64(m, 4) == mystic &&
                           Enumerable.Range(0, (m.Length - 4) / 4).Any(i => BitConverter.ToUInt32(m, 4 + i * 4) == 0x60)),
            "the mystic's spell is sent as a story naming its spell, so the game draws its effect");
        // 0.4.51 (your "magic does not show its FX"): the story carries the spell's attack hooks, the way the retail server builds
        // them, so the game plays the effects the spell's own hooks name. Hum_Ma_MindLash (0x60) has two: a non-damaging one (the
        // casting glow) and a damaging one (the hit effect on the target), so a plain hook and a damage hook naming hook 1, each
        // with the character as the target and the cast's result; no health in them (the number stays in the character's own story).
        var spells = Wire.SkillStories(log, mystic).Where(s => s.Skill == 0x60).ToList();
        Check(spells.Count > 0 && spells.All(s => s.WellFormed && s.Target == id.id &&
                s.Hooks.Select(h => (h.Type, h.Number)).SequenceEqual([(0u, 0u), (1u, 1u)]) &&
                s.Hooks.All(h => h.Target == id.id && h.Health is null && h.Result is 0x40000007 or 0x40000008 or 0x40000009)),
            $"each cast is a story with the spell's two attack hooks, aimed at the character, with its result ({spells.Count} cast(s): " +
            string.Join("; ", spells.Take(3).Select(s => string.Join(",", s.Hooks.Select(h => $"type {h.Type} hook {h.Number} result 0x{h.Result:X}")))) + ")");
        var missed = chats.Count(t => t.StartsWith("Drudge Mystic's spell misses you"));
        var landed = chats.Count(t => t.StartsWith("Drudge Mystic casts a spell at you"));
        Check(spells.Count(s => s.Hooks[0].Result == 0x40000007) == missed && spells.Count(s => s.Hooks[0].Result != 0x40000007) == landed,
            $"a cast that misses says so to the game (Miss), one that lands says Hit or Critical ({missed} missed, {landed} landed)");

        // ---- the character's own magic: a basic attack with a staff is the species' magic auto-attack ------------------------
        if (dataPath is not null)
        {
            using var saved = System.Text.Json.JsonDocument.Parse(File.ReadAllText(dataPath));
            var me = saved.RootElement.EnumerateArray().First(x => x.GetProperty("Name").GetString() == "Spellward");
            var items = me.GetProperty("Items").EnumerateArray()
                .Select(i => (Id: i.GetProperty("Id").GetUInt64(), Name: i.GetProperty("Name").GetString() ?? "", Equipped: i.GetProperty("Equipped").GetUInt32())).ToList();
            var bag = items.Where(i => i.Equipped == 0).ToList();
            var staff = bag.FirstOrDefault(i => i.Name.Contains("Staff"));
            Check(staff.Id != 0, $"the character carries a staff ({string.Join(", ", items.Select(i => i.Name))})");
            if (staff.Id != 0)
            {
                c.Drain();
                c.Script(Wire.EquipRequest, Wire.EquipmentRequest(true, id.id, staff.Id, 0x40, (uint)bag.IndexOf(staff)));
                Check(c.WaitFor(() => Chats().Any(t => t.StartsWith($"Equipped {staff.Name}")), 3), $"the character wields the {staff.Name}");
                c.Drain();
                c.Script(Wire.SelectRequest, Wire.Identity(mystic));
                c.Script(Wire.EnterCombatRequest, Wire.Identity(mystic));
                var mine = new List<byte[]>();
                var stop = DateTime.UtcNow.AddSeconds(9);
                while (DateTime.UtcNow < stop)
                {
                    c.SendPosition(at.Cell, awayX, at.Y, at.Z);
                    c.Collect(0.5);
                    mine.AddRange(c.Drain());
                    if (Wire.SkillStories(mine, id.id).Count() >= 3 || Wire.Chats(mine).Any(t => t.StartsWith("You defeated") || t.Contains("has been defeated"))) break;
                }
                var cast = Wire.SkillStories(mine, id.id).ToList();
                var autoAttacks = new uint[] { 0x41, 0x42, 0x43, 0x3E, 0x3F, 0x40 };
                Check(cast.Count > 0 && cast.All(s => s.WellFormed && autoAttacks.Contains(s.Skill) && s.Target == mystic &&
                                                      s.Behavior == 0x410000B0 + (s.Skill - (s.Skill >= 0x41 ? 0x41u : 0x3Eu))),
                    $"its basic attacks in magic mode are stories naming Hum_Ma_AutoAttackMissile1-3, each with its own motion Magic_Auto1-3 " +
                    $"({string.Join(", ", cast.Select(s => $"0x{s.Skill:X}/0x{s.Behavior:X}"))}" +
                    (cast.Count == 0 ? $"; chat: {string.Join(" | ", Wire.Chats(mine).Take(6))}" : "") + ")");
                Check(cast.Count < 2 || cast.Select(s => s.Skill).Distinct().Count() > 1, "and the three take turns");
                var bolt = cast.FirstOrDefault(s => s.Skill is >= 0x41 and <= 0x43);
                Check(bolt.Hooks is { Count: 4 } && bolt.Hooks.Select(h => h.Type).SequenceEqual([0u, 2u, 3u, 1u]) &&
                      bolt.Hooks[2].Target == mystic && bolt.Hooks[2].Number == 1 && bolt.Hooks[2].Weapon == staff.Id &&
                      bolt.Hooks[3].Target == mystic && bolt.Hooks[3].Number == 1 && bolt.Hooks[3].Weapon == staff.Id && bolt.Hooks[3].Health is null,
                    "the bolt's story: the casting glow (plain hook), its missile created and fired at the mystic from the staff, then the damage hook naming the bolt's hook (" +
                    (bolt.Hooks is null ? "none" : string.Join(",", bolt.Hooks.Select(h => $"{h.Type}:{h.Number}"))) + ")");
                var myChats = Wire.Chats(mine).ToList();
                var hitLines = myChats.Count(t => t.Contains("Drudge Mystic for") && (t.StartsWith("You hit") || t.StartsWith("Critical hit")));
                var missLines = myChats.Count(t => t.StartsWith("Your attack misses Drudge Mystic"));
                Check(cast.Count(s => s.Hooks[0].Result == 0x40000007) == missLines && cast.Count(s => s.Hooks[0].Result != 0x40000007) == hitLines,
                    $"each story's result is what the attack did ({hitLines} hit, {missLines} missed)");
                var numbers = mine.Count(p => p.Length == 52 && BitConverter.ToUInt32(p, 0) == 0x100A8 && BitConverter.ToUInt64(p, 4) == mystic &&
                                              BitConverter.ToUInt64(p, 20) == id.id);
                Check(numbers == hitLines, $"the damage number still comes once per hit, in the mystic's own story ({numbers} for {hitLines} hit(s))");
            }
        }

        c.Drain(); c.LeaveWorld(); c.Collect(0.5); c.Drain();
        c.DeleteCharacter(id); c.Collect(0.5);
        c.Logoff();
        Console.WriteLine(failures == 0 ? "ALL CASTER CHECKS PASSED" : $"{failures} FAILED");
        return failures;
    }
}
