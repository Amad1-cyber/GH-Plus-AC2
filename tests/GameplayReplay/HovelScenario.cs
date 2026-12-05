using System.Text.RegularExpressions;

namespace GameplayReplay;

/// <summary>
/// The Hovel (0.4.77, your "restore cavern full of what enemies are suppose to be in it, respawn, The Hovel"): update 1 fills
/// the 2002 walk-in cave at landblock 0x76AE with Dank Vermin, Dank Vermin Gatherers and Vermin Usurpers, its warden the Dank
/// Vermin Filth King in its deepest rooms with a chest beside him, and the game's own quest Kill the Filthking sends a player
/// after him. Killing an ordinary Dank Vermin of the Hovel does not complete it (the kin-restored Filth King shares the Dank
/// Vermin's body); killing the warden does. The server runs on 5 December 2026.
/// </summary>
internal static class HovelScenario
{
    private const uint Hovel = 0x76AE;

    public static int Run(int port)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        using var c = new ReplayClient(port);
        var error = c.Connect();
        Check(error is null, "login and the character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return failures + 1;
        var id = c.CreateCharacter("Hovelwright");
        Check(id.id != 0 && c.EnterWorld(id), "a character is created and enters the world");
        if (id.id == 0) return failures + 1;
        c.SceneRenderingComplete(); c.Collect(1.0);
        void Say(string text) => c.Script(Wire.SayRequest, Wire.Text(text));
        List<string> Chats() => Wire.Chats(c.Inbox).ToList();
        bool Told(string part) => Chats().Any(t => t.Contains(part, StringComparison.Ordinal));
        string First(string part) => Chats().FirstOrDefault(t => t.Contains(part, StringComparison.Ordinal)) ?? "(nothing)";
        static ulong ObjectIn(string line) => Regex.Match(line, @"object 0x(?<id>[0-9A-F]{16})") is { Success: true } m ? Convert.ToUInt64(m.Groups["id"].Value, 16) : 0;
        ulong GoTo(string name)
        {
            c.Drain(); Say($"@goto {name}");
            c.WaitFor(() => Told("You travel to"), 4);
            var npc = ObjectIn(First("You travel to"));
            c.Collect(3.5); // after a server-made move, world objects can be used again after 5 s (with Use's wait below)
            return npc;
        }
        void Use(ulong thing) { c.Collect(2.1); c.Drain(); c.Script(Wire.UseRequest, Wire.UseObject(thing, id.id)); }
        bool Defeat(ulong creature, string name)
        {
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
        (uint Cell, float Z) Here() => Wire.PositionsOf(c.Inbox, id.id).Select(p => (p.Cell, p.Z)).LastOrDefault();

        c.Drain(); Say($"@xp {MODAC2.Server.PlayerProgression.ForNumber(50).Experience}"); c.WaitFor(() => Told("You reached level"), 3);
        c.Collect(10.5); // the arrival protection ends

        // ---- @dungeons Hovel: its creatures, its warden, and who wants the warden dead --------------------------------------------
        c.Drain(); Say("@dungeons Hovel");
        c.WaitFor(() => Told("Quests for its warden:"), 4);
        var line = First("The Hovel:");
        Check(Regex.IsMatch(line, @"^The Hovel: levels \d+-\d+, mostly \d+, 46 creature\(s\); its portal stands in the hall beside "),
            $"@dungeons finds the Hovel with its forty-six creatures (Scamps, Dank Vermin, Watchers, Gatherers, Usurpers and the Filth King) and its portal in the halls ({line})");
        Check(Regex.IsMatch(line, @"Its warden: Elder Dank Vermin Filth King, level \d+\.$"), "its warden is the Dank Vermin Filth King, made an Elder one");
        var wanted = Regex.Match(First("Quests for its warden:"), @"Kill the Filthking, from (?<giver>[^;.]+)");
        Check(wanted.Success, $"and the game's own quest Kill the Filthking is named with its giver ({First("Quests for its warden:")})");
        var giverName = wanted.Success ? wanted.Groups["giver"].Value : "";

        // ---- the dungeons the captures never filled (content/dungeon-restore.json): placed, named, with a warden and a portal -------------------------------------------------
        foreach (var (name, kindWord) in new[] { ("Silent City", "Tyrant"), ("Heart of Darkness Main Dungeon", "Shreth"), ("Underground Drudge City", "Drudge"), ("Wasp Hive", "Wasp"), ("Crone Laboratories", "Crone") })
        {
            c.Drain(); Say($"@dungeons {name}"); c.WaitFor(() => Told($"{name}:"), 4);
            var restored = First($"{name}:");
            Check(Regex.IsMatch(restored, @$"^[Tt]he {name}: levels \d+-\d+.*creature\(s\); its portal stands in the hall") && restored.Contains(kindWord),
                $"@dungeons finds the restored {name} with its creatures ({restored})");
        }

        // ---- the quest from its giver ------------------------------------------------------------------------------------------
        var giver = giverName.Length > 0 ? GoTo(giverName) : 0;
        Check(giver != 0, $"@goto finds {giverName}");
        Use(giver);
        Check(c.WaitFor(() => Told("Quest accepted: Kill the Filthking."), 3), $"double-clicked, {giverName} gives Kill the Filthking ({First("accepted")})");

        // ---- an ordinary Dank Vermin of the Hovel: not its warden --------------------------------------------------------------
        c.Drain(); Say("@hunt dungeon Hovel");
        c.WaitFor(() => Told("Hunting grounds:"), 4);
        var vermin = ObjectIn(First("Hunting grounds:"));
        var verminName = Regex.Match(First("Hunting grounds:"), @"^Hunting grounds: (?<name>.+?) \(level").Groups["name"].Value;
        var entrance = Here();
        Check(vermin != 0 && verminName.StartsWith("Dank Vermin", StringComparison.Ordinal) && entrance.Cell >> 16 == Hovel && (entrance.Cell & 0xFFFF) >= 0x100,
            $"the Hovel's first room holds {verminName} (room 0x{entrance.Cell:X8}, z {entrance.Z:0})");
        // The first room stands on the cave's own floor, not on the rock above it (1 December 2026, "the enemies are spawned above, and the player did
        // teleport above"): the Hovel's rooms are 20 m under the hill, and the entrance room's floor is near 101.8.
        Check(entrance.Z is > 95f and < 108f, $"the arrival is on the first room's floor, inside the cave (z {entrance.Z:0.0}, not the rock's top near 114)");
        // The dark (TorchGameplay.cs): the scene drawn, a dungeon hands over a torch and holds it in a free hand.
        c.SceneRenderingComplete(); c.WaitFor(() => Told("It is pitch dark in the Hovel"), 4);
        Check(Told("It is pitch dark in the Hovel") && Told("you take it and light it"), $"the Hovel is dark: a torch is handed over and lit ({First("pitch dark")})");
        Check(Told("Equipped Torch"), $"and the Torch is held ({First("Equipped")})");
        c.Collect(2.0); // the dungeon's rooms
        c.Drain(); Say("@crit always"); c.WaitFor(() => Told("Critical hits: always"), 3);
        var killed = vermin != 0 && Defeat(vermin, verminName);
        c.Collect(1.0);
        Check(killed && !Told("Kill the Filthking: the warden of the Hovel is defeated"),
            $"defeating {verminName} (the Filth King's kin, on the same body) does not complete the quest");
        if (killed)
        {
            c.Drain();
            Check(c.WaitFor(() => c.Inbox.Any(m => m.Length >= 12 &&
                BitConverter.ToUInt32(m, 0) == Wire.CreateObject && BitConverter.ToUInt64(m, 4) == vermin), 35),
                $"the Hovel's {verminName} returns after the corpse expires");
        }

        // ---- the Filth King in the deepest rooms --------------------------------------------------------------------------------
        var wardenDown = false; var deep = (Cell: 0u, Z: 0f);
        for (var attempt = 0; attempt < 4 && !wardenDown; attempt++)
        {
            c.Drain(); Say("@hunt Elder Dank Vermin Filth King");
            if (!c.WaitFor(() => Told("Hunting grounds: Elder Dank Vermin Filth King"), 4)) continue;
            var warden = ObjectIn(First("Hunting grounds:"));
            deep = Here();
            c.Collect(2.0);
            // An unarmed test character strikes for 2 or 3 and the Elder has 58 health (232 before 1.0.2's warden health): weakened first, then the blows that kill it are real.
            c.Drain(); c.Script(Wire.SelectRequest, Wire.Identity(warden)); c.Collect(0.3);
            Say("@weaken 10"); c.WaitFor(() => Told("is weakened to"), 3);
            if (warden != 0 && Defeat(warden, "Elder Dank Vermin Filth King"))
                wardenDown = c.WaitFor(() => Told("Kill the Filthking: the warden of the Hovel is defeated."), 3);
        }
        Check(deep.Cell >> 16 == Hovel && (deep.Cell & 0xFFFF) is >= 0x12B and <= 0x12F,
            $"the Filth King holds the Hovel's deepest rooms (room 0x{deep.Cell:X8}, z {deep.Z:0}, below the first room's {entrance.Z:0})");
        Check(wardenDown, "the Elder Dank Vermin Filth King is defeated and the quest says so");
        Check(c.WaitFor(() => Told("Hovelwright has defeated Elder Dank Vermin Filth King, the warden of the Hovel!"), 3), "and everyone hears it");

        // ---- the warden's chest ------------------------------------------------------------------------------------------------
        c.Drain(); Say("@goto chest");
        c.WaitFor(() => Told("You travel to"), 4); c.Collect(1.0);
        var chest = Here();
        Check(ObjectIn(First("You travel to")) != 0 && chest.Cell >> 16 == Hovel && (chest.Cell & 0xFFFF) >= 0x100,
            $"a treasure chest stands beside him, down in the Hovel ({First("You travel to")}; room 0x{chest.Cell:X8})");
        c.Drain(); Say("@crit normal"); c.Collect(0.5);

        // ---- handed in -----------------------------------------------------------------------------------------------------------
        giver = giverName.Length > 0 ? GoTo(giverName) : 0;
        Use(giver);
        Check(c.WaitFor(() => Told("Quest complete: Kill the Filthking."), 3), $"handed in to {giverName}, the quest is complete ({First("Quest complete")})");

        // ---- Cragstone's clutter (content/removed-props.json; your "remove all unwanted props such as teaching stones, turmoils, barrels, mine matters"): gone ---------
        GoTo("Warder of Cragstone");
        c.Drain(); Say("@npcs"); c.WaitFor(() => Told("Warder of Cragstone"), 4); c.Collect(1.0);
        Check(Told("Warder of Cragstone") && !Told("Teaching Stone") && !Told("Altar of Turmoil") && !Told("Altar of Order") && !Told("Mine"),
            $"at Cragstone the Warder stands, without its Teaching Stones, Altars and mines ({First("Warder of Cragstone")})");

        c.Drain();
        c.LeaveWorld();
        Check(c.WaitFor(() => c.Has(0x10027), 3), "leaving the world is confirmed");
        c.Collect(0.5); c.Drain();
        c.DeleteCharacter(id);
        Check(c.WaitFor(() => c.Has((uint)AC2RE.Definitions.MessageOpcode.Login__CharacterSet), 3), "the character is deleted");
        c.Logoff();
        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        return failures;
    }
}
