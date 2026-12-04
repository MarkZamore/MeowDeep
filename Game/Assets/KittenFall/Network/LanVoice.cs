using System;
using System.Collections.Generic;
using FishNet.Broadcast;
using MetaVoiceChat;
using MetaVoiceChat.Input;
using MetaVoiceChat.Input.Mic;
using MetaVoiceChat.NetProviders;
using MetaVoiceChat.Output.AudioSource;
using UnityEngine;

namespace MeowDeep
{
    public struct LanVoiceFrame : IBroadcast
    {
        public string sender;
        public int index, sceneEpoch, hostEpoch;
        public bool observer;
        public double timestamp;
        public byte[] opus;
    }

    internal sealed class LanVoice : INetProvider, IDisposable
    {
        internal const int MaxPayload = 800;
        readonly Action<LanVoiceFrame> transmit;
        readonly Dictionary<string, MetaVc> speakers = new Dictionary<string, MetaVc>();
        readonly List<string> remove = new List<string>();
        readonly string localId;
        MetaVc microphone;
        VcMicAudioInput microphoneInput;
        double lastSpeech;
        int lastSceneEpoch = -1;
        bool listenerObserved;
        public bool IsLocalPlayerDeafened => false;
        public bool Talking => lastSpeech > 0 && LanDiscovery.Now - lastSpeech < .2;

        public LanVoice(string localId, Action<LanVoiceFrame> transmit)
        {
            this.localId = localId;
            this.transmit = transmit;
            microphone = Create(localId, true);
        }

        MetaVc Create(string id, bool local)
        {
            var go = new GameObject(local ? "LAN microphone" : "LAN voice " + id);
            go.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(go);
            var vc = go.AddComponent<MetaVc>();
            vc.config = new VcConfig();
            vc.isDeafened = new();
            vc.isInputMuted = new();
            vc.isOutputMuted = new();
            vc.isSpeaking = new();
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1;
            source.minDistance = 1.4f;
            source.maxDistance = 20;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.dopplerLevel = 0;
            source.bypassReverbZones = true;
            source.spatializePostEffects = true;
            source.outputAudioMixerGroup = Soundscape.VoiceGroup;
            var output = go.AddComponent<VcAudioSourceOutput>();
            output.metaVc = vc;
            output.audioSource = source;
            vc.audioOutput = output;
            if (!local) go.AddComponent<RadioTone>().Owner = id;
            if (local)
            {
                var input = go.AddComponent<VcMicAudioInput>();
                input.metaVc = vc;
                // Voice commands and enemy hearing tap every microphone frame before the silence gate drops it.
                var tap = go.AddComponent<LanVoiceTap>();
                tap.optionalNextInputFilter = go.AddComponent<LanVoiceGate>();
                input.optionalFirstInputFilter = tap;
                vc.audioInput = input;
                microphoneInput = input;
                source.mute = true;
            }
            go.SetActive(true);
            try { vc.StartClient(this, local, MaxPayload); }
            catch { UnityEngine.Object.Destroy(go); throw; }
            return vc;
        }

        public void RelayFrame(int index, double timestamp, ReadOnlySpan<byte> data)
        {
            var state = Expedition.I?.State;
            var member = state?.Find(localId);
            if (!RadioLink.IsConnected || member == null || data.Length == 0 || data.Length > MaxPayload) return;
            lastSpeech = LanDiscovery.Now;
            transmit(new LanVoiceFrame { sender = localId, index = index, timestamp = timestamp, opus = data.ToArray(),
                sceneEpoch = state.sceneEpoch, hostEpoch = state.hostEpoch, observer = member.hp <= 0 });
        }

        internal static bool Valid(LanVoiceFrame frame, string sender)
        {
            var state = Expedition.I?.State;
            var member = state?.Find(sender);
            return RadioLink.IsConnected && member != null && frame.index >= 0 && frame.timestamp >= 0 &&
                frame.timestamp <= int.MaxValue && frame.opus != null &&
                frame.opus.Length > 0 && frame.opus.Length <= MaxPayload && frame.sceneEpoch == state.sceneEpoch &&
                frame.hostEpoch == state.hostEpoch && frame.observer == (member.hp <= 0);
        }

        public void Receive(LanVoiceFrame frame)
        {
            if (!Valid(frame, frame.sender) || !RadioLink.CanHear(frame.sender, localId)) return;
            ResetChangedChannel();
            if (!speakers.TryGetValue(frame.sender, out var vc)) speakers.Add(frame.sender, vc = Create(frame.sender, false));
            Place(frame.sender, vc);
            try { vc.ReceiveFrame(frame.index, frame.timestamp, 0, frame.opus); }
            catch (Exception error) when (error is ArgumentException || error is Concentus.OpusException)
            { /* Drop the damaged Opus frame and continue decoding the stream. */ }
        }

        void Place(string id, MetaVc vc)
        {
            var member = Expedition.I.State.Find(id);
            var avatar = RadioLink.Avatar(id);
            vc.transform.position = (avatar ? avatar.position : member.position) + Vector3.up * .9f;
            var source = ((VcAudioSourceOutput)vc.audioOutput).audioSource;
            Soundscape.PositionVoice(source, member.hp > 0);
            source.volume = RadioLink.Volume(id);
            if (!source.outputAudioMixerGroup) source.outputAudioMixerGroup = Soundscape.VoiceGroup;
        }
        public void Tick()
        {
            ResetChangedChannel();
            microphone.isInputMuted.Value = !RadioKey.Open;
            if (microphoneInput) microphoneInput.SetSelectedDevice(SoundDevices.Microphone);
            remove.Clear();
            foreach (var pair in speakers)
                if (RadioLink.CanHear(pair.Key, localId)) Place(pair.Key, pair.Value);
                else remove.Add(pair.Key);
            foreach (var id in remove) { Close(speakers[id]); speakers.Remove(id); }
        }

        void ResetChangedChannel()
        {
            var state = Expedition.I.State;
            bool observer = state.Find(localId)?.hp <= 0;
            if (lastSceneEpoch == state.sceneEpoch && listenerObserved == observer) return;
            lastSceneEpoch = state.sceneEpoch;
            listenerObserved = observer;
            foreach (var speaker in speakers.Values) Close(speaker);
            speakers.Clear();
        }

        static void Close(MetaVc vc)
        {
            if (!vc) return;
            vc.StopClient();
            vc.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(vc.gameObject);
        }
        public void Dispose()
        {
            Close(microphone);
            foreach (var speaker in speakers.Values) Close(speaker);
            speakers.Clear();
        }
    }

    internal sealed class LanVoiceTap : VcInputFilter
    {
        protected override void Filter(int index, ref float[] samples)
        {
            if (samples != null) VoiceEar.Feed(samples, samples.Length, VcConfig.SamplesPerSecond);
        }
    }

    internal sealed class LanVoiceGate : VcInputFilter
    {
        protected override void Filter(int index, ref float[] samples)
        {
            if (GameSettings.Data.radioMode != 0) return;
            float power = 0;
            foreach (float sample in samples) power += sample * sample;
            if (power < .00007f * samples.Length) samples = null;
        }
    }
}
