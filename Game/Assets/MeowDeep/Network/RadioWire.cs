using System;
using System.Collections.Generic;
using FishNet.Broadcast;

namespace MeowDeep
{
    public enum NetworkMode { Lan, Internet }

    [Serializable]
    public sealed class LobbyInfo
    {
        public string id, name, stage, location;
        public NetworkMode mode;
        public int players, capacity = 6, port = 7770;
        public bool locked;
    }

    public enum RadioOp : byte
    {
        Challenge = 1, Hello, Welcome, Refused, Snapshot, Input, Chat, Command, Output, Rename, BarracksViewer
    }

    public struct RadioPacket : IBroadcast
    {
        public RadioOp op;
        public string text;
        public byte[] data;
        public int hostEpoch, sceneEpoch;

        public RadioPacket(RadioOp operation, string content, byte[] binary = null)
        {
            op = operation;
            text = content;
            data = binary;
            hostEpoch = sceneEpoch = 0;
        }
    }

    public interface IAuthorityLease
    {
        bool HasAuthorityLease { get; }
        string WitnessedStandby { get; }
    }

    public interface INetworkAdapter : IDisposable
    {
        int Ping { get; }
        bool Talking { get; }
        IReadOnlyList<LobbyInfo> Rooms { get; }
        void Browse(string location);
        void Open(bool host, LobbyInfo room, string localId);
        void Tick();
        void ToServer(RadioPacket packet, bool reliable);
        void ToPeer(int peer, RadioPacket packet, bool reliable);
        void DisconnectPeer(int peer);
        void Publish(LobbyInfo room, RadioPacket checkpoint);
        void EnableVoice();
    }

    public static class NetworkAdapters
    {
        public static Func<INetworkAdapter> Lan, Internet;
        internal static INetworkAdapter Create(NetworkMode mode)
        {
            var create = mode == NetworkMode.Lan ? Lan : Internet;
            if (create == null)
                throw new InvalidOperationException(mode == NetworkMode.Lan
                    ? "Модуль LAN не установлен." : "Модуль Photon Fusion не установлен.");
            return create();
        }
    }
}
