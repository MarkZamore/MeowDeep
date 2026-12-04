using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using static MeowDeep.EditorTools.JamAssets;

namespace MeowDeep.EditorTools
{
    // Restore missing resources used by the reach mechanic.
    public static class ReachAssets
    {
        internal const string ArmsPrefab = Cast + "/ReachArms.prefab";
        internal const string CratePrefab = "Assets/Environment/Props/Crate.prefab";
        const float CrateSize = .6f;
        const float CrateHeight = .34f;

        [MenuItem("MeowDeep/Create missing paw and crate prefabs")]
        public static void EnsurePrefabs()
        {
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(ArmsPrefab)) CatAssets.Build();
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(CratePrefab)) BuildCrate();
        }

        public static void Install() => EnsurePrefabs();

        static void BuildCrate()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CratePrefab));
            var root = new GameObject("Crate");
            var size = new Vector3(CrateSize, CrateHeight, CrateSize);
            var centre = Vector3.up * ((CrateHeight - CrateSize) * .5f);
            var box = root.AddComponent<BoxCollider>();
            box.size = size;
            box.center = centre;
            var body = root.AddComponent<Rigidbody>();
            body.angularDamping = 1.2f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            root.AddComponent<PhysicsProp>();
            // The watcher walks around resting crates.
            var obstacle = root.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.size = size;
            obstacle.center = centre;
            obstacle.carving = true;
            obstacle.carveOnlyStationary = true;
            // Replace "Model" with the crate mesh; keep the collider on the root.
            Shape("Model", PrimitiveType.Cube, root.transform, centre, size, "Pine", false);
            Shape("Band", PrimitiveType.Cube, root.transform, centre, new Vector3(CrateSize + .01f, .07f, CrateSize + .01f), "Brass", false);
            SavePrefab(root, CratePrefab);
        }
    }
}
