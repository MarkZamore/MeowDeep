using System.Linq;
using NUnit.Framework;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace MeowDeep.Tests
{
    public sealed class FloorLayoutTests
    {
        // Keep path queries away from any scene the artist has open in the editor.
        static readonly Vector3 Offset = new Vector3(1000, 0, 1000);

        [TestCase(1), TestCase(2), TestCase(3), TestCase(4), TestCase(5)]
        public void ReplacementArtRestoresOccluders(int floor)
        {
            const StaticEditorFlags occluder = StaticEditorFlags.OccluderStatic;
            var root = PrefabUtility.LoadPrefabContents($"Assets/MeowdeepLocations/Prefabs/Floor{floor:00}.prefab");
            try
            {
                var art = root.GetComponent<Meowdeep.LevelAssets.DungeonFloor>();
                var renderers = root.GetComponentsInChildren<MeshRenderer>(true);
                var original = renderers.Where(r => GameObjectUtility.AreStaticEditorFlagsSet(r.gameObject, occluder)).ToArray();
                Assert.IsNotEmpty(original);
                foreach (var r in original)
                    GameObjectUtility.SetStaticEditorFlags(r.gameObject, GameObjectUtility.GetStaticEditorFlags(r.gameObject) & ~occluder);
                Assert.Greater(EditorTools.FloorCommands.RefreshOccluders(art), 0);
                var restored = renderers.Where(r => GameObjectUtility.AreStaticEditorFlagsSet(r.gameObject, occluder)).ToArray();
                CollectionAssert.IsSubsetOf(original, restored, "The previously verified walls must survive reimport.");
                Assert.AreEqual(0, EditorTools.FloorCommands.RefreshOccluders(art));
                var moving = restored[0].gameObject;
                moving.AddComponent<Rigidbody>().isKinematic = true;
                GameObjectUtility.SetStaticEditorFlags(moving, occluder | StaticEditorFlags.OccludeeStatic);
                Assert.AreEqual(1, EditorTools.FloorCommands.RefreshOccluders(art));
                Assert.AreEqual(StaticEditorFlags.OccludeeStatic, GameObjectUtility.GetStaticEditorFlags(moving));
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        [TestCase(1), TestCase(2), TestCase(3), TestCase(4), TestCase(5)]
        public void FloorUsesItsOwnVisibilityBakeAndOnlyFixedOpaqueOccluders(int floor)
        {
            string path = $"Assets/KittenFall/Scenes/Floor{floor}";
            string data = path + "/OcclusionCullingData.asset";
            bool expected = floor != 5 || System.IO.File.Exists(data);
            Assert.AreEqual(expected, AssetDatabase.GetDependencies(path + ".unity", false).Contains(data));
            var scene = EditorSceneManager.OpenPreviewScene(path + ".unity");
            try
            {
                var blockers = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MeshRenderer>(true))
                    .Where(r => GameObjectUtility.AreStaticEditorFlagsSet(r.gameObject, StaticEditorFlags.OccluderStatic)).ToArray();
                Assert.IsNotEmpty(blockers);
                foreach (var r in blockers)
                {
                    Assert.IsNull(r.GetComponentInParent<Rigidbody>(true), r.name);
                    Assert.IsNull(r.GetComponentInParent<Meowdeep.LevelAssets.LocationMotion>(true), r.name);
                    Assert.IsNull(r.GetComponentInParent<Station>(true), r.name);
                    Assert.IsTrue(r.sharedMaterials.All(m => m && m.renderQueue < (int)UnityEngine.Rendering.RenderQueue.AlphaTest),
                        r.name + " must be opaque to block visibility.");
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [TestCase(1), TestCase(2), TestCase(3), TestCase(4), TestCase(5)]
        public void BakedPathsConnectRoomsStationsAndEncounterSites(int floor)
        {
            string name = "Floor" + floor;
            var scene = EditorSceneManager.OpenPreviewScene($"Assets/KittenFall/Scenes/{name}.unity");
            NavMeshDataInstance instance = default;
            try
            {
                var map = scene.GetRootGameObjects().Select(root => root.GetComponent<WorldMap>()).Single(m => m);
                Assert.AreEqual(floor, map.floor);
                var layout = map.transform.Find("Layout");
                Assert.IsNotNull(layout, name);
                Assert.AreEqual(floor, layout.GetComponentInChildren<Meowdeep.LevelAssets.DungeonFloor>().floorNumber);
                var crates = layout.GetComponentsInChildren<PhysicsProp>()
                    .Where(prop => prop.TryGetComponent<Meowdeep.LevelAssets.LocationAnchor>(out var anchor) &&
                        anchor.role == "carry_crate").ToArray();
                Assert.AreEqual(floor == 1 ? 0 : floor == 2 ? 2 : 1, crates.Length);
                foreach (var prop in crates)
                {
                    var hitbox = prop.GetComponent<BoxCollider>();
                    var art = prop.GetComponent<MeshRenderer>();
                    Assert.That(hitbox.bounds.size.y, Is.InRange(.30f, ActorTuning.JumpHeight - .04f), prop.name);
                    Assert.That(art.bounds.size.y, Is.EqualTo(hitbox.bounds.size.y).Within(.02f), prop.name);
                    Assert.That(hitbox.bounds.min.y, Is.EqualTo(prop.transform.position.y).Within(.015f), prop.name);
                }
                var data = AssetDatabase.LoadAssetAtPath<NavMeshData>($"Assets/KittenFall/Navigation/{name}.asset");
                Assert.IsNotNull(data);
                var surface = map.GetComponent<NavMeshSurface>();
                Assert.IsNotNull(surface);
                Assert.AreEqual(data, surface.navMeshData);
                instance = NavMesh.AddNavMeshData(data, Offset, Quaternion.identity);
                Assert.IsTrue(instance.valid);

                Assert.AreEqual(6, map.spawns.Length);
                Assert.IsTrue(NavMesh.SamplePosition(Offset + map.spawns[0], out var entrance, .4f, NavMesh.AllAreas));
                var path = new NavMeshPath();
                var starts = new System.Collections.Generic.List<Vector3> { entrance.position };
                // These artist-authored sills require the player to climb between two walking regions.
                if (floor == 3 || floor == 4)
                {
                    string sill = floor == 3 ? "F03_floor_0342" : "F04_static_0052";
                    var bounds = layout.GetComponentsInChildren<Collider>().Single(c=>c.name == sill).bounds;
                    var across = floor == 3 ? Vector3.left : Vector3.forward;
                    var centre = new Vector3(bounds.center.x, map.spawns[0].y, bounds.center.z) + Offset;
                    Assert.True(NavMesh.SamplePosition(centre - across * 1.5f, out var near, .7f, NavMesh.AllAreas));
                    Assert.True(NavMesh.CalculatePath(entrance.position,near.position,NavMesh.AllAreas,path));
                    Assert.AreEqual(NavMeshPathStatus.PathComplete,path.status, "Approach to "+sill);
                    Assert.True(NavMesh.SamplePosition(centre + across * 1.5f, out var far, .7f, NavMesh.AllAreas));
                    starts.Add(far.position);
                }
                bool Reachable(Vector3 point, float tolerance = .45f)
                {
                    return NavMesh.SamplePosition(point + Offset, out var hit, tolerance, NavMesh.AllAreas) &&
                        starts.Any(from => NavMesh.CalculatePath(from, hit.position, NavMesh.AllAreas, path) &&
                        path.status == NavMeshPathStatus.PathComplete);
                }
                foreach (var p in map.spawns.Concat(map.patrol).Concat(map.enemySpawns).Concat(map.guardPatrol))
                    Assert.IsTrue(Reachable(p), $"Spawn, patrol or chest at {p} in {name}");
                Assert.IsTrue(Reachable(map.exit), $"Lift at {map.exit} in {name}");

                Assert.AreEqual(5, map.parts.Length);
                Assert.AreEqual(floor >= 5 ? 5 : 0, map.sockets.Length);
                var stations = map.parts.Distinct().Concat(map.sockets).Append(map.handIn);
                if (floor >= 5) stations = stations.Append(map.key);
                // A puzzle pedestal may stand on a raised bank of its room.
                var pedestal = layout.GetComponentInChildren<PuzzlePedestal>();
                foreach (var station in stations)
                {
                    // Stands are solid. Look for a reachable spot within interaction range.
                    float floorHeight = pedestal && (station - pedestal.Spot).sqrMagnitude < .01f ? pedestal.transform.position.y : 0;
                    var ground = new Vector3(station.x, floorHeight, station.z);
                    Assert.IsTrue(Enumerable.Range(0, 12).Any(i => Reachable(
                        ground + Quaternion.Euler(0, i * 30f, 0) * Vector3.forward * 1.2f, .25f)),
                        $"Station approach at {station} in {name}");
                }
                Assert.GreaterOrEqual(map.enemySpawns.Distinct().Count(), 5);
                Assert.AreEqual(ChestRules.PerFloor, map.chestSpots.Distinct().Count());
                CollectionAssert.AreEqual(Enumerable.Range(0, ChestRules.PerFloor), map.chests.Select(c => c.GetComponent<Station>().index));
                Assert.GreaterOrEqual(map.guardPatrol.Distinct().Count(), 3);
                Assert.AreEqual(map.enemySpawns[0], map.enemy);
                var stationsInScene = layout.GetComponentsInChildren<Station>();
                Assert.False(stationsInScene.Any(s => s.kind == StationKind.KeyChest));
                Assert.AreEqual(1, stationsInScene.Count(s => s.kind == StationKind.Gate));
                foreach (var chest in map.chests)
                {
                    Assert.NotNull(chest.lid.GetComponentInChildren<MeshFilter>().sharedMesh);
                    Assert.That(Mathf.Abs(chest.hingeAxis.z), Is.GreaterThan(.08f), "Hinge follows the artist's slanted seam.");
                    var towardFront = chest.contents.localPosition - chest.lid.localPosition;
                    Assert.Greater((Quaternion.AngleAxis(30f, chest.hingeAxis) * towardFront).y, towardFront.y,
                        "The hinge turns the front of the lid up.");
                    var body = chest.transform.Find("ChestBody").GetComponent<MeshRenderer>();
                    Assert.AreEqual("Assets/MeowdeepLocations/Materials/Floor01/F01_A11_Opaque.mat",
                        AssetDatabase.GetAssetPath(body.sharedMaterial));
                    Assert.IsTrue(Reachable(chest.transform.TransformPoint(0, 0, -1.36f)), "Chest approach " + chest.name);
                }
                foreach (var door in layout.GetComponentsInChildren<FloorDoor>())
                {
                    Assert.IsNotNull(door.motion, door.name);
                    Assert.IsNotNull(door.leaf, door.name);
                }
                Assert.AreEqual(1, map.GetComponentsInChildren<NavMeshSurface>().Count(s=>s.enabled));
            }
            finally
            {
                if (instance.valid) instance.Remove();
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }
    }
}
