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
        static readonly Dictionary<NetworkRunner, PhotonRoom> owners = new();
        static Task stopping = Task.CompletedTask;

        readonly CancellationTokenSource lifetime = new();
        readonly List<LobbyInfo> rooms = new();
        readonly List<FusionCheckpoint> pages = new();
        readonly HashSet<PlayerRef> announced = new();
        readonly Queue<RadioPacket> beforeReady = new();
        NetworkRunner runner;
        NetworkObject checkpointPrefab;
        CrewVoice voice;
        LobbyInfo current;
        string identity, previousHost, publishedStage;
        bool host, ready, disposed, migrating, browsing;
        int revision;
        RadioPacket resumed;

        public int Ping => runner && runner.IsRunning && !host ? (int)(1000 * runner.GetPlayerRtt(runner.LocalPlayer)) : 0;
        public bool Talking => voice && voice.Talking;
        public IReadOnlyList<LobbyInfo> Rooms => rooms;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register() => NetworkAdapters.Internet = () => new PhotonRoom();

        static StartGameArgs Settings(string region)
        {
            var settings = FusionSettings.Copy();
            if (!Guid.TryParse(settings.AppIdFusion, out _) || !Guid.TryParse(settings.AppIdVoice, out _))
                throw new InvalidOperationException("Укажите App ID Fusion 2 и Voice в PhotonAppSettings.");
            settings.AppVersion = RadioLink.Protocol;
            settings.FixedRegion = string.IsNullOrWhiteSpace(region) ? "eu" : region.Trim().ToLowerInvariant();
            return new StartGameArgs { CustomPhotonAppSettings = settings };
        }

        NetworkRunner CreateRunner()
        {
            var root = new GameObject("MeowDeep / Fusion");
            UnityEngine.Object.DontDestroyOnLoad(root);
            runner = root.AddComponent<NetworkRunner>();
            runner.ProvideInput = false;
            runner.AddCallbacks(this);
            owners.Add(runner, this);
            return runner;
        }

        public async void Browse(string location)
        {
            try
            {
                await stopping;
                if (disposed) return;
                browsing = true;
                var settings = Settings(location);
                CreateRunner();
                var result = await runner.JoinSessionLobby(SessionLobby.ClientServer,
                    customAppSettings: settings.CustomPhotonAppSettings, cancellationToken: lifetime.Token);
                if (!result.Ok && !disposed) RadioLink.QueueFailure("Каталог Fusion недоступен. " + result.ShutdownReason);
            }
            catch (Exception e) { Failure(e); }
        }

        public void Open(bool server, LobbyInfo room, string localId)
        {
            current = room;
            identity = localId;
            host = server;
            StartRunner(null);
        }

        async void StartRunner(HostMigrationToken migration)
        {
            try
            {
                await stopping;
                if (disposed) return;
                var args = Settings(current.location);
                args.StartGameCancellationToken = lifetime.Token;
                args.HostMigrationToken = migration;
                args.HostMigrationResume = Restore;
                args.PlayerCount = 6;
                args.AuthValues = new() { UserId = identity };
                args.ConnectionToken = ConnectionProof(Guid.NewGuid().ToByteArray());
                args.SessionName = current.id;
                args.GameMode = host ? GameMode.Host : GameMode.Client;
                args.EnableClientSessionCreation = false;
                if (host && migration == null)
                {
                    args.IsVisible = true;
                    args.IsOpen = true;
                    args.SessionProperties = Properties(current);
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
                ready = true;
                migrating = false;
                host = active.IsServer;
                if (migration == null)
                {
                    if (host) RadioLink.HostOnline();
                }
                else if (host)
                {
                    if (!RadioLink.ResumeHost(resumed, previousHost))
                        throw new InvalidOperationException("Не удалось восстановить состояние отряда.");
                }
                else RadioLink.ResumeClient();
                if (host)
                    foreach (var player in active.ActivePlayers) Announce(player);
                else
                    while (beforeReady.Count > 0) RadioLink.FromHost(beforeReady.Dequeue());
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
                if (!entry.IsVisible || !entry.IsOpen || !Guid.TryParseExact(entry.Name, "N", out _) ||
                    !props.TryGetValue("protocol", out var version) || version.PropertyValue as string != RadioLink.Protocol ||
                    !props.TryGetValue("title", out var title) || !(title.PropertyValue is string name) ||
                    !props.TryGetValue("stage", out var floor) || !(floor.PropertyValue is string stage) ||
                    !props.TryGetValue("locked", out var locked) || !(locked.PropertyValue is int flag)) continue;
                rooms.Add(new LobbyInfo { id = entry.Name, name = name, stage = stage, locked = flag != 0,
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
            if (IsCurrent(source) && ready && host && announced.Remove(player))
                RadioLink.PeerLeft(player.RawEncoded);
        }

        public void ToServer(RadioPacket packet, bool reliable) => Send(PlayerRef.None, packet, reliable);
        public void ToPeer(int peer, RadioPacket packet, bool reliable) => Send(PlayerRef.FromEncoded(peer), packet, reliable);

        void Send(PlayerRef destination, RadioPacket packet, bool reliable)
        {
            if (!ready || !runner || !runner.IsRunning) return;
            var bytes = FusionPacket.Encode(packet);
            if (bytes.Length > 400) FusionCheckpoint.Rpc_Stream(runner, destination, bytes);
            else if (reliable) FusionCheckpoint.Rpc_Control(runner, destination, bytes);
            else FusionCheckpoint.Rpc_Motion(runner, destination, bytes);
        }

        internal static void Dispatch(NetworkRunner source, PlayerRef sender, byte[] bytes)
        {
            if (!owners.TryGetValue(source, out var session) || !session.IsCurrent(source) ||
                bytes == null || (source.IsServer && bytes.Length > 16 * 1024) ||
                !FusionPacket.TryRead(bytes, out var packet)) return;
            if (source.IsServer)
            {
                if (session.ready && session.announced.Contains(sender)) RadioLink.FromGuest(sender.RawEncoded, packet);
            }
            else if (sender.IsNone)
            {
                if (session.ready) RadioLink.FromHost(packet);
                else if (session.beforeReady.Count < 8) session.beforeReady.Enqueue(packet);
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
                pages.Add(runner.Spawn(checkpointPrefab).GetComponent<FusionCheckpoint>());
            revision++;
            for (int i = 0; i < count; i++) pages[i].Stage(bytes, i, revision);
        }

        public void OnHostMigration(NetworkRunner source, HostMigrationToken token)
        {
            if (!IsCurrent(source) || migrating) return;
            previousHost = RadioLink.HostId;
            if (!ready || !RadioLink.IsConnected) { RadioLink.QueueFailure("Хост отключился до подтверждения входа."); return; }
            migrating = true;
            ready = false;
            host = token.GameMode == GameMode.Host;
            RadioLink.BeginMigration();
            CloseVoice();
            Retire(source, ShutdownReason.HostMigration);
            pages.Clear();
            announced.Clear();
            beforeReady.Clear();
            publishedStage = null;
            StartRunner(token);
        }

        void Restore(NetworkRunner source)
        {
            if (!IsCurrent(source)) return;
            resumed = FusionCheckpoint.Read(source.GetResumeSnapshotNetworkObjects());
            // The pages have no player input authority. Publish respawns them on the
            // new server from the accepted snapshot with the next authority generation.
        }

        public void EnableVoice()
        {
            if (!runner || voice || string.IsNullOrEmpty(RadioLink.VoiceRoom)) return;
            voice = runner.gameObject.AddComponent<CrewVoice>();
            voice.Open(identity, RadioLink.VoiceRoom);
        }

        void CloseVoice()
        {
            if (!voice) return;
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
            owners.Remove(source);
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

        public void Tick() { }
        public void OnShutdown(NetworkRunner source, ShutdownReason reason)
        {
            if (IsCurrent(source) && !migrating && reason != ShutdownReason.HostMigration)
                RadioLink.QueueFailure("Соединение Fusion закрыто. " + reason);
        }
        public void OnDisconnectedFromServer(NetworkRunner source, NetDisconnectReason reason) { }
        public void OnConnectFailed(NetworkRunner source, NetAddress address, NetConnectFailedReason reason) { }
        public void OnConnectedToServer(NetworkRunner source) { }
        public void OnReliableDataReceived(NetworkRunner source, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> data) { }
        public void OnReliableDataProgress(NetworkRunner source, PlayerRef player, ReliableKey key, float progress) { }
        public void OnObjectEnterAOI(NetworkRunner source, NetworkObject obj, PlayerRef player) { }
        public void OnObjectExitAOI(NetworkRunner source, NetworkObject obj, PlayerRef player) { }
        public void OnInput(NetworkRunner source, NetworkInput input) { }
        public void OnInputMissing(NetworkRunner source, PlayerRef player, NetworkInput input) { }
        public void OnSceneLoadStart(NetworkRunner source) { }
        public void OnSceneLoadDone(NetworkRunner source) { }
        public void OnUserSimulationMessage(NetworkRunner source, SimulationMessagePtr message) { }
        public void OnCustomAuthenticationResponse(NetworkRunner source, Dictionary<string, object> data) { }
    }
}
