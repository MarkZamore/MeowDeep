using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace MeowDeep.Tests
{
    public sealed class ActorPresentationTests
    {
        static WorldState Snapshot(int sequence, float x)
        {
            var state = new WorldState
            {
                scene = "Lobby", phase = "Lobby", sceneEpoch = 1, snapshot = sequence,
                crew = new[]
                {
                    new CrewMember { id = "viewer", name = "Viewer", hp = 0 },
                    new CrewMember { id = "walker", name = "Walker", index = 1,
                        position = new Vector3(x, 15, 20), velocity = Vector3.right * 3.6f, grounded = true }
                }
            };
            var walker = state.crew[1];
            walker.selectedSlot = 1;
            walker.quickSlots[0] = LootKinds.Slot(LootKinds.TestCube, "");
            return state;
        }

        static WorldState FloorSnapshot(int sequence, Vector3 feet, bool carriedLocally)
        {
            var state = Snapshot(sequence, sequence < 4 ? 0 : .35f);
            state.scene = "Floor1";
            state.floor = 1;
            state.phase = "Dungeon";
            state.crew[1].selectedSlot = 0;
            state.crew[1].quickSlots[0] = null;
            var local = state.crew[0];
            local.hp = 100;
            local.grounded = true;
            local.position = feet;
            local.lastInput = sequence * 1000;
            var carrier = carriedLocally ? local : state.crew[1];
            carrier.held = 1;
            state.items = new[] { new Relic { id = 1, active = true, owner = carrier.id, position = carrier.position } };
            return state;
        }

        [UnityTest]
        public IEnumerator FirstPersonCorrectionKeepsTheColliderAndBothCarriedViewsInStep()
        {
            var game = Expedition.I;
            ScreenCinema.Cancel();
            game.Leave();
            yield return null;
            float previousDelta = Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime = 1f / 60;
                game.ClientReady("viewer");
                game.ApplySnapshot(FloorSnapshot(1, Vector3.zero, true));
                float deadline = Time.realtimeSinceStartup + 25;
                while (!WorldMap.Current || WorldMap.Current.floor != 1 || !ActorStage.PlayerCamera)
                {
                    Assert.Less(Time.realtimeSinceStartup, deadline);
                    yield return null;
                }
                var spawn = WorldMap.Current.spawns[0];
                game.ApplySnapshot(FloorSnapshot(2, spawn, true));
                for (int frame = 0; frame < 30; frame++) yield return null;
                var camera = ActorStage.PlayerCamera.transform;
                var relic = WorldMap.Current.GetComponent<WorldDisplay>().items[0].transform;
                var local = ActorStage.Body(game.State.Find("viewer"));
                var remote = ActorStage.Body(game.State.Find("walker"));
                float previous = camera.position.x;
                var shifted = spawn + Vector3.right * .18f;
                game.ApplySnapshot(FloorSnapshot(3, shifted, true));
                float biggest = 0;
                for (int frame = 0; frame < 30; frame++)
                {
                    yield return null;
                    biggest = Mathf.Max(biggest, Mathf.Abs(camera.position.x - previous));
                    previous = camera.position.x;
                    Assert.Less(Vector3.Distance(relic.position, camera.TransformPoint(.21f, -.24f, .48f)), .001f, "local carried relic");
                    if (frame == 3) Assert.That(local.transform.position.x, Is.EqualTo(shifted.x).Within(.02f), "reconciled collider");
                }
                Debug.Log($"First-person correction of 0.18 m: maximum step {biggest:F3} m.");
                Assert.Less(biggest, .08f);
                Assert.That(camera.position.x, Is.EqualTo(shifted.x).Within(.015f));

                var teleported = WorldMap.Current.spawns[5] + Vector3.up * 4;
                game.ApplySnapshot(FloorSnapshot(4, teleported, false));
                for (int frame = 0; frame < 5; frame++)
                {
                    yield return null;
                    var expected = remote.transform.GetChild(0).position + new Vector3(.21f, ActorTuning.StandingEye - .24f, ActorTuning.FaceAhead + .52f);
                    Assert.Less(Vector3.Distance(relic.position, expected), .002f, "remote carried relic");
                }
                Assert.That(camera.position.x, Is.EqualTo(teleported.x).Within(.02f), "camera after teleport");
                Assert.Greater(camera.position.y, spawn.y + 3f);
            }
            finally
            {
                Time.captureDeltaTime = previousDelta;
                game.Leave();
            }
        }

        [UnityTest]
        public IEnumerator RemoteClubSwingsAndLanternStaysLitAfterDropping()
        {
            var game = Expedition.I;
            ScreenCinema.Cancel();
            game.Leave();
            yield return null;
            var previousDelta = Time.captureDeltaTime;
            GameObject wall = null;
            try
            {
                Time.captureDeltaTime = 1f / 60;
                game.ClientReady("viewer");
                var initial = Snapshot(1, 0);
                initial.crew[1].quickSlots[0] = LootKinds.Slot(LootKinds.Club, "");
                game.ApplySnapshot(initial);
                float deadline = Time.realtimeSinceStartup + 25;
                while (!LooseItems.Current || !ActorStage.PlayerCamera || LooseItems.Current.transform.childCount != 1)
                {
                    Assert.Less(Time.realtimeSinceStartup, deadline);
                    yield return null;
                }
                var props = LooseItems.Current.transform;
                var club = props.GetChild(0);
                var restingRotation = club.rotation;
                var raised = Snapshot(2, .25f);
                var actor = raised.crew[1];
                actor.quickSlots[0] = LootKinds.Slot(LootKinds.Club, "");
                // A fifth of a second in, the blow has crossed the view and follows through.
                actor.clubRecovery = ActorTuning.ClubRecovery - .2f;
                game.ApplySnapshot(raised);
                yield return null;
                yield return null;
                var draw = ActorStage.Body(actor).DrawRoot;
                Assert.Less(draw.position.x, actor.position.x - .02f, "carrier is between snapshots");
                var carried = new Vector3(.21f, ActorTuning.StandingEye - .24f, ActorTuning.FaceAhead + .52f);
                Assert.Less(Vector3.Distance(club.position, draw.position + carried), .002f);
                Assert.Greater(Quaternion.Angle(club.rotation, restingRotation), 75f, "club reaches the follow-through of its blow");

                wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.transform.position = actor.position + new Vector3(0, ActorTuning.StandingEye, .55f);
                wall.transform.localScale = new Vector3(2, 2, .08f);
                Physics.SyncTransforms();
                var lit = Snapshot(3, .5f);
                lit.crew[1].quickSlots[0] = LootKinds.Slot(LootKinds.Lantern, "");
                game.ApplySnapshot(lit);
                yield return null;
                yield return null;
                var light = props.GetComponentInChildren<Light>();
                Assert.NotNull(light);
                var lantern = props.GetChild(0);
                var eyes = draw.position + Vector3.up * ActorTuning.StandingEye;
                var reach = draw.position + carried - eyes;
                Assert.True(wall.GetComponent<Collider>().Raycast(new Ray(eyes, reach.normalized), out var hit, reach.magnitude));
                Assert.Less(Vector3.Distance(lantern.position, hit.point - reach.normalized * .08f), .002f,
                    "the light stays in front of the wall as the carrier moves");
                Assert.True(light.transform.IsChildOf(lantern));
                wall.SetActive(false);
                yield return null;
                Assert.Less(Vector3.Distance(lantern.position, draw.position + carried), .002f,
                    "lantern returns to the drawn paws");

                var dropped = Snapshot(4, .5f);
                dropped.crew[1].quickSlots[0] = null;
                var landing = new Vector3(.5f, 14f, 20.5f);
                dropped.nextLoot = 1;
                dropped.loot = new[] { new Loot { id = 1, kind = LootKinds.Lantern, position = landing, loose = true } };
                game.ApplySnapshot(dropped);
                yield return null;
                yield return null;
                var lights = props.GetComponentsInChildren<Light>();
                Assert.AreEqual(1, lights.Length, "Only the dropped lantern lights the scene.");
                Assert.True(lights[0].isActiveAndEnabled);
                Assert.That(Vector3.Distance(landing, lights[0].transform.position), Is.LessThan(.005f));

                var stored = Snapshot(5, .5f);
                stored.crew[1].quickSlots[0] = LootKinds.Slot(LootKinds.Lantern, "");
                stored.crew[1].selectedSlot = Hotbar.Hands;
                stored.nextLoot = 1;
                game.ApplySnapshot(stored);
                yield return null;
                yield return null;
                Assert.IsEmpty(props.GetComponentsInChildren<Light>(), "The light goes out when the lantern is stored.");
            }
            finally
            {
                if (wall) Object.Destroy(wall);
                Time.captureDeltaTime = previousDelta;
                game.Leave();
            }
        }

        [UnityTest]
        public IEnumerator WalkingGuestIsRenderedBetweenSnapshotsWithoutMovingItsCollider()
        {
            var game = Expedition.I;
            ScreenCinema.Cancel();
            game.Leave();
            yield return null;
            float previousDelta = Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime = 1f / 60;
                game.ClientReady("viewer");
                game.ApplySnapshot(Snapshot(1, 0));
                float deadline = Time.realtimeSinceStartup + 25;
                while (!WorldMap.Current || WorldMap.Current.floor != 0 || !ActorStage.PlayerCamera)
                {
                    Assert.Less(Time.realtimeSinceStartup, deadline);
                    yield return null;
                }
                var body = ActorStage.Body(game.State.Find("walker"));
                var model = body.DrawRoot;
                var loose = LooseItems.Current.transform;
                float previous = model.position.x;
                int moving = 0;
                float biggest = 0;
                // The host publishes at 15 Hz. The renderer draws four frames per sample.
                for (int frame = 0; frame < 60; ++frame)
                {
                    if (frame % 4 == 0) game.ApplySnapshot(Snapshot(2 + frame / 4, frame * .06f));
                    yield return null;
                    float x = model.position.x;
                    if (frame >= 12)
                    {
                        Assert.AreEqual(1, loose.childCount, "remote held cube");
                        var paws = model.position + new Vector3(.21f, ActorTuning.StandingEye - .24f, ActorTuning.FaceAhead + .52f);
                        Assert.Less(Vector3.Distance(loose.GetChild(0).position, paws), .002f, "quick slot follows the model");
                        float delta = x - previous;
                        biggest = Mathf.Max(biggest, Mathf.Abs(delta));
                        if (delta > .005f) moving++;
                    }
                    previous = x;
                    Assert.That(body.transform.position.x,
                        Is.EqualTo(game.State.Find("walker").position.x).Within(.001f), "collision position");
                }
                Debug.Log($"Walking guest: {moving}/48 moving frames, maximum step {biggest:F3} m.");
                Assert.GreaterOrEqual(moving, 43);
                Assert.Less(biggest, .13f);
                game.ApplySnapshot(Snapshot(100, 25));
                yield return null;
                Assert.That(model.position.x, Is.EqualTo(25).Within(.01f), "teleport");
                var migrated = Snapshot(101, 24.5f);
                migrated.hostEpoch++;
                game.ApplySnapshot(migrated);
                yield return null;
                Assert.That(model.position.x, Is.EqualTo(24.5f).Within(.01f), "first pose from a new host");

                var crouch = Snapshot(102, 24.5f);
                crouch.hostEpoch = migrated.hostEpoch;
                var walker = crouch.Find("walker");
                walker.height = ActorTuning.CrouchHeight;
                game.ApplySnapshot(crouch);
                for (int i = 0; i < 10; ++i) yield return null;
                var axis = walker.position + Vector3.up * ActorTuning.CrouchEye;
                Assert.Less(Vector3.Distance(body.FirstPersonEye(walker, 0, 90),
                    axis + Vector3.right * ActorTuning.CrouchFaceAhead), .002f, "crouched face turns with the mouse");
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                try
                {
                    wall.transform.position = axis + Vector3.right * .35f;
                    wall.transform.localScale = new Vector3(.08f, 2, 2);
                    Physics.SyncTransforms();
                    var eye = body.FirstPersonEye(walker, 0, 90);
                    Assert.That(eye.x - axis.x, Is.InRange(.12f, .25f), "crouched camera stops at the wall");
                }
                finally { Object.Destroy(wall); }
            }
            finally
            {
                Time.captureDeltaTime = previousDelta;
                game.Leave();
            }
        }
    }
}
