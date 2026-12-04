using UnityEngine;

namespace MeowDeep
{
    [DefaultExecutionOrder(250)]
    internal sealed class RoomReverb : MonoBehaviour
    {
        const float ProbeInterval = .3f, BlendInterval = .05f, ProbeDistance = 14f;
        static readonly Vector3[] axes = { Vector3.right, Vector3.forward,
            new Vector3(.707107f, 0f, .707107f), new Vector3(.707107f, 0f, -.707107f) };
        readonly RaycastHit[] hits = new RaycastHit[24];
        AudioReverbZone zone;
        AudioListener listener;
        Vector3 lastSample, zonePosition;
        Vector2 target, current;
        float nextProbe, lastBlend;
        bool active, sampled;

        void Awake()
        {
            zone = gameObject.AddComponent<AudioReverbZone>();
            zone.enabled = false;
            zone.minDistance = 1f;
            zone.maxDistance = 2f;
            zone.reverbPreset = AudioReverbPreset.User;
            zone.HFReference = 4500f;
            zone.LFReference = 250f;
            zone.roomLF = 0;
            zone.diffusion = 85f;
            zone.density = 90f;
        }

        internal void SetScene(bool indoor)
        {
            active = indoor;
            sampled = false;
            listener = null;
            zone.enabled = false;
        }

        void LateUpdate()
        {
            if (!active) return;
            var ear = SpeakerRoute.Listener;
            if (!ear)
            {
                zone.enabled = false;
                listener = null;
                return;
            }

            float now = Time.unscaledTime;
            Vector3 position = ear.transform.position;
            if (!sampled || (position - zonePosition).sqrMagnitude >= .2f * .2f)
                zone.transform.position = zonePosition = position;
            if (!sampled || ear != listener)
            {
                current = target = Sample(position);
                Apply(current);
                zone.enabled = true;
                listener = ear;
                lastBlend = now;
                sampled = true;
            }
            else if (now >= nextProbe && (position - lastSample).sqrMagnitude >= .45f * .45f)
                target = Sample(position);

            if (current == target || now - lastBlend < BlendInterval) return;
            // Continue the same reverb tail while moving its parameters toward the next room.
            current = Vector2.MoveTowards(current, target, 1.7f * Mathf.Min(.1f, now - lastBlend));
            lastBlend = now;
            Apply(current);
        }

        Vector2 Sample(Vector3 position)
        {
            lastSample = position;
            nextProbe = Time.unscaledTime + ProbeInterval;
            float shortest = 2f * ProbeDistance, longest = 0f;
            foreach (var axis in axes)
            {
                float span = Distance(position, axis) + Distance(position, -axis);
                shortest = Mathf.Min(shortest, span);
                longest = Mathf.Max(longest, span);
            }
            float height = Distance(position, Vector3.up);
            float size = .8f * Mathf.InverseLerp(3f, 16f, shortest) + .2f * Mathf.InverseLerp(1.25f, 7f, height);
            float corridor = (1f - Mathf.InverseLerp(3f, 7f, shortest)) *
                Mathf.InverseLerp(1.6f, 3.8f, longest / Mathf.Max(1f, shortest));
            return new Vector2(size, corridor);
        }

        float Distance(Vector3 position, Vector3 direction)
        {
            int count = Physics.RaycastNonAlloc(position, direction, hits, ProbeDistance,
                WorldAcoustics.GeometryMask, QueryTriggerInteraction.Ignore);
            float nearest = ProbeDistance;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                // Doors and movable props change the direct path without changing the room's dimensions.
                if (hit.distance >= nearest || !hit.collider || hit.collider is CharacterController ||
                    hit.collider.attachedRigidbody || hit.collider.GetComponentInParent<FloorDoor>() ||
                    hit.collider.GetComponentInParent<PuzzleDoor>()) continue;
                nearest = hit.distance;
            }
            return nearest;
        }

        void Apply(Vector2 profile)
        {
            float size = profile.x, corridor = profile.y;
            zone.room = Mathf.RoundToInt(Mathf.Lerp(-1700f, -900f, size));
            zone.roomHF = Mathf.RoundToInt(Mathf.Lerp(-1500f, -650f, size));
            zone.decayTime = Mathf.Lerp(.38f, 2.25f, size) + .64f * corridor;
            zone.decayHFRatio = Mathf.Lerp(.56f, .78f, size);
            zone.reflections = Mathf.RoundToInt(Mathf.Lerp(-950f, -1450f, size) + 650f * corridor);
            zone.reflectionsDelay = Mathf.Lerp(.007f, .036f, size) + .016f * corridor;
            zone.reverb = Mathf.RoundToInt(Mathf.Lerp(-850f, -160f, size));
            zone.reverbDelay = Mathf.Lerp(.012f, .044f, size);
        }
    }
}
