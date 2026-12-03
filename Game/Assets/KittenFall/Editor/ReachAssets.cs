using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using static MeowDeep.EditorTools.JamAssets;

namespace MeowDeep.EditorTools
{
    // Placeholder prefabs for the stretching paws and the physics crate. They are created only when missing,
    // so final art saved over them survives a full regeneration.
    public static class ReachAssets
    {
        internal const string ArmsPrefab = Cast + "/ReachArms.prefab";
        internal const string CratePrefab = "Assets/Environment/Props/Crate.prefab";
        const float CrateSize = .6f;

        // Crates on the open floor of the lobby and the lab: light, a pair of paws, and only for dragging.
        static readonly (Vector3 spot, float weight, float scale)[] LobbyCrates =
        {
            (new Vector3(-2.6f, 0, 1.4f), 6f, 1f), (new Vector3(-1.8f, 0, 1.4f), 6f, 1f), (new Vector3(-1f, 0, 1.4f), 6f, 1f),
            (new Vector3(-2.2f, 0, 2.5f), 16f, 1f), (new Vector3(.6f, 0, 1.7f), 40f, 1.3f)
        };
        static readonly (Vector3 spot, float weight, float scale)[] LabCrates =
        {
            (new Vector3(-11.2f, 0, 3.4f), 6f, 1f), (new Vector3(-10.4f, 0, 3.4f), 6f, 1f), (new Vector3(-9.6f, 0, 3.4f), 6f, 1f),
            (new Vector3(-8.6f, 0, 3.6f), 16f, 1f), (new Vector3(-7f, 0, 3.6f), 40f, 1.3f),
            // Alternatives in the spawn hall if a wall stands in front of the spawn rows.
            (new Vector3(-6.8f, 0, -1.2f), 6f, 1f), (new Vector3(-6.8f, 0, 1.2f), 16f, 1f)
        };

        [MenuItem("MeowDeep/Create missing paw and crate prefabs")]
        public static void EnsurePrefabs()
        {
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(ArmsPrefab)) BuildArms();
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(CratePrefab)) BuildCrate();
        }

        // Batch entry: create the prefabs and stock the saved lobby and lab once.
        public static void Install()
        {
            EnsurePrefabs();
            foreach (var name in new[] { "Lobby", "Lab" })
            {
                var scene = EditorSceneManager.OpenScene(JamProject.ScenePath(name), OpenSceneMode.Single);
                if (Object.FindObjectsByType<PhysicsProp>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length > 0)
                {
                    Debug.Log($"MeowDeep crates: {name} already has props.");
                    continue;
                }
                Stock(name);
                if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save " + name);
            }
            AssetDatabase.SaveAssets();
        }

        // Adds the crates of a scene to the open scene. Spots that are blocked or without floor are skipped.
        internal static void Stock(string sceneName)
        {
            var spots = sceneName == "Lab" ? LabCrates : sceneName == "Lobby" ? LobbyCrates : null;
            if (spots == null) return;
            Physics.SyncTransforms();
            var group = new GameObject("Physics props").transform;
            int placed = 0, wanted = sceneName == "Lab" ? 5 : spots.Length;
            foreach (var (spot, weight, scale) in spots)
            {
                if (placed >= wanted) break;
                float half = CrateSize * scale * .5f;
                if (!Physics.Raycast(spot + Vector3.up * 2.5f, Vector3.down, out var floor, 5f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || floor.normal.y < .8f)
                {
                    Debug.LogWarning($"MeowDeep crates: no floor under {spot} in {sceneName}.");
                    continue;
                }
                var center = floor.point + Vector3.up * (half + .01f);
                if (Physics.CheckBox(center, Vector3.one * (half * .96f), Quaternion.identity,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    Debug.LogWarning($"MeowDeep crates: {spot} is blocked in {sceneName}.");
                    continue;
                }
                var crate = Place(CratePrefab, center, group);
                crate.name = weight >= 30 ? "Crate (heavy)" : weight >= 12 ? "Crate (two paws)" : "Crate";
                crate.transform.localScale = Vector3.one * scale;
                var settings = new SerializedObject(crate.GetComponent<PhysicsProp>());
                settings.FindProperty("weight").floatValue = weight;
                settings.ApplyModifiedPropertiesWithoutUndo();
                Physics.SyncTransforms();
                placed++;
                Debug.Log($"MeowDeep crates: {crate.name} {weight} kg at {center} in {sceneName}.");
            }
            if (placed == 0) Object.DestroyImmediate(group.gameObject);
        }

        static void BuildArms()
        {
            var root = new GameObject("ReachArms");
            var arms = root.AddComponent<ReachArms>();
            var settings = new SerializedObject(arms);
            settings.FindProperty("left").objectReferenceValue = Arm(root.transform, "Left paw");
            settings.FindProperty("right").objectReferenceValue = Arm(root.transform, "Right paw");
            settings.ApplyModifiedPropertiesWithoutUndo();
            SavePrefab(root, ArmsPrefab);
        }

        // The sleeve's tube spans 0..1 along +Z so that scaling the sleeve stretches it from the shoulder.
        static ReachArmView Arm(Transform parent, string name)
        {
            var arm = new GameObject(name);
            arm.transform.SetParent(parent, false);
            var view = arm.AddComponent<ReachArmView>();
            var sleeve = new GameObject("Sleeve").transform;
            sleeve.SetParent(arm.transform, false);
            var tube = Shape("Tube", PrimitiveType.Cylinder, sleeve, new Vector3(0, 0, .5f), new Vector3(.075f, .5f, .075f), "Fur", false);
            tube.transform.localRotation = Quaternion.Euler(90, 0, 0);
            var paw = Shape("Paw", PrimitiveType.Sphere, arm.transform, Vector3.forward, new Vector3(.13f, .11f, .15f), "Cream", false);
            var settings = new SerializedObject(view);
            settings.FindProperty("sleeve").objectReferenceValue = sleeve;
            settings.FindProperty("paw").objectReferenceValue = paw.transform;
            settings.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        static void BuildCrate()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CratePrefab));
            var root = new GameObject("Crate");
            root.AddComponent<BoxCollider>().size = Vector3.one * CrateSize;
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
