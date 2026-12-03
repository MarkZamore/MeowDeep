using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Fusion;
using Fusion.Sockets;
using UnityEngine;

namespace MeowDeep.Cloud
{
    public sealed class PhotonRoom : INetworkAdapter, INetworkRunnerCallbacks
    {
        static Task stopping = Task.CompletedTask;
        const int StreamProtocol = 0x4d444533;
        const int LatestState = 1, Acknowledgement = 2, ReplicationReceipt = 3;
        const int SupportsReplication = 1;
        // At 15 snapshots/s, three packets can be awaiting ACK at 150 ms RTT.
        // The fourth slot accommodates a frame of dispatch delay on either end.
        const int MaxStateInFlight = 4;
        const double InputSendInterval = 1d / 24;
        static readonly byte[] acknowledged = { 1 };

        sealed class StreamWindow
        {
            public readonly HashSet<int> inFlight = new();
            public bool pending;
            public RadioPacket next;
            public bool received;
            public int lastReceived;
            public double nextSend;
            public bool wantsPages;
            public double replicatedUntil;
        }

        readonly CancellationTokenSource lifetime = new();
        readonly List<LobbyInfo> rooms = new();
        readonly List<FusionCheckpoint> pages = new();
        readonly List<FusionCheckpoint> receivedPages = new();
        readonly List<NetworkObject> completePages = new();
        readonly HashSet<PlayerRef> announced = new();
        readonly Queue<RadioPacket> beforeReady = new();
        readonly Dictionary<PlayerRef, StreamWindow> windows = new();
        NetworkRunner runner;
        NetworkObject checkpointPrefab;
        CrewVoice voice;
        LobbyInfo current;
        string identity, previousHost, publishedStage, browseRegion;
        string connectionId;
        bool host, ready, disposed, migrating, browsing, migratedRunnerStarted, cloudRestoreSeen;
        int browseGeneration, latestRevision, streamSequence, lastNativeRevision = -1, replicatedScene = -1;
        RadioPacket resumed, latest;
        bool initialUpload, uploadInProgress;
        double nextUpload;
        double nextReceipt;

        public int Ping => runner && runner.IsRunning && !host ? (int)(1000 * runner.GetPlayerRtt(runner.LocalPlayer)) : 0;
        public bool Talking => voice && voice.Talking;
        public IReadOnlyList<LobbyInfo> Rooms => rooms;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register() => NetworkAdapters.Internet = () => new PhotonRoom();

        NetworkRunner CreateRunner()
        {
            var root = new GameObject("MeowDeep / Fusion");
            UnityEngine.Object.DontDestroyOnLoad(root);
            runner = root.AddComponent<NetworkRunner>();
            runner.ProvideInput = false;
            runner.AddCallbacks(this);
            return runner;
        }

        public async void Browse(string location)
        {
            try
            {
                string region = location?.Trim().ToLowerInvariant() ?? "";
                if (browsing && browseRegion == region) return;
                browsing = true;
                browseRegion = region;
                rooms.Clear();
                int generation = ++browseGeneration;
                if (runner) Retire(runner, ShutdownReason.Ok);
                await stopping;
                if (disposed || generation != browseGeneration) return;
                var settings = FusionSettings.ForRegion(region);
                var source = CreateRunner();
                var result = await source.JoinSessionLobby(SessionLobby.ClientServer,
                    customAppSettings: settings.CustomPhotonAppSettings, cancellationToken: lifetime.Token);
                if (!result.Ok && IsCurrent(source)) RadioLink.QueueFailure("Каталог Fusion недоступен. " + result.ShutdownReason);
            }
            catch (Exception e) { Failure(e); }
        }

        public void Open(bool server, LobbyInfo room, string localId)
        {
            current = room;
            identity = localId;
            // Photon keeps an abruptly disconnected actor inactive for its room TTL.
            // Each explicit connection gets a transport identity. The application
            // authenticates the durable character separately in its admission challenge.
            connectionId = Guid.NewGuid().ToString("N");
            host = server;
            StartRunner(null);
        }

        async void StartRunner(HostMigrationToken migration)
        {
            try
            {
                await stopping;
                if (disposed) return;
                var args = FusionSettings.ForRegion(current.location);
                args.Config = NetworkProjectConfig.Global;
                args.Config.Simulation.ReplicationFeatures = NetworkProjectConfig.ReplicationFeatures.InterestManagement;
                args.Config.Simulation.HostMigration = true;
                // World snapshots span several transport packets. Allow a fragmented
                // snapshot and acknowledgement traffic to drain in the same network send.
                args.Config.Network.GameReliableChannelSendCount = Math.Max(4, args.Config.Network.GameReliableChannelSendCount);
                args.Config.Network.GameChannelSendCount = Math.Max(4, args.Config.Network.GameChannelSendCount);
                args.StartGameCancellationToken = lifetime.Token;
                args.HostMigrationToken = migration;
                args.HostMigrationResume = Restore;
                args.PlayerCount = 6;
                args.AuthValues = new() { UserId = connectionId };
                args.ConnectionToken = ConnectionProof(Guid.NewGuid().ToByteArray());
                args.SessionName = current.id;
                args.GameMode = host ? GameMode.Host : GameMode.Client;
                args.EnableClientSessionCreation = false;
                if (host && migration == null)
                {
                    args.IsVisible = true;
                    args.IsOpen = true;
                    args.SessionProperties = Properties(current);
                    publishedStage = current.stage;
                }
                var configured = Resources.Load<GameObject>("MeowDeep/FusionCheckpoint");
                checkpointPrefab = configured ? configured.GetComponent<NetworkObject>() : null;
                if (!checkpointPrefab) throw new InvalidOperationException("Не подготовлен сетевой префаб FusionCheckpoint.");
                CreateRunner();
                var active = runner;
                var result = await active.StartGame(args);
                if (!IsCurrent(active)) return;
                if (!result.Ok)
                    throw new InvalidOperationException("Не удалось войти в комнату Fusion. Проверьте пароль и свободные места. " + result.ShutdownReason);
                host = active.IsServer;
                current.location = active.SessionInfo.Region;
                if (migration != null && host)
                {
                    // StartGame may finish before Fusion invokes HostMigrationResume
                    // on its first simulation tick. Wait for both before assigning authority.
                    migratedRunnerStarted = true;
                    return;
                }
                ready = true;
                migrating = false;
                if (migration != null) RadioLink.ResumeClient();
                else if (host) RadioLink.HostOnline();
                if (host)
                    foreach (var player in active.ActivePlayers) Announce(player);
                else
                    while (beforeReady.Count > 0) Receive(beforeReady.Dequeue());
            }
            catch (Exception e) { Failure(e); }
        }

        byte[] ConnectionProof(byte[] salt)
        {
            // The session id scopes the proof to this room. The shared admission challenge
            // subsequently binds the player's independent reconnect credential to the transport.
            using var mac = new HMACSHA256(Encoding.UTF8.GetBytes(RadioLink.RoomPassword ?? ""));
            var message = Encoding.UTF8.GetBytes(current.id + "/" + Convert.ToBase64String(salt));
            var token = new byte[48];
            Buffer.BlockCopy(salt, 0, token, 0, 16);
            Buffer.BlockCopy(mac.ComputeHash(message), 0, token, 16, 32);
            return token;
        }

        static Dictionary<string, SessionProperty> Properties(LobbyInfo room) => new()
        {
            ["protocol"] = RadioLink.Protocol, ["title"] = room.name ?? "", ["stage"] = room.stage ?? "",
            ["locked"] = room.locked ? 1 : 0
        };

        public void OnSessionListUpdated(NetworkRunner source, List<SessionInfo> entries)
        {
            if (!IsCurrent(source) || !browsing) return;
            rooms.Clear();
            foreach (var entry in entries)
            {
                var props = entry.Properties;
                if (props == null || !entry.IsVisible || !entry.IsOpen || !Guid.TryParseExact(entry.Name, "N", out _) ||
                    !props.TryGetValue("protocol", out var version) || !version.IsString || (string)version != RadioLink.Protocol ||
                    !props.TryGetValue("title", out var title) || !title.IsString ||
                    !props.TryGetValue("stage", out var floor) || !floor.IsString ||
                    !props.TryGetValue("locked", out var locked) || !locked.IsInt) continue;
                rooms.Add(new LobbyInfo { id = entry.Name, name = (string)title, stage = (string)floor, locked = (int)locked != 0,
                    location = entry.Region, mode = NetworkMode.Internet, players = entry.PlayerCount, capacity = entry.MaxPlayers });
            }
        }

        public void OnConnectRequest(NetworkRunner source, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token)
        {
            if (!IsCurrent(source) || !host || token == null || token.Length != 48) { request.Refuse(); return; }
            var expected = ConnectionProof(token.AsSpan(0, 16).ToArray());
            int diff = 0;
            for (int i = 16; i < token.Length; i++) diff |= token[i] ^ expected[i];
            if (diff == 0) request.Accept(); else request.Refuse();
        }

        public void OnPlayerJoined(NetworkRunner source, PlayerRef player)
        {
            if (IsCurrent(source) && ready && host) Announce(player);
        }

        void Announce(PlayerRef player)
        {
            if (player.IsRealPlayer && player != runner.LocalPlayer && announced.Add(player))
                RadioLink.PeerArrived(player.RawEncoded);
        }

        public void OnPlayerLeft(NetworkRunner source, PlayerRef player)
        {
            if (IsCurrent(source)) windows.Remove(player);
            if (IsCurrent(source) && ready && host && announced.Remove(player))
                RadioLink.PeerLeft(player.RawEncoded);
        }

        public void ToServer(RadioPacket packet, bool reliable) => Send(PlayerRef.None, packet, reliable);
        public void ToPeer(int peer, RadioPacket packet, bool reliable) => Send(PlayerRef.FromEncoded(peer), packet, reliable);

        void Send(PlayerRef destination, RadioPacket packet, bool reliable)
        {
            if (!ready || !runner || !runner.IsRunning) return;
            if (reliable)
            {
                Transmit(destination, ReliableKey.FromInts(StreamProtocol, unchecked(++streamSequence)), FusionPacket.Encode(packet));
                return;
            }
            var window = Window(destination);
            if (packet.op == RadioOp.Snapshot && Time.realtimeSinceStartupAsDouble < window.replicatedUntil) return;
            window.next = packet;
            window.pending = true;
            Flush(destination, window);
        }

        void Flush(PlayerRef destination, StreamWindow window)
        {
            if (!window.pending || window.inFlight.Count == MaxStateInFlight) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (destination.IsNone && now < window.nextSend) return;
            var bytes = FusionPacket.Encode(window.next);
            int sequence = unchecked(++streamSequence);
            window.inFlight.Add(sequence);
            window.pending = false;
            window.next = default;
            if (destination.IsNone) window.nextSend = now + InputSendInterval;
            try { Transmit(destination, ReliableKey.FromInts(StreamProtocol, sequence, LatestState), bytes); }
            catch
            {
                window.inFlight.Remove(sequence);
                throw;
            }
        }

        StreamWindow Window(PlayerRef remote)
        {
            if (!windows.TryGetValue(remote, out var window)) windows.Add(remote, window = new StreamWindow());
            return window;
        }

        void Transmit(PlayerRef destination, ReliableKey key, byte[] bytes)
        {
            if (destination.IsNone) runner.SendReliableDataToServer(key, bytes);
            else runner.SendReliableDataToPlayer(destination, key, bytes);
        }

        public void OnReliableDataReceived(NetworkRunner source, PlayerRef sender, ReliableKey key, ReadOnlySpan<byte> bytes)
        {
            key.GetInts(out int protocol, out int sequence, out int stream, out int capability);
            if (protocol != StreamProtocol || !IsCurrent(source)) return;
            var remote = source.IsServer ? sender : PlayerRef.None;
            if (stream == ReplicationReceipt)
            {
                if (source.IsServer && windows.TryGetValue(remote, out var receiver) && receiver.wantsPages)
                    receiver.replicatedUntil = Time.realtimeSinceStartupAsDouble + 1.5;
                return;
            }
            if (stream == Acknowledgement)
            {
                if (!windows.TryGetValue(remote, out var window) || !window.inFlight.Remove(sequence)) return;
                if (source.IsServer && capability == SupportsReplication && !window.wantsPages && RadioLink.PeerId(sender.RawEncoded) != null)
                {
                    window.wantsPages = true;
                    foreach (var page in pages) page.Object.SetPlayerAlwaysInterested(sender, true);
                }
                if (ready && source.IsRunning) Flush(remote, window);
                return;
            }
            if ((source.IsServer && bytes.Length > 16 * 1024) ||
                !FusionPacket.TryRead(bytes, out var packet)) return;
            if (stream == LatestState && source.IsRunning && (!source.IsServer || announced.Contains(sender)))
            {
                // Independent streams may complete out of order. ACK each transfer
                // so the sender can progress, but apply only the newest state sample.
                Transmit(remote, ReliableKey.FromInts(StreamProtocol, sequence, Acknowledgement,
                    source.IsServer ? 0 : SupportsReplication), acknowledged);
                var window = Window(remote);
                if (window.received && unchecked(sequence - window.lastReceived) <= 0) return;
                window.received = true;
                window.lastReceived = sequence;
            }
            if (source.IsServer)
            {
                if (ready && announced.Contains(sender)) RadioLink.FromGuest(sender.RawEncoded, packet);
            }
            else // In Host Mode, only the server can open a data stream to a client.
            {
                if (ready) Receive(packet);
                else if (beforeReady.Count < 8) beforeReady.Enqueue(packet);
            }
        }

        void Receive(RadioPacket packet)
        {
            var before = Expedition.I?.State;
            RadioLink.FromHost(packet);
            var after = Expedition.I?.State;
            if (packet.op == RadioOp.Snapshot && after != null && !ReferenceEquals(before, after))
            {
                latest = packet;
                latestRevision = after.snapshot;
            }
        }

        public void DisconnectPeer(int peer)
        {
            if (ready && host && runner.IsRunning) runner.Disconnect(PlayerRef.FromEncoded(peer));
        }

        public void Publish(LobbyInfo room, RadioPacket checkpoint)
        {
            if (!ready || !host || !runner || !runner.IsRunning) return;
            if (room.stage != publishedStage)
            {
                if (runner.SessionInfo.UpdateCustomProperties(Properties(room))) publishedStage = room.stage;
            }
            var bytes = FusionPacket.Encode(checkpoint);
            int count = (bytes.Length + FusionCheckpoint.PageBytes - 1) / FusionCheckpoint.PageBytes;
            while (pages.Count < count)
            {
                var page = runner.Spawn(checkpointPrefab, flags: NetworkSpawnFlags.DontDestroyOnLoad);
                pages.Add(page.GetComponent<FusionCheckpoint>());
                foreach (var peer in windows)
                    if (peer.Value.wantsPages) page.SetPlayerAlwaysInterested(peer.Key, true);
            }
            for (int i = 0; i < count; i++) pages[i].Stage(bytes, i, Expedition.I.State.snapshot);
        }

        public void OnHostMigration(NetworkRunner source, HostMigrationToken token)
        {
            if (!IsCurrent(source) || migrating) return;
            previousHost = RadioLink.HostId;
            if (!ready || !RadioLink.IsConnected) { RadioLink.QueueFailure("Хост отключился до подтверждения входа."); return; }
            migrating = true;
            ready = false;
            migratedRunnerStarted = cloudRestoreSeen = false;
            resumed = latest;
            host = token.GameMode == GameMode.Host;
            RadioLink.BeginMigration();
            CloseVoice();
            Retire(source, ShutdownReason.HostMigration);
            pages.Clear();
            announced.Clear();
            windows.Clear();
            receivedPages.Clear();
            completePages.Clear();
            nextReceipt = 0;
            lastNativeRevision = -1;
            replicatedScene = -1;
            beforeReady.Clear();
            publishedStage = null;
            initialUpload = uploadInProgress = false;
            StartRunner(token);
        }

        void Restore(NetworkRunner source)
        {
            if (!IsCurrent(source)) return;
            int cloudRevision = -1;
            try
            {
                resumed = FusionCheckpoint.Read(source.GetResumeSnapshotNetworkObjects(), out cloudRevision);
            }
            catch (Exception error)
            {
                // An incomplete cloud upload can coincide with disconnect. The admitted
                // client's last independently received authority snapshot remains valid.
                Debug.LogWarning("MeowDeep: " + error.Message);
                resumed = default;
            }
            // The authority's reliable game snapshot can be several ticks ahead of the
            // cloud upload. Only packets already accepted by Expedition enter this cache.
            if (latest.op == RadioOp.Snapshot && (latest.hostEpoch > resumed.hostEpoch ||
                latest.hostEpoch == resumed.hostEpoch && latestRevision > cloudRevision))
                resumed = latest;
            cloudRestoreSeen = true;
            Debug.Log($"MeowDeep: Fusion resume snapshot cloud={cloudRevision}, received={latestRevision}.");
            // The pages have no player input authority. Publish respawns them on the
            // new server from the accepted snapshot with the next authority generation.
        }

        public void EnableVoice()
        {
            if (!runner || voice || string.IsNullOrEmpty(RadioLink.VoiceRoom)) return;
            voice = runner.gameObject.AddComponent<CrewVoice>();
            voice.Open(identity, RadioLink.VoiceRoom);
            runner.AddCallbacks(voice);
        }

        void CloseVoice()
        {
            if (!voice) return;
            if (runner) runner.RemoveCallbacks(voice);
            voice.Close();
            UnityEngine.Object.Destroy(voice);
            voice = null;
        }

        bool IsCurrent(NetworkRunner source) => !disposed && runner && runner == source;
        void Failure(Exception error)
        {
            if (!disposed) RadioLink.QueueFailure(error.Message);
        }

        void Retire(NetworkRunner source, ShutdownReason why)
        {
            source.RemoveCallbacks(this);
            runner = null;
            stopping = source.Shutdown(shutdownReason: why);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ready = false;
            lifetime.Cancel();
            CloseVoice();
            if (runner) Retire(runner, ShutdownReason.Ok);
            lifetime.Dispose();
        }

        public void Tick()
        {
            if (ready && !host && runner && runner.IsRunning)
            {
                if (windows.TryGetValue(PlayerRef.None, out var uplink)) Flush(PlayerRef.None, uplink);
                if (RadioLink.IsConnected) ReadReplicatedSnapshot();
            }
            if (migratedRunnerStarted && cloudRestoreSeen)
            {
                migratedRunnerStarted = false;
                migrating = false;
                ready = true;
                if (!RadioLink.ResumeHost(resumed, previousHost))
                {
                    RadioLink.QueueFailure("Не удалось восстановить подтверждённый снимок Fusion.");
                    return;
                }
                foreach (var member in runner.ActivePlayers) Announce(member);
            }
            if (!initialUpload && !uploadInProgress && ready && host && pages.Count != 0 &&
                pages[0].TotalBytes > 0 && Time.realtimeSinceStartupAsDouble >= nextUpload)
                UploadFirstSnapshot(runner);
        }

        void ReadReplicatedSnapshot()
        {
            receivedPages.Clear();
            runner.GetAllBehaviours(receivedPages);
            FusionCheckpoint first = null;
            foreach (var page in receivedPages)
                if (page.Page == 0 && page.TotalBytes > 0) { first = page; break; }
            if (!first || first.TotalBytes > FusionPacket.MaxBytes || first.Revision <= lastNativeRevision) return;

            // Pages are independent Fusion objects. Wait for every page of this
            // revision before exposing any part of the world to the simulation.
            int needed = (first.TotalBytes + FusionCheckpoint.PageBytes - 1) / FusionCheckpoint.PageBytes;
            completePages.Clear();
            foreach (var page in receivedPages)
                if (page.Page >= 0 && page.Page < needed && page.TotalBytes == first.TotalBytes && page.Revision == first.Revision)
                    completePages.Add(page.Object);
            if (completePages.Count != needed) return;
            var packet = FusionCheckpoint.Read(completePages, out int revision);
            lastNativeRevision = revision;
            if (revision > latestRevision)
            {
                Receive(packet);
                if (latestRevision == revision && replicatedScene != packet.sceneEpoch)
                {
                    replicatedScene = packet.sceneEpoch;
                    Debug.Log($"MeowDeep: Fusion replicated {Expedition.I.State.scene} revision={revision} hostEpoch={packet.hostEpoch}.");
                }
            }
            double now = Time.realtimeSinceStartupAsDouble;
            if (latestRevision < revision || now < nextReceipt) return;
            nextReceipt = now + .5;
            Transmit(PlayerRef.None, ReliableKey.FromInts(StreamProtocol, unchecked(++streamSequence), ReplicationReceipt), acknowledged);
        }

        async void UploadFirstSnapshot(NetworkRunner source)
        {
            uploadInProgress = true;
            nextUpload = Time.realtimeSinceStartupAsDouble + 2;
            try
            {
                bool success = await source.PushHostMigrationSnapshot();
                if (IsCurrent(source)) initialUpload = success;
            }
            catch (Exception error) { if (IsCurrent(source)) Debug.LogWarning(error.Message); }
            finally { if (IsCurrent(source)) uploadInProgress = false; }
        }
        public void OnShutdown(NetworkRunner source, ShutdownReason reason)
        {
            if (IsCurrent(source) && !migrating && reason != ShutdownReason.HostMigration)
                RadioLink.QueueFailure("Соединение Fusion закрыто. " + reason);
        }
        public void OnDisconnectedFromServer(NetworkRunner source, NetDisconnectReason reason) { }
        public void OnConnectFailed(NetworkRunner source, NetAddress address, NetConnectFailedReason reason) { }
        public void OnConnectedToServer(NetworkRunner source) { }
        public void OnReliableDataProgress(NetworkRunner source, PlayerRef player, ReliableKey key, float progress) { }
        public void OnObjectEnterAOI(NetworkRunner source, NetworkObject obj, PlayerRef player) { }
        public void OnObjectExitAOI(NetworkRunner source, NetworkObject obj, PlayerRef player) { }
        public void OnInput(NetworkRunner source, NetworkInput input) { }
        public void OnInputMissing(NetworkRunner source, PlayerRef player, NetworkInput input) { }
        public void OnSceneLoadStart(NetworkRunner source) { }
        public void OnSceneLoadDone(NetworkRunner source) { }
        public void OnCustomAuthenticationResponse(NetworkRunner source, Dictionary<string, object> data) { }
    }
}
