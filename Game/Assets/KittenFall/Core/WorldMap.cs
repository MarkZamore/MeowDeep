using System;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Serialization;

namespace MeowDeep
{
    public sealed class WorldMap : MonoBehaviour
    {
        public static WorldMap Current { get; private set; }
        public int floor;
        public Vector3[] spawns = Array.Empty<Vector3>(), parts = Array.Empty<Vector3>(),
            sockets = Array.Empty<Vector3>(), patrol = Array.Empty<Vector3>();
        public Vector3[] enemySpawns = Array.Empty<Vector3>(), chestSpots = Array.Empty<Vector3>(),
            guardPatrol = Array.Empty<Vector3>();
        public ExpeditionChest[] chests = Array.Empty<ExpeditionChest>();
        public Collider[] pits = Array.Empty<Collider>();
        Collider liftDeck;
        internal Collider LiftDeck
        {
            get
            {
                if (liftDeck || floor is < 1 or > 4) return liftDeck;
                var art = GetComponentInChildren<Meowdeep.LevelAssets.DungeonFloor>();
                if (!art) return null;
                foreach (var anchor in art.anchors)
                {
                    if (anchor.role != "elevator") continue;
                    foreach (Transform part in anchor.transform)
                        if (part.name.Contains("_floor_") && part.TryGetComponent(out liftDeck)) return liftDeck;
                }
                return null;
            }
        }

        internal bool StandingOnLift(CrewMember actor)
        {
            var deck = LiftDeck;
            if (!deck || !actor.CanAct || !actor.grounded) return false;
            var feet = actor.position;
            return deck.Raycast(new Ray(feet + Vector3.up * .12f, Vector3.down), out var contact, .25f) &&
                contact.normal.y >= .65f;
        }
        // A pit of the floor art or of a puzzle prefab: whatever falls in leaves the play area.
        public bool InPit(Vector3 point, bool includeSpaceAbove = false) =>
            InFloorPit(point, includeSpaceAbove) || PuzzlePit.At(point, includeSpaceAbove);

        // A cat that sinks here dies until the next floor. A puzzle pit that is not lethal only sends it back.
        public bool Deadly(Vector3 point) => InFloorPit(point, false) || PuzzlePit.At(point) is { Lethal: true };

        public bool HasPits => pits.Length > 0 || PuzzlePit.Any;

        // A loose prop has fallen into a pit once its lowest point touches a pit volume, or sinks PropPitSink below
        // where it rested over a pit of the floor, its walls included. A plank wedged on its edge between the walls of
        // a deep pit never reaches the volume at the bottom; one laid across the pit stays level with the banks.
        public bool Swallows(Vector3 lowest, float restY) =>
            InPit(lowest) || lowest.y < restY - PropPitSink && InFloorPit(lowest, true, PropPitWall);

        public const float PropPitSink = .45f;
        public const float PropPitWall = .25f;

        bool InFloorPit(Vector3 point, bool includeSpaceAbove, float margin = 0f)
        {
            foreach (var pit in pits)
            {
                var bounds = pit.bounds;
                if ((includeSpaceAbove || point.y <= bounds.max.y) && point.x >= bounds.min.x - margin && point.x <= bounds.max.x + margin &&
                    point.z >= bounds.min.z - margin && point.z <= bounds.max.z + margin) return true;
            }
            return false;
        }
        public Vector3 handIn, exit, key, enemy, slots, color;
        [FormerlySerializedAs("cube")] public Vector3 shop;
        public float lobbySpawnYaw;
        public Transform lobbyDoor;
        public FinalReceiver finalReceiver;

        internal float SpawnYaw(Vector3 feet)
        {
            if (gameObject.scene.name == "Lobby") return lobbySpawnYaw;
            if (floor is < 1 or > 5) return 90f;

            // Face the first leg of the walkable route, even when the exit is behind a wall.
            var route = new NavMeshPath();
            if (NavMesh.CalculatePath(feet, exit, NavMesh.AllAreas, route))
            {
                foreach (var corner in route.corners)
                {
                    var heading = ActorTuning.Horizontal(corner - feet);
                    if (heading.sqrMagnitude > .01f) return Quaternion.LookRotation(heading).eulerAngles.y;
                }
            }
            return 90f;
        }

        private void OnEnable()
        {
            Current = this;
            FloodWater.Prepare(this);
        }
        private void OnDisable() { if (Current == this) Current = null; }
    }
}
