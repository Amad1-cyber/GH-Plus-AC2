// Adapted from AC2RE (https://github.com/tfarley/AC2RE), MIT License, Copyright (c) 2022 tfarley.
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using AC2RE.Definitions;
using AC2RE.Utils;

namespace MODAC2.Server;

/// <summary>One client: sequence numbers, checksums, acks and resends.</summary>
internal sealed class Connection
{
    private const float AckInterval = 2.0f;
    private const float TimeSyncInterval = 20.0f;

    private readonly byte[] _sendBuffer = new byte[NetPacket.MAX_SIZE];
    private readonly Dictionary<OrderingType, ushort> _orderingStamps = new();
    private readonly Queue<NetBlobFrag> _outgoingFrags = new();
    private readonly Dictionary<uint, NetPacket> _sent = new();
    private readonly Dictionary<uint, float> _sentAt = new();
    private float _nextResendCheck, _nextNackTime;

    private ISAAC? _outgoingIsaac;
    private uint _packetSeq;
    private uint _highestAckedSeq;
    private uint _blobSeq;
    private float _nextAckTime;
    private float _nextTimeSyncTime;

    public Connection(ushort id, uint connectionSeq, string account, IPEndPoint endpoint)
    {
        Id = id;
        ConnectionSeq = connectionSeq;
        Account = account;
        Endpoint = endpoint;
        Cookie = BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8));
        OutgoingSeed = BitConverter.ToUInt32(RandomNumberGenerator.GetBytes(4));
        IncomingSeed = BitConverter.ToUInt32(RandomNumberGenerator.GetBytes(4));
    }

    public ushort Id { get; }
    public uint ConnectionSeq { get; }
    public string Account { get; }
    public IPEndPoint Endpoint { get; set; }
    public ulong Cookie { get; }
    public uint OutgoingSeed { get; }
    public uint IncomingSeed { get; }
    public bool Connected { get; private set; }
    public ReceiveWindow Received { get; } = new();
    public uint HighestReceivedSeq => Received.Contiguous;
    public float LastHeard { get; set; }
    public float? EchoLocalTime { get; set; }
    public float EchoServerTime { get; set; }
    public BlobQueue Incoming { get; } = new();
    public int OutstandingPackets => _sent.Count;
    public int MissingPackets => Received.Missing().Count;

    /// <summary>The character this client is playing, while in the world.</summary>
    public SavedCharacter? Playing { get; set; }

    public HashSet<uint> ReportedMessages { get; } = new();
    public SceneLifetimes SceneLifetimes { get; } = new();
    public ulong MusicInstrument { get; set; }
    public uint MusicBehavior { get; set; }
    public float NextMusic { get; set; }

    /// <summary>Data records the game has asked for (type, id), each logged once.</summary>
    public HashSet<(uint Type, uint Id)> ReportedDataRequests { get; } = new();
    public HashSet<ulong> Visible { get; } = new();
    public ulong Target { get; set; }
    public bool SceneReady { get; set; }
    /// <summary>This character's friends were told it came online (its first arrival); they are told again when it leaves.</summary>
    public bool AnnouncedToFriends { get; set; }
    /// <summary>
    /// A death's inventory changes the player's own game hears of only after Resurrect (DeathDropsGameplay.FlushDeathChanges):
    /// the objects it loses, the items to send again, and whether to refresh the pack.
    /// </summary>
    public List<(ulong Id, ushort Instance)> PendingDeathRemovals { get; } = new();
    public List<ulong> PendingDeathItems { get; } = new();
    public bool PendingDeathInitialize { get; set; }
    /// <summary>The fellowship the player belongs to (session state shared by its members), or null.</summary>
    public FellowshipGroup? Fellowship { get; set; }
    public string? FellowshipName => Fellowship?.Name;

    /// <summary>How fast the player moves; moves no runner could make are refused (see GameServer.RefuseFastMoves).</summary>
    public MovementTracker Movement { get; set; } = new();

    /// <summary>Whether the player asked (<c>@movecheck</c>) to be told in chat about each move the check reports.</summary>
    public bool MovementReports { get; set; }
    public HashSet<string> ChatChannels { get; } = new(StringComparer.OrdinalIgnoreCase) { "general", "trade", "lfg" };
    /// <summary>Beneficial effects over time at work on the player (heals); they end at death or logout.</summary>
    private readonly List<ActiveEffect> _idleEffects = new();
    public List<ActiveEffect> Effects => Playing?.Effects ?? _idleEffects;
    public float StunnedUntil { get; set; }
    public float NextChannelMessage { get; set; }

    /// <summary>Until this time creatures do not start a fight with the player (it has just arrived: login, resurrection, recall, portal).</summary>
    public float ProtectedUntil { get; set; }

    /// <summary>
    /// How an equip is answered (<c>@equipstyle</c>), while the way the 2002 game wants it is being found out:
    /// 'A' destroy and re-create each changed item with a new lifetime stamp, the weapon leaving the hand first;
    /// 'B' the same with the weapon entering the hand first (the reference server's order);
    /// 'C' no destroy or re-create: the game's own request is answered as it was sent, plus an unequip answer for a replaced weapon;
    /// 'D' the game's own scripts move the items, answered in their order; 'E' (the default since 0.4.51) 'D' with the weapon's
    /// model put into the hand and taken out of it (<c>Physics__Parent</c>/<c>DeParent</c>).
    /// </summary>
    public char EquipStyle { get; set; } = 'E';
    public bool Attacking { get; set; }
    /// <summary>The player was told their target is out of reach; the auto-attack waits for it (said once until it is back).</summary>
    public bool OutOfRangeSaid { get; set; }
    public float NextAttack { get; set; }
    /// <summary>Which of the species' auto-attacks the next basic attack is (in turn: three for magic, five for melee and missiles).</summary>
    public int AutoTurn { get; set; }
    public float NextPotionUse { get; set; }
    /// <summary>When each kind of Kingsland consumable (health, vigor, kit, meal) may be used again.</summary>
    public Dictionary<string, float> ConsumableReadyAt { get; } = new();
    /// <summary>A meal being digested: health and vigor every 2 seconds out of combat until <see cref="MealUntil"/>.</summary>
    public float MealUntil { get; set; }
    public uint MealAmount { get; set; }
    public float NextEmote { get; set; }
    public float NextScene { get; set; }
    /// <summary>
    /// The character object's visual ordering stamp: one sequence for every visual update about it (behaviours, modes, attack
    /// stories, its body, its public stats such as the level), as the object description's single "visual ordering stamp"
    /// field and AC2RE's <c>visualOrderStamp</c> have it. Every update that takes a number goes to everyone who sees the
    /// character, and a new viewer is given the current number in the object's description, so no one's sequence has a gap.
    /// (0.4.27-0.4.31 counted the level apart; once a fight had moved this sequence on, a level-up's number looked old to the
    /// game, the level stayed, and the experience bar stood full until the next login.)
    /// </summary>
    public ushort BehaviorStamp { get; set; }
    /// <summary>When to send the experience once more after a level-up, so the bar is redrawn against the new level (0: no).</summary>
    public float ExperienceAgainAt { get; set; }
    public uint CombatMode { get; set; } = 0x40000001;
    public Dictionary<ulong, int> NpcTopicIndex { get; } = new();
    public ulong ConversationNpc { get; set; }
    /// <summary>When each NPC last greeted this player, and when the next greeting may come (see GameServer.GreetNearby).</summary>
    public Dictionary<ulong, float> GreetedBy { get; } = new();
    public float NextGreeting { get; set; }
    public double ClientTime { get; set; }
    public ushort TeleportStamp { get; set; }
    public ushort ForceStamp { get; set; }
    public ushort PositionStamp { get; set; }
    public float WorldUseReadyAt { get; set; }
    /// <summary>The world object this player last used, so a second double-click on the same corpse re-sends its window instead of a refusal.</summary>
    public ulong LastWorldUse { get; set; }
    public ulong ShopActor { get; set; }
    public float ShopExpiresAt { get; set; }

    /// <summary>
    /// The container whose loot window this player's game has open (0: none), followed from the loot window calls that are sent
    /// (<see cref="Send"/>). The 2002 game crashed (ac2client+0x3F72D, its script VM calling a method of an object that is gone)
    /// some seconds after a corpse whose window was still open left its view: at 02:30 on 2026-11-29 after a recall, at 18:24
    /// after a death and Resurrect. Both corpses were empty, and the server closed only windows of corpses that still held the
    /// player's loot. Since 0.4.53 a window that is open is always closed before its container is destroyed.
    /// </summary>
    public ulong OpenLoot { get; private set; }

    private const uint CallMessage = 0x10066, DestroyMessage = 0x100C2, OpenedLootCall = 0x820E005D, ClosedLootCall = 0x820E0060;

    public void Connect()
    {
        Connected = true;
        _outgoingIsaac = new ISAAC(OutgoingSeed);
        _packetSeq = 1;
    }

    /// <summary>Ordered messages restart their numbering when a character enters the world.</summary>
    public void ResetOrdering() => _orderingStamps.Clear();

    public void Send(INetMessage msg)
    {
        var buffer = new MemoryStream();
        using (var data = new AC2Writer(buffer))
        {
            data.WriteEnum(msg.opcode);
            msg.write(data);
        }

        var payload = SceneLifetimes.Rewrite(buffer.ToArray());
        if (payload.Length == 0) return;
        if (OpenLoot != 0 && payload.Length >= 12 && BitConverter.ToUInt32(payload, 0) == DestroyMessage && BitConverter.ToUInt64(payload, 4) == OpenLoot)
            Send(Script2002.ClosedLoot(OpenLoot)); // the window goes first, then its container (clears OpenLoot)
        else if (payload.Length >= 24 && BitConverter.ToUInt32(payload, 0) == CallMessage &&
                 BitConverter.ToUInt32(payload, 4) is OpenedLootCall or ClosedLootCall)
        {
            // Both calls end with the container's identity (Script2002.OpenedLoot, ClosedLoot).
            var container = BitConverter.ToUInt64(payload, payload.Length - 8);
            if (BitConverter.ToUInt32(payload, 4) == OpenedLootCall) OpenLoot = container;
            else if (container == OpenLoot) OpenLoot = 0;
        }
        _orderingStamps.TryGetValue(msg.orderingType, out var stamp);
        stamp++;
        var blob = new NetBlob
        {
            blobId = new(msg.blobFlags, msg.orderingType, stamp, _blobSeq),
            queueId = msg.queueId,
            payload = payload
        };
        blob.fragmentize();
        foreach (var frag in blob.frags.Values)
            _outgoingFrags.Enqueue(frag);

        _orderingStamps[msg.orderingType] = stamp;
        _blobSeq++;
    }

    public void Flush(Socket socket, double serverTime, float elapsed)
    {
        if (Connected && elapsed >= _nextResendCheck)
        {
            _nextResendCheck = elapsed + 0.5f;
            foreach (var seq in _sent.Keys.Where(s => elapsed - _sentAt.GetValueOrDefault(s) >= 2).Take(16).ToArray())
            { Resend(socket, seq); _sentAt[seq] = elapsed; }
        }
        if (Connected && elapsed >= _nextNackTime && Received.Missing() is { Count: > 0 } missing)
        {
            _nextNackTime = elapsed + 0.5f;
            SendPacket(socket, serverTime, elapsed, new NetPacket { nacksHeader = missing });
        }
        while (Connected && (EchoLocalTime is not null || elapsed > _nextAckTime ||
                             elapsed > _nextTimeSyncTime || _outgoingFrags.Count > 0))
        {
            SendPacket(socket, serverTime, elapsed, new NetPacket());
        }
    }

    public void SendPacket(Socket socket, double serverTime, float elapsed, NetPacket packet)
    {
        packet.recipientId = Id;
        packet.interval = (ushort)elapsed;
        packet.iteration = 1;

        if (Connected)
        {
            packet.flags |= NetPacket.Flag.ENCRYPTED_CHECKSUM;
            // Reserve optional headers already carried by a NACK/disconnect packet before packing fragments.
            var remaining = NetPacket.MAX_SIZE - 20 - (packet.nacksHeader is { } nacks ? 4 + nacks.Count * 4 : 0)
                - (packet.disconnectErrorHeader is not null ? 8 : 0);

            if (_outgoingFrags.Count > 0)
            {
                packet.flags |= NetPacket.Flag.FRAGMENTS;
                while (_outgoingFrags.TryPeek(out var frag) && remaining >= frag.fragSize)
                {
                    packet.frags.Add(_outgoingFrags.Dequeue());
                    remaining -= frag.fragSize;
                }
            }

            if (remaining > 4 && elapsed > _nextAckTime)
            {
                packet.ackHeader = HighestReceivedSeq;
                _nextAckTime = elapsed + AckInterval;
                remaining -= 4;
            }
            if (remaining > 8 && elapsed > _nextTimeSyncTime)
            {
                packet.timeSyncHeader = serverTime;
                _nextTimeSyncTime = elapsed + TimeSyncInterval;
                remaining -= 8;
            }
            if (remaining > 8 && EchoLocalTime is { } localTime)
            {
                packet.echoResponseHeader = new() { localTime = localTime, holdingTime = Math.Max(0, elapsed - EchoServerTime) };
                EchoLocalTime = null;
            }

            // A bare ack keeps the current sequence number and an unencrypted checksum.
            if (packet.flags == (NetPacket.Flag.PAK | NetPacket.Flag.ENCRYPTED_CHECKSUM))
                packet.flags &= ~NetPacket.Flag.ENCRYPTED_CHECKSUM;
            else
                packet.seq = ++_packetSeq;
        }

        if (packet.seq == 0)
            packet.seq = _packetSeq;
        if (packet.flags.HasFlag(NetPacket.Flag.ENCRYPTED_CHECKSUM))
        {
            if (_sent.Count >= 8192) throw new InvalidDataException("Client is not acknowledging reliable traffic.");
            _sent[packet.seq] = packet;
            _sentAt[packet.seq] = elapsed;
        }

        Write(socket, packet);
    }

    public void Acknowledge(uint seq)
    {
        if (seq > _packetSeq || seq <= _highestAckedSeq) return;
        foreach (var key in _sent.Keys.Where(s => s <= seq).ToArray())
        { _sent.Remove(key); _sentAt.Remove(key); }
        _highestAckedSeq = seq;
    }

    public void Resend(Socket socket, uint seq)
    {
        if (!_sent.TryGetValue(seq, out var packet)) return;
        packet.flags |= NetPacket.Flag.RETRANSMITTING;
        Write(socket, packet);
    }

    private void Write(Socket socket, NetPacket packet)
    {
        using var data = new AC2Writer(new MemoryStream(_sendBuffer));
        packet.writeHeader(data);
        var headerChecksum = AC2Crypto.calcChecksum(_sendBuffer, 0, data.BaseStream.Position, true);

        var contentStart = data.BaseStream.Position;
        uint contentChecksum = 0;
        packet.writeOptionalHeaders(data, _sendBuffer, ref contentChecksum);

        if (packet.flags.HasFlag(NetPacket.Flag.FRAGMENTS))
        {
            foreach (var frag in packet.frags)
            {
                var start = data.BaseStream.Position;
                frag.writeHeader(data);
                contentChecksum += AC2Crypto.calcChecksum(_sendBuffer, start, data.BaseStream.Position - start, true);

                start = data.BaseStream.Position;
                frag.writePayload(data);
                contentChecksum += AC2Crypto.calcChecksum(_sendBuffer, start, data.BaseStream.Position - start, true);
            }
        }

        if (packet.flags.HasFlag(NetPacket.Flag.ENCRYPTED_CHECKSUM))
        {
            if (!packet.hasIsaacXor)
            {
                packet.isaacXor = _outgoingIsaac!.next();
                packet.hasIsaacXor = true;
            }
            contentChecksum ^= packet.isaacXor;
        }

        var length = (int)data.BaseStream.Position;
        var contentLength = (ushort)(length - contentStart);
        BitConverter.GetBytes(contentLength).CopyTo(_sendBuffer, 16);
        headerChecksum += contentLength;
        BitConverter.GetBytes(headerChecksum + contentChecksum).CopyTo(_sendBuffer, 8);

        socket.SendTo(_sendBuffer, length, SocketFlags.None, Endpoint);
    }
}
