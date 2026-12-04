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
        InputSettings.BackgroundBehavior originalBackground;
        InputSettings.EditorInputBehaviorInPlayMode originalRouting;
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
            originalBackground = InputSystem.settings.backgroundBehavior;
            originalRouting = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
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
            InputSystem.settings.backgroundBehavior = originalBackground;
            InputSystem.settings.editorInputBehaviorInPlayMode = originalRouting;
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
            yield return WaitForScene("Lobby");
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

        [UnityTest]
        public IEnumerator DeveloperCanInspectResetAndMoveThroughObjects()
        {
            yield return SceneManager.LoadSceneAsync("Floor1");
            yield return null;
            var game = Expedition.I;
            var local = game.State.Find(game.LocalId);
            var actor = Object.FindObjectsByType<ActorView>(FindObjectsSortMode.None).Single(view => view.Id == local.id);
            var plank = Object.FindObjectsByType<PhysicsProp>(FindObjectsSortMode.None).Single(prop => prop.Beam);
            StringAssert.Contains(plank.name, DirectorConsole.Execute("obj list planks"));
            StringAssert.Contains("Expedition Chest 4", DirectorConsole.Execute("obj list chests"));
            var start = plank.Body.position;
            plank.Body.position += Vector3.up * .5f;
            StringAssert.Contains("Возвращён", DirectorConsole.Execute("obj reset " + plank.Id));
            Assert.That(Vector3.Distance(start, plank.Body.position), Is.LessThan(.02f));

            StringAssert.Contains("включены", DirectorConsole.Execute("bounds on"));
            yield return null;
            var overlay = Object.FindFirstObjectByType<SenseDisplay>();
            Assert.That(overlay.GetComponentInChildren<MeshFilter>().sharedMesh.vertexCount, Is.GreaterThan(0));

            StringAssert.Contains("включён", DirectorConsole.Execute("noclip on"));
            Assert.False(actor.Controller.enabled);
            var before = local.position;
            var axis = Quaternion.Euler(0f, local.yaw, 0f) * Vector3.forward;
            var obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obstacle.transform.position = before + axis * .6f + Vector3.up;
            obstacle.transform.rotation = Quaternion.Euler(0f, local.yaw, 0f);
            obstacle.transform.localScale = new Vector3(2f, 2f, .25f);
            Assert.False(GameScreen.BlocksInput, GameScreen.CurrentPage);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(UnityEngine.InputSystem.Key.W));
            float deadline = Time.realtimeSinceStartup + 2f;
            while (Vector3.Dot(local.position - before, axis) <= .9f && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(Vector3.Dot(local.position - before, axis), Is.GreaterThan(.9f),
                $"Forward input {CrewControls.Held("forward")}, page {GameScreen.CurrentPage}, sequence {local.lastInput}.");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            Object.Destroy(obstacle);
            StringAssert.Contains("выключен", DirectorConsole.Execute("noclip off"));
            Assert.True(actor.Controller.enabled);

            StringAssert.Contains("включён", DirectorConsole.Execute("godmode on"));
            game.Damage(local.id, CrewMember.MaxHealth);
            Assert.AreEqual(CrewMember.MaxHealth, local.hp);
            Assert.True(actor.Controller.enabled, "Godmode keeps player collisions enabled.");
            var pit = WorldMap.Current.pits[0].bounds;
            local.position = pit.center;
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(CrewMember.MaxHealth, local.hp);
            Assert.False(WorldMap.Current.InPit(local.position));
            DirectorConsole.Execute("role user");
            game.Damage(local.id, 5);
            Assert.AreEqual(CrewMember.MaxHealth - 5, local.hp);
            Assert.False(overlay.bounds);
        }

        [UnityTest]
        public IEnumerator FloorCommandUsesAnInMemoryCheckpointAndResetsDeveloperModes()
        {
            yield return SceneManager.LoadSceneAsync("Floor1");
            yield return null;
            var game = Expedition.I;
            var help = DirectorConsole.Execute("help");
            foreach (string command in new[] { "floor", "noclip", "godmode", "bounds", "obj" })
            {
                StringAssert.Contains(" / " + command, help);
                StringAssert.Contains(command + " ", DirectorConsole.Execute("help " + command));
            }
            StringAssert.Contains("Казармы", DirectorConsole.Execute("floor list"));
            StringAssert.Contains("1-5", DirectorConsole.Execute("floor prev"));
            DirectorConsole.Execute("godmode on");
            DirectorConsole.Execute("bounds on");
            StringAssert.Contains("этаж 2", DirectorConsole.Execute("floor next"));
            yield return WaitForScene("Floor2");
            Assert.AreEqual(0, game.State.slot);
            Assert.AreEqual(2, game.State.entry.floor);
            Assert.AreEqual(1, game.State.delivered);
            StringAssert.Contains("выключен", DirectorConsole.Execute("godmode status"));
            Assert.False(Object.FindFirstObjectByType<SenseDisplay>().bounds);
            StringAssert.Contains("этаж 1", DirectorConsole.Execute("floor prev"));
            yield return WaitForScene("Floor1");
            Assert.AreEqual(0, game.State.delivered);
            StringAssert.Contains("этаж 1", DirectorConsole.Execute("floor restart"));
            yield return WaitForScene("Floor1");
            Assert.AreEqual(1, game.State.entry.floor);
        }

        static IEnumerator WaitForScene(string scene)
        {
            float deadline = Time.realtimeSinceStartup + 20f;
            while (SceneManager.GetActiveScene().name != scene || Expedition.I.State.transitioning || ScreenCinema.BlocksInput)
            {
                Assert.Less(Time.realtimeSinceStartup, deadline, $"The transition to {scene} did not finish.");
                yield return null;
            }
        }
    }
}
