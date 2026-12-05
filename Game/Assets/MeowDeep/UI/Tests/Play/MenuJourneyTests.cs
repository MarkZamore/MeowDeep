#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace MeowDeep.Tests
{
    public sealed class MenuJourneyTests
    {
        Keyboard keys, original;
        string testDirectory;
        [UnitySetUp]
        public IEnumerator Boot()
        {
            testDirectory=Path.Combine(Application.temporaryCachePath,"MeowDeep-Menu-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(testDirectory);
            File.WriteAllText(Path.Combine(testDirectory,"settings.json"),"{\"playerName\":\"Рысь\",\"setupVersion\":"+GameScreen.SetupVersion+"}");
            GameSettings.UseTestDirectory(testDirectory);
            original=Keyboard.current;
            keys=InputSystem.AddDevice<Keyboard>();
            yield return SceneManager.LoadSceneAsync("Intro");
            yield return null;
        }
        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (keys!=null && keys.added) InputSystem.RemoveDevice(keys);
            if (original!=null && original.added) original.MakeCurrent();
            if (Expedition.I!=null && WorldMap.Current) Expedition.I.Leave();
            yield return null;
            GameSettings.UseTestDirectory(null);
            Directory.Delete(testDirectory,true);
        }
        IEnumerator Tap(Key key)
        {
            InputSystem.QueueStateEvent(keys,new KeyboardState(key));
            yield return null; yield return null;
            InputSystem.QueueStateEvent(keys,new KeyboardState());
            yield return null; yield return null;
        }
        IEnumerator AwaitPage(string name)
        {
            float limit=Time.realtimeSinceStartup+15;
            while ((GameScreen.CurrentPage!=name || ScreenCinema.BlocksInput) && Time.realtimeSinceStartup<limit)
                yield return null;
            Assert.AreEqual(name,GameScreen.CurrentPage);
            Assert.IsFalse(ScreenCinema.BlocksInput);
            yield return null;
        }

        IEnumerator ConfirmSuggestedName()
        {
            yield return Tap(Key.Escape);
            yield return AwaitPage("Name");
            Assert.AreEqual("Рысь",GameSettings.Data.playerName);
            Assert.IsFalse(GameSettings.Data.nameConfirmed);
            yield return Tap(Key.Enter);
            yield return Tap(Key.Enter);
            yield return AwaitPage("Main");
            Assert.IsTrue(GameSettings.Data.nameConfirmed);
        }
        [UnityTest]
        public IEnumerator IntroEscapeIsConsumedAndAllFiveMenuActionsCanReceiveKeyboardFocus()
        {
            yield return ConfirmSuggestedName();
            Assert.AreEqual("Menu",SceneManager.GetActiveScene().name);
            Assert.AreEqual("home0",GameScreen.CurrentFocus);
            for(int i=1;i<=4;i++)
            {
                yield return Tap(Key.DownArrow);
                Assert.AreEqual("home"+i,GameScreen.CurrentFocus);
            }
            yield return Tap(Key.Enter);
            Assert.AreEqual("Quit",GameScreen.CurrentPage);
            yield return Tap(Key.Escape);
            Assert.AreEqual("Main",GameScreen.CurrentPage);
        }

        [UnityTest]
        public IEnumerator HoverPlaysTheLeadCatsEmoteOnceAndRearmsOnReentry()
        {
            yield return ConfirmSuggestedName();
            var originalMouse = Mouse.current;
            var mouse = InputSystem.AddDevice<Mouse>();
            var lead = Camera.main.GetComponent<MenuArrival>().lead.GetComponentInChildren<Animator>();
            var theme = GuildInterface.Current;
            IEnumerator Move(Vector2 position)
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = position });
                yield return null;
                yield return null;
            }
            IEnumerator Hover(int row, string state)
            {
                var rect = theme.firstButton;
                rect.y += row * theme.buttonSpacing;
                yield return Move(new Vector2(rect.center.x * Screen.width, (1 - rect.center.y) * Screen.height));
                float deadline = Time.realtimeSinceStartup + 2;
                while (!lead.GetCurrentAnimatorStateInfo(0).IsName(state) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.IsTrue(lead.GetCurrentAnimatorStateInfo(0).IsName(state), "Expected " + state + " on button " + row);
            }
            try
            {
                yield return Move(Vector2.zero);
                yield return Hover(0, "Joy");
                var head = lead.GetComponentInParent<ActorRagdollRig>().head;
                var joyPose = head.localRotation;
                yield return new WaitForSecondsRealtime(.55f);
                Assert.Greater(Quaternion.Angle(joyPose, head.localRotation), .5f);
                yield return Hover(4, "Sad");
                yield return new WaitForSecondsRealtime(4.2f);
                Assert.IsTrue(lead.GetCurrentAnimatorStateInfo(0).IsName("Idle"));
                yield return Move(Vector2.zero);
                yield return Hover(4, "Sad");
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                if (originalMouse != null && originalMouse.added) originalMouse.MakeCurrent();
            }
        }

        [UnityTest]
        public IEnumerator IndependentSoloActionOpensTheThreeDimensionalLobby()
        {
            yield return ConfirmSuggestedName();
            var shot = Camera.main.GetComponent<MenuArrival>();
            Assert.NotNull(shot);
            var coats = new System.Collections.Generic.HashSet<Material>();
            foreach (var cat in new[] { shot.lead.gameObject, shot.left, shot.right })
            {
                var appearance = cat.GetComponent<CatAppearance>();
                var fur = System.Array.Find(cat.GetComponentsInChildren<SkinnedMeshRenderer>(),
                    mesh => mesh.name == "Body").sharedMaterial;
                CollectionAssert.Contains(appearance.coats, fur);
                Assert.IsTrue(coats.Add(fur), "Each menu kitten should wear a different wardrobe coat.");
            }
            var spawn = shot.spawn.position;
            var yaw = shot.spawn.eulerAngles.y;
            var camera = Camera.main;
            var opening = camera.transform.position;
            yield return Tap(Key.DownArrow);
            yield return Tap(Key.DownArrow);
            yield return Tap(Key.Enter);
            Assert.IsTrue(ScreenCinema.BlocksInput);
            bool passed = false;
            bool straightApproach = false;
            float deadline = Time.realtimeSinceStartup + 25;
            while (shot && Time.realtimeSinceStartup < deadline)
            {
                if (!shot.left.activeSelf)
                {
                    Assert.IsFalse(shot.right.activeSelf);
                    Assert.IsTrue(shot.lead.gameObject.activeSelf);
                    Assert.Greater(Vector3.Distance(opening, camera.transform.position), 2);
                    var offset = shot.spawn.InverseTransformPoint(camera.transform.position);
                    if (offset.z > -1.25f && offset.z < -.40f)
                    {
                        Assert.That(Mathf.Abs(offset.x), Is.LessThan(.005f), "Final approach must stay on the spine.");
                        Assert.That(Vector3.Angle(camera.transform.forward, shot.spawn.forward), Is.LessThan(.1f));
                        straightApproach = true;
                    }
                    passed = true;
                }
                yield return null;
            }
            Assert.IsTrue(passed, "The camera must pass between the lead and right kitten before the cut.");
            Assert.IsTrue(straightApproach, "The camera must approach the back of the head directly.");
            yield return AwaitPage("Play");
            Assert.AreEqual("Lobby",SceneManager.GetActiveScene().name);
            Assert.IsNotNull(WorldMap.Current);
            Assert.That(Vector3.Distance(spawn, WorldMap.Current.spawns[0]), Is.LessThan(.04f));
            Assert.That(new Vector2(spawn.x, spawn.z).magnitude, Is.LessThan(.01f));
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(yaw, Camera.main.transform.eulerAngles.y)), Is.LessThan(1));
            Assert.That(Camera.main.fieldOfView, Is.EqualTo(ActorTuning.PlayerFieldOfView));
            Assert.IsTrue(Expedition.I.IsSolo);
        }

        [UnityTest]
        public IEnumerator EscapeSkipsTheLobbyFlightAndLeavesThePlayerInControl()
        {
            yield return ConfirmSuggestedName();
            yield return Tap(Key.DownArrow);
            yield return Tap(Key.DownArrow);
            yield return Tap(Key.Enter);
            Assert.True(ScreenCinema.BlocksInput);
            Assert.AreEqual("Menu", SceneManager.GetActiveScene().name);
            float skipAt = Time.realtimeSinceStartup;
            yield return Tap(Key.Escape);
            yield return AwaitPage("Play");
            Assert.AreEqual("Lobby", SceneManager.GetActiveScene().name);
            Assert.Less(Time.realtimeSinceStartup - skipAt, 3f, "Esc should cut the flight before the camera completes its path.");
            Assert.False(ScreenCinema.BlocksInput);
        }

        [UnityTest]
        public IEnumerator RunReportOpensOnceInTheLobbyAndClosesBackToPlay()
        {
            yield return ConfirmSuggestedName();
            yield return Tap(Key.DownArrow);
            yield return Tap(Key.DownArrow);
            yield return Tap(Key.Enter);
            yield return Tap(Key.Escape);
            yield return AwaitPage("Play");
            for (int i = 0; i < 5; i++) yield return null;
            Assert.AreEqual("Play", GameScreen.CurrentPage, "A report from before the session must not open.");
            var state = Expedition.I.State;
            state.report = new RunReport
            {
                number = state.report.number + 1, won = false, difficulty = 2, floor = 3,
                tally = new RunTally { seconds = 754, chests = 5, coins = 3, stuns = 2, falls = 1 }
            };
            yield return AwaitPage("Report");
            yield return Tap(Key.Escape);
            yield return AwaitPage("Play");
            for (int i = 0; i < 5; i++) yield return null;
            Assert.AreEqual("Play", GameScreen.CurrentPage, "Each report opens only once.");
        }

        [UnityTest]
        public IEnumerator SettingsFollowsSoloAndVoiceTestSceneIsAbsent()
        {
            yield return ConfirmSuggestedName();
            for (int i = 0; i < 3; i++) yield return Tap(Key.DownArrow);
            Assert.AreEqual("home3", GameScreen.CurrentFocus);
            yield return Tap(Key.Enter);
            yield return AwaitPage("Settings");
            Assert.IsFalse(Application.CanStreamedLevelBeLoaded("VoiceRoom"));
        }

        [UnityTest]
        public IEnumerator NameCannotBeSkippedAndIsRequestedOnlyOnceAfterConfirmation()
        {
            yield return Tap(Key.Escape);
            yield return AwaitPage("Name");
            yield return Tap(Key.Escape);
            Assert.AreEqual("Quit",GameScreen.CurrentPage);
            yield return Tap(Key.Escape);
            yield return AwaitPage("Name");
            yield return Tap(Key.Enter);
            yield return Tap(Key.Enter);
            yield return AwaitPage("Main");
            GameSettings.UseTestDirectory(testDirectory);
            yield return SceneManager.LoadSceneAsync("Menu");
            yield return AwaitPage("Main");
            Assert.AreEqual("Рысь",GameSettings.Data.playerName);
            Assert.IsTrue(GameSettings.Data.nameConfirmed);
        }
        [UnityTest]
        public IEnumerator FirstRunSetupFollowsTheNameAndOpensOnlyOnce()
        {
            File.WriteAllText(Path.Combine(testDirectory,"settings.json"),"{\"playerName\":\"Рысь\"}");
            GameSettings.UseTestDirectory(testDirectory);
            yield return Tap(Key.Escape);
            yield return AwaitPage("Name");
            yield return Tap(Key.Enter);
            yield return Tap(Key.Enter);
            yield return AwaitPage("Setup");
            Assert.AreEqual(MachineCheck.SuggestMist,GameSettings.Data.groundMist);
            Assert.AreEqual("setup/mist",GameScreen.CurrentFocus);
            yield return Tap(Key.Enter);
            Assert.AreEqual(!MachineCheck.SuggestMist,GameSettings.Data.groundMist,"Enter switches the mist");
            // Up from the first row wraps round to "Далее".
            yield return Tap(Key.UpArrow);
            Assert.AreEqual("setup/next",GameScreen.CurrentFocus);
            yield return Tap(Key.Enter);
            yield return null;
            Assert.AreEqual("setup/microphone",GameScreen.CurrentFocus,"the microphone check");
            yield return Tap(Key.DownArrow);
            yield return Tap(Key.Enter);
            yield return null;
            Assert.AreEqual("setup/sway",GameScreen.CurrentFocus,"the camera sway");
            yield return Tap(Key.Enter);
            Assert.IsFalse(GameSettings.Data.cameraSway);
            yield return Tap(Key.DownArrow);
            Assert.AreEqual("setup/done",GameScreen.CurrentFocus);
            yield return Tap(Key.Enter);
            yield return AwaitPage("Main");
            Assert.AreEqual(GameScreen.SetupVersion,GameSettings.Data.setupVersion);
            StringAssert.Contains("\"setupVersion\": "+GameScreen.SetupVersion,File.ReadAllText(Path.Combine(testDirectory,"settings.json")));
            GameSettings.UseTestDirectory(testDirectory);
            yield return SceneManager.LoadSceneAsync("Menu");
            yield return AwaitPage("Main");
            Assert.AreEqual(!MachineCheck.SuggestMist,GameSettings.Data.groundMist);
            Assert.IsFalse(GameSettings.Data.cameraSway);
        }
        [UnityTest]
        public IEnumerator PlayerCanOpenBothCreationFormsAndReturnToMain()
        {
            yield return ConfirmSuggestedName();
            yield return Tap(Key.Enter);
            yield return AwaitPage("Transport");
            yield return Tap(Key.Enter);
            yield return AwaitPage("Create");
            Assert.AreEqual("roomName",GameScreen.CurrentFocus);
            yield return Tap(Key.Escape);
            yield return AwaitPage("Transport");
            yield return Tap(Key.DownArrow);
            Assert.AreEqual("internet",GameScreen.CurrentFocus);
            yield return Tap(Key.Enter);
            yield return AwaitPage("Create");
            yield return Tap(Key.DownArrow);
            yield return Tap(Key.DownArrow);
            Assert.AreEqual("create",GameScreen.CurrentFocus);
            yield return Tap(Key.Escape);
            yield return Tap(Key.Escape);
            yield return AwaitPage("Main");
        }
    }
}
#endif
