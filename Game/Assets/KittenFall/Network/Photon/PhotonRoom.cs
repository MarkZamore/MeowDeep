using System;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using Photon.Realtime;
using UnityEngine;

namespace MeowDeep.Cloud
{
    public sealed class PhotonRoom : IPhotonSession
    {
        // Photon client AppIds identify public applications. Dashboard keys are not used by the Player.
        public const string RealtimeApp="df66c936-7663-4b0f-a64e-15315612ad0e";
        public const string VoiceApp="246fa3ba-3b6a-44e0-89d3-6ed584db2e4d";
        const byte GameEvent=52;
        readonly HashSet<int> peers=new HashSet<int>();
        readonly HashSet<int> refused=new HashSet<int>();
        readonly List<int> departed=new List<int>();
        LoadBalancingClient client;
        CrewVoice voice;
        string room, identity, version;
        bool host, joined, requested, disposing;
        int owner;
        public int Ping => client?.LoadBalancingPeer.RoundTripTime ?? 0;
        public bool Talking => voice && voice.Talking;
        public string Region => client?.CloudRegion ?? "";
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register() { PhotonSession.Create=()=>new PhotonRoom(); }

        public void Open(bool server,string roomName,string region,string steamUser,string protocol)
        {
            host=server; room=roomName; identity=steamUser; version=protocol;
            client=new LoadBalancingClient();
            client.AuthValues=new AuthenticationValues(identity);
            client.EventReceived+=OnEvent;
            client.OpResponseReceived+=OnResponse;
            if(!client.ConnectUsingSettings(Settings(region,version)))
                throw new InvalidOperationException("Не удалось начать подключение к Photon Realtime.");
        }
        internal static AppSettings Settings(string region,string protocol)
        {
            return new AppSettings
            {
                AppIdRealtime=RealtimeApp, AppIdVoice=VoiceApp, AppVersion=protocol,
                FixedRegion=string.IsNullOrEmpty(region) ? "eu" : region, UseNameServer=true,
                EnableProtocolFallback=true, Protocol=ConnectionProtocol.WebSocketSecure
            };
        }
        public void Tick()
        {
            if (disposing || client==null) return;
            client.Service();
            if (client.State==ClientState.Disconnected) { PhotonSession.Failed("Соединение Photon закрыто: "+client.DisconnectedCause); return; }
            if (!requested && client.State==ClientState.ConnectedToMasterServer)
            {
                requested=true;
                var args=new EnterRoomParams{RoomName=room};
                bool ok;
                if (host)
                {
                    args.RoomOptions=new RoomOptions{IsVisible=false,MaxPlayers=16,PublishUserId=true,EmptyRoomTtl=0,PlayerTtl=0};
                    ok=client.OpCreateRoom(args);
                }
                else ok=client.OpJoinRoom(args);
                if (!ok) PhotonSession.Failed("Photon не принял запрос входа в комнату.");
            }
            if (client.State!=ClientState.Joined) return;
            if (!joined)
            {
                joined=true; owner=client.CurrentRoom.MasterClientId;
                if ((owner==client.LocalPlayer.ActorNumber)!=host)
                { PhotonSession.Failed("Владелец сетевой комнаты изменился."); return; }
                Debug.Log("MeowDeep: Photon Realtime joined / "+Region);
                PhotonSession.Online(host);
            }
            if (client.CurrentRoom.MasterClientId!=owner)
            { PhotonSession.Failed("Хост покинул комнату Photon."); return; }
            if (host) SyncPeers();
        }
        void SyncPeers()
        {
            foreach(var entry in client.CurrentRoom.Players)
            {
                if(entry.Key==owner || refused.Contains(entry.Key)) continue;
                if(peers.Add(entry.Key)) PhotonSession.Arrived(entry.Key);
            }
            departed.Clear();
            foreach(int p in peers) if (!client.CurrentRoom.Players.ContainsKey(p)) departed.Add(p);
            foreach(int p in departed) { peers.Remove(p); refused.Remove(p); PhotonSession.Left(p); }
        }
        void OnResponse(OperationResponse response)
        {
            if(!disposing && response.ReturnCode!=0 &&
                (response.OperationCode==OperationCode.CreateGame || response.OperationCode==OperationCode.JoinGame))
                PhotonSession.Failed("Photon не открыл комнату: "+response.ReturnCode+" "+response.DebugMessage);
        }
        void OnEvent(EventData message)
        {
            if (disposing || !joined || message.Code!=GameEvent || !(message.CustomData is object[] fields)
                || fields.Length!=3 || !(fields[0] is byte op)) return;
            if (op<(byte)RadioOp.Hello || op>(byte)RadioOp.Output) return;
            var packet=new RadioPacket((RadioOp)op,fields[1] as string,fields[2] as byte[]);
            // Only an admitted host sends compressed world snapshots. Guest data is bounded independently.
            int binaryLimit=!host && message.Sender==owner && packet.op==RadioOp.Snapshot ? 65536 : 2048;
            if ((packet.text?.Length??0)>4096 || (packet.data?.Length??0)>binaryLimit) return;
            if (host && message.Sender!=owner && !refused.Contains(message.Sender))
            {
                if(peers.Add(message.Sender)) PhotonSession.Arrived(message.Sender);
                PhotonSession.Request(message.Sender,packet);
            }
            else if(!host && message.Sender==owner) PhotonSession.Receive(packet);
        }
        public void ToServer(RadioPacket packet,bool reliable) => ToPeer(owner,packet,reliable);
        public void ToPeer(int peer,RadioPacket packet,bool reliable)
        {
            if (!joined || disposing) return;
            var targets=new RaiseEventOptions{TargetActors=new[]{peer}};
            var fields=new object[]{(byte)packet.op,packet.text,packet.data};
            var send=new SendOptions{Reliability=reliable};
            client.OpRaiseEvent(GameEvent,fields,targets,send);
        }
        public void DisconnectPeer(int peer)
        {
            // The client receives Refused on the reliable channel. Discard further events even before it leaves.
            refused.Add(peer);
        }
        public void EnableVoice()
        {
            if(voice || !joined) return;
            var go=new GameObject("Photon Voice / MeowDeep");
            UnityEngine.Object.DontDestroyOnLoad(go);
            voice=go.AddComponent<CrewVoice>();
            voice.ConnectRoom(room+".voice",identity,Settings(Region,version));
        }
        public void Dispose()
        {
            disposing=true;
            if (voice) { voice.Close(); UnityEngine.Object.Destroy(voice.gameObject); }
            if(client==null) return;
            client.EventReceived-=OnEvent; client.OpResponseReceived-=OnResponse;
            client.Disconnect();
            client.LoadBalancingPeer.SendOutgoingCommands();
        }
    }
}
