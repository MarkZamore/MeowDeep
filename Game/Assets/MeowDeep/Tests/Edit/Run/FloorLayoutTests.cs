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
            string path = $"Assets/MeowDeep/Scenes/Floor{floor}";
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
            var scene = EditorSceneManager.OpenPreviewScene($"Assets/MeowDeep/Scenes/{name}.unity");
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
                var steps = layout.Cast<Transform>().Where(child => child.name == EditorTools.CrossingAssets.StepCrate)
                    .Select(child => child.GetComponent<PhysicsProp>()).ToArray();
                Assert.AreEqual(crates.Length, steps.Length, "Every big crate has its step crate.");
                float onePaw = ArmSettings.Default.strength / -Physics.gravity.y;
                foreach (var prop in crates)
                {
                    var hitbox = prop.GetComponent<BoxCollider>();
                    var art = prop.GetComponent<MeshRenderer>();
                    var size = hitbox.bounds.size;
                    // A crate, not a slab: the art's own proportions at one scale.
                    Assert.That(prop.transform.lossyScale.z, Is.EqualTo(prop.transform.lossyScale.x).Within(.001f), prop.name);
                    Assert.That(size.y, Is.InRange(ActorTuning.ClimbHeight + .3f, 2f * ActorTuning.ClimbHeight), prop.name);
                    Assert.That(Mathf.Min(size.x, size.z) / size.y, Is.InRange(.8f, 1.3f), prop.name);
                    Assert.That(art.bounds.size.y, Is.EqualTo(size.y).Within(.02f), prop.name);
                    Assert.That(hitbox.bounds.min.y, Is.EqualTo(prop.transform.position.y).Within(.015f), prop.name);
                    Assert.That(prop.Weight, Is.InRange(onePaw + 1f, 2f * onePaw - 4f), "One paw drags it, two lift it.");
                    // Onto the step and from it onto the crate are a jump each.
                    var step = steps.OrderBy(s => (s.transform.position - prop.transform.position).sqrMagnitude).First();
                    var low = step.GetComponent<BoxCollider>().bounds;
                    Assert.That(low.size.y, Is.InRange(ActorTuning.ClimbHeight - .2f, ActorTuning.ClimbHeight), step.name);
                    Assert.That(size.y - low.size.y, Is.InRange(.3f, ActorTuning.ClimbHeight), step.name);
                    Assert.That(low.min.y, Is.EqualTo(hitbox.bounds.min.y).Within(.02f), step.name);
                    float apart = Vector3.Distance(hitbox.bounds.ClosestPoint(low.center), low.ClosestPoint(hitbox.bounds.center));
                    // On floor 3 the cats drag both to the passage first; elsewhere the step stands ready.
                    if (floor == 3) Assert.Greater(apart, 3f, "The step crate lies apart from the crate.");
                    else Assert.That(apart, Is.InRange(.05f, .5f), "The step crate stands just beside the crate.");
                    Assert.AreEqual(art.sharedMaterials, step.GetComponent<MeshRenderer>().sharedMaterials);
                    Assert.Less(step.Weight, onePaw);
                }
                if (floor == 3)
                {
                    // The crates lie in front of the upper passage, on the side of the floor's entrance, but not under it.
                    var passage = layout.GetComponentsInChildren<Collider>().Single(c => c.name == "F03_floor_0342").bounds;
                    foreach (var prop in crates.Concat(steps))
                    {
                        var box = prop.GetComponent<Collider>().bounds;
                        Assert.Greater(box.min.x, passage.max.x - .05f, prop.name);
                        Assert.Greater(Vector2.Distance(new Vector2(box.center.x, box.center.z), new Vector2(passage.center.x, passage.center.z)),
                            2.5f, prop.name + " lies away from the passage.");
                    }
                }
                var planks = layout.Cast<Transform>().Where(child => child.name == EditorTools.CrossingAssets.PitPlank)
                    .Select(child => child.GetComponent<PhysicsProp>()).ToArray();
                Assert.AreEqual(floor == 5 ? 0 : 1, planks.Length, "One plank on each floor with a pit it can span.");
                foreach (var plank in planks)
                {
                    Assert.IsTrue(plank.Beam, plank.name);
                    Assert.That(plank.Weight, Is.InRange(onePaw + 1f, 2f * onePaw - 4f), "One paw drags the plank, both paws carry it.");
                    var bounds = plank.GetComponent<BoxCollider>().bounds;
                    // Horizontal gap between the plank and a pit.
                    float Gap(Bounds pit) => new Vector2(Mathf.Max(0f, Mathf.Max(pit.min.x - bounds.max.x, bounds.min.x - pit.max.x)),
                        Mathf.Max(0f, Mathf.Max(pit.min.z - bounds.max.z, bounds.min.z - pit.max.z))).magnitude;
                    var pit = map.pits.Select(p => p.bounds).OrderBy(Gap).First();
                    Assert.IsFalse(map.InPit(bounds.center, true), "The plank lies beside its pit.");
                    // The service-passage plank sits farther west to clear the stone trim.
                    float maximumBankGap = floor == 1 ? 2.7f : 1.5f;
                    Assert.That(Gap(pit), Is.InRange(.3f, maximumBankGap), "The plank stays within carrying distance of its pit.");
                    float span = Mathf.Min(pit.size.x, pit.size.z);
                    Assert.That(Mathf.Max(bounds.size.x, bounds.size.z), Is.GreaterThanOrEqualTo(span + .8f), "The plank rests 40 cm on each bank.");
                    Assert.That(bounds.min.y, Is.InRange(-.02f, .3f), plank.name);
                }
                var data = AssetDatabase.LoadAssetAtPath<NavMeshData>($"Assets/MeowDeep/Navigation/{name}.asset");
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
                // The last artifact of the fifth floor appears on the central pedestal of the altar, amid the steps of its dais.
                var ritual = layout.GetComponentInChildren<AltarRitual>(true);
                Assert.AreEqual(floor == 5, ritual != null, "Only the fifth floor has the altar ritual.");
                if (ritual)
                {
                    Assert.That(Vector3.Distance(map.key, ritual.ArtifactSpot), Is.LessThan(.01f));
                    // The four artifacts from the upper floors wait on the floor of the altar hall, off the dais.
                    for (int i = 0; i < 4; i++)
                    {
                        var apart = map.parts[i] - ritual.transform.position;
                        Assert.That(new Vector2(apart.x, apart.z).magnitude, Is.InRange(2.8f, 6f), $"Artifact {i + 1} at {map.parts[i]}");
                        Assert.That(map.parts[i].y - map.spawns[0].y, Is.InRange(.2f, .5f), $"Artifact {i + 1} rests above the hall floor.");
                    }
                    Assert.That(map.parts.Take(4).Distinct().Count(), Is.EqualTo(4));
                }
                foreach (var station in stations)
                {
                    // Stands are solid. Look for a reachable spot within interaction range.
                    float floorHeight = pedestal && (station - pedestal.Spot).sqrMagnitude < .01f ? pedestal.transform.position.y : 0;
                    var heights = ritual && (station - ritual.ArtifactSpot).sqrMagnitude < .01f
                        ? new[] { 0f, .15f, .3f, .45f } : new[] { floorHeight };
                    Assert.IsTrue(heights.Any(height => Enumerable.Range(0, 12).Any(i => Reachable(
                        new Vector3(station.x, height, station.z) + Quaternion.Euler(0, i * 30f, 0) * Vector3.forward * 1.2f, .25f))),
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
