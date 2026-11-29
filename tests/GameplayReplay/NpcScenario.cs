using AC2RE.Definitions;

namespace GameplayReplay;

/// <summary>The new NPCs through an actual connection: scene creation, dressed models, examine, use and the finder.</summary>
internal static class NpcScenario
{
    private sealed record Npc(ulong Id, string Name, uint Visual, uint Cell, float X, float Y, float Z, bool Dressed);
    private static IEnumerable<Npc> Created(IEnumerable<byte[]> messages)
    {
        foreach (var m in messages.Where(m => m.Length > 88 && BitConverter.ToUInt32(m) == Wire.CreateObject))
        {
            Npc? npc = null;
            try
            {
                using var r = new AC2Reader(new MemoryStream(m, 4, m.Length - 4));
                var id = r.ReadUInt64();
                var visual = new VisualDesc(r);
                if (r.ReadUInt32() != 0x8080) continue;
                r.ReadUInt16(); r.ReadUInt16(); r.ReadUInt32();
                var cell = r.ReadUInt32(); var x = r.ReadSingle(); var y = r.ReadSingle(); var z = r.ReadSingle();
                for (var i = 0; i < 4; i++) r.ReadSingle();
                r.ReadUInt64();
                if (r.ReadUInt32() != 0x02000086 || r.ReadUInt32() != 0x4700083B || r.ReadUInt32() != 2) continue;
                var name = new AC2RE.Definitions.StringInfo(r).literalValue;
                if (name is not null) npc = new(id, name, visual.parentDid.id, cell, x, y, z, BitConverter.ToUInt32(m, 12) == 0x122);
            }
            catch (Exception) { }
            if (npc is not null) yield return npc;
        }
    }

    internal static int Run(int port, string gameDirectory)
    {
        var failures = 0;
        void Check(bool ok, string text) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {text}"); if (!ok) failures++; }
        using var portal = new DatReader(Path.Combine(gameDirectory, "portal.dat"));
        using var client = new ReplayClient(port);
        var error = client.Connect();
        Check(error is null, "NPC replay logs in and receives the character list");
        if (error is not null) return failures + 1;
        var id = client.CreateCharacter("Visitor");
        Check(id.id != 0 && client.EnterWorld(id), "a new visitor enters the world at Arwic");
        if (id.id == 0) return failures + 1;
        client.SceneRenderingComplete(); client.Collect(1);
        var npcs = Created(client.Inbox).DistinctBy(n => n.Id).ToArray();
        Check(npcs.Length >= 5, $"the arrival scene shows reconstructed NPCs at the gathering area ({npcs.Length})");
        Check(npcs.Length > 0 && npcs.All(n => portal.contains(new DataId(n.Visual))), "every shown reconstructed NPC uses an installed model");
        var target = npcs.FirstOrDefault(n => n.Dressed && n.Name != "My First NPC");
        Check(target is not null, "at least one missing humanoid NPC is shown with its dressed body");
        if (target is not null)
        {
            var records = Wire.AvatarRecords(client.Inbox, target.Id);
            Check(records is not null && records.Values.Any(keys => keys.TryGetValue(0x10, out var worn) && worn == 1),
                "the NPC's body includes worn clothing appearance records");
            client.Drain(); client.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(target.Id));
            client.WaitFor(() => Wire.ExamineProfiles(client.Inbox).Any(), 3);
            var examine = Wire.ExamineProfiles(client.Inbox).FirstOrDefault();
            Check(examine.WellFormed && examine.Texts.Contains(target.Name), "examining the reconstructed NPC shows its actual name");
            client.Drain(); client.SendPosition(target.Cell, target.X + 2, target.Y, target.Z);
            client.Collect(0.4); client.Drain();
            client.Script(Wire.UseRequest, Wire.UseObject(target.Id, id.id));
            client.WaitFor(() => Wire.Chats(client.Inbox).Any(), 3);
            var chats = Wire.Chats(client.Inbox).ToArray();
            Check(chats.Any(t => t.Contains(target.Name) || t.Contains("Information only")), "using the NPC answers with its greeting or recovered information");
            // Since 0.4.20 the reference catalog's hunt givers and vendors work (the npc-life scenario checks them); a
            // reconstructed NPC is never left saying its services are unavailable.
            Check(!chats.Any(t => t.Contains("not available") || t.Contains("not yet recovered")),
                "a reconstructed NPC never answers that its services are unavailable");
        }
        void Say(string text) => client.Script(Wire.SayRequest, Wire.Text(text));
        client.Drain(); Say("@npcs");
        // Wait for the answer itself: a nearby NPC may greet first.
        client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.Contains("m away") || t.StartsWith("No NPCs are nearby")), 3);
        Check(Wire.Chats(client.Inbox).Any(t => t.Contains("m away")), "ordinary @npcs lists nearby NPCs with distances");
        client.Drain(); Say("@npcs Cedar");
        Check(client.WaitFor(() => Wire.Chats(client.Inbox).Any(t => t.StartsWith("Cedar:")), 3), "@npcs NAME finds an archived NPC that had no recovered entity");
        client.Drain(); Say("@npcs NPCThatDoesNotExist");
        Check(client.WaitFor(() => Wire.Chats(client.Inbox).Contains("No NPC matches \"NPCThatDoesNotExist\"."), 3), "an unknown NPC search returns a clear answer");
        client.LeaveWorld();
        Check(client.WaitFor(() => client.Has(0x10027), 5), "the visitor leaves the world cleanly");
        client.Collect(0.5); client.Drain(); client.DeleteCharacter(id);
        Check(client.WaitFor(() => client.Has((uint)MessageOpcode.Login__CharacterSet), 3), "the replay removes its scratch character");
        client.Logoff();
        Console.WriteLine(failures == 0 ? "ALL NPC REPLAY CHECKS PASSED" : $"{failures} FAILED");
        return failures;
    }
}
