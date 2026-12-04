#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using MeowDeep.PuzzleRooms;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace MeowDeep.Tests
{
    public sealed class ArtistPuzzleHandoffTests
    {
        [UnityTest, Timeout(90000)]
        public IEnumerator SavedRoomsUseTheArtistSolutions()
        {
            yield return SceneManager.LoadSceneAsync("Menu");
            var game = Expedition.I;
            for (int floor = 1; floor <= 4; floor++)
            {
                game.Leave();
                yield return SceneManager.LoadSceneAsync("Floor" + floor);
                yield return new WaitForSeconds(.25f);
                var map = WorldMap.Current;
                var pedestal = map.GetComponentsInChildren<PuzzlePedestal>().Single();
                var puzzle = map.transform.Find("Layout/Room puzzle");
                Assert.That(pedestal.Artifact, Is.EqualTo(floor));
                Assert.That(Vector3.Distance(map.parts[floor - 1], pedestal.Spot), Is.LessThan(.01f));
                var relic = game.State.items.Single(item => item.id == floor);
                Assert.True(PuzzlePedestal.Locks(relic), "Closed on floor " + floor);
                switch (floor)
                {
                    case 1:
                        var plates = puzzle.GetComponentsInChildren<PressurePlate>();
                        var boxes = puzzle.GetComponentsInChildren<PhysicsProp>().Take(2).ToArray();
                        var correct = plates.Where(plate => !plate.Decoy).ToArray();
                        Assert.AreEqual(2, correct.Length);
                        Put(boxes[0], correct[0].GetComponent<Collider>());
                        Put(boxes[1], plates.First(plate => plate.Decoy).GetComponent<Collider>());
                        yield return new WaitForSeconds(.35f);
                        Assert.False(pedestal.Active, "A decoy does not solve the plates.");
                        Put(boxes[1], correct[1].GetComponent<Collider>());
                        break;
                    case 2:
                        var vanes = puzzle.GetComponentsInChildren<WeatherVane>();
                        Assert.AreEqual(3, vanes.Length);
                        CollectionAssert.AreEquivalent(new[] { Compass.North, Compass.East, Compass.West }, vanes.Select(vane => vane.Answer));
                        foreach (var vane in vanes.Take(2)) TurnToAnswer(vane);
                        yield return new WaitForSeconds(.25f);
                        Assert.False(pedestal.Active);
                        TurnToAnswer(vanes[2]);
                        break;
                    case 3:
                        var route = puzzle.GetComponentInChildren<OrderedCrateRoute>();
                        Assert.AreEqual(10, route.Steps.Length);
                        Cell(route, 0);
                        yield return new WaitForSeconds(.22f);
                        Assert.AreEqual(1, route.Completed);
                        Cell(route, 2);
                        yield return new WaitForSeconds(.22f);
                        Assert.AreEqual(0, route.Completed, "Skipping returns the crate.");
                        for (int i = 0; i < route.Steps.Length; i++)
                        {
                            Cell(route, i);
                            yield return new WaitForSeconds(.15f);
                            Assert.AreEqual(i + 1, route.Completed);
                        }
                        break;
                    case 4:
                        var relay = puzzle.GetComponentInChildren<BridgeLeverRelay>();
                        Assert.AreEqual(2, relay.Levers.Length);
                        RigLever(relay.Levers[0], true);
                        float until = Time.realtimeSinceStartup + 7f;
                        while (relay.Bridge.Progress < 1 && Time.realtimeSinceStartup < until) yield return null;
                        Assert.AreEqual(1f, relay.Bridge.Progress, "One handle turns the bridge.");
                        RigLever(relay.Levers[1], true);
                        until = Time.realtimeSinceStartup + 7f;
                        while (relay.Bridge.Progress > 0 && Time.realtimeSinceStartup < until) yield return null;
                        Assert.AreEqual(0f, relay.Bridge.Progress, "A matching pair returns the bridge.");
                        Put(relay.Crates[0], relay.Plates[0].GetComponent<Collider>());
                        yield return new WaitForSeconds(.3f);
                        Assert.False(pedestal.Active);
                        Put(relay.Crates[1], relay.Plates[1].GetComponent<Collider>());
                        break;
                }
                float end = Time.realtimeSinceStartup + 4f;
                while ((!pedestal.Active || pedestal.Progress < 1f) && Time.realtimeSinceStartup < end)
                    yield return null;
                Assert.True(pedestal.Active, "The artist solution unlocks floor " + floor);
                Assert.False(PuzzlePedestal.Locks(relic), "The opened pedestal releases floor " + floor);
                Assert.True(RelicRules.Take(game.State.Find(game.LocalId), relic));
            }
        }

        static void TurnToAnswer(WeatherVane vane)
        {
            for (int turns = 0; vane.Heading != vane.Answer && turns < 4; turns++)
                Assert.True(vane.Turn());
            Assert.AreEqual(vane.Answer, vane.Heading);
        }

        static void RigLever(PuzzleLever lever, bool on)
        {
            var rotation = lever.transform.rotation * Quaternion.Euler(on ? 25 : -25, 0, 0);
            var body = lever.Handle.GetComponent<Rigidbody>();
            body.angularVelocity = Vector3.zero;
            body.rotation = rotation;
            body.transform.rotation = rotation;
            Physics.SyncTransforms();
        }

        static void Cell(OrderedCrateRoute route, int i)
        {
            var point = route.Steps[i].position;
            var tile = route.Tiles.OrderBy(t =>
                ActorTuning.Horizontal(t.bounds.center - point).sqrMagnitude).First();
            Set(route.Crate, point, tile.bounds.max.y + .025f);
        }

        static void Put(PhysicsProp box, Collider plate) =>
            Set(box, plate.bounds.center, plate.bounds.max.y + .01f);

        static void Set(PhysicsProp prop, Vector3 center, float bottom)
        {
            var body = prop.Body;
            var bounds = prop.GetComponentInChildren<Collider>().bounds;
            var feetOffset = body.position.y - bounds.min.y;
            var shift = body.position - bounds.center;
            var position = new Vector3(center.x + shift.x, bottom + feetOffset, center.z + shift.z);
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = position;
            body.transform.position = position;
            Physics.SyncTransforms();
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            if (Expedition.I) Expedition.I.Leave();
            yield return null;
        }
    }
}
#endif
