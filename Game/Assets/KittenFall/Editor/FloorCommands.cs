using System;
using System.IO;
using System.Linq;
using Meowdeep.LevelAssets;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MeowDeep.EditorTools
{
    public static class FloorCommands
    {
        const string Reassemble = "MeowDeep/Rebuild floors from room layouts";
        const string Bake = "MeowDeep/Bake navigation for active floor";
        const string Visibility = "MeowDeep/Bake visibility for active floor";
        const string ImportVisibility = "MeowDeep/Prepare replacement floor art and bake visibility";
        static readonly int[] Floors = { 1, 2, 3, 4, 5 };
        static readonly string[] FixedRoles = { "static_", "floor_", "ceiling_" };
        static string SceneName(int floor) => "Floor" + floor;
        static string ScenePath(int floor) => JamProject.ScenePath(SceneName(floor));
        static string NavPath(int floor) => JamAssets.Root + "/Navigation/" + SceneName(floor) + ".asset";
        static string VisibilityPath(int floor) => JamAssets.Root + "/Scenes/" + SceneName(floor) + "/OcclusionCullingData.asset";
        // The current Barracks regressed in sustained frame-time tests. A manual bake opts replacement art in.
        internal static bool AutoBakeVisibility(int floor) => floor != 5 || File.Exists(VisibilityPath(floor));

        // Selective authoring entry point for -executeMethod. Preserve the saved room
        // templates, imported modular art, network prefabs and unrelated scenes.
        public static void BuildExpandedFloors()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Use -executeMethod in batch mode.");
            EditorSceneManager.OpenScene(JamProject.ScenePath("Intro"), OpenSceneMode.Single);
            JamAssets.BuildChest();
            foreach (int floor in Floors) ArtistFloors.BuildLayout(floor);
            Rebuild(Floors);
            AssetDatabase.SaveAssets();
        }

        // Update only the saved dungeon chests and their navigation, preserving other scene edits.
        public static void ReplaceDungeonChests()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Use -executeMethod in batch mode.");
            JamAssets.BuildChest();
            foreach (int floor in Floors)
            {
                var scene = EditorSceneManager.OpenScene(ScenePath(floor), OpenSceneMode.Single);
                var map = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<WorldMap>()).Single();
                foreach (var chest in map.GetComponentsInChildren<ExpeditionChest>(true))
                    UnityEngine.Object.DestroyImmediate(chest.gameObject);
                var art = map.GetComponentInChildren<Meowdeep.LevelAssets.DungeonFloor>();
                var originals = ChestPlacement.RemoveArtistChests(art.anchors);
                WorldAuthor.Bake(map.gameObject, scene.name);
                ChestPlacement.Place(map, originals);
                WorldAuthor.Bake(map.gameObject, scene.name);
                if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Не удалось сохранить " + scene.path);
            }
            AssetDatabase.SaveAssets();
        }

        [MenuItem(Bake, true)]
        static bool CanBake() => !EditorApplication.isPlayingOrWillChangePlaymode &&
            Floors.Any(floor => ScenePath(floor) == SceneManager.GetActiveScene().path);

        [MenuItem(Bake)]
        public static void BakeActiveFloor()
        {
            if (!CanBake()) throw new InvalidOperationException("Откройте одну из пяти сцен этажей.");
            var scene = SceneManager.GetActiveScene();
            var map = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<WorldMap>()).Single();
            WorldAuthor.Bake(map.gameObject, scene.name);
            EditorSceneManager.MarkSceneDirty(scene);
        }

        [MenuItem(Reassemble, true)]
        static bool CanReassemble() => !EditorApplication.isPlayingOrWillChangePlaymode;

        [MenuItem(Reassemble)]
        public static void RebuildFromLayouts() => Rebuild(Floors);

        // Rebuilds only the given floors from their saved layouts.
        internal static void RebuildFloors(params int[] floors) => Rebuild(floors);

        [MenuItem(Visibility, true)]
        static bool CanBakeVisibility() => CanBake() && SceneManager.loadedSceneCount == 1;

        [MenuItem(ImportVisibility, true)]
        static bool CanPrepareArt() => CanBakeVisibility() && PrefabStageUtility.GetCurrentPrefabStage() == null;

        [MenuItem(ImportVisibility)]
        public static void PrepareReplacementArt()
        {
            if (!CanPrepareArt()) throw new InvalidOperationException("Откройте только сцену нужного этажа и выйдите из Prefab Mode.");
            int floor = Floors.Single(n => ScenePath(n) == SceneManager.GetActiveScene().path);
            string path = $"Assets/MeowdeepLocations/Prefabs/Floor{floor:00}.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (RefreshOccluders(root.GetComponent<DungeonFloor>()) > 0 && !PrefabUtility.SaveAsPrefabAsset(root, path))
                    throw new IOException("Не удалось обновить " + path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            BakeActiveVisibility();
        }

        public static int RefreshOccluders(DungeonFloor floor)
        {
            var geometry = floor ? floor.transform.Find("Geometry") : null;
            if (!geometry) throw new InvalidOperationException("В префабе этажа отсутствует DungeonFloor или Geometry.");
            string prefix = $"F{floor.floorNumber:00}_";
            int eligible = 0, changed = 0;
            foreach (var renderer in floor.GetComponentsInChildren<MeshRenderer>(true))
            {
                var go = renderer.gameObject;
                bool architecture = go.transform.parent == geometry &&
                    FixedRoles.Any(role => go.name.StartsWith(prefix + role, StringComparison.Ordinal));
                bool occluder = false;
                if (architecture)
                {
                    var filter = go.GetComponent<MeshFilter>();
                    if (!filter || !filter.sharedMesh) throw new InvalidOperationException("Отсутствует меш: " + go.name);
                    var size = renderer.bounds.size;
                    var materials = renderer.sharedMaterials;
                    occluder = go.activeInHierarchy && renderer.enabled &&
                        (size.x >= 2f && size.y >= 2f || size.x >= 2f && size.z >= 2f || size.y >= 2f && size.z >= 2f) &&
                        !go.GetComponentInParent<LocationMotion>() && !go.GetComponentInParent<Rigidbody>() &&
                        !go.GetComponentInParent<Animator>() && !go.GetComponentInParent<Station>() &&
                        materials.Length >= filter.sharedMesh.subMeshCount && materials.Length > 0 && materials.All(IsOpaque);
                }
                if (occluder) eligible++;
                var flags = GameObjectUtility.GetStaticEditorFlags(go);
                var updated = occluder ? flags | StaticEditorFlags.OccluderStatic : flags & ~StaticEditorFlags.OccluderStatic;
                if (updated == flags) continue;
                GameObjectUtility.SetStaticEditorFlags(go, updated);
                if (PrefabUtility.IsPartOfPrefabInstance(go)) PrefabUtility.RecordPrefabInstancePropertyModifications(go);
                changed++;
            }
            if (eligible == 0) throw new InvalidOperationException("Не найдена крупная непрозрачная архитектура в Geometry. Проверьте имена и материалы.");
            return changed;
        }

        static bool IsOpaque(Material material) => material && material.shader &&
            material.name.EndsWith("_Opaque", StringComparison.Ordinal) &&
            material.renderQueue < (int)UnityEngine.Rendering.RenderQueue.AlphaTest &&
            material.GetTag("RenderType", false) == "Opaque" &&
            (!material.HasProperty("_AlphaClip") || material.GetFloat("_AlphaClip") == 0f);

        [MenuItem(Visibility)]
        public static void BakeActiveVisibility()
        {
            if (!CanBakeVisibility())
                throw new InvalidOperationException("Откройте одну игровую сцену этажа для запекания видимости.");
            var scene = SceneManager.GetActiveScene();
            StaticOcclusionCulling.smallestOccluder = 1f;
            StaticOcclusionCulling.smallestHole = .15f;
            StaticOcclusionCulling.backfaceThreshold = 100f;
            if (!StaticOcclusionCulling.Compute() || !EditorSceneManager.SaveScene(scene))
                throw new IOException("Не удалось запечь видимость в " + scene.path);
        }

        // Unity bakes all loaded scenes together. Each floor needs its own visibility data.
        static void BakeSavedFloors(int[] targets)
        {
            var setup = EditorSceneManager.GetSceneManagerSetup();
            if (setup.Any(s => s.isLoaded && (string.IsNullOrEmpty(s.path) || SceneManager.GetSceneByPath(s.path).isDirty)))
            {
                Debug.LogWarning("Сцены этажей собраны. Чтобы сохранить правки в других открытых сценах, " +
                    "запеките видимость отдельно: откройте каждый этаж и выберите " + Visibility + ".");
                return;
            }
            try
            {
                foreach (int floor in targets)
                {
                    EditorSceneManager.OpenScene(ScenePath(floor));
                    BakeActiveVisibility();
                }
            }
            finally { EditorSceneManager.RestoreSceneManagerSetup(setup); }
        }

        static void Rebuild(int[] targets)
        {
            if (!CanReassemble()) throw new InvalidOperationException("Завершите Play Mode перед сборкой сцен.");
            foreach (int floor in targets)
            {
                string path = $"Assets/Rooms/Floor{floor}/Layout.prefab";
                if (!AssetDatabase.LoadAssetAtPath<GameObject>(path))
                    throw new FileNotFoundException("Для сборки этажа нужна его расстановка.", path);
            }
            var openFloors = EditorSceneManager.GetSceneManagerSetup()
                .Where(setup => targets.Any(floor => setup.path == ScenePath(floor))).ToArray();
            var dirty = openFloors.Select(setup => SceneManager.GetSceneByPath(setup.path))
                .Where(scene => scene.isLoaded && scene.isDirty).ToArray();
            if (Application.isBatchMode && dirty.Length != 0)
                throw new InvalidOperationException("В открытых этажах есть несохранённые изменения.");
            if (!Application.isBatchMode && !EditorUtility.DisplayDialog("Пересобрать пять этажей?",
                "Сцены Floor1-Floor5 и их навигация будут собраны из текущих Layout. Правки открытых этажей " +
                "сохранятся в резервной копии в Build/SceneBackups. Правки комнат останутся в их префабах.",
                "Сохранить и пересобрать", "Отмена")) return;
            var active = SceneManager.GetActiveScene();
            bool emptyWorkspace = SceneManager.sceneCount == 1 && string.IsNullOrEmpty(active.path)
                && !active.isDirty && active.rootCount == 0;
            if (!Application.isBatchMode && !emptyWorkspace &&
                !EditorSceneManager.EnsureUntitledSceneHasBeenSaved("Сохраните безымянную сцену, чтобы Unity могла открыть этажи рядом с ней."))
                return;
            foreach (var scene in dirty)
                if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Не удалось сохранить " + scene.path);

            string project = Directory.GetParent(Application.dataPath).Parent.FullName;
            string backup = Path.Combine(project, "Build", "SceneBackups",
                DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(backup);
            var files = targets.SelectMany(n => new[] {ScenePath(n), NavPath(n), VisibilityPath(n)}).ToArray();
            string BackupPath(string path) => Path.Combine(backup, path.EndsWith("/OcclusionCullingData.asset", StringComparison.Ordinal)
                ? Path.GetFileName(Path.GetDirectoryName(path)) + "-Visibility.asset" : Path.GetFileName(path));
            foreach (string path in files)
                if (File.Exists(path)) File.Copy(path, BackupPath(path));
            Debug.Log("MeowDeep: резервная копия этажей и навигации: " + backup);

            string activePath = active.path;
            // Unity cannot add another scene alongside an untitled one. Use the saved
            // Intro only when there is no other loaded scene to keep the workspace alive.
            bool needsAnchor = emptyWorkspace || EditorSceneManager.GetSceneManagerSetup()
                .Where(setup => setup.isLoaded).All(setup => targets.Any(floor => setup.path == ScenePath(floor)));
            var anchor = needsAnchor ? EditorSceneManager.OpenScene(JamProject.ScenePath("Intro"),
                emptyWorkspace ? OpenSceneMode.Single : OpenSceneMode.Additive) : default;
            string anchorPath = needsAnchor ? anchor.path : null;
            try
            {
                foreach (var setup in openFloors)
                    EditorSceneManager.CloseScene(SceneManager.GetSceneByPath(setup.path), true);
                foreach (int floor in targets)
                {
                    var fresh = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                    try
                    {
                        SceneManager.SetActiveScene(fresh);
                        WorldAuthor.Floor(floor);
                        if (!EditorSceneManager.SaveScene(fresh, ScenePath(floor)))
                            throw new IOException("Не удалось записать " + ScenePath(floor));
                    }
                    finally { EditorSceneManager.CloseScene(fresh, true); }
                }
                BakeSavedFloors(targets.Where(AutoBakeVisibility).ToArray());
            }
            catch
            {
                foreach (string path in files)
                {
                    string previous = BackupPath(path);
                    if (File.Exists(previous))
                    {
                        File.Copy(previous, path, true);
                        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    }
                    else if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
                }
                throw;
            }
            finally
            {
                foreach (var setup in openFloors)
                    if (!SceneManager.GetSceneByPath(setup.path).IsValid() && File.Exists(setup.path))
                        EditorSceneManager.OpenScene(setup.path,
                            setup.isLoaded ? OpenSceneMode.Additive : OpenSceneMode.AdditiveWithoutLoading);
                var restore = active.IsValid() ? active : SceneManager.GetSceneByPath(activePath);
                if (restore.IsValid() && restore.isLoaded) SceneManager.SetActiveScene(restore);
                if (emptyWorkspace)
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                else if (needsAnchor && SceneManager.GetSceneByPath(anchorPath).IsValid())
                    EditorSceneManager.CloseScene(SceneManager.GetSceneByPath(anchorPath), true);
            }
        }
    }
}
