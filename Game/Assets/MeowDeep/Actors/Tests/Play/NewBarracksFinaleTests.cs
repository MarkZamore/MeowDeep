#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace MeowDeep.Tests
{
    public sealed class NewBarracksFinaleTests
    {
        [UnityTest, Timeout(180000)]
        public IEnumerator ThePhysicalCombinationGatesSubmissionAndCompletesTheRunOnTheSpot()
        {
            string dir = Path.Combine(Application.temporaryCachePath, "BarracksFinale", Guid.NewGuid().ToString("N"));
            GameSettings.UseTestDirectory(dir);
            RunStore.TestUserDataOverride = dir;
            EncounterRules.TestDisabled = true;
            yield return SceneManager.LoadSceneAsync("Menu");
            ScreenCinema.Cancel();
            var game = Expedition.I;
            game.Leave();
            game.TestMode = true;
            game.Solo();
            yield return WaitFor("Lobby");

            var disk = new RunStore(dir, true);
            var entry = disk.Read(1);
            disk.Save(entry, RunCheckpoint.AtEntry(5, 1, 15, game.State.crew));
            Assert.True(game.SelectSlot(1, 1, true, false), game.Message);
            Assert.True(game.Depart(), game.Message);
            yield return WaitFor("Floor5");

            var map = WorldMap.Current;
            var receiver = map.finalReceiver.GetComponent<Station>();
            var levers = map.GetComponentsInChildren<FinalLever>()
                .ToDictionary(lever => lever.GetComponent<Station>().index);
            Assert.AreEqual(6, levers.Count);
            var cat = game.State.Find(game.LocalId);
            var incubator = map.GetComponentsInChildren<Incubator>().Single();
            cat.coins = 2;
            Assert.True(Aim(cat, incubator.GetComponent<Station>()));
            game.Interact(cat.id);
            Assert.True(cat.rebirthPaid);
            Assert.That(cat.coins, Is.EqualTo(1));
            game.Damage(cat.id, 100);
            Assert.Zero(cat.hp);
            float reviveBy = Time.realtimeSinceStartup + 10f;
            while (cat.hp == 0 && Time.realtimeSinceStartup < reviveBy) yield return null;
            Assert.That(cat.hp, Is.EqualTo(100));
            Assert.That(Vector3.Distance(cat.position, incubator.Cradle), Is.LessThan(.35f));

            game.State.gateKeys = KeyRules.Both;
            game.State.gateOpen = true;
            game.State.sockets = 31;
            game.State.fusedParts = 31;
            var relic = game.State.items.Single(r => r.id == 6);
            relic.active = true;
            Assert.True(RelicRules.Take(cat, relic));
            Assert.True(Aim(cat, receiver), "The closed receiver still has a visible inspection target.");
            game.Interact(cat.id);
            Assert.AreEqual(6, cat.held);
            Assert.False(game.State.exitOpen);

            foreach (int number in new[] { 5, 1, 4, 6 })
            {
                Assert.True(Aim(cat, levers[number].GetComponent<Station>()), $"Aim at lever {number}");
                game.Interact(cat.id);
                yield return new WaitForSeconds(.1f);
                Assert.True(levers[number].Active);
            }
            Assert.False(map.finalReceiver.Active);
            Assert.True(Aim(cat, receiver));
            game.Interact(cat.id);
            Assert.AreEqual(6, cat.held);

            Assert.True(Aim(cat, levers[6].GetComponent<Station>()));
            game.Interact(cat.id);
            yield return new WaitForSeconds(.1f);
            Assert.True(map.finalReceiver.Active);
            Assert.True(map.finalReceiver.transform.Find("Halo").gameObject.activeSelf);
            Assert.True(Aim(cat, levers[4].GetComponent<Station>()));
            game.Interact(cat.id);
            yield return new WaitForSeconds(.1f);
            Assert.False(map.finalReceiver.Active);
            Assert.False(map.finalReceiver.transform.Find("Halo").gameObject.activeSelf);
            Assert.True(Aim(cat, levers[4].GetComponent<Station>()));
            game.Interact(cat.id);
            yield return new WaitForSeconds(.1f);
            Assert.True(map.finalReceiver.Active);

            Assert.True(Aim(cat, receiver));
            game.Interact(cat.id);
            Assert.True(game.State.exitOpen);
            Assert.Zero(cat.held);
            float until = Time.realtimeSinceStartup + 5f;
            while (!game.State.finale && Time.realtimeSinceStartup < until) yield return null;
            Assert.True(game.State.finale, "Offering launches the finale without walking into the portal.");
            yield return WaitFor("Lobby");
            Assert.AreEqual(1, game.State.victory);
            Assert.AreEqual(2, game.Unlocked);
            Assert.True(game.Slot(1).Available, "Victory frees the slot immediately.");
            Assert.True(game.SelectSlot(1, 2, false, false), game.Message);
        }

        static bool Aim(CrewMember cat, Station station)
        {
            var bounds = station.GetComponentInChildren<Collider>().bounds;
            foreach (var r in new[] { 1.32f, .9f, 1.65f })
                for (int angle = 0; angle < 360; angle += 15)
                {
                    var near = bounds.center + Quaternion.Euler(0, angle, 0) * Vector3.forward * r;
                    near.y = .03f;
                    if (!NavMesh.SamplePosition(near, out var ground, .23f, NavMesh.AllAreas) ||
                        Vector3.Distance(ground.position, near) > .23f) continue;
                    cat.position = ground.position;
                    var look = Quaternion.LookRotation(bounds.center - CrewMotion.Eyes(cat)).eulerAngles;
                    cat.yaw = look.y;
                    cat.pitch = Mathf.DeltaAngle(0, look.x);
                    if (CrewMotion.Aim(cat) == station) return true;
                }
            return false;
        }

        static IEnumerator WaitFor(string scene)
        {
            float limit = Time.realtimeSinceStartup + 85f;
            while (SceneManager.GetActiveScene().name != scene || Expedition.I.State.transitioning || ScreenCinema.BlocksInput)
            {
                Assert.Less(Time.realtimeSinceStartup, limit, "Waiting for " + scene);
                yield return null;
            }
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            if (Expedition.I) Expedition.I.Leave();
            ScreenCinema.Cancel();
            EncounterRules.TestDisabled = false;
            RunStore.TestUserDataOverride = null;
            GameSettings.UseTestDirectory(null);
            yield return null;
        }
    }
}
#endif
