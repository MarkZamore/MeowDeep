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

        [TestCase(1), TestCase(2), TestCase(3), TestCase(4), TestCase(5), TestCase(6)]
        public void BakedPathsConnectRoomsStationsAndEncounterSites(int floor)
        {
            bool lab = floor == 6;
            string name = lab ? "Lab" : "Floor" + floor;
            var scene = EditorSceneManager.OpenPreviewScene($"Assets/KittenFall/Scenes/{name}.unity");
            NavMeshDataInstance instance = default;
            try
            {
                var map = scene.GetRootGameObjects().Select(root => root.GetComponent<WorldMap>()).Single(m => m);
                Assert.AreEqual(floor, map.floor);
                var layout = map.transform.Find(lab ? "LabLayout" : "Layout");
                Assert.IsNotNull(layout, name);
                Assert.AreEqual(lab ? 3 : 12, layout.childCount, name);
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
                bool Reachable(Vector3 point, float tolerance = .45f)
                {
                    return NavMesh.SamplePosition(point + Offset, out var hit, tolerance, NavMesh.AllAreas) &&
                        NavMesh.CalculatePath(entrance.position, hit.position, NavMesh.AllAreas, path) &&
                        path.status == NavMeshPathStatus.PathComplete;
                }
                foreach (Transform room in layout)
                    Assert.IsTrue(Reachable(room.position), $"Room {room.name} in {name}");
                foreach (var p in map.spawns.Concat(map.patrol).Concat(map.enemySpawns).Concat(map.guardPatrol).Concat(map.chestSpots))
                    Assert.IsTrue(Reachable(p), $"Spawn, patrol or chest at {p} in {name}");
                Assert.IsTrue(Reachable(map.exit), $"Lift at {map.exit} in {name}");

                Assert.AreEqual(5, map.parts.Length);
                Assert.AreEqual(floor >= 5 ? 5 : 0, map.sockets.Length);
                var stations = map.parts.Distinct().Concat(map.sockets).Append(map.handIn);
                if (floor >= 5) stations = stations.Append(map.key);
                foreach (var station in stations)
                {
                    // Stands are solid. Look for a reachable spot within interaction range.
                    var ground = new Vector3(station.x, 0, station.z);
                    Assert.IsTrue(Enumerable.Range(0, 12).Any(i => Reachable(
                        ground + Quaternion.Euler(0, i * 30f, 0) * Vector3.forward * 1.2f, .25f)),
                        $"Station approach at {station} in {name}");
                }
                if (!lab)
                {
                    Assert.GreaterOrEqual(map.enemySpawns.Distinct().Count(), 5);
                    Assert.GreaterOrEqual(map.chestSpots.Distinct().Count(), 4);
                    Assert.GreaterOrEqual(map.guardPatrol.Distinct().Count(), 3);
                    Assert.AreEqual(map.enemySpawns[0], map.enemy);
                    int doors = 0;
                    foreach (Transform room in layout)
                        foreach (Transform wall in room)
                        {
                            if (wall.gameObject.activeSelf || !wall.name.StartsWith("North wall ")) continue;
                            var crossing = wall.position + Offset;
                            var direction = room.forward * 1.25f;
                            Assert.IsTrue(NavMesh.SamplePosition(crossing - direction, out var from, .4f, NavMesh.AllAreas));
                            Assert.IsTrue(NavMesh.SamplePosition(crossing + direction, out var to, .4f, NavMesh.AllAreas));
                            Assert.IsFalse(NavMesh.Raycast(from.position, to.position, out _, NavMesh.AllAreas),
                                $"Blocked doorway at {wall.position} in {name}");
                            doors++;
                        }
                    Assert.AreEqual(6, doors, "Two alternative crossings between each pair of rows");
                }
                if (floor == 4)
                {
                    var receiver = new Vector3(map.handIn.x, 0, map.handIn.z);
                    Assert.GreaterOrEqual(map.guardPatrol.Count(point => Vector3.Distance(point, receiver) < 4f), 2);
                    Assert.IsTrue(map.guardPatrol.All(point => Vector3.Distance(point, receiver) < 8f));
                    // In every gallery the shortest crossing must use its two footbridges.
                    int galleries = 0;
                    foreach (Transform room in layout)
                    {
                        if (!room.Find("Footbridge 1")) continue;
                        galleries++;
                        var west = room.TransformPoint(Vector3.left * 4f) + Offset;
                        var east = room.TransformPoint(Vector3.right * 4f) + Offset;
                        Assert.IsTrue(NavMesh.SamplePosition(west, out var from, .5f, NavMesh.AllAreas));
                        Assert.IsTrue(NavMesh.SamplePosition(east, out var to, .5f, NavMesh.AllAreas));
                        Assert.IsTrue(NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, path));
                        Assert.AreEqual(NavMeshPathStatus.PathComplete, path.status);
                        var corners = path.corners;
                        float length = 0;
                        for (int i = 1; i < corners.Length; i++) length += Vector3.Distance(corners[i - 1], corners[i]);
                        Assert.Less(length, 10f, $"Footbridges in {room.name}");
                    }
                    Assert.AreEqual(4, galleries);
                }
            }
            finally
            {
                if (instance.valid) instance.Remove();
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }
    }
}
