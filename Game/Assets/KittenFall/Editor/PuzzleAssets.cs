using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using static MeowDeep.EditorTools.JamAssets;

namespace MeowDeep.EditorTools
{
    // Placeholder prefabs of the room puzzles: a pressure plate, a lever and a door that sinks into the floor,
    // and the four floor puzzles built from them (see PuzzleAssets.Floors.cs).
    // They are created only when missing, so final art saved over them survives a full regeneration.
    // Put them into a room in the Unity Editor and give the parts of one puzzle the same group.
    public static partial class PuzzleAssets
    {
        internal const string PlatePrefab = "Assets/Environment/Props/PressurePlate.prefab";
        internal const string LeverPrefab = "Assets/Environment/Props/Lever.prefab";
        internal const string DoorPrefab = "Assets/Environment/Props/PuzzleDoor.prefab";
        const string OnLamp = "Viridian", OffLamp = "Ember";

        [MenuItem("MeowDeep/Create missing puzzle prefabs")]
        public static void EnsurePrefabs()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PlatePrefab));
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(PlatePrefab)) BuildPlate();
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(LeverPrefab)) BuildLever();
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(DoorPrefab)) BuildDoor();
            EnsureFloorPuzzles();
        }

        public static void Install() => EnsurePrefabs();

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
