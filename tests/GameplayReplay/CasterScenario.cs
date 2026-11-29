using System.Globalization;
using System.Text.RegularExpressions;

namespace GameplayReplay;

/// <summary>
/// Casters (0.4.47, Kingsland's creature roles, content/creature-roles.json): a Drudge Mystic, provoked and then left at a
/// distance, stays where it is and casts at the character from range, instead of walking up to strike as other creatures do.
/// </summary>
internal static class CasterScenario
{
    public static int Run(int port)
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

        c.Drain(); c.LeaveWorld(); c.Collect(0.5); c.Drain();
        c.DeleteCharacter(id); c.Collect(0.5);
        c.Logoff();
        Console.WriteLine(failures == 0 ? "ALL CASTER CHECKS PASSED" : $"{failures} FAILED");
        return failures;
    }
}
