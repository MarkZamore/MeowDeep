using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using static MeowDeep.EditorTools.JamAssets;

namespace MeowDeep.EditorTools
{
    // Placeholder prefabs of the room puzzles: a pressure plate, a lever and a door that sinks into the floor.
    // They are created only when missing, so final art saved over them survives a full regeneration.
    // Put them into a room in the Unity Editor and give the parts of one puzzle the same group.
    public static class PuzzleAssets
    {
        internal const string PlatePrefab = "Assets/Environment/Props/PressurePlate.prefab";
        internal const string LeverPrefab = "Assets/Environment/Props/Lever.prefab";
        internal const string DoorPrefab = "Assets/Environment/Props/PuzzleDoor.prefab";
        const string OnLamp = "Viridian", OffLamp = "Ember";

        // A sample puzzle in the open east half of the lobby, beside the crates: three plates, a lever and a door
        // that needs two of the plates and the lever.
        const string SampleGroup = "Lobby";
        static readonly Vector3[] SamplePlates = { new Vector3(3.5f, 0, 0), new Vector3(4.6f, 0, 0), new Vector3(5.7f, 0, 0) };
        static readonly (Vector3 spot, float yaw) SampleLever = (new Vector3(5f, 0, 2.6f), 180f);
        static readonly (Vector3 spot, float yaw) SampleDoor = (new Vector3(6.5f, 0, -2.4f), 0f);

        [MenuItem("MeowDeep/Create missing puzzle prefabs")]
        public static void EnsurePrefabs()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PlatePrefab));
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(PlatePrefab)) BuildPlate();
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(LeverPrefab)) BuildLever();
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(DoorPrefab)) BuildDoor();
        }

        // Batch entry: create the prefabs and add the sample puzzle to the saved lobby once.
        public static void Install()
        {
            EnsurePrefabs();
            var scene = EditorSceneManager.OpenScene(JamProject.ScenePath("Lobby"), OpenSceneMode.Single);
            if (Object.FindObjectsByType<Mechanism>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length > 0)
                Debug.Log("MeowDeep puzzles: Lobby already has mechanisms.");
            else
            {
                Stock("Lobby");
                if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save Lobby");
            }
            AssetDatabase.SaveAssets();
        }

        // Adds the sample puzzle of a scene to the open scene. Blocked spots or spots without floor are skipped.
        internal static void Stock(string sceneName)
        {
            if (sceneName != "Lobby") return;
            Physics.SyncTransforms();
            var group = new GameObject("Puzzle sample").transform;
            int plates = 0;
            foreach (var spot in SamplePlates)
                if (Put(PlatePrefab, spot, 0f, new Vector3(.45f, .05f, .45f), group, out var plate))
                {
                    plate.name = "Pressure plate " + ++plates;
                    Configure(plate.GetComponent<Mechanism>(), null);
                }
            bool lever = Put(LeverPrefab, SampleLever.spot, SampleLever.yaw, new Vector3(.2f, .5f, .2f), group, out var leverPart);
            if (lever) Configure(leverPart.GetComponent<Mechanism>(), null);
            if (Put(DoorPrefab, SampleDoor.spot, SampleDoor.yaw, new Vector3(1f, 1.4f, .16f), group, out var door))
            {
                Configure(door.GetComponent<Mechanism>(), settings =>
                {
                    settings.FindProperty("platesNeeded").intValue = Mathf.Min(2, plates);
                    settings.FindProperty("leversNeeded").intValue = lever ? 1 : 0;
                });
                Sign(door.transform, $"ДВЕРЬ: {Mathf.Min(2, plates)} ПЛИТЫ ИЗ {plates}{(lever ? " + РЫЧАГ" : "")}");
            }
            if (group.childCount == 0) Object.DestroyImmediate(group.gameObject);
        }

        static bool Put(string prefab, Vector3 spot, float yaw, Vector3 half, Transform group, out GameObject placed)
        {
            placed = null;
            if (!Physics.Raycast(spot + Vector3.up * 2.5f, Vector3.down, out var floor, 5f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || floor.normal.y < .8f)
            {
                Debug.LogWarning($"MeowDeep puzzles: no floor under {spot}.");
                return false;
            }
            var turn = Quaternion.Euler(0, yaw, 0);
            if (Physics.CheckBox(floor.point + Vector3.up * (half.y + .02f), half, turn,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                Debug.LogWarning($"MeowDeep puzzles: {spot} is blocked for {Path.GetFileNameWithoutExtension(prefab)}.");
                return false;
            }
            placed = Place(prefab, floor.point, group);
            placed.transform.rotation = turn;
            Physics.SyncTransforms();
            Debug.Log($"MeowDeep puzzles: {placed.name} at {floor.point}.");
            return true;
        }

        static void Configure(Mechanism part, System.Action<SerializedObject> more)
        {
            var settings = new SerializedObject(part);
            settings.FindProperty("group").stringValue = SampleGroup;
            more?.Invoke(settings);
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Sign(Transform door, string text)
        {
            var sign = new GameObject("Sign");
            sign.transform.SetParent(door, false);
            sign.transform.localPosition = new Vector3(0, 3.05f, .16f);
            sign.transform.localRotation = Quaternion.Euler(0, 180, 0);
            var label = sign.AddComponent<TextMesh>();
            label.font = GameTypography.Font;
            sign.GetComponent<MeshRenderer>().sharedMaterial = label.font.material;
            label.text = text;
            label.fontSize = 80;
            label.characterSize = .045f;
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            label.color = new Color(.18f, .16f, .135f);
        }

        static void Lamps(Mechanism part, params Renderer[] lamps)
        {
            var settings = new SerializedObject(part);
            var list = settings.FindProperty("lamps");
            list.arraySize = lamps.Length;
            for (int i = 0; i < lamps.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = lamps[i];
            settings.FindProperty("onMaterial").objectReferenceValue = Mat(OnLamp);
            settings.FindProperty("offMaterial").objectReferenceValue = Mat(OffLamp);
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        // The collider on the root is the plate; the top with its lamp sinks when pressed.
        static void BuildPlate()
        {
            var root = new GameObject("Pressure plate");
            var pad = root.AddComponent<BoxCollider>();
            pad.size = new Vector3(.9f, .06f, .9f);
            pad.center = new Vector3(0, .03f, 0);
            var plate = root.AddComponent<PressurePlate>();
            Shape("Rim", PrimitiveType.Cube, root.transform, new Vector3(0, .02f, 0), new Vector3(.9f, .04f, .9f), "Brass", false);
            var top = new GameObject("Top").transform;
            top.SetParent(root.transform, false);
            Shape("Surface", PrimitiveType.Cube, top, new Vector3(0, .05f, 0), new Vector3(.8f, .02f, .8f), "Slate", false);
            var lamp = Shape("Indicator", PrimitiveType.Cube, top, new Vector3(0, .062f, 0), new Vector3(.28f, .006f, .28f), OffLamp, false);
            var settings = new SerializedObject(plate);
            settings.FindProperty("top").objectReferenceValue = top;
            settings.ApplyModifiedPropertiesWithoutUndo();
            Lamps(plate, lamp.GetComponent<Renderer>());
            SavePrefab(root, PlatePrefab);
        }

        // The handle leans back to -Z (off). Pulled over the top towards +Z it falls forward and the lever is on.
        static void BuildLever()
        {
            var root = new GameObject("Lever");
            var foot = root.AddComponent<BoxCollider>();
            foot.size = new Vector3(.34f, .14f, .26f);
            foot.center = new Vector3(0, .07f, 0);
            var lever = root.AddComponent<PuzzleLever>();
            Shape("Base", PrimitiveType.Cube, root.transform, new Vector3(0, .07f, 0), new Vector3(.34f, .14f, .26f), "Slate", false);
            var lamp = Shape("Indicator", PrimitiveType.Sphere, root.transform, new Vector3(0, .09f, .14f), Vector3.one * .07f, OffLamp, false);

            var handle = new GameObject("Handle");
            handle.transform.SetParent(root.transform, false);
            handle.transform.localPosition = new Vector3(0, .12f, 0);
            handle.transform.localRotation = Quaternion.Euler(-30f, 0, 0);
            var shaft = handle.AddComponent<CapsuleCollider>();
            shaft.direction = 1;
            shaft.radius = .04f;
            shaft.height = .78f;
            shaft.center = new Vector3(0, .39f, 0);
            var grip = handle.AddComponent<CapsuleCollider>();
            grip.direction = 0;
            grip.radius = .055f;
            grip.height = .4f;
            grip.center = new Vector3(0, .8f, 0);
            Shape("Shaft", PrimitiveType.Cylinder, handle.transform, new Vector3(0, .39f, 0), new Vector3(.07f, .39f, .07f), "Brass", false);
            var bar = Shape("Grip", PrimitiveType.Capsule, handle.transform, new Vector3(0, .8f, 0), new Vector3(.11f, .2f, .11f), "Leather", false);
            bar.transform.localRotation = Quaternion.Euler(0, 0, 90);
            var body = handle.AddComponent<Rigidbody>();
            body.angularDamping = 2f;
            body.linearDamping = .2f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            var prop = handle.AddComponent<PhysicsProp>();
            var propSettings = new SerializedObject(prop);
            propSettings.FindProperty("weight").floatValue = 3f;
            propSettings.ApplyModifiedPropertiesWithoutUndo();
            var hinge = handle.AddComponent<HingeJoint>();
            hinge.axis = Vector3.right;
            hinge.anchor = Vector3.zero;
            hinge.useLimits = true;
            // Limits count from the authored lean: the handle swings 60 degrees forward to its on end.
            hinge.limits = new JointLimits { min = 0f, max = 60f };

            var settings = new SerializedObject(lever);
            settings.FindProperty("handle").objectReferenceValue = handle.transform;
            settings.ApplyModifiedPropertiesWithoutUndo();
            Lamps(lever, lamp.GetComponent<Renderer>());
            SavePrefab(root, LeverPrefab);
        }

        // A frame with a leaf that sinks into the floor. The leaf keeps a kinematic body for smooth motion and
        // carves the navigation mesh while it is up.
        static void BuildDoor()
        {
            var root = new GameObject("Puzzle door");
            var door = root.AddComponent<PuzzleDoor>();
            Shape("Left post", PrimitiveType.Cube, root.transform, new Vector3(-.9f, 1.3f, 0), new Vector3(.2f, 2.6f, .3f), "Slate");
            Shape("Right post", PrimitiveType.Cube, root.transform, new Vector3(.9f, 1.3f, 0), new Vector3(.2f, 2.6f, .3f), "Slate");
            Shape("Lintel", PrimitiveType.Cube, root.transform, new Vector3(0, 2.72f, 0), new Vector3(2f, .24f, .3f), "Slate");
            var front = Shape("Indicator", PrimitiveType.Sphere, root.transform, new Vector3(0, 2.72f, .16f), Vector3.one * .13f, OffLamp, false);
            var back = Shape("Back indicator", PrimitiveType.Sphere, root.transform, new Vector3(0, 2.72f, -.16f), Vector3.one * .13f, OffLamp, false);
            var leaf = Shape("Leaf", PrimitiveType.Cube, root.transform, new Vector3(0, 1.3f, 0), new Vector3(1.6f, 2.6f, .12f), "Pine");
            var body = leaf.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            var obstacle = leaf.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.size = Vector3.one;
            obstacle.carving = true;
            var settings = new SerializedObject(door);
            settings.FindProperty("leaf").objectReferenceValue = leaf.transform;
            settings.ApplyModifiedPropertiesWithoutUndo();
            Lamps(door, front.GetComponent<Renderer>(), back.GetComponent<Renderer>());
            SavePrefab(root, DoorPrefab);
        }
    }
}
