
#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.AI;
using UnityEngine.TestTools;

namespace MeowDeep.Tests
{
    public sealed class NavigationTrailPlayTests
    {
        [UnityTest]
        public IEnumerator AuthoredFloorsHaveRoutesForTheKeyAndRelicSequence()
        {
            while (!Expedition.I) yield return null;
            var game = Expedition.I;
            var goals = new List<TrailGoal>();
            var route = new NavigationRoute();
            for (int floor = 1; floor <= 5; floor++)
            {
                game.Leave();
                yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "Menu");
                yield return SceneManager.LoadSceneAsync("Floor" + floor);
                yield return null;
                var world = WorldMap.Current;
                var state = game.State;
                var actor = state.Find(game.LocalId);
                state.difficulty = 2;
                ChestRules.Layout(state, world);
                var gate = world.GetComponentsInChildren<FloorDoor>().Single(door => door.gate);
                var bridge = world.GetComponentInChildren<PuzzleBridge>();

                TrailGoal found = default;
                Assert.That(NavigationTrail.Available(world, state));
                Find(TrailTarget.Chest, world.spawns[0]);
                Find(TrailTarget.Chest, world.spawns[4]);
                Assert.That(ChestRules.KeyAt(state, found.index), Is.GreaterThanOrEqualTo(0));
                Assert.That(found.index, Is.Not.EqualTo(state.mimicChestIndex));

                state.keyChests = KeyRules.Both;
                state.loot = new[] { new Loot { id = 42, kind = LootKinds.GateKey, tag = "0", position = world.spawns[2] } };
                Find(TrailTarget.DroppedKey, world.spawns[0]);
                state.loot = System.Array.Empty<Loot>();
                actor.quickSlots[0] = KeyRules.Key(0);
                var approach = world.spawns[0];
                if (floor is 3 or 4)
                {
                    NavigationGoals.Collect(world, state, actor, gate, goals);
                    bool eastRoute = route.Find(world, state, actor, gate, bridge, goals, out var approachGoal, out _);
                    if (floor == 3 || !eastRoute || approachGoal.target == TrailTarget.Climb)
                    {
                        Find(TrailTarget.Climb, approach);
                        string name = floor == 3 ? "F03_floor_0342" : "F04_static_0052";
                        var sill = world.GetComponentsInChildren<Collider>().Single(part => part.name == name);
                        var farSide = sill.bounds.center + (floor == 3 ? Vector3.left : Vector3.forward) * 1.5f;
                        farSide.y = approach.y;
                        Assert.True(NavMesh.SamplePosition(farSide, out var far, .7f, NavMesh.AllAreas));
                        approach = far.position;
                    }
                }
                Find(TrailTarget.Gate, approach);
                if (floor == 1)
                    foreach (var spawn in world.spawns) Find(TrailTarget.Gate, spawn);
                state.gateKeys = KeyRules.Both;
                yield return new WaitForSeconds(.65f);

                if (floor < 5)
                {
                    Find(TrailTarget.Puzzle, approach);
                    Assert.That(PuzzlePedestal.ReleaseAll(world.gameObject.scene), Is.EqualTo(1));
                    yield return new WaitForSeconds(1.6f);
                    Find(TrailTarget.Relic, approach);
                    if (bridge)
                    {
                        var plates = world.transform.Find("Layout/Room puzzle").GetComponentsInChildren<PressurePlate>();
                        var islandGoals = new List<TrailTarget>();
                        foreach (var plate in plates)
                        {
                            actor.position = plate.transform.position + Vector3.up * .08f;
                            NavigationGoals.Collect(world, state, actor, gate, goals);
                            Assert.That(route.Find(world, state, actor, gate, bridge, goals, out var islandGoal, out _),
                                $"Floor {floor}, from island {actor.position}.");
                            islandGoals.Add(islandGoal.target);
                            Assert.That(route.UsedBridge, Is.EqualTo(islandGoal.target == TrailTarget.Relic),
                                $"Floor {floor}, from island {actor.position}: {islandGoal.target}.");
                        }
                        CollectionAssert.AreEquivalent(new[] { TrailTarget.Relic, TrailTarget.BridgeBank }, islandGoals);
                    }
                }
                else
                {
                    Find(TrailTarget.Relic, world.spawns[0]);
                    actor.held = found.index;
                    Find(TrailTarget.Socket, world.spawns[0]);
                    actor.held = 0;
                    state.sockets = state.fusedParts = 31;
                    Find(TrailTarget.Ritual, world.spawns[0]);
                    Assert.That(found.thought, Is.Zero);
                    state.ritual = RitualRules.Chanting;
                    Find(TrailTarget.Ritual, world.spawns[0]);
                    Assert.That(found.thought, Is.EqualTo(1));
                    RitualRules.Complete(state);
                    Find(TrailTarget.Relic, world.spawns[0]);
                }

                int relic = floor == 5 ? 6 : floor;
                var finishFrom = world.spawns[0];
                actor.held = relic;
                state.items.Single(i => i.id == relic).owner = actor.id;
                if (floor == 3)
                {
                    Find(TrailTarget.Plank, approach);
                    var plank = world.GetComponentsInChildren<PhysicsProp>().Single(prop => prop.Beam);
                    var box = plank.GetComponentInChildren<BoxCollider>();
                    var pit = world.pits.Single().bounds;
                    var across = pit.size.x < pit.size.z ? Vector3.right : Vector3.forward;
                    var turn = Quaternion.FromToRotation(box.size.z >= box.size.x ? Vector3.forward : Vector3.right, across);
                    var middle = pit.center;
                    middle.y = world.spawns[0].y;
                    if (across == Vector3.right) middle.z = box.bounds.center.z;
                    else middle.x = box.bounds.center.x;
                    var position = middle - turn * new Vector3(box.center.x, 0f, box.center.z);
                    plank.Body.position = position;
                    plank.Body.rotation = turn;
                    plank.transform.SetPositionAndRotation(position, turn);
                    Physics.SyncTransforms();
                    Find(TrailTarget.HandIn, approach);
                    Assert.That(route.UsedPlank, Is.EqualTo(plank.transform));
                }
                if (floor == 5)
                {
                    Assert.True(BarracksFinale.BeginPickup(state, relic));
                    Find(TrailTarget.BarracksDoor, world.spawns[0]);
                    state.cutsceneWitness = actor.id;
                    state.cutscenePhase = FloorCutscenePhase.Seen;
                    yield return new WaitForSeconds(.75f);
                    Assert.True(BarracksFinale.FindLanding(FloorDoor.BarracksDoor(world.gameObject.scene), world, out finishFrom));
                    Find(TrailTarget.FinalLevers, finishFrom);
                    foreach (var lever in world.GetComponentsInChildren<FinalLever>())
                        if (lever.GetComponent<Station>().index is 1 or 4 or 5) lever.Toggle();
                    Mechanism.Simulate(state, world.gameObject.scene, Time.fixedDeltaTime);
                }
                Find(TrailTarget.HandIn, finishFrom);
                if (floor < 5)
                {
                    state.exitOpen = true;
                    Find(TrailTarget.Exit, finishFrom);
                }

                void Find(TrailTarget expected, Vector3 from)
                {
                    actor.position = from;
                    NavigationGoals.Collect(world, state, actor, gate, goals);
                    Assert.That(route.Find(world, state, actor, gate, bridge, goals, out found, out var points),
                        $"Floor {floor}, {expected}, from {from}. " +
                        string.Join("; ", goals.Select(goal => $"{goal.target} at {goal.point}")));
                    Assert.That(found.target, Is.EqualTo(expected), $"Floor {floor}, from {from}");
                    Assert.That(points.Length, Is.GreaterThanOrEqualTo(2));
                }
            }
        }

        [UnityTest]
        public IEnumerator TheLobbyCannotActivateTheTrail()
        {
            Expedition.I.Leave();
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "Menu");
            yield return SceneManager.LoadSceneAsync("Lobby");
            yield return null;
            Assert.False(NavigationTrail.Available(WorldMap.Current, Expedition.I.State));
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
