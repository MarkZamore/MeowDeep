using System.IO;
using FishNet.Managing;
using FishNet.Managing.Object;
using FishNet.Managing.Server;
using FishNet.Managing.Transporting;
using FishNet.Transporting.Tugboat;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MeowDeep
{
    public sealed class NetworkAssets : IPostprocessBuildWithReport
    {
        const string Folder = "Assets/KittenFall/Network/Resources/MeowDeep";
        [MenuItem("MeowDeep/Build network prefab")]
        public static void Build()
        {
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            string path = Folder + "/Spawnable.asset";
            var collection = AssetDatabase.LoadAssetAtPath<SinglePrefabObjects>(path);
            if (!collection)
            {
                collection = ScriptableObject.CreateInstance<SinglePrefabObjects>();
                AssetDatabase.CreateAsset(collection, path);
            }
            var obj = new GameObject("LanRadio");
            try
            {
                obj.SetActive(false);
                obj.AddComponent<NetworkManager>().SpawnablePrefabs = collection;
                obj.AddComponent<ServerManager>().SetStartOnHeadless(false);
                var transport = obj.AddComponent<Tugboat>();
                var settings = new SerializedObject(transport);
                settings.FindProperty("_enableIpv6").boolValue = false;
                settings.FindProperty("_maximumClients").intValue = 16;
                settings.ApplyModifiedPropertiesWithoutUndo();
                obj.AddComponent<TransportManager>().Transport = transport;
                PrefabUtility.SaveAsPrefabAsset(obj, Folder + "/LanRadio.prefab");
            }
            finally { Object.DestroyImmediate(obj); }
            AssetDatabase.SaveAssets();
        }

        public int callbackOrder => 10;
        public void OnPostprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.StandaloneWindows64) return;
            string executable=report.summary.outputPath;
            string root=Path.GetDirectoryName(executable);
            File.WriteAllText(Path.Combine(root, "steam_appid.txt"), "480\n");
            string notices=Path.Combine(root, Path.GetFileNameWithoutExtension(executable)+"_Data", "ThirdParty");
            Directory.CreateDirectory(notices);
            foreach (string name in new[]{"opus-COPYING","WebRTC-LICENSE.txt"})
                File.Copy(Path.Combine("Assets/Photon/PhotonVoice/PhotonVoiceLibs",name),Path.Combine(notices,name),true);
        }
    }
}
