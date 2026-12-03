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
            File.WriteAllText(Path.Combine(testDirectory,"settings.json"),"{\"playerName\":\"Рысь\"}");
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
        public IEnumerator IndependentSoloActionOpensTheThreeDimensionalLobby()
        {
            yield return ConfirmSuggestedName();
            yield return Tap(Key.DownArrow);
            yield return Tap(Key.DownArrow);
            yield return Tap(Key.Enter);
            yield return AwaitPage("Play");
            Assert.AreEqual("Lobby",SceneManager.GetActiveScene().name);
            Assert.IsNotNull(WorldMap.Current);
            Assert.IsTrue(Expedition.I.IsSolo);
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
            Assert.AreEqual("region",GameScreen.CurrentFocus);
            yield return Tap(Key.Escape);
            yield return Tap(Key.Escape);
            yield return AwaitPage("Main");
        }
    }
}
#endif
