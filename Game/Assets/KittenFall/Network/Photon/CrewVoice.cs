using System;
using Photon.Realtime;
using Photon.Voice.Unity;
using UnityEngine;

namespace MeowDeep.Cloud
{
    public sealed class CrewVoice : VoiceConnection
    {
        Recorder mic;
        string roomName, identity;
        bool toggle,requested,closing,logged;
        int previousMode=-1;
        byte group;
        public bool Talking=>mic && mic.IsCurrentlyTransmitting;
        public void ConnectRoom(string room,string steamUser,AppSettings settings)
        {
            roomName=room; identity=steamUser;
            Client.AuthValues=new AuthenticationValues(identity);
            var input=new GameObject("Микрофон рации");
            input.transform.SetParent(transform,false);
            mic=input.AddComponent<Recorder>();
            mic.UserData=identity;
            mic.InterestGroup=1; mic.TransmitEnabled=false;
            mic.RecordWhenJoined=true;
            mic.MicrophoneType=Recorder.MicType.Unity;
            mic.DebugEchoMode=false; mic.VoiceDetectionThreshold=.009f;
            AddRecorder(mic);
            if (!ConnectUsingSettings(settings)) RadioLink.ReportVoiceStatus("Не удалось подключиться к Photon Voice.");
        }
        protected override void Update()
        {
            base.Update();
            if (closing || !mic || !Expedition.I) return;
            if (!requested && Client.State==ClientState.ConnectedToMasterServer)
            {
                requested=true;
                Client.OpJoinOrCreateRoom(new EnterRoomParams{RoomName=roomName,RoomOptions=new RoomOptions
                    {IsVisible=false,MaxPlayers=6,PublishUserId=true,EmptyRoomTtl=0}});
            }
            if (Client.State==ClientState.Disconnected && !logged)
            {
                logged=true; RadioLink.ReportVoiceStatus("Связь Photon Voice закрыта: "+Client.DisconnectedCause);
            }
            if(Client.State!=ClientState.Joined) return;
            var actor=Expedition.I.State.Find(identity);
            if (actor==null) { mic.TransmitEnabled=false; return; }
            byte next=actor.hp>0?(byte)1:(byte)2;
            if (group!=next)
            {
                if (!Client.OpChangeGroups(group==0 ? null : new[]{group},new[]{next})) return;
                group=next; mic.InterestGroup=next;
                Debug.Log("MeowDeep: Photon Voice joined group "+next);
            }
            int mode=GameSettings.Data.radioMode;
            if (mode!=previousMode) { previousMode=mode; toggle=false; }
            if (mode==1 && !GameScreen.BlocksInput && CrewControls.Pressed("radio")) toggle=!toggle;
            mic.VoiceDetection=mode==0;
            mic.TransmitEnabled=mode==0 || (mode==1 ? toggle : !GameScreen.BlocksInput && CrewControls.Held("radio"));
        }
        protected override Speaker InstantiateSpeakerForRemoteVoice(int playerId,byte voiceId,object userData)
        {
            string id=userData as string;
            var peer=Client.CurrentRoom?.GetPlayer(playerId);
            if (string.IsNullOrEmpty(id) || id==identity || peer==null || peer.UserId!=id) return null;
            var go=new GameObject("Голос "+id);
            go.transform.SetParent(transform,false);
            var audio=go.AddComponent<AudioSource>();
            audio.playOnAwake=false; audio.dopplerLevel=0; audio.minDistance=1.4f; audio.maxDistance=20;
            audio.rolloffMode=AudioRolloffMode.Linear; audio.outputAudioMixerGroup=Soundscape.VoiceGroup;
            audio.mute=true;
            go.AddComponent<RadioTone>().Owner=id;
            var follow=go.AddComponent<VoiceLocation>();
            follow.id=id; follow.audioOut=audio;
            var speaker=go.AddComponent<Speaker>();
            speaker.OnRemoteVoiceRemoveAction+=_=>{if(go) Destroy(go);};
            return speaker;
        }
        public void Close()
        {
            closing=true;
            if (mic) { mic.TransmitEnabled=false; mic.RecordingEnabled=false; }
            if (Client.IsConnected) Client.Disconnect();
        }
    }
    internal sealed class VoiceLocation : MonoBehaviour
    {
        public string id;
        public AudioSource audioOut;
        void LateUpdate()
        {
            var session=Expedition.I;
            if (!session || !audioOut) return;
            var person=session.State.Find(id);
            var local=session.State.Find(session.LocalId);
            audioOut.mute=person==null || local==null || (local.hp<=0)!=(person.hp<=0);
            if (audioOut.mute) return;
            var avatar=PhotonSession.Avatar(id);
            transform.position=(avatar?avatar.position:person.position)+Vector3.up*.9f;
            audioOut.spatialBlend=person.hp>0?1:0;
            audioOut.volume=RadioLink.Volume(id);
            if(!audioOut.outputAudioMixerGroup) audioOut.outputAudioMixerGroup=Soundscape.VoiceGroup;
        }
    }
}
