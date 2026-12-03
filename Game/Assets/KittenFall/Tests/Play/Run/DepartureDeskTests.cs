#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace MeowDeep.Tests
{
    public sealed class DepartureDeskTests
    {
        string userData;
        RunStore disk;
        Expedition Session => Expedition.I;
        CrewMember Local => Session.State.Find(Session.LocalId);

        static IEnumerator Until(Func<bool> condition)
        {
            double limit = Time.realtimeSinceStartupAsDouble + 40;
            while (!condition() && Time.realtimeSinceStartupAsDouble < limit) yield return null;
            Assert.True(condition(), "Timed out waiting for the local game.");
        }

        [UnitySetUp] public IEnumerator AtDesk()
        {
            userData = Path.Combine(Path.GetTempPath(), "MeowDeep-play-" + Guid.NewGuid().ToString("N"));
            RunStore.TestUserDataOverride = userData;
            disk = new RunStore(userData, true);
            yield return Until(() => Expedition.I != null);
            Session.Leave();
            yield return Until(() => SceneManager.GetActiveScene().name == "Menu");
            Session.TestMode = true;
            Session.HostReady("test-host", "Рысь");
            yield return Until(() => SceneManager.GetActiveScene().name == "Lobby" && !Session.State.transitioning);
        }

        [UnityTearDown] public IEnumerator BackInMenu()
        {
            if (Session != null) Session.Leave();
            yield return Until(() => SceneManager.GetActiveScene().name == "Menu");
            RunStore.TestUserDataOverride = null;
            if (userData != null && Directory.Exists(userData)) Directory.Delete(userData, true);
        }

        // These targeted cases prepare the actor just in front of the actual station collider.
        // Interaction, the raycast, countdown, and revision checks all use the live game handlers.
        void UseCube()
        {
            var all = UnityEngine.Object.FindObjectsByType<Station>(FindObjectsSortMode.None);
            var target = Array.Find(all, station => station.kind == StationKind.Cube);
            Assert.NotNull(target);
            var collider = target.GetComponentInChildren<Collider>();
            Assert.NotNull(collider);
            Physics.SyncTransforms();
            foreach (var side in new[] { Vector3.back, Vector3.left, Vector3.right, Vector3.forward })
            {
                var center = collider.bounds.center;
                Local.position = center + side * 1.6f - Vector3.up * 1.10f;
                Local.yaw = Quaternion.LookRotation(-side).eulerAngles.y;
                Local.pitch = 0;
                if (CrewMotion.Aim(Local) != target) continue;
                Session.Interact(Local.id);
                return;
            }
            Assert.Fail("The cube cannot be activated by aiming at its collider.");
        }

        [UnityTest] public IEnumerator CancelAndStaleReplacementPreserveSavedSlot()
        {
            var old = disk.Save(disk.Read(1), RunCheckpoint.AtEntry(2, 1, 1, Session.State.crew));
            Assert.AreEqual(SlotCondition.Active, Session.Slot(1).status);
            Assert.False(Session.SelectSlot(1, 1, false, false));
            Assert.True(Session.SelectSlot(1, 1, false, true));
            UseCube();
            Assert.AreEqual(20f, Session.State.countdown);
            UseCube();
            Assert.Less(Session.State.countdown, 0);
            Assert.True(disk.Read(1).SameVersion(old));
            UseCube();
            var replacement = disk.Save(old, RunCheckpoint.AtEntry(3, 1, 3, Session.State.crew));
            Session.State.countdown = .005f;
            yield return Until(() => Session.State.countdown < 0);
            Assert.AreEqual("Lobby", Session.State.scene);
            Assert.AreEqual(0, Session.State.slot);
            Assert.True(disk.Read(1).SameVersion(replacement));
        }

        [UnityTest] public IEnumerator ResumePreservesCasualtyAndNextEntryRevivesIt()
        {
            Assert.True(Session.Admit("test-guest", "Уголёк", out var reason), reason);
            var health = new[] {
                new CrewMember { id = Local.id, hp = 65 }, new CrewMember { id = "test-guest", hp = 0 }
            };
            disk.Save(disk.Read(1), RunCheckpoint.AtEntry(4, 1, 7, health));
            Assert.True(Session.SelectSlot(1, 1, true, false));
            UseCube();
            Session.State.countdown = .005f;
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor4" && !Session.State.transitioning);
            Assert.AreEqual(65, Local.hp);
            Assert.AreEqual(0, Session.State.Find("test-guest").hp);
            Session.State.exitOpen = true;
            Session.State.delivered |= 8;
            Local.position = WorldMap.Current.exit;
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor5" && !Session.State.transitioning);
            Assert.AreEqual(65, Local.hp);
            Assert.AreEqual(100, Session.State.Find("test-guest").hp);
            var checkpoint = JsonUtility.FromJson<RunCheckpoint>(File.ReadAllText(Path.Combine(userData, "test-runs", "slot-1.json")));
            Assert.AreEqual(5, checkpoint.floor);
            Assert.AreEqual(15, checkpoint.delivered);
            Assert.AreEqual(65, checkpoint.HealthFor(Local.id));
            Assert.AreEqual(100, checkpoint.HealthFor("test-guest"));
        }
    }
}
#endif
