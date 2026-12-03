using System;
using System.Diagnostics;
using System.Threading;
using MeowDeep.Acceptance;
using Photon.Voice;
using Photon.Voice.Unity;
using UnityEngine;

namespace MeowDeep.Cloud.Acceptance
{
    // Compiled only alongside the temporary multi-Player acceptance driver.
    public sealed class FusionAcceptanceAudio : MonoBehaviour
    {
        RemoteVoiceLink stream;
        volatile float rms;
        long sampled;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            LanAcceptanceDriver.SelectCloudMicrophone = device =>
            {
                var recorder = FindFirstObjectByType<Recorder>();
                if (!recorder) throw new InvalidOperationException("Photon Recorder is not active");
                recorder.MicrophoneDevice = new DeviceInfo(device);
            };
            LanAcceptanceDriver.CloudLevel = tone =>
            {
                var speaker = tone.GetComponent<Speaker>();
                if (!speaker || speaker.RemoteVoice == null) return 0;
                var meter = tone.GetComponent<FusionAcceptanceAudio>();
                if (!meter) meter = tone.gameObject.AddComponent<FusionAcceptanceAudio>();
                meter.Bind(speaker.RemoteVoice);
                var age = Stopwatch.GetTimestamp() - Interlocked.Read(ref meter.sampled);
                return age < Stopwatch.Frequency / 2 ? meter.rms : 0;
            };
        }

        void Bind(RemoteVoiceLink incoming)
        {
            if (ReferenceEquals(stream, incoming)) return;
            if (stream != null) stream.FloatFrameDecoded -= Decoded;
            stream = incoming;
            if (stream != null) stream.FloatFrameDecoded += Decoded;
        }

        void Decoded(FrameOut<float> frame)
        {
            var samples = frame.Buf;
            float sum = 0;
            if (samples == null || samples.Length == 0) return;
            foreach (float sample in samples) sum += sample * sample;
            rms = (float)Math.Sqrt(sum / samples.Length);
            Interlocked.Exchange(ref sampled, Stopwatch.GetTimestamp());
        }

        void OnDestroy() => Bind(null);
    }
}
