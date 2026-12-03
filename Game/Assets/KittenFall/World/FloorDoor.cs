using Meowdeep.LevelAssets;
using UnityEngine;

namespace MeowDeep
{
    public sealed class FloorDoor : MonoBehaviour, IVoiceTarget
    {
        public LocationMotion motion;
        public Collider leaf;
        public bool gate;
        public int index;
        Vector3 closedCentre, forwardSwing;
        Bounds doorway;
        float fraction;

        void Awake()
        {
            doorway = leaf.bounds;
            closedCentre = doorway.center;
            Vector3 arm = closedCentre - motion.transform.position;
            Quaternion delta = motion.openLocalRotation * Quaternion.Inverse(motion.closedLocalRotation);
            if (motion.transform.parent)
            {
                Quaternion frame = motion.transform.parent.rotation;
                delta = frame * delta * Quaternion.Inverse(frame);
            }
            forwardSwing = Vector3.ProjectOnPlane(delta * arm - arm, arm).normalized;
        }

        bool Touches(Vector3 feet, float radius) =>
            doorway.SqrDistance(feet + Vector3.up * .5f) < radius * radius;

        void OnEnable() => VoiceTargets.Add(this);
        void OnDisable() => VoiceTargets.Remove(this);

        // A cat, an enemy or a loose body stands in the doorway, so the leaf cannot close.
        bool Occupied(WorldState state)
        {
            foreach (var actor in state.crew)
                if (actor.hp > 0 && Touches(actor.position, .45f)) return true;
            foreach (var enemy in state.watchers)
                if (enemy.deployed && Touches(enemy.position, .65f)) return true;
            foreach (var collider in Physics.OverlapBox(doorway.center, doorway.extents, Quaternion.identity,
                Physics.AllLayers, QueryTriggerInteraction.Ignore))
                if (collider.attachedRigidbody && !collider.transform.IsChildOf(transform)) return true;
            return false;
        }

        public Vector3 VoicePoint => doorway.center;

        // Doors answer "открой" and "закрой". The gate also rises and lowers, but on a floor only once both keys are in it.
        public bool Accepts(WorldState state, VoiceCommand command)
        {
            if (gate)
            {
                bool unlocked = state.phase != "Dungeon" || KeyRules.Unlocked(state);
                if (command is VoiceCommand.Open or VoiceCommand.Raise) return !state.gateOpen && unlocked;
                return command is VoiceCommand.Close or VoiceCommand.Lower && state.gateOpen && !Occupied(state);
            }
            bool open = (state.openDoors & (1 << index)) != 0;
            return command == VoiceCommand.Open && !open || command == VoiceCommand.Close && open && !Occupied(state);
        }

        public void Obey(WorldState state, VoiceCommand command, CrewMember speaker)
        {
            if (!Accepts(state, command)) return;
            if (gate) state.gateOpen = command is VoiceCommand.Open or VoiceCommand.Raise;
            else Use(state, speaker.position);
        }

        public void Use(WorldState state, Vector3 from)
        {
            int bit = 1 << index;
            if ((state.openDoors & bit) != 0)
            {
                if (!Occupied(state)) state.openDoors &= ~bit;
                return;
            }
            OpenAwayFrom(state, from, bit);
        }

        void OpenAwayFrom(WorldState state, Vector3 from, int bit)
        {
            if (Vector3.Dot(from - closedCentre, forwardSwing) > 0) state.reversedDoors |= bit;
            else state.reversedDoors &= ~bit;
            state.openDoors |= bit;
        }

        public bool Push(Vector3 from)
        {
            var game = Expedition.I;
            if (gate || !game || !game.IsHost || !RadioLink.CanAdvance || game.State.transitioning) return false;
            var state = game.State;
            int bit = 1 << index;
            if ((state.openDoors & bit) == 0)
            {
                OpenAwayFrom(state, from, bit);
                return true;
            }
            float target = (state.reversedDoors & bit) == 0 ? 1f : -1f;
            // Wait until the leaf reaches its destination before accepting another push.
            if (fraction != target) return false;
            state.reversedDoors ^= bit;
            return true;
        }

        void Update()
        {
            var game = Expedition.I;
            if (!game || game.State.scene != gameObject.scene.name) return;
            var state = game.State;
            int bit = 1 << index;
            if (!gate && game.IsHost && RadioLink.CanAdvance && !state.transitioning && (state.openDoors & bit) == 0)
                foreach (var enemy in state.watchers)
                {
                    if (!enemy.deployed || enemy.disguised) continue;
                    foreach (var rat in enemy.ratPositions)
                        if (Touches(rat, .38f)) { Use(state, rat); break; }
                    if ((state.openDoors & bit) != 0) break;
                }
            float target = gate ? (state.gateOpen ? 1 : 0) : (state.openDoors & bit) == 0 ? 0 :
                (state.reversedDoors & bit) == 0 ? 1 : -1;
            if (fraction == target) return;
            fraction = Mathf.MoveTowards(fraction, target, Time.deltaTime * 3);
            motion.SetOpenFraction(Mathf.Abs(fraction));
            if (fraction < 0) motion.transform.localRotation = Quaternion.SlerpUnclamped(
                motion.closedLocalRotation, motion.openLocalRotation, fraction);
        }
    }
}
