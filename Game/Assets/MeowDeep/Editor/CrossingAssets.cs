using System;
using System.Linq;
using Meowdeep.LevelAssets;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace MeowDeep.EditorTools
{
    // Ways over the obstacles of floors 2-5 and the pits of stakes of floors 1-4. Every big crate of the art stands
    // at its natural proportions with a small step crate beside it: a cat jumps onto the step, then onto the crate
    // and over the wall it serves. On floor 3 both lie apart in the room in front of the upper passage, so the cats
    // drag them under it first, and none stand behind it, so the way back leads over the pit. Each floor with a pit
    // that a plank can span gets one plank lying beside it: a beam that one paw only drags and both paws of a cat
    // carry level (PhysicsProp.Beam, ReachArms.Haul).
    // Tools/Art/plank.py makes the plank model and its wood texture.
    public static class CrossingAssets
    {
        internal const string PlankModel = "Assets/MeowArt/Models/Plank.fbx";
        const string PlankBase = "Assets/MeowArt/Models/PlankWood_Base.png";
        const string PlankNormal = "Assets/MeowArt/Models/PlankWood_Normal.png";
        const string PlankMaterial = "Assets/MeowArt/Materials/PlankWood.mat";
        const string Props = "Assets/Environment/Props";
        public const string StepCrate = "Step crate";
        public const string PitPlank = "Pit plank";

        // The art crate is 1.3 m tall: no jump reaches its top. At this scale it stands 1.12 m tall, the step crate
        // half of that, so every rise from the floor to the step, the crate and the 1.55-1.67 m walls behind the
        // crates stays within ActorTuning.ClimbHeight. One paw drags the big crate, two lift it.
        internal const float CrateScale = .8625f;
        internal const float StepScale = .43f;
        internal const float CrateWeight = 20f;
        internal const float StepWeight = 6f;
        const float StepGap = .2f;

        // Plank lengths, as named in Plank.fbx, and their weights: a little more than one paw lifts, well short of two,
        // so both paws carry them easily.
        internal static readonly (float length, float weight)[] Planks = { (3.2f, 19.5f), (5.2f, 21f), (6f, 22f), (6.8f, 23f) };

        internal static string PlankName(float length) => "Plank" + Mathf.RoundToInt(length * 10);
        internal static string PlankPrefab(float length) => $"{Props}/{PlankName(length)}.prefab";

        // Floor 3: the art crate stood behind the upper passage of room 04. It moves into room 04, in front of the
        // passage, far from it by the east wall, and its step crate lies by the room's entrance, turned a little.
        // Neither stands under the passage: the cats drag both there before they climb.
        static readonly (string crate, Vector3 position, Vector3 step, float stepYaw)[] Moves =
            { ("F03_carry_crate_0286", new Vector3(1.2f, 0, 6.6f), new Vector3(1.45f, 0, -1.4f), 25f) };

        // Per floor: the plank on the floor beside the pit it spans, on the side the party reaches first. On floor 3
        // it lies behind the upper passage, for the way back. The Barracks pit is 11 m across and has none.
        static readonly (int floor, Vector3 position, float yaw, float length)[] PlankSpots =
        {
            (1, new Vector3(10.32f, .015f, -37.8f), 0f, 3.2f),  // West of the 2.2 m pit, clear of the stone trim.
            (2, new Vector3(3f, .01f, 12.1f), 90f, 6.8f),       // East of the 5.7 m chasm across the corridor.
            (3, new Vector3(-20.3f, .01f, -15.3f), 90f, 6f),    // West of the 4.2 m pit in the exhaust gallery.
            (4, new Vector3(8.05f, .226f, 17.1f), 90f, 5.2f),   // Fully supported by the walkway east of the 4 m north pit.
        };

        // Batch and menu: put the step crates and planks into the saved layouts again and rebuild floors 1-5.
        [MenuItem("MeowDeep/Place step crates and pit planks")]
        public static void PlaceCrossings()
        {
            BuildPlanks();
            for (int floor = 1; floor <= 5; floor++)
            {
                string path = $"Assets/Rooms/Floor{floor}/Layout.prefab";
                var layout = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    PlaceInLayout(layout.transform, layout.GetComponentInChildren<DungeonFloor>(true).transform, floor);
                    PrefabUtility.SaveAsPrefabAsset(layout, path);
                }
                finally { PrefabUtility.UnloadPrefabContents(layout); }
            }
            FloorCommands.RebuildFromLayouts();
        }

        // Sizes the big crates of the art, moves the floor 3 crate, and adds a step crate beside each and the
        // floor's plank. Run again, it replaces what it placed before.
        internal static void PlaceInLayout(Transform layout, Transform art, int floor)
        {
            EnsurePlanks();
            foreach (var old in layout.Cast<Transform>().Where(child => child.name == StepCrate || child.name == PitPlank).ToArray())
                Object.DestroyImmediate(old.gameObject);
            var crates = art.GetComponent<DungeonFloor>().anchors.Where(a => a.role == "carry_crate")
                .OrderBy(a => a.id, StringComparer.Ordinal);
            foreach (var anchor in crates)
            {
                var crate = anchor.transform;
                var move = Moves.FirstOrDefault(m => m.crate == anchor.id);
                if (move.crate != null) crate.position = move.position;
                crate.localScale = Vector3.one * CrateScale;
                var prop = anchor.GetComponent<PhysicsProp>();
                if (!prop) prop = anchor.gameObject.AddComponent<PhysicsProp>();
                prop.Body.isKinematic = false;
                prop.Weight = CrateWeight;
                foreach (var component in new Component[] { crate, prop, prop.Body })
                    if (PrefabUtility.IsPartOfPrefabInstance(component)) PrefabUtility.RecordPrefabInstancePropertyModifications(component);
                var step = AddStep(layout, anchor.gameObject, Vector3.left);
                if (move.crate != null)
                    step.transform.SetPositionAndRotation(move.step, Quaternion.Euler(0, move.stepYaw, 0) * crate.rotation);
            }
            foreach (var (_, position, yaw, length) in PlankSpots.Where(spot => spot.floor == floor))
            {
                var plank = JamAssets.Place(PlankPrefab(length), position, layout);
                plank.name = PitPlank;
                plank.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            }
        }

        // A smaller copy of the floor's own crate, so it wears the same wood.
        static GameObject AddStep(Transform layout, GameObject crate, Vector3 side)
        {
            var box = crate.GetComponent<BoxCollider>();
            var turn = crate.transform.rotation;
            var across = new Vector3(Mathf.Abs(side.x), Mathf.Abs(side.y), Mathf.Abs(side.z));
            // Half the width of a crate at that scale, measured along the side.
            float Half(float scale) => Vector3.Dot(Extents(box.size * (scale * .5f), turn), across);
            var step = new GameObject(StepCrate);
            step.transform.SetParent(layout, false);
            var crateCentre = crate.transform.position + turn * (box.center * CrateScale);
            var stepCentre = crateCentre + side * (Half(CrateScale) + StepGap + Half(StepScale));
            var position = stepCentre - turn * (box.center * StepScale);
            position.y = crate.transform.position.y;
            step.transform.SetPositionAndRotation(position, turn);
            step.transform.localScale = Vector3.one * StepScale;
            Copy<MeshFilter>(crate, step);
            Copy<MeshRenderer>(crate, step);
            Copy<BoxCollider>(crate, step);
            Copy<NavMeshObstacle>(crate, step);
            Copy<NavMeshModifier>(crate, step);
            var body = Copy<Rigidbody>(crate, step);
            body.isKinematic = false;
            step.AddComponent<PhysicsProp>().Weight = StepWeight;
            return step;
        }

        static Vector3 Extents(Vector3 half, Quaternion turn)
        {
            Vector3 x = turn * new Vector3(half.x, 0, 0), y = turn * new Vector3(0, half.y, 0), z = turn * new Vector3(0, 0, half.z);
            return new Vector3(Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x), Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y),
                Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z));
        }

        static T Copy<T>(GameObject from, GameObject to) where T : Component
        {
            var source = from.GetComponent<T>();
            if (!source) return null;
            var copy = to.GetComponent<T>();
            if (!copy) copy = to.AddComponent<T>();
            EditorUtility.CopySerialized(source, copy);
            return copy;
        }

        internal static void EnsurePlanks()
        {
            if (Planks.Any(plank => !AssetDatabase.LoadAssetAtPath<GameObject>(PlankPrefab(plank.length)))) BuildPlanks();
        }

        // Batch and menu: the plank prefabs from Plank.fbx, with the wood material from its baked textures.
        [MenuItem("MeowDeep/Rebuild plank prefabs")]
        public static void BuildPlanks()
        {
            var wood = WoodMaterial();
            var model = JamAssets.Asset<GameObject>(PlankModel);
            foreach (var (length, weight) in Planks)
            {
                var source = model.GetComponentsInChildren<MeshFilter>().Single(mesh => mesh.name == PlankName(length));
                var root = new GameObject(PlankName(length));
                var visual = new GameObject("Model", typeof(MeshFilter), typeof(MeshRenderer));
                visual.transform.SetParent(root.transform, false);
                visual.transform.localPosition = source.transform.position;
                visual.transform.localRotation = source.transform.rotation;
                visual.transform.localScale = source.transform.lossyScale;
                visual.GetComponent<MeshFilter>().sharedMesh = source.sharedMesh;
                visual.GetComponent<MeshRenderer>().sharedMaterials = source.GetComponent<MeshRenderer>().sharedMaterials
                    .Select(material => Pick(material, wood)).ToArray();
                var bounds = Bounds(source.sharedMesh.bounds, Matrix4x4.TRS(visual.transform.localPosition,
                    visual.transform.localRotation, visual.transform.localScale));
                if (Mathf.Abs(bounds.size.z - length) > .05f || bounds.min.y < -.01f)
                    throw new InvalidOperationException($"{PlankModel}: {root.name} should lie along +Z from the floor up, not {bounds}");
                var box = root.AddComponent<BoxCollider>();
                box.center = bounds.center;
                box.size = bounds.size;
                var body = root.AddComponent<Rigidbody>();
                body.angularDamping = .6f;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                var prop = root.AddComponent<PhysicsProp>();
                prop.Weight = weight;
                prop.Beam = true;
                JamAssets.SavePrefab(root, PlankPrefab(length));
            }
        }

        static Material Pick(Material imported, Material wood)
        {
            string name = imported ? imported.name : "";
            if (name.StartsWith("PlankWood", StringComparison.Ordinal)) return wood;
            if (name.StartsWith("Ink", StringComparison.Ordinal)) return JamAssets.Mat("Ink");
            if (name.StartsWith("Rivet", StringComparison.Ordinal)) return JamAssets.Mat("Rivet");
            throw new InvalidOperationException($"{PlankModel}: unexpected material {name}");
        }

        static Bounds Bounds(Bounds local, Matrix4x4 matrix)
        {
            var result = new Bounds(matrix.MultiplyPoint3x4(local.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                result.Encapsulate(matrix.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            return result;
        }

        // The palette wood of the crates with the baked board texture and its normal map.
        static Material WoodMaterial()
        {
            Texture(PlankBase, false);
            Texture(PlankNormal, true);
            var material = AssetDatabase.LoadAssetAtPath<Material>(PlankMaterial);
            if (!material)
            {
                material = new Material(JamAssets.Mat("Pine")) { name = "PlankWood" };
                AssetDatabase.CreateAsset(material, PlankMaterial);
            }
            var colour = JamAssets.Asset<Texture2D>(PlankBase);
            material.SetTexture("_BaseMap", colour);
            material.SetTexture("_MainTex", colour);
            material.SetTexture("_BumpMap", JamAssets.Asset<Texture2D>(PlankNormal));
            material.SetFloat("_BumpScale", 1f);
            material.SetColor("_BaseColor", Color.white);
            material.SetColor("_Color", Color.white);
            material.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        static void Texture(string path, bool normal)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer) throw new System.IO.FileNotFoundException(path);
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (importer.textureType == type && importer.wrapMode == TextureWrapMode.Repeat && importer.anisoLevel == 4) return;
            importer.textureType = type;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.anisoLevel = 4;
            importer.maxTextureSize = 2048;
            importer.SaveAndReimport();
        }
    }
}
