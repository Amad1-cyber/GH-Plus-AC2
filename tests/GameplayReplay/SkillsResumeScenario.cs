using System.Globalization;
using System.Text.Json;

namespace GameplayReplay;

/// <summary>Resumes an unfinished respec in a fresh server process and checks the refund and saved state.</summary>
internal static class SkillsResumeScenario
{
    public static int Run(int port, string dataPath)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        using var saved = JsonDocument.Parse(File.ReadAllBytes(dataPath));
        var character = saved.RootElement.EnumerateArray().Single(c => c.GetProperty("Name").GetString() == "Skilla");
        var skill = character.GetProperty("UntrainingSkill").GetUInt32();
        var pending = character.GetProperty("SkillExperience").GetProperty(skill.ToString(CultureInfo.InvariantCulture)).GetUInt64();
        var total = character.GetProperty("Experience").GetUInt64();
        var available = character.GetProperty("AvailableExperience").GetUInt64();
        var credits = character.GetProperty("SkillCredits").GetUInt32();
        var ranks = character.GetProperty("Skills").EnumerateObject()
            .ToDictionary(p => uint.Parse(p.Name, CultureInfo.InvariantCulture), p => p.Value.GetUInt32());
        Check(skill != 0 && pending is > 0 and < uint.MaxValue, "the saved character has an unfinished respec");
        if (skill == 0 || pending is 0 or >= uint.MaxValue) return 1;

        using var client = new ReplayClient(port);
        var error = client.Connect();
        Check(error is null, "login to a freshly restarted server" + (error is null ? "" : $": {error}"));
        if (error is not null) return 1;
        var identity = client.Characters.Single(c => c.name == "Skilla");
        Check(client.EnterWorld(identity.id), "the saved character enters after restart");
        client.SceneRenderingComplete();
        client.Collect(1.5);
        var entry = client.Drain();
        var book = Wire.SkillBooks(entry).Last();
        Check(book.WellFormed && book.UntrainingSkill == skill && book.UntrainingXp == pending && book.Credits == credits &&
              book.Ranks.OrderBy(p => p.Key).SequenceEqual(ranks.OrderBy(p => p.Key)),
            "restart preserves the respec countdown, all skill ranks and credits");
        // On world entry XP is part of PlayerDesc, rather than the later 0x100D4 delta messages.
        var description = entry.Single(p => p.Length >= 32 && BitConverter.ToUInt32(p, 0) == 0x10068);
        var xpOffset = description.Length - 28;
        Check(BitConverter.ToUInt32(description, xpOffset) == 2 &&
              BitConverter.ToUInt32(description, xpOffset + 4) == 0x12C && BitConverter.ToUInt64(description, xpOffset + 8) == total &&
              BitConverter.ToUInt32(description, xpOffset + 16) == 0x12D && BitConverter.ToUInt64(description, xpOffset + 20) == available,
            "restart preserves total and available experience");

        // The skill in this fixture costs one credit (selected from installed definitions by SkillsScenario).
        const uint surplus = 25;
        client.Script(Wire.SayRequest, Wire.Text($"@xp {pending + surplus}"));
        Check(client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.Contains("is untrained")), 3),
            "earning the remaining experience completes the saved respec");
        client.Collect(0.3);
        var finished = client.Drain();
        book = Wire.SkillBooks(finished).Last();
        Check(book.WellFormed && book.UntrainingSkill == 0 && book.UntrainingXp == 0 &&
              !book.Ranks.ContainsKey(skill) && book.Credits == credits + 1,
            "completion removes the skill and returns its credit exactly once");
        var values = Wire.ExperienceValues(finished).ToList();
        Check(values.Any(v => v.Key == 0x12C && v.Value == total + surplus) &&
              values.Any(v => v.Key == 0x12D && v.Value == available + pending + surplus),
            "the refund becomes spendable; only surplus experience advances the character");
        client.LeaveWorld();
        Check(client.WaitFor(() => client.Has(0x10027), 3), "leaving after respec is confirmed");
        using var after = JsonDocument.Parse(File.ReadAllBytes(dataPath));
        var kept = after.RootElement.EnumerateArray().Single(c => c.GetProperty("Name").GetString() == "Skilla");
        Check(kept.GetProperty("UntrainingSkill").GetUInt32() == 0 &&
              !kept.GetProperty("Skills").TryGetProperty(skill.ToString(CultureInfo.InvariantCulture), out _) &&
              kept.GetProperty("AvailableExperience").GetUInt64() == available + pending + surplus,
            "completed respec and refunded experience are saved");
        // Its slot back for the later phases (an account holds five characters, and a full run reaches the chat phase's four talkers
        // with Skilla and Sprinter still saved: 1.0.1's first uninterrupted run stopped there on "NoMoreSlots").
        client.DeleteCharacter(identity.id); client.Collect(0.5);
        client.Logoff();
        Console.WriteLine(failures == 0 ? "ALL SKILL RESTART CHECKS PASSED" : $"{failures} SKILL RESTART CHECK(S) FAILED");
        return failures == 0 ? 0 : 1;
    }
}
