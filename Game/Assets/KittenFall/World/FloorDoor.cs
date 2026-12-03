using Meowdeep.LevelAssets;
using UnityEngine;

namespace MeowDeep
{
    public sealed class FloorDoor : MonoBehaviour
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

        public void Use(WorldState state, Vector3 from)
        {
            int bit = 1 << index;
            if ((state.openDoors & bit) != 0)
            {
                foreach (var actor in state.crew)
                    if (actor.hp > 0 && Touches(actor.position, .45f)) return;
                foreach (var enemy in state.watchers)
                    if (enemy.deployed && Touches(enemy.position, .65f)) return;
                foreach (var collider in Physics.OverlapBox(doorway.center, doorway.extents, Quaternion.identity,
                    Physics.AllLayers, QueryTriggerInteraction.Ignore))
                    if (collider.attachedRigidbody && !collider.transform.IsChildOf(transform)) return;
                state.openDoors &= ~bit;
                return;
            }
            if (Vector3.Dot(from - closedCentre, forwardSwing) > 0) state.reversedDoors |= bit;
            else state.reversedDoors &= ~bit;
            state.openDoors |= bit;
        }

        public void Push(Vector3 from)
        {
            var game = Expedition.I;
            if (!gate && game && game.IsHost && RadioLink.CanAdvance && !game.State.transitioning &&
                (game.State.openDoors & (1 << index)) == 0) Use(game.State, from);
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
