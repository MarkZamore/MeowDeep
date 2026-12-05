using System;
using UnityEngine;

namespace MeowDeep
{
    // Listens to the chosen microphone for the setup screen and shows how loud it hears the player.
    // It records only while that screen is open; voice chat and voice commands open the microphone themselves.
    public sealed class MicrophoneCheck
    {
        const int Rate = 16000;
        AudioClip clip;
        string device;
        int readPosition;
        float retryAt, peakAt;
        float[] window = Array.Empty<float>();

        public float Level { get; private set; }      // 0..1 on the same scale as enemy hearing.
        public float Peak { get; private set; }       // The highest level of the last second and a half.
        public float HeardAt { get; private set; } = -100f;
        public bool Recording => clip;
        public string Device => device ?? "";

        public void Tick()
        {
            var connected = SoundDevices.Microphones;
            string wanted = SoundDevices.Microphone ?? (connected.Length > 0 ? connected[0] : null);
            if (clip && (wanted != device || !Microphone.IsRecording(device))) Stop();
            if (!clip && wanted != null && Time.unscaledTime >= retryAt) Begin(wanted);
            Read();
            if (Time.unscaledTime - peakAt > 1.5f) Peak = Mathf.MoveTowards(Peak, Level, Time.unscaledDeltaTime * .8f);
        }

        void Begin(string name)
        {
            device = name;
            Microphone.GetDeviceCaps(name, out int low, out int high);
            int rate = low == 0 && high == 0 ? Rate : Mathf.Clamp(Rate, low, high);
            try { clip = Microphone.Start(name, true, 1, rate); }
            catch (Exception error)
            {
                Debug.LogWarning("MeowDeep: microphone check could not start. " + error.Message);
                clip = null;
            }
            readPosition = 0;
            if (!clip) retryAt = Time.unscaledTime + 2f;
        }

        void Read()
        {
            if (!clip)
            {
                Level = Mathf.MoveTowards(Level, 0, Time.unscaledDeltaTime * 2f);
                return;
            }
            int position = Microphone.GetPosition(device);
            int frames = clip.samples;
            if (position < 0 || position >= frames) return;
            int available = (position - readPosition + frames) % frames;
            if (available == 0) return;
            int channels = Mathf.Max(1, clip.channels);
            if (window.Length != available * channels) window = new float[available * channels];
            clip.GetData(window, readPosition);
            readPosition = position;
            double power = 0;
            foreach (float sample in window) power += sample * sample;
            float loud = VoiceRules.Loudness(VoiceRules.Decibels((float)Math.Sqrt(power / window.Length)));
            // Rise at once and fall over about a third of a second, like the hearing of the enemies.
            Level = loud >= Level ? loud : Mathf.Max(loud, Level - available / (float)clip.frequency * 3f);
            if (Level >= Peak) { Peak = Level; peakAt = Time.unscaledTime; }
            if (Level >= VoiceRules.SpeechLoudness) HeardAt = Time.unscaledTime;
        }

        public void Stop()
        {
            if (clip)
            {
                if (Microphone.IsRecording(device)) Microphone.End(device);
                UnityEngine.Object.Destroy(clip);
            }
            clip = null;
            Level = Peak = 0f;
            retryAt = 0f;
        }
    }
}
