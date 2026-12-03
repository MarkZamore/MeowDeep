using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using UnityEngine;

namespace MeowDeep
{
    // A query originates at an ephemeral port, including on loopback. Only hosts bind 7771.
    internal sealed class LanDiscovery : IDisposable
    {
        public const int Port = 7771;
        const string Prefix = "MeowDeep:list:3 ";
        readonly Dictionary<string, double> seen = new Dictionary<string, double>();
        readonly List<LobbyInfo> rooms = new List<LobbyInfo>();
        readonly List<IPAddress> targets = new List<IPAddress>();
        readonly UdpClient socket;
        readonly string nonce = Guid.NewGuid().ToString("N");
        double nextQuery;
        LobbyInfo advertised;
        internal IReadOnlyList<LobbyInfo> Rooms => rooms;
        internal static double Now => (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;

        [Serializable]
        sealed class Listing
        {
            public string nonce, protocol;
            public bool response;
            public LobbyInfo room;
        }

        public LanDiscovery(bool server, string ipv4 = null)
        {
            socket = new UdpClient(AddressFamily.InterNetwork);
            try
            {
                socket.EnableBroadcast = true;
                socket.Client.Bind(new IPEndPoint(IPAddress.Any, server ? Port : 0));
                if (server) return;
                if (!string.IsNullOrWhiteSpace(ipv4)) targets.Add(ParseAddress(ipv4));
                else
                {
                    targets.Add(IPAddress.Loopback);
                    targets.Add(IPAddress.Broadcast);
                    foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                    {
                        if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                        foreach (var ua in nic.GetIPProperties().UnicastAddresses)
                        {
                            if (ua.Address.AddressFamily != AddressFamily.InterNetwork || ua.IPv4Mask == null) continue;
                            var bytes = ua.Address.GetAddressBytes();
                            var mask = ua.IPv4Mask.GetAddressBytes();
                            for (int i = 0; i < bytes.Length; i++) bytes[i] |= (byte)~mask[i];
                            var broadcast = new IPAddress(bytes);
                            if (!targets.Contains(broadcast)) targets.Add(broadcast);
                        }
                    }
                }
            }
            catch { socket.Dispose(); throw; }
        }

        internal static IPAddress ParseAddress(string value)
        {
            if (value == null || !IPAddress.TryParse(value.Trim(), out var ip) || ip.AddressFamily != AddressFamily.InterNetwork ||
                ip.ToString() != value.Trim() || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.Broadcast) || ip.GetAddressBytes()[0] >= 224)
                throw new ArgumentException("Введите полный IPv4-адрес хоста.");
            return ip;
        }

        public void Advertise(LobbyInfo room) => advertised = room;

        public void Tick()
        {
            double now = Now;
            if (targets.Count != 0 && now >= nextQuery)
            {
                nextQuery = now + 1.25;
                string query = Prefix + JsonUtility.ToJson(new Listing { nonce = nonce, protocol = RadioLink.Protocol });
                foreach (var target in targets) Send(socket, new IPEndPoint(target, Port), query);
                for (int i = rooms.Count - 1; i >= 0; i--)
                    if (seen[rooms[i].id] < now - 4) { seen.Remove(rooms[i].id); rooms.RemoveAt(i); }
            }
            for (int i = 0; i < 32 && TryReceive(socket, out string text, out var from); i++)
            {
                if (!text.StartsWith(Prefix, StringComparison.Ordinal)) continue;
                Listing packet;
                try { packet = JsonUtility.FromJson<Listing>(text.Substring(Prefix.Length)); }
                catch (ArgumentException) { continue; }
                if (packet == null || packet.protocol != RadioLink.Protocol || !Guid.TryParseExact(packet.nonce, "N", out _)) continue;
                if (advertised != null && !packet.response)
                {
                    packet.response = true;
                    packet.room = advertised;
                    Send(socket, from, Prefix + JsonUtility.ToJson(packet));
                    continue;
                }
                LobbyInfo room = packet.room;
                if (!packet.response || packet.nonce != nonce || room == null || room.mode != NetworkMode.Lan || !Guid.TryParse(room.id, out _) ||
                    room.players < 0 || room.capacity != 6 || room.players > room.capacity || room.port < 1 || room.port > 65535 ||
                    !GameSettings.TryPlayerName(room.name, out _) || room.stage == null || room.stage.Length > 80) continue;
                room.location = from.Address.ToString();
                int index = rooms.FindIndex(r => r.id == room.id);
                // Co-located players use loopback, while clients elsewhere retain the source IPv4 on their interface.
                if (index >= 0)
                {
                    if (rooms[index].location == "127.0.0.1" && seen[room.id] > now - 1.2) room.location = "127.0.0.1";
                    rooms[index] = room;
                }
                else if (rooms.Count < 256) rooms.Add(room);
                else continue;
                seen[room.id] = now;
            }
        }

        internal static void Send(UdpClient socket, IPEndPoint to, string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            if (bytes.Length > 1536) return;
            try { socket.Send(bytes, bytes.Length, to); }
            catch (SocketException) { } // An unplugged Wi-Fi or VPN interface must not disable the other routes.
        }
        internal static bool TryReceive(UdpClient socket, out string text, out IPEndPoint endpoint)
        {
            text = null;
            endpoint = new IPEndPoint(IPAddress.Any, 0);
            try
            {
                if (!socket.Client.Poll(0, SelectMode.SelectRead)) return false;
                var bytes = socket.Receive(ref endpoint);
                text = bytes.Length <= 1536 ? Encoding.UTF8.GetString(bytes) : "";
                return true;
            }
            catch (SocketException) { return false; }
        }
        public void Dispose() => socket.Dispose();
    }
}
