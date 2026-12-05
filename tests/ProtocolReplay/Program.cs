using System.Net;
using System.Net.Sockets;
using AC2RE.Definitions;

// Replays packets captured from the 2002 client against a running MODAC2 server on 127.0.0.1.
var port = int.Parse(args[0]);
var keep = args.Skip(1).Contains("keep"); // keep the character for a server-restart check
var resume = args.Skip(1).Contains("resume");

// Login packet captured from ac2client.exe 6330 (account "modactest").
var logon = Convert.FromHexString("00000000000001000454EB99000000007800000004005BA1B7E600006C000000010000400100000079E9096B0900EE64C2F34B317BDC47004C000000010200000168000000A400008B8B12275806343EFA3CDD5E69AEEA1B9633472E9EA2EF4E53F36AEDDE558ED2D6004E0D9C52D3B92330DC036CE55A38F1B76358CB58BA0D75E993689C334F0C00000000");
var interrogationReply = Convert.FromHexString("38000100010000800300000000000000010000004C0A0000F1FFFFFF0AFCFFFFC3F5FFFF010000000100008003000000EA03000016FCFFFF01000000010000000200000056000000AAFFFFFF01000000");
var create = Convert.FromHexString("2A0001000900EE64C2F34B317BDC47000400EC92D3E53B763BEB00000F11004701000040010000000010000002000000040000000C00000201000000FEFF7F3F020000005C8F823F04000000CDCC4C3D08000000000000001000000000000000400000000000803E000100003D0A573F000800000AD7A33D200000000000003F8000000000000000000400000AD7A33C000200000AD7233E");

var socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)) { Client = { ReceiveTimeout = 300 } };
var logonEnd = new IPEndPoint(IPAddress.Loopback, port);
var gameEnd = new IPEndPoint(IPAddress.Loopback, port + 1);
ushort netId = 0;
uint seq = 0, blobSeq = 0;
uint serverAck = 1;
var serverAhead = new HashSet<uint>();
var seenBlobs = new HashSet<ulong>();
var sentPackets = new Dictionary<uint, byte[]>();
var failures = 0;
var partial = new Dictionary<NetBlobId, NetBlob>();
var inbox = new List<byte[]>();
OrderingType? exitOrdering = null;

void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }

NetPacket? Receive()
{
    try
    {
        IPEndPoint? from = null;
        var bytes = socket.Receive(ref from);
        using var r = new AC2Reader(new MemoryStream(bytes));
        return new NetPacket(r);
    }
    catch (SocketException) { return null; }
}

void Send(NetPacket.Flag flags, byte[] body)
{
    var ms = new MemoryStream();
    using var w = new BinaryWriter(ms);
    w.Write(++seq); w.Write((uint)flags); w.Write(0u); w.Write(netId); w.Write((ushort)0); w.Write((ushort)body.Length); w.Write((ushort)1);
    w.Write(body);
    var bytes = ms.ToArray(); sentPackets[seq] = bytes;
    socket.Send(bytes, bytes.Length, gameEnd);
}

void SendMessage(byte[] payload, NetQueue queue)
{
    var blob = new NetBlob { blobId = new(NetBlobId.Flag.NONE, OrderingType.UNORDERED, 0, blobSeq++), queueId = queue, payload = payload };
    blob.fragmentize();
    foreach (var frag in blob.frags.Values)
    {
        var ms = new MemoryStream();
        using (var w = new AC2Writer(ms)) { frag.writeHeader(w); frag.writePayload(w); }
        Send(NetPacket.Flag.FRAGMENTS, ms.ToArray());
    }
}

void Collect(double seconds)
{
    var until = DateTime.UtcNow.AddSeconds(seconds);
    while (DateTime.UtcNow < until)
    {
        var p = Receive();
        if (p is null) continue;
        if (p.nacksHeader is { } missing)
            foreach (var number in missing)
                if (sentPackets.TryGetValue(number, out var again)) socket.Send(again, again.Length, gameEnd);
        if (p.flags.HasFlag(NetPacket.Flag.PAK))
            foreach (var number in sentPackets.Keys.Where(n => n <= p.ackHeader).ToArray()) sentPackets.Remove(number);
        if (p.flags.HasFlag(NetPacket.Flag.ENCRYPTED_CHECKSUM))
        {
            if (p.seq > serverAck) serverAhead.Add(p.seq);
            while (serverAhead.Remove(serverAck + 1)) serverAck++;
            Send(NetPacket.Flag.PAK, BitConverter.GetBytes(serverAck));
        }
        foreach (var frag in p.frags)
        {
            if (seenBlobs.Contains(frag.blobId.id)) continue;
            if (frag.fragCount == 1)
            {
                var payload = new NetBlob(frag).payload;
                if (BitConverter.ToUInt32(payload, 0) == 0x10027) exitOrdering = frag.blobId.orderingType;
                inbox.Add(payload); seenBlobs.Add(frag.blobId.id); continue;
            }
            if (partial.TryGetValue(frag.blobId, out var b)) b.addFragment(frag); else partial[frag.blobId] = b = new NetBlob(frag);
            if (b.payload is not null) { inbox.Add(b.payload); seenBlobs.Add(frag.blobId.id); partial.Remove(frag.blobId); }
        }
    }
}

bool Has(MessageOpcode op) => inbox.Any(p => BitConverter.ToUInt32(p, 0) == (uint)op);

bool WaitUntil(Func<bool> ready, double seconds = 6)
{
    for (var until = DateTime.UtcNow.AddSeconds(seconds); !ready() && DateTime.UtcNow < until;) Collect(0.1);
    return ready();
}

byte[]? Take(MessageOpcode op)
{
    var m = inbox.FirstOrDefault(p => BitConverter.ToUInt32(p, 0) == (uint)op);
    if (m is not null) inbox.Remove(m);
    return m;
}

AC2Reader Body(byte[] payload) { var r = new AC2Reader(new MemoryStream(payload)); r.ReadUInt32(); return r; }

// 2002 layout: the name is one byte per letter.
CharacterIdentity Identity2002(AC2Reader r) => new() { id = r.ReadInstanceId(), name = r.ReadString(), secondsGreyedOut = r.ReadUInt32(), visualDesc = new VisualDesc(r) };
List<CharacterIdentity> List2002(byte[] payload) { var r = Body(payload); var list = r.ReadList(() => Identity2002(r)); r.ReadUInt32(); r.ReadUInt32(); r.ReadUInt32(); var account = r.ReadString(); if (account != "modactest" || r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException("character list layout"); return list; }

socket.Send(logon, logon.Length, logonEnd);
// The server binds its ports before it places the world's content, and answers once that is done; the login waits in the bound
// socket meanwhile, so it is not sent again.
var connect = Receive();
for (var until = DateTime.UtcNow.AddSeconds(15); connect is null && DateTime.UtcNow < until;) connect = Receive();
Check(connect?.connectHeader is not null, "login is answered with a connect header");
if (connect?.connectHeader is null) return 1;
netId = (ushort)connect.connectHeader.netId;
Send(NetPacket.Flag.CONNECT_ACK, BitConverter.GetBytes(connect.connectHeader.connectionAckCookie));
WaitUntil(() => Has(MessageOpcode.CLIDAT_INTERROGATION_EVENT));
Check(Take(MessageOpcode.CLIDAT_INTERROGATION_EVENT) is not null, "server asks for the data versions");

SendMessage(interrogationReply, NetQueue.DATABASE);
WaitUntil(() => Has(MessageOpcode.CLIDAT_END_DDD_EVENT) && Has(MessageOpcode.Login__CharacterSet));
Check(Take(MessageOpcode.CLIDAT_END_DDD_EVENT) is not null, "server ends the data check");
var set = Take(MessageOpcode.Login__CharacterSet);
Check(set is not null, "server sends a character list");
var listed = set is null ? [] : List2002(set);
Console.WriteLine($"      list holds {listed.Count} character(s)");

InstanceId id = default;
if (resume)
{
    id = listed.Single(c => c.name == "Muda").id;
    Check(id.id != 0, "the saved character survives a server restart");
}
else
{
SendMessage(create, NetQueue.LOGON);
WaitUntil(() => Has(MessageOpcode.Login__CharGenVerification));
var verify = Take(MessageOpcode.Login__CharGenVerification);
Check(verify is not null, "create is answered");
if (verify is not null)
{
    var vr = Body(verify); var reply = (response: (CharGenResponse)vr.ReadUInt32(), characterIdentity: Identity2002(vr));
    id = reply.characterIdentity.id;
    Check(reply.response == CharGenResponse.Ok && reply.characterIdentity.name == "Muda", $"character created: {reply.response} '{reply.characterIdentity.name}' id 0x{id.id:X16}");
    Check(reply.characterIdentity.visualDesc.parentDid.id == 0x1F000023, "appearance record is the human male one");
}
}

SendMessage(create, NetQueue.LOGON);
WaitUntil(() => Has(MessageOpcode.Login__CharGenVerification));
var duplicate = Take(MessageOpcode.Login__CharGenVerification);
Check(duplicate is not null && (CharGenResponse)BitConverter.ToUInt32(duplicate, 4) == CharGenResponse.NameInUse, "a second character with the same name is refused");

if (id.id != 0)
{
    byte[] EnterRequest() { var m = new MemoryStream(); using (var w = new AC2Writer(m)) { w.WriteEnum(MessageOpcode.CHARACTER_ENTER_GAME_EVENT); w.Write(id); w.Write("modactest"); } return m.ToArray(); }
    byte[] Words(params uint[] values) => values.SelectMany(BitConverter.GetBytes).ToArray();

    SendMessage(EnterRequest(), NetQueue.LOGON);
    WaitUntil(() => Has((MessageOpcode)0x10060) && Has((MessageOpcode)0x10058) && Has((MessageOpcode)0x10068));
    var created = Take((MessageOpcode)0x10060);
    var obj = Take((MessageOpcode)0x10058);
    var desc = Take((MessageOpcode)0x10068);
    Check(created is not null && BitConverter.ToUInt64(created, 4) == id.id && BitConverter.ToUInt32(created, 12) == 1, "CreatePlayer names the character and region 1");
    Check(obj is not null && desc is not null, "CreateObject and PlayerDesc follow");
    ushort avatarInstance = 1;
    if (obj is not null && desc is not null)
    {
        var r = Body(obj);
        var objectId = r.ReadUInt64();
        var visual = new VisualDesc(r);
        var tables = visual.globalAppearanceModifiers.appearanceInfos.Count;
        var physics = r.ReadUInt32(); var instance = r.ReadUInt16(); r.ReadUInt16(); var mode = r.ReadUInt32(); var cell = r.ReadUInt32();
        avatarInstance = instance;
        var pos = new[] { r.ReadSingle(), r.ReadSingle(), r.ReadSingle() };
        if (resume) Check(pos[0] == 140f && pos[1] == 20f && pos[2] == 126f,
                          "the saved position survives a server restart");
        for (var i = 0; i < 4; i++) r.ReadSingle();
        r.ReadUInt64();
        var descriptionAt = (int)r.BaseStream.Position;
        Check(objectId == id.id && visual.parentDid.id == 0x1F000023 && physics == 0x8080 && mode == 0x40000001 && cell == 0x75B90031,
              $"avatar object: {tables} appearance records, instance {instance}, cell 0x{cell:X8} at {pos[0]:F1},{pos[1]:F1},{pos[2]:F1}");
        var description = obj.Skip(descriptionAt).ToArray();
        Check(BitConverter.ToUInt32(description, 0) == 0x02FFA007 && BitConverter.ToUInt32(description, 4) == 0x1AA4 && BitConverter.ToUInt32(description, 8) == 0x4700110F,
              $"description carries the script package and player entity ({description.Length} bytes)");
        Check(BitConverter.ToUInt32(desc, 4) == 0x82F && BitConverter.ToUInt32(desc, 8) == 0x8100110F && desc.AsSpan(12, description.Length).SequenceEqual(description),
              "PlayerDesc starts with the same description");
        var at = 12 + description.Length;
        var numbers = BitConverter.ToInt32(desc, at); at += 4 + numbers * 8;
        var flags = BitConverter.ToInt32(desc, at); at += 4 + flags * 8;
        at += 20;
        var body = BitConverter.ToUInt32(desc, at); at += 4;
        var longs = BitConverter.ToInt32(desc, at); at += 4 + longs * 12;
        Check(body == 0x470000CD && longs == 2 && at == desc.Length, $"PlayerDesc tables add up: {numbers} numbers, {flags} flags, body 0x{body:X8}, length {desc.Length}");
    }

    // Walk to a new spot, report the scene drawn, then return to the selection screen.
    var move = new MemoryStream();
    using (var w = new BinaryWriter(move)) { w.Write(0x1008Eu); w.Write(1.0); w.Write(0x75B90031u); w.Write(140f); w.Write(20f); w.Write(126f); w.Write(0x40000000u); w.Write(0u); w.Write(avatarInstance); w.Write((ushort)0); w.Write(0u); }
    SendMessage(move.ToArray(), NetQueue.EVENT);
    SendMessage(Words(0x100D1), NetQueue.EVENT);
    SendMessage(Words(0x10027, (uint)id.id, (uint)(id.id >> 32)), NetQueue.LOGON);
    for (var attempt = 0; attempt < 12 && !inbox.Any(p => BitConverter.ToUInt32(p, 0) == 0x10027); attempt++) Collect(.5);
    Check(Take((MessageOpcode)0x10027) is not null && exitOrdering == OrderingType.UNORDERED,
          $"leaving the world is confirmed independently of the departing character's message stream ({exitOrdering})");
    var back = Take(MessageOpcode.Login__CharacterSet);
    Check(back is not null && List2002(back).Count == 1, "the character list returns");

    SendMessage(EnterRequest(), NetQueue.LOGON);
    WaitUntil(() => inbox.Any(p => p.Length >= 12 && BitConverter.ToUInt32(p, 0) == 0x10058 && BitConverter.ToUInt64(p, 4) == id.id) && Has((MessageOpcode)0x10068));
    var again = inbox.FirstOrDefault(p => p.Length >= 12 && BitConverter.ToUInt32(p, 0) == 0x10058 && BitConverter.ToUInt64(p, 4) == id.id);
    if (again is not null) inbox.Remove(again);
    var savedAt = false;
    if (again is not null) { var r = Body(again); r.ReadUInt64(); new VisualDesc(r); r.ReadUInt32(); r.ReadUInt16(); r.ReadUInt16(); r.ReadUInt32(); r.ReadUInt32(); savedAt = r.ReadSingle() == 140f && r.ReadSingle() == 20f; }
    Check(savedAt, "re-entering starts where the character was left");
    Check(Take((MessageOpcode)0x10068) is not null, "re-entry has its own private player description");
    inbox.Clear();
    SendMessage(Words(0x1008F, (uint)id.id, (uint)(id.id >> 32)), NetQueue.EVENT);
    WaitUntil(() => Has((MessageOpcode)0x10058), 3);
    var retried = Take((MessageOpcode)0x10058);
    Check(retried is not null && again is not null && retried.AsSpan().SequenceEqual(again) && Take((MessageOpcode)0x10068) is null,
          "before the scene is ready the client can recover its missing avatar without restarting login");
    SendMessage(Words(0x10027, (uint)id.id + 1, (uint)(id.id >> 32)), NetQueue.LOGON);
    Collect(.4);
    Check(Take(MessageOpcode.Login__CharacterSet) is null && Take((MessageOpcode)0x10027) is null,
          "an exit for another character cannot interrupt the current character's world entry");
    SendMessage(Words(0x100D1), NetQueue.EVENT);
    WaitUntil(() => Has((MessageOpcode)0x10058), 5);
    Collect(.3);
    Check(inbox.Any(p => BitConverter.ToUInt32(p, 0) == 0x10058), "the re-entered character receives its surroundings after rendering completes");
    uint[] Recipes() => inbox.Where(p => p.Length >= 20 && BitConverter.ToUInt32(p, 0) == 0x10066 &&
        BitConverter.ToUInt32(p, 4) == 0x8206001B).Select(p => BitConverter.ToUInt32(p, 16)).ToArray();
    var firstRecipes = Recipes().Length;
    SendMessage(Words(0x100D1), NetQueue.EVENT);
    Collect(7);
    var recipes = Recipes();
    Check(firstRecipes <= 36 && recipes.Length > 100 && recipes.Length == recipes.Distinct().Count(),
        $"re-entry delivers the Craft tab in batches without re-sending recipes after a second scene completion ({firstRecipes} early, {recipes.Length} total)");
    SendMessage(Words(0x10027, (uint)id.id, (uint)(id.id >> 32)), NetQueue.LOGON);
    for (var attempt = 0; attempt < 12 && !inbox.Any(p => BitConverter.ToUInt32(p, 0) == 0x10027); attempt++) Collect(.5);

    if (!keep)
    {
    var delete = new MemoryStream();
    using (var w = new AC2Writer(delete)) { w.WriteEnum(MessageOpcode.Login__CharacterDeletion); w.Write("modactest"); w.Write(id); }
    inbox.Clear();
    SendMessage(delete.ToArray(), NetQueue.LOGON);
    WaitUntil(() => Has(MessageOpcode.Login__CharacterSet));
    var after = Take(MessageOpcode.Login__CharacterSet);
    Check(after is not null && List2002(after).Count == 0, "deleting removes the character");
    }
}
Send(NetPacket.Flag.LOGOFF, []);
Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
return failures;
