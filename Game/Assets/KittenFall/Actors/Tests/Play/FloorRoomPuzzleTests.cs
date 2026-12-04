#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using Meowdeep.LevelAssets;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace MeowDeep.Tests
{
    // The saved floors 1-4: the room puzzle stands in the pedestal room in place of the artist's pedestal,
    // holds the floor's artifact under its cage, fits between the walls and can be walked to from the key gate.
    public sealed class FloorRoomPuzzleTests
    {
        [UnityTest]
        public IEnumerator EachPedestalRoomHoldsItsPuzzleAndTheCagedArtifact()
        {
            while (!Expedition.I) yield return null;
            var game = Expedition.I;
            for (int floor = 1; floor <= 4; floor++)
            {
                game.Leave();
                yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "Menu");
                yield return SceneManager.LoadSceneAsync("Floor" + floor);
                yield return null;
                yield return null;
                var map = WorldMap.Current;
                Assert.AreEqual(floor, map.floor);
                var pedestal = map.GetComponentsInChildren<PuzzlePedestal>().Single();
                var puzzle = pedestal.transform.parent;
                Assert.AreEqual("Puzzle" + floor, pedestal.Group, $"Floor {floor} has its own puzzle.");
                Assert.AreEqual(floor, pedestal.Artifact);
                Assert.That(Vector3.Distance(map.parts[floor - 1], pedestal.Spot), Is.LessThan(.01f), $"Floor {floor}: the artifact rests on the puzzle pedestal.");
                var relic = game.State.items.Single(item => item.id == floor);
                Assert.That(Vector3.Distance(relic.position, pedestal.Spot), Is.LessThan(.05f), $"Floor {floor}: the artifact starts on the pedestal.");
                Assert.True(PuzzlePedestal.Locks(relic), $"Floor {floor}: the artifact is caged until the puzzle is solved.");
                var artist = map.GetComponentsInChildren<LocationAnchor>(true).Single(a => a.role == "pedestal");
                Assert.False(artist.gameObject.activeInHierarchy, $"Floor {floor}: the artist's pedestal is replaced.");
                Assert.False(puzzle.GetComponentsInChildren<Transform>().Any(t => t.name == "Walls (remove inside a room)"),
                    $"Floor {floor}: the room walls stand in for the puzzle's own.");

                // No solid part of the puzzle stands in a wall or in the room's furniture.
                foreach (var solid in puzzle.GetComponentsInChildren<Collider>())
                {
                    if (solid.isTrigger) continue;
                    var box = solid.bounds;
                    foreach (var hit in Physics.OverlapBox(box.center, Vector3.Max(box.extents - Vector3.one * .03f, Vector3.one * .01f),
                        Quaternion.identity, Physics.AllLayers, QueryTriggerInteraction.Ignore))
                        if (!hit.transform.IsChildOf(puzzle) && hit.bounds.size.y > .3f && !(hit.attachedRigidbody && !hit.attachedRigidbody.isKinematic))
                            Assert.Fail($"Floor {floor}: {solid.name} of the puzzle runs into {hit.name}.");
                }

                // A cat that comes through the key gate walks up to the pedestal.
                var gate = map.GetComponentsInChildren<FloorDoor>().Single(door => door.gate);
                var doorway = gate.leaf.bounds.center;
                doorway.y = gate.leaf.bounds.min.y;
                var inside = doorway + Vector3.ProjectOnPlane(pedestal.transform.position - doorway, Vector3.up).normalized * 1.2f;
                Assert.True(NavMesh.SamplePosition(inside, out var entry, .9f, NavMesh.AllAreas), $"Floor {floor}: ground behind the gate.");
                Assert.True(NavMesh.SamplePosition(pedestal.transform.position, out var beside, 1.3f, NavMesh.AllAreas), $"Floor {floor}: ground beside the pedestal.");
                var path = new NavMeshPath();
                Assert.True(NavMesh.CalculatePath(entry.position, beside.position, NavMesh.AllAreas, path) &&
                    path.status == NavMeshPathStatus.PathComplete, $"Floor {floor}: the pedestal is reachable from the gate.");
                Assert.That(Mathf.Abs(beside.position.y - pedestal.transform.position.y), Is.LessThan(.3f), $"Floor {floor}: the path ends at the pedestal's level.");

                // Through the cage nobody can aim at the artifact. Once the puzzle counts as solved the cage sinks
                // and a cat standing by the pedestal takes the artifact.
                var actor = game.State.Find(game.LocalId);
                Station part = null;
                float until = Time.realtimeSinceStartup + 2f;
                while (!(part = Object.FindObjectsByType<Station>(FindObjectsSortMode.None)
                    .FirstOrDefault(s => s.kind == StationKind.Part && s.index == floor && s.gameObject.activeInHierarchy)) &&
                    Time.realtimeSinceStartup < until) yield return null;
                Assert.NotNull(part, $"Floor {floor}: the artifact is shown on the pedestal.");
                Assert.False(Reach(actor, part, pedestal.transform.position.y), $"Floor {floor}: the cage hides the artifact.");
                Assert.AreEqual(1, PuzzlePedestal.ReleaseAll(map.gameObject.scene));
                until = Time.realtimeSinceStartup + 5f;
                while (pedestal.Progress < 1f && Time.realtimeSinceStartup < until) yield return null;
                Assert.True(pedestal.Active && pedestal.Progress >= 1f, $"Floor {floor}: the cage sinks.");
                Assert.True(Reach(actor, part, pedestal.transform.position.y), $"Floor {floor}: the artifact is in reach.");
                game.Interact(actor.id);
                Assert.AreEqual(floor, actor.held, $"Floor {floor}: the cat takes the artifact off the open pedestal.");

                if (floor == 2)
                {
                    var chasm = puzzle.TransformPoint(new Vector3(-3f, 0, 3f));
                    Assert.True(map.InPit(chasm + Vector3.up * .2f), "The chasm of floor 2 is a pit.");
                    Assert.False(NavMesh.SamplePosition(chasm, out _, .3f, NavMesh.AllAreas), "Watchers do not walk the chasm floor.");
                }
            }
        }

        // Stands the cat round the target at the given floor height and turns it to look at the target. True once
        // the look lands on the target.
        static bool Reach(CrewMember actor, Station target, float floorHeight)
        {
            var centre = target.GetComponentInChildren<Collider>().bounds.center;
            foreach (float radius in new[] { 1.1f, 1.5f, .8f })
                for (int i = 0; i < 24; i++)
                {
                    var feet = centre + Quaternion.Euler(0, i * 15, 0) * Vector3.forward * radius;
                    feet.y = floorHeight;
                    actor.position = feet;
                    var look = Quaternion.LookRotation(centre - CrewMotion.Eyes(actor)).eulerAngles;
                    actor.yaw = look.y;
                    actor.pitch = Mathf.DeltaAngle(0, look.x);
                    if (CrewMotion.Aim(actor) == target) return true;
                }
            return false;
        }

        [UnityTearDown]
        public IEnumerator ReturnToMenu()
        {
            if (Expedition.I) Expedition.I.Leave();
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "Menu");
        }
    }
}
#endif
