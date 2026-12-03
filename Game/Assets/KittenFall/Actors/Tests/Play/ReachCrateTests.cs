using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace MeowDeep.Tests
{
    // The player's path in the lobby: the left mouse button stretches the left paw, which grips a crate
    // through the session input, lifts it, and lets go on release.
    public sealed class ReachCrateTests
    {
        Mouse mouse, priorMouse;
        Keyboard keyboard, priorKeyboard;
        string[] originalBindings;
        InputSettings.BackgroundBehavior originalBackground;
        InputSettings.EditorInputBehaviorInPlayMode originalRouting;

        [UnitySetUp]
        public IEnumerator Begin()
        {
            originalBackground = InputSystem.settings.backgroundBehavior;
            originalRouting = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            priorMouse = Mouse.current;
            priorKeyboard = Keyboard.current;
            mouse = InputSystem.AddDevice<Mouse>("Paw mouse");
            keyboard = InputSystem.AddDevice<Keyboard>("Paw keyboard");
            mouse.MakeCurrent();
            keyboard.MakeCurrent();
            originalBindings = GameSettings.Data.bindings;
            GameSettings.Data.bindings = CrewControls.Repair(null);
            ScreenCinema.Cancel();
            Expedition.I.Leave();
            yield return null;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator End()
        {
            GameSettings.Data.bindings = originalBindings;
            DirectorConsole.Execute("role user");
            ScreenCinema.Cancel();
            Expedition.I.Leave();
            yield return null;
            if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            if (priorMouse != null && priorMouse.added) priorMouse.MakeCurrent();
            if (priorKeyboard != null && priorKeyboard.added) priorKeyboard.MakeCurrent();
            InputSystem.settings.backgroundBehavior = originalBackground;
            InputSystem.settings.editorInputBehaviorInPlayMode = originalRouting;
        }

        static IEnumerator Until(Func<bool> condition, float seconds, string failure)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail(failure);
                yield return null;
            }
        }

        static IEnumerator Wait(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end) yield return null;
        }

        void Press(bool left) => InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(left ? MouseButton.Left : MouseButton.Right));
        void ReleaseButtons() => InputSystem.QueueStateEvent(mouse, new MouseState());

        [UnityTest]
        public IEnumerator LeftButtonStretchesTheLeftPawToLiftALobbyCrateAndReleaseDropsIt()
        {
            StringAssert.Contains("dev", DirectorConsole.Execute("role dev"));
            Expedition.I.Solo();
            var session = Expedition.I;
            yield return Until(() => SceneManager.GetActiveScene().name == "Lobby" && !session.State.transitioning &&
                session.State.Find(session.LocalId) != null && ActorStage.PlayerCamera, 20, "The lobby did not open.");
            foreach (var watcher in Object.FindObjectsByType<WatcherBrain>(FindObjectsSortMode.None)) watcher.enabled = false;
            Assert.That(session.State.props.Length, Is.GreaterThanOrEqualTo(5), "The lobby crates are not in the session state.");

            PhysicsProp crate = null;
            foreach (var prop in Object.FindObjectsByType<PhysicsProp>(FindObjectsSortMode.None))
                if (prop.Weight < 10 && (!crate || prop.transform.position.x < crate.transform.position.x)) crate = prop;
            Assert.NotNull(crate, "No light crate in the lobby.");
            var cat = session.State.Find(session.LocalId);
            var bottom = crate.GetComponent<Collider>();
            float floor = bottom.bounds.min.y;
            // Stand behind the crate, facing it, with the crosshair on its middle.
            cat.position = crate.transform.position + new Vector3(0, -crate.transform.position.y + floor + .03f, -.95f);
            var eye = cat.position + Vector3.up * ActorTuning.StandingEye;
            float pitch = Mathf.Atan2(eye.y - crate.transform.position.y, .95f) * Mathf.Rad2Deg;
            yield return Until(() => cat.lastInput > 0 && !GameScreen.BlocksInput, 10,
                "The local controller did not start submitting lobby input.");
            ActorStage.Face(0, pitch);
            yield return Wait(.2f);
            Assert.False(ActorStage.Body(cat).Arms.Visible(true), "The paws are hidden before a button is pressed.");

            Press(true);
            yield return Until(() => cat.leftArm.grip == ArmGrip.Prop, 2, "The left paw did not grip the crate.");
            Assert.That(cat.rightArm.extend, Is.Zero, "The right paw stays folded on the left button.");
            Assert.True(ActorStage.Body(cat).Arms.Visible(true), "The stretched left paw is drawn.");
            Assert.False(ActorStage.Body(cat).Arms.Visible(false));
            Assert.That(cat.leftArm.target, Is.EqualTo(crate.Id));

            ActorStage.Face(0, -25f);
            yield return Wait(1.2f);
            Assert.That(bottom.bounds.min.y - floor, Is.GreaterThan(.12f), "The crate was not lifted.");
            var shared = Array.Find(session.State.props, entry => entry.id == crate.Id);
            Assert.That(Vector3.Distance(shared.position, crate.Body.position), Is.LessThan(.2f), "The snapshot does not follow the crate.");

            ReleaseButtons();
            yield return Until(() => cat.leftArm.grip == ArmGrip.None && cat.leftArm.extend == 0, 2, "The paw did not let go.");
            yield return Wait(1f);
            Assert.That(bottom.bounds.min.y - floor, Is.LessThan(.05f), "The released crate fell back to the floor.");
            Assert.False(ActorStage.Body(cat).Arms.Visible(true), "The folded paw is hidden again.");
        }
    }
}
