using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;

namespace MeowDeep
{
    public sealed partial class RadioLink
    {
        internal const int MaxPackedWorld = 65536;
        const int MaxWorldText = 262144;

        internal static RadioPacket Snapshot(WorldState state)
        {
            var data = Encoding.UTF8.GetBytes(JsonUtility.ToJson(state));
            using var buffer = new MemoryStream();
            using (var compressed = new DeflateStream(buffer, System.IO.Compression.CompressionLevel.Fastest, true))
                compressed.Write(data, 0, data.Length);
            return new RadioPacket(RadioOp.Snapshot, null, buffer.ToArray())
            { hostEpoch = state.hostEpoch, sceneEpoch = state.sceneEpoch };
        }

        internal static WorldState UnpackWorld(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > MaxPackedWorld) return null;
            try { return ReadWorld(bytes); }
            catch (IOException) { return null; }
            catch (InvalidDataException) { return null; }
            catch (ArgumentException) { return null; }
        }

        static WorldState ReadWorld(byte[] bytes)
        {
            using var source = new MemoryStream(bytes);
            using var stream = new DeflateStream(source, CompressionMode.Decompress);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var text = new StringBuilder();
            var chunk = new char[2048];
            int length;
            while ((length = reader.Read(chunk, 0, chunk.Length)) > 0)
            {
                if (text.Length + length > MaxWorldText) return null;
                text.Append(chunk, 0, length);
            }
            return JsonUtility.FromJson<WorldState>(text.ToString());
        }

        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);

        internal static bool ValidSnapshot(WorldState state, string localId)
        {
            if (state == null || state.crew == null || state.crew.Length < 1 || state.crew.Length > Capacity ||
                state.absent == null || state.items == null || state.items.Length > 6 ||
                state.hostEpoch < 1 || state.sceneEpoch < 1 || state.floor < 0 || state.floor > 5) return false;
            string expectedScene = state.floor == 0 ? "Lobby" : "Floor" + state.floor;
            if (state.scene != expectedScene || state.phase != (state.floor is >= 1 and <= 5 ? "Dungeon" : expectedScene))
                return false;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            int seats = 0;
            foreach (var actor in state.crew)
            {
                if (actor == null || string.IsNullOrEmpty(actor.id) || !ids.Add(actor.id) ||
                    actor.index < 0 || actor.index >= Capacity || (seats & (1 << actor.index)) != 0 ||
                    actor.hp < 0 || actor.hp > 100 || !Finite(actor.position) || !Finite(actor.velocity)) return false;
                seats |= 1 << actor.index;
            }
            if (!ids.Contains(localId)) return false;
            foreach (var actor in state.absent)
                if (actor == null || string.IsNullOrEmpty(actor.id) || !ids.Add(actor.id)) return false;
            int relics = 0, carried = 0;
            foreach (var item in state.items)
            {
                if (item == null || item.id is < 1 or > 6 || (relics & (1 << item.id)) != 0 ||
                    !item.ValidMotion()) return false;
                relics |= 1 << item.id;
                if (string.IsNullOrEmpty(item.owner)) continue;
                var owner = state.Find(item.owner);
                if (!item.active || owner == null || owner.held != item.id || owner.hp <= 0) return false;
                carried |= 1 << owner.index;
            }
            foreach (var actor in state.crew)
                if ((actor.held != 0) != ((carried & (1 << actor.index)) != 0)) return false;
            return state.MigrationDataValid();
        }

        public static void Broadcast(WorldState state)
        {
            if (!IsConnected || !self.host || !CanAdvance) return;
            self.room.players = state.crew.Length;
            self.room.stage = state.floor >= 0 && state.floor < GameIdentity.Floors.Length
                ? GameIdentity.Floors[state.floor] : state.scene;
            var packet = Snapshot(state);
            self.wire.Publish(self.room, packet);
            foreach (int peer in self.roster.Keys) self.wire.ToPeer(peer, packet, false);
        }

        static RadioPacket Message(RadioOp op, string text)
        {
            var state = Expedition.I.State;
            return new RadioPacket(op, text) { hostEpoch = state.hostEpoch, sceneEpoch = state.sceneEpoch };
        }

        internal static bool Current(RadioPacket packet, WorldState state) =>
            packet.hostEpoch == state.hostEpoch && packet.sceneEpoch == state.sceneEpoch;

        public static void FromGuest(int peer, RadioPacket packet)
        {
            if (!IsConnected || !self.host || !CanAdvance) return;
            if (!self.roster.TryGetValue(peer, out var id))
            {
                if (packet.op == RadioOp.Hello) self.Handshake(peer, packet);
                return;
            }
            if (packet.data != null && packet.data.Length != 0) return;
            if (!Current(packet, Expedition.I.State) || packet.text == null) return;
            switch (packet.op)
            {
                case RadioOp.BarracksViewer:
                    if (packet.text is "ready" or "vote") Expedition.I.BarracksViewer(id, packet.text == "vote");
                    break;
                case RadioOp.Input:
                    if (packet.text.Length > 1024) return;
                    try
                    {
                        var input = JsonUtility.FromJson<PilotInput>(packet.text);
                        if (input.hostEpoch == packet.hostEpoch && input.sceneEpoch == packet.sceneEpoch)
                            Expedition.I.HostInput(id, input);
                    }
                    catch (ArgumentException) { self.Reject(peer, "Некорректная команда движения."); }
                    break;
                case RadioOp.Chat:
                    if (packet.text.Length <= 240 && self.AllowChat(peer)) self.RouteChat(id, packet.text);
                    break;
                case RadioOp.Rename:
                    if (packet.text.Length <= 256 && self.AllowChat(peer) &&
                        GameSettings.TryPlayerName(packet.text, out var name))
                    {
                        var actor = Expedition.I.State.Find(id);
                        if (actor != null) actor.name = name;
                    }
                    break;
                case RadioOp.Command:
                    if (packet.text.Length <= 256 && self.AllowChat(peer))
                    {
                        var output = DirectorConsole.OnRemoteCommand(id, packet.text);
                        self.wire.ToPeer(peer, Message(RadioOp.Output, Bound(output, 4096)), true);
                    }
                    break;
            }
        }

        public static void FromHost(RadioPacket packet)
        {
            if (!self || self.host || self.wire == null) return;
            try
            {
                switch (packet.op)
                {
                    case RadioOp.Refused: QueueFailure(Bound(packet.text, 256)); return;
                    case RadioOp.Challenge: self.AnswerChallenge(packet); return;
                    case RadioOp.Welcome: self.AcceptWelcome(packet); return;
                }
                if (!IsConnected || self.pending) return;
                var game = Expedition.I;
                if (packet.op == RadioOp.Snapshot)
                {
                    var state = UnpackWorld(packet.data);
                    if (!ValidSnapshot(state, LocalId) || !Current(packet, state)) return;
                    game.ApplySnapshot(state);
                    self.StartVoice();
                    return;
                }
                if (!Current(packet, game.State) || packet.text == null || packet.text.Length > 4096) return;
                if (packet.op == RadioOp.Chat) Remember(JsonUtility.FromJson<ChatLine>(packet.text));
                if (packet.op == RadioOp.Output) DirectorConsole.Print(Clean(packet.text));
            }
            catch (InvalidDataException) { QueueFailure("Повреждён снимок игровой сессии."); }
            catch (ArgumentException) { QueueFailure("Недействительное сообщение хоста."); }
        }

        public static void Send(PilotInput input)
        {
            if (!IsConnected || self.host) return;
            self.wire.ToServer(Message(RadioOp.Input, JsonUtility.ToJson(input)), input.HasAction);
        }

        internal static void SendBarracksViewer(bool vote)
        {
            var game = Expedition.I;
            if (!game || !CanAdvance) return;
            if (game.IsHost) game.BarracksViewer(game.LocalId, vote);
            else if (IsConnected) self.wire.ToServer(Message(RadioOp.BarracksViewer, vote ? "vote" : "ready"), true);
        }

        public static void SendConsoleCommand(string command)
        {
            if (IsConnected && !self.host)
                self.wire.ToServer(Message(RadioOp.Command, Bound(command, 256)), true);
        }

        public static void RenameLocal()
        {
            if (!GameSettings.TryPlayerName(GameSettings.Data.playerName, out var name)) return;
            if (self) self.localName = name;
            var game = Expedition.I;
            if (!game) return;
            if (game.IsHost && CanAdvance)
            {
                var actor = game.State.Find(game.LocalId);
                if (actor != null) actor.name = name;
            }
            else if (IsConnected && !self.host) self.wire.ToServer(Message(RadioOp.Rename, name), true);
        }

        bool AllowChat(int peer)
        {
            if (!quotas.TryGetValue(peer, out var times)) quotas[peer] = times = new Queue<double>();
            while (times.Count > 0 && times.Peek() <= Now - 1) times.Dequeue();
            if (times.Count >= 4) return false;
            times.Enqueue(Now);
            return true;
        }

        internal static bool ChatAudience(bool deadSender, bool deadReceiver) => !deadSender || deadReceiver;

        public static void SendChat(string value)
        {
            string line = Bound(value, 240);
            if (line.Length == 0 || !Expedition.I) return;
            if (Expedition.I.IsHost && CanAdvance) self.RouteChat(Expedition.I.LocalId, line);
            else if (IsConnected && !self.host) self.wire.ToServer(Message(RadioOp.Chat, line), true);
        }

        void RouteChat(string id, string text)
        {
            var world = Expedition.I.State;
            var actor = world.Find(id);
            if (actor == null) return;
            var line = new ChatLine { sender = id, name = actor.name, text = Bound(text, 240), dead = actor.hp <= 0 };
            if (line.text.Length == 0) return;
            if (ChatAudience(line.dead, world.Find(Expedition.I.LocalId)?.hp <= 0)) Remember(line);
            var packet = Message(RadioOp.Chat, JsonUtility.ToJson(line));
            foreach (var entry in roster)
                if (ChatAudience(line.dead, world.Find(entry.Value)?.hp <= 0)) wire.ToPeer(entry.Key, packet, true);
            // A word written for the altar ritual of the fifth floor.
            Expedition.I.HearChat(id, line.text);
        }

        static void Remember(ChatLine line)
        {
            if (line == null) return;
            if (history.Count == 64) history.RemoveAt(0);
            history.Add(line);
        }
    }
}
