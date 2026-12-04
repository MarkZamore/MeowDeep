using System.Collections.Generic;
using UnityEngine;

namespace MeowDeep
{
    // Spoken commands and microphone loudness. Every player recognizes their own speech; the host
    // decides what a command opens and lets enemies hear loud speech, like any other noise.
    public sealed partial class Expedition
    {
        int queuedVoice;
        readonly Dictionary<string, float> voiceHeardAt = new Dictionary<string, float>();
        static readonly RaycastHit[] voiceHits = new RaycastHit[24];

        // The solo test room for speech: a door, a gate, a lamp and a blind guard that only hears.
        public void EnterVoiceRoom()
        {
            RadioLink.Stop();
            StartHost(RadioLink.InstallationId, GameSettings.Data.playerName, true);
            MoveTo(VoiceRoom.Scene);
        }

        // Sent with the next input. A newer command replaces one the host has not received yet.
        public bool QueueVoiceCommand(VoiceCommand command)
        {
            var actor = State.Find(LocalId);
            if (!active || waitingForMap || State.transitioning || command == VoiceCommand.None || actor == null || !actor.CanAct) return false;
            queuedVoice = (int)command;
            return true;
        }

        void VoiceNoise(CrewMember actor, float loudness)
        {
            float radius = VoiceRules.NoiseRadius(loudness);
            if (radius <= 0) return;
            float now = Time.time;
            if (voiceHeardAt.TryGetValue(actor.id, out float next) && now < next) return;
            voiceHeardAt[actor.id] = now + VoiceRules.NoiseInterval;
            CrewMotion.Noise(actor.position, radius);
        }

        void ObeyVoice(CrewMember actor, VoiceCommand command)
        {
            if (!IsHost || !RadioLink.CanAdvance || State.transitioning || !actor.CanAct) return;
            if (VoiceLexicon.IsRitual(command))
            {
                HearRitual(actor, command);
                return;
            }
            var target = VoiceTarget(actor, command);
            if (target == null) return;
            target.Obey(State, command, actor);
            BroadcastSoon();
        }

        // The nearest door, gate or switch the cat faces that accepts the command and is in plain sight.
        internal IVoiceTarget VoiceTarget(CrewMember actor, VoiceCommand command)
        {
            Vector3 eyes = CrewMotion.Eyes(actor), look = CrewMotion.Look(actor) * Vector3.forward;
            IVoiceTarget best = null;
            float bestScore = float.PositiveInfinity;
            foreach (var target in VoiceTargets.Active)
            {
                var body = target as Component;
                if (!body || body.gameObject.scene.name != State.scene || !target.Accepts(State, command)) continue;
                float score = VoiceRules.Score(eyes, look, target.VoicePoint);
                if (score >= bestScore || !InSight(actor, eyes, target.VoicePoint, body.transform)) continue;
                best = target;
                bestScore = score;
            }
            return best;
        }

        static bool InSight(CrewMember actor, Vector3 eyes, Vector3 point, Transform target)
        {
            Vector3 offset = point - eyes;
            float distance = offset.magnitude;
            if (distance < .05f) return true;
            int count = Physics.RaycastNonAlloc(eyes, offset / distance, voiceHits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = voiceHits[i].collider;
                // Loose props do not hide a target; a door leaf, which moves as a kinematic body, does.
                if (hit.transform.IsChildOf(target) || CrewMotion.IsActor(hit, actor.id) ||
                    hit.attachedRigidbody && !hit.attachedRigidbody.isKinematic) continue;
                if (voiceHits[i].distance < distance - .15f) return false;
            }
            return true;
        }
    }
}
