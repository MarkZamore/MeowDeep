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
        public bool InPit(Vector3 point, bool includeSpaceAbove = false)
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
