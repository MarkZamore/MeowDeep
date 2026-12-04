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
        Quaternion swingNudge = Quaternion.identity;
        Bounds doorway;
        float fraction, reach;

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
            swingNudge = Quaternion.SlerpUnclamped(Quaternion.identity, delta, .05f);
            // The leaf sweeps a circle round its hinge as far as its farthest corner.
            var hinge = motion.transform.position;
            foreach (float x in new[] { doorway.min.x, doorway.max.x })
                foreach (float z in new[] { doorway.min.z, doorway.max.z })
                    reach = Mathf.Max(reach, ActorTuning.Horizontal(new Vector3(x, 0, z) - hinge).magnitude);
        }

        bool Touches(Vector3 feet, float radius) =>
            doorway.SqrDistance(feet + Vector3.up * .5f) < radius * radius;

        void OnEnable() => VoiceTargets.Add(this);
        void OnDisable() => VoiceTargets.Remove(this);

        // A cat, an enemy or a loose body stands in the doorway, so the leaf cannot close.
        // A paw reaching through the doorway does not count: it is the paw that closes the leaf.
        bool Occupied(WorldState state)
        {
            foreach (var actor in state.crew)
                if (actor.hp > 0 && Touches(actor.position, .45f)) return true;
            foreach (var enemy in state.watchers)
                if (enemy.deployed && Touches(enemy.position, .65f)) return true;
            foreach (var collider in Physics.OverlapBox(doorway.center, doorway.extents, Quaternion.identity,
                Physics.AllLayers, QueryTriggerInteraction.Ignore))
                if (collider.attachedRigidbody && !collider.transform.IsChildOf(transform) && !ReachArms.IsArm(collider))
                    return true;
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

        // Where the leaf is heading: 0 closed, 1 open to its forward side, -1 open to the other side.
        int Swing(WorldState state)
        {
            if (gate) return state.gateOpen ? 1 : 0;
            int bit = 1 << index;
            return (state.openDoors & bit) == 0 ? 0 : (state.reversedDoors & bit) == 0 ? 1 : -1;
        }

        // From closed a shove opens the leaf to the side it pushes towards; from an open side it closes the leaf.
        // A shove further open does nothing. `along` is the shove along the way the leaf opens to its forward side.
        public static int NextSwing(int current, float along)
        {
            if (Mathf.Abs(along) < 1e-5f) return current;
            return Mathf.Clamp(current + (along > 0f ? 1 : -1), -1, 1);
        }

        // The way a point on the leaf moves as the leaf turns towards its forward side, at the leaf's current pose.
        public Vector3 SwingAt(Vector3 point)
        {
            var arm = point - motion.transform.position;
            return swingNudge * arm - arm;
        }

        // A cat's paw shoves the leaf at `point` along `direction`, pushing it away or pulling it closer. The leaf turns
        // one step that way. It waits while the leaf still swings, does not close on anything in the doorway and does
        // not open into a cat that stands where it would swing.
        public bool Shove(WorldState state, Vector3 point, Vector3 direction)
        {
            if (gate || state == null) return false;
            int current = Swing(state);
            if (fraction != current) return false;
            int next = NextSwing(current, Vector3.Dot(ActorTuning.Horizontal(direction), SwingAt(point)));
            if (next == current) return false;
            int bit = 1 << index;
            if (next == 0)
            {
                if (Occupied(state)) return false;
                state.openDoors &= ~bit;
                return true;
            }
            foreach (var actor in state.crew)
                if (actor.hp > 0 && InSwing(actor.position, next)) return false;
            state.openDoors |= bit;
            if (next < 0) state.reversedDoors |= bit;
            else state.reversedDoors &= ~bit;
            return true;
        }

        // Opening to a side sweeps the leaf through a quarter circle round its hinge on that side of the doorway.
        bool InSwing(Vector3 feet, int side)
        {
            float radius = ActorTuning.CapsuleRadius;
            var flat = ActorTuning.Horizontal(feet - motion.transform.position);
            if (flat.sqrMagnitude > (reach + radius) * (reach + radius)) return false;
            return Vector3.Dot(ActorTuning.Horizontal(feet - closedCentre), forwardSwing) * side > -radius;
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
            float target = Swing(state);
            if (fraction == target) return;
            fraction = Mathf.MoveTowards(fraction, target, Time.deltaTime * 3);
            motion.SetOpenFraction(Mathf.Abs(fraction));
            if (fraction < 0) motion.transform.localRotation = Quaternion.SlerpUnclamped(
                motion.closedLocalRotation, motion.openLocalRotation, fraction);
        }
    }
}
