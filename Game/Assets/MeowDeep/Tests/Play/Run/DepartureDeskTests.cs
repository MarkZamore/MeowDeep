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

        static IEnumerator Until(Func<bool> condition, string what = "the local game")
        {
            double limit = Time.realtimeSinceStartupAsDouble + 40;
            while (!condition() && Time.realtimeSinceStartupAsDouble < limit) yield return null;
            Assert.True(condition(), "Timed out waiting for " + what + ".");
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
            // Panels do not open while the arrival flight into the lobby holds the input.
            yield return Until(() => !ScreenCinema.BlocksInput, "the lobby arrival to finish");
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
        bool AimAt(StationKind kind, CrewMember actor = null)
        {
            actor ??= Local;
            var all = UnityEngine.Object.FindObjectsByType<Station>(FindObjectsSortMode.None);
            var target = Array.Find(all, station => station.kind == kind);
            Assert.NotNull(target);
            var collider = target.GetComponentInChildren<Collider>();
            Assert.NotNull(collider);
            Physics.SyncTransforms();
            var map = WorldMap.Current;
            actor.position = kind == StationKind.Shop ? map.shop :
                kind == StationKind.Departure ? map.exit :
                kind == StationKind.Incubator ? target.GetComponentInParent<Incubator>().Cradle : map.slots;
            var axis = CrewMotion.Eyes(actor);
            var forward = ActorTuning.Horizontal(collider.bounds.center - axis).normalized;
            var origin = ActorView.FaceEye(axis, axis + forward * ActorTuning.FaceDistance(actor.height));
            var look = Quaternion.LookRotation(collider.bounds.center - origin).eulerAngles;
            actor.yaw = look.y;
            actor.pitch = Mathf.DeltaAngle(0, look.x);
            return CrewMotion.Aim(actor) == target;
        }

        static Vector3 LiftPoint(WorldMap map)
        {
            Assert.NotNull(map.LiftDeck, "The floor must have a wooden cabin platform.");
            var bounds = map.LiftDeck.bounds;
            Assert.True(map.LiftDeck.Raycast(new Ray(bounds.center + Vector3.up * 2f, Vector3.down), out var hit, 4f));
            return hit.point + Vector3.up * .015f;
        }

        [UnityTest] public IEnumerator AStandingCatCanJumpAcrossAllThreeScratchPostTiers()
        {
            var map = WorldMap.Current;
            Assert.NotNull(map.scratchPost);
            var tiers = map.transform.Find("Scratch post collision").GetComponentsInChildren<MeshCollider>();
            Assert.That(tiers, Has.Length.EqualTo(3));
            System.Array.Sort(tiers, (first, second) => first.bounds.max.y.CompareTo(second.bounds.max.y));
            var firstTier = tiers[0].bounds.center;
            Local.position = new Vector3(firstTier.x + .92f, .025f, firstTier.z);
            Local.grounded = true;
            Local.velocity = Vector3.zero;
            Local.stamina = ActorTuning.StaminaCapacity;
            yield return null;
            for (int frame = 0; frame < 12 && !Local.grounded; frame++) CrewMotion.Step(Local, default, .02f);
            Assert.True(Local.grounded, "The cat must start the parkour on solid floor.");
            for (int i = 0; i < tiers.Length; i++)
            {
                var tier = tiers[i];
                bool landed = false;
                float highest = Local.position.y;
                for (int frame = 0; frame < 60; frame++)
                {
                    var delta = ActorTuning.Horizontal(tier.bounds.center - Local.position);
                    var look = delta.sqrMagnitude > .0001f ? Quaternion.LookRotation(delta).eulerAngles.y : Local.yaw;
                    CrewMotion.Step(Local, new PilotInput
                    {
                        yaw = look,
                        jump = frame == 0,
                        move = Vector2.up * Mathf.Clamp01(delta.magnitude * 2.7f)
                    }, .02f);
                    highest = Mathf.Max(highest, Local.position.y);
                    if (frame > 4 && Local.grounded && Mathf.Abs(Local.position.y - tier.bounds.max.y) < .08f &&
                        delta.sqrMagnitude < .22f * .22f)
                    {
                        landed = true;
                        break;
                    }
                }
                Assert.True(landed, $"Tier {i + 1}: cat at {Local.position}, apex {highest}, deck {tier.bounds}.");
            }
        }

        [UnityTest] public IEnumerator TheDescentPlacardMovesWithTheLobbyDoor()
        {
            var map = WorldMap.Current;
            var door = map.lobbyDoor;
            var leaf = door.Find("SM_Door");
            Assert.NotNull(leaf);
            var mesh = leaf.GetComponent<MeshFilter>().sharedMesh;
            Assert.True(mesh.isReadable);
            // The plate lettering is the thin raised mesh near the upper centre, on the hall side.
            var vertices = mesh.vertices;
            int letter = Array.FindIndex(vertices, point =>
            {
                var world = leaf.TransformPoint(point);
                return Mathf.Abs(world.x) < .24f && world.y is > 2.43f and < 2.53f && world.z is > -5.08f and < -5.05f;
            });
            Assert.GreaterOrEqual(letter, 0, "The letters must be mounted in the moving mesh.");
            var local = door.InverseTransformPoint(leaf.TransformPoint(vertices[letter]));
            var original = leaf.TransformPoint(vertices[letter]);
            Assert.True(Session.SelectSlot(1, 1, false, false), Session.Message);
            Assert.True(Session.Depart(), Session.Message);
            yield return Until(() => door && Quaternion.Angle(door.localRotation, Quaternion.identity) > 60f, "lobby door swing");
            var moving = leaf.TransformPoint(vertices[letter]);
            Assert.That(Vector3.Distance(original, moving), Is.GreaterThan(.5f));
            Assert.That(Vector3.Distance(moving, door.TransformPoint(local)), Is.LessThan(.001f));
        }

        [UnityTest] public IEnumerator WalletSurvivesASeparateSessionAndIgnoresAnOldSlotBalance()
        {
            Local.SetCoins(12);
            Assert.True(Session.Admit("wallet-guest", "Барс", out _, 35, 4));
            var guest = Session.State.Find("wallet-guest");
            Assert.That(guest.coins, Is.EqualTo(35));
            guest.SetCoins(31);
            guest.ImportCoins(35, 4);
            Assert.That(guest.coins, Is.EqualTo(31), "An older balance must not roll back a purchase.");
            var original = RunCheckpoint.AtEntry(1, 1, 0, Session.State.crew);
            Array.Find(original.health, entry => entry.id == Local.id).coins = 40;
            disk.Save(disk.Read(2), original);

            Session.Leave();
            yield return Until(() => SceneManager.GetActiveScene().name == "Menu");
            Session.TestMode = true;
            Session.HostReady("test-host", "Рысь");
            yield return Until(() => !Session.State.transitioning && SceneManager.GetActiveScene().name == "Lobby");
            Assert.That(Local.coins, Is.EqualTo(12));
            Assert.True(Session.SelectSlot(2, 1, true, false));
            Assert.True(Session.Depart());
            yield return Until(() => !Session.State.transitioning && SceneManager.GetActiveScene().name == "Floor1");
            Assert.That(Local.coins, Is.EqualTo(12));
        }

        [UnityTest] public IEnumerator TheLiftLeavesWithTheWholeSquadInsideAndRestartRestoresTheEntry()
        {
            Assert.True(Session.Admit("lift-guest", "Барс", out _));
            Assert.True(Session.SelectSlot(1, 1, false, false));
            Assert.True(Session.Depart());
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor1" &&
                !Session.State.transitioning && !ScreenCinema.BlocksInput, "floor one");
            Assert.That(ScreenCinema.FloorCard, Is.EqualTo("Этаж 1"), "The floor card greets the squad.");
            var state = Session.State;
            var map = WorldMap.Current;
            var guest = state.Find("lift-guest");
            Local.hp = 50;
            state.gateKeys = 1;
            Local.position = LiftPoint(map);
            yield return Until(() => Array.IndexOf(state.elevatorVisitors, Local.id) >= 0, "the host in the lift");
            Assert.True(Session.RestartFloor());
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor1" &&
                !Session.State.transitioning && !ScreenCinema.BlocksInput, "the restarted floor");
            Assert.That(Local.hp, Is.EqualTo(100));
            Assert.That(state.gateKeys, Is.Zero);
            Assert.That(state.elevatorVisitors, Is.Empty);

            state.exitOpen = true;
            state.delivered = 1;
            Local.position = LiftPoint(WorldMap.Current);
            yield return Until(() => Array.IndexOf(state.elevatorVisitors, Local.id) >= 0, "the host in the lift");
            yield return new WaitForSeconds(.3f);
            Assert.That(state.floor, Is.EqualTo(1), "The guest is not in the lift yet.");
            StringAssert.Contains("1 из 2", GameScreen.LiftCall(state, Local));
            // A cat that stepped in once and left again does not count: the squad must stand inside together.
            Local.position = WorldMap.Current.spawns[0];
            yield return Until(() => Array.IndexOf(state.elevatorVisitors, Local.id) < 0, "the host leaving the lift");
            guest.position = LiftPoint(WorldMap.Current);
            yield return new WaitForSeconds(.3f);
            Assert.That(state.floor, Is.EqualTo(1), "The host left the lift.");
            Local.position = LiftPoint(WorldMap.Current) + WorldMap.Current.LiftDoorway * -.6f;
            yield return Until(() => state.floor == 2, "the lift leaving with both cats inside");
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor2" &&
                !Session.State.transitioning && !ScreenCinema.BlocksInput, "floor two");
            Assert.That(ScreenCinema.FloorCard, Is.EqualTo("Этаж 2"));
            map = WorldMap.Current;
            float facing = Quaternion.LookRotation(map.LiftDoorway).eulerAngles.y;
            foreach (var cat in new[] { Local, guest })
            {
                Assert.True(map.StandingOnLift(cat), $"{cat.name} arrives in the lift");
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(cat.yaw, facing)), Is.LessThan(1f), $"{cat.name} faces the doorway");
            }
            Assert.That(state.exitOpen, Is.False, "Arriving in the lift does not leave the new floor.");
        }

        [UnityTest] public IEnumerator TheSquadArrivesInTheLiftFacingItsOpenDoorway()
        {
            for (int floor = 2; floor <= 5; floor++)
            {
                Session.Leave();
                yield return Until(() => SceneManager.GetActiveScene().name == "Menu");
                yield return SceneManager.LoadSceneAsync("Floor" + floor);
                yield return Until(() => !Session.State.transitioning && WorldMap.Current);
                Physics.SyncTransforms();
                var map = WorldMap.Current;
                Assert.NotNull(map.LiftDeck, map.name);
                var pads = new Vector3[6];
                for (int i = 0; i < pads.Length; i++)
                {
                    Assert.True(map.LiftPad(i, out pads[i], out float yaw), $"{map.name} pad {i}");
                    var probe = new CrewMember { position = pads[i], grounded = true };
                    Assert.True(map.StandingOnLift(probe), $"{map.name} pad {i} is on the deck");
                    for (int j = 0; j < i; j++)
                        Assert.That(Vector3.Distance(pads[i], pads[j]), Is.GreaterThan(.9f), $"{map.name} pads {i} and {j}");
                    // The preview cat of the directly opened floor already stands on its own pad: only cats may share the room.
                    float radius = ActorTuning.CapsuleRadius;
                    var blockers = Physics.OverlapCapsule(pads[i] + Vector3.up * (radius + .06f), pads[i] + Vector3.up * (1.5f - radius),
                        radius, ~0, QueryTriggerInteraction.Ignore);
                    foreach (var blocker in blockers)
                        Assert.NotNull(blocker.GetComponentInParent<ActorView>(), $"{map.name} pad {i} is blocked by {blocker.name}");
                    // Every cat faces the doorway, and the middle of each row looks straight out through it.
                    var forward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                    Assert.That(Vector3.Angle(forward, map.LiftDoorway), Is.LessThan(1f));
                    if (i % 3 == 0)
                        foreach (var sight in Physics.RaycastAll(pads[i] + Vector3.up * 1.1f, forward, 3f, ~0, QueryTriggerInteraction.Ignore))
                            Assert.NotNull(sight.collider.GetComponentInParent<ActorView>(),
                                $"{map.name} pad {i} looks at {sight.collider.name}");
                }
                // The host of the opened floor arrived on its pad, facing out of the lift.
                var host = Local;
                Assert.That(Vector3.Distance(ActorTuning.Horizontal(host.position), ActorTuning.Horizontal(pads[Mathf.Clamp(host.index, 0, 5)])),
                    Is.LessThan(.3f), $"{map.name} host on its pad");
                Assert.That(Vector3.Angle(Quaternion.Euler(0, host.yaw, 0) * Vector3.forward, map.LiftDoorway), Is.LessThan(1f),
                    $"{map.name} host faces the doorway");
            }
        }

        // The pause menu opens through the screen's own page switch, as Esc does.
        static void OpenPage(string name)
        {
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static |
                System.Reflection.BindingFlags.Instance;
            var screen = typeof(GameScreen).GetField("instance", flags).GetValue(null);
            var pages = typeof(GameScreen).GetNestedType("ScreenPage", flags);
            typeof(GameScreen).GetMethod("Show", flags).Invoke(screen, new[] { Enum.Parse(pages, name) });
        }

        [UnityTest] public IEnumerator PauseStopsTheWorldOnlyForASoloCat([Values(false, true)] bool solo)
        {
            if (solo)
            {
                Session.Leave();
                yield return Until(() => SceneManager.GetActiveScene().name == "Menu");
                Session.TestMode = true;
                Session.Solo();
                yield return Until(() => SceneManager.GetActiveScene().name == "Lobby" &&
                    !Session.State.transitioning && !ScreenCinema.BlocksInput);
            }
            try
            {
                OpenPage("Pause");
                yield return null;
                yield return null;
                float physics = Time.fixedTime;
                for (int frame = 0; frame < 10; frame++) yield return null;
                Assert.AreEqual(solo ? 0f : 1f, Time.timeScale);
                Assert.AreEqual(solo, AudioListener.pause);
                Assert.AreEqual(solo, Time.fixedTime == physics, "Physics and the host simulation stop only when alone.");
                OpenPage("Settings");
                yield return null;
                Assert.AreEqual(solo ? 0f : 1f, Time.timeScale, "Settings opened from the pause keep the world still.");
                OpenPage("Play");
                yield return null;
                Assert.AreEqual(1f, Time.timeScale);
                Assert.False(AudioListener.pause);
            }
            finally
            {
                OpenPage("Play");
            }
            yield return null;
            Assert.AreEqual(1f, Time.timeScale);
        }

        [UnityTest] public IEnumerator AnIncubatorStaysOffWithoutCoins([Values(false, true)] bool solo)
        {
            if (solo)
            {
                Session.Leave();
                yield return Until(() => SceneManager.GetActiveScene().name == "Menu");
                Session.TestMode = true;
                Session.Solo();
                yield return Until(() => SceneManager.GetActiveScene().name == "Lobby" &&
                    !Session.State.transitioning && !ScreenCinema.BlocksInput);
            }
            Local.coins = 0;
            Assert.True(Session.SelectSlot(1, 1, false, false));
            Assert.True(Session.Depart());
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor1" &&
                !Session.State.transitioning && !ScreenCinema.BlocksInput);
            Assert.AreEqual(0, Local.coins, "The run starts with an empty purse.");
            Assert.False(Session.State.incubatorActive, "A fresh floor starts with the incubator off.");
            Assert.True(AimAt(StationKind.Incubator));
            Session.Interact(Session.LocalId);
            for (int frame = 0; frame < 5; frame++) yield return new WaitForFixedUpdate();
            Assert.False(Session.State.incubatorActive, "The interact key must not activate it for free.");
            Assert.False(Local.rebirthPaid);
            Session.Damage(Local.id, 100);
            for (int frame = 0; frame < 120; frame++) yield return new WaitForFixedUpdate();
            Assert.False(Session.State.incubatorActive);
            Assert.That(Local.rebirthIn, Is.EqualTo(0f), "An unpaid incubator must not bring the cat back.");
        }

        [UnityTest] public IEnumerator APrepaidSoloIncubatorReturnsToItsFloorAndStaysActive()
        {
            Session.Leave();
            yield return Until(() => SceneManager.GetActiveScene().name == "Menu");
            Session.TestMode = true;
            Session.Solo();
            yield return Until(() => SceneManager.GetActiveScene().name == "Lobby" &&
                !Session.State.transitioning && !ScreenCinema.BlocksInput);
            Local.coins = 30;
            Assert.True(Session.SelectSlot(1, 1, false, false));
            Assert.True(Session.Depart());
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor1" &&
                !Session.State.transitioning && !ScreenCinema.BlocksInput);
            var capsule = WorldMap.Current.GetComponentInChildren<Incubator>();
            Assert.NotNull(capsule);
            var use = typeof(Expedition).GetMethod("UseIncubator",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            use.Invoke(Session, new object[] { Local, capsule });
            Assert.True(Local.rebirthPaid);
            Assert.That(Local.coins, Is.EqualTo(30 - capsule.Price));
            Session.State.delivered = 1;
            Session.State.exitOpen = true;
            Local.position = LiftPoint(WorldMap.Current);
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor2" &&
                !Session.State.transitioning && !ScreenCinema.BlocksInput);
            Session.Damage(Local.id, 100);
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor1" &&
                !Session.State.transitioning && !ScreenCinema.BlocksInput, "the earlier incubator floor");
            Assert.That(Local.hp, Is.EqualTo(100));
            Assert.True(Local.rebirthPaid);
            int balance = Local.coins;
            Session.Damage(Local.id, 100);
            yield return Until(() => Local.hp == 100, "repeat revival at the same capsule");
            Assert.AreEqual(balance, Local.coins);
            Assert.That(Local.coins, Is.LessThan(30));
            Assert.That(disk.Read(1).floor, Is.EqualTo(1));
        }

        [UnityTest] public IEnumerator OneIncubatorPaymentBringsBackTheEntireCrewOnEveryFloor()
        {
            const string guestId = "incubator-guest";
            var previousEncounters = EncounterRules.TestDisabled;
            EncounterRules.TestDisabled = true;
            try
            {
                for (int floor = 1; floor <= 5; floor++)
                {
                    if (floor != 1)
                    {
                        Session.Leave();
                        yield return Until(() => SceneManager.GetActiveScene().name == "Menu");
                        Session.TestMode = true;
                        Session.HostReady("test-host", "Рысь");
                        yield return Until(() => SceneManager.GetActiveScene().name == "Lobby" && !Session.State.transitioning &&
                            !ScreenCinema.BlocksInput);
                    }
                    Assert.True(Session.Admit(guestId, "Барс", out _));
                    var entry = RunCheckpoint.AtEntry(floor, 1, (1 << (floor - 1)) - 1, Session.State.crew);
                    disk.Save(disk.Read(floor == 5 ? 3 : 1), entry);
                    int slot = floor == 5 ? 3 : 1;
                    Assert.True(Session.SelectSlot(slot, 1, true, false), Session.Message);
                    Assert.True(Session.Depart(), Session.Message);
                    yield return Until(() => SceneManager.GetActiveScene().name == "Floor" + floor &&
                        !Session.State.transitioning && !ScreenCinema.BlocksInput, "incubator floor " + floor);
                    var map = WorldMap.Current;
                    var incubator = map.GetComponentInChildren<Incubator>();
                    Assert.NotNull(incubator);
                    var guest = Session.State.Find(guestId);
                    Local.SetCoins(10);
                    var use = typeof(Expedition).GetMethod("UseIncubator",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    use.Invoke(Session, new object[] { Local, incubator });
                    use.Invoke(Session, new object[] { Local, incubator });
                    Assert.True(disk.Read(slot).checkpoint.incubatorActive, "Activation is saved.");
                    int balance = Local.coins;
                    Assert.AreEqual(10 - incubator.Price, balance);
                    for (int attempt = 0; attempt < 2; attempt++)
                    {
                        Session.Damage(Local.id, 100);
                        if (attempt == 0) Session.Damage(guest.id, 100);
                        else Session.FallIntoPit(guest, map.spawns[0]);
                        Assert.Zero(Local.hp);
                        Assert.Zero(guest.hp);
                        yield return Until(() => Local.hp == 100 && guest.hp == 100, "two revivals at floor " + floor);
                        Assert.Less(Vector3.Distance(Local.position, incubator.Cradle), 3.5f);
                        Assert.Less(Vector3.Distance(guest.position, incubator.Cradle), 3.5f);
                        Assert.Greater(Vector3.Distance(Local.position, guest.position), .51f);
                        Assert.AreEqual(balance, Local.coins);
                        Local.biteProtection = guest.biteProtection = 0f;
                    }
                }
            }
            finally { EncounterRules.TestDisabled = previousEncounters; }
        }

        [UnityTest] public IEnumerator TheMainDrainHasAFloorAndTheBankIsOneNormalJumpAway()
        {
            Session.Leave();
            yield return Until(() => SceneManager.GetActiveScene().name == "Menu");
            yield return SceneManager.LoadSceneAsync("Floor4");
            yield return Until(() => !Session.State.transitioning && WorldMap.Current);
            var map = WorldMap.Current;
            var mesh = Array.Find(map.GetComponentsInChildren<MeshFilter>(), part => part.name == FloodWater.MainDrainSurface);
            Assert.NotNull(mesh);
            var bottom = mesh.transform.Find(FloodWater.MainDrainFloor).GetComponent<MeshCollider>();
            var bounds = bottom.bounds;
            bool eastWest = bounds.size.x > bounds.size.z;
            var along = eastWest ? Vector3.right : Vector3.forward;
            var across = eastWest ? Vector3.forward : Vector3.right;
            float length = eastWest ? bounds.size.x : bounds.size.z;
            float width = eastWest ? bounds.size.z : bounds.size.x;

            Physics.SyncTransforms();
            for (int section = -1; section <= 1; section++)
                Assert.True(bottom.Raycast(new Ray(bounds.center + along * (section * length * .30f) + Vector3.up, Vector3.down),
                    out _, 2f), "The channel needs a solid bottom along its whole course.");

            Local.position = bounds.center + Vector3.up * 1.05f;
            Local.grounded = false;
            Local.velocity = Vector3.zero;
            for (int tick = 0; tick < 80 && !Local.grounded; tick++) CrewMotion.Step(Local, default, .02f);
            Assert.True(Local.grounded, $"The cat fell through the main channel to {Local.position}.");
            Assert.That(Local.position.y, Is.EqualTo(bounds.max.y).Within(.08f));
            Local.hp = 100;
            Local.waterTime = 0;
            FloodWater.Tick(Session, 1f);
            Assert.AreEqual(95, Local.hp);
            FloodWater.Tick(Session, 1f);
            Assert.AreEqual(90, Local.hp);

            var shore = bounds.center + across * (width * .5f + .23f);
            Assert.True(Physics.Raycast(shore + Vector3.up * .7f, Vector3.down, out var bank, .9f,
                Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Crew"), QueryTriggerInteraction.Ignore));
            Assert.That(bank.point.y - bounds.max.y, Is.InRange(.14f, ActorTuning.JumpHeight));
            float yaw = Quaternion.LookRotation(across).eulerAngles.y;
            for (int tick = 0; tick < 42; tick++)
            {
                float remaining = Vector3.Dot(shore + across * .22f - Local.position, across);
                CrewMotion.Step(Local, new PilotInput { yaw = yaw, jump = tick == 0,
                    move = Vector2.up * Mathf.Clamp01(remaining * 3f) }, .02f);
                if (tick > 4 && Local.grounded && Local.position.y >= bank.point.y - .06f) break;
            }
            Assert.True(Local.grounded);
            Assert.That(Local.position.y, Is.GreaterThanOrEqualTo(bank.point.y - .06f), "One jump reaches the bank.");
            FloodWater.Tick(Session, 1f);
            Assert.AreEqual(90, Local.hp, "The bank is dry.");
        }

        [UnityTest] public IEnumerator WaterSupportsTheCatAndCostsFiveHealthPerSecond()
        {
            Session.Leave();
            yield return Until(() => SceneManager.GetActiveScene().name == "Menu");
            yield return SceneManager.LoadSceneAsync("Floor4");
            yield return Until(() => !Session.State.transitioning && WorldMap.Current);
            var map = WorldMap.Current;
            var ground = Array.Find(map.GetComponentsInChildren<BoxCollider>(), box => box.name == "Submerged floor");
            Assert.NotNull(ground);
            var shore = Array.Find(map.GetComponentsInChildren<BoxCollider>(), box => box.name == "SM_East_bank Support");
            Assert.NotNull(shore);
            Assert.That(shore.bounds.max.y - ground.bounds.max.y, Is.InRange(.22f, ActorTuning.JumpHeight));
            Local.position = ground.bounds.center + Vector3.up * (ground.bounds.extents.y + .02f);
            Local.hp = 100;
            Local.waterTime = 0;
            FloodWater.Tick(Session, .75f);
            Assert.AreEqual(100, Local.hp);
            FloodWater.Tick(Session, .25f);
            Assert.AreEqual(95, Local.hp);
            FloodWater.Tick(Session, 1f);
            Assert.AreEqual(90, Local.hp);
            Local.position += Vector3.up * .5f;
            FloodWater.Tick(Session, 1f);
            Assert.AreEqual(90, Local.hp);
        }

        [UnityTest] public IEnumerator AllFourCabinsHaveAPhysicalWoodenDeck()
        {
            for (int floor = 1; floor <= 4; floor++)
            {
                Session.Leave();
                yield return Until(() => SceneManager.GetActiveScene().name == "Menu");
                yield return SceneManager.LoadSceneAsync("Floor" + floor);
                yield return Until(() => !Session.State.transitioning && WorldMap.Current);
                var map = WorldMap.Current;
                var feet = LiftPoint(map);
                var probe = new CrewMember { position = feet, grounded = true };
                Assert.True(map.StandingOnLift(probe), map.name);
                probe.grounded = false;
                Assert.False(map.StandingOnLift(probe), map.name);
                probe.grounded = true;
                probe.position += Vector3.right * (map.LiftDeck.bounds.size.x + .3f);
                Assert.False(map.StandingOnLift(probe), map.name);
            }
        }

        [UnityTest] public IEnumerator AnOpenedMimicLeavesTheChestPosition()
        {
            // The mimic is the fourth floor's enemy.
            Session.Leave();
            yield return Until(() => SceneManager.GetActiveScene().name == "Menu");
            yield return SceneManager.LoadSceneAsync("Floor4");
            yield return Until(() => !Session.State.transitioning && WorldMap.Current);
            WatcherBrain Mimic() => Array.Find(UnityEngine.Object.FindObjectsByType<WatcherBrain>(FindObjectsSortMode.None),
                brain => brain.Kind == EnemyKind.Mimic);
            yield return Until(() => Mimic(), "the disguised mimic");
            var mimic = Mimic();
            var map = WorldMap.Current;
            int index = Session.State.mimicChestIndex;
            var chest = map.chests[index];
            Vector3 start = mimic.transform.position;
            Assert.True(ChestRules.Open(Session.State, Local, index, EncounterDirector.WakeMimic));
            chest.RevealMimic();
            var route = new UnityEngine.AI.NavMeshPath();
            Assert.True(UnityEngine.AI.NavMesh.SamplePosition(start, out var from, 1.1f, UnityEngine.AI.NavMesh.AllAreas));
            for (int angle = 0; angle < 360; angle += 30)
            {
                var candidate = start + Quaternion.Euler(0, angle, 0) * Vector3.forward * 4f;
                if (!UnityEngine.AI.NavMesh.SamplePosition(candidate, out var to, .7f, UnityEngine.AI.NavMesh.AllAreas) ||
                    !UnityEngine.AI.NavMesh.CalculatePath(from.position, to.position, UnityEngine.AI.NavMesh.AllAreas, route) ||
                    route.status != UnityEngine.AI.NavMeshPathStatus.PathComplete) continue;
                Local.position = to.position;
                mimic.Hear(to.position, 10f, false);
                break;
            }
            yield return Until(() => mimic && !mimic.Disguised && mimic.GetComponent<CharacterController>().enabled);
            mimic.Hear(Local.position, 10f, false);
            yield return Until(() => Vector3.Distance(start, mimic.transform.position) > .5f, "mimic movement after opening");
        }

        [UnityTest] public IEnumerator CrosshairPicksTheVisibleRelicAtStandingAndCrouchingHeight()
        {
            Assert.True(Session.Depart());
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor1" &&
                !Session.State.transitioning && !ScreenCinema.BlocksInput);
            var map = WorldMap.Current;
            var display = map.GetComponent<WorldDisplay>();
            var relic = Session.State.items[0];
            var view = display.items[0];
            var basePoint = map.spawns[0];
            var forward = Quaternion.Euler(0, Local.yaw, 0) * Vector3.forward;
            relic.position = basePoint + forward * .86f + Vector3.up * .2f;
            Local.position = basePoint;
            yield return null;
            yield return null;
            var pickup = Array.Find(view.GetComponents<BoxCollider>(), shape => shape.isTrigger);
            Assert.True(pickup.enabled);
            var station = view.GetComponent<Station>();
            foreach (float height in new[] { ActorTuning.StandingHeight, ActorTuning.CrouchHeight })
            {
                Local.height = height;
                var face = ActorView.FaceEye(CrewMotion.Eyes(Local), CrewMotion.Face(Local));
                var look = Quaternion.LookRotation(pickup.bounds.center - face).eulerAngles;
                Assert.AreEqual(station, CrewMotion.Aim(Local, look.y, Mathf.DeltaAngle(0, look.x)));
            }
        }

        [UnityTest] public IEnumerator ShopStandOpensTheShopPanel()
        {
            Assert.False(Session.OrderFromShop(1));
            Assert.True(AimAt(StationKind.Shop), "The shop cannot be reached by aiming at its collider.");
            Session.Submit(new PilotInput { interact = true, yaw = Local.yaw, pitch = Local.pitch });
            yield return Until(() => GameScreen.CurrentPage == "Slots");
            Assert.False(Session.OrderFromShop(1));
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            var ui = typeof(GameScreen).GetField("instance", flags).GetValue(null);
            typeof(GameScreen).GetField("selectedSlot", flags).SetValue(ui, 1);
            typeof(GameScreen).GetMethod("Pick", flags).Invoke(ui, new object[] { false, false });
            yield return Until(() => GameScreen.CurrentPage == "Shop");
            Assert.True(Session.HasPreparedRun);
            Assert.AreEqual("Lobby", Session.State.scene);
        }

        [UnityTest] public IEnumerator ShopFillsTheExistingHotbarAndPurchasedItemsWorkOnTheFloor()
        {
            Assert.True(Session.SelectSlot(1, 1, false, false));
            IEnumerator Order(int order, ShopResult result)
            {
                Assert.True(AimAt(StationKind.Shop));
                int receiptBefore = Local.shopReceipt;
                Assert.True(Session.OrderFromShop(order));
                Session.Submit(new PilotInput { yaw = Local.yaw, pitch = Local.pitch });
                yield return Until(() => Local.shopReceipt != receiptBefore);
                Assert.AreEqual(result, Local.shopResult);
            }

            yield return Order(1, ShopResult.NotEnoughCoins);
            Local.coins = 4;
            yield return Order(1, ShopResult.Purchased);
            yield return Order(2, ShopResult.Purchased);
            yield return Order(3, ShopResult.Purchased);
            yield return Order(2, ShopResult.InventoryFull);
            Assert.AreEqual(1, Local.coins);
            CollectionAssert.AreEqual(new[] { LootKinds.Slot(LootKinds.Lantern, ""),
                LootKinds.Slot(LootKinds.Potion, ""), LootKinds.Slot(LootKinds.Club, "") }, Local.quickSlots);
            foreach (var item in ShopCatalog.Items)
            {
                string resource = "MeowDeep/" + LootKinds.Find(item.kind).visual;
                var visual = Resources.Load<GameObject>(resource);
                Assert.NotNull(visual, resource);
                Assert.NotNull(Resources.Load<Texture2D>(resource + "Icon"));
                foreach (var material in visual.GetComponentInChildren<MeshRenderer>().sharedMaterials)
                    Assert.NotNull(material.GetTexture("_BaseMap"), material.name);
            }
            Assert.True(Hotbar.Select(1, Local));
            Light HandLight() => Array.Find(LooseItems.Current.GetComponentsInChildren<Light>(),
                value => value.type == LightType.Point && value.range >= 7f);
            yield return Until(() => LooseItems.Current && HandLight());
            string fullLantern = LootKinds.Slot(LootKinds.Lantern, "");
            yield return Until(() => Local.quickSlots[0] != null && Local.quickSlots[0] != fullLantern);
            Assert.True(Hotbar.Select(2, Local));
            string storedLantern = Local.quickSlots[0];
            yield return Until(() => !HandLight());

            Assert.True(Session.SelectSlot(1, 1, false, false));
            Assert.True(Session.Depart(), Session.Message);
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor1" && !Session.State.transitioning);
            Assert.AreEqual(LootKinds.Slot(LootKinds.Potion, ""), LootKinds.InPaws(Local));
            Assert.False(KeyRules.Take(Session.State, Local, 0, false), "The purchased gear occupies all three slots.");
            int previous = Local.lastInput;
            Session.Submit(new PilotInput { useItem = true, yaw = Local.yaw, pitch = Local.pitch });
            yield return Until(() => Local.lastInput > previous);
            Assert.AreEqual(LootKinds.Slot(LootKinds.Potion, ""), LootKinds.InPaws(Local));

            Local.hp = 35;
            Session.Submit(new PilotInput { useItem = true, yaw = Local.yaw, pitch = Local.pitch });
            yield return Until(() => Local.hp == 75);
            Assert.IsNull(Local.quickSlots[1]);
            Assert.AreEqual(Hotbar.Hands, Local.selectedSlot);
            Assert.True(KeyRules.Take(Session.State, Local, 0, false));
            Assert.AreEqual(KeyRules.Key(0), LootKinds.InPaws(Local));
            Assert.AreEqual(1, KeyRules.Insert(Session.State, Local));
            Assert.AreEqual(storedLantern, Local.quickSlots[0], "The stored lantern keeps its remaining durability across floors.");

            Assert.True(Hotbar.Select(3, Local));
            Session.Submit(new PilotInput { useItem = true, yaw = Local.yaw, pitch = -78f });
            yield return Until(() => Local.clubRecovery > 0);
            Assert.AreEqual(LootKinds.Slot(LootKinds.Club, ""), LootKinds.InPaws(Local));
        }

        [UnityTest] public IEnumerator HostChargesOnlyTheGuestWhoIsAimingAtTheShop()
        {
            Assert.True(Session.SelectSlot(1, 1, false, false));
            Assert.True(Session.Admit("shop-guest", "Уголёк", out var reason), reason);
            var guest = Session.State.Find("shop-guest");
            guest.coins = 2;
            Assert.True(AimAt(StationKind.Shop, guest));
            var request = new PilotInput { sequence = 1, shopOrder = 1, yaw = guest.yaw + 180f, pitch = guest.pitch,
                sceneEpoch = Session.State.sceneEpoch, hostEpoch = Session.State.hostEpoch };
            Session.HostInput(guest.id, request);
            yield return Until(() => guest.shopReceipt == 1);
            Assert.AreEqual(ShopResult.TooFar, guest.shopResult);
            Assert.AreEqual(2, guest.coins);

            Assert.True(AimAt(StationKind.Shop, guest));
            request.sequence = 2;
            request.yaw = guest.yaw;
            request.pitch = guest.pitch;
            Session.HostInput(guest.id, request);
            Session.HostInput(guest.id, request);
            yield return Until(() => guest.shopReceipt == 2);
            Assert.AreEqual(ShopResult.Purchased, guest.shopResult);
            Assert.AreEqual(1, guest.coins);
            Assert.AreEqual(LootKinds.Slot(LootKinds.Lantern, ""), guest.quickSlots[0]);
            Assert.IsNull(guest.quickSlots[1]);
            CollectionAssert.AreEqual(new string[Hotbar.Size], Local.quickSlots);
        }

        [UnityTest] public IEnumerator WardrobeRugPreviewsFurUntilTheCatWalksOff()
        {
            var map = WorldMap.Current;
            Local.position = map.color + Vector3.up * .05f;
            Local.velocity = Vector3.zero;
            yield return Until(() => GameScreen.CurrentPage == "Colors", "the colour panel on the rug");
            Assert.True(GameScreen.WardrobeOpen);
            for (int color = 0; color < CrewMember.CoatCount; color++)
            {
                Session.ChooseColor(color);
                Assert.AreEqual(color, Local.color);
            }
            Assert.AreEqual(5, Local.color);
            Local.position = OffTheRug(map);
            Local.velocity = Vector3.zero;
            yield return Until(() => GameScreen.CurrentPage == "Play", "the panel to close off the rug");
            Assert.AreEqual(5, Local.color);
            Assert.AreEqual("Lobby", Session.State.scene);

            AimAtWardrobeEdge(Local, map);
            bool reopened = false;
            void TrackPanel(string panel) => reopened |= panel == "Colors";
            Expedition.PanelRequested += TrackPanel;
            try
            {
                Session.Submit(new PilotInput { interact = true, yaw = Local.yaw, pitch = Local.pitch });
                Assert.True(reopened);
                Session.ChooseColor(2);
                Assert.AreEqual(2, Local.color);
            }
            finally { Expedition.PanelRequested -= TrackPanel; }
        }

        // Open floor 2.6 m from the rug towards the middle of the hall, beyond the radius that keeps the panel open.
        static Vector3 OffTheRug(WorldMap map)
        {
            var away = -map.color;
            away.y = 0;
            away = away.sqrMagnitude < .01f ? Vector3.forward : away.normalized;
            var spot = map.color + away * 2.6f;
            spot.y = map.color.y + .02f;
            if (Physics.Raycast(spot + Vector3.up * 3f, Vector3.down, out var ground, 6f,
                Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Crew"), QueryTriggerInteraction.Ignore))
                spot.y = ground.point.y + .02f;
            return spot;
        }

        static void AimAtWardrobeEdge(CrewMember actor, WorldMap map)
        {
            var offset = actor.position - map.color;
            offset.y = 0;
            Assert.That(offset.magnitude, Is.GreaterThan(1.5f));
            var target = map.color + offset.normalized * 1.25f;
            var look = Quaternion.LookRotation(target - CrewMotion.Eyes(actor)).eulerAngles;
            actor.yaw = look.y;
            actor.pitch = Mathf.DeltaAngle(0, look.x);
            var station = CrewMotion.Aim(actor);
            Assert.NotNull(station);
            Assert.AreEqual(StationKind.Color, station.kind);
        }

        [UnityTest] public IEnumerator WardrobeCommandsApplyOnlyToTheGuestInTheCurrentEpoch()
        {
            Assert.True(Session.Admit("guest", "Рысь", out var reason), reason);
            var map = WorldMap.Current;
            var guest = Session.State.Find("guest");
            guest.position = map.color + Vector3.up * .05f;
            guest.velocity = Vector3.zero;
            int originalHostColor = Local.color;
            var action = new PilotInput { sequence = 1, sceneEpoch = Session.State.sceneEpoch,
                hostEpoch = Session.State.hostEpoch - 1, colorSelection = 6, quickSlot = 3 };
            Session.HostInput(guest.id, action);
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(0, guest.color);
            Assert.AreEqual(0, guest.selectedSlot);
            action.hostEpoch = Session.State.hostEpoch;
            Session.HostInput(guest.id, action);
            yield return Until(() => guest.color == 5 && guest.selectedSlot == 3);
            Assert.AreEqual(originalHostColor, Local.color);
            Assert.AreEqual(0, Local.selectedSlot);

            // Off the rug the guest chooses a colour by aiming at the wardrobe.
            guest.position = OffTheRug(map);
            guest.velocity = Vector3.zero;
            AimAtWardrobeEdge(guest, map);
            action.sequence = 2;
            action.quickSlot = 0;
            action.colorSelection = 3;
            action.yaw = guest.yaw;
            action.pitch = guest.pitch;
            Session.HostInput(guest.id, action);
            yield return Until(() => guest.color == 2);

            guest.position = map.color + Vector3.right * 5f;
            action.sequence = 3;
            action.colorSelection = 4;
            Session.HostInput(guest.id, action);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(2, guest.color);
        }

        [UnityTest] public IEnumerator PreparedRunStaysInLobbyAndRechecksTheSlotAtTheDoor()
        {
            disk.Save(disk.Read(3), RunCheckpoint.AtEntry(1, 1, 0, Session.State.crew));
            Assert.False(Session.Depart());
            var empty = disk.Read(1);
            Assert.True(Session.SelectSlot(1, 1, false, false));
            Assert.True(empty.SameVersion(disk.Read(1)));
            Assert.AreEqual("Lobby", Session.State.scene);
            Assert.True(Session.HasPreparedRun);
            var changed = disk.Save(empty, RunCheckpoint.AtEntry(3, 1, 3, Session.State.crew));
            Assert.True(AimAt(StationKind.Departure));
            Session.Interact(Session.LocalId);
            yield return null;
            Assert.AreEqual("Lobby", Session.State.scene);
            Assert.True(changed.SameVersion(disk.Read(1)));
            Assert.False(Session.HasPreparedRun);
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

        [UnityTest] public IEnumerator LobbyTestCubeCanBePickedUpButCannotBeThrownOrDropped()
        {
            Station Cube() => Array.Find(UnityEngine.Object.FindObjectsByType<Station>(FindObjectsSortMode.None),
                station => station.kind == StationKind.Loot);
            Assert.IsEmpty(Session.State.loot);
            Session.State.loot = new[] { new Loot { id = 1, kind = LootKinds.TestCube,
                position = new Vector3(0, .14f, 0), rotation = Quaternion.identity, loose = true } };
            yield return Until(() => Cube() != null);
            yield return new WaitForSeconds(.6f);
            // Stand on the floor beside the resting cube and look down at it.
            var center = Cube().transform.position;
            Local.position = new Vector3(center.x - 1.2f, 0f, center.z);
            Local.yaw = 90f;
            var eyes = ActorView.FaceEye(CrewMotion.Eyes(Local), CrewMotion.Face(Local));
            Local.pitch = Mathf.Atan2(eyes.y - center.y, center.x - eyes.x) * Mathf.Rad2Deg;
            Physics.SyncTransforms();
            Assert.AreEqual(Cube(), CrewMotion.Aim(Local), "The cube cannot be reached by aiming at it.");
            Session.Interact(Session.LocalId);
            Assert.AreEqual(LootKinds.Slot(LootKinds.TestCube, ""), LootKinds.InPaws(Local), "The cube goes into the paws.");
            Assert.False(LootKinds.PawsEmpty(Local));
            Assert.IsEmpty(Session.State.loot);

            Local.stamina = ActorTuning.StaminaCapacity;
            Session.Toss(Session.LocalId, 1f);
            Session.Drop(Session.LocalId);
            Assert.False(LootKinds.PawsEmpty(Local));
            Assert.That(Local.stamina, Is.EqualTo(ActorTuning.StaminaCapacity).Within(.001f));
            Assert.IsEmpty(Session.State.loot);

            // A cube still in the inventory when the run starts stays behind.
            Local.quickSlots[0] = LootKinds.Slot(LootKinds.TestCube, "");
            Assert.True(Session.SelectSlot(1, 1, false, false));
            Assert.True(Session.Depart(), Session.Message);
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor1" && !Session.State.transitioning);
            Assert.False(Array.Exists(Local.quickSlots, LootKinds.LobbyOnly), "The test cube left the lobby.");
            Assert.False(Array.Exists(Session.State.loot, entry => entry.kind == LootKinds.TestCube));
        }

        [UnityTest] public IEnumerator NewRunStartsAtOnceWithTheWholeLobby()
        {
            Assert.True(Session.Admit("test-guest", "Уголёк", out var reason), reason);
            Assert.True(Session.Depart(), Session.Message);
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
            Assert.True(Session.Depart(), Session.Message);
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor4" && !Session.State.transitioning);
            Assert.AreEqual(65, Local.hp);
            Assert.AreEqual(0, Session.State.Find("test-guest").hp);
            Session.State.exitOpen = true;
            Session.State.delivered |= 8;
            Local.position = LiftPoint(WorldMap.Current);
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor5" && !Session.State.transitioning);
            Assert.AreEqual(65, Local.hp);
            Assert.AreEqual(100, Session.State.Find("test-guest").hp);
            var checkpoint = JsonUtility.FromJson<RunCheckpoint>(File.ReadAllText(Path.Combine(userData, "test-runs", "slot-1.json")));
            Assert.AreEqual(5, checkpoint.floor);
            Assert.AreEqual(15, checkpoint.delivered);
            Assert.AreEqual(65, checkpoint.HealthFor(Local.id));
            Assert.AreEqual(100, checkpoint.HealthFor("test-guest"));
        }

        [UnityTest] public IEnumerator LateViewerAndReturningCarrierShareSixPlacesWithoutDuplicatingItems()
        {
            Assert.True(Session.Admit("carrier", "Кот", out var reason), reason);
            Assert.True(Session.SelectSlot(1, 1, false, false));
            Assert.True(Session.Depart(), Session.Message);
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor1" && !Session.State.transitioning);
            var former = Session.State.Find("carrier");
            former.hp = 57;
            Assert.True(Hotbar.Put(former, "Карта"));
            Assert.True(Hotbar.Put(former, "Бинт"));
            Assert.True(Hotbar.Put(former, "Фонарь"));
            former.coins = 7;
            former.selectedSlot = 3;
            former.dev = true;
            var relic = Session.State.items[0];
            Assert.True(RelicRules.Take(former, relic));
            var position = former.position;
            Session.Depart(former.id);
            Assert.That(relic.owner, Is.Empty);
            Assert.That(Session.State.crew, Has.Length.EqualTo(1));
            Assert.True(Session.Admit("viewer", "Зритель", out reason), reason);
            var viewer = Session.State.Find("viewer");
            Assert.False(viewer.participated);
            Assert.AreEqual(0, viewer.hp);
            Assert.True(Session.Admit(former.id, "Вернулся", out reason), reason);
            var restored = Session.State.Find(former.id);
            Assert.AreEqual(57, restored.hp);
            Assert.AreEqual(position, restored.position);
            Assert.True(restored.dev);
            Assert.AreEqual(0, restored.held);
            Assert.AreEqual(Hotbar.Hands, restored.selectedSlot);
            Assert.AreEqual(7, restored.coins);
            CollectionAssert.AreEqual(new[] { "Карта", "Бинт", "Фонарь" }, restored.quickSlots);
            Assert.True(relic.active);
            Assert.False(Session.Admit(former.id, "Другой", out _));
            for (int i = 0; i < 3; ++i) Assert.True(Session.Admit("extra" + i, "Кот", out reason), reason);
            Assert.False(Session.Admit("seventh", "Лишний", out _));
            Local.position = restored.position = LiftPoint(WorldMap.Current);
            Session.State.exitOpen = true;
            Session.State.delivered = 1;
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor2" && !Session.State.transitioning);
            Assert.True(viewer.participated);
            Assert.AreEqual(100, viewer.hp);
            Assert.AreEqual(57, restored.hp);
        }

        [UnityTest] public IEnumerator SuccessorPreservesFullRunAndUsesRecoveryWhenPersonalSlotsAreOccupied()
        {
            Assert.True(Session.Admit("successor", "Рысь", out var reason), reason);
            Assert.True(Session.SelectSlot(1, 1, false, false));
            Assert.True(Session.Depart(), Session.Message);
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor1" && !Session.State.transitioning);
            var world = Session.State;
            yield return Until(() => world.watcher != null && world.watcher.deployed);
            var successor = world.Find("successor");
            successor.hp = 66;
            successor.biteProtection = .7f;
            successor.carryElapsed = 2.2f;
            successor.dev = true;
            Assert.True(RelicRules.Take(successor, world.items[0]));
            var snapshot = JsonUtility.FromJson<WorldState>(JsonUtility.ToJson(world));
            // Simulate a checkpoint from the previous single-watcher representation.
            snapshot.watchers = Array.Empty<WatcherState>();
            snapshot.enemyMode = "Attack";
            snapshot.watcher.victim = successor.id;
            snapshot.watcher.strikeTime = .12f;
            snapshot.watcher.noticed = new[] { successor.id };
            snapshot.watcher.attention = new[] { .62f };
            var occupied = new SlotInfo[3];
            for (int i = 0; i < 3; i++)
                occupied[i] = disk.Save(disk.Read(i + 1), RunCheckpoint.AtEntry(3, 1, 3, world.crew));
            string priorHost = Session.LocalId;
            Session.ClientReady(successor.id);
            Session.ApplySnapshot(snapshot);
            yield return Until(() => !ScreenCinema.BlocksInput && WatcherBrain.Current);
            Assert.True(Session.PromoteHost(snapshot, priorHost));
            Assert.AreEqual(snapshot.hostEpoch + 1, Session.State.hostEpoch);
            Assert.AreEqual(1, snapshot.hostEpoch);
            Assert.AreEqual(66, Local.hp);
            Assert.True(Local.dev);
            Assert.AreEqual(.7f, Local.biteProtection);
            Assert.AreEqual(2.2f, Local.carryElapsed);
            Assert.AreEqual(Local.id, Session.State.items[0].owner);
            Assert.AreEqual(1, Local.held);
            Assert.AreEqual("Attack", Session.State.enemyMode);
            Assert.AreEqual(.12f, Session.State.watcher.strikeTime);
            Assert.AreEqual(.62f, WatcherBrain.Current.AttentionFor(Local.id));
            Assert.AreEqual(snapshot.enemyPosition, WatcherBrain.Current.transform.position);
            Assert.IsNull(Session.State.Find(priorHost));
            Assert.True(Array.Exists(Session.State.absent, member => member.id == priorHost));
            for (int i = 0; i < 3; i++) Assert.True(occupied[i].SameVersion(disk.Read(i + 1)));
            Assert.That(Session.RecoveredRuns(), Has.Length.EqualTo(1));
            Assert.AreEqual(snapshot.runId, Session.RecoveredRuns()[0].runId);
        }

        [UnityTest] public IEnumerator ImmediateLaunchAndVictorySurviveHandoverToAnIndependentProfile()
        {
            Assert.True(Session.Admit("successor", "Рысь", out var reason), reason);
            var successor = Session.State.Find("successor");
            successor.hp = 73;
            successor.ImportCoins(37, 2);
            Assert.True(Hotbar.Put(successor, "Фонарь"));
            Assert.True(Hotbar.Put(successor, "Бинт"));
            Assert.True(Hotbar.Put(successor, "Карта"));
            successor.selectedSlot = 2;
            var source = RunCheckpoint.AtEntry(5, 3, 15, Session.State.crew);
            disk.Save(disk.Read(1), source);
            Assert.True(Session.SelectSlot(1, 1, true, false));
            Assert.True(Session.Depart(), Session.Message);
            Assert.True(Session.State.transitioning);
            var checkpoint = JsonUtility.FromJson<WorldState>(JsonUtility.ToJson(Session.State));
            string oldHost = Session.LocalId;

            // The next host has its own disk, three unrelated slots, and no access to the source slot.
            string profile = Path.Combine(userData, "other-machine");
            RunStore.TestUserDataOverride = profile;
            var other = new RunStore(profile, true);
            var occupied = new SlotInfo[3];
            for (int i = 0; i < 3; i++)
                occupied[i] = other.Save(other.Read(i + 1), RunCheckpoint.AtEntry(1, 1, 0, Session.State.crew));
            Session.ClientReady("successor");
            Assert.True(Session.PromoteHost(checkpoint, oldHost));
            Assert.True(Session.State.transitioning);
            Assert.AreEqual(1, Session.RecoveredRuns().Length);
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor5" && !Session.State.transitioning);
            Assert.AreEqual(73, Local.hp);
            Assert.AreEqual(2, Local.selectedSlot);
            Assert.AreEqual(37, Local.coins);
            CollectionAssert.AreEqual(new[] { "Фонарь", "Бинт", "Карта" }, Local.quickSlots);
            Assert.AreEqual(3, Session.State.difficulty);
            Assert.AreEqual(source.runId, Session.State.runId);
            Assert.True(Session.Admit("late-viewer", "Зритель", out reason), reason);
            Assert.That(Session.RecoveredRuns(), Has.Length.EqualTo(1));
            string recovery = Path.Combine(profile, "test-runs", "recovered", source.runId, "slot-1.json");
            string beforeFinale = File.ReadAllText(recovery);
            Session.State.exitOpen = true;
            Local.position = WorldMap.Current.exit;
            yield return Until(() => SceneManager.GetActiveScene().name == "Lobby" && !Session.State.transitioning);
            Assert.AreEqual(1, other.Victories);
            Assert.AreEqual(4, other.Unlocked);
            CollectionAssert.AreEqual(new[] { "successor" }, Session.State.winners);
            for (int i = 0; i < 3; ++i) Assert.True(occupied[i].SameVersion(other.Read(i + 1)));
            Assert.AreEqual(0, Session.RecoveredRuns().Length);

            // Recover a stale copy left by an interrupted copy or a backup restore.
            File.WriteAllText(recovery, beforeFinale);
            Assert.AreEqual(0, Session.RecoveredRuns().Length);
            Assert.False(Session.SelectRecovered(2, source.runId, true));
            Assert.AreEqual(1, other.Victories);
            Assert.True(occupied[1].SameVersion(other.Read(2)));
            Assert.AreEqual(SlotCondition.Active, disk.Read(1).status);
        }
    }
}
#endif
