using System.Collections.Generic;
using UnityEngine;

namespace MeowDeep
{
    internal sealed class WorldAcoustics : MonoBehaviour
    {
        const float ClearCutoff = 22000f;
        static readonly RaycastHit[] hits = new RaycastHit[24];
        static int? geometry;
        sealed class Emitter
        {
            public AudioSource source;
            public float gain, appliedGain;
        }

        readonly List<Emitter> emitters = new List<Emitter>(1);
        AudioLowPassFilter lowPass;
        float clearCutoff, nextProbe, obstruction;

        internal static bool BinauralAvailable => AudioSettings.speakerMode == AudioSpeakerMode.Stereo &&
            !string.IsNullOrEmpty(AudioSettings.GetSpatializerPluginName());

        internal static void SetBinaural(AudioSource output, bool positional)
        {
            bool spatialize = positional && !GameSettings.Data.disableBinaural && BinauralAvailable;
            if (output.spatialize != spatialize) output.spatialize = spatialize;
        }

        internal bool Contains(AudioSource source)
        {
            foreach (var emitter in emitters)
                if (emitter.source == source) return true;
            return false;
        }

        internal void Bind(AudioSource source, float gain)
        {
            if (!lowPass)
            {
                if (!TryGetComponent(out lowPass))
                {
                    lowPass = gameObject.AddComponent<AudioLowPassFilter>();
                    lowPass.lowpassResonanceQ = 1f;
                    lowPass.cutoffFrequency = ClearCutoff;
                }
                clearCutoff = Mathf.Min(ClearCutoff, lowPass.cutoffFrequency);
            }
            source.spatializePostEffects = true;
            emitters.Add(new Emitter { source = source, gain = gain, appliedGain = source.volume });
            Probe(SpeakerRoute.Listener);
            nextProbe = Time.unscaledTime + .12f;
            Apply(1f);
        }

        void LateUpdate()
        {
            bool playing = false;
            foreach (var emitter in emitters)
                playing |= emitter.source && emitter.source.isPlaying;
            if (!playing) return;
            float now = Time.unscaledTime;
            if (now >= nextProbe)
            {
                Probe(SpeakerRoute.Listener);
                nextProbe = now + .12f;
            }
            Apply(1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));
        }

        void Apply(float blend)
        {
            foreach (var emitter in emitters)
            {
                var source = emitter.source;
                if (!source) continue;
                if (!Mathf.Approximately(source.volume, emitter.appliedGain)) emitter.gain = source.volume;
                float target = emitter.gain * (1f - .65f * obstruction);
                source.volume = emitter.appliedGain = Mathf.Lerp(source.volume, target, blend);
            }
            float cutoff = Mathf.Lerp(clearCutoff, Mathf.Min(clearCutoff, 1250f), obstruction);
            lowPass.cutoffFrequency = Mathf.Lerp(lowPass.cutoffFrequency, cutoff, blend);
        }

        void Probe(AudioListener listener)
        {
            float range = 0f;
            foreach (var emitter in emitters)
            {
                if (!emitter.source) continue;
                SetBinaural(emitter.source, true);
                range = Mathf.Max(range, emitter.source.maxDistance);
            }
            obstruction = 0f;
            if (!listener) return;
            Vector3 origin = listener.transform.position;
            Vector3 target = transform.position;
            if ((target - origin).sqrMagnitude >= range * range) return;
            obstruction = Barrier(origin, target);
            if (obstruction <= 0f) return;
            Vector3 side = listener.transform.right * .16f;
            obstruction = (obstruction * 2f + Barrier(origin + side, target) + Barrier(origin - side, target)) * .25f;
        }

        float Barrier(Vector3 origin, Vector3 target)
        {
            Vector3 delta = target - origin;
            float distance = delta.magnitude;
            if (distance < .5f) return 0f;
            int mask = geometry ??= Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Crew", "UI");
            int count = Physics.RaycastNonAlloc(origin, delta / distance, hits, distance - .16f,
                mask, QueryTriggerInteraction.Ignore);
            float barrier = 0f;
            for (int i = 0; i < count; i++)
            {
                var collider = hits[i].collider;
                if (!collider || collider is CharacterController || collider.transform.IsChildOf(transform)) continue;
                var door = collider.GetComponentInParent<FloorDoor>();
                if (door && door.leaf == collider)
                {
                    if (!door.Broken) barrier = Mathf.Max(barrier, door.gate ? .4f : .82f);
                    continue;
                }
                if (collider.attachedRigidbody && !collider.GetComponentInParent<PuzzleDoor>()) continue;
                return 1f;
            }
            return barrier;
        }
    }
}
