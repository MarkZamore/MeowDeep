using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Steamworks;
using UnityEngine;

namespace MeowDeep
{
    public sealed partial class RadioLink
    {
        [DllImport("GfxPluginKittenFallSteam", CallingConvention=CallingConvention.Cdecl)]
        static extern IntPtr MeowDeepSteamStatus();
        const string Product="MeowDeep";
        CSteamID lobby, requestedLobby;
        CallResult<LobbyCreated_t> created;
        CallResult<LobbyEnter_t> entered;
        Callback<GameLobbyJoinRequested_t> invited;
        Callback<GameOverlayActivated_t> overlay;
        Callback<LobbyDataUpdate_t> changed;
        Callback<ValidateAuthTicketResponse_t> validation;
        readonly Dictionary<int,Hello> identities=new Dictionary<int,Hello>();
        readonly Dictionary<int,CSteamID> validated=new Dictionary<int,CSteamID>();
        readonly Dictionary<ulong,string> friendRooms=new Dictionary<ulong,string>();
        readonly List<SteamRoom> discoveries=new List<SteamRoom>();
        IPhotonSession photon;
        HAuthTicket ticket=HAuthTicket.Invalid;
        bool attached,readingCommand,passiveChecked;
        string sceneLabel,cloudRoom,incomingInvite;
        int generation;
        public static event Action<bool,string> SteamFormRequested;
        public static IReadOnlyList<SteamRoom> SteamRooms => self ? self.discoveries : Array.Empty<SteamRoom>();
        public static string SteamId => self && self.lobby.IsValid()?self.lobby.ToString():"";
        bool PhotonTalking => photon?.Talking??false;
        public static void Invite()
        {
            if (IsConnected && self.steam && self.lobby.IsValid())
                SteamFriends.ActivateGameOverlayInviteDialog(self.lobby);
        }
        bool AttachSteam()
        {
            if (attached)
            {
                if (SteamUser.BLoggedOn()) return true;
                Status="Войдите в клиент Steam и снова откройте игру.";
                return false;
            }
            try
            {
#if UNITY_EDITOR
                if (SteamAPI.InitEx(out var reason)!=ESteamAPIInitResult.k_ESteamAPIInitResult_OK)
                    throw new InvalidOperationException(reason);
#elif UNITY_STANDALONE_WIN
                var reason=Marshal.PtrToStringAnsi(MeowDeepSteamStatus());
                if (!string.IsNullOrEmpty(reason)) throw new InvalidOperationException(reason);
                if (!PlayerSteamContext.Attach()) throw new InvalidOperationException("Steamworks.NET");
#else
                throw new PlatformNotSupportedException("Steam требует Windows x64.");
#endif
                attached=true;
                invited=Callback<GameLobbyJoinRequested_t>.Create(e=>incomingInvite=e.m_steamIDLobby.ToString());
                overlay=Callback<GameOverlayActivated_t>.Create(e=>Debug.Log("Steam overlay active="+e.m_bActive));
                validation=Callback<ValidateAuthTicketResponse_t>.Create(Validated);
                changed=Callback<LobbyDataUpdate_t>.Create(LobbyChanged);
                if (!SteamUser.BLoggedOn()) { Status="Войдите в клиент Steam и снова откройте игру."; return false; }
                return true;
            }
            catch(Exception ex)
            {
                Status="Запустите клиент Steam, войдите в аккаунт и снова откройте игру. "+Clean(ex.Message);
                return false;
            }
        }
        public static void BrowseSteam(bool forJoin)
        {
            self.Clear();
            if (!self.AttachSteam()) return;
            if (forJoin) RefreshSteam();
        }
        public static void RefreshSteam()
        {
            if (!self.AttachSteam()) return;
            self.discoveries.Clear(); self.friendRooms.Clear();
            var flags=EFriendFlags.k_EFriendFlagImmediate;
            int count=SteamFriends.GetFriendCount(flags);
            for(int i=0;i<count;i++)
            {
                var friend=SteamFriends.GetFriendByIndex(i,flags);
                if (!SteamFriends.GetFriendGamePlayed(friend,out var game) || !game.m_steamIDLobby.IsValid() || game.m_gameID.AppID().m_AppId!=480) continue;
                ulong key=game.m_steamIDLobby.m_SteamID;
                self.friendRooms[key]=Bound(SteamFriends.GetFriendPersonaName(friend),32);
                SteamMatchmaking.RequestLobbyData(game.m_steamIDLobby);
                self.UpdateListing(game.m_steamIDLobby);
            }
        }
        void UpdateListing(CSteamID room)
        {
            discoveries.RemoveAll(r=>r.id==room.ToString());
            if (friendRooms.TryGetValue(room.m_SteamID,out var friend) && ValidRoom(room)==null)
                discoveries.Add(new SteamRoom{id=room.ToString(),name=friend});
        }
        static string Data(CSteamID room,string key)=>SteamMatchmaking.GetLobbyData(room,key);
        string ValidRoom(CSteamID room)
        {
            if (Data(room,"game")!=Product) return "Лобби закрыто или принадлежит другой игре.";
            if (Data(room,"protocol")!=Protocol) return "Несовместимая версия протокола.";
            string phase=Data(room,"phase");
            if (phase=="Closed") return "Лобби Steam закрыто.";
            if (string.IsNullOrEmpty(phase)) return "Хост подключается к Photon.";
            if (phase!="Lobby") return "Забег уже начался.";
            if (string.IsNullOrEmpty(Data(room,"room")) || string.IsNullOrEmpty(Data(room,"region")))
                return "Хост подключается к Photon.";
            return null;
        }
        public static void HostSteam()
        {
            self.Clear();
            if (!self.AttachSteam()) return;
            self.Begin(true,true,SteamUser.GetSteamID().ToString(),SteamFriends.GetPersonaName());
            int attempt=self.generation;
            var request=CallResult<LobbyCreated_t>.Create();
            self.created=request;
            request.Set(SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly,6),(result,failure)=>
            {
                var room=new CSteamID(result.m_ulSteamIDLobby);
                if (self.generation!=attempt) { if(room.IsValid()) SteamMatchmaking.LeaveLobby(room); return; }
                if (failure || result.m_eResult!=EResult.k_EResultOK) { QueueFailure("Steam не создал лобби: "+result.m_eResult); return; }
                self.lobby=room;
                SteamMatchmaking.SetLobbyJoinable(room,false);
                SteamMatchmaking.SetLobbyData(room,"game",Product);
                SteamMatchmaking.SetLobbyData(room,"protocol",Protocol);
                self.cloudRoom="md-"+Guid.NewGuid().ToString("N");
                self.OpenPhoton(true,self.cloudRoom,"");
            });
        }
        public static void JoinSteam(string id)
        {
            self.Clear();
            if (!ulong.TryParse(id,out var numeric) || !new CSteamID(numeric).IsLobby())
            { Status="Введите числовой ID лобби Steam."; return; }
            if (!self.AttachSteam()) return;
            self.Begin(false,true,SteamUser.GetSteamID().ToString(),SteamFriends.GetPersonaName());
            self.requestedLobby=new CSteamID(numeric);
            if (!SteamMatchmaking.RequestLobbyData(self.requestedLobby)) self.Fail("Лобби Steam недоступно.");
        }
        void LobbyChanged(LobbyDataUpdate_t change)
        {
            var room=new CSteamID(change.m_ulSteamIDLobby);
            if (change.m_ulSteamIDMember!=change.m_ulSteamIDLobby) return;
            UpdateListing(room);
            if (!pending || host || room!=requestedLobby) return;
            requestedLobby=CSteamID.Nil;
            var reason=ValidRoom(room);
            if (change.m_bSuccess==0) { Fail("Лобби Steam закрыто."); return; }
            if (reason!=null) { Fail(reason); return; }
            int attempt=generation;
            entered=CallResult<LobbyEnter_t>.Create();
            entered.Set(SteamMatchmaking.JoinLobby(room),(result,failed)=>
            {
                if (generation!=attempt) { if(!failed) SteamMatchmaking.LeaveLobby(room); return; }
                var response=(EChatRoomEnterResponse)result.m_EChatRoomEnterResponse;
                if (failed || response!=EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
                {
                    string message=response switch
                    {
                        EChatRoomEnterResponse.k_EChatRoomEnterResponseFull => "В лобби уже шесть игроков.",
                        EChatRoomEnterResponse.k_EChatRoomEnterResponseDoesntExist => "Лобби Steam закрыто.",
                        EChatRoomEnterResponse.k_EChatRoomEnterResponseNotAllowed => "У вас нет доступа к этому лобби Steam.",
                        _ => "Steam не разрешил вход в лобби."
                    };
                    QueueFailure(message);
                    return;
                }
                lobby=room;
                var error=ValidRoom(room);
                if (error!=null) { QueueFailure(error); return; }
                cloudRoom=Data(room,"room");
                OpenPhoton(false,cloudRoom,Data(room,"region"));
            });
        }
        void OpenPhoton(bool server,string room,string region)
        {
            try
            {
                photon=PhotonSession.Create?.Invoke();
                if (photon==null) throw new InvalidOperationException("Отсутствует сетевой SDK Photon Realtime / Voice.");
                wire=new PhotonWire(photon);
                photon.Open(server,room,region,localId,Protocol);
            }
            catch(Exception ex) { QueueFailure(ex.Message); }
        }
        internal static void PhotonOnline(bool server)
        {
            if (server) HostOnline(); else Identify();
        }
        void StartPhotonVoice() { photon?.EnableVoice(); }
        void PublishSteam()
        {
            if (!steam || !host || !connected || !lobby.IsValid() || photon==null) return;
            var phase=Expedition.I.State.phase;
            if (sceneLabel==phase) return;
            sceneLabel=phase;
            SteamMatchmaking.SetLobbyData(lobby,"room",cloudRoom);
            SteamMatchmaking.SetLobbyData(lobby,"region",photon.Region);
            SteamMatchmaking.SetLobbyData(lobby,"phase",phase);
            SteamMatchmaking.SetLobbyJoinable(lobby,phase=="Lobby");
            Debug.Log("Steam lobby "+lobby+" / Photon "+phase);
        }

        byte[] MakeTicket()
        {
            SteamNetworkingIdentity owner=new SteamNetworkingIdentity();
            owner.SetSteamID(SteamMatchmaking.GetLobbyOwner(lobby));
            byte[] buffer=new byte[2048];
            ticket=SteamUser.GetAuthSessionTicket(buffer,buffer.Length,out uint length,ref owner);
            if (ticket==HAuthTicket.Invalid || length==0) { QueueFailure("Steam не выдал билет участника."); return null; }
            Array.Resize(ref buffer,(int)length);
            return buffer;
        }
        void CheckSteamIdentity(int peer,Hello hello,byte[] proof)
        {
            if (identities.ContainsKey(peer)) return;
            if (proof==null || proof.Length==0 || proof.Length>2048 || !ulong.TryParse(hello.id,out var numeric))
            { Reject(peer,"Недействительный билет Steam."); return; }
            var user=new CSteamID(numeric);
            int members=SteamMatchmaking.GetNumLobbyMembers(lobby);
            bool inLobby=false;
            for(int i=0;i<members;i++) if(SteamMatchmaking.GetLobbyMemberByIndex(lobby,i)==user) inLobby=true;
            if (!inLobby || user==SteamUser.GetSteamID() || validated.ContainsValue(user))
            { Reject(peer,"Аккаунт отсутствует в лобби или уже подключён."); return; }
            if (SteamUser.BeginAuthSession(proof,proof.Length,user)!=EBeginAuthSessionResult.k_EBeginAuthSessionResultOK)
            { Reject(peer,"Steam отклонил билет участника."); return; }
            validated[peer]=user; identities[peer]=hello;
        }
        void Validated(ValidateAuthTicketResponse_t result)
        {
            int peer=-1;
            foreach(var entry in validated) if(entry.Value==result.m_SteamID) { peer=entry.Key; break; }
            if(peer<0) return;
            if(result.m_eAuthSessionResponse!=EAuthSessionResponse.k_EAuthSessionResponseOK)
            { Reject(peer,"Steam отозвал допуск участника."); return; }
            if (!identities.TryGetValue(peer,out var hello)) return;
            identities.Remove(peer);
            AdmitPeer(peer,hello.id,hello.name);
        }
        void EndPeerAuth(int peer)
        {
            identities.Remove(peer);
            if (!validated.TryGetValue(peer,out var id)) return;
            SteamUser.EndAuthSession(id); validated.Remove(peer);
        }
        void LeaveSteam()
        {
            generation++; photon=null;
            if (!attached) return;
            foreach(var peer in validated.Values) SteamUser.EndAuthSession(peer);
            identities.Clear(); validated.Clear();
            if(ticket!=HAuthTicket.Invalid) { SteamUser.CancelAuthTicket(ticket); ticket=HAuthTicket.Invalid; }
            if(lobby.IsValid())
            {
                if(host && SteamMatchmaking.GetLobbyOwner(lobby)==SteamUser.GetSteamID())
                { SteamMatchmaking.SetLobbyJoinable(lobby,false); SteamMatchmaking.SetLobbyData(lobby,"phase","Closed"); }
                SteamMatchmaking.LeaveLobby(lobby);
            }
            lobby=requestedLobby=CSteamID.Nil; sceneLabel="";
        }
        void ReleaseSteam()
        {
            if(!attached) return;
            created?.Dispose(); entered?.Dispose(); changed?.Dispose(); validation?.Dispose(); overlay?.Dispose(); invited?.Dispose();
#if UNITY_EDITOR
            SteamAPI.Shutdown();
#endif
            attached=false;
        }
        void TickSteam()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if(!passiveChecked)
            {
                passiveChecked=true;
                // Receive invitations with the normal menu open. Keep solo startup free of error messages.
                if(string.IsNullOrEmpty(Marshal.PtrToStringAnsi(MeowDeepSteamStatus()))) { AttachSteam(); Status=""; }
            }
#endif
            if (attached) SteamAPI.RunCallbacks();
            photon?.Tick();
            if (Expedition.I==null) return;
            if (!string.IsNullOrEmpty(incomingInvite))
            {
                string id=incomingInvite; incomingInvite=null;
                if(Expedition.I.State.phase!="Menu") Expedition.I.Leave();
                SteamFormRequested?.Invoke(true,id); JoinSteam(id);
            }
            if (readingCommand || Expedition.I.State.phase!="Menu") return;
            readingCommand=true;
            var args=Environment.GetCommandLineArgs();
            for(int i=1;i<args.Length;i++)
            {
                if(args[i]=="+connect_lobby" && i+1<args.Length) { incomingInvite=args[i+1]; break; }
                if(args[i]!="-kittenfall-steam" && args[i]!="-meowdeep-steam") continue;
                string mode=i+1<args.Length?args[i+1]:"browse-join";
                bool join=mode=="browse-join" || mode=="join";
                string id=mode=="join" && i+2<args.Length?args[i+2]:"";
                SteamFormRequested?.Invoke(join,id);
                if(mode=="host") HostSteam(); else if(mode=="join") JoinSteam(id); else BrowseSteam(join);
                break;
            }
        }
    }
}
