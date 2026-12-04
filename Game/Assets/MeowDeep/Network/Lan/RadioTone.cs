using System;
using UnityEngine;

namespace MeowDeep
{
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
