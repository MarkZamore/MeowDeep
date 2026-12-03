using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace MeowDeep.Tests
{
    public class DirectorConsoleTests
    {
        Keyboard keyboard, original;
#if UNITY_EDITOR
        string testDirectory;
#endif

        [UnitySetUp]
        public IEnumerator Begin()
        {
#if UNITY_EDITOR
            testDirectory = Path.Combine(Application.temporaryCachePath, "MeowDeep-Console-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(testDirectory);
            GameSettings.UseTestDirectory(testDirectory);
#endif
            original = Keyboard.current;
            keyboard = InputSystem.AddDevice<Keyboard>();
            keyboard.MakeCurrent();
            ScreenCinema.Cancel();
            Expedition.I.Leave();
            yield return null;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator End()
        {
            InputSystem.RemoveDevice(keyboard);
            original?.MakeCurrent();
            ScreenCinema.Cancel();
            Expedition.I.Leave();
            yield return null;
#if UNITY_EDITOR
            GameSettings.UseTestDirectory(null);
            Directory.Delete(testDirectory, true);
#endif
        }

        IEnumerator Key(Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
        }

        [UnityTest]
        public IEnumerator F10OpensInOrdinarySoloAndEscapeConsumesTheClose()
        {
            Expedition.I.Solo();
            yield return null;
            yield return null;
            Assert.AreEqual("Lobby", SceneManager.GetActiveScene().name);
            Assert.IsFalse(Expedition.I.TestMode);
            yield return Key(UnityEngine.InputSystem.Key.F10);
            Assert.True(DirectorConsole.IsOpen);
            Assert.True(GameScreen.BlocksInput);
            yield return Key(UnityEngine.InputSystem.Key.Escape);
            Assert.False(DirectorConsole.IsOpen);
            Assert.AreEqual("Play", GameScreen.CurrentPage);
        }

        [UnityTest]
        public IEnumerator GuiAndDeviceShareOnePressForToggleSubmitAndClose()
        {
            var console = Object.FindFirstObjectByType<DirectorConsole>();
            const BindingFlags members = BindingFlags.NonPublic | BindingFlags.Instance;
            var handler = typeof(DirectorConsole).GetMethod("HandleGuiKey", members);
            bool Gui(KeyCode key, EventType type) => (bool)handler.Invoke(console,
                new object[] { new Event { keyCode = key, type = type } });

#if UNITY_EDITOR
            Assert.False(Gui(KeyCode.F10, EventType.KeyDown), "Choose a player name before opening the menu console.");
            Assert.True(GameSettings.ConfirmPlayerName("Рысь"));
#endif
            Expedition.I.State.transitioning = true;
            try { Assert.False(Gui(KeyCode.F10, EventType.KeyDown)); }
            finally { Expedition.I.State.transitioning = false; }
            Assert.False(DirectorConsole.IsOpen);
            Assert.True(Gui(KeyCode.F10, EventType.KeyDown));
            yield return Key(UnityEngine.InputSystem.Key.F10);
            Assert.True(DirectorConsole.IsOpen, "A second backend must not close the same press.");
            Gui(KeyCode.F10, EventType.KeyUp);
            typeof(DirectorConsole).GetField("draft", members).SetValue(console, "status");
            Assert.True(Gui(KeyCode.Return, EventType.KeyDown));
            yield return Key(UnityEngine.InputSystem.Key.Enter);
            Gui(KeyCode.Return, EventType.KeyUp);
            var log = (Queue<string>)typeof(DirectorConsole).GetField("history", members).GetValue(console);
            Assert.AreEqual(1, log.Count(line => line == "> status"));
            Assert.True(Gui(KeyCode.Escape, EventType.KeyDown));
            Assert.True(DirectorConsole.ConsumedFrame);
            Assert.False(DirectorConsole.IsOpen);
            Gui(KeyCode.Escape, EventType.KeyUp);
        }

        [UnityTest]
        public IEnumerator DevFloorUsesTheGameplayDamageAndRevokingDevRestoresTheCamera()
        {
            StringAssert.Contains("dev", DirectorConsole.Execute("role dev"));
            yield return SceneManager.LoadSceneAsync("Floor1");
            DirectorConsole.Execute("role dev");
            yield return null;
            yield return null;
            Assert.AreEqual("Floor1", SceneManager.GetActiveScene().name);
            var local = Expedition.I.State.Find(Expedition.I.LocalId);
            Assert.IsNotNull(local);
            DirectorConsole.Execute("damage " + local.id);
            Assert.AreEqual(75, local.hp);
            DirectorConsole.Execute("cam stop");
            Assert.True(ActorStage.DirectorActive);
            DirectorConsole.Execute("CAM hud OFF");
            Assert.True(DirectorConsole.HideHud);
            DirectorConsole.Execute("role user");
            Assert.False(local.dev);
            Assert.False(DirectorConsole.HideHud);
            Assert.False(ActorStage.DirectorActive);
            DirectorConsole.Execute("damage " + local.id);
            Assert.AreEqual(75, local.hp);
        }
    }
}
