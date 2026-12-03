using System;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Managing.Transporting;
using FishNet.Transporting;
using FishNet.Transporting.Tugboat;
using UnityEngine;

namespace MeowDeep
{
    public enum RadioOp : byte { Hello=1, Welcome, Refused, Snapshot, Input, Chat, Voice, Command, Output }
    public struct RadioPacket : IBroadcast
    {
        public RadioOp op;
        public string text;
        public byte[] data;
        public RadioPacket(RadioOp operation, string content, byte[] binary=null)
        { op=operation; text=content; data=binary; }
    }

    internal interface IRadioWire : IDisposable
    {
        int Ping { get; }
        void ToServer(RadioPacket packet, bool reliable);
        void ToPeer(int peer, RadioPacket packet, bool reliable);
        void DisconnectPeer(int peer);
    }

    internal sealed class LanWire : IRadioWire
    {
        NetworkManager manager;
        bool server, closed;
        public int Ping => manager && manager.TimeManager ? (int)manager.TimeManager.RoundTripTime : 0;

        public void Open(bool host, string address)
        {
            server = host;
            var prefab = Resources.Load<GameObject>("MeowDeep/LanRadio");
            if (!prefab || prefab.activeSelf) throw new InvalidOperationException("Отсутствует сетевой префаб LAN.");
            var root = UnityEngine.Object.Instantiate(prefab);
            manager = root.GetComponent<NetworkManager>();
            var transport = root.GetComponent<Tugboat>();
            root.GetComponent<TransportManager>().Transport = transport;
            transport.SetPort(7770);
            transport.SetClientAddress(address);
            transport.SetServerBindAddress("0.0.0.0", IPAddressType.IPv4);
            root.SetActive(true);
            manager.ServerManager.OnServerConnectionState += ServerState;
            manager.ServerManager.OnRemoteConnectionState += PeerState;
            manager.ClientManager.OnClientConnectionState += ClientState;
            manager.ClientManager.OnAuthenticated += Authenticated;
            manager.ServerManager.RegisterBroadcast<RadioPacket>(IncomingGuest);
            manager.ClientManager.RegisterBroadcast<RadioPacket>(IncomingHost);
            if (!(server ? manager.ServerManager.StartConnection() : manager.ClientManager.StartConnection()))
                throw new InvalidOperationException("Не удалось запустить Tugboat. Проверьте IPv4 и порт 7770.");
        }
        void ServerState(ServerConnectionStateArgs state)
        {
            if (closed || !server) return;
            if (state.ConnectionState==LocalConnectionState.Started) RadioLink.HostOnline();
            else if (state.ConnectionState==LocalConnectionState.Stopped) RadioLink.QueueFailure("LAN-сервер остановлен. Проверьте доступность UDP 7770.");
        }
        void ClientState(ClientConnectionStateArgs state)
        {
            if (!closed && !server && state.ConnectionState==LocalConnectionState.Stopped)
                RadioLink.QueueFailure("Соединение с LAN-хостом закрыто.");
        }
        void PeerState(NetworkConnection connection, RemoteConnectionStateArgs state)
        {
            if (closed) return;
            if (state.ConnectionState==RemoteConnectionState.Started) RadioLink.PeerArrived(connection.ClientId);
            else if (state.ConnectionState==RemoteConnectionState.Stopped) RadioLink.PeerLeft(connection.ClientId);
        }
        void Authenticated() { if (!closed && !server) RadioLink.Identify(); }
        void IncomingGuest(NetworkConnection conn, RadioPacket packet, Channel channel)
        { if (!closed && server) RadioLink.FromGuest(conn.ClientId,packet); }
        void IncomingHost(RadioPacket packet, Channel channel)
        { if (!closed && !server) RadioLink.FromHost(packet); }

        Channel Route(RadioPacket packet, bool reliable)
        {
            if (reliable) return Channel.Reliable;
            int bytes = (packet.data?.Length ?? 0) + System.Text.Encoding.UTF8.GetByteCount(packet.text ?? "") + 24;
            return manager.TransportManager.GetReliableChannelIfOverMTU(bytes, Channel.Unreliable);
        }
        public void ToServer(RadioPacket packet, bool reliable)
        { if (!closed && manager.ClientManager.Started) manager.ClientManager.Broadcast(packet,Route(packet,reliable)); }
        public void ToPeer(int peer, RadioPacket packet, bool reliable)
        {
            if (!closed && manager.ServerManager.Clients.TryGetValue(peer,out var conn))
                conn.Broadcast(packet,true,Route(packet,reliable));
        }
        public void DisconnectPeer(int peer)
        { if (!closed && manager.ServerManager.Clients.TryGetValue(peer,out var conn)) conn.Disconnect(false); }
        public void Dispose()
        {
            closed = true;
            if (!manager) return;
            // Stop a connection even if the transport is still starting.
            var t = manager.GetComponent<Tugboat>();
            if (t && t.GetConnectionState(false)!=LocalConnectionState.Stopped) manager.ClientManager.StopConnection();
            if (t && t.GetConnectionState(true)!=LocalConnectionState.Stopped) manager.ServerManager.StopConnection(true);
            UnityEngine.Object.Destroy(manager.gameObject);
        }
    }
}
