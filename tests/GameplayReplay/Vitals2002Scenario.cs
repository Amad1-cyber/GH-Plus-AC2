using System.Text.RegularExpressions;
using AC2RE.Definitions;

namespace GameplayReplay;

/// <summary>
/// The shipped default (0.4.93, your "if the 2002 version did not have attributes, disable the attributes from the system, if the game world and players and
/// creatures did not have the current health system and vigor system at low points, disable it and re-enable the 2002 version of vitals, if the kingdoms was at
/// 10 levels and up, re-enable it"). Run it against a --dev server started WITHOUT MODAC2_KINGSLAND_SCALE, MODAC2_ATTRIBUTES and MODAC2_CLASSIC_START (the runner's
/// -DefaultMode): a new character has the 2002 level table's 100 health and 100 vigor, no attributes (the Examine panel, @attributes, the level-ups), creatures
/// have the game's own health, and a kingdom is joined from level 10.
/// </summary>
internal static class Vitals2002Scenario
{
    public static int Run(int port)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        using var c = new ReplayClient(port);
        var error = c.Connect();
        Check(error is null, "login and the character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return failures + 1;
        var id = c.CreateCharacter("Old Vitals");
        Check(id.id != 0 && c.EnterWorld(id), "a character is created and enters the world");
        if (id.id == 0) return failures + 1;
        c.SceneRenderingComplete(); c.Collect(1.0);
        void Say(string text) => c.Script(Wire.SayRequest, Wire.Text(text));
        List<string> Chats() => Wire.Chats(c.Inbox).ToList();
        bool Told(string part) => Chats().Any(t => t.Contains(part, StringComparison.Ordinal));
        string First(string part) => Chats().FirstOrDefault(t => t.Contains(part, StringComparison.Ordinal)) ?? "(nothing)";
        uint Stat(uint key) => Wire.VitalValues(c.Transcript).Where(v => v.Key == key).Select(v => v.Value).DefaultIfEmpty(0u).Last();

        // ---- the 2002 vitals: the level table's own start ----
        var table = MODAC2.Server.PlayerProgression.ForNumber(1);
        Check(Stat(0x107) == table.Health && Stat(0x108) == table.Vigor && table.Health == 100 && table.Vigor == 100,
            $"a new character has the 2002 table's {table.Health} health and {table.Vigor} vigor (maximums the game is told: {Stat(0x107)} and {Stat(0x108)}), not Kingsland's 10 and 25");
        c.Drain(); c.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(id.id));
        c.WaitFor(() => Wire.ExamineProfiles(c.Inbox).Any(), 3);
        var mine = Wire.ExamineProfiles(c.Inbox).FirstOrDefault();
        Check(mine.WellFormed && mine.Texts.Contains("Health: 100 / 100") && mine.Texts.Contains("Vigor: 100 / 100") && !mine.Texts.Any(t => t.StartsWith("Attributes:")),
            $"examining yourself shows 100 health and vigor and no attributes line ({string.Join(" | ", mine.Texts ?? [])})");

        // ---- no attributes ----
        c.Drain(); Say("@attributes");
        Check(c.WaitFor(() => Told("Attributes are not part of the 2002 game"), 3), $"@attributes says there are none ({First("Attributes")})");
        c.Drain(); Say($"@xp {MODAC2.Server.PlayerProgression.ForNumber(10).Experience}");
        Check(c.WaitFor(() => Told("You reached level"), 4), "level 10 is reached");
        c.Collect(0.5);
        var ten = MODAC2.Server.PlayerProgression.ForNumber(10);
        Check(!Told("Your attributes grow") && Stat(0x107) == ten.Health && ten.Health > 100,
            $"no attribute points come with the levels, and the maximum health is the table's own for level 10 ({Stat(0x107)} against the table's {ten.Health})");

        // ---- creatures at the game's own health ----
        c.Drain(); Say("@hunt Drudge");
        var hunted = c.WaitFor(() => Told("Hunting grounds:"), 6);
        var match = Regex.Match(First("Hunting grounds:"), @"\(level (\d+), (\d+) health\)");
        Check(hunted && match.Success && uint.Parse(match.Groups[2].Value) >= 150,
            $"a Drudge has the game's own health, not a tenth of it ({First("Hunting grounds:")})");

        // ---- a kingdom from level 10 ----
        c.Drain(); Say("@kingdom");
        Check(c.WaitFor(() => Told("You are pledged to no kingdom."), 3), "@kingdom says you are pledged to none");
        var stone = Regex.Match(First("You are pledged to no kingdom."), @"(Order of Dereth|Shadow|Dominion): (?<stone>[^,]+), ");
        if (stone.Success)
        {
            // (a level 10 character here: the refusal for a lower one is checked by the society replay, which starts at level 1)
            c.Drain(); Say("@goto " + stone.Groups["stone"].Value.Trim());
            c.WaitFor(() => Told("You travel to"), 5); c.Collect(3.5);
            c.Drain(); Say("@pledge");
            Check(c.WaitFor(() => Told("You pledge yourself to the"), 3), "at level 10 a kingdom is joined");
            c.Drain(); Say("@renounce"); c.WaitFor(() => Told("You renounce the"), 3);
        }
        else Check(false, "@kingdom names a stone");

        c.LeaveWorld(); c.WaitFor(() => c.Has(0x10027), 3); c.Collect(0.3); c.Drain(); c.DeleteCharacter(id);
        Check(c.WaitFor(() => c.Has((uint)MessageOpcode.Login__CharacterSet), 3), "the replay removes its scratch character");
        c.Logoff();
        return failures;
    }
}
