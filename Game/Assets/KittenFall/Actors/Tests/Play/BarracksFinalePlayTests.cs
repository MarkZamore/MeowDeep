
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.AI;
using UnityEngine.TestTools;
using UnityEngine.Video;
using Object = UnityEngine.Object;

namespace MeowDeep.Tests
{
    public sealed class BarracksFinalePlayTests
    {
        [UnityTest]
        public IEnumerator TheDoorWaitsForPickupThenMovesOnlyTheWitnessAfterPlayingTheFilm()
        {
            EncounterRules.TestDisabled = true;
            while (!Expedition.I) yield return null;
            var game = Expedition.I;
            game.Leave();
            yield return Until(() => SceneManager.GetActiveScene().name == "Menu", 10);
            yield return SceneManager.LoadSceneAsync("Floor5");
            yield return null;
            var map = WorldMap.Current;
            var world = game.State;
            var witness = world.Find(game.LocalId);
            var partner = new CrewMember { id = "companion", index = 1, position = map.spawns[1], grounded = true };
            world.crew = new[] { witness, partner };
            var door = FloorDoor.BarracksDoor(map.gameObject.scene);
            Assert.NotNull(door);

            Assert.False(door.Accepts(world, VoiceCommand.Open));
            Assert.That(door.Angle, Is.Zero);
            world.sockets = world.fusedParts = 31;
            Assert.True(RitualRules.Complete(world));
            yield return null;
            Assert.That(world.barracksScene, Is.EqualTo(BarracksScene.Locked));
            yield return new WaitForSeconds(1.5f);

            var relic = Object.FindObjectsByType<Station>(FindObjectsSortMode.None)
                .Single(station => station.kind == StationKind.Key && station.index == 6);
            Aim(witness, relic, map.spawns[0].y);
            game.Interact(witness.id);
            Assert.That(witness.held, Is.EqualTo(6));
            Assert.That(world.barracksScene, Is.EqualTo(BarracksScene.Ready));
            var closed = door.motion.closedLocalRotation;
            yield return Until(() => door.Angle >= .999f &&
                Quaternion.Angle(closed, door.motion.transform.localRotation) >= 89.75f, 4);
            Assert.That(Quaternion.Angle(closed, door.motion.transform.localRotation), Is.EqualTo(90f).Within(.25f));
            Assert.False(door.Accepts(world, VoiceCommand.Close));
            var levers = map.GetComponentsInChildren<FinalLever>();
            foreach (var lever in levers.Take(3)) lever.Toggle();
            yield return null;
            Assert.That(levers.Count(lever => lever.Active), Is.EqualTo(3));
            Assert.False(map.finalReceiver.Active);

            witness.position = BarracksFinale.Approach(door);
            witness.velocity = Vector3.zero;
            witness.grounded = true;
            yield return Until(() => BarracksFinale.Playing(world), 4);
            Assert.That(world.barracksWitness, Is.EqualTo(witness.id));
            Assert.True(ScreenCinema.BlocksInput);
            var witnessBefore = witness.position;
            var partnerBefore = partner.position;
            yield return Until(() => Object.FindObjectsByType<VideoPlayer>(FindObjectsSortMode.None)
                .Any(player => player.clip && player.clip.name == "RatKing" && player.frame >= 2), 10);
            Assert.That(witness.position, Is.EqualTo(witnessBefore));
            Assert.That(partner.position, Is.EqualTo(partnerBefore));

            world.barracksTime = .15f;
            yield return Until(() => world.barracksScene == BarracksScene.Seen, 4);
            Assert.False(ScreenCinema.BlocksInput);
            Assert.That(witness.position.x, Is.GreaterThan(door.NavigationOpening.max.x + .3f));
            Assert.That(partner.position, Is.EqualTo(partnerBefore));
            Assert.That(witness.held, Is.EqualTo(6));
            Assert.True(levers.All(lever => !lever.Active));
            Assert.That(door.Angle, Is.EqualTo(1f).Within(.001f));
            witness.position = BarracksFinale.Approach(door);
            yield return null;
            Assert.That(world.barracksScene, Is.EqualTo(BarracksScene.Seen));
            foreach (var lever in levers.Where(lever => lever.GetComponent<Station>().index is 1 or 4 or 5))
                lever.Toggle();
            yield return Until(() => map.finalReceiver.Active, 2);
        }

        static IEnumerator Until(Func<bool> finished, float seconds)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!finished() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.True(finished(), "The expected Barracks state did not arrive.");
        }

        static void Aim(CrewMember cat, Station station, float floorY)
        {
            var point = station.GetComponentInChildren<Collider>().bounds.center;
            for (int ring = 0; ring < 3; ++ring)
            for (int side = 0; side < 24; ++side)
            {
                var radial = Quaternion.Euler(0, side * 15f, 0) * Vector3.forward;
                var place = new Vector3(point.x, floorY + .2f, point.z) + radial * (1.1f + .4f * ring);
                if (!NavMesh.SamplePosition(place, out var ground, .5f, NavMesh.AllAreas)) continue;
                cat.position = ground.position;
                cat.velocity = Vector3.zero;
                var aim = Quaternion.LookRotation(point - CrewMotion.Eyes(cat)).eulerAngles;
                cat.yaw = aim.y;
                cat.pitch = Mathf.DeltaAngle(0, aim.x);
                if (CrewMotion.Aim(cat) == station) return;
            }
            Assert.Fail("The combined artifact cannot be reached.");
        }

        [UnityTearDown]
        public IEnumerator Leave()
        {
            EncounterRules.TestDisabled = false;
            Expedition.I?.Leave();
            yield return Until(() => SceneManager.GetActiveScene().name == "Menu", 10);
        }
    }
}
#endif
