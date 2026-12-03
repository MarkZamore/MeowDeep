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
            string executable = report.summary.outputPath;
            string notices = Path.Combine(Path.GetDirectoryName(executable),
                Path.GetFileNameWithoutExtension(executable) + "_Data", "ThirdParty");
            Directory.CreateDirectory(notices);
            const string voice = "Assets/MetaVoiceChat/Runtime";
            File.Copy(Path.Combine(voice, "LICENSE"), Path.Combine(notices, "MetaVoiceChat-LICENSE.txt"), true);
            File.Copy(Path.Combine(voice, "Concentus.2.2.2/LICENSE"), Path.Combine(notices, "Concentus-LICENSE.txt"), true);
            // Speech recognition: Vosk, its MinGW runtime and the models (Tools/Dependencies/InstallVosk.py).
            const string speech = "Assets/StreamingAssets/Vosk/NOTICE.txt";
            if (File.Exists(speech)) File.Copy(speech, Path.Combine(notices, "Vosk-NOTICE.txt"), true);
            const string photon = "Assets/Photon";
            if (!Directory.Exists(photon)) return;
            foreach (string name in new[] { "libnanosockets_LICENSE.txt", "opus-COPYING", "WebRTC-LICENSE.txt" })
            {
                foreach (string path in Directory.EnumerateFiles(photon, name, SearchOption.AllDirectories))
                {
                    File.Copy(path, Path.Combine(notices, name), true);
                    break;
                }
            }
        }
    }
}
