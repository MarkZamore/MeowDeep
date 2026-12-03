using System;
using System.Collections.Generic;
using System.Net;
using System.Text;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Managing.Transporting;
using FishNet.Transporting;
using FishNet.Transporting.Tugboat;
using UnityEngine;

namespace MeowDeep
{
    internal sealed class LanAdapter : INetworkAdapter, IAuthorityLease
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register() => NetworkAdapters.Lan = () => new LanAdapter();

        readonly List<int> admitted = new List<int>(5);
        readonly HashSet<int> deferredLeaves = new HashSet<int>();
        readonly Dictionary<int, VoiceBudget> voiceBudgets = new Dictionary<int, VoiceBudget>();
        sealed class VoiceBudget { public double window; public int frames; }
        NetworkManager manager;
        Tugboat tugboat;
        LanDiscovery discovery;
        LanSuccession succession, retiring;
        LanVoice voice;
        LobbyInfo room;
        string localId, departed, successor;
        IPEndPoint destination;
        RadioPacket confirmed;
        double restartAt, retryDiscovery, recoveryDeadline;
        bool server, closing, migrating, promoting, armed, connectionFailed, resumeStarted;

        public int Ping => manager && manager.TimeManager ? (int)manager.TimeManager.RoundTripTime : 0;
        public bool Talking => voice?.Talking == true;
        public string WitnessedStandby => server && succession?.Witnessed == true ? succession.Candidate : null;
        public bool HasAuthorityLease => !server || (!migrating && (succession?.HasLease ?? false));
        public IReadOnlyList<LobbyInfo> Rooms => discovery?.Rooms ?? Array.Empty<LobbyInfo>();

        public void Browse(string ipv4)
        {
            if (manager) return;
            discovery?.Dispose();
            discovery = new LanDiscovery(false, ipv4);
            discovery.Tick();
        }

        public void Open(bool host, LobbyInfo info, string id)
        {
            discovery?.Dispose();
            discovery = null;
            localId = id;
            room = info;
            var ip = host ? IPAddress.Loopback : LanDiscovery.ParseAddress(info.location);
            if (info.port < 1 || info.port > 65535) throw new ArgumentException("Недопустимый порт LAN.");
            StartWire(host, new IPEndPoint(ip, info.port));
        }

        void StartWire(bool host, IPEndPoint address)
        {
            server = host;
            connectionFailed = false;
            succession = new LanSuccession(host, localId, address.Address.ToString(), SendControl, SendControl);
            var prefab = Resources.Load<GameObject>("MeowDeep/LanRadio");
            if (!prefab || prefab.activeSelf) throw new InvalidOperationException("Отсутствует сетевой префаб LAN.");
            var root = UnityEngine.Object.Instantiate(prefab);
            manager = root.GetComponent<NetworkManager>();
            tugboat = root.GetComponent<Tugboat>();
            root.GetComponent<TransportManager>().Transport = tugboat;
            tugboat.SetPort((ushort)address.Port);
            tugboat.SetClientAddress(address.Address.ToString());
            tugboat.SetServerBindAddress("0.0.0.0", IPAddressType.IPv4);
            root.SetActive(true);
            tugboat.SetTimeout(5, false);
            tugboat.SetTimeout(7, true);
            manager.ServerManager.OnServerConnectionState += ServerState;
            manager.ServerManager.OnRemoteConnectionState += PeerState;
            manager.ClientManager.OnClientConnectionState += ClientState;
            manager.ServerManager.RegisterBroadcast<RadioPacket>(IncomingGuest);
            manager.ClientManager.RegisterBroadcast<RadioPacket>(IncomingHost);
            manager.ServerManager.RegisterBroadcast<LanControl>(ControlFromPeer);
            manager.ClientManager.RegisterBroadcast<LanControl>(ControlFromHost);
            manager.ServerManager.RegisterBroadcast<LanVoiceFrame>(VoiceFromPeer);
            manager.ClientManager.RegisterBroadcast<LanVoiceFrame>(VoiceFromHost);
            if (!(server ? manager.ServerManager.StartConnection() : manager.ClientManager.StartConnection()))
                throw new InvalidOperationException("Не удалось открыть UDP " + address.Port + ".");
        }

        void ServerState(ServerConnectionStateArgs state)
        {
            if (closing || !server) return;
            if (state.ConnectionState == LocalConnectionState.Started)
            {
                if (promoting)
                {
                    migrating = promoting = false;
                    if (!RadioLink.ResumeHost(confirmed, departed)) { RadioLink.QueueFailure("Нет подтверждённого состояния преемника."); return; }
                    room = RadioLink.CurrentRoom;
                    room.port = destination.Port;
                }
                else RadioLink.HostOnline();
                PublishDirectory();
            }
            else if (state.ConnectionState == LocalConnectionState.Stopped)
                RadioLink.QueueFailure("LAN-сервер остановлен. Проверьте доступность порта.");
        }
        void PublishDirectory()
        {
            if (discovery != null || LanDiscovery.Now < retryDiscovery) return;
            retryDiscovery = LanDiscovery.Now + 2;
            try { discovery = new LanDiscovery(true); discovery.Advertise(room); }
            catch (System.Net.Sockets.SocketException)
            {
                // Another host may briefly retain 7771 on a co-located PC during handover.
                // Previously admitted peers reconnect to the pre-probed gameplay endpoint.
            }
        }
        void ClientState(ClientConnectionStateArgs state)
        {
            if (!closing && !server && state.ConnectionState == LocalConnectionState.Stopped) connectionFailed = true;
        }
        void PeerState(NetworkConnection connection, RemoteConnectionStateArgs state)
        {
            if (closing || !server) return;
            int peer = connection.ClientId;
            if (!HasAuthorityLease)
            {
                if (state.ConnectionState == RemoteConnectionState.Stopped) deferredLeaves.Add(peer);
                return;
            }
            if (state.ConnectionState == RemoteConnectionState.Started) RadioLink.PeerArrived(peer);
            else if (state.ConnectionState == RemoteConnectionState.Stopped)
            {
                succession.PeerLeft(peer);
                voiceBudgets.Remove(peer);
                RadioLink.PeerLeft(peer);
            }
        }

        void IncomingGuest(NetworkConnection connection, RadioPacket packet, Channel channel)
        {
            if (!closing && server && HasAuthorityLease) RadioLink.FromGuest(connection.ClientId, packet);
        }
        void IncomingHost(RadioPacket packet, Channel channel)
        {
            if (closing || server) return;
            var previous = Expedition.I?.State;
            RadioLink.FromHost(packet);
            // ApplySnapshot replaces the state object atomically only for a newer valid host snapshot.
            if (packet.op == RadioOp.Snapshot && RadioLink.IsConnected && !ReferenceEquals(previous, Expedition.I.State))
            {
                confirmed = packet;
                if (migrating) { migrating = false; retiring?.Dispose(); retiring = null; }
                armed = true;
                room = RadioLink.CurrentRoom;
            }
        }
        void ControlFromPeer(NetworkConnection connection, LanControl control, Channel channel)
        {
            if (!closing && server && RadioLink.PeerId(connection.ClientId) != null)
                succession.FromPeer(connection.ClientId, tugboat.GetConnectionAddress(connection.ClientId), control);
        }
        void ControlFromHost(LanControl control, Channel channel)
        {
            if (!closing && !server && armed && RadioLink.IsConnected) succession.ReceiveLease(control);
        }
        void SendControl(int peer, LanControl control)
        {
            if (!closing && manager && manager.ServerManager.Clients.TryGetValue(peer, out var conn))
                conn.Broadcast(control, true, Channel.Reliable);
        }
        void SendControl(LanControl control)
        {
            if (!closing && manager && manager.ClientManager.Started) manager.ClientManager.Broadcast(control, Channel.Reliable);
        }

        public void EnableVoice()
        {
            succession?.Announce();
            if (voice != null) return;
            try { voice = new LanVoice(localId, SendVoice); }
            catch (Exception ex) { RadioLink.ReportVoiceStatus(ex.Message); }
        }

        void VoiceFromPeer(NetworkConnection connection, LanVoiceFrame frame, Channel channel)
        {
            if (closing || !server || !HasAuthorityLease) return;
            int peer = connection.ClientId;
            string sender = RadioLink.PeerId(peer);
            if (sender == null || !LanVoice.Valid(frame, sender)) return;
            if (!voiceBudgets.TryGetValue(peer, out var budget)) voiceBudgets[peer] = budget = new VoiceBudget();
            double now = LanDiscovery.Now;
            if (now >= budget.window + 1) { budget.window = now; budget.frames = 0; }
            if (++budget.frames > 80) return;
            frame.sender = sender;
            RouteVoice(frame);
        }
        void VoiceFromHost(LanVoiceFrame frame, Channel channel)
        {
            if (!closing && !server && RadioLink.IsConnected) voice?.Receive(frame);
        }
        void SendVoice(LanVoiceFrame frame)
        {
            if (server) { if (HasAuthorityLease) RouteVoice(frame); }
            else if (manager && manager.ClientManager.Started) manager.ClientManager.Broadcast(frame, Channel.Unreliable);
        }
        void RouteVoice(LanVoiceFrame frame)
        {
            foreach (var entry in manager.ServerManager.Clients)
            {
                string receiver = RadioLink.PeerId(entry.Key);
                if (receiver != null && RadioLink.CanHear(frame.sender, receiver))
                    entry.Value.Broadcast(frame, true, Channel.Unreliable);
            }
            if (RadioLink.CanHear(frame.sender, localId)) voice?.Receive(frame);
        }

        public void Publish(LobbyInfo listing, RadioPacket checkpoint)
        {
            if (!server || !HasAuthorityLease) return;
            room = listing;
            discovery?.Advertise(room);
        }

        public void Tick()
        {
            if (!server || HasAuthorityLease) discovery?.Tick();
            if (migrating) retiring?.TickOffline();
            if (migrating && !manager)
            {
                if (LanDiscovery.Now >= recoveryDeadline)
                {
                    RadioLink.QueueFailure("Не удалось восстановить соединение с выбранным преемником.");
                    return;
                }
                if (LanDiscovery.Now < restartAt || (promoting && retiring?.CanPromote != true)) return;
                if (promoting) { retiring.Dispose(); retiring = null; }
                try
                {
                    if (!promoting && !resumeStarted)
                    {
                        room.location = destination.Address.ToString();
                        room.port = destination.Port;
                        resumeStarted = true;
                        RadioLink.ResumeClient(successor);
                    }
                    StartWire(promoting, destination);
                }
                catch (Exception ex) { RadioLink.QueueFailure(ex.Message); }
                return;
            }
            if (!manager) return;
            if (server && !migrating && !HasAuthorityLease)
            {
                if (succession.CanWaitForWitness) succession.Tick(admitted);
                else LoseHost();
                return;
            }
            if (connectionFailed)
            {
                if (migrating && !promoting && destination != null)
                {
                    StopWire();
                    restartAt = LanDiscovery.Now + .6;
                }
                else LoseHost();
                return;
            }
            if (!RadioLink.IsConnected) return;
            if (server)
            {
                foreach (int peer in deferredLeaves)
                {
                    succession.PeerLeft(peer);
                    voiceBudgets.Remove(peer);
                    RadioLink.PeerLeft(peer);
                }
                deferredLeaves.Clear();
                PublishDirectory();
            }
            admitted.Clear();
            if (server)
                foreach (int peer in manager.ServerManager.Clients.Keys)
                    if (RadioLink.PeerId(peer) != null) admitted.Add(peer);
            succession.Tick(admitted);
            voice?.Tick();
        }

        void LoseHost()
        {
            if (succession == null || !succession.HasPlan || (!server && !armed))
            {
                RadioLink.QueueFailure("Связь с хостом потеряна до подтверждения доступного преемника.");
                return;
            }
            departed = RadioLink.HostId;
            successor = succession.Candidate;
            recoveryDeadline = LanDiscovery.Now + 45;
            resumeStarted = false;
            destination = succession.Destination;
            promoting = !server && succession.Candidate == localId;
            restartAt = promoting ? succession.PromotionTime : LanDiscovery.Now + .8;
            if (!promoting && !server) restartAt = Math.Max(restartAt, succession.PromotionTime + .5);
            migrating = true;
            RadioLink.BeginMigration();
            retiring = succession;
            succession = null;
            StopWire();
        }

        public void ToServer(RadioPacket packet, bool reliable)
        {
            if (!closing && manager && manager.ClientManager.Started) manager.ClientManager.Broadcast(packet, Route(packet, reliable));
        }
        public void ToPeer(int peer, RadioPacket packet, bool reliable)
        {
            if (HasAuthorityLease && !closing && manager && manager.ServerManager.Clients.TryGetValue(peer, out var conn))
                conn.Broadcast(packet, true, Route(packet, reliable));
        }
        Channel Route(RadioPacket packet, bool reliable)
        {
            if (reliable) return Channel.Reliable;
            int bytes = (packet.data?.Length ?? 0) + Encoding.UTF8.GetByteCount(packet.text ?? "") + 32;
            return manager.TransportManager.GetReliableChannelIfOverMTU(bytes, Channel.Unreliable);
        }
        public void DisconnectPeer(int peer)
        {
            if (!closing && manager && manager.ServerManager.Clients.TryGetValue(peer, out var conn)) conn.Disconnect(false);
        }

        void StopWire()
        {
            closing = true;
            voice?.Dispose(); voice = null;
            succession?.Dispose(); succession = null;
            discovery?.Dispose(); discovery = null;
            voiceBudgets.Clear(); admitted.Clear(); deferredLeaves.Clear();
            armed = connectionFailed = false;
            if (manager)
            {
                manager.ServerManager.OnServerConnectionState -= ServerState;
                manager.ServerManager.OnRemoteConnectionState -= PeerState;
                manager.ClientManager.OnClientConnectionState -= ClientState;
                manager.ServerManager.UnregisterBroadcast<RadioPacket>(IncomingGuest);
                manager.ClientManager.UnregisterBroadcast<RadioPacket>(IncomingHost);
                manager.ServerManager.UnregisterBroadcast<LanControl>(ControlFromPeer);
                manager.ClientManager.UnregisterBroadcast<LanControl>(ControlFromHost);
                manager.ServerManager.UnregisterBroadcast<LanVoiceFrame>(VoiceFromPeer);
                manager.ClientManager.UnregisterBroadcast<LanVoiceFrame>(VoiceFromHost);
                if (tugboat && tugboat.GetConnectionState(false) != LocalConnectionState.Stopped) manager.ClientManager.StopConnection();
                if (tugboat && tugboat.GetConnectionState(true) != LocalConnectionState.Stopped) manager.ServerManager.StopConnection(true);
                UnityEngine.Object.Destroy(manager.gameObject);
                manager = null;
            }
            closing = false;
        }
        public void Dispose() { succession?.Relinquish(); retiring?.Dispose(); retiring = null; StopWire(); }
    }
}
