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
        public IEnumerator IntroEscapeIsConsumedAndAllSixMenuActionsCanReceiveKeyboardFocus()
        {
            yield return ConfirmSuggestedName();
            Assert.AreEqual("Menu",SceneManager.GetActiveScene().name);
            Assert.AreEqual("home0",GameScreen.CurrentFocus);
            for(int i=1;i<=5;i++)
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
        public IEnumerator VoiceCheckOpensTheSpeechRoomWhereTheLampObeysAPhrase()
        {
            yield return ConfirmSuggestedName();
            for(int i=0;i<3;i++) yield return Tap(Key.DownArrow);
            Assert.AreEqual("home3",GameScreen.CurrentFocus);
            yield return Tap(Key.Enter);
            yield return AwaitPage("Play");
            Assert.AreEqual(VoiceRoom.Scene,SceneManager.GetActiveScene().name);
            Assert.IsTrue(Expedition.I.IsSolo);
            Assert.AreEqual(VoiceRoom.Phase,Expedition.I.State.phase);
            float limit=Time.realtimeSinceStartup+10;
            while (Expedition.I.State.transitioning && Time.realtimeSinceStartup<limit) yield return null;
            // The cat starts facing the lamp, the only target that answers "погаси".
            Assert.AreEqual(VoiceCommand.Dark,VoiceEar.Simulate("погаси свет"));
            while ((Expedition.I.State.voiceSwitches & 1)==0 && Time.realtimeSinceStartup<limit) yield return null;
            Assert.AreEqual(1,Expedition.I.State.voiceSwitches & 1);
            Assert.AreEqual(VoiceCommand.None,VoiceEar.Simulate("где ключ"));
            Assert.IsNotNull(VoiceRoom.Guard);
            // In front of the door to the guard room, "открой" opens it.
            var cat=Expedition.I.State.crew[0];
            cat.position=new Vector3(3.6f,.05f,0);
            cat.yaw=90;
            yield return new WaitForSeconds(.3f);
            Assert.AreEqual(0,Expedition.I.State.openDoors & 1);
            Assert.AreEqual(VoiceCommand.Open,VoiceEar.Simulate("открой"));
            limit=Time.realtimeSinceStartup+5;
            while ((Expedition.I.State.openDoors & 1)==0 && Time.realtimeSinceStartup<limit) yield return null;
            Assert.AreEqual(1,Expedition.I.State.openDoors & 1);
            // With Tools/Dependencies/InstallVosk.py run, the Russian model loads for real speech.
            if (!File.Exists(Path.Combine(Application.dataPath,"Vosk","Plugins","x86_64","libvosk.dll"))) yield break;
            limit=Time.realtimeSinceStartup+20;
            while (!VoiceEar.Recognizing && Time.realtimeSinceStartup<limit) yield return null;
            Assert.IsTrue(VoiceEar.Recognizing,VoiceEar.Status);
            StringAssert.StartsWith("Модель готова",VoiceEar.Status);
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
