
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Meowdeep.LevelAssets;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using Object = UnityEngine.Object;

namespace MeowDeep.EditorTools
{
    // An isolated set preserves the playable floor and gives the trailer and the in-game cut the same frames.
    public static class RatKingFootage
    {
        const string Set = "Assets/MeowDeep/Scenes/Floor5RatKing.unity";
        const string Timeline = "Assets/MeowDeep/Scenes/Floor5RatKing.playable";
        const string Film = "Assets/MeowArt/Resources/MeowCinema/RatKing.mp4";
        const string Source = "Assets/MeowDeep/Scenes/Floor5.unity";
        const string King = "Assets/MeowdeepEnemies/Resources/EnemyArt/Enemy_king_rat.prefab";
        const string Model = "Assets/MeowdeepEnemies/king_rat/king_rat.fbx";
        const int Width = 1920, Height = 1080, Rate = 30;
        static string Checks => Path.GetFullPath("../Build/Checks/RatKing-v2");

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibrary(string path);
        [DllImport("kernel32", CharSet = CharSet.Ansi, ExactSpelling = true, SetLastError = true)]
        static extern IntPtr GetProcAddress(IntPtr module, string symbol);
        [DllImport("kernel32", SetLastError = true)]
        static extern bool FreeLibrary(IntPtr module);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
        delegate int BeginFootage(string path, uint width, uint height, out IntPtr writer);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate int WriteFootage(IntPtr writer, [In] byte[] rgba, uint length);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate int EndFootage(IntPtr writer);

        static T Entry<T>(IntPtr module, string symbol) where T : Delegate
        {
            IntPtr address = GetProcAddress(module, symbol);
            if (address == IntPtr.Zero) throw new EntryPointNotFoundException(symbol);
            return Marshal.GetDelegateForFunctionPointer<T>(address);
        }

        [MenuItem("MeowDeep/Open Rat King recording set")]
        public static void OpenSet()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            OpenOrCreate();
        }

        // Run with a graphics device on Windows. PNGs are sampled from the same Timeline used for the MP4.
        public static void Preview() => Render(false);

        [MenuItem("MeowDeep/Record Rat King cutscene")]
        public static void Record()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Render(true);
        }

        static Scene OpenOrCreate()
        {
            if (!File.Exists(Set))
            {
                var source = EditorSceneManager.OpenScene(Source, OpenSceneMode.Single);
                if (!EditorSceneManager.SaveScene(source, Set, true)) throw new IOException("Could not copy Floor5.");
                AssetDatabase.ImportAsset(Set, ImportAssetOptions.ForceSynchronousImport);
                var copy = EditorSceneManager.OpenScene(Set, OpenSceneMode.Single);
                BuildSet(copy);
                EditorSceneManager.MarkSceneDirty(copy);
                if (!EditorSceneManager.SaveScene(copy)) throw new IOException("Could not save the Rat King set.");
                AssetDatabase.SaveAssets();
                return copy;
            }
            return EditorSceneManager.OpenScene(Set, OpenSceneMode.Single);
        }

        static void BuildSet(Scene scene)
        {
            var sceneRoots = scene.GetRootGameObjects();
            var anchors = sceneRoots.SelectMany(root => root.GetComponentsInChildren<LocationAnchor>(true)).ToArray();
            LocationMotion Motion(string id)
            {
                var anchor = anchors.Single(a => a.id == id);
                return anchor.GetComponentInChildren<LocationMotion>(true) ??
                    throw new InvalidOperationException("Missing motion " + id);
            }

            Camera sourceCamera = sceneRoots.SelectMany(root => root.GetComponentsInChildren<Camera>(true)).FirstOrDefault();
            var root = new GameObject("Rat King recording set", typeof(PlayableDirector), typeof(RatKingShot));
            var cameraObject = new GameObject("Cat viewpoint", typeof(Camera), typeof(UniversalAdditionalCameraData));
            cameraObject.transform.SetParent(root.transform, false);
            var camera = cameraObject.GetComponent<Camera>();
            if (sourceCamera) camera.CopyFrom(sourceCamera);
            camera.nearClipPlane = .045f;
            camera.farClipPlane = 135f;
            camera.useOcclusionCulling = false;
            camera.allowHDR = true;
            cameraObject.GetComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;

            foreach (var old in sceneRoots.SelectMany(r => r.GetComponentsInChildren<Camera>(true))) old.enabled = false;
            foreach (var component in sceneRoots.SelectMany(r => r.GetComponentsInChildren<MonoBehaviour>(true)))
                if (component is WorldMap or WorldDisplay or FloorDoor or Mechanism or EncounterDirector or
                    PhysicsProp or Incubator or Hideout) component.enabled = false;

            var actor = new GameObject("Rat King performance");
            actor.transform.SetParent(root.transform, false);
            var rat = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(King), actor.transform);
            rat.transform.localScale *= 2.32f;
            var animator = rat.GetComponent<Animator>();
            animator.applyRootMotion = false;
            animator.enabled = false;
            var clips = AssetDatabase.LoadAllAssetsAtPath(Model).OfType<AnimationClip>().ToArray();

            // Concealed warm bounce from the room's fixtures gives the handles and the silhouette enough contrast.
            Fill("Lever wall bounce", root.transform, new Vector3(47.65f, 3.05f, 8.55f), 1.5f, 6.6f);
            Fill("Exit torch bounce", root.transform, new Vector3(48.22f, 2.6f, -1.2f), 1.45f, 6.8f);
            var shot = root.GetComponent<RatKingShot>();
            shot.cameraView = camera;
            shot.king = actor.transform;
            shot.model = rat.transform;
            shot.head = rat.GetComponentsInChildren<Transform>(true).Single(t => t.name == "DEF-head");
            shot.walk = clips.Single(clip => clip.name == "Walk");
            shot.idle = clips.Single(clip => clip.name == "Idle");
            shot.entrance = Motion("F05_door_0220");
            shot.outside = Motion("F05_door_0219");
            shot.handles = new[] { Motion("F05_lever_0007"), Motion("F05_lever_0020"), Motion("F05_lever_0033") };

            var timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            timeline.editorSettings.frameRate = Rate;
            timeline.durationMode = TimelineAsset.DurationMode.FixedLength;
            timeline.fixedDuration = RatKingShot.Duration;
            AssetDatabase.CreateAsset(timeline, Timeline);
            var track = timeline.CreateTrack<RatKingShotTrack>(null, "Doorway, Rat King and levers");
            var clipOnTrack = track.CreateClip<RatKingShotClip>();
            clipOnTrack.displayName = "An unsuccessful attempt";
            clipOnTrack.duration = RatKingShot.Duration;
            var clipAsset = (RatKingShotClip)clipOnTrack.asset;
            var director = root.GetComponent<PlayableDirector>();
            director.playableAsset = timeline;
            director.playOnAwake = false;
            director.timeUpdateMode = DirectorUpdateMode.Manual;
            clipAsset.shot.exposedName = new PropertyName("RatKingSet");
            director.SetReferenceValue(clipAsset.shot.exposedName, shot);
            EditorUtility.SetDirty(clipAsset);
            EditorUtility.SetDirty(timeline);
            // Save the starting composition while preserving the bindings for later scrubbing.
            shot.Sample(0f);
        }

        static void Fill(string name, Transform parent, Vector3 point, float intensity, float distance)
        {
            var light = new GameObject(name, typeof(Light)).GetComponent<Light>();
            light.transform.SetParent(parent, false);
            light.transform.position = point;
            light.type = LightType.Point;
            light.color = new Color(1f, .75f, .50f);
            light.range = distance;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
        }

        static void Check(int result)
        {
            if (result < 0) Marshal.ThrowExceptionForHR(result);
        }

        static void Render(bool movie)
        {
            Directory.CreateDirectory(Checks);
            var scene = OpenOrCreate();
            var shot = scene.GetRootGameObjects().Select(root => root.GetComponent<RatKingShot>()).Single(set => set);
            if (movie)
            {
                shot.FrameView(0f);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save the recorded camera framing.");
            }
            var director = shot.GetComponent<PlayableDirector>();
            var target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            byte[] rgba = movie ? new byte[Width * Height * 4] : null;
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
            var previous = RenderTexture.active;
            string pending = Path.Combine(Checks, $"RatKing-{Guid.NewGuid():N}.mp4");
            IntPtr writer = IntPtr.Zero, library = IntPtr.Zero;
            EndFootage end = null;
            bool finalized = false;
            try
            {
                if (!target.Create()) throw new IOException("Could not create the 1080p frame buffer.");
                director.RebuildGraph();
                void Frame(double time)
                {
                    director.time = time;
                    director.Evaluate();
                    RenderPipeline.SubmitRenderRequest(shot.cameraView, request);
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0f, 0f, Width, Height), 0, 0, false);
                    RenderTexture.active = previous;
                }
                if (!movie)
                {
                    var foot = shot.model.GetComponentsInChildren<Transform>(true).Single(bone => bone.name == "DEF-foot.L");
                    shot.Sample(2.06f);
                    var firstFoot = shot.king.InverseTransformPoint(foot.position);
                    var cameraPosition = shot.cameraView.transform.position;
                    var cameraRotation = shot.cameraView.transform.rotation;
                    shot.Sample(2.34f);
                    float stride = Vector3.Distance(firstFoot, shot.king.InverseTransformPoint(foot.position));
                    var skin = shot.model.GetComponentInChildren<SkinnedMeshRenderer>();
                    var baked = skin.transform.Find("Sampled skin").GetComponent<MeshFilter>().sharedMesh;
                    float meshScale = baked.bounds.size.magnitude / skin.sharedMesh.bounds.size.magnitude;
                    shot.Sample(12.02f);
                    float level = shot.head.position.y;
                    shot.Sample(13.04f);
                    float bow = level - shot.head.position.y;
                    if (stride < .035f || bow < .055f || meshScale is < .65f or > 1.5f ||
                        shot.cameraView.transform.position != cameraPosition ||
                        Quaternion.Angle(shot.cameraView.transform.rotation, cameraRotation) > .01f)
                        throw new InvalidOperationException($"Invalid shot. Stride {stride:F3}, bow {bow:F3}, mesh scale {meshScale:F2}.");
                    Debug.Log($"Rat King pose validation: stride {stride:F3} m, bow {bow:F3} m, mesh scale {meshScale:F2}, camera fixed.");
                    foreach (float time in new[] { .2f, 2.06f, 2.34f, 4.52f, 6.51f, 8.55f, 10.2f, 12.02f, 13.04f,
                        15.57f, 18.3f, 21.05f, 22.5f, 23.4f })
                    {
                        Frame(time);
                        File.WriteAllBytes(Path.Combine(Checks, $"frame-{Mathf.RoundToInt(time * 100):0000}.png"),
                            pixels.EncodeToPNG());
                    }
                    return;
                }
                // Batch Editor does not resolve an unpreloaded plug-in by filename. Use the project's absolute path.
                library = LoadLibrary(Path.GetFullPath("Assets/MeowDeep/Console/Plugins/x86_64/MeowDeepFootage.dll"));
                if (library == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                var begin = Entry<BeginFootage>(library, nameof(BeginFootage));
                var write = Entry<WriteFootage>(library, nameof(WriteFootage));
                end = Entry<EndFootage>(library, nameof(EndFootage));
                Check(begin(pending, Width, Height, out writer));
                int count = Mathf.RoundToInt(RatKingShot.Duration * Rate);
                for (int i = 0; i < count; i++)
                {
                    Frame(i / (double)Rate);
                    pixels.GetRawTextureData<byte>().CopyTo(rgba);
                    Check(write(writer, rgba, (uint)rgba.Length));
                    if (i % 120 == 0) Debug.Log($"Rat King recording {i}/{count} frames");
                }
                var closing = writer;
                writer = IntPtr.Zero;
                Check(end(closing));
                finalized = true;
                if (File.Exists(Film)) File.Replace(pending, Film, null);
                else File.Move(pending, Film);
                AssetDatabase.ImportAsset(Film, ImportAssetOptions.ForceSynchronousImport);
                Debug.Log($"Rat King video ready: {count} frames at {Rate} FPS in {Film}");
            }
            finally
            {
                if (writer != IntPtr.Zero) end?.Invoke(writer);
                if (library != IntPtr.Zero) FreeLibrary(library);
                if (movie && !finalized && File.Exists(pending)) File.Delete(pending);
                director.Stop();
                RenderTexture.active = previous;
                target.Release();
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(pixels);
            }
        }
    }
}
