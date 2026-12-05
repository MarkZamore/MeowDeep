using Fusion;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MeowDeep.Cloud.Editor
{
    public sealed class FusionPrefab : IPreprocessBuildWithReport
    {
        const string Path = "Assets/Photon/MeowDeepBridge/Resources/MeowDeep/FusionCheckpoint.prefab";

        [InitializeOnLoadMethod]
        static void Schedule() => EditorApplication.delayCall += Prepare;

        [MenuItem("MeowDeep/Prepare Fusion checkpoint prefab")]
        public static void Prepare()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            if (!existing || existing.GetComponent<FusionCheckpoint>()) return;
            using (var edit = new PrefabUtility.EditPrefabContentsScope(Path))
            {
                var prefab = edit.prefabContentsRoot;
                var net = prefab.AddComponent<NetworkObject>();
                net.ObjectInterest = NetworkObjectInterestModes.Explicit;
                prefab.AddComponent<FusionCheckpoint>();
            }
            AssetDatabase.ImportAsset(Path, ImportAssetOptions.ForceSynchronousImport);
        }

        public int callbackOrder => -100;
        public void OnPreprocessBuild(BuildReport report)
        {
            Prepare();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            if (!prefab || !prefab.GetComponent<FusionCheckpoint>() || !prefab.GetComponent<NetworkObject>())
                throw new BuildFailedException("Не удалось подготовить сетевой префаб FusionCheckpoint.");
        }
    }
}
