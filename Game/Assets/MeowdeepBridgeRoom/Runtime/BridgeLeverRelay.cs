using UnityEngine;

namespace MeowDeep.PuzzleRooms
{
    /// <summary>Two independent control handles shift the same quarter-turn gearbox.</summary>
    public sealed class BridgeLeverRelay : Mechanism
    {
        [SerializeField] PuzzleLever[] levers;
        [SerializeField] PuzzleBridge bridge;
        [SerializeField] PhysicsProp[] crates;
        [SerializeField] PressurePlate[] plates;
        [SerializeField] Transform commandShaft;
        public PuzzleLever[] Levers => levers;
        public PuzzleBridge Bridge => bridge;
        public PhysicsProp[] Crates => crates;
        public PressurePlate[] Plates => plates;

        // A non-interactive cam drives the native bridge input. The native bridge remains responsible
        // for occupancy, once-started rotation, rigidbody motion and network replication.
        protected override bool Evaluate(WorldState state, float dt)
        {
            bool west = levers[0].Active != levers[1].Active;
            commandShaft.localRotation = Quaternion.Euler(west ? 30f : -30f, 0f, 0f);
            return west;
        }
    }
}
