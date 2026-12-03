using System;
using System.IO;
using System.Linq;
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
        static readonly int[] Floors = { 1, 2, 3, 4, 5 };
        static string SceneName(int floor) => "Floor" + floor;
        static string ScenePath(int floor) => JamProject.ScenePath(SceneName(floor));
        static string NavPath(int floor) => JamAssets.Root + "/Navigation/" + SceneName(floor) + ".asset";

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
            var files = targets.SelectMany(n => new[] {ScenePath(n), NavPath(n)}).ToArray();
            foreach (string path in files)
                if (File.Exists(path)) File.Copy(path, Path.Combine(backup, Path.GetFileName(path)));
            Debug.Log("MeowDeep: резервная копия этажей и навигации: " + backup);

            string activePath = active.path;
            // Unity cannot add another scene alongside an untitled one. Use the saved
            // Intro only when there is no other loaded scene to keep the workspace alive.
            bool needsAnchor = emptyWorkspace || EditorSceneManager.GetSceneManagerSetup()
                .Where(setup => setup.isLoaded).All(setup => targets.Any(floor => setup.path == ScenePath(floor)));
            var anchor = needsAnchor ? EditorSceneManager.OpenScene(JamProject.ScenePath("Intro"),
                emptyWorkspace ? OpenSceneMode.Single : OpenSceneMode.Additive) : default;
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
            }
            catch
            {
                foreach (string path in files)
                {
                    string previous = Path.Combine(backup, Path.GetFileName(path));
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
                else if (anchor.IsValid())
                    EditorSceneManager.CloseScene(anchor, true);
            }
        }
    }
}
