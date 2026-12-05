using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using AC2RE.Definitions;

namespace GameplayReplay;

/// <summary>
/// One simulated 2002 client on loopback. Login and character-create packets were captured from
/// ac2client.exe 6330 (account "modactest"); everything after that is built here.
/// </summary>
internal sealed class ReplayClient : IDisposable
{
    /// <summary>
    /// The account the captured login names: "modactest", or another nine-letter name given in REPLAY_ACCOUNT (the live
    /// online test uses a neutral one, because what it sends crosses Cloudflare).
    /// </summary>
    public static string Account { get; } = Environment.GetEnvironmentVariable("REPLAY_ACCOUNT") is { Length: 9 } chosen ? chosen : "modactest";
    private static readonly byte[] LogonPacket = WithAccount(Convert.FromHexString("00000000000001000454EB99000000007800000004005BA1B7E600006C000000010000400100000079E9096B0900EE64C2F34B317BDC47004C000000010200000168000000A400008B8B12275806343EFA3CDD5E69AEEA1B9633472E9EA2EF4E53F36AEDDE558ED2D6004E0D9C52D3B92330DC036CE55A38F1B76358CB58BA0D75E993689C334F0C00000000"), 44);
    private static readonly byte[] InterrogationReply = Convert.FromHexString("38000100010000800300000000000000010000004C0A0000F1FFFFFF0AFCFFFFC3F5FFFF010000000100008003000000EA03000016FCFFFF01000000010000000200000056000000AAFFFFFF01000000");
    private static readonly byte[] CreatePacket = WithAccount(Convert.FromHexString("2A0001000900EE64C2F34B317BDC47000400EC92D3E53B763BEB00000F11004701000040010000000010000002000000040000000C00000201000000FEFF7F3F020000005C8F823F04000000CDCC4C3D08000000000000001000000000000000400000000000803E000100003D0A573F000800000AD7A33D200000000000003F8000000000000000000400000AD7A33C000200000AD7233E"), 4);

    /// <summary>
    /// Puts <see cref="Account"/> into a captured packet whose account name (two-byte length 9, then the game's string cipher:
    /// nibbles swapped, then a key XOR over the name's own bytes) starts at <paramref name="at"/>. The captured name must read
    /// "modactest", which proves the cipher is applied the way the game applies it.
    /// </summary>
    private static byte[] WithAccount(byte[] packet, int at)
    {
        var captured = packet[(at + 2)..(at + 11)];
        AC2Crypto.decrypt(captured, 0, captured.Length);
        if (BitConverter.ToUInt16(packet, at) != 9 || System.Text.Encoding.ASCII.GetString(captured) != "modactest")
            throw new InvalidDataException("the captured packet's account name is not where it was");
        if (Account == "modactest") return packet;
        var name = System.Text.Encoding.ASCII.GetBytes(Account);
        AC2Crypto.encrypt(name, 0, name.Length);
        name.CopyTo(packet, at + 2);
        return packet;
    }

    private readonly UdpClient _socket;
    private readonly IPEndPoint _logonEnd, _gameEnd;
    private readonly Dictionary<NetBlobId, NetBlob> _partial = new();
    private ushort _netId;
    private uint _seq, _blobSeq;
    private uint _serverAck = 1;
    private readonly HashSet<uint> _serverAhead = new();
    private readonly HashSet<ulong> _seenBlobs = new();
    private readonly Dictionary<uint, byte[]> _sentPackets = new();
    public bool DropNextMessageDatagram { get; set; }

    /// <summary>Messages received and not yet consumed.</summary>
    public List<byte[]> Inbox { get; } = new();
    /// <summary>Every message received, in order, whether or not it was consumed.</summary>
    public List<byte[]> Transcript { get; } = new();
    public InstanceId CharacterId { get; private set; }
    public ushort AvatarInstance { get; private set; } = 1;
    public ushort TeleportStamp { get; private set; }
    public ushort ForceStamp { get; private set; }
    public List<CharacterIdentity> Characters { get; private set; } = new();
    public bool Disconnected { get; private set; }
    /// <summary>The last server time a packet carried (its time sync), and when it arrived: the game draws day and night from it.</summary>
    public (double Time, DateTime At)? ServerTime { get; private set; }

    public ReplayClient(int port)
    {
        _socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)) { Client = { ReceiveTimeout = 100 } };
        _logonEnd = new IPEndPoint(IPAddress.Loopback, port);
        _gameEnd = new IPEndPoint(IPAddress.Loopback, port + 1);
    }

    public void Dispose() => _socket.Dispose();

    // ---- framing -------------------------------------------------------------------------------

    private NetPacket? Receive()
    {
        try
        {
            IPEndPoint? from = null;
            var bytes = _socket.Receive(ref from);
            using var r = new AC2Reader(new MemoryStream(bytes));
            return new NetPacket(r);
        }
        catch (SocketException) { return null; }
    }

    private void SendPacket(NetPacket.Flag flags, byte[] body)
    {
        var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(++_seq); w.Write((uint)flags); w.Write(0u); w.Write(_netId); w.Write((ushort)0); w.Write((ushort)body.Length); w.Write((ushort)1);
        w.Write(body);
        var bytes = ms.ToArray();
        _sentPackets[_seq] = bytes;
        if (flags.HasFlag(NetPacket.Flag.FRAGMENTS) && DropNextMessageDatagram) { DropNextMessageDatagram = false; return; }
        _socket.Send(bytes, bytes.Length, _gameEnd);
    }

    public void SendMessage(byte[] payload, NetQueue queue)
    {
        var blob = new NetBlob { blobId = new(NetBlobId.Flag.NONE, OrderingType.UNORDERED, 0, _blobSeq++), queueId = queue, payload = payload };
        blob.fragmentize();
        foreach (var frag in blob.frags.Values)
        {
            var ms = new MemoryStream();
            using (var w = new AC2Writer(ms)) { frag.writeHeader(w); frag.writePayload(w); }
            SendPacket(NetPacket.Flag.FRAGMENTS, ms.ToArray());
        }
    }

    /// <summary>Reads one datagram (or times out after 100 ms) and queues any complete messages.</summary>
    private void Pump()
    {
        var p = Receive();
        if (p is null) return;
        if (p.nacksHeader is { } missing)
            foreach (var sequence in missing)
                if (_sentPackets.TryGetValue(sequence, out var again)) _socket.Send(again, again.Length, _gameEnd);
        if (p.flags.HasFlag(NetPacket.Flag.PAK))
            foreach (var sequence in _sentPackets.Keys.Where(s => s <= p.ackHeader).ToArray()) _sentPackets.Remove(sequence);
        if (p.flags.HasFlag(NetPacket.Flag.ENCRYPTED_CHECKSUM))
        {
            if (p.seq > _serverAck) _serverAhead.Add(p.seq);
            while (_serverAhead.Remove(_serverAck + 1)) _serverAck++;
            SendPacket(NetPacket.Flag.PAK, BitConverter.GetBytes(_serverAck));
        }
        if (p.flags.HasFlag(NetPacket.Flag.LOGOFF) || p.disconnectErrorHeader is not null) Disconnected = true;
        if (p.flags.HasFlag(NetPacket.Flag.TIME_SYNC)) ServerTime = (p.timeSyncHeader, DateTime.UtcNow);
        foreach (var frag in p.frags)
        {
            byte[]? payload = null;
            if (frag.fragCount == 1) payload = new NetBlob(frag).payload;
            else
            {
                if (_partial.TryGetValue(frag.blobId, out var b)) b.addFragment(frag); else _partial[frag.blobId] = b = new NetBlob(frag);
                if (b.payload is not null) { payload = b.payload; _partial.Remove(frag.blobId); }
            }
            if (payload is null || !_seenBlobs.Add(frag.blobId.id)) continue;
            NoteStamps(payload);
            NoteObjects(payload);
            Inbox.Add(payload);
            Transcript.Add(payload);
        }
    }

    /// <summary>
    /// What would have crashed the 2002 game (ac2client.exe+0x3F72D), in every client of this run: a loot window call naming a world
    /// object the server had taken from that game's scene and not shown again. The game's handlers look the container up by its id
    /// and call a method of it, and an object destroyed shortly before is still found, freed (30 November 12:54: an @tp after
    /// Resurrect closed the window of the player's own death corpse, gone from the view a second earlier). The replays fail on one.
    /// </summary>
    public static List<string> CrashRisks { get; } = new();
    private readonly HashSet<ulong> _destroyed = new();

    private void NoteObjects(byte[] p)
    {
        if (p.Length < 12) return;
        var opcode = BitConverter.ToUInt32(p, 0);
        if (opcode == Wire.CreateObject) _destroyed.Remove(BitConverter.ToUInt64(p, 4));
        else if (opcode == Wire.DestroyObject) _destroyed.Add(BitConverter.ToUInt64(p, 4));
        else if (opcode == 0x10066 && p.Length >= 24 && BitConverter.ToUInt32(p, 4) is Wire.OpenedLootCall or Wire.ClosedLootCall &&
                 _destroyed.Contains(BitConverter.ToUInt64(p, p.Length - 8)))
            lock (CrashRisks)
                CrashRisks.Add($"{(BitConverter.ToUInt32(p, 4) == Wire.OpenedLootCall ? "an opened" : "a closed")} loot window call named " +
                               $"0x{BitConverter.ToUInt64(p, p.Length - 8):X16}, which the server had taken from the game's scene");
    }

    /// <summary>The server stamps every forced move; later position reports must carry the new stamps.</summary>
    private void NoteStamps(byte[] p)
    {
        if (p.Length < 56 || BitConverter.ToUInt32(p, 0) != 0x10086 || BitConverter.ToUInt64(p, 4) != CharacterId.id || CharacterId.id == 0) return;
        ForceStamp = BitConverter.ToUInt16(p, 50);
        TeleportStamp = BitConverter.ToUInt16(p, 52);
    }

    public void Collect(double seconds)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < until) Pump();
    }

    /// <summary>Keeps reading until <paramref name="done"/> is true; false if the time runs out first.</summary>
    public bool WaitFor(Func<bool> done, double timeoutSeconds)
    {
        var until = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        while (true)
        {
            if (done()) return true;
            if (DateTime.UtcNow >= until) return false;
            Pump();
        }
    }

    public bool Has(uint opcode) => Inbox.Any(p => p.Length >= 4 && BitConverter.ToUInt32(p, 0) == opcode);

    public byte[]? Take(uint opcode)
    {
        var m = Inbox.FirstOrDefault(p => p.Length >= 4 && BitConverter.ToUInt32(p, 0) == opcode);
        if (m is not null) Inbox.Remove(m);
        return m;
    }

    /// <summary>Hands over everything received so far.</summary>
    public List<byte[]> Drain()
    {
        var all = new List<byte[]>(Inbox);
        Inbox.Clear();
        return all;
    }

    // ---- login and characters ------------------------------------------------------------------

    public static AC2Reader Body(byte[] payload) { var r = new AC2Reader(new MemoryStream(payload)); r.ReadUInt32(); return r; }

    // 2002 layout: the name is one byte per letter.
    private static CharacterIdentity Identity2002(AC2Reader r) =>
        new() { id = r.ReadInstanceId(), name = r.ReadString(), secondsGreyedOut = r.ReadUInt32(), visualDesc = new VisualDesc(r) };

    private static List<CharacterIdentity> List2002(byte[] payload)
    {
        var r = Body(payload);
        var list = r.ReadList(() => Identity2002(r));
        r.ReadUInt32(); r.ReadUInt32(); r.ReadUInt32();
        var account = r.ReadString();
        if (account != Account || r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException("character list layout");
        return list;
    }

    /// <summary>Logs in and reads the character list. Returns an error text, or null on success.</summary>
    public string? Connect()
    {
        var loginWait = Stopwatch.StartNew();
        long nextSend = 0;
        NetPacket? reply = null;
        while (loginWait.ElapsedMilliseconds < 5000)
        {
            if (loginWait.ElapsedMilliseconds >= nextSend)
            {
                _socket.Send(LogonPacket, LogonPacket.Length, _logonEnd);
                nextSend = loginWait.ElapsedMilliseconds + 500;
            }
            reply = Receive();
            if (reply?.connectHeader is not null) break;
        }
        if (reply?.connectHeader is not { } connect) return "login was not answered with a connect header";
        _netId = (ushort)connect.netId;
        SendPacket(NetPacket.Flag.CONNECT_ACK, BitConverter.GetBytes(connect.connectionAckCookie));

        // A lost UDP acknowledgement stalls the handshake. Resend the original sequence until the server acknowledges it.
        var ackSequence = _seq;
        const uint interrogation = (uint)MessageOpcode.CLIDAT_INTERROGATION_EVENT;
        loginWait.Restart();
        nextSend = 500;
        while (!Has(interrogation) && loginWait.ElapsedMilliseconds < 5000)
        {
            if (loginWait.ElapsedMilliseconds >= nextSend && _sentPackets.TryGetValue(ackSequence, out var ack))
            {
                _socket.Send(ack, ack.Length, _gameEnd);
                nextSend = loginWait.ElapsedMilliseconds + 500;
            }
            Pump();
        }
        if (Take(interrogation) is null) return "server did not ask for the data versions";
        SendMessage(InterrogationReply, NetQueue.DATABASE);
        if (!WaitFor(() => Has((uint)MessageOpcode.Login__CharacterSet), 5)) return "server did not send a character list";
        Characters = List2002(Take((uint)MessageOpcode.Login__CharacterSet)!);
        return null;
    }

    /// <summary>The create request exactly as the real client sent it (character "Muda").</summary>
    public static byte[] CapturedCreateRequest => CreatePacket;

    /// <summary>The captured create request with a chosen name, playable species and optional sex.</summary>
    public static byte[] CreateRequestFor(string name, SpeciesType species = SpeciesType.Human, SexType? sex = null)
    {
        using var r = new AC2Reader(new MemoryStream(CreatePacket));
        var opcode = r.ReadUInt32();
        var account = r.ReadString();
        r.ReadString(System.Text.Encoding.Unicode);
        var rest = CreatePacket[(int)r.BaseStream.Position..];
        // After the name, the entity and start-area fields precede the species and sex enums.
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(rest.AsSpan(8), (uint)species);
        if (sex is { } selected)
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(rest.AsSpan(12), (uint)selected);
        var m = new MemoryStream();
        using (var w = new AC2Writer(m))
        {
            w.Write(opcode); w.Write(account); w.Write(name, System.Text.Encoding.Unicode); w.Write(rest);
        }
        return m.ToArray();
    }

    /// <summary>Creates a character through the 2002 request. Default id means it was refused.</summary>
    public InstanceId CreateCharacter(string name = "Muda", SpeciesType species = SpeciesType.Human, SexType? sex = null)
    {
        SendMessage(CreateRequestFor(name, species, sex), NetQueue.LOGON);
        if (!WaitFor(() => Has((uint)MessageOpcode.Login__CharGenVerification), 5)) return default;
        var r = Body(Take((uint)MessageOpcode.Login__CharGenVerification)!);
        var response = (CharGenResponse)r.ReadUInt32();
        var identity = Identity2002(r);
        return response == CharGenResponse.Ok ? identity.id : default;
    }

    public void DeleteCharacter(InstanceId id)
    {
        var m = new MemoryStream();
        using (var w = new AC2Writer(m)) { w.WriteEnum(MessageOpcode.Login__CharacterDeletion); w.Write("modactest"); w.Write(id); }
        SendMessage(m.ToArray(), NetQueue.LOGON);
    }

    /// <summary>Asks to enter the world and waits for the avatar object. Returns false on timeout.</summary>
    public bool EnterWorld(InstanceId id)
    {
        CharacterId = id;
        var m = new MemoryStream();
        using (var w = new AC2Writer(m)) { w.WriteEnum(MessageOpcode.CHARACTER_ENTER_GAME_EVENT); w.Write(id); w.Write("modactest"); }
        SendMessage(m.ToArray(), NetQueue.LOGON);
        if (!WaitFor(() => Inbox.Any(IsAvatarObject), 5)) return false;
        var obj = Inbox.First(IsAvatarObject);
        var r = Body(obj);
        r.ReadUInt64(); new VisualDesc(r); r.ReadUInt32();
        AvatarInstance = r.ReadUInt16();
        TeleportStamp = ForceStamp = 0;
        return true;
    }

    private bool IsAvatarObject(byte[] p) => p.Length >= 12 && BitConverter.ToUInt32(p, 0) == 0x10058 && BitConverter.ToUInt64(p, 4) == CharacterId.id;

    public void LeaveWorld(bool waitForExit = true)
    {
        var first = Transcript.Count;
        SendMessage(Words(0x10027, (uint)CharacterId.id, (uint)(CharacterId.id >> 32)), NetQueue.LOGON);
        if (waitForExit) WaitFor(() => Transcript.Skip(first).Any(p => p.Length >= 4 && BitConverter.ToUInt32(p, 0) == 0x10027), 6);
    }

    public void Logoff() => SendPacket(NetPacket.Flag.LOGOFF, []);

    // ---- in the world --------------------------------------------------------------------------

    public static byte[] Words(params uint[] values) => values.SelectMany(BitConverter.GetBytes).ToArray();

    /// <summary>
    /// Where an outdoor position really is, as the real game reports it: a landblock is 160 m, split into 8 × 8 cells of
    /// 20 m, the cell number being floor(x/20)·8 + floor(y/20) + 1 (checked against every position in a real session's log
    /// and 11,272 of the world's 11,275 outdoor placements). A position past a landblock's edge is in the next landblock.
    /// Indoor cells are returned unchanged.
    /// </summary>
    public static (uint Cell, float X, float Y) Outdoor(uint cell, float x, float y)
    {
        if ((cell & 0xFFFF) is 0 or > 64) return (cell, x, y);
        int bx = (int)(cell >> 24), by = (int)((cell >> 16) & 255);
        while (x < 0) { x += 160; bx--; }
        while (x >= 160) { x -= 160; bx++; }
        while (y < 0) { y += 160; by--; }
        while (y >= 160) { y -= 160; by++; }
        var index = (int)(x / 20) * 8 + (int)(y / 20) + 1;
        return ((uint)((bx << 24) | (by << 16) | index), x, y);
    }

    /// <summary>
    /// Reports a position, as the real client does many times a second: outdoors, with the cell that contains it (the tests
    /// may give any cell of the landblock and offsets past its edge; <paramref name="exactCell"/> sends the cell as given).
    /// </summary>
    public void SendPosition(uint cell, float x, float y, float z, ushort? teleportStamp = null, ushort? forceStamp = null, bool exactCell = false, double? time = null, uint? motion = null,
        (float X, float Y, float Z)? jump = null, uint? flagWord = null)
    {
        if (!exactCell) (cell, x, y) = Outdoor(cell, x, y);
        var m = new MemoryStream();
        using (var w = new BinaryWriter(m))
        {
            w.Write(0x1008Eu); w.Write(time ?? 1.0); w.Write(cell); w.Write(x); w.Write(y); w.Write(z);
            // A client that has not yet seen a forced move still reports with its old stamps; pass them to replay that.
            // The flag word is the client's CPositionPack's (AC2RE): JUMP 0x2, and then the jump velocity after the four stamps (instance, teleport, forced position, move-to).
            w.Write(motion ?? 0x40000000u); w.Write(flagWord ?? (jump is null ? 0u : 2u)); w.Write(AvatarInstance); w.Write(teleportStamp ?? TeleportStamp); w.Write(forceStamp ?? ForceStamp); w.Write((ushort)0);
            if (jump is { } v) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
        }
        SendMessage(m.ToArray(), NetQueue.EVENT);
    }

    /// <summary>A jump as the real game reports it: the position pack with the jump flag and the jump velocity (the real values are noted in the host's log: "Jump: ...").</summary>
    public void SendJump(uint cell, float x, float y, float z, float vx, float vy, float vz, byte heading = 0) =>
        SendPosition(cell, x, y, z, time: GameClock, motion: ((uint)heading << 24) | 0x007F7F7Fu, jump: (vx, vy, vz));

    /// <summary>The game's clock as a real game keeps it: the last time sync the server sent and the time since (what a walking game stamps its position reports with).</summary>
    public double GameClock => ServerTime is { } s ? s.Time + (DateTime.UtcNow - s.At).TotalSeconds : 1.0;

    /// <summary>
    /// A position reported as a walking game reports it (2 December 2026, the two-laptop test): stamped with the game's clock, not a constant, and with the heading and a neutral stick as the
    /// server itself words a motion (<c>heading &lt;&lt; 24 | 0x007F7F7F</c>). The server relays all of it to the players who see this one.
    /// </summary>
    public void SendWalkingPosition(uint cell, float x, float y, float z, byte heading) =>
        SendPosition(cell, x, y, z, time: GameClock, motion: ((uint)heading << 24) | 0x007F7F7Fu);

    /// <summary>
    /// A pack exactly as the real game's were recorded (2 December 2026, the real game's own jumps, noted in the host's log with MODAC2_POSITION_TRACE): the motion word as it came (a run is
    /// 0x007FFF7F: forward at full stick), the flag word as it came (0x4 while moving: cancel move-to; 0x2 or 0x6 with the jump), and the velocity after the stamps on a jump.
    /// </summary>
    public void SendRecordedPosition(uint cell, float x, float y, float z, uint motionWord, uint flagWord, (float X, float Y, float Z)? jump = null) =>
        SendPosition(cell, x, y, z, time: GameClock, motion: motionWord, jump: jump, flagWord: flagWord);

    /// <summary>
    /// Walks up to where an object was last reported, <paramref name="metres"/> from it, as a player walks to a corpse: since
    /// 0.4.53 a creature low on health flees, so it often dies away from where the fight began. False when it was never
    /// reported moving (it lies where it was placed).
    /// </summary>
    public bool ApproachLastReport(ulong id, float metres = 1f)
    {
        var last = Wire.PositionsOf(Transcript, id).LastOrDefault();
        if (last.Cell == 0) return false;
        SendPosition(last.Cell, last.X + metres, last.Y, last.Z);
        Collect(0.4);
        return true;
    }

    public void SceneRenderingComplete() => SendMessage(Words(0x100D1), NetQueue.EVENT);

    /// <summary>A scripted client request: opcode, function, argument length, arguments.</summary>
    public void Script(uint function, byte[] args)
    {
        var m = new MemoryStream();
        using (var w = new BinaryWriter(m)) { w.Write(0x10053u); w.Write(function); w.Write((uint)args.Length); w.Write(args); }
        SendMessage(m.ToArray(), NetQueue.EVENT);
    }
}
