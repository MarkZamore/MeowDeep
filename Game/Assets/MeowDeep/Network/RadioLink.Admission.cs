using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MeowDeep
{
    public sealed partial class RadioLink
    {
        sealed class PendingPeer
        {
            public JoinChallenge challenge;
            public double deadline, nextChallenge;
        }

        [Serializable]
        sealed class Welcome
        {
            public string guest, host, voice, modulus, signature;
            public LobbyInfo room;
        }

        readonly Dictionary<int, PendingPeer> waiting = new Dictionary<int, PendingPeer>();
        readonly HashSet<string> bindings = new HashSet<string>();
        readonly List<int> due = new List<int>();
        string salt, answerNonce, clientNonce, expectedHost;
        RadioPacket answer;
        byte[] roomKey;
        double rebindUntil;
        bool voiceStarted;

        void PrepareAdmission()
        {
            salt = NetworkIdentity.RandomToken();
            roomKey = NetworkIdentity.RoomKey(password, salt);
            voiceRoom = NetworkIdentity.RandomToken();
            voiceStarted = false;
        }

        public static void PeerArrived(int peer)
        {
            if (!self || !self.host || !CanAdvance || self.wire == null ||
                self.roster.ContainsKey(peer) || self.waiting.ContainsKey(peer)) return;
            if (self.waiting.Count >= 12)
            { self.Reject(peer, "Слишком много одновременных подключений."); return; }
            var pendingPeer = new PendingPeer
            {
                deadline = Now + 16,
                challenge = new JoinChallenge
                {
                    protocol = Protocol, nonce = NetworkIdentity.RandomToken(), salt = self.salt,
                    locked = !string.IsNullOrEmpty(self.password)
                }
            };
            self.waiting.Add(peer, pendingPeer);
            self.SendChallenge(peer, pendingPeer);
        }

        void SendChallenge(int peer, PendingPeer pendingPeer)
        {
            pendingPeer.nextChallenge = Now + 2;
            wire.ToPeer(peer, new RadioPacket(RadioOp.Challenge, JsonUtility.ToJson(pendingPeer.challenge)), true);
        }

        public static void PeerLeft(int peer)
        {
            if (!self) return;
            self.waiting.Remove(peer);
            self.quotas.Remove(peer);
            if (!self.roster.TryGetValue(peer, out var id)) return;
            self.roster.Remove(peer);
            if (self.host && self.connected && CanAdvance) Expedition.I.Depart(id);
        }

        void Reject(int peer, string message)
        {
            PeerLeft(peer);
            wire.ToPeer(peer, new RadioPacket(RadioOp.Refused, message), true);
            wire.DisconnectPeer(peer);
        }

        void Handshake(int peer, RadioPacket packet)
        {
            if (!waiting.TryGetValue(peer, out var request)) return;
            if (packet.text == null || packet.text.Length > 4096 || Now > request.deadline)
            { Reject(peer, "Некорректное рукопожатие."); return; }
            JoinProof proof;
            try { proof = JsonUtility.FromJson<JoinProof>(packet.text); }
            catch (ArgumentException) { Reject(peer, "Некорректное рукопожатие."); return; }
            if (proof == null || !GameSettings.TryPlayerName(proof.name, out var name) ||
                !NetworkIdentity.Verify(request.challenge, proof, roomKey))
            { Reject(peer, "Не удалось подтвердить имя, пароль или профиль игрока."); return; }
            if (proof.id == LocalId || roster.ContainsValue(proof.id))
            { Reject(peer, "Этот игрок уже подключён."); return; }

            var game = Expedition.I;
            if (bindings.Remove(proof.id))
            {
                var existing = game.State.Find(proof.id);
                if (existing == null) { Reject(peer, "Участник отсутствует в снимке."); return; }
                existing.name = name;
                existing.ImportCoins(proof.coins, proof.coinRevision);
            }
            else if (!game.Admit(proof.id, name, out var reason, proof.coins, proof.coinRevision))
            { Reject(peer, reason); return; }

            waiting.Remove(peer);
            roster.Add(peer, proof.id);
            var welcome = new Welcome
            {
                guest = proof.id, host = hostId, voice = voiceRoom, room = room, modulus = identity.modulus,
                signature = identity.SignWelcome(proof, room.id, room.locked, voiceRoom)
            };
            wire.ToPeer(peer, new RadioPacket(RadioOp.Welcome, JsonUtility.ToJson(welcome)), true);
            wire.ToPeer(peer, Snapshot(game.State), true);
        }

        void AnswerChallenge(RadioPacket packet)
        {
            if (!pending || packet.text == null || packet.text.Length > 1024) return;
            var challenge = JsonUtility.FromJson<JoinChallenge>(packet.text);
            if (challenge == null || challenge.protocol != Protocol)
            { QueueFailure("Несовместимая версия игры."); return; }
            if (!NetworkIdentity.ValidToken(challenge.nonce) || !NetworkIdentity.ValidToken(challenge.salt))
            { QueueFailure("Некорректный запрос хоста."); return; }
            if (answerNonce != challenge.nonce)
            {
                var wallet = Expedition.I.ReadLocalWallet(LocalId);
                var proof = identity.Answer(challenge, localName, password, wallet.coins, wallet.revision);
                answer = new RadioPacket(RadioOp.Hello, JsonUtility.ToJson(proof));
                answerNonce = challenge.nonce;
                clientNonce = proof.clientNonce;
            }
            wire.ToServer(answer, true);
        }

        void AcceptWelcome(RadioPacket packet)
        {
            if (!pending || answerNonce == null || packet.text == null || packet.text.Length > 4096) return;
            var welcome = JsonUtility.FromJson<Welcome>(packet.text);
            if (welcome == null || welcome.guest != LocalId || !Guid.TryParseExact(welcome.host, "D", out _) ||
                !NetworkIdentity.ValidToken(welcome.voice) || welcome.room == null ||
                welcome.room.mode != mode || !Guid.TryParseExact(welcome.room.id, "N", out _) ||
                (expectedHost != null && expectedHost != welcome.host) ||
                (migrating && Expedition.I.State.Find(welcome.host) == null) ||
                !NetworkIdentity.VerifyHost(welcome.host, welcome.modulus, welcome.signature, LocalId, clientNonce,
                    welcome.room.id, welcome.room.locked, welcome.voice))
            { QueueFailure("Не удалось подтвердить личность хоста."); return; }
            hostId = welcome.host;
            voiceRoom = welcome.voice;
            // The directory gets a reachable LAN address from the discovery response's source.
            if (mode == NetworkMode.Lan) welcome.room.location = room.location;
            room = welcome.room;
            migrating = pending = false;
            connected = true;
            voiceStarted = false;
            if (!room.locked) password = "";
            Status = "";
            Expedition.I.ClientReady(LocalId);
            Debug.Log("MeowDeep: guest admitted / " + TransportName);
        }

        void TickAdmission()
        {
            expired.Clear();
            due.Clear();
            foreach (var entry in waiting)
                if (Now >= entry.Value.deadline) expired.Add(entry.Key);
                else if (Now >= entry.Value.nextChallenge) due.Add(entry.Key);
            foreach (int peer in expired) Reject(peer, "Время ожидания рукопожатия истекло.");
            foreach (int peer in due)
                if (waiting.TryGetValue(peer, out var retry)) SendChallenge(peer, retry);

            if (bindings.Count == 0 || Now < rebindUntil) return;
            var remaining = bindings.ToArray();
            bindings.Clear();
            foreach (var id in remaining) Expedition.I.Depart(id);
        }

        public static void BeginMigration()
        {
            if (!self || !self.connected || self.migrating) return;
            self.migrating = true;
            self.host = self.pending = false;
            self.deadline = Now + 60;
            self.voiceStarted = false;
            self.voiceRoom = self.answerNonce = null;
            self.deferredFailure = null;
            self.waiting.Clear(); self.roster.Clear(); self.quotas.Clear(); self.bindings.Clear();
            Status = "Передача хоста...";
        }

        public static bool ResumeHost(RadioPacket checkpoint, string departedHostId)
        {
            if (!self || !self.migrating || checkpoint.op != RadioOp.Snapshot ||
                departedHostId != self.hostId) return false;
            try
            {
                var state = UnpackWorld(checkpoint.data);
                if (!ValidSnapshot(state, LocalId) || !Current(checkpoint, state) ||
                    state.Find(departedHostId) == null) return false;
                if (!Expedition.I.PromoteHost(state, departedHostId)) return false;
                self.host = true;
                self.PrepareAdmission();
                self.hostId = LocalId;
                self.migrating = self.pending = false;
                foreach (var actor in Expedition.I.State.crew)
                    if (actor.id != LocalId) self.bindings.Add(actor.id);
                self.rebindUntil = Now + 25;
                Status = "";
                self.StartVoice();
                return true;
            }
            catch (Exception ex) { QueueFailure(ex.Message); return false; }
        }

        public static void ResumeClient(string expectedHostId = null)
        {
            if (!self || !self.migrating) return;
            self.expectedHost = expectedHostId;
            self.host = false;
            self.pending = true;
            self.deadline = Now + 45;
        }
    }
}
