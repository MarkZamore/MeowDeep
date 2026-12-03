using System;
using UnityEngine;

namespace MeowDeep
{
    // Implemented by the Photon SDK integration. The gameplay assembly stays independent of SDK assembly layout.
    public interface IPhotonSession : IDisposable
    {
        int Ping { get; }
        bool Talking { get; }
        string Region { get; }
        void Open(bool host,string room,string region,string steamUser,string protocol);
        void Tick();
        void ToServer(RadioPacket packet,bool reliable);
        void ToPeer(int peer,RadioPacket packet,bool reliable);
        void DisconnectPeer(int peer);
        void EnableVoice();
    }
    public static class PhotonSession
    {
        public static Func<IPhotonSession> Create;
        public static Action<bool> Online => RadioLink.PhotonOnline;
        public static Action<int> Arrived => RadioLink.PeerArrived;
        public static Action<int> Left => RadioLink.PeerLeft;
        public static Action<int,RadioPacket> Request => RadioLink.FromGuest;
        public static Action<RadioPacket> Receive => RadioLink.FromHost;
        public static Action<string> Failed => RadioLink.QueueFailure;
        public static Transform Avatar(string id)
        {
            var member=Expedition.I?.State.Find(id);
            return member!=null ? ActorStage.Body(member)?.transform : null;
        }
    }

    internal sealed class PhotonWire : IRadioWire
    {
        readonly IPhotonSession session;
        public PhotonWire(IPhotonSession session) { this.session=session; }
        public int Ping=>session.Ping;
        public void ToServer(RadioPacket p,bool reliable)=>session.ToServer(p,reliable);
        public void ToPeer(int peer,RadioPacket p,bool reliable)=>session.ToPeer(peer,p,reliable);
        public void DisconnectPeer(int peer)=>session.DisconnectPeer(peer);
        public void Dispose()=>session.Dispose();
    }
}
