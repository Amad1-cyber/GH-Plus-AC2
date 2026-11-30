// Handshake flow adapted from AC2RE (https://github.com/tfarley/AC2RE), MIT License, Copyright (c) 2022 tfarley.
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using AC2RE.Definitions;

namespace MODAC2.Server;

internal sealed partial class GameServer : IDisposable
{
    private const int MaxClients = 32;
    private const float IdleTimeoutSeconds = 60;

    private readonly object _gate = new();
    private readonly Dictionary<ushort, Connection> _clients = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Socket _logonSocket;
    private readonly Socket _gameSocket;
    private readonly CharacterStore _characters;
    private readonly WorldData? _world;
    private readonly string _worldName;
    private readonly bool _verbose;
    private readonly bool _devCommands;
    private ushort _nextId;
    private bool _positionsChanged;
    private float _nextPositionSave;
    private float _nextSaveWarning;

    private const float PositionSaveSeconds = 5;

    /// <summary>
    /// Whether moves faster than anyone can run are refused (the player is put back) or only logged (<c>--movecheck log</c>).
    /// See <see cref="MovementTracker"/>.
    /// </summary>
    public bool RefuseFastMoves { get; init; } = true;

    /// <summary>The world clock at this server's start: how far into its day the world was (see <see cref="WorldClock"/>).</summary>
    private double _clockStart = WorldClock.StartAt(DateTimeOffset.UtcNow);

    /// <summary>The server time the game is sent (each packet's time sync, and times in messages): the world clock.</summary>
    private double WireTime => _clockStart + _clock.Elapsed.TotalSeconds;

    /// <summary>Logins arrive on <paramref name="port"/>; connected traffic uses port + 1.</summary>
    public GameServer(IPAddress address, int port, string worldName, CharacterStore characters, WorldData? world, bool verbose,
        bool devCommands = false)
    {
        _devCommands = devCommands;
        _characters = characters;
        _world = world;
        _worldName = worldName;
        _verbose = verbose;
        _logonSocket = Bind(address, port);
        _gameSocket = Bind(address, port + 1);
        // World events and the storyline (content/events.json) are read now, not at the first tick, so the start-up log
        // always says what was loaded, however soon the server is stopped again.
        _ = Events;
        // Kingsland's NPCs at work: hunts (with stand-ins), the vendors' stock, greetings (content/npc-life.json).
        ActivateNpcs();
        ActivateLiveWorld(); // the content updates' quests, equipment and balancing (LiveWorldGameplay.cs)
        ActivateDeathSigils();
        ActivateConsumables();
        Log.Info(CreatureRoles.Load(Path.Combine(AppContext.BaseDirectory, "content", "creature-roles.json")));
        ApplyRetailQuests(); // Asheron's Call 2's own quests, from the installed data (RetailQuestGameplay.cs)
        ActivateCourierQuests(); // Kingsland's authored delivery chain, after the installed NPCs and items are available.
        ActivateIncursions();
        NamePortals(); // every recorded portal named for where it leads (PortalNames.cs)
        // The same object placed twice on one spot (found by the world audit, WorldAudit.cs): the later copy is left out.
        if (RemoveStackedTwins() is var twins and > 0) Log.Info($"Stacked twins: {twins} object(s) placed twice on the same spot left out.");
        // Kingsland's armour rule (content/combat.json), read now so the start-up log says what is in force.
        _ = Armour;
        // Each dungeon's warden (its strongest creature, made an Elder one).
        CrownDungeonBosses();
        RestoreGroundItems();
        RestoreDeathCorpses();
        ActivateWorldCraft();
        Log.Info($"World clock: {WorldClock.Describe(WireTime)}. Day and night carry on across restarts (the hour follows the real clock).");
    }

    private static Socket Bind(IPAddress address, int port)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        if (OperatingSystem.IsWindows())
        {
            // Stops a vanished client's ICMP "port unreachable" from breaking the next receive.
            const int sioUdpConnReset = unchecked((int)0x9800000C);
            socket.IOControl(sioUdpConnReset, new byte[4], null);
        }
        socket.Bind(new IPEndPoint(address, port));
        return socket;
    }

    public void Run(CancellationToken cancel)
    {
        foreach (var socket in new[] { _logonSocket, _gameSocket })
            new Thread(() => Receive(socket)) { IsBackground = true }.Start();

        while (!cancel.IsCancellationRequested)
        {
            lock (_gate)
            {
                try { Tick(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // A temporarily locked/full save volume must not terminate every player's server thread.
                    _positionsChanged = true;
                    if (Elapsed >= _nextSaveWarning)
                    { _nextSaveWarning = Elapsed + 5; Log.Warn($"World tick could not save; retrying: {ex.Message}"); }
                }
            }
            Thread.Sleep(50);
        }
    }

    private float Elapsed => (float)_clock.Elapsed.TotalSeconds;

    private void Receive(Socket socket)
    {
        var buffer = new byte[2048];
        while (true)
        {
            EndPoint from = new IPEndPoint(IPAddress.Any, 0);
            int length;
            try
            {
                length = socket.ReceiveFrom(buffer, ref from);
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (SocketException ex)
            {
                if (ex.SocketErrorCode is SocketError.Interrupted or SocketError.OperationAborted) return;
                Log.Warn($"Receive failed: {ex.SocketErrorCode}");
                continue;
            }

            try
            {
                lock (_gate) Handle(buffer, length, (IPEndPoint)from, ((IPEndPoint)socket.LocalEndPoint!).Port);
            }
            catch (Exception ex)
            {
                // A malformed datagram must never stop the server.
                Log.Warn($"Dropped a {length}-byte packet from {from}: {ex.GetType().Name}: {ex.Message}");
                if (_verbose) Log.Info("  " + Convert.ToHexString(buffer, 0, length));
            }
        }
    }

    private void Handle(byte[] buffer, int length, IPEndPoint from, int localPort)
    {
        PacketFraming.Validate(buffer.AsSpan(0, length));
        using var reader = new PacketReader(new MemoryStream(buffer, 0, length));
        var packet = new NetPacket(reader);

        if (_verbose)
            Log.Info($"<- :{localPort} from {from} {packet}  {Convert.ToHexString(buffer, 0, length)}");

        if (packet.logonHeader is not null)
        {
            HandleLogon(packet, from);
            return;
        }

        if (!_clients.TryGetValue(packet.recipientId, out var client) || !client.Endpoint.Address.Equals(from.Address))
        {
            if (_verbose) Log.Info($"Packet from unknown client {from} ({packet.flags}).");
            return;
        }

        HandleData(client, packet, from);
    }

    private void HandleLogon(NetPacket packet, IPEndPoint from)
    {
        var auth = packet.logonHeader.netAuth;
        var client = _clients.Values.FirstOrDefault(c =>
            c.ConnectionSeq == auth.connectionSeq && c.Endpoint.Equals(from));

        if (client is null)
        {
            if (_clients.Count >= MaxClients)
            {
                Log.Warn($"Refused {from}: server is full.");
                return;
            }
            var account = new string(auth.accountName.Where(ch => !char.IsControl(ch)).Take(64).ToArray());
            // A banned account gets no reply: the game reports that it cannot connect.
            if (IsBanned(account, from)) return;
            client = new Connection(++_nextId, auth.connectionSeq, account, from) { LastHeard = Elapsed };
            _clients[client.Id] = client;
            // The ticket (the game's --ticket option) is where a password would travel. Only its length is logged, never its contents.
            Log.Info($"Login from {from}: account '{account}', client version {packet.logonHeader.clientVersion}, " +
                     $"auth {auth.authType}, ticket {auth.cryptoData?.Length ?? 0} bytes, extra {auth.extraData?.Length ?? 0} bytes. Sending connect reply.");
        }

        if (client.Connected) return;

        client.SendPacket(_logonSocket, 0, 0, new NetPacket
        {
            connectHeader = new()
            {
                connectionAckCookie = client.Cookie,
                netId = client.Id,
                outgoingSeed = client.OutgoingSeed,
                incomingSeed = client.IncomingSeed
            }
        });
    }

    private void HandleData(Connection client, NetPacket packet, IPEndPoint from)
    {
        // A failed handshake cannot retarget an existing session. Once connected the peer keeps its UDP endpoint.
        if (client.Connected && !client.Endpoint.Equals(from)) return;
        if (!client.Connected && (!packet.flags.HasFlag(NetPacket.Flag.CONNECT_ACK) || packet.connectAckHeader != client.Cookie)) return;
        client.Endpoint = from;
        client.LastHeard = Elapsed;

        if (packet.disconnectErrorHeader is not null || packet.flags.HasFlag(NetPacket.Flag.LOGOFF))
        {
            Log.Info($"'{client.Account}' disconnected. {packet.disconnectErrorHeader}");
            Remove(client);
            return;
        }
        if (packet.connectionErrorHeader is not null)
            Log.Warn($"'{client.Account}' reported a connection error: {packet.connectionErrorHeader}");

        if (packet.flags.HasFlag(NetPacket.Flag.PAK))
            client.Acknowledge(packet.ackHeader);
        if (packet.nacksHeader is not null)
            foreach (var seq in packet.nacksHeader.Take(64))
                client.Resend(_gameSocket, seq);

        if (packet.flags.HasFlag(NetPacket.Flag.CONNECT_ACK) && !client.Connected)
        {
            if (packet.connectAckHeader != client.Cookie)
            {
                Log.Warn($"'{client.Account}' sent the wrong connect cookie.");
                return;
            }
            Log.Info($"'{client.Account}' completed the handshake.");
            client.Connect();
            client.Received.Receive(packet.seq);
            client.Send(new WorldNameMsg { worldName = new(_worldName) });
            client.Send(new CliDatInterrogationMsg
            {
                regionId = (RegionID)1,
                nameRuleLanguage = Language.English,
                supportedLanguages = [Language.English]
            });
            return;
        }

        if (packet.echoRequestHeader is not null)
        {
            client.EchoLocalTime = packet.echoRequestHeader.localTime;
            client.EchoServerTime = Elapsed;
        }

        if (!client.Connected || !client.Received.Receive(packet.seq)) return;
        foreach (var frag in packet.frags)
            client.Incoming.Add(frag);
    }

    private void Tick()
    {
        var elapsed = Elapsed;
        TickWorldCraft(elapsed);
        TickGameplay(elapsed);

        // A backup copy of the saved characters now and then, made here because this is the thread that saves them
        // (a copy made from another thread could hold the file open while a save replaces it).
        if (elapsed >= _nextBackup)
        {
            if (_nextBackup > 0)
            {
                // Critically short of space, a backup (a full copy) would take the room the saves themselves need.
                if (HostHealth.FreeSpace(_characters.FilePath) is { } free && free < HostHealth.CriticalSpaceBytes)
                    Log.Warn($"Backup skipped: only {HostHealth.Megabytes(free)} free where the saved characters are.");
                else
                {
                    var (ok, message) = CharacterBackups.Make(_characters.FilePath, DateTime.Now);
                    if (ok) Log.Info(message); else Log.Warn(message);
                }
            }
            _nextBackup = elapsed + (float)CharacterBackups.Interval.TotalSeconds;
        }

        // Room for the saves: a warning at start-up and every ten minutes while it is short (HostHealth).
        if (elapsed >= _nextSpaceCheck)
        {
            _nextSpaceCheck = elapsed + 600;
            if (HostHealth.SpaceWarning(_characters.FilePath, HostHealth.FreeSpace(_characters.FilePath)) is { } warning) Log.Warn(warning);
        }

        // Positions change many times a second, so they are written out at intervals.
        if (_positionsChanged && elapsed >= _nextPositionSave)
        {
            _nextPositionSave = elapsed + PositionSaveSeconds;
            try
            {
                _characters.Save();
                _positionsChanged = false;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warn($"Could not save positions: {ex.Message}");
            }
        }

        foreach (var client in _clients.Values.ToList())
        {
            if (elapsed - client.LastHeard > IdleTimeoutSeconds)
            {
                Log.Info($"'{client.Account}' timed out.");
                Remove(client);
                continue;
            }
            if (!client.Connected) continue;

            try
            {
                while (client.Incoming.TryDequeue(out var blob))
                    HandleMessage(client, blob);

                client.Flush(_gameSocket, WireTime, elapsed);
            }
            catch (Exception ex)
            {
                // One client's bad message or a failed save must not stop the server for the others.
                Log.Warn($"Error while serving '{client.Account}': {ex.GetType().Name}: {ex.Message}");
                if (ex is InvalidDataException && ex.Message.Contains("acknowledging reliable traffic")) Remove(client);
            }
        }
    }

    private void HandleMessage(Connection client, NetBlob blob)
    {
        var payload = blob.payload;
        if (payload.Length < 4) return;
        var code = BitConverter.ToUInt32(payload, 0);

        // The client sends these constantly while in the world.
        switch (code)
        {
            case Op.ClientPosition:
                if (client.Playing is { } moving && WorldData.ReadPosition(payload.AsSpan(4)) is { } position)
                {
                    if (BitConverter.ToUInt16(payload, 36) != moving.Instance ||
                        BitConverter.ToUInt16(payload, 38) != client.TeleportStamp ||
                        BitConverter.ToUInt16(payload, 40) != client.ForceStamp) return;
                    client.ClientTime = BitConverter.ToDouble(payload, 4);
                    if (client.Movement.Report(position.Cell, position.X, position.Y, Elapsed) is { } fast)
                    {
                        // The last position the check accepted: every accepted move was paid for out of the allowance.
                        var from = Position(moving);
                        var move = $"{fast.Distance:0} m in {fast.Seconds:0.00} s ({fast.Speed:0} m/s)";
                        if (RefuseFastMoves)
                        {
                            PutBack(client, from, position.Cell);
                            Log.Info($"Movement check: {moving.Name} moved {move} from cell 0x{from.Cell:X8} to 0x{position.Cell:X8}. " +
                                     $"Refused: put back at cell 0x{from.Cell:X8} ({from.X:F1}, {from.Y:F1}, {from.Z:F1}).");
                            client.Send(Script2002.Chat($"[movement check] {move} is faster than anyone can run, so you were put back.", 8));
                            return;
                        }
                        Log.Info($"Movement check: {moving.Name} moved {move} from cell 0x{from.Cell:X8} to 0x{position.Cell:X8}. " +
                                 "Not refused: the host chose --movecheck log.");
                        if (client.MovementReports)
                            client.Send(Script2002.Chat($"[movement check] {move}: faster than anyone can run. Not refused (the host only logs these).", 8));
                        client.Movement.Accept(position.Cell, position.X, position.Y, Elapsed);
                    }
                    moving.Position = position;
                    BroadcastPlayerPosition(client, position, BitConverter.ToUInt32(payload, 28));
                    _positionsChanged = true;
                }
                return;
            case Op.ClientLookAt or Op.ClientForceCreate:
                return;
        }

        var opcode = (MessageOpcode)code;
        if (_verbose || client.Playing is null || client.ReportedMessages.Add(code))
            Log.Info($"'{client.Account}' sent {opcode} (0x{code:X8}, {payload.Length} bytes)");
        if (_verbose) Log.Info("  " + Convert.ToHexString(payload, 0, Math.Min(payload.Length, 512)));

        using var data = new AC2Reader(new MemoryStream(payload));
        data.ReadUInt32(); // opcode

        switch (opcode)
        {
            case MessageOpcode.CLIDAT_INTERROGATION_RESPONSE_EVENT:
                // No game data is patched: tell the client its files are current, then list its characters.
                client.Send(new CliDatEndDDDMsg());
                SendCharacterList(client);
                break;

            case MessageOpcode.CLIDAT_REQUEST_DATA_EVENT:
                // The game asks for a data record its own files lack. Unanswered, it waits for it forever (a new Lugian's world
                // never finished drawing, 2026-11-27). The server reads the same installed files, so it cannot send the record
                // either; it answers "not available" as the AC2RE reference server does, and logs which record it was.
                var wanted = new CliDatRequestDataMsg(data).qdid;
                client.Send(new CliDatErrorMsg { qdid = wanted, error = 1 });
                if (client.ReportedDataRequests.Add(((uint)wanted.dbType, wanted.did.id)))
                    Log.Info($"'{client.Account}'{(client.Playing is { } asking ? $" ({asking.Name})" : "")} asked for data record 0x{wanted.did.id:X8} " +
                             $"(type {wanted.dbType}, 0x{(uint)wanted.dbType:X}), which its own game files lack; answered that it is not available.");
                break;

            case MessageOpcode.CHARACTER_CREATE_EVENT:
                CreateCharacter(client, new CharacterCreateMsg(data));
                break;

            case MessageOpcode.Login__CharacterDeletion:
                var deletion = new CharacterDeletionSMsg(data);
                if (_characters.Delete(client.Account, deletion.characterId))
                {
                    RemoveGroundItems(deletion.characterId.id);
                    RemoveDeathCorpses(deletion.characterId.id);
                    Log.Info($"'{client.Account}' deleted a character.");
                    SendCharacterList(client);
                }
                break;

            case MessageOpcode.CHARACTER_ENTER_GAME_EVENT:
                EnterWorld(client, new CharacterEnterGameMsg(data).characterId);
                break;

            case MessageOpcode.Interp__InterpSEvent:
                if (client.Playing is not null) HandleScript(client, data);
                break;

            default:
                if (code == Op.SceneRenderingComplete && client.Playing is { } shown)
                {
                    client.SceneReady = true;
                    client.ProtectedUntil = Elapsed + CreatureAggression.ArrivalGrace;
                    RefreshScene(client);
                    BroadcastLevel(client); // the level, once the game has the object (also after portal travel), to all who see it
                    Script2002.SendExperience(client, shown); // and the experience after it, so the bar is drawn against it
                    SendSkills(client);
                    RestoreJournal(client);
                    Log.Info($"{shown.Name} is in the world: the client finished drawing the scene.");
                    // Friends hear of the first arrival only, not of each portal trip or recall.
                    if (!client.AnnouncedToFriends) { client.AnnouncedToFriends = true; AnnounceToFriends(client, shown, true); }
                    // Kingsland's storyline chapter, and any raid or roaming boss under way.
                    TellStory(client);
                    TellLive(client); // the content update in force and any community event on now
                    // A character that was left dead still needs the death notice and the interface lock, or the game
                    // offers no way back.
                    if (shown.Health == 0)
                    {
                        AnnounceDeath(client, "You are dead. Use Resurrect to return.");
                        client.Send(Script2002.Chat("You are dead. Use Resurrect (or type @resurrect) to return to your lifestone."));
                    }
                }
                else if (code == Op.CharacterExitGame && client.Playing is not null)
                {
                    client.Send(new RawMessage(Op.CharacterExitGame, OrderingType.PRIVATE_ORDERED, []));
                    LeaveWorld(client);
                    SendCharacterList(client);
                }
                break;
        }
    }

    private void EnterWorld(Connection client, InstanceId id)
    {
        var character = _characters.Find(client.Account, id);
        var error = character is null ? CharError.ENTER_GAME_CHARACTER_NOT_OWNED
            : _world is null ? CharError.ENTER_GAME_GENERIC
            : _clients.Values.Any(c => c.Playing == character) ? CharError.ENTER_GAME_CHARACTER_IN_WORLD
            : (CharError?)null;
        if (error is not null)
        {
            Log.Warn($"'{client.Account}' could not enter the world: {error}" +
                     (_world is null ? " (the server was started without --dats)." : "."));
            client.Send(new CharacterErrorReply(error.Value));
            return;
        }

        var at = character!.Position ?? CraftStart(character);
        character.Position ??= at;
        var starters = Script2002.StarterSkills(character.Species);
        foreach (var skill in starters) character.Skills.TryAdd(skill, 1);
        character.Skills.TryAdd(0x343, 1);
        foreach (var skill in KnownSkills(character))
            character.SkillExperience.TryAdd(skill.Id, SpentOn(character, skill));
        RefreshProfession(character);
        if (!character.StarterGearGranted && _world!.Population.Weapons.TryGetValue(character.Species, out var weapons))
        {
            foreach (var template in weapons)
                character.Items.Add(new SavedItem { Id = 0x8180000000000000UL | ((character.Id & 0xFFFFFFFF) << 8) | (uint)(character.Items.Count + 1),
                    Entity = template.Entity, Visual = template.Visual, Implement = template.Implement, Mask = template.Mask,
                    Hand = template.Hand, Name = template.Name, CombatMode = template.CombatMode,
                    Equipped = template.Implement == character.Implement ? 0x40u : 0u, Bonded = true });
            character.StarterGearGranted = true;
        }
        AttuneStartingItems(character);
        if (!character.StarterPotionGranted && _world!.Population.HealthPotion is { } potion)
        {
            character.Items.Add(new SavedItem {
                Id = NextCharacterItemId(character), Entity = potion.Entity, Visual = potion.Visual,
                Implement = potion.Implement, Mask = potion.Mask, Hand = potion.Hand, Name = potion.Name
            });
            character.StarterPotionGranted = true;
        }
        HydrateItems(character);
        PruneJournal(character, DateTimeOffset.UtcNow); // finished quests leave the journal (QuestJournal.cs)
        character.Instance++;
        if (character.Instance == 0) character.Instance = 1;
        _characters.Save();

        client.ResetOrdering();
        client.ReportedMessages.Clear();
        client.Playing = character;
        client.SceneReady = false;
        client.AnnouncedToFriends = false;
        client.Attacking = false;
        client.Target = 0;
        client.CombatMode = PeaceMode;
        client.MusicBehavior = 0; client.MusicInstrument = 0;
        client.BehaviorStamp = 0;
        client.ExperienceAgainAt = 0;
        client.Visible.Clear();
        client.SceneLifetimes.Clear();
        client.NpcTopicIndex.Clear();
        client.GreetedBy.Clear(); client.NextGreeting = 0;
        client.ShopActor = 0; client.ShopExpiresAt = 0;
        client.TeleportStamp = client.ForceStamp = client.PositionStamp = 0;
        client.Movement = new MovementTracker();
        client.Movement.Reset(at.Cell, at.X, at.Y, Elapsed);

        // The player's id and region, then the avatar object, then the character's own data.
        client.Send(new RawMessage(Op.CreatePlayer, OrderingType.UNORDERED, WorldData.CreatePlayer(character.Id)));
        client.Send(new RawMessage(Op.CreateObject, OrderingType.UNORDERED, _world!.CreateObject(character, at, character.Instance)));
        client.Send(new RawMessage(Op.PlayerDescription, OrderingType.PRIVATE_ORDERED, _world.PlayerDescription(character)));
        foreach (var item in character.Items) client.Send(Script2002.Item(character, item));
        client.Send(Script2002.Initialize(character));
        Script2002.SendVitals(client, character);
        Script2002.SendExperience(client, character);
        // The level the target panel and experience bar show goes out once the scene is drawn (see VisualLevel): before that
        // the game may not have the object yet, and a visual update it drops would leave a gap in the object's sequence.
        Log.Info($"{character.Name} is entering the world at cell 0x{at.Cell:X8} ({at.X:F1}, {at.Y:F1}, {at.Z:F1}).");
    }

    private void LeaveWorld(Connection client)
    {
        if (client.Playing is not { } character) return;
        foreach (var observer in _clients.Values.Where(other => other != client))
        {
            foreach (var item in character.Items.Where(item => item.Equipped != 0))
                if (observer.Visible.Remove(item.Id)) observer.Send(DestroyObject(item.Id));
            if (observer.Visible.Remove(character.Id)) observer.Send(DestroyObject(character.Id));
        }
        if (client.FellowshipName is not null) LeaveFellowship(client);
        if (client.AnnouncedToFriends) AnnounceToFriends(client, character, false);
        client.AnnouncedToFriends = false;
        // A death's changes still waiting for Resurrect are in the saved state already; the next login sends it whole.
        client.PendingDeathRemovals.Clear(); client.PendingDeathItems.Clear(); client.PendingDeathInitialize = false;
        client.Effects.Clear();
        client.Playing = null;
        client.SceneReady = false;
        client.Visible.Clear();
        client.ShopActor = 0; client.ShopExpiresAt = 0;
        client.Attacking = false;
        _characters.Save();
        Log.Info($"{character.Name} left the world" +
                 (character.Position is { } at ? $" at cell 0x{at.Cell:X8} ({at.X:F1}, {at.Y:F1}, {at.Z:F1})." : "."));
        // Real speeds, so the movement limit can be set from real play rather than guessed.
        Log.Info($"Movement: {character.Name}'s fastest normal move this stay was {client.Movement.Fastest:0.0} m/s; " +
                 $"{client.Movement.Reported} move(s) were faster than {MovementTracker.MaxSpeed:0} m/s.");
    }

    private void Remove(Connection client)
    {
        LeaveWorld(client);
        _clients.Remove(client.Id);
    }

    private void CreateCharacter(Connection client, CharacterCreateMsg request)
    {
        var (response, character) = _characters.Create(client.Account, request);
        if (character is null)
        {
            Log.Info($"Refused a new character for '{client.Account}': {response}.");
            client.Send(new CharacterCreatedReply(response, CharacterEntry.None));
            return;
        }

        Log.Info($"'{client.Account}' created {character.Name} ({character.Species} {character.Sex} {character.Class}).");
        client.Send(new CharacterCreatedReply(CharGenResponse.Ok, CharacterStore.Entry(character)));
    }

    private void SendCharacterList(Connection client)
    {
        var characters = _characters.For(client.Account).Select(CharacterStore.Entry).ToList();
        client.Send(new CharacterListReply(client.Account, characters));
        Log.Info($"Sent '{client.Account}' {characters.Count} character(s).");
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _logonSocket.Dispose();
            _gameSocket.Dispose();
            if (_positionsChanged)
            {
                try { _characters.Save(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Log.Warn($"Could not save positions on shutdown: {ex.Message}");
                }
            }
        }
    }
}
