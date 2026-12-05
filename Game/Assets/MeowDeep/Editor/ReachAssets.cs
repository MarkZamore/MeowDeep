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
            root.AddComponent<BoxCollider>().size = new Vector3(1.05f, 1f, 1.05f) * CrateSize;
            var body = root.AddComponent<Rigidbody>();
            body.angularDamping = 1.2f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            root.AddComponent<PhysicsProp>();
            // The watcher walks around resting crates.
            var obstacle = root.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.size = Vector3.one * CrateSize;
            obstacle.carving = true;
            obstacle.carveOnlyStationary = true;
            // Replace "Model" with the crate mesh; keep the collider on the root.
            Shape("Model", PrimitiveType.Cube, root.transform, Vector3.zero, Vector3.one * CrateSize, "Pine", false);
            Shape("Band", PrimitiveType.Cube, root.transform, Vector3.zero, new Vector3(CrateSize + .01f, .07f, CrateSize + .01f), "Brass", false);
            SavePrefab(root, CratePrefab);
        }
    }
}
