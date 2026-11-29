using System.Text.Json;
using AC2RE.Definitions;

namespace GameplayReplay;

/// <summary>
/// A lifestone binding and a recall's recharge must survive the server stopping and starting. The first phase binds,
/// recalls and leaves; the runner then restarts the server and the second phase checks the recharge is still counting,
/// waits it out, and recalls to the bound lifestone, which only works if the binding was loaded again.
/// </summary>
internal static class RecallRestartScenario
{
    private const uint StartCell = 0x75B90031, RecallSkill = 0x343;
    private const float StartX = 131.1f, StartY = 13.5f, StartZ = 126.6f;
    private const string Name = "Recalla";

    private static JsonElement Saved(string dataPath)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(dataPath));
                return doc.RootElement.EnumerateArray().First(x => x.GetProperty("Name").GetString() == Name).Clone();
            }
            catch (IOException) when (attempt < 10) { Thread.Sleep(100); }
        }
    }

    public static int Save(int port, string worldPath, string dataPath, string gameDirectory)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }

        var (lifestones, _, _, _) = TravelScenario.LoadWorld(worldPath, gameDirectory);
        using var c = new ReplayClient(port);
        var error = c.Connect();
        Check(error is null, "login and the character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return 1;
        var id = c.CreateCharacter(Name);
        Check(id.id != 0 && c.EnterWorld(id), "a character is created and enters the world");
        if (id.id == 0) return 1;
        c.SceneRenderingComplete(); c.Collect(1.5); c.Drain();

        TravelScenario.Spot? stone = null;
        foreach (var l in lifestones.Take(10))
        {
            c.Drain();
            c.SendPosition(l.Cell, l.X + 1f, l.Y, l.Z);
            for (var attempt = 0; attempt < 4 && stone is null; attempt++)
            {
                c.Collect(0.8);
                c.Script(Wire.SelectRequest, Wire.Identity(l.Iid));
                if (c.WaitFor(() => Wire.Selections(c.Inbox).Any(x => x.Id == l.Iid), 0.8)) stone = l;
            }
            if (stone is not null) break;
        }
        Check(stone is not null, "a lifestone is shown to the player");
        if (stone is null) return 1;
        c.Drain();
        c.Script(Wire.UseRequest, Wire.UseObject(stone.Iid, id.id));
        Check(c.WaitFor(() => Wire.Chats(c.Inbox).Any(t => t.StartsWith("You are now bound to this lifestone.")), 3), "the character binds to the lifestone");

        c.SendPosition(StartCell, StartX, StartY, StartZ);
        c.Collect(0.5); c.Drain();
        c.Script(Wire.UseSkillRequest, Wire.UseSkill(3, RecallSkill, id.id));
        Check(c.WaitFor(() => Wire.PositionsOf(c.Inbox, id.id).Any(p => p.Cell == stone.Cell), 4), "Lifestone Recall returns it to the lifestone, which starts the recharge");
        c.Collect(0.4); c.Drain();
        c.LeaveWorld();
        Check(c.WaitFor(() => c.Has(0x10027), 3), "the character leaves the world");
        c.Collect(0.5);
        var saved = Saved(dataPath);
        Check(saved.TryGetProperty("Binding", out var savedBinding) && savedBinding.ValueKind == JsonValueKind.Object,
            "the binding is in the saved file");
        Check(saved.TryGetProperty("SkillCooldowns", out var savedCooldowns) && savedCooldowns.TryGetProperty(RecallSkill.ToString(), out _),
            "the recharge is in the saved file");
        c.Logoff();
        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        return failures;
    }

    public static int Resume(int port, string worldPath, string dataPath, string gameDirectory)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        void Note(string what) => Console.WriteLine($"      {what}");

        var (skills, _) = SkillsScenario.Load(worldPath, gameDirectory);
        var recall = skills[RecallSkill];
        var before = Saved(dataPath);
        var hasBinding = before.TryGetProperty("Binding", out var binding) && binding.ValueKind == JsonValueKind.Object;
        Check(hasBinding, "the saved character has a binding");
        var hasRecharge = before.TryGetProperty("SkillCooldowns", out var cooldowns) && cooldowns.TryGetProperty(RecallSkill.ToString(), out _);
        Check(hasRecharge, "the saved character has a recall recharge");
        if (!hasBinding || !hasRecharge) return 1;
        var cell = binding.GetProperty("Cell").GetUInt32(); var x = binding.GetProperty("X").GetSingle();
        var y = binding.GetProperty("Y").GetSingle(); var z = binding.GetProperty("Z").GetSingle();
        var readyAt = cooldowns.GetProperty(RecallSkill.ToString()).GetDateTimeOffset();

        using var c = new ReplayClient(port);
        var error = c.Connect();
        Check(error is null, "login and the character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return 1;
        var me = c.Characters.FirstOrDefault(ch => ch.name == Name);
        Check(me is not null, "the character is listed after the restart");
        if (me is null) return 1;
        Check(c.EnterWorld(me.id), "it enters the world");
        c.SceneRenderingComplete(); c.Collect(1.0);
        c.SendPosition(StartCell, StartX, StartY, StartZ);
        c.Collect(0.5); c.Drain();

        var remaining = (readyAt - DateTimeOffset.UtcNow).TotalSeconds;
        Note($"recharge left after the restart: {remaining:0.#} s of {recall.Reset:0.#} s");
        if (remaining > 3)
        {
            c.Script(Wire.UseSkillRequest, Wire.UseSkill(4, RecallSkill, me.id.id));
            Check(c.WaitFor(() => Wire.Chats(c.Inbox).Any(t => t.StartsWith("This skill is still recharging. Try again in")), 3),
                "the recharge is still counting after the server restarted");
            c.Collect(0.3);
            Check(!Wire.PositionsOf(c.Inbox, me.id.id).Any(), "the refused recall moves nobody");
            c.Collect(Math.Max(0, (readyAt - DateTimeOffset.UtcNow).TotalSeconds + 1.5));
        }
        else Note("the recharge ran out before the check; only the recall itself is tested");

        c.Drain();
        c.Script(Wire.UseSkillRequest, Wire.UseSkill(5, RecallSkill, me.id.id));
        Check(c.WaitFor(() => Wire.PositionsOf(c.Inbox, me.id.id).Any(), 4), "once recharged, Lifestone Recall works");
        var at = Wire.PositionsOf(c.Inbox, me.id.id).LastOrDefault();
        Check(at.Cell == cell && Math.Abs(at.X - x) < 0.001f && Math.Abs(at.Y - y) < 0.001f && Math.Abs(at.Z - z) < 0.001f,
            "it returns to the lifestone bound before the restart");
        c.Collect(0.4); c.Drain();
        c.LeaveWorld();
        Check(c.WaitFor(() => c.Has(0x10027), 3), "the character leaves the world");
        c.Collect(0.5); c.Drain();
        c.DeleteCharacter(me.id);
        Check(c.WaitFor(() => c.Has((uint)MessageOpcode.Login__CharacterSet), 3), "the character is deleted");
        c.Logoff();
        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        return failures;
    }
}
