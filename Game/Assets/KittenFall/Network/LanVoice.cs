using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeowDeep
{
    internal sealed class LanVoice : IDisposable
    {
        const int Rate=16000;
        internal const int Block=320;
        readonly Dictionary<string,VoicePlayback> sources=new Dictionary<string,VoicePlayback>();
        readonly List<string> removed=new List<string>();
        readonly float[] samples=new float[Block];
        string device;
        AudioClip mic;
        int position;
        bool toggle;
        int previousMode=-1;
        double lastSent;
        public bool Talking => lastSent>0 && Time.realtimeSinceStartupAsDouble-lastSent<.18;

        public void Start()
        {
            try
            {
                if (Microphone.devices.Length==0) return;
                device=Microphone.devices[0];
                mic=Microphone.Start(device,true,1,Rate);
            }
            catch(Exception e) { Debug.LogWarning("MeowDeep microphone: "+e.Message); }
        }
        public void Tick()
        {
            var state=Expedition.I.State;
            removed.Clear();
            foreach(var entry in sources)
                if (!entry.Value || state.Find(entry.Key)==null) removed.Add(entry.Key);
            foreach(string id in removed) Forget(id);
            if (!mic) return;
            int now=Microphone.GetPosition(device);
            if (now<0) return;
            int available=(now-position+mic.samples)%mic.samples;
            if (available>Rate/4) { position=(now-Block+mic.samples)%mic.samples; available=Block; }
            int mode=GameSettings.Data.radioMode;
            if (mode!=previousMode) { previousMode=mode; toggle=false; }
            if (mode==1 && CrewControls.Pressed("radio") && !GameScreen.BlocksInput) toggle=!toggle;
            bool allowed=mode==0 || (mode==1 ? toggle : !GameScreen.BlocksInput && CrewControls.Held("radio"));
            while (available>=Block)
            {
                bool read=mic.GetData(samples,position);
                position=(position+Block)%mic.samples; available-=Block;
                if (!read || !allowed) continue;
                float sum=0;
                foreach(float sample in samples) sum+=sample*sample;
                if (mode==0 && sum/Block<.00007f) continue;
                var packet=new byte[Block];
                for (int i=0;i<Block;i++) packet[i]=Encode(samples[i]);
                RadioLink.MicrophoneFrame(packet);
                lastSent=Time.realtimeSinceStartupAsDouble;
            }
        }
        // G.711 mu-law, mono 16 kHz. One 20 ms frame fits a single Tugboat datagram.
        internal static byte Encode(float sample)
        {
            int pcm=Mathf.Clamp(Mathf.RoundToInt(sample*32767),-32635,32635);
            int sign=pcm<0?128:0;
            int biased=Math.Abs(pcm)+132;
            int exponent=7;
            for(int bit=0x4000;exponent>0 && (biased&bit)==0;bit>>=1) exponent--;
            return (byte)~(sign | (exponent<<4) | ((biased>>(exponent+3))&15));
        }
        internal static float Decode(byte value)
        {
            int bits=~value;
            int magnitude=(((bits & 15)*8+132)<<((bits>>4)&7))-132;
            return ((bits&128)!=0?-magnitude:magnitude)/32768f;
        }
        public void Receive(string id,byte[] bytes)
        {
            if (bytes==null || bytes.Length!=Block || id==null) return;
            var session=Expedition.I;
            var member=session.State.Find(id);
            var listener=session.State.Find(session.LocalId);
            if (member==null || listener==null || member==listener || (member.hp<=0)!=(listener.hp<=0)) return;
            if (!sources.TryGetValue(id,out var source) || !source)
            {
                var go=new GameObject("Рация "+member.name);
                UnityEngine.Object.DontDestroyOnLoad(go);
                source=go.AddComponent<VoicePlayback>();
                source.Init(id,Rate); sources[id]=source;
            }
            source.Push(bytes);
        }
        public void Forget(string id)
        {
            if (sources.TryGetValue(id,out var view) && view) UnityEngine.Object.Destroy(view.gameObject);
            sources.Remove(id);
        }
        public void Dispose()
        {
            if (mic)
            {
                Microphone.End(device); UnityEngine.Object.Destroy(mic); mic=null;
            }
            foreach(var speaker in sources.Values) if(speaker) UnityEngine.Object.Destroy(speaker.gameObject);
            sources.Clear();
        }
    }
    internal sealed class VoicePlayback : MonoBehaviour
    {
        readonly object gate=new object();
        readonly float[] ring=new float[8192];
        int read,write,count;
        bool primed;
        AudioClip clip;
        AudioSource source;
        string owner;
        public void Init(string id,int rate)
        {
            owner=id;
            source=gameObject.AddComponent<AudioSource>();
            source.playOnAwake=false; source.loop=true;
            source.minDistance=1.4f; source.maxDistance=20f;
            source.rolloffMode=AudioRolloffMode.Linear;
            source.dopplerLevel=0; source.outputAudioMixerGroup=Soundscape.VoiceGroup;
            gameObject.AddComponent<RadioTone>().Owner=id;
            clip=AudioClip.Create("LAN "+id,rate,1,rate,true,Fill);
            source.clip=clip; source.Play();
        }
        public void Push(byte[] bytes)
        {
            lock(gate)
            {
                foreach (byte b in bytes)
                {
                    if (count==ring.Length) { read=(read+1)%ring.Length; count--; }
                    ring[write]=LanVoice.Decode(b); write=(write+1)%ring.Length; count++;
                }
                if (count>=LanVoice.Block*3) primed=true;
            }
        }
        void Fill(float[] data)
        {
            lock(gate)
            {
                int n=primed?Math.Min(count,data.Length):0;
                for(int i=0;i<n;i++) { data[i]=ring[read]; read=(read+1)%ring.Length; }
                count-=n;
                Array.Clear(data,n,data.Length-n);
                if(count==0) primed=false;
            }
        }
        void LateUpdate()
        {
            if (!source || !Expedition.I) return;
            var s=Expedition.I;
            var m=s.State.Find(owner);
            var local=s.State.Find(s.LocalId);
            source.mute=m==null || local==null || (local.hp<=0)!=(m.hp<=0);
            if (source.mute)
            {
                lock(gate) { count=0; read=write; primed=false; }
                return;
            }
            var view=ActorStage.Body(m);
            transform.position=(view ? view.transform.position : m.position)+Vector3.up*.9f;
            source.spatialBlend=m.hp>0?1:0;
            source.volume=RadioLink.Volume(owner);
            if (!source.outputAudioMixerGroup) source.outputAudioMixerGroup=Soundscape.VoiceGroup;
        }
        void OnDestroy() { if(clip) Destroy(clip); }
    }

    // Read Unity scene state on the main thread. Process only the received voice stream.
    public sealed class RadioTone : MonoBehaviour
    {
        public string Owner;
        volatile bool mask;
        float blend,phase,increment;
        void Awake() { increment=2f*Mathf.PI*100f/Mathf.Max(1,AudioSettings.outputSampleRate); }
        void Update() { mask=Expedition.I && Expedition.I.State.Find(Owner)?.held==3; }
        void OnAudioFilterRead(float[] data,int channels)
        {
            float target=mask?1f:0f;
            for(int i=0;i<data.Length;i+=channels)
            {
                blend+=.002f*(target-blend);
                float modulation=1f+blend*.65f*(.70f*(float)Math.Sin(phase)-1f);
                phase+=increment; if(phase>=2f*(float)Math.PI) phase-=2f*(float)Math.PI;
                for(int ch=0;ch<channels;ch++)
                {
                    float sample=data[i+ch]*2.5f*modulation;
                    data[i+ch]=sample/(1f+.5f*Math.Abs(sample));
                    if(data[i+ch]>1f) data[i+ch]=1f;
                    if(data[i+ch]<-1f) data[i+ch]=-1f;
                }
            }
        }
    }
}
