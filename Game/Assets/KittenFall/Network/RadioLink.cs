using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using UnityEngine;

namespace MeowDeep
{
    [Serializable] public sealed class ChatLine { public string sender, name, text; public bool dead; }
    [Serializable] public sealed class SteamRoom { public string id, name; }
    [Serializable] sealed class Hello { public string protocol, id, name; }
    public sealed partial class RadioLink : MonoBehaviour
    {
        static RadioLink self;
        static Mutex reservation;
        static string processId;
        static readonly List<ChatLine> history = new List<ChatLine>(64);
        static readonly Dictionary<string,float> volume = new Dictionary<string,float>();
        readonly Dictionary<int,string> roster = new Dictionary<int,string>();
        readonly Dictionary<int,double> waiting = new Dictionary<int,double>();
        readonly Dictionary<int,Queue<double>> quotas = new Dictionary<int,Queue<double>>();
        readonly List<int> expired = new List<int>();
        internal const int MaxPackedWorld=65536;
        const int MaxWorldText=131072;
        IRadioWire wire;
        LanVoice lanVoice;
        bool host, connected, steam, pending;
        double deadline;
        string localName, localId, deferredFailure;
        static double Now => Time.realtimeSinceStartupAsDouble;
        public static bool Busy => self && self.pending;
        public static bool IsConnected => self && self.connected;
        public static bool IsSteam => self && self.steam;
        public static string TransportName => IsConnected ? (IsSteam ? "Steam / Photon Realtime" : "FishNet / Tugboat IPv4") : "Отключено";
        public static void ReportVoiceStatus(string reason)
        {
            Status=Clean(reason);
            Debug.LogWarning("MeowDeep voice: "+Status);
        }
        public static int Ping => self ? self.wire?.Ping ?? 0 : 0;
        public static string Status { get; private set; } = "";
        public static bool SendingVoice => self && (self.steam ? self.PhotonTalking : self.lanVoice != null && self.lanVoice.Talking);
        public static string Protocol => Expedition.I && Expedition.I.TestMode ? "KittenFall-2-test" : "KittenFall-2";
        public static IReadOnlyList<ChatLine> Chat
        {
            get
            {
                var session = Expedition.I;
                if (session && session.State.Find(session.LocalId)?.hp > 0) history.RemoveAll(line => line.dead);
                return history;
            }
        }
        public static float Volume(string id) => id!=null && volume.TryGetValue(id,out float v) ? v : 1f;
        public static void SetVolume(string id,float linear) { if (!string.IsNullOrEmpty(id)) volume[id]=Mathf.Clamp01(linear); }
        public static string Clean(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            var b = new StringBuilder(value.Length);
            foreach (var c in value)
            {
                var cat = char.GetUnicodeCategory(c);
                if (cat == UnicodeCategory.DashPunctuation || "\u00ad\u2043\u2212\u2053\u207b\u208b\u301c\u3030".Contains(c.ToString())) b.Append('-');
                else if (!char.IsControl(c)) b.Append(c);
            }
            return b.ToString().Trim();
        }
        static string Bound(string text,int limit)
        {
            var clean=Clean(text);
            return clean.Length<=limit ? clean : clean.Substring(0,limit);
        }

        public static string InstallationId
        {
            get
            {
                if (processId!=null) return processId;
                string basis=GameSettings.Data.installationId;
                for (int i=0;;i++)
                {
                    var mutex = new Mutex(false,"Local\\MeowDeep_"+basis+"_"+i,out bool created);
                    if (!created) { mutex.Dispose(); continue; }
                    reservation = mutex;
                    if (i==0) return processId=basis;
                    using var sha = SHA256.Create();
                    byte[] digest = sha.ComputeHash(Encoding.UTF8.GetBytes(basis+"/"+i));
                    var bytes = new byte[16];
                    Array.Copy(digest,bytes,16);
                    return processId = new Guid(bytes).ToString("D");
                }
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (self) return;
            var obj=new GameObject("MeowDeep Radio");
            DontDestroyOnLoad(obj);
            self=obj.AddComponent<RadioLink>();
        }
        void OnDestroy()
        {
            if (self!=this) return;
            Clear();
            ReleaseSteam();
            self=null;
        }
        public static string[] LanAddresses()
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up)
                    .SelectMany(n=>n.GetIPProperties().UnicastAddresses.Where(a=>a.Address.AddressFamily==AddressFamily.InterNetwork)
                    .Select(a=>Clean(n.Name)+"  "+a.Address)).ToArray();
            }
            catch (NetworkInformationException) { return new[]{"Loopback  127.0.0.1"}; }
        }
        public static void HostLan(string name) => self.OpenLan(name,"127.0.0.1",true);
        public static void JoinLan(string name,string ipv4) => self.OpenLan(name,ipv4,false);
        void OpenLan(string name,string address,bool server)
        {
            Clear();
            if (!IPAddress.TryParse(address,out var ip) || ip.AddressFamily!=AddressFamily.InterNetwork || address.Trim()!=ip.ToString())
            { Status="Введите полный IPv4-адрес хоста."; return; }
            Begin(server,false,InstallationId,name);
            var lan=new LanWire();
            wire=lan;
            try { lan.Open(server,address); }
            catch(Exception ex) { Fail(ex.Message); }
        }
        void Begin(bool server,bool viaSteam,string id,string name)
        {
            host=server; steam=viaSteam; pending=true; deadline=Now+25; localId=id;
            localName=Bound(name,32);
            if (string.IsNullOrWhiteSpace(localName)) localName="Кот";
            Status=server?"Создание лобби...":"Подключение...";
        }
        internal static void HostOnline()
        {
            if (!self || !self.pending || !self.host) return;
            self.connected=true; self.pending=false; Status="";
            Expedition.I.HostReady(self.localId,self.localName);
            self.StartAudio();
            self.PublishSteam();
            Debug.Log("MeowDeep: host ready / "+(self.steam?"Steam + Photon":"LAN Tugboat"));
        }
        void StartAudio()
        {
            if (steam) StartPhotonVoice();
            else { lanVoice=new LanVoice(); lanVoice.Start(); }
        }
        internal static void Identify()
        {
            var hello = new Hello {protocol=Protocol,id=self.localId,name=self.localName};
            self.wire.ToServer(new RadioPacket(RadioOp.Hello,JsonUtility.ToJson(hello),self.steam?self.MakeTicket():null),true);
        }
        internal static void PeerArrived(int peer) { if (self.host && !self.roster.ContainsKey(peer)) self.waiting[peer]=Now+12; }
        internal static void PeerLeft(int peer)
        {
            self.waiting.Remove(peer); self.quotas.Remove(peer);
            self.EndPeerAuth(peer);
            if (!self.roster.TryGetValue(peer,out var id)) return;
            self.roster.Remove(peer); self.lanVoice?.Forget(id); Expedition.I.Depart(id);
        }
        internal static void FromGuest(int peer,RadioPacket packet)
        {
            if (!self || !self.host || !self.connected) return;
            if (!self.roster.TryGetValue(peer,out var id))
            {
                if (packet.op==RadioOp.Hello && self.waiting.ContainsKey(peer)) self.Handshake(peer,packet);
                return;
            }
            switch(packet.op)
            {
                case RadioOp.Input:
                    if (!string.IsNullOrEmpty(packet.text) && packet.text.Length<=1024)
                    {
                        try { Expedition.I.HostInput(id,JsonUtility.FromJson<PilotInput>(packet.text)); }
                        catch (ArgumentException) { self.Reject(peer,"Некорректная команда движения."); }
                    }
                    break;
                case RadioOp.Chat:
                    if (packet.text?.Length<=240 && self.AllowChat(peer)) self.RouteChat(id,packet.text);
                    break;
                case RadioOp.Voice:
                    if (!self.steam && packet.data?.Length==LanVoice.Block) self.RouteVoice(id,packet.data);
                    break;
                case RadioOp.Command:
                    if (packet.text?.Length<=256 && self.AllowChat(peer))
                        self.wire.ToPeer(peer,new RadioPacket(RadioOp.Output,DirectorConsole.OnRemoteCommand(id,packet.text)),true);
                    break;
            }
        }
        void Handshake(int peer,RadioPacket packet)
        {
            if (string.IsNullOrEmpty(packet.text) || packet.text.Length>512) { Reject(peer,"Некорректное рукопожатие."); return; }
            Hello hello;
            try { hello=JsonUtility.FromJson<Hello>(packet.text); }
            catch(ArgumentException) { Reject(peer,"Некорректное рукопожатие."); return; }
            if (hello==null || hello.protocol!=Protocol) { Reject(peer,"Несовместимая версия протокола."); return; }
            if (steam) { CheckSteamIdentity(peer,hello,packet.data); return; }
            if (!Guid.TryParseExact(hello.id,"D",out var guid)) { Reject(peer,"Недействительный ID установки."); return; }
            AdmitPeer(peer,guid.ToString("D"),hello.name);
        }
        void Reject(int peer,string message)
        {
            waiting.Remove(peer);
            wire?.ToPeer(peer,new RadioPacket(RadioOp.Refused,message),true);
            wire?.DisconnectPeer(peer);
        }
        void AdmitPeer(int peer,string id,string name)
        {
            if (!waiting.Remove(peer) || wire==null) return;
            if (!Expedition.I.Admit(id,Bound(name,32),out var reason)) { Reject(peer,reason); return; }
            roster.Add(peer,id);
            wire.ToPeer(peer,new RadioPacket(RadioOp.Welcome,id),true);
            wire.ToPeer(peer,Snapshot(Expedition.I.State),true);
        }
        internal static void FromHost(RadioPacket packet)
        {
            if (!self || self.host) return;
            if (packet.op==RadioOp.Refused) { QueueFailure(Clean(packet.text)); return; }
            if (packet.op==RadioOp.Welcome && self.pending && packet.text==self.localId)
            {
                self.pending=false; self.connected=true; Status="";
                Expedition.I.ClientReady(self.localId); self.StartAudio();
                Debug.Log("MeowDeep: guest admitted");
                return;
            }
            if (!self.connected) return;
            switch(packet.op)
            {
                case RadioOp.Snapshot:
                    try
                    {
                        var state=UnpackWorld(packet.data);
                        if (state!=null) Expedition.I.ApplySnapshot(state);
                    }
                    catch (System.IO.InvalidDataException) { QueueFailure("Повреждён снимок игровой сессии."); }
                    catch (ArgumentException) { QueueFailure("Недействительный снимок игровой сессии."); }
                    break;
                case RadioOp.Chat: Remember(JsonUtility.FromJson<ChatLine>(packet.text)); break;
                case RadioOp.Voice: self.lanVoice?.Receive(packet.text,packet.data); break;
                case RadioOp.Output: DirectorConsole.Print(Clean(packet.text)); break;
            }
        }
        internal static RadioPacket Snapshot(WorldState state)
        {
            var data=Encoding.UTF8.GetBytes(JsonUtility.ToJson(state));
            using var buffer=new System.IO.MemoryStream();
            using (var compressed=new System.IO.Compression.DeflateStream(buffer,System.IO.Compression.CompressionLevel.Fastest,true))
                compressed.Write(data,0,data.Length);
            return new RadioPacket(RadioOp.Snapshot,null,buffer.ToArray());
        }
        internal static WorldState UnpackWorld(byte[] bytes)
        {
            if (bytes==null || bytes.Length==0 || bytes.Length>MaxPackedWorld) return null;
            using var source=new System.IO.MemoryStream(bytes);
            using var stream=new System.IO.Compression.DeflateStream(source,System.IO.Compression.CompressionMode.Decompress);
            using var reader=new System.IO.StreamReader(stream,Encoding.UTF8);
            var text=new StringBuilder();
            var chunk=new char[2048];
            int length;
            while ((length=reader.Read(chunk,0,chunk.Length))>0)
            {
                if (text.Length+length>MaxWorldText) return null;
                text.Append(chunk,0,length);
            }
            return JsonUtility.FromJson<WorldState>(text.ToString());
        }
        public static void Broadcast(WorldState state)
        {
            if (!self || !self.connected || !self.host) return;
            self.PublishSteam();
            if (self.roster.Count==0) return;
            var packet=Snapshot(state);
            foreach(int peer in self.roster.Keys) self.wire.ToPeer(peer,packet,false);
        }
        public static void Send(PilotInput input)
        {
            if (!self || !self.connected || self.host) return;
            bool action=input.jump || input.interact || input.drop || input.colorSelection!=0 || input.emote!=0 || input.leaveWardrobe;
            self.wire.ToServer(new RadioPacket(RadioOp.Input,JsonUtility.ToJson(input)),action);
        }
        public static void SendConsoleCommand(string command)
        {
            if (IsConnected && !self.host) self.wire.ToServer(new RadioPacket(RadioOp.Command,Bound(command,256)),true);
        }
        bool AllowChat(int peer)
        {
            if (!quotas.TryGetValue(peer,out var times)) quotas[peer]=times=new Queue<double>();
            while(times.Count>0 && times.Peek()<=Now-1) times.Dequeue();
            if (times.Count>=4) return false;
            times.Enqueue(Now); return true;
        }
        internal static bool ChatAudience(bool deadSender,bool deadReceiver) => !deadSender || deadReceiver;
        public static void SendChat(string value)
        {
            string line=Bound(value,240);
            if (line.Length==0 || !Expedition.I) return;
            if (Expedition.I.IsHost) self.RouteChat(Expedition.I.LocalId,line);
            else if (IsConnected) self.wire.ToServer(new RadioPacket(RadioOp.Chat,line),true);
        }
        void RouteChat(string id,string text)
        {
            var world=Expedition.I.State;
            var actor=world.Find(id);
            if (actor==null) return;
            var line=new ChatLine{sender=id,name=Bound(actor.name,32),text=Bound(text,240),dead=actor.hp<=0};
            if (line.text.Length==0) return;
            if (ChatAudience(line.dead,world.Find(Expedition.I.LocalId)?.hp<=0)) Remember(line);
            var packet=new RadioPacket(RadioOp.Chat,JsonUtility.ToJson(line));
            foreach(var entry in roster)
                if (ChatAudience(line.dead,world.Find(entry.Value)?.hp<=0)) wire.ToPeer(entry.Key,packet,true);
        }
        static void Remember(ChatLine line)
        {
            if (line==null) return;
            if (history.Count==64) history.RemoveAt(0);
            history.Add(line);
        }
        internal static void MicrophoneFrame(byte[] data)
        {
            if (!IsConnected || self.steam) return;
            if (self.host) self.RouteVoice(self.localId,data);
            else self.wire.ToServer(new RadioPacket(RadioOp.Voice,null,data),false);
        }
        void RouteVoice(string sender,byte[] data)
        {
            var world=Expedition.I.State;
            var actor=world.Find(sender);
            if (actor==null) return;
            var packet=new RadioPacket(RadioOp.Voice,sender,data);
            bool dead=actor.hp<=0;
            foreach (var peer in roster)
            {
                var recipient=world.Find(peer.Value);
                if (recipient!=null && recipient.id!=sender && (recipient.hp<=0)==dead) wire.ToPeer(peer.Key,packet,false);
            }
            if (sender!=localId && (world.Find(localId)?.hp<=0)==dead) lanVoice?.Receive(sender,data);
        }
        internal static void QueueFailure(string reason)
        { if (self && string.IsNullOrEmpty(self.deferredFailure)) self.deferredFailure=reason; }
        void Fail(string reason)
        {
            bool wasConnected=connected;
            Clear();
            Status=Clean(reason);
            Debug.Log("MeowDeep radio: "+Status);
            if (wasConnected && Expedition.I) Expedition.I.Disconnected(Status);
        }
        public static void Cancel() => Stop();
        public static void Stop() { if (self) self.Clear(); }
        void Clear()
        {
            bool hadSession=connected;
            connected=pending=false; deferredFailure=null;
            lanVoice?.Dispose(); lanVoice=null;
            wire?.Dispose(); wire=null;
            LeaveSteam();
            waiting.Clear(); quotas.Clear(); roster.Clear(); history.Clear();
            steam=host=false; Status="";
            if (hadSession) Debug.Log("MeowDeep: radio stopped");
        }
        void Update()
        {
            TickSteam();
            if (deferredFailure!=null) { Fail(deferredFailure); return; }
            if (pending && Now>deadline) { Fail("Время ожидания соединения истекло."); return; }
            if (host && waiting.Count>0)
            {
                expired.Clear();
                foreach (var peer in waiting) if (peer.Value<Now) expired.Add(peer.Key);
                foreach (int peer in expired) Reject(peer,"Время ожидания рукопожатия истекло.");
            }
            if (connected) lanVoice?.Tick();
        }
    }
}
