using System;
using System.Collections.Generic;

using System.Net;
using System.Net.Sockets;
using FishNet.Broadcast;

namespace MeowDeep
{
    public enum LanControlKind : byte { Endpoint, Probe, Ready, Lease, Ack, Retire }
    public struct LanControl : IBroadcast
    {
        public LanControlKind kind;
        public string token, candidate, address;
        public int port, sequence;
    }

    // One exclusive standby per term. A host can advance only while its standby acknowledges
    // recent grants. Expiry is anchored to the HOST's send time, never to a delayed ACK.
    internal sealed class LanSuccession : IDisposable
    {
        internal const double HostLease = 4, StandbyWait = 8;
        readonly UdpClient socket = new UdpClient(new IPEndPoint(IPAddress.Any, 0));
        readonly Dictionary<int, IPEndPoint> endpoints = new Dictionary<int, IPEndPoint>();
        readonly HashSet<int> ready = new HashSet<int>();
        readonly Dictionary<int, double> grants = new Dictionary<int, double>();
        readonly HashSet<int> attempted = new HashSet<int>();
        readonly string localId, hostAddress;
        readonly bool server;
        readonly Action<int, LanControl> toPeer;
        readonly Action<LanControl> toHost;
        LanControl proposal;
        IPEndPoint probeTarget;
        string proof;
        int candidatePeer = -1, sequence;
        double nextProbe, nextGrant, started, deadline = double.PositiveInfinity, lastGrant;
        bool verified, granted, releasing;

        public bool HasLease => !server || LanDiscovery.Now < deadline;
        public bool HasPlan => granted;
        public double PromotionTime => lastGrant + StandbyWait;
        public IPEndPoint Destination => probeTarget;
        public string Candidate => proposal.candidate;

        public LanSuccession(bool host, string id, string address, Action<int, LanControl> sendToPeer, Action<LanControl> sendToHost)
        {
            server = host;
            localId = id;
            hostAddress = address;
            toPeer = sendToPeer;
            toHost = sendToHost;
        }

        public void Announce()
        {
            if (!server) toHost(new LanControl { kind = LanControlKind.Endpoint, port = ((IPEndPoint)socket.Client.LocalEndPoint).Port });
        }

        public void PeerLeft(int peer)
        {
            endpoints.Remove(peer);
            ready.Remove(peer);
            attempted.Remove(peer);
            if (!granted && peer == candidatePeer) ClearCandidate();
        }

        public void FromPeer(int peer, string observedAddress, LanControl control)
        {
            if (!server || !HasLease || RadioLink.PeerId(peer) == null) return;
            if (control.kind == LanControlKind.Endpoint && control.port >= 1024 && control.port <= 65535 &&
                IPAddress.TryParse(observedAddress, out var ip))
            {
                endpoints[peer] = new IPEndPoint(ip, control.port);
                if (candidatePeer >= 0) toPeer(peer, proposal);
                return;
            }
            if (candidatePeer < 0 || control.token != proposal.token) return;
            switch (control.kind)
            {
                case LanControlKind.Ready:
                    ready.Add(peer);
                    break;
                case LanControlKind.Ack:
                    if (peer == candidatePeer && granted && grants.TryGetValue(control.sequence, out double issued))
                        deadline = Math.Max(deadline, issued + HostLease);
                    break;
                case LanControlKind.Retire:
                    if (peer == candidatePeer) ClearCandidate();
                    break;
            }
        }

        public void FromHost(LanControl control)
        {
            if (server || releasing) return;
            if (control.kind == LanControlKind.Probe && !string.IsNullOrEmpty(control.candidate) &&
                Guid.TryParseExact(control.token, "N", out _) && control.port >= 1024 && control.port <= 65535)
            {
                if (control.token == proposal.token) return;
                proposal = control;
                granted = verified = false;
                proof = Guid.NewGuid().ToString("N");
                // A co-located standby's observed loopback address belongs to the original host machine.
                string address = control.address == "127.0.0.1" ? hostAddress : control.address;
                if (!IPAddress.TryParse(address, out var ip)) return;
                probeTarget = new IPEndPoint(ip, control.port);
                nextProbe = 0;
            }
            else if (control.kind == LanControlKind.Lease && control.token != null && control.token == proposal.token)
            {
                if (control.sequence <= sequence && granted) return;
                granted = true;
                sequence = control.sequence;
                lastGrant = LanDiscovery.Now;
                if (proposal.candidate == localId)
                    toHost(new LanControl { kind = LanControlKind.Ack, token = proposal.token, sequence = sequence });
            }
        }

        public void Tick(IReadOnlyCollection<int> admitted)
        {
            double now = LanDiscovery.Now;
            if (server && !HasLease) return;
            if (server && !granted && (candidatePeer < 0 || now > started + 3))
            {
                if (candidatePeer >= 0) ClearCandidate();
                foreach (var endpoint in endpoints)
                {
                    if (!attempted.Add(endpoint.Key)) continue;
                    candidatePeer = endpoint.Key;
                    probeTarget = endpoint.Value;
                    proof = Guid.NewGuid().ToString("N");
                    proposal = new LanControl {
                        kind = LanControlKind.Probe, token = Guid.NewGuid().ToString("N"), candidate = RadioLink.PeerId(candidatePeer),
                        address = probeTarget.Address.ToString(), port = probeTarget.Port
                    };
                    started = now;
                    foreach (var peer in admitted) toPeer(peer, proposal);
                    break;
                }
                if (candidatePeer < 0) attempted.Clear();
            }
            for (int i = 0; i < 32 && LanDiscovery.TryReceive(socket, out var text, out var from); i++)
            {
                var fields = text.Split(' ');
                if (fields.Length != 4 || fields[0] != "MD3" || fields[1] != proposal.token) continue;
                if (fields[2] == "probe" && proposal.candidate == localId && Guid.TryParseExact(fields[3], "N", out _))
                    LanDiscovery.Send(socket, from, "MD3 " + proposal.token + " ok " + fields[3]);
                else if (fields[2] == "ok" && fields[3] == proof && from.Equals(probeTarget))
                {
                    verified = true;
                    if (!server) toHost(new LanControl { kind = LanControlKind.Ready, token = proposal.token });
                }
                else if (server && granted && fields[2] == "retire" && fields[3] == retireKey && from.Equals(probeTarget))
                    ClearCandidate();
            }
            if (probeTarget != null && !verified && now >= nextProbe)
            {
                nextProbe = now + .25;
                LanDiscovery.Send(socket, probeTarget, "MD3 " + proposal.token + " probe " + proof);
            }
            if (!server || candidatePeer < 0 || now < nextGrant) return;
            if (!granted)
            {
                if (!verified || !ready.Contains(candidatePeer)) return;
                foreach (int peer in admitted) if (!ready.Contains(peer)) return;
                granted = true;
                deadline = now + HostLease;
                retireKey = Guid.NewGuid().ToString("N");
            }
            nextGrant = now + .4;
            grants[++sequence] = now;
            grants.Remove(sequence - 16);
            foreach (int peer in admitted)
                toPeer(peer, new LanControl { kind = LanControlKind.Lease, token = proposal.token, sequence = sequence,
                    address = peer == candidatePeer ? retireKey : null, port = ((IPEndPoint)socket.Client.LocalEndPoint).Port });
        }

        string retireKey;
        IPEndPoint retireTarget;
        public void ReceiveLease(LanControl message)
        {
            FromHost(message);
            if (message.kind == LanControlKind.Lease && granted && proposal.candidate == localId && message.token == proposal.token &&
                Guid.TryParseExact(message.address, "N", out _) && message.port > 0 && message.port < 65536)
            {
                retireKey = message.address;
                retireTarget = new IPEndPoint(IPAddress.Parse(hostAddress), message.port);
            }
        }
        void ClearCandidate()
        {
            candidatePeer = -1;
            verified = granted = false;
            deadline = double.PositiveInfinity;
            proposal = default;
            probeTarget = null;
            ready.Clear();
            grants.Clear();
        }
        public void Relinquish()
        {
            if (server || !granted || proposal.candidate != localId || releasing) return;
            releasing = true;
            granted = false;
            toHost(new LanControl { kind = LanControlKind.Retire, token = proposal.token });
            if (retireTarget != null)
                for (int i = 0; i < 3; i++) LanDiscovery.Send(socket, retireTarget, "MD3 " + proposal.token + " retire " + retireKey);
        }
        public void Dispose() => socket.Dispose();
    }
}
