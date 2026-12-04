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
            Session.HostReady("test-host", "Р С‹СЃСЊ");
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
                kind == StationKind.Departure ? map.exit : map.slots;
            var look = Quaternion.LookRotation(collider.bounds.center - CrewMotion.Eyes(actor)).eulerAngles;
            actor.yaw = look.y;
            actor.pitch = Mathf.DeltaAngle(0, look.x);
            return CrewMotion.Aim(actor) == target;
        }

        [UnityTest] public IEnumerator TheLiftRemembersVisitsAndRestartRestoresTheEntry()
        {
            Assert.True(Session.Admit("lift-guest", "Р‘Р°СЂСЃ", out _));
            Assert.True(Session.SelectSlot(1, 1, false, false));
            Assert.True(Session.Depart());
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor1" &&
                !Session.State.transitioning && !ScreenCinema.BlocksInput, "floor one");
            var state = Session.State;
            var map = WorldMap.Current;
            var guest = state.Find("lift-guest");
            Local.hp = 50;
            state.gateKeys = 1;
            Local.position = map.exit;
            yield return Until(() => Array.IndexOf(state.elevatorVisitors, Local.id) >= 0, "the host's first lift visit");
            Assert.True(Session.RestartFloor());
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor1" &&
                !Session.State.transitioning && !ScreenCinema.BlocksInput, "the restarted floor");
            Assert.That(Local.hp, Is.EqualTo(100));
            Assert.That(state.gateKeys, Is.Zero);
            Assert.That(state.elevatorVisitors, Is.Empty);

            Local.position = WorldMap.Current.exit;
            yield return Until(() => Array.IndexOf(state.elevatorVisitors, Local.id) >= 0, "the host's lift visit");
            Local.position = WorldMap.Current.spawns[0];
            state.exitOpen = true;
            state.delivered = 1;
            yield return new WaitForSeconds(.2f);
            Assert.That(state.floor, Is.EqualTo(1), "The guest still has to visit.");
            guest.position = WorldMap.Current.exit;
            yield return Until(() => state.floor == 2, "transition after both visits");
        }

        [UnityTest] public IEnumerator APrepaidSoloIncubatorReturnsToItsFloorOnce()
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
            Local.position = WorldMap.Current.exit;
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor2" &&
                !Session.State.transitioning && !ScreenCinema.BlocksInput);
            Session.Damage(Local.id, 100);
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor1" &&
                !Session.State.transitioning && !ScreenCinema.BlocksInput, "the earlier incubator floor");
            Assert.That(Local.hp, Is.EqualTo(100));
            Assert.False(Local.rebirthPaid);
            Assert.That(Local.coins, Is.LessThan(30));
            Assert.That(disk.Read(1).floor, Is.EqualTo(1));
        }

        [UnityTest] public IEnumerator ShopStandOpensTheShopPanel()
        {
            Assert.True(AimAt(StationKind.Shop), "The shop cannot be reached by aiming at its collider.");
            Session.Submit(new PilotInput { interact = true, yaw = Local.yaw, pitch = Local.pitch });
            yield return Until(() => GameScreen.CurrentPage == "Shop");
            Assert.AreEqual("Lobby", Session.State.scene);
            Assert.That(ShopCatalog.Items, Is.Not.Empty);
        }

        [UnityTest] public IEnumerator ShopFillsTheExistingHotbarAndPurchasedItemsWorkOnTheFloor()
        {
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
            Assert.True(Session.Admit("shop-guest", "РЈРіРѕР»С‘Рє", out var reason), reason);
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
            Assert.True(Session.Admit("guest", "Р С‹СЃСЊ", out var reason), reason);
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

        [UnityTest] public IEnumerator LobbyTestCubeIsPickedUpThrownForStaminaAndStaysInTheLobby()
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
            Local.pitch = Mathf.Atan2(CrewMotion.Eyes(Local).y - center.y, 1.2f) * Mathf.Rad2Deg;
            Physics.SyncTransforms();
            Assert.AreEqual(Cube(), CrewMotion.Aim(Local), "The cube cannot be reached by aiming at it.");
            Session.Interact(Session.LocalId);
            Assert.AreEqual(LootKinds.Slot(LootKinds.TestCube, ""), LootKinds.InPaws(Local), "The cube goes into the paws.");
            Assert.False(LootKinds.PawsEmpty(Local));
            Assert.IsEmpty(Session.State.loot);

            Local.stamina = ActorTuning.StaminaCapacity;
            Session.Toss(Session.LocalId, 1f);
            Assert.True(LootKinds.PawsEmpty(Local), "The throw empties the paws.");
            Assert.That(Local.stamina, Is.EqualTo(ActorTuning.StaminaCapacity - ActorTuning.TossMaxCost).Within(.001f),
                "A full throw spends its stamina.");
            Assert.AreEqual(1, Session.State.loot.Length);
            Assert.True(Session.State.loot[0].loose);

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
            Assert.True(Session.Admit("test-guest", "РЈРіРѕР»С‘Рє", out var reason), reason);
            Assert.True(Session.SelectSlot(1, 1, false, false));
            Assert.True(Session.Depart(), Session.Message);
            Assert.True(Session.State.transitioning);
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor1" && !Session.State.transitioning);
            Assert.AreEqual(2, Session.State.crew.Length);
            Assert.AreEqual(100, Session.State.Find("test-guest").hp);
            Assert.AreEqual(1, disk.Read(1).floor);
        }

        [UnityTest] public IEnumerator ResumePreservesCasualtyAndNextEntryRevivesIt()
        {
            Assert.True(Session.Admit("test-guest", "РЈРіРѕР»С‘Рє", out var reason), reason);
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

        [UnityTest] public IEnumerator LateViewerAndReturningCarrierShareSixPlacesWithoutDuplicatingItems()
        {
            Assert.True(Session.Admit("carrier", "РљРѕС‚", out var reason), reason);
            Assert.True(Session.SelectSlot(1, 1, false, false));
            Assert.True(Session.Depart(), Session.Message);
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor1" && !Session.State.transitioning);
            var former = Session.State.Find("carrier");
            former.hp = 57;
            Assert.True(Hotbar.Put(former, "РљР°СЂС‚Р°"));
            Assert.True(Hotbar.Put(former, "Р‘РёРЅС‚"));
            Assert.True(Hotbar.Put(former, "Р¤РѕРЅР°СЂСЊ"));
            former.coins = 7;
            former.selectedSlot = 3;
            former.dev = true;
            var relic = Session.State.items[0];
            Assert.True(RelicRules.Take(former, relic));
            var position = former.position;
            Session.Depart(former.id);
            Assert.That(relic.owner, Is.Empty);
            Assert.That(Session.State.crew, Has.Length.EqualTo(1));
            Assert.True(Session.Admit("viewer", "Р—СЂРёС‚РµР»СЊ", out reason), reason);
            var viewer = Session.State.Find("viewer");
            Assert.False(viewer.participated);
            Assert.AreEqual(0, viewer.hp);
            Assert.True(Session.Admit(former.id, "Р’РµСЂРЅСѓР»СЃСЏ", out reason), reason);
            var restored = Session.State.Find(former.id);
            Assert.AreEqual(57, restored.hp);
            Assert.AreEqual(position, restored.position);
            Assert.True(restored.dev);
            Assert.AreEqual(0, restored.held);
            Assert.AreEqual(Hotbar.Hands, restored.selectedSlot);
            Assert.AreEqual(7, restored.coins);
            CollectionAssert.AreEqual(new[] { "РљР°СЂС‚Р°", "Р‘РёРЅС‚", "Р¤РѕРЅР°СЂСЊ" }, restored.quickSlots);
            Assert.True(relic.active);
            Assert.False(Session.Admit(former.id, "Р”СЂСѓРіРѕР№", out _));
            for (int i = 0; i < 3; ++i) Assert.True(Session.Admit("extra" + i, "РљРѕС‚", out reason), reason);
            Assert.False(Session.Admit("seventh", "Р›РёС€РЅРёР№", out _));
            Local.position = restored.position = WorldMap.Current.exit;
            Session.State.exitOpen = true;
            Session.State.delivered = 1;
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor2" && !Session.State.transitioning);
            Assert.True(viewer.participated);
            Assert.AreEqual(100, viewer.hp);
            Assert.AreEqual(57, restored.hp);
        }

        [UnityTest] public IEnumerator SuccessorPreservesFullRunAndUsesRecoveryWhenPersonalSlotsAreOccupied()
        {
            Assert.True(Session.Admit("successor", "Р С‹СЃСЊ", out var reason), reason);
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
            Assert.True(Session.Admit("successor", "Р С‹СЃСЊ", out var reason), reason);
            var successor = Session.State.Find("successor");
            successor.hp = 73;
            successor.coins = 37;
            Assert.True(Hotbar.Put(successor, "Р¤РѕРЅР°СЂСЊ"));
            Assert.True(Hotbar.Put(successor, "Р‘РёРЅС‚"));
            Assert.True(Hotbar.Put(successor, "РљР°СЂС‚Р°"));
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
            CollectionAssert.AreEqual(new[] { "Р¤РѕРЅР°СЂСЊ", "Р‘РёРЅС‚", "РљР°СЂС‚Р°" }, Local.quickSlots);
            Assert.AreEqual(3, Session.State.difficulty);
            Assert.AreEqual(source.runId, Session.State.runId);
            Assert.True(Session.Admit("late-viewer", "Р—СЂРёС‚РµР»СЊ", out reason), reason);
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
            Assert.False(Session.SelectRecovered(2, source.runId, false));
            Assert.True(Session.SelectRecovered(2, source.runId, true));
            Assert.True(Session.Depart(), Session.Message);
            Session.Depart("late-viewer");
            yield return Until(() => SceneManager.GetActiveScene().name == "Floor5" && !Session.State.transitioning);
            Assert.AreEqual(0, Session.RecoveredRuns().Length);
            Session.State.exitOpen = true;
            Local.position = WorldMap.Current.exit;
            yield return Until(() => SceneManager.GetActiveScene().name == "Lobby" && !Session.State.transitioning);
            Assert.AreEqual(1, other.Victories);
            Assert.AreEqual(SlotCondition.Finished, other.Read(2).status);
            Assert.AreEqual(SlotCondition.Active, disk.Read(1).status);
        }
    }
}
#endif
