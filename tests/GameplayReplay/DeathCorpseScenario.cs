using System.Text.Json;
using System.Text.RegularExpressions;
using AC2RE.Definitions;

namespace GameplayReplay;

/// <summary>
/// A death to a creature's blows and the corpse it leaves (build 201, the 1.0.00 list's "death by creature damage ...; correct corpse
/// ownership, recovery, partial recovery, full pack"; the development aid's death, the restart and the sigils are DeathReplay's, PvP's
/// is PlayerCombatReplay's). A new character holding an axe and a dagger it was given (not attuned) is felled by a creature; its corpse
/// holds both; another player is refused both the corpse and an item of it; the owner, resurrected, takes one and leaves the other
/// (the corpse keeps it), is refused the other into a full pack (nothing lost), and takes it once there is room (the corpse is gone).
/// </summary>
internal static class DeathCorpseScenario
{
    private sealed record Corpse(ulong Id, uint Cell, float X, float Y, float Z, List<(ulong Id, string Name)> Items);

    private static List<Corpse> Corpses(string dataPath, string name)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(dataPath));
        var who = doc.RootElement.EnumerateArray().First(c => c.GetProperty("Name").GetString() == name);
        if (!who.TryGetProperty("DeathCorpses", out var list) || list.ValueKind != JsonValueKind.Array) return [];
        return list.EnumerateArray().Select(c =>
        {
            var at = c.GetProperty("Position");
            return new Corpse(c.GetProperty("Id").GetUInt64(), at.GetProperty("Cell").GetUInt32(), at.GetProperty("X").GetSingle(), at.GetProperty("Y").GetSingle(),
                at.GetProperty("Z").GetSingle(), c.GetProperty("Items").EnumerateArray().Select(i => (i.GetProperty("Id").GetUInt64(), i.GetProperty("Name").GetString() ?? "")).ToList());
        }).ToList();
    }

    private static int PackCount(string dataPath, string name)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(dataPath));
        var who = doc.RootElement.EnumerateArray().First(c => c.GetProperty("Name").GetString() == name);
        return who.GetProperty("Items").EnumerateArray().Count();
    }

    public static int Run(int port, string? dataPath)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        if (dataPath is null) { Check(false, "the saved characters' file is given"); return 1; }
        const string Owner = "Fallenone", Other = "Scavenger";
        using var o = new ReplayClient(port);
        using var s = new ReplayClient(port);
        var error = o.Connect() ?? s.Connect();
        Check(error is null, "two players log in" + (error is null ? "" : $" ({error})"));
        if (error is not null) return failures;
        var oId = o.CreateCharacter(Owner); var sId = s.CreateCharacter(Other);
        Check(oId.id != 0 && sId.id != 0 && o.EnterWorld(oId) && s.EnterWorld(sId), "both enter the world");
        o.SceneRenderingComplete(); s.SceneRenderingComplete(); o.Collect(1.5); s.Collect(0.5);
        bool Heard(ReplayClient c, string text) => Wire.Chats(c.Inbox).Any(t => t.Contains(text, StringComparison.Ordinal));
        string First(ReplayClient c, string text) => Wire.Chats(c.Inbox).FirstOrDefault(t => t.Contains(text, StringComparison.Ordinal)) ?? "(nothing)";
        void Say(ReplayClient c, string text) { c.Drain(); c.Script(Wire.SayRequest, Wire.Text(text)); }

        // ---- gear that is not attuned, then a creature's blows ------------------------------------------------------------------
        // (Not the sword: a new Human carries one as its attuned starting weapon, and attuned gear stays with its owner.)
        Say(o, "@wield axe main"); o.WaitFor(() => Heard(o, "Equipped "), 3);
        Say(o, "@wield dagger off"); o.WaitFor(() => Heard(o, "Equipped "), 3);
        Say(o, "@crit never"); o.Collect(0.3);
        Say(o, "@hunt level 1"); o.WaitFor(() => Heard(o, "Hunting grounds: "), 5);
        var foe = Regex.Match(First(o, "Hunting grounds: "), @"Hunting grounds: (.+?) \(level").Groups[1].Value;
        o.Collect(5.2); // the arrival grace
        Say(o, "@hurt 100000"); o.WaitFor(() => Heard(o, "You lose health"), 2);
        var died = false;
        if (foe.Length > 0)
        {
            Say(o, $"@target {foe}"); o.Collect(0.4);
            Say(o, $"@attack {foe}"); o.Collect(0.2);
            o.Script(Wire.LeaveCombatRequest, []); // one blow at most: the creature is provoked and strikes back
            died = o.WaitFor(() => Heard(o, "You have died"), 45);
        }
        o.Collect(1.0);
        var corpses = Corpses(dataPath, Owner);
        var corpse = corpses.FirstOrDefault();
        Check(died && corpse is not null && corpse.Items.Count == 2,
            $"felled by the {(foe.Length > 0 ? foe : "creature")}'s blows, it leaves a corpse holding the axe and the dagger it wore ({(corpse is null ? "no corpse" : string.Join(", ", corpse.Items.Select(i => i.Name)))})");
        if (corpse is null || corpse.Items.Count < 2) { Finish(); return failures; }

        // ---- another player is refused the corpse and its items -----------------------------------------------------------------
        // The creature that felled the owner still roams there, and a walk is not a journey (no arrival grace): left alone, it fells the
        // newcomer too ("You must be alive to loot", the build 204 suite). Creatures leave both players be while the corpse is looked at.
        Say(s, "@calm 900"); s.Collect(0.3);
        var refusedToOther = false;
        for (var attempt = 0; attempt < 2 && !refusedToOther; attempt++) // (once more from beside it again, should the first word be "move within four meters")
        {
            s.SendPosition(corpse.Cell, corpse.X + 1f, corpse.Y, corpse.Z, exactCell: true); s.Collect(attempt == 0 ? 5.4 : 1.5); s.Drain();
            s.Script(Wire.UseRequest, Wire.UseObject(corpse.Id, sId.id));
            refusedToOther = s.WaitFor(() => Heard(s, $"Only {Owner} can take what lies in this corpse."), 4);
        }
        Check(refusedToOther, $"another player opening the corpse is told only its owner can take from it ({string.Join(" | ", Wire.Chats(s.Inbox).Take(3))})");
        var otherPack = PackCount(dataPath, Other);
        s.Drain(); s.Script(Wire.UseRequest, Wire.UseObject(corpse.Items[0].Id, sId.id)); s.Collect(1.5);
        Check(!Heard(s, "Loot collected.") && PackCount(dataPath, Other) == otherPack && Corpses(dataPath, Owner).Single().Items.Count == 2,
            "and taking an item of it straight away is refused: nothing moves");

        // ---- the owner, resurrected, takes one and leaves the other -------------------------------------------------------------
        Say(o, "@resurrect"); o.WaitFor(() => Wire.PositionsOf(o.Inbox, oId.id).Any(), 4);
        Say(o, "@calm 900"); o.Collect(0.3);
        o.SceneRenderingComplete(); o.Collect(1.0);
        o.SendPosition(corpse.Cell, corpse.X - 1f, corpse.Y, corpse.Z, exactCell: true); o.Collect(5.4); o.Drain();
        o.Script(Wire.UseRequest, Wire.UseObject(corpse.Id, oId.id));
        Check(o.WaitFor(() => Wire.Calls(o.Inbox).Any(c => c.Function == Wire.OpenedLootCall), 3), "the owner, resurrected, opens its corpse");
        var packBefore = PackCount(dataPath, Owner);
        o.Drain(); o.Script(Wire.UseRequest, Wire.UseObject(corpse.Items[0].Id, oId.id));
        var tookOne = o.WaitFor(() => Heard(o, "Loot collected."), 3);
        o.Collect(0.5);
        var left = Corpses(dataPath, Owner).FirstOrDefault();
        Check(tookOne && PackCount(dataPath, Owner) == packBefore + 1 && left is not null && left.Items.Count == 1 && left.Items[0].Id == corpse.Items[1].Id,
            $"it takes the {corpse.Items[0].Name} and leaves the {corpse.Items[1].Name}: the corpse keeps it");

        // ---- the other into a full pack: refused, nothing lost; with room, taken, and the corpse is gone ------------------------------
        Say(o, "@fill 250"); o.WaitFor(() => Heard(o, "Your backpack holds"), 10); o.Collect(0.5);
        var full = PackCount(dataPath, Owner);
        o.Drain(); o.Script(Wire.UseRequest, Wire.UseObject(corpse.Items[1].Id, oId.id)); o.Collect(1.5);
        Check(!Heard(o, "Loot collected.") && PackCount(dataPath, Owner) == full && Corpses(dataPath, Owner).FirstOrDefault()?.Items.Count == 1,
            $"into a full pack the {corpse.Items[1].Name} is refused and stays in the corpse ({First(o, "full")})");
        Say(o, "@fill 40"); o.WaitFor(() => Heard(o, "Your backpack holds"), 10); o.Collect(0.5);
        o.Drain(); o.Script(Wire.UseRequest, Wire.UseObject(corpse.Id, oId.id)); o.WaitFor(() => Wire.Calls(o.Inbox).Any(c => c.Function == Wire.OpenedLootCall), 3);
        o.Drain(); o.Script(Wire.UseRequest, Wire.UseObject(corpse.Items[1].Id, oId.id));
        Check(o.WaitFor(() => Heard(o, "Loot collected."), 3) && Corpses(dataPath, Owner).Count == 0,
            $"with room again it takes the {corpse.Items[1].Name}, and the corpse is gone from the saved character");
        Finish();
        Console.WriteLine(failures == 0 ? "ALL DEATH CORPSE CHECKS PASSED" : $"{failures} FAILED");
        return failures;

        void Finish()
        {
            foreach (var (c, id) in new[] { (o, oId), (s, sId) })
            {
                c.Drain(); c.LeaveWorld(); c.Collect(0.6); c.Drain(); c.DeleteCharacter(id); c.Collect(0.4); c.Logoff();
            }
        }
    }
}
