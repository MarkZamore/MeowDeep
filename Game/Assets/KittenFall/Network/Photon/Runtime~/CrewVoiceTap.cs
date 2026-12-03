using Photon.Voice;
using Photon.Voice.Unity;
using UnityEngine;

namespace MeowDeep.Cloud
{
    // Passes the Photon microphone to voice commands and enemy hearing. Photon Voice processes frames
    // only while the radio transmits, which is exactly when the microphone is on.
    [RequireComponent(typeof(Recorder))]
    public sealed class CrewVoiceTap : MonoBehaviour, IProcessor<float>
    {
        int rate, channels = 1;
        float[] mono = new float[0];

        // Sent by Recorder when it creates the local voice.
        void PhotonVoiceCreated(PhotonVoiceCreatedParams created)
        {
            if (!(created.Voice is LocalVoiceFramed<float> voice)) return;
            rate = created.AudioDesc.SamplingRate;
            channels = Mathf.Max(1, created.AudioDesc.Channels);
            voice.AddPreProcessor(this);
        }

        public float[] Process(float[] buffer)
        {
            if (buffer == null || rate <= 0) return buffer;
            if (channels == 1)
            {
                VoiceEar.Feed(buffer, buffer.Length, rate);
                return buffer;
            }
            int frames = buffer.Length / channels;
            if (mono.Length != frames) mono = new float[frames];
            for (int i = 0; i < frames; i++)
            {
                float sum = 0;
                for (int c = 0; c < channels; c++) sum += buffer[i * channels + c];
                mono[i] = sum / channels;
            }
            VoiceEar.Feed(mono, frames, rate);
            return buffer;
        }

        public void Dispose() { }
    }
}
