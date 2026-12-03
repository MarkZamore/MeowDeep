using UnityEditor;
using UnityEngine;
using static MeowDeep.EditorTools.JamAssets;

namespace MeowDeep.EditorTools
{
    // The placeholder model of the gate key. It is created only when missing, so a final model saved over
    // it survives a full regeneration. The key lies flat along its X axis, ring at -X and teeth at +X,
    // and fits the box that LootKinds gives the loose key.
    public static class KeyAssets
    {
        internal const string KeyPrefab = "Assets/Environment/Props/Resources/MeowDeep/GateKey.prefab";

        [MenuItem("MeowDeep/Create missing gate key prefab")]
        public static void EnsurePrefabs()
        {
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(KeyPrefab)) BuildKey();
        }

        static void BuildKey()
        {
            var root = new GameObject("Gate key");
            const float RingX = -.085f, RingRadius = .034f, Thick = .018f;
            for (int i = 0; i < 10; i++)
            {
                float turn = i * 36f;
                var spot = Quaternion.Euler(0, turn, 0) * Vector3.forward * RingRadius + Vector3.right * RingX;
                var piece = Shape("Ring", PrimitiveType.Cube, root.transform, spot, new Vector3(.023f, Thick, .013f), "Brass", false);
                piece.transform.localRotation = Quaternion.Euler(0, turn, 0);
            }
            var collar = Shape("Collar", PrimitiveType.Cylinder, root.transform, new Vector3(-.043f, 0, 0),
                new Vector3(.03f, .006f, .03f), "Brass", false);
            collar.transform.localRotation = Quaternion.Euler(0, 0, 90);
            Shape("Shaft", PrimitiveType.Cube, root.transform, new Vector3(.04f, 0, 0), new Vector3(.17f, .015f, .017f), "Brass", false);
            Shape("Tooth", PrimitiveType.Cube, root.transform, new Vector3(.107f, 0, -.022f), new Vector3(.02f, .015f, .03f), "Brass", false);
            Shape("Tooth", PrimitiveType.Cube, root.transform, new Vector3(.077f, 0, -.017f), new Vector3(.014f, .015f, .02f), "Brass", false);
            SavePrefab(root, KeyPrefab);
        }
    }
}
