#if UNITY_EDITOR
using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace MeowDeep.Tests
{
    public sealed class LiftCutscenePlayTests
    {
        Keyboard keyboard;

        [UnityTest] public IEnumerator Floor1ReturnPlaysAtTheReceivingRoom() => ReturnToLift(1);
        [UnityTest] public IEnumerator Floor3ReturnPlaysAtTheReceivingRoom() => ReturnToLift(3);

        IEnumerator ReturnToLift(int floor)
        {
            EncounterRules.TestDisabled = true;
            while (!Expedition.I) yield return null;
            var game = Expedition.I;
            game.Leave();
            yield return Until(() => SceneManager.GetActiveScene().name == "Menu", "main menu");
            yield return SceneManager.LoadSceneAsync($"Floor{floor}");
            yield return null;
            var world = game.State;
            var map = WorldMap.Current;
            var doorway = map.LiftReturnDoors[0];
            var opening = doorway.NavigationOpening;
            var inward = FloorCutscene.Inward(opening, map.handIn);
            var actor = world.Find(game.LocalId);
            var approach = new Vector3(opening.center.x, opening.min.y, opening.center.z) - inward * .66f;
            Assert.True(NavMesh.SamplePosition(approach, out var pad, .30f, NavMesh.AllAreas));
            actor.position = pad.position + Vector3.up * .025f;
            actor.velocity = Vector3.zero;
            actor.grounded = true;
            doorway.Obey(world, VoiceCommand.Open, actor);
            yield return Until(() => Mathf.Abs(doorway.Angle) > .8f, "room doorway open");

            var outside = actor.position;
            float yaw = Quaternion.LookRotation(inward).eulerAngles.y;
            keyboard = InputSystem.AddDevice<Keyboard>();
            void Walk()
            {
                ActorStage.Face(yaw);
                keyboard.MakeCurrent();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            }
            void Stop() => InputSystem.QueueStateEvent(keyboard, new KeyboardState());

            Walk();
            for (int i = 0; i < 60 && Vector3.Dot(actor.position - opening.center, inward) <= 0f; i++)
                yield return new WaitForFixedUpdate();
            Stop();
            yield return null;
            Assert.That(Vector3.Dot(actor.position - opening.center, inward), Is.GreaterThan(0f),
                $"Floor {floor}, {doorway.name}, pose {actor.position}, last input {actor.lastInput}, host {game.IsHost}, reaction {actor.reaction}");
            Assert.That(world.cutscenePhase, Is.EqualTo(FloorCutscenePhase.Locked));

            actor.position = outside;
            actor.velocity = Vector3.zero;
            actor.grounded = true;
            var artifact = Array.Find(world.items, item => item.id == floor);
            Assert.True(RelicRules.Take(actor, artifact));
            FloorCutscene.ArmLift(world, floor);
            var beforeMode = Physics.simulationMode;
            Walk();
            for (int i = 0; i < 90 && !FloorCutscene.Playing(world); i++)
                yield return new WaitForFixedUpdate();
            Stop();
            Assert.True(FloorCutscene.Playing(world), $"Floor {floor}");
            Assert.AreEqual(actor.id, world.cutsceneWitness);
            Assert.AreEqual(SimulationMode.Script, Physics.simulationMode);
            Assert.AreEqual(Vector3.zero, ActorTuning.Horizontal(actor.velocity));
            var feet = actor.position;
            float carryTime = actor.carryElapsed;
            yield return new WaitForSeconds(.25f);
            Assert.AreEqual(feet, actor.position);
            Assert.AreEqual(carryTime, actor.carryElapsed);
            Assert.AreEqual(floor, actor.held);
            world.cutsceneTime = .15f;
            yield return Until(() => GameScreen.LiftSubtitle == FloorCutscene.Thought(floor), "carrier's line");
            Assert.AreEqual(beforeMode, Physics.simulationMode);
            Assert.That(Vector3.Distance(feet, actor.position), Is.LessThan(.1f));
            Assert.True(RelicRules.Offer(world, actor, artifact));
            Assert.True(world.exitOpen);
        }

        static IEnumerator Until(Func<bool> ready, string context)
        {
            float until = Time.realtimeSinceStartup + 10f;
            while (!ready() && Time.realtimeSinceStartup < until) yield return null;
            Assert.True(ready(), context);
        }

        [UnityTearDown]
        public IEnumerator Leave()
        {
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            EncounterRules.TestDisabled = false;
            Expedition.I?.Leave();
            yield return Until(() => SceneManager.GetActiveScene().name == "Menu", "cleanup");
        }
    }
}
#endif
