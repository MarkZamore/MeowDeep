using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using static MeowDeep.EditorTools.JamAssets;

namespace MeowDeep.EditorTools
{
    public static class JamProject
    {
        const string ProfilePath = Root + "/Windows x64.asset";
        static readonly string[] Scenes = { "Intro", "Menu", "Lobby", "Floor1", "Floor2", "Floor3", "Floor4", "Floor5", VoiceRoom.Scene };

        [MenuItem("MeowDeep/Rebuild authored scenes and prefabs")]
        public static void Generate()
        {
            if (!Application.isBatchMode && (!EditorUtility.DisplayDialog("MeowDeep", "Перестроить девять сцен и игровые префабы из исходников?", "Перестроить","Отмена")
                || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())) return;
            Directory.CreateDirectory(Root+"/Scenes");
            Directory.CreateDirectory(Root+"/Navigation");
            AssetDatabase.Refresh();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            JamAssets.Build();
            ReachAssets.EnsurePrefabs();
            PuzzleAssets.EnsurePrefabs();
            CarryAssets.EnsurePrefabs();
            if (!EditorApplication.ExecuteMenuItem("MeowDeep/Build network prefab"))
                throw new InvalidOperationException("Could not create the LAN network prefab.");
            for (int floor=1; floor<=5; floor++)
                ArtistFloors.BuildLayout(floor);
            foreach (var name in Scenes)
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                switch (name)
                {
                    case "Intro": CameraAt(new Vector3(0,1,-5),Vector3.up); break;
                    case "Menu": MenuStudio(); break;
                    case "Lobby": WorldAuthor.Lobby(); break;
                    case VoiceRoom.Scene: VoiceRoomAuthor.Build(); break;
                    default: WorldAuthor.Floor(name[5]-'0'); break;
                }
                if (!EditorSceneManager.SaveScene(scene,ScenePath(name)))
                    throw new IOException("Could not save " + name);
                if (name.StartsWith("Floor", StringComparison.Ordinal) && FloorCommands.AutoBakeVisibility(name[5] - '0'))
                    FloorCommands.BakeActiveVisibility();
            }
            Configure();
            EditorSceneManager.OpenScene(ScenePath("Intro"));
            AssetDatabase.SaveAssets();
            Debug.Log("Authored MeowDeep: " + string.Join(", ",Scenes));
        }

        internal static Camera CameraAt(Vector3 at, Vector3 focus)
        {
            var go = new GameObject("Camera",typeof(Camera),typeof(AudioListener));
            go.tag = "MainCamera";
            go.transform.position = at;
            go.transform.LookAt(focus);
            var cam = go.GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.22f,.24f,.24f);
            cam.nearClipPlane = .04f;
            return cam;
        }

        internal static Light Lamp(string name, LightType kind, Vector3 at, Color color, float power, float reach=12)
        {
            var go = new GameObject(name,typeof(Light));
            go.transform.position = at;
            var light = go.GetComponent<Light>();
            light.type = kind; light.color = color; light.intensity = power; light.range = reach;
            return light;
        }

        internal static void Daylight()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.67f,.70f,.72f);
            RenderSettings.ambientEquatorColor = new Color(.54f,.50f,.44f);
            RenderSettings.ambientGroundColor = new Color(.31f,.30f,.29f);
            var sun = Lamp("Softbox",LightType.Directional,new Vector3(2,6,-2),new Color(1f,.91f,.78f),1.65f);
            sun.transform.rotation = Quaternion.Euler(41,-31,0);
            sun.shadows = LightShadows.Soft;
            RenderSettings.sun = sun;
        }

        public static void RebuildMenu()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            MenuStudio();
            if (!EditorSceneManager.SaveScene(scene, ScenePath("Menu")))
                throw new IOException("Could not save Menu.");
        }

        static void MenuStudio()
        {
            var hall = WorldAuthor.GuildHall();
            var spawn = hall.Find("SpawnPoints/Spawn_Player_01");
            var camera = CameraAt(spawn.position + new Vector3(1.25f, 2.65f, -4.55f), spawn.position + Vector3.up);
            camera.fieldOfView = 55f;
            var shot = camera.gameObject.AddComponent<MenuArrival>();
            shot.spawn = spawn;

            GameObject Cat(int number, Vector3 feet, float size, float yaw)
            {
                var cat = Place(Cast + "/Cat.prefab", feet);
                cat.name = "MenuCat" + number;
                cat.transform.localScale = Vector3.one * size;
                cat.transform.rotation = Quaternion.Euler(0, yaw, 0);
                return cat;
            }
            shot.lead = Cat(1, spawn.position, ActorTuning.CatScale, spawn.eulerAngles.y + 7).transform;
            shot.left = Cat(2, spawn.position + new Vector3(-1.68f, 0, .12f), 1.68f, 165);
            // The right kitten stands on an existing cushion at the back of the hall.
            var cushion = hall.Find("Colliders/Cushion_01").GetComponent<BoxCollider>();
            var top = cushion.transform.TransformPoint(cushion.center + Vector3.up * (cushion.size.y * .5f));
            shot.right = Cat(3, top, 1.85f, 202);
            shot.portraitLight = Lamp("Guild portrait light", LightType.Spot,
                spawn.position + new Vector3(-.8f, 3.35f, -2.8f), new Color(1, .91f, .80f), 18f, 11f);
            shot.portraitLight.transform.LookAt(spawn.position + new Vector3(.1f, .85f, .7f));
            shot.portraitLight.spotAngle = 100;
            shot.portraitLight.innerSpotAngle = 72;
            shot.Frame(camera, 16f / 9f);
        }

        internal static string ScenePath(string name) => Root+"/Scenes/"+name+".unity";

        static void Configure()
        {
            PlayerSettings.productName = GameIdentity.Name;
            PlayerSettings.companyName = "MeowDeep";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone,"com.markzamore.meowdeep");
            PlayerSettings.runInBackground = true;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            var icon = Asset<Texture2D>("Assets/MeowArt/Interface/MeowDeepIcon.png");
            foreach(var target in new[]{NamedBuildTarget.Unknown,NamedBuildTarget.Standalone})
            {
                var sizes = PlayerSettings.GetIconSizes(target,IconKind.Application);
                if (sizes.Length>0) PlayerSettings.SetIcons(target,Enumerable.Repeat(icon,sizes.Length).ToArray(),IconKind.Application);
            }
            PlayerSettings.defaultCursor = Asset<Texture2D>("Assets/MeowArt/Interface/Cursor.png");
            PlayerSettings.cursorHotspot = new Vector2(2,2);
            ApplySceneList();
        }

        // Lists the authored scenes in the build settings and in the Windows profile.
        internal static void ApplySceneList()
        {
            var scenes = Scenes.Select(n=>new EditorBuildSettingsScene(ScenePath(n),true)).ToArray();
            EditorBuildSettings.scenes = scenes;
            var profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(ProfilePath);
            if (!profile)
            {
                var factory = typeof(BuildProfile).GetMethod("CreateInstance",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static,
                    null,new[]{typeof(BuildTarget),typeof(StandaloneBuildSubtarget)},null);
                if (factory == null) throw new MissingMethodException("BuildProfile.CreateInstance - check the project Editor version.");
                profile = (BuildProfile)factory.Invoke(null,new object[]{BuildTarget.StandaloneWindows64,StandaloneBuildSubtarget.Player});
                AssetDatabase.CreateAsset(profile,ProfilePath);
            }
            profile.overrideGlobalScenes = true;
            profile.scenes = scenes;
            EditorUtility.SetDirty(profile);
            BuildProfile.SetActiveBuildProfile(profile);
        }

        public static void BuildWindows()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args,"-meowOutput");
            string output = index>=0 && index+1<args.Length ? args[index+1] :
                Path.Combine(Directory.GetParent(Application.dataPath).Parent.FullName,"Build","Win64","MeowDeep.exe");
            if (PlayerSettings.productName != GameIdentity.Name) throw new BuildFailedException("Unexpected product name.");
            int tagIndex = Array.IndexOf(args, "-meowPrereleaseTag");
            string tag = null;
            if (tagIndex >= 0)
            {
                if (tagIndex + 1 >= args.Length || !GameIdentity.IsPrereleaseTag(args[tagIndex + 1]))
                    throw new BuildFailedException("Expected -meowPrereleaseTag prerelease-N.");
                tag = args[tagIndex + 1];
            }

            output = Path.GetFullPath(output);
            string directory = Path.GetDirectoryName(output);
            string data = Path.Combine(directory, Path.GetFileNameWithoutExtension(output) + "_Data");
            string stamp = Path.Combine(data, "MeowDeepVersion.txt");
            Directory.CreateDirectory(directory);
            if (File.Exists(stamp)) File.Delete(stamp);

            var profile = Asset<BuildProfile>(ProfilePath);
            string previousVersion = PlayerSettings.bundleVersion;
            try
            {
                if (tag != null) PlayerSettings.bundleVersion = tag;
                var report = BuildPipeline.BuildPlayer(new BuildPlayerWithProfileOptions {
                    buildProfile = profile, locationPathName = output, options = BuildOptions.StrictMode });
                if (report.summary.result != BuildResult.Succeeded)
                    throw new BuildFailedException(report.summary.result.ToString());
                if (tag != null)
                {
                    using var hash = SHA256.Create();
                    using var settings = File.OpenRead(Path.Combine(data, "globalgamemanagers"));
                    string digest = BitConverter.ToString(hash.ComputeHash(settings)).Replace("-", "").ToLowerInvariant();
                    File.WriteAllLines(stamp, new[] { tag, digest });
                }
                Debug.Log($"MeowDeep built: {report.summary.totalSize} bytes in {report.summary.totalTime}");
            }
            finally
            {
                if (tag != null) PlayerSettings.bundleVersion = previousVersion;
            }
        }
    }
}
