using System.IO;
using UnityEditor;
using UnityEngine;

namespace MeowDeep.EditorTools
{
    public static class CarryAssets
    {
        const string Sources = "Assets/MeowdeepCarry/Prefabs";
        const string Resources = "Assets/Environment/Props/Resources/MeowDeep";

        internal static void EnsurePrefabs() => Build(false);

        [MenuItem("MeowDeep/Rebuild carry item prefabs")]
        public static void Rebuild() => Build(true);

        static void Build(bool replace)
        {
            Save(LootKinds.GateKey, "Key", replace);
            Save(LootKinds.Lantern, "Lantern", replace);
            Save(LootKinds.Potion, "Potion", replace);
            Save(LootKinds.Club, "Club", replace);
        }

        static void Save(string kind, string sourceName, bool replace)
        {
            var item = LootKinds.Find(kind);
            var path = $"{Resources}/{item.visual}.prefab";
            if (!replace && AssetDatabase.LoadAssetAtPath<GameObject>(path)) return;

            // Keep the Resources root at unit scale. Chests and paws apply their own size and rotation.
            var root = new GameObject(Path.GetFileNameWithoutExtension(path));
            try
            {
                var source = JamAssets.Asset<GameObject>($"{Sources}/{sourceName}.prefab");
                var visual = new GameObject("Visual").transform;
                visual.SetParent(root.transform, false);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(source, visual);

                // The ordinary gate key lies flat with its ring at -X and its teeth at +X.
                bool key = kind == LootKinds.GateKey;
                if (key) model.transform.localRotation = Quaternion.Euler(90f, 0f, 0f) * Quaternion.Euler(0f, 0f, 90f);

                var mesh = model.GetComponentInChildren<MeshRenderer>();
                var bounds = mesh.bounds;
                var size = item.size;
                visual.localScale = key
                    ? new Vector3(size.x / bounds.size.x, size.y / bounds.size.y, size.z / bounds.size.z)
                    : Vector3.one * Mathf.Min(size.x / bounds.size.x, size.y / bounds.size.y, size.z / bounds.size.z);
                visual.localPosition = -Vector3.Scale(bounds.center, visual.localScale);
                Debug.Log($"{root.name}: {mesh.bounds.size:F4}, pivot {mesh.bounds.center:F4}");

                if (!PrefabUtility.SaveAsPrefabAsset(root, path)) throw new IOException("Could not save " + path);
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
