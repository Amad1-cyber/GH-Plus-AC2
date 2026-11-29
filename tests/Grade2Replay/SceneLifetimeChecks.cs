using AC2RE.Definitions;
using MODAC2.Server;

internal static class SceneLifetimeChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var actor = new WorldActor { Id = 0x8140000000000001, Entity = 0x470008BF, Visual = 0x1F000023,
            At = new Placement(0x75B90031, 131, 13, 126, 0), Name = "Recall witness" };
        byte[] Create()
        {
            using var stream = new MemoryStream(); using var w = new AC2Writer(stream);
            var message = actor.Create(); w.WriteEnum(message.opcode); message.write(w); return stream.ToArray();
        }
        ushort Instance(byte[] packet)
        {
            using var r = new AC2Reader(new MemoryStream(packet));
            r.ReadUInt32(); r.ReadUInt64(); new VisualDesc(r); r.ReadUInt32(); return r.ReadUInt16();
        }
        byte[] Update(uint opcode, ushort stamp = 1) => Script2002.Build(w =>
        { w.Write(opcode); w.Write(actor.Id); w.Write(stamp); w.Write((ushort)0); });
        var returning = new SceneLifetimes(); var staying = new SceneLifetimes();
        returning.Track(actor.Id); staying.Track(actor.Id);
        check(Instance(returning.Rewrite(Create())) == 1 && Instance(staying.Rewrite(Create())) == 1,
            "both viewers initially see the actor's real lifetime");
        returning.Rewrite(Update(0x100C2));
        check(Instance(returning.Rewrite(Create())) == 2,
            "an actor returning after recall receives a lifetime newer than its destroyed object");
        check(BitConverter.ToUInt16(returning.Rewrite(Update(0x10086)), 12) == 2 &&
            BitConverter.ToUInt16(staying.Rewrite(Update(0x10086)), 12) == 1,
            "subsequent physics follows each viewer's lifetime without breaking other players");
        returning.Rewrite(Update(0x100C2));
        check(returning.Rewrite(Update(0x10082)).Length == 0,
            "late visual updates cannot address an object after its scene was destroyed");
        actor.Instance = 2;
        check(Instance(returning.Rewrite(Create())) == 3 && returning.Rewrite(Update(0x10086)).Length == 0,
            "a real respawn advances the returned lifetime again and discards the previous life's updates");
    }
}
