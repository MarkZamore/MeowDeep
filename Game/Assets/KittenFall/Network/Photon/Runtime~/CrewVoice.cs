using Photon.Realtime;
using Photon.Voice.Fusion;
using Photon.Voice.Unity;
using UnityEngine;

namespace MeowDeep.Cloud
{
    public sealed class CrewVoice : FusionVoiceClient
    {
        Recorder mic;
        string roomName, identity;
        int previousMode = -1;
        byte group;
        bool toggle, closing;
        public bool Talking => mic && mic.IsCurrentlyTransmitting;

        public void Open(string localId, string secretRoom)
        {
            identity = localId;
            roomName = secretRoom;
            UseFusionAppSettings = true;
            UseFusionAuthValues = false;
            var input = new GameObject("Микрофон");
            input.transform.SetParent(transform, false);
            mic = input.AddComponent<Recorder>();
            mic.UserData = identity;
            mic.InterestGroup = 1;
            mic.TransmitEnabled = false;
            mic.RecordWhenJoined = true;
            mic.VoiceDetectionThreshold = .009f;
            mic.MicrophoneType = Recorder.MicType.Unity;
            PrimaryRecorder = mic;
            AddRecorder(mic);
        }

        protected override string GetVoiceRoomName() => roomName;

        protected override bool ConnectVoice()
        {
            // Voice publishes the admitted character id for speaker-to-avatar binding,
            // independently of the runner's transient Photon actor.
            Client.AuthValues = new AuthenticationValues(identity);
            return base.ConnectVoice();
        }

        protected override bool JoinVoiceRoom(string voiceRoomName)
        {
            if (closing || string.IsNullOrEmpty(voiceRoomName)) return false;
            return Client.OpJoinOrCreateRoom(new EnterRoomArgs
            {
                RoomName = voiceRoomName,
                RoomOptions = new RoomOptions { IsVisible = false, MaxPlayers = 6, PublishUserId = true }
            });
        }

        void LateUpdate()
        {
            if (closing || !mic) return;
            var session = Expedition.I;
            var local = session ? session.State.Find(identity) : null;
            if (!Client.InRoom || local == null)
            {
                mic.TransmitEnabled = false;
                group = 0;
                return;
            }
            byte target = local.hp > 0 ? (byte)1 : (byte)2;
            if (target != group)
            {
                mic.TransmitEnabled = false;
                if (!Client.OpChangeGroups(group == 0 ? null : new[] { group }, new[] { target })) return;
                group = target;
                mic.InterestGroup = group;
            }
            int mode = GameSettings.Data.radioMode;
            if (mode != previousMode) { previousMode = mode; toggle = false; }
            if (mode == 1 && !GameScreen.BlocksInput && CrewControls.Pressed("radio")) toggle = !toggle;
            mic.VoiceDetection = mode == 0;
            mic.TransmitEnabled = mode == 0 || (mode == 1 ? toggle : !GameScreen.BlocksInput && CrewControls.Held("radio"));
        }

        protected override Speaker InstantiateSpeakerForRemoteVoice(int playerId, byte voiceId, object userData)
        {
            var id = userData as string;
            var peer = Client.CurrentRoom?.GetPlayer(playerId);
            if (closing || string.IsNullOrEmpty(id) || id == identity || peer?.UserId != id) return null;
            var go = new GameObject("Голос " + id);
            go.transform.SetParent(transform, false);
            var audio = go.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.dopplerLevel = 0;
            audio.minDistance = 1.4f;
            audio.maxDistance = 20;
            audio.rolloffMode = AudioRolloffMode.Linear;
            audio.outputAudioMixerGroup = Soundscape.VoiceGroup;
            audio.mute = true;
            go.AddComponent<RadioTone>().Owner = id;
            var position = go.AddComponent<FusionVoicePosition>();
            position.owner = id;
            position.output = audio;
            var speaker = go.AddComponent<Speaker>();
            speaker.OnRemoteVoiceRemoveAction += _ => { if (go) Destroy(go); };
            return speaker;
        }

        public void Close()
        {
            closing = true;
            AutoConnectAndJoin = false;
            if (mic) { mic.TransmitEnabled = false; mic.RecordingEnabled = false; }
            if (Client.IsConnected) Disconnect();
        }
    }

    internal sealed class FusionVoicePosition : MonoBehaviour
    {
        public string owner;
        public AudioSource output;

        void LateUpdate()
        {
            var session = Expedition.I;
            var remote = session ? session.State.Find(owner) : null;
            var local = session ? session.State.Find(session.LocalId) : null;
            output.mute = local == null || remote == null || (local.hp > 0) != (remote.hp > 0);
            if (output.mute) return;
            var avatar = RadioLink.Avatar(owner);
            transform.position = (avatar ? avatar.position : remote.position) + Vector3.up * .9f;
            output.spatialBlend = remote.hp > 0 ? 1 : 0;
            output.volume = RadioLink.Volume(owner);
            if (!output.outputAudioMixerGroup) output.outputAudioMixerGroup = Soundscape.VoiceGroup;
        }
    }
}
