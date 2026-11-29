using System.Text;
using AC2RE.Definitions;

namespace MODAC2.Server;

internal sealed partial class GameServer
{
    private void QueryAllegiance(Connection client, byte[] arguments)
    {
        if (arguments.Length != 12 || BitConverter.ToUInt32(arguments) != 2)
        { client.Send(Script2002.Chat("The allegiance request could not be read.")); return; }
        var target = BitConverter.ToUInt64(arguments, 4);
        if (target != 0 && target != client.Playing!.Id && !_clients.Values.Any(c =>
                c.Playing?.Id == target && c.SceneReady && client.Visible.Contains(target)))
        { client.Send(Script2002.Chat("That character is not available.")); return; }
        // No character can join an allegiance yet. Only report the verified constructor-default, unaffiliated state.
        client.Send(Social2002.Unaffiliated());
    }

    private void CreateFellowship(Connection client, byte[] arguments)
    {
        if (!Social2002.TryReadCreate(arguments, out var name, out var social))
        { client.Send(Script2002.Chat("Use a fellowship name of 1 to 32 letters, digits, spaces, apostrophes or hyphens.")); return; }
        if (client.Fellowship is { } existing)
        {
            client.Send(Social2002.Fellowship(existing));
            client.Send(Script2002.Chat("You already belong to a fellowship."));
            return;
        }
        if (_clients.Values.Any(c => c.FellowshipName?.Equals(name, StringComparison.OrdinalIgnoreCase) == true))
        { client.Send(Script2002.Chat("That fellowship name is already in use.")); return; }
        var character = client.Playing!;
        var group = new FellowshipGroup { Name = name, Social = social, Leader = character.Id };
        group.Members.Add(client);
        group.JoinedAt[character.Id] = WireTime;
        client.Fellowship = group;
        SendFellowship(group);
        client.Send(Script2002.Chat($"You created {name}. Invite others with @invite NAME; experience from kills is shared with fellows nearby.", 8));
        Log.Info($"{character.Name} created fellowship '{name}' (social: {social}).");
    }

    /// <summary>The game's leave request (and logging out): this player leaves; the last one out ends the fellowship.</summary>
    private void LeaveFellowship(Connection client)
    {
        if (client.Fellowship is null) { client.Send(Script2002.Call(0x820C0028, [])); return; }
        RemoveFromFellowship(client);
    }
}

/// <summary>
/// 6330 social layouts recovered from portal.dat 0x56000005. These intentionally do not use the longer later-client
/// AllegianceProfile/Fellowship/FellowVitals classes. See CLIENT-NOTES-2002.md for the constructors and adapter methods.
/// </summary>
internal static class Social2002
{
    internal static RawMessage Unaffiliated() => Script2002.Call(0x8203002E, Script2002.Build(w => Script2002.Graph(w,
        Script2002.Object(0x1B5, Script2002.Ref(Script2002.Null), Script2002.Ref(Script2002.Null),
            Script2002.Ref(Script2002.Null), Script2002.Ref(Script2002.Null), Script2002.Int(0)))));

    private static Script2002.Heap NativeText(uint type, Action<AC2Writer> write)
    {
        var bytes = Script2002.Build(write);
        if (bytes.Length % 4 != 0) throw new InvalidDataException("Unaligned social text.");
        return Script2002.Native(type, Enumerable.Range(0, bytes.Length / 4).Select(i => BitConverter.ToUInt32(bytes, i * 4)).ToArray());
    }

    /// <summary>
    /// The fellowship as the 2002 panel reads it: the Fellowship object, its LRHash of members (character identity → the
    /// member's Fellow object), then for each member its Fellow, FellowVitals and name, then the fellowship's name. With one
    /// member this is exactly the layout the replay pins down (six objects).
    /// </summary>
    internal static RawMessage Fellowship(FellowshipGroup group)
    {
        var members = group.Members.Where(m => m.Playing is not null).Select(m => m.Playing!).ToList();
        var nameRef = (uint)(3 + 3 * members.Count);
        var hash = new List<uint> { 0x02000000u | (uint)members.Count };
        for (var i = 0; i < members.Count; i++) { hash.Add((uint)members[i].Id); hash.Add((uint)(members[i].Id >> 32)); hash.Add((uint)(3 + 3 * i)); }
        var objects = new List<Script2002.Heap>
        {
            // Fellowship: flags, chat-room id, LRHash members, leader identity (two words), WPString name.
            Script2002.Object(0x1F0, Script2002.Int(group.Social ? 1u : 0u), Script2002.Int(0), Script2002.Ref(2),
                ((uint)group.Leader, 0x82), ((uint)(group.Leader >> 32), 0xCD), Script2002.Ref(nameRef)),
            Script2002.Native(0x40, hash.ToArray())
        };
        for (var i = 0; i < members.Count; i++)
        {
            var c = members[i];
            var joined = BitConverter.DoubleToUInt64Bits(group.JoinedAt.GetValueOrDefault(c.Id));
            var at = (uint)(3 + 3 * i);
            // Fellow: join time (double), level, vitals, StringInfo name.
            objects.Add(Script2002.Object(0x1EE, ((uint)joined, 0xC3), ((uint)(joined >> 32), 0xCD), Script2002.Int(c.Level),
                Script2002.Ref(at + 1), Script2002.Ref(at + 2)));
            // 6330 FellowVitals: health, maximum health, vigor, maximum vigor (no cell or PvP damage fields).
            objects.Add(Script2002.Object(0x1EF, Script2002.Int(c.Health), Script2002.Int(c.HealthCap), Script2002.Int(c.Vigor), Script2002.Int(c.VigorCap)));
            objects.Add(NativeText(0x6A, data => new StringInfo(c.Name).write(data)));
        }
        objects.Add(NativeText(0x76, data => data.Write(group.Name, Encoding.Unicode)));
        return Script2002.Call(0x820C002B, Script2002.Build(w => Script2002.Graph(w, objects.ToArray())));
    }

    internal static bool TryReadCreate(byte[] arguments, out string name, out bool social)
    {
        name = ""; social = false;
        if (arguments.Length is < 40 or > 104 || arguments.Length % 4 != 0) return false;
        uint W(int i) => BitConverter.ToUInt32(arguments, i * 4);
        if (W(0) != 1 || W(1) > 1 || W(2) != 5 || W(3) != 1 || W(4) is 0 or uint.MaxValue ||
            W(5) != 0x44000100 || W(6) != 0 || W(7) != 0xFFFF0076) return false;
        var length = BitConverter.ToUInt16(arguments, 32);
        if (length is 0 or > 32) return false;
        var after = (34 + length * 2 + 3) & ~3;
        if (after + 4 != arguments.Length || BitConverter.ToUInt32(arguments, after) != 0) return false;
        var text = arguments.AsSpan(34, length * 2).ToArray();
        AC2Crypto.decrypt(text, 0, text.Length);
        name = Encoding.Unicode.GetString(text).Trim();
        if (name.Length == 0 || name.Any(c => !char.IsLetterOrDigit(c) && c is not (' ' or '\'' or '-'))) return false;
        social = W(1) == 1;
        return true;
    }
}
