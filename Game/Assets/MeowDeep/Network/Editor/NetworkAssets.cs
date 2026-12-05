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
        const string Folder = "Assets/MeowDeep/Network/Resources/MeowDeep";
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
            string data = Path.Combine(Path.GetDirectoryName(executable), Path.GetFileNameWithoutExtension(executable) + "_Data");
            string notices = Path.Combine(data, "ThirdParty");
            Directory.CreateDirectory(notices);
            const string voice = "Assets/MetaVoiceChat/Runtime";
            File.Copy(Path.Combine(voice, "LICENSE"), Path.Combine(notices, "MetaVoiceChat-LICENSE.txt"), true);
            File.Copy(Path.Combine(voice, "Concentus.2.2.2/LICENSE"), Path.Combine(notices, "Concentus-LICENSE.txt"), true);
            PackageSpeech(data, notices);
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

        static void PackageSpeech(string data, string notices)
        {
            string speech = Path.Combine(data, "StreamingAssets", "Vosk");
            if (!Directory.Exists(speech)) return;

            // Unity copies StreamingAssets verbatim, including models from older local installations.
            foreach (var directory in Directory.GetDirectories(speech))
            {
                if (Path.GetFileName(directory).Equals(VoiceLexicon.Russian, System.StringComparison.OrdinalIgnoreCase))
                    continue;
                bool link = (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0;
                Directory.Delete(directory, !link);
            }
            string version = Path.Combine(speech, "VERSION.txt");
            if (File.Exists(version))
                File.WriteAllLines(version, System.Array.FindAll(File.ReadAllLines(version),
                    line => line.StartsWith("vosk-api ", System.StringComparison.Ordinal) ||
                        line.StartsWith(VoiceLexicon.Russian + " ", System.StringComparison.Ordinal)));
            string project = Directory.GetParent(Application.dataPath).Parent.FullName;
            string notice = Path.Combine(project, "Tools", "Dependencies", "Vosk-NOTICE.txt");
            string shippedNotice = Path.Combine(speech, "NOTICE.txt");
            if (File.Exists(notice)) File.Copy(notice, shippedNotice, true);
            if (File.Exists(shippedNotice)) File.Copy(shippedNotice, Path.Combine(notices, "Vosk-NOTICE.txt"), true);
        }
    }
}
