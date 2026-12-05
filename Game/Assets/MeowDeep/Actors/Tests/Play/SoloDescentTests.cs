#if UNITY_EDITOR
using System;
using System.Collections;

using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace MeowDeep.Tests
{
    public sealed class SoloDescentTests
    {
        InputSettings.BackgroundBehavior originalBackground;
        InputSettings.EditorInputBehaviorInPlayMode originalRouting;
        Keyboard keyboard, priorKeyboard;
        Mouse mouse, priorMouse;
        string[] originalBindings;
        string storage;
        float originalScale, originalSensitivity;
        Expedition Session => Expedition.I;
        CrewMember Cat => Session.State.Find(Session.LocalId);
        static string Scene => SceneManager.GetActiveScene().name;

        [UnitySetUp]
        public IEnumerator StartWithCleanExpedition()
        {
            originalScale = Time.timeScale;
            originalBackground = InputSystem.settings.backgroundBehavior;
            originalRouting = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            priorKeyboard = Keyboard.current;
            priorMouse = Mouse.current;
            keyboard = InputSystem.AddDevice<Keyboard>("Expedition keyboard");
            mouse = InputSystem.AddDevice<Mouse>("Expedition mouse");
            keyboard.MakeCurrent();
            mouse.MakeCurrent();
            storage = Path.Combine(Application.temporaryCachePath, "MeowDeepJourney", Guid.NewGuid().ToString("N"));
            GameSettings.UseTestDirectory(storage);
            GameSettings.Data.playerName = "Рысь";
            GameSettings.Data.nameConfirmed = true;
            GameSettings.Data.setupVersion = GameScreen.SetupVersion;
            originalBindings = GameSettings.Data.bindings;
            originalSensitivity = GameSettings.Data.sensitivity;
            GameSettings.Data.bindings = CrewControls.Repair(null);
            GameSettings.Data.sensitivity = 1f;
            Time.timeScale = 1f;
            RunStore.TestUserDataOverride = storage;
            // The scripted walk checks the route through five floors, not combat.
            EncounterRules.TestDisabled = true;
            if (Session && !string.IsNullOrEmpty(Session.LocalId)) { Session.Leave(); yield return null; }
            yield return SceneManager.LoadSceneAsync("Intro");
            yield return SkipIntro();
            yield return Ready("Menu", 25);
            Session.TestMode = true;
        }

        [UnityTearDown]
        public IEnumerator RestoreInputAndStorage()
        {
            Time.timeScale = originalScale;
            GameSettings.Data.bindings = originalBindings;
            GameSettings.Data.sensitivity = originalSensitivity;
            if (Session) Session.Leave();
            yield return null;
            RunStore.TestUserDataOverride = null;
            EncounterRules.TestDisabled = false;
            GameSettings.UseTestDirectory(null);
            if (storage != null && Directory.Exists(storage)) Directory.Delete(storage, true);
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
            if (priorKeyboard != null && priorKeyboard.added) priorKeyboard.MakeCurrent();
            if (priorMouse != null && priorMouse.added) priorMouse.MakeCurrent();
            InputSystem.settings.backgroundBehavior = originalBackground;
            InputSystem.settings.editorInputBehaviorInPlayMode = originalRouting;
        }

        IEnumerator Ready(string scene, float seconds = 20f)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                if (Scene == scene && !ScreenCinema.BlocksInput &&
                    (scene == "Menu" || (Session != null && !Session.State.transitioning && WorldMap.Current != null))) yield break;
                yield return null;
            }
            Assert.Fail($"Waiting for {scene}: scene={Scene}, page={GameScreen.CurrentPage}");
        }

        // The opening cinematic is longer than the menu wait, and Escape skips it as a player would.
        IEnumerator SkipIntro()
        {
            float end = Time.realtimeSinceStartup + 10f;
            while (Scene == "Intro" && Time.realtimeSinceStartup < end)
            {
                if (ScreenCinema.BlocksInput)
                {
                    Keys(Key.Escape);
                    yield return null;
                    Keys();
                }
                yield return null;
            }
        }

        void Keys(params Key[] keys) => InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));

        bool Quiet => Scene == "Floor5" && Cat != null && Cat.position.x > 3 &&
            Cat.held != 6 && Session.State.enemyMode != "Chase" &&
            Flat(Cat.position - Session.State.enemyPosition) > 2.5f;

        void StopWalking()
        {
            if (Quiet) Keys(Key.LeftCtrl);
            else Keys();
        }

        IEnumerator Tap(Key key)
        {
            if (key == Key.E && Quiet) Keys(Key.LeftCtrl, key);
            else Keys(key);
            yield return null;
            StopWalking();
            yield return null;
        }

        IEnumerator Choose(string page, string id)
        {
            float end = Time.realtimeSinceStartup + 6f;
            while ((GameScreen.CurrentPage != page || string.IsNullOrEmpty(GameScreen.CurrentFocus)) && Time.realtimeSinceStartup < end)
                yield return null;
            Assert.That(GameScreen.CurrentPage, Is.EqualTo(page));
            for (int n = 0; n < 16 && GameScreen.CurrentFocus != id; n++) yield return Tap(Key.DownArrow);
            Assert.That(GameScreen.CurrentFocus, Is.EqualTo(id), "Keyboard focus did not reach the requested control.");
            yield return Tap(Key.Enter);
            yield return null;
        }

        static float Flat(Vector3 difference) => new Vector2(difference.x, difference.z).magnitude;

        Station Marker(StationKind kind, int index = -1)
        {
            foreach (var marker in UnityEngine.Object.FindObjectsByType<Station>(FindObjectsSortMode.None))
                if (marker.kind == kind && (index < 0 || marker.index == index)) return marker;
            return null;
        }

        static Collider TargetShape(Station target)
        {
            var root = target.GetComponent<Collider>();
            if (root) return root;
            // Aim at the working surface of a multi-piece stand instead of at its foot.
            Collider surface = null;
            foreach (var shape in target.GetComponentsInChildren<Collider>())
                if (shape.enabled && (!surface || shape.bounds.center.y > surface.bounds.center.y)) surface = shape;
            return surface;
        }

        static Vector2 Angles(Vector3 direction)
        {
            return new Vector2(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg,
                -Mathf.Atan2(direction.y, Flat(direction)) * Mathf.Rad2Deg);
        }

        void Turn(Vector2 angles)
        {
            var camera = ActorStage.PlayerCamera;
            Assert.IsNotNull(camera);
            Vector3 looking = camera.transform.eulerAngles;
            float horizontal = Mathf.DeltaAngle(looking.y, angles.x);
            float vertical = Mathf.DeltaAngle(looking.x, angles.y);
            InputSystem.QueueDeltaStateEvent(mouse.delta, new Vector2(horizontal, -vertical) * 4.8f);
        }

        NavMeshPath Route(Vector3 destination)
        {
            if (!NavMesh.SamplePosition(Cat.position, out var from, 1.8f, NavMesh.AllAreas) ||
                !NavMesh.SamplePosition(destination, out var to, 1.2f, NavMesh.AllAreas)) return null;
            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, path) ||
                path.status != NavMeshPathStatus.PathComplete) return null;
            return path;
        }

        // Find a reachable place from which the same aim query used in the game can see the target.
        Vector3 Approach(Station target)
        {
            Vector3 center = TargetShape(target).bounds.center;
            float shortest = float.PositiveInfinity;
            var best = default(Vector3);
            int samples = 0, visible = 0, reachable = 0;
            var probe = new CrewMember { id = Cat.id, held = Cat.held, height = Cat.height, position = Cat.position };
            var here = Angles(center - CrewMotion.Eyes(probe));
            probe.yaw = here.x; probe.pitch = here.y;
            float aimingDistance = target.kind == StationKind.HandIn && Cat.held == 6 ? 1.65f : 2.3f;
            if (Vector3.Distance(center, CrewMotion.Eyes(probe)) <= aimingDistance &&
                Mathf.Abs(here.y) <= ActorTuning.MaxPitch && CrewMotion.Aim(probe) == target) return Cat.position;
            foreach (float radius in new[] { 1.55f, 1.05f, 1.87f, .65f })
                for (int i = 0; i < 20; i++)
                {
                    Vector3 point = center + Quaternion.Euler(0, i * 18, 0) * Vector3.forward * radius;
                    point.y = Cat.position.y;
                    if (!NavMesh.SamplePosition(point, out var site, .8f, NavMesh.AllAreas)) continue;
                    samples++;
                    probe.position = site.position;
                    if (Vector3.Distance(center, CrewMotion.Eyes(probe)) > aimingDistance) continue;
                    var angle = Angles(center - CrewMotion.Eyes(probe));
                    probe.yaw = angle.x; probe.pitch = angle.y;
                    if (Mathf.Abs(angle.y) > ActorTuning.MaxPitch || CrewMotion.Aim(probe) != target) continue;
                    visible++;
                    var path = Route(site.position);
                    if (path == null) continue;
                    reachable++;
                    var corners = path.corners;
                    float length = 0f;
                    for (int j = 1; j < corners.Length; j++) length += Vector3.Distance(corners[j-1], corners[j]);
                    if (Scene == "Floor5" && Flat(site.position - Session.State.enemyPosition) < 2.1f)
                        length += 3f;
                    if (length >= shortest) continue;
                    shortest = length;
                    best = site.position;
                }
            Assert.That(shortest, Is.LessThan(float.PositiveInfinity), $"No approach for {target.name} at {center} from {Cat.position}, height={Cat.height}, nav={samples}, visible={visible}, routes={reachable}, held={Cat.held}, watcher={Session.State.enemyPosition} in {Scene}");
            return best;
        }

        IEnumerator WalkTo(Vector3 destination, bool exit = false)
        {
            string startingScene = Scene;
            Vector3 checkpoint = Cat.position;
            Vector3 detour = default;
            float end = Time.realtimeSinceStartup + 20f, last = Time.time, sidestepUntil = 0;
            int side = 1;
            while (Scene == startingScene && Session.State.scene == startingScene && !Session.State.transitioning)
            {
                if (Cat.hp <= 0) Assert.Fail("The expedition was lost in " + Scene);
                if (Flat(destination - Cat.position) < .21f) break;
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(end),
                    $"Walking to {destination} from {Cat.position} in {Scene}; enemy={Session.State.enemyMode} page={GameScreen.CurrentPage}");
                var route = Route(Time.time < sidestepUntil ? detour : destination);
                Assert.NotNull(route, "NavMesh route to " + destination + " in " + Scene);
                Vector3 next = destination;
                foreach (Vector3 corner in route.corners)
                    if (Flat(corner - Cat.position) > .22f) { next = corner; break; }
                Vector3 heading = next - Cat.position;
                Vector2 look = Angles(heading);
                look.y = 0;
                Turn(look);
                float angle = Mathf.Abs(Mathf.DeltaAngle(Cat.yaw, look.x));
                if (angle > 40) StopWalking();
                else if (Quiet) Keys(Key.W, Key.LeftCtrl);
                else if (Flat(destination-Cat.position) > 2.6f) Keys(Key.W, Key.LeftShift);
                else Keys(Key.W);
                if (Flat(Cat.position - checkpoint) > .28f) { checkpoint = Cat.position; last = Time.time; }
                if (Time.time - last > .5f)
                {
                    Vector3 lateral = Quaternion.AngleAxis(90 * side, Vector3.up) * ActorTuning.Horizontal(heading).normalized;
                    detour = Cat.position + lateral * 1.45f;
                    sidestepUntil = Time.time + .42f;
                    side = -side;
                    last = Time.time;
                }
                yield return null;
            }
            StopWalking();
            if (!exit)
            {
                Assert.That(Session.State.scene, Is.EqualTo(startingScene), "Unexpected scene change during navigation");
                yield return new WaitForSeconds(.12f);
            }
        }

        bool Accepted(StationKind kind, int index)
        {
            switch (kind)
            {
                case StationKind.Departure: return Session.State.transitioning || Scene != "Lobby";
                case StationKind.Slots: return GameScreen.CurrentPage == "Slots";
                case StationKind.Shop: return GameScreen.CurrentPage == "Shop";
                case StationKind.Part:
                case StationKind.Key: return Cat.held == index;
                case StationKind.Socket: return Cat.held == 0 && (Session.State.sockets & (1 << index)) != 0;
                case StationKind.HandIn: return Session.State.exitOpen || Session.State.finale;
                default: return false;
            }
        }

        IEnumerator Use(StationKind kind, int id = -1, System.Func<bool> accepted = null)
        {
            bool Used() => accepted?.Invoke() ?? Accepted(kind, id);
            // WorldDisplay exposes the newly fused key on the render update after the host's fifth contribution.
            float deadline = Time.realtimeSinceStartup + 2f;
            Station station;
            while (!(station = Marker(kind, id)) && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.NotNull(station, $"Missing visible {kind} [{id}] in {Scene}");
            for (int attempt = 0; attempt < 4; attempt++)
            {
                yield return WalkTo(Approach(station));
                int stable = 0;
                for (int frame = 0; frame < 38 && stable < 3; frame++)
                {
                    var desired = Angles(TargetShape(station).bounds.center - CrewMotion.Eyes(Cat));
                    float error = Mathf.Abs(Mathf.DeltaAngle(Cat.yaw, desired.x)) +
                        Mathf.Abs(Mathf.DeltaAngle(Cat.pitch, desired.y));
                    // A grazing hit during a turn is not a settled aim. Let the mouse and host tick converge.
                    stable = error < 1.5f && CrewMotion.Aim(Cat) == station ? stable + 1 : 0;
                    Turn(desired);
                    yield return null;
                }
                if (stable < 3) continue;
                yield return Tap(Key.E);
                float until = Time.realtimeSinceStartup + .30f;
                while (!Used() && Time.realtimeSinceStartup < until) yield return null;
                if (Used())
                {
                    if (Scene == "Floor5")
                        Debug.Log($"MeowDeep assembly: {kind} [{id}], HP={Cat.hp}, mask={Session.State.sockets}, watcher={Session.State.enemyMode} at {Session.State.enemyPosition}, player={Cat.position}");
                    yield break;
                }
                Debug.Log($"Retrying {kind} [{id}]: held={Cat.held}, HP={Cat.hp}, current aim={CrewMotion.Aim(Cat)}, page={GameScreen.CurrentPage}");
            }
            Assert.Fail($"Could not use {kind} [{id}] at {station.transform.position} from {Cat.position} in {Scene}");
        }

        // Speaks through the voice path, as the console's "voice say" does, and waits for the host to hear it.
        IEnumerator Say(string text, Func<bool> heard)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                VoiceEar.Simulate(text);
                float until = Time.realtimeSinceStartup + 1.5f;
                while (!heard() && Time.realtimeSinceStartup < until) yield return null;
                if (heard()) yield break;
            }
            Assert.Fail($"The altar did not hear \"{text}\" from {Cat.position}");
        }

        [UnityTest, Timeout(360000)]
        public IEnumerator CarryEveryFragmentFromTheMenuToTheFinalLift()
        {
            yield return Choose("Main", "home2");
            yield return Ready("Lobby");
            Assert.True(Session.IsSolo);
            Assert.AreEqual(1, Session.Unlocked);
            yield return Use(StationKind.Slots);
            yield return Choose("Slots", "slot1");
            yield return Choose("Run", "new");
            Assert.True(Session.HasPreparedRun);
            yield return Use(StationKind.Shop);
            yield return Choose("Shop", "back");
            Assert.That(GameScreen.CurrentPage, Is.EqualTo("Play"));
            yield return Use(StationKind.Departure);
            Assert.AreEqual(1, Session.State.slot);
            Assert.True(Session.State.transitioning || Scene == "Floor1");
            yield return Ready("Floor1", 45);
            for (int floor = 1; floor <= 5; floor++)
            {
                yield return Ready("Floor" + floor);
                Assert.That(Session.State.delivered, Is.EqualTo((1 << (floor - 1)) - 1));
                Assert.That(new RunStore(storage, true).Read(1).floor, Is.EqualTo(floor), "Checkpoint floor");
                for (int key = 0; key < KeyRules.Required(Session.State); key++)
                {
                    int chest = Enumerable.Range(0, WorldMap.Current.chests.Length)
                        .Single(index => ChestRules.KeyAt(Session.State, index) == key);
                    yield return Use(StationKind.Chest, chest, () => ChestRules.Opened(Session.State, chest));
                    yield return Use(StationKind.Chest, chest, () => KeyRules.Taken(Session.State, key));
                }
                yield return Use(StationKind.Gate, 0, () => KeyRules.Unlocked(Session.State));
                if (floor < 5)
                {
                    // The room puzzles have their own tests: open the pedestal and wait for its cage to sink.
                    Assert.AreEqual(1, PuzzlePedestal.ReleaseAll(WorldMap.Current.gameObject.scene), "The artifact waits in a caged pedestal.");
                    var cage = UnityEngine.Object.FindAnyObjectByType<PuzzlePedestal>();
                    float opened = Time.realtimeSinceStartup + 5f;
                    while (cage.Progress < 1f && Time.realtimeSinceStartup < opened) yield return null;
                    Assert.That(cage.Progress, Is.EqualTo(1f));
                    yield return Use(StationKind.Part, floor);
                    Assert.That(Cat.held, Is.EqualTo(floor));
                    yield return Use(StationKind.HandIn);
                }
                else
                {
                    // Collect the local relic on the way to the vault. Deliver the bell last to avoid
                    // drawing the watcher into the vault before the quiet fragments are in their sockets.
                    foreach (int piece in new[] { 5, 4, 3, 1, 2 })
                    {
                        yield return Use(StationKind.Part, piece);
                        Assert.That(Cat.held, Is.EqualTo(piece));
                        int socket = -1;
                        float nearest = float.PositiveInfinity;
                        for (int i = 0; i < WorldMap.Current.sockets.Length; i++)
                        {
                            float distance = Flat(WorldMap.Current.sockets[i] - Cat.position);
                            if ((Session.State.sockets & (1 << i)) == 0 && distance < nearest)
                            {
                                nearest = distance;
                                socket = i;
                            }
                        }
                        Assert.That(socket, Is.GreaterThanOrEqualTo(0));
                        yield return Use(StationKind.Socket, socket);
                        Assert.That(Session.State.sockets & (1 << socket), Is.Not.Zero);
                    }
                    Assert.False(Session.State.exitOpen);
                    // The altar ritual: the start word, then three words in a row bring the last artifact.
                    Assert.False(Session.State.items.Single(item => item.id == 6).active, "The last artifact waits for the ritual.");
                    yield return Say("старт", () => Session.State.ritual == RitualRules.Chanting);
                    for (int word = 0; word < RitualRules.Needed; word++)
                    {
                        int count = Session.State.ritualCount;
                        yield return Say(VoiceLexicon.RitualCaption(Session.State.ritualWord, GameSettings.Language),
                            () => Session.State.ritualCount > count || Session.State.ritual == RitualRules.Done);
                    }
                    Assert.That(Session.State.ritual, Is.EqualTo(RitualRules.Done));
                    Assert.True(Session.State.items.Single(item => item.id == 6).active);
                    yield return Use(StationKind.Key, 6);
                    Assert.That(Cat.held, Is.EqualTo(6));
                    foreach (int number in new[] { 1, 4, 5 })
                    {
                        var lever = WorldMap.Current.GetComponentsInChildren<FinalLever>()
                            .Single(entry => entry.GetComponent<Station>().index == number);
                        yield return Use(StationKind.FinalLever, number, () => lever.Active);
                    }
                    yield return Use(StationKind.HandIn);
                    break;
                }
                if (floor >= 4) Assert.True(Session.State.chestGearFound, "Required chests guarantee gear by the fourth floor.");
                Assert.True(Session.State.exitOpen);
                Assert.Zero(Cat.held);
                Debug.Log($"MeowDeep traversal: Floor{floor}, HP={Cat.hp}, mask={Session.State.sockets}, exit open");
                var map = WorldMap.Current;
                var exit = map.exit;
                if (floor < 5)
                {
                    var deck = map.LiftDeck;
                    Assert.NotNull(deck);
                    Assert.True(deck.Raycast(new Ray(deck.bounds.center + Vector3.up * 2f, Vector3.down), out var feet, 4f));
                    exit = feet.point;
                }
                yield return WalkTo(exit, true);
            }
            yield return Ready("Lobby", 25);
            Assert.AreEqual(1, Session.State.victory);
            Assert.AreEqual(100, Cat.hp);
            Assert.AreEqual(2, Session.Unlocked);
            Assert.That(Session.Slot(1).status, Is.EqualTo(SlotCondition.Finished));
        }
    }
}
#endif
