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
        public Vector3 handIn, exit, key, enemy, slots, color;
        [FormerlySerializedAs("cube")] public Vector3 shop;
        // Lobby: where the test cube lies on the floor. The host drops it onto the floor below this point.
        public Vector3 testCube;
        private void OnEnable() => Current = this;
        private void OnDisable() { if (Current == this) Current = null; }
    }
}
