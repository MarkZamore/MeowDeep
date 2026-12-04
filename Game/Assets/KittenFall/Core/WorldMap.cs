using System;
using UnityEngine;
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
        // A pit of the floor art or of a puzzle prefab: whatever falls in leaves the play area.
        public bool InPit(Vector3 point, bool includeSpaceAbove = false) =>
            InFloorPit(point, includeSpaceAbove) || PuzzlePit.At(point, includeSpaceAbove);

        // A cat that sinks here dies until the next floor. A puzzle pit that is not lethal only sends it back.
        public bool Deadly(Vector3 point) => InFloorPit(point, false) || PuzzlePit.At(point) is { Lethal: true };

        public bool HasPits => pits.Length > 0 || PuzzlePit.Any;

        bool InFloorPit(Vector3 point, bool includeSpaceAbove)
        {
            foreach (var pit in pits)
            {
                var bounds = pit.bounds;
                if ((includeSpaceAbove || point.y <= bounds.max.y) && point.x >= bounds.min.x && point.x <= bounds.max.x &&
                    point.z >= bounds.min.z && point.z <= bounds.max.z) return true;
            }
            return false;
        }
        public Vector3 handIn, exit, key, enemy, slots, color;
        [FormerlySerializedAs("cube")] public Vector3 shop;
        public float lobbySpawnYaw;
        public Transform lobbyDoor;
        private void OnEnable() => Current = this;
        private void OnDisable() { if (Current == this) Current = null; }
    }
}
