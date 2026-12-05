#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace MeowDeep.Tests
{
    public sealed class MerchantCounterTests
    {
        const string MerchantFolder = "Assets/MeowdeepMerchants/";
        // Standing positions on the customer side of the four artist-authored counters.
        static readonly Vector3[] FloorApproaches = {
            new Vector3(49.11f, 0, -20.742f), new Vector3(-16.608f, 0, -2.899f),
            new Vector3(-11.033f, 0, -5.375f), new Vector3(5.524f, 0, 3.768f)
        };
        Keyboard keyboard, previousKeyboard;
        InputSettings.BackgroundBehavior background;
        InputSettings.EditorInputBehaviorInPlayMode routing;
        string profile;
        bool previousEncountersDisabled;
        Expedition Session => Expedition.I;
        CrewMember Buyer => Session.State.Find(Session.LocalId);
        static string Scene => SceneManager.GetActiveScene().name;

        static IEnumerator Until(Func<bool> condition, string expectation, float seconds = 45)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + seconds;
            while (!condition() && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Assert.True(condition(), $"{Scene}, {GameScreen.CurrentPage}: {expectation}");
        }

        [UnitySetUp]
        public IEnumerator EnterSoloLobby()
        {
            profile = Path.Combine(Application.temporaryCachePath, "MeowDeep-merchant-" + Guid.NewGuid().ToString("N"));
            RunStore.TestUserDataOverride = profile;
            GameSettings.UseTestDirectory(profile);
            GameSettings.Data.playerName = "Рысь";
            GameSettings.Data.nameConfirmed = true;
            GameSettings.Data.setupVersion = GameScreen.SetupVersion;
            previousEncountersDisabled = EncounterRules.TestDisabled;
            EncounterRules.TestDisabled = true;
            background = InputSystem.settings.backgroundBehavior;
            routing = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            previousKeyboard = Keyboard.current;
            keyboard = InputSystem.AddDevice<Keyboard>("Merchant buyer");
            keyboard.MakeCurrent();

            yield return Until(() => Session, "expedition bootstrap");
            Session.Leave();
            yield return Until(() => Scene == "Menu", "return to menu");
            Session.TestMode = true;
            Session.Solo();
            yield return Ready("Lobby");
            Assert.True(Session.IsSolo);
            Assert.True(Session.SelectSlot(1, 1, false, false), Session.Message);
        }

        [UnityTearDown]
        public IEnumerator RestoreProfile()
        {
            if (Session) Session.Leave();
            yield return null;
            EncounterRules.TestDisabled = previousEncountersDisabled;
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
            InputSystem.settings.backgroundBehavior = background;
            InputSystem.settings.editorInputBehaviorInPlayMode = routing;
            RunStore.TestUserDataOverride = null;
            GameSettings.UseTestDirectory(null);
            if (Directory.Exists(profile)) Directory.Delete(profile, true);
        }

        IEnumerator Ready(string scene) => Until(() => Scene == scene && Session.State.scene == scene &&
            !Session.State.transitioning && !ScreenCinema.BlocksInput && ActorStage.PlayerCamera,
            $"load {scene} and finish its transition");

        [UnityTest]
        public IEnumerator BuyFromTheCatAndFourMiceThroughTheSoloShopWindow()
        {
            for (int floor = 0; floor <= 4; floor++)
            {
                var shops = Shops();
                Assert.That(shops.Length, Is.EqualTo(1), $"{Scene}: active shop stations");
                var map = WorldMap.Current;
                Vector3 approach = floor == 0 ? map.shop : ReachableApproach(map, FloorApproaches[floor - 1]);
                Buyer.position = approach;
                Buyer.velocity = Vector3.zero;
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                Physics.SyncTransforms();

                if (floor != 0)
                    yield return Until(() => GameScreen.MerchantSubtitle != null, "visible rat greets the local buyer", 2);
                yield return CheckSellerAndCapture(floor == 0 ? "CatSeller" : "MouseSeller", shops[0]);
                var target = shops[0].GetComponentInChildren<Collider>();
                Assert.NotNull(target, $"{Scene}: shop collider");
                Face(target.bounds.center);
                Assert.AreEqual(shops[0], CrewMotion.Aim(Buyer), $"{Scene}: customer ray from {CrewMotion.Eyes(Buyer)} to {target.bounds.center}");
                yield return Tap(Key.E);
                yield return Until(() => GameScreen.CurrentPage == "Shop" && !string.IsNullOrEmpty(GameScreen.CurrentFocus), "open catalog with E");

                string greeting = GameScreen.MerchantSubtitle;
                Assert.IsNotEmpty(greeting, Scene + " opening subtitle");
                var voice = GameObject.Find("Реплика торговца");
                Assert.IsTrue(voice && voice.GetComponent<AudioSource>().isPlaying, Scene + " voiced opening line");
                Assert.Less(Vector3.Distance(voice.transform.position, target.bounds.center), 2.5f, Scene + " voice comes from the counter");
                yield return Tap(Key.Escape);
                Assert.AreEqual("Play", GameScreen.CurrentPage);
                Assert.IsNotEmpty(GameScreen.MerchantSubtitle);
                Assert.AreNotEqual(greeting, GameScreen.MerchantSubtitle);
                yield return Tap(Key.E);
                yield return Until(() => GameScreen.CurrentPage == "Shop", "reopen shop");
                Assert.AreNotEqual(greeting, GameScreen.MerchantSubtitle);
                for (int i = 0; i <= ShopCatalog.Items.Length && GameScreen.CurrentFocus != "back"; i++)
                    yield return Tap(Key.DownArrow);
                Assert.AreEqual("back", GameScreen.CurrentFocus);
                yield return Tap(Key.Enter);
                Assert.AreEqual("Play", GameScreen.CurrentPage);
                Assert.IsNotEmpty(GameScreen.MerchantSubtitle);
                yield return Tap(Key.E);
                yield return Until(() => GameScreen.CurrentPage == "Shop", "open after Close button");

                yield return CheckOrders(approach);
                Assert.AreEqual("Shop", GameScreen.CurrentPage);
                if (floor == 0)
                {
                    Assert.True(Session.Depart(), Session.Message);
                }
                else
                {
                    Session.State.delivered = (1 << floor) - 1;
                    Session.State.exitOpen = true;
                    var deck = map.LiftDeck;
                    Assert.True(deck.Raycast(new Ray(deck.bounds.center + Vector3.up * 2f, Vector3.down), out var hit, 4f));
                    Buyer.position = hit.point + Vector3.up * .015f;
                    Buyer.velocity = Vector3.zero;
                }
                yield return Ready("Floor" + (floor + 1));
                Assert.IsNull(GameScreen.MerchantSubtitle, "Previous merchant subtitle survived travel");
                Assert.AreEqual("Play", GameScreen.CurrentPage, "Leave the shop window on floor transition.");
            }
            Assert.That(Shops(), Is.Empty, "Barracks shop stations");
            foreach (string name in new[] { "CatSeller", "MouseSeller" })
                Assert.That(Sellers(name), Is.Empty, "Barracks merchant " + name);
            Assert.False(Session.OrderFromShop(1), "Floor5 accepted a shop order.");
        }

        static Station[] Shops() => UnityEngine.Object.FindObjectsByType<Station>(FindObjectsSortMode.None)
            .Where(s => s.kind == StationKind.Shop).ToArray();

        Vector3 ReachableApproach(WorldMap map, Vector3 marker)
        {
            Assert.True(NavMesh.SamplePosition(marker, out var hit, .65f, NavMesh.AllAreas), $"{Scene}: customer navmesh at {marker}");
            var path = new NavMeshPath();
            bool Connected(Vector3 a, Vector3 b) => NavMesh.CalculatePath(a, b, NavMesh.AllAreas, path) &&
                path.status == NavMeshPathStatus.PathComplete;
            bool FromEntrance(Vector3 b) => map.spawns.Any(spawn => NavMesh.SamplePosition(spawn, out var from, 1f,
                NavMesh.AllAreas) && Connected(from.position, b));
            if (map.floor != 4)
            {
                Assert.True(FromEntrance(hit.position), $"{Scene}: no walking route from any spawn to {hit.position}");
                return hit.position;
            }

            // A solo buyer can cross the west walkway with two sprint jumps.
            var takeoff = new Vector3(6f, 0, -10.8f);
            Assert.True(NavMesh.SamplePosition(takeoff, out var runway, .4f, NavMesh.AllAreas));
            Assert.True(FromEntrance(runway.position), $"Floor4: entrance to walkway at {runway.position}");
            var actor = Buyer;
            actor.position = runway.position + Vector3.up * .02f;
            actor.velocity = Vector3.zero;
            void Tick(PilotInput input)
            {
                CrewMotion.Step(actor, input, .02f);
                Assert.False(map.InPit(actor.position), $"Floor4: buyer fell into the pit at {actor.position}");
            }
            void Jump(float yaw, Vector3 landing)
            {
                var move = new PilotInput { yaw = yaw, move = Vector2.up, sprint = true };
                for (int tick = 0; tick < 48; tick++)
                {
                    move.jump = tick == 13;
                    Tick(move);
                }
                for (int tick = 0; tick < 20; tick++) Tick(default);
                Assert.True(actor.grounded, $"Floor4: buyer did not land at {actor.position}");
                Assert.Less(Vector3.Distance(actor.position, landing), .4f, $"Floor4: expected {landing}, landed at {actor.position}");
            }
            for (int tick = 0; tick < 10; tick++) Tick(default);
            Jump(0, new Vector3(5.60f, .89f, -8.80f));
            Jump(270, new Vector3(.07f, .24f, -9f));
            Assert.True(NavMesh.SamplePosition(actor.position, out var end, .18f, NavMesh.AllAreas));
            Assert.True(Connected(end.position, hit.position), $"Floor4: walkway landing {end.position} to counter {hit.position}");
            return hit.position;
        }

        static Animator[] Sellers(string name)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MerchantFolder + name + ".prefab");
            Assert.NotNull(prefab, name);
            var rig = prefab.GetComponentInChildren<Animator>();
            Assert.IsTrue(rig && rig.runtimeAnimatorController, name + " controller");
            return UnityEngine.Object.FindObjectsByType<Animator>(FindObjectsSortMode.None)
                .Where(a => a.runtimeAnimatorController == rig.runtimeAnimatorController).ToArray();
        }

        IEnumerator CheckSellerAndCapture(string name, Station station)
        {
            var matches = Sellers(name);
            Assert.That(matches.Length, Is.EqualTo(1), $"{Scene}: active {name} instances");
            var rig = matches[0];
            var skins = rig.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r => r.enabled && r.sharedMesh).ToArray();
            Assert.That(skins, Is.Not.Empty, $"{name}: visible mesh");
            var bounds = skins[0].bounds;
            foreach (var skin in skins)
            {
                bounds.Encapsulate(skin.bounds);
                Assert.That(skin.sharedMaterials, Is.Not.Empty);
                foreach (var material in skin.sharedMaterials)
                {
                    Assert.IsTrue(material && material.shader && material.shader.isSupported);
                    Assert.That(material.shader.name, Does.StartWith("Universal Render Pipeline/"), material.name);
                    Assert.That(AssetDatabase.GetAssetPath(material.GetTexture("_BaseMap")),
                        Is.EqualTo(MerchantFolder + "T_" + name + "_BaseColor.png"), material.name);
                }
            }
            var bones = rig.GetComponentsInChildren<Transform>();
            var leftEye = bones.Single(t => t.name == "Eye.L");
            var rightEye = bones.Single(t => t.name == "Eye.R");
            var head = bones.Single(t => t.name == "Head");
            Vector3 eyes = (leftEye.position + rightEye.position) * .5f;
            Vector3 faceDirection = Vector3.ProjectOnPlane(eyes - head.position, Vector3.up);
            Vector3 toCustomer = Vector3.ProjectOnPlane(Buyer.position - eyes, Vector3.up);
            Face(Vector3.Lerp(bounds.center, eyes, .65f));
            yield return null;
            yield return null;
            var camera = ActorStage.PlayerCamera;
            Assert.True(GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(camera), bounds), $"{name} outside the buyer's view");
            Assert.False(rig.applyRootMotion, "Idle root motion");
            var position = rig.transform.position;
            var rotation = rig.transform.rotation;
            yield return Until(() => rig.GetCurrentAnimatorClipInfoCount(0) != 0, name + " active clip");
            var clip = rig.GetCurrentAnimatorClipInfo(0).Single().clip;
            Assert.AreEqual("Idle", clip.name);
            Assert.True(clip.isLooping);
            float start = rig.GetCurrentAnimatorStateInfo(0).normalizedTime;
            yield return Until(() => rig.GetCurrentAnimatorStateInfo(0).normalizedTime >= start + 1, name + " complete Idle cycle");
            Assert.Less(Vector3.Distance(position, rig.transform.position), .005f, "Idle translation");
            Assert.Less(Quaternion.Angle(rotation, rig.transform.rotation), .5f, "Idle rotation");

            string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Build/Checks/Merchants"));
            Directory.CreateDirectory(directory);
            yield return new WaitForEndOfFrame();
            var frame = ScreenCapture.CaptureScreenshotAsTexture();
            try { File.WriteAllBytes(Path.Combine(directory, Scene + ".png"), frame.EncodeToPNG()); }
            finally { UnityEngine.Object.Destroy(frame); }
            Assert.Less(Vector3.Angle(faceDirection, toCustomer), 45, $"{Scene}: merchant faces the buyer");
            Face((leftEye.position + rightEye.position) * .5f);
            Assert.AreEqual(station, CrewMotion.Aim(Buyer), $"{Scene}: aiming at the seller from {CrewMotion.Eyes(Buyer)}");
        }

        void Face(Vector3 target)
        {
            var look = Quaternion.LookRotation(target - CrewMotion.Eyes(Buyer)).eulerAngles;
            Buyer.yaw = look.y;
            Buyer.pitch = Mathf.DeltaAngle(0, look.x);
            ActorStage.Face(Buyer.yaw, Buyer.pitch);
        }

        IEnumerator Tap(Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            yield return null;
        }

        IEnumerator Order(int index, ShopResult result)
        {
            int receipt = Buyer.shopReceipt, coins = Buyer.coins;
            var expected = (string[])Buyer.quickSlots.Clone();
            for (int i = 0; GameScreen.CurrentFocus != "item" + index && i <= ShopCatalog.Items.Length; i++)
                yield return Tap(Key.DownArrow);
            Assert.AreEqual("item" + index, GameScreen.CurrentFocus);
            yield return Tap(Key.Enter);
            yield return Until(() => Buyer.shopReceipt != receipt, $"receipt for {ShopCatalog.Items[index].Name}");
            Assert.AreEqual(result, Buyer.shopResult, Scene);
            if (result == ShopResult.Purchased)
            {
                var item = ShopCatalog.Items[index];
                expected[Array.FindIndex(expected, string.IsNullOrEmpty)] = LootKinds.Slot(item.kind, "");
                coins -= item.price;
            }
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(coins, Buyer.coins, $"{Scene}: balance after one click");
            CollectionAssert.AreEqual(expected, Buyer.quickSlots, $"{Scene}: inventory after one click");
        }

        IEnumerator CheckOrders(Vector3 approach)
        {
            Array.Clear(Buyer.quickSlots, 0, Buyer.quickSlots.Length);
            Buyer.coins = 0;
            yield return Order(0, ShopResult.NotEnoughCoins);
            Buyer.coins = ShopCatalog.Items.Sum(item => item.price) + ShopCatalog.Items[0].price;
            Buyer.position = WorldMap.Current.spawns.First(p => Vector3.Distance(p, approach) > 4f);
            Buyer.velocity = Vector3.zero;
            yield return Order(0, ShopResult.TooFar);
            Buyer.position = approach;
            Buyer.velocity = Vector3.zero;
            for (int index = 0; index < ShopCatalog.Items.Length; index++)
            {
                if (Array.TrueForAll(Buyer.quickSlots, slot => !string.IsNullOrEmpty(slot)))
                    Array.Clear(Buyer.quickSlots, 0, Buyer.quickSlots.Length);
                yield return Order(index, ShopResult.Purchased);
            }
            while (Hotbar.FreeSlot(Buyer) != 0)
                Assert.True(Hotbar.Put(Buyer, LootKinds.Slot(ShopCatalog.Items[0].kind, "")));
            yield return Order(0, ShopResult.InventoryFull);
        }
    }
}
#endif
