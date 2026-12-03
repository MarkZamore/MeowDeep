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
        // The raycast, the panel request, and the revision checks all use the live game handlers.
        bool AimAt(StationKind kind)
        {
            var all = UnityEngine.Object.FindObjectsByType<Station>(FindObjectsSortMode.None);
            var target = Array.Find(all, station => station.kind == kind);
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
                if (CrewMotion.Aim(Local) == target) return true;
            }
            return false;
        }

        [UnityTest] public IEnumerator ShopStandOpensTheShopPanel()
        {
            Assert.True(AimAt(StationKind.Shop), "The shop cannot be reached by aiming at its collider.");
            Session.Submit(new PilotInput { interact = true, yaw = Local.yaw, pitch = Local.pitch });
            yield return Until(() => GameScreen.CurrentPage == "Shop");
            Assert.AreEqual("Lobby", Session.State.scene);
            Assert.That(ShopCatalog.Items, Is.Not.Empty);
        }

        [UnityTest] public IEnumerator WardrobeTilePreviewsFurAndStepsOffOnClose()
        {
            var map = WorldMap.Current;
            Local.position = map.color + Vector3.up * .05f;
            Local.velocity = Vector3.zero;
            yield return Until(() => GameScreen.CurrentPage == "Colors");
            Assert.True(GameScreen.WardrobeOpen);
            Session.ChooseColor(1);
            Assert.AreEqual(1, Local.color);
            Session.LeaveWardrobe();
            yield return Until(() => new Vector2(Local.position.x - map.color.x, Local.position.z - map.color.z).magnitude > 2f);
            Assert.AreEqual(1, Local.color);
            Assert.AreEqual("Lobby", Session.State.scene);
        }

        [UnityTest] public IEnumerator StaleReplacementPreservesSavedSlot()
        {
            var old = disk.Save(disk.Read(1), RunCheckpoint.AtEntry(2, 1, 1, Session.State.crew));
            Assert.AreEqual(SlotCondition.Active, Session.Slot(1).status);
            Assert.False(Session.SelectSlot(1, 1, false, false));
            Assert.AreEqual("Lobby", Session.State.scene);
            Assert.True(disk.Read(1).SameVersion(old));
            // Another process replaces the save after the desk showed it. The launch must be refused.
            var replacement = disk.Save(old, RunCheckpoint.AtEntry(3, 1, 3, Session.State.crew));
            Assert.False(Session.SelectSlot(1, 1, false, true));
            yield return null;
            Assert.AreEqual("Lobby", Session.State.scene);
            Assert.False(Session.State.transitioning);
            Assert.AreEqual(0, Session.State.slot);
            Assert.True(disk.Read(1).SameVersion(replacement));
        }

        [UnityTest] public IEnumerator NewRunStartsAtOnceWithTheWholeLobby()
        {
            Assert.True(Session.Admit("test-guest", "Уголёк", out var reason), reason);
            Assert.True(Session.SelectSlot(1, 1, false, false));
            Assert.True(Session.State.transitioning);
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor1" && !Session.State.transitioning);
            Assert.AreEqual(2, Session.State.crew.Length);
            Assert.AreEqual(100, Session.State.Find("test-guest").hp);
            Assert.AreEqual(1, disk.Read(1).floor);
        }

        [UnityTest] public IEnumerator ResumePreservesCasualtyAndNextEntryRevivesIt()
        {
            Assert.True(Session.Admit("test-guest", "Уголёк", out var reason), reason);
            var health = new[] {
                new CrewMember { id = Local.id, hp = 65 }, new CrewMember { id = "test-guest", hp = 0 }
            };
            disk.Save(disk.Read(1), RunCheckpoint.AtEntry(4, 1, 7, health));
            Assert.True(Session.SelectSlot(1, 1, true, false));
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
