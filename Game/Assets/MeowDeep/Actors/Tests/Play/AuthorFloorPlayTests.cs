#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace MeowDeep.Tests
{
    public sealed class AuthorFloorPlayTests
    {
        [UnityTest]
        public IEnumerator EveryDungeonSpawnFacesTheRouteOut()
        {
            while (!Expedition.I) yield return null;
            var game = Expedition.I;
            for (int floor = 1; floor <= 5; floor++)
            {
                game.Leave();
                yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "Menu");
                yield return SceneManager.LoadSceneAsync("Floor" + floor);
                var map = WorldMap.Current;
                Assert.AreEqual(6, map.spawns.Length);
                foreach (var pad in map.spawns)
                {
                    var path = new UnityEngine.AI.NavMeshPath();
                    Assert.True(UnityEngine.AI.NavMesh.CalculatePath(pad, map.exit,
                        UnityEngine.AI.NavMesh.AllAreas, path), $"Floor {floor}, pad {pad}");
                    var first = path.corners.Select(corner => ActorTuning.Horizontal(corner - pad))
                        .First(direction => direction.sqrMagnitude > .01f);
                    var facing = Quaternion.Euler(0, map.SpawnYaw(pad), 0) * Vector3.forward;
                    Assert.That(Vector3.Angle(first, facing), Is.LessThan(.1f), $"Floor {floor}, pad {pad}");
                }
                var actor = game.State.Find(game.LocalId);
                // Floors 2-5 are entered in the lift, facing its open doorway; the first floor starts at its pad.
                float expected = map.LiftPad(actor.index, out _, out float liftYaw) ? liftYaw : map.SpawnYaw(map.spawns[0]);
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(actor.yaw, expected)), Is.LessThan(.1f));
            }
            game.Leave();
        }

        [UnityTest]
        public IEnumerator CatsSlideAlongBothSpawnWallsAndWalkThroughTheArch()
        {
            while (!Expedition.I) yield return null;
            var game = Expedition.I;
            game.Leave();
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "Menu");
            yield return SceneManager.LoadSceneAsync("Floor1");
            yield return null;
            var cat = game.State.Find(game.LocalId);

            void Walk(Vector3 direction, int ticks, bool crouched = false)
            {
                var input = new PilotInput { yaw = Quaternion.LookRotation(direction).eulerAngles.y,
                    move = Vector2.up, crouch = crouched };
                for (int i = 0; i < ticks; i++) CrewMotion.Step(cat, input, .02f);
            }

            void Place(float x, float z)
            {
                cat.position = new Vector3(x, .05f, z);
                cat.velocity = Vector3.zero;
                for (int i = 0; i < 16; i++) CrewMotion.Step(cat, default, .02f);
            }

            // Keep pushing into the masonry while crossing its joints, then back away.
            foreach (bool crouched in new[] { false, true })
            foreach (var (x, face, normal, along) in new[] {
                (6.15f, -58.30f, Vector3.forward, Vector3.right),
                (10.70f, -58.30f, Vector3.forward, Vector3.left),
                (6.25f, -63.32f, Vector3.back, Vector3.right),
                (10.65f, -63.32f, Vector3.back, Vector3.left) })
            {
                Place(x, face - normal.z * 1.15f);
                Walk(normal, 75, crouched);
                float clearance = (face - cat.position.z) * normal.z;
                Assert.That(clearance, Is.InRange(ActorTuning.CapsuleRadius - .045f,
                    ActorTuning.CapsuleRadius + .08f), $"Wall at x={x}, crouched={crouched}");
                CrewMotion.Step(cat, new PilotInput { yaw = Quaternion.LookRotation(normal).eulerAngles.y,
                    move = Vector2.up, jump = true, crouch = crouched }, .02f);
                Walk(normal, 32, crouched);
                Assert.True(cat.grounded, "Land at the foot of the wall");
                Assert.That(cat.position.y, Is.LessThan(.10f), "The masonry must not catch the cat above the floor");
                float contactX = cat.position.x;
                Walk(along + normal * .6f, 24, crouched);
                Assert.That((cat.position.x - contactX) * along.x, Is.GreaterThan(.48f), "Slide along the wall");
                float contactZ = cat.position.z;
                Walk(-normal, 35, crouched);
                Assert.That((contactZ - cat.position.z) * normal.z, Is.GreaterThan(.65f), "Leave the wall");
            }

            foreach (float x in new[] { 7.85f, 8.45f, 9.04f })
            {
                Place(x, -59.3f);
                Walk(Vector3.forward, 65);
                Assert.That(cat.position.z, Is.GreaterThan(-57f), "Exit the spawn room through the arch");
                Walk(Vector3.back, 100);
                Assert.That(cat.position.z, Is.LessThan(-58.8f), "Return through the arch");
            }
        }

        [UnityTest]
        public IEnumerator KeysOnlyUnlockTheGateAndPitDeathUsesTheIncubator()
        {
            while (!Expedition.I) yield return null;
            var game = Expedition.I;
            game.Leave();
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "Menu");
            yield return SceneManager.LoadSceneAsync("Floor1");
            yield return null;
            var map = WorldMap.Current;
            var actor = game.State.Find(game.LocalId);
            Assert.NotNull(actor);
            var fixtures = map.GetComponentsInChildren<Station>();
            var gate = fixtures.Single(s => s.kind == StationKind.Gate);
            var gateLeaf = gate.GetComponent<FloorDoor>();
            game.State.difficulty = 2;
            ChestRules.Layout(game.State, map);
            Assert.AreEqual(ChestRules.PerFloor, map.chests.Length);
            var chests = fixtures.Where(s => s.kind == StationKind.Chest && ChestRules.KeyAt(game.State, s.index) >= 0)
                .OrderBy(s => ChestRules.KeyAt(game.State, s.index)).ToArray();
            Assert.AreEqual(KeyRules.Chests, chests.Length);
            Assert.True(chests.All(chest => ActorTuning.Horizontal(chest.transform.position - gate.transform.position).magnitude >=
                ChestRules.KeyGateDistance));

            void Use(Station target)
            {
                var bounds = target == gate ? gateLeaf.NavigationOpening : target.GetComponentInChildren<Collider>().bounds;
                for (int i=0; i<24; i++)
                {
                    var radial = Quaternion.Euler(0,i*15,0) * Vector3.forward;
                    var feet = bounds.center + radial * 1.65f;
                    feet.y = bounds.min.y;
                    actor.position = feet;
                    var look = Quaternion.LookRotation(bounds.center - CrewMotion.Eyes(actor)).eulerAngles;
                    actor.yaw = look.y;
                    actor.pitch = Mathf.DeltaAngle(0,look.x);
                    if (CrewMotion.Aim(actor) != target) continue;
                    game.Interact(actor.id);
                    return;
                }
                Assert.Fail("No interaction ray reached " + target.name);
            }
            var door = fixtures.First(s => s.kind == StationKind.Door).GetComponent<FloorDoor>();
            var closed = door.leaf.bounds;
            int doorBit = 1 << door.index;
            door.Obey(game.State, VoiceCommand.Open, actor);
            yield return new WaitForSeconds(1.5f);
            Assert.AreNotEqual(0, game.State.openDoors & doorBit, "The word swings the door open.");
            Assert.That(Mathf.Abs(door.Angle), Is.GreaterThan(.8f));
            var blockingBox = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                blockingBox.transform.position = closed.center;
                blockingBox.AddComponent<Rigidbody>().isKinematic = true;
                Physics.SyncTransforms();
                Assert.False(door.Accepts(game.State, VoiceCommand.Close), "Crate blocks the doorway");
                door.Obey(game.State, VoiceCommand.Close, actor);
                yield return new WaitForSeconds(.6f);
                Assert.AreNotEqual(0, game.State.openDoors & doorBit, "Crate blocks the doorway");
                blockingBox.SetActive(false);
                Physics.SyncTransforms();
                door.Obey(game.State, VoiceCommand.Close, actor);
                yield return new WaitForSeconds(2f);
                Assert.Zero(game.State.openDoors & doorBit);
                Assert.Zero(door.Angle, "The leaf latches shut.");
            }
            finally { Object.DestroyImmediate(blockingBox); }
            Use(gate);
            Assert.False(game.State.gateOpen);
            var firstChest = chests[0].GetComponent<ExpeditionChest>();
            Assert.NotNull(firstChest.lid.GetComponentInChildren<MeshFilter>().sharedMesh);
            Assert.Zero(firstChest.contents.childCount, "The key hides under the closed lid.");
            Use(chests[0]);
            Assert.True(KeyRules.LidOpen(game.State,0));
            Assert.False(KeyRules.Taken(game.State,0), "The first use only opens the chest.");
            ParticleSystem reveal = null;
            float deadline = Time.time + .8f;
            while (Time.time < deadline && (!reveal || reveal.particleCount == 0))
            {
                yield return null;
                reveal = firstChest.GetComponentInChildren<ParticleSystem>();
            }
            Assert.IsTrue(reveal && reveal.particleCount > 0, "Gold sparks mark the key reveal.");
            yield return new WaitForSeconds(.6f);
            Assert.That(Quaternion.Angle(firstChest.lid.localRotation, Quaternion.AngleAxis(100f, firstChest.hingeAxis)), Is.LessThan(1f));
            var keyView = firstChest.contents.Cast<Transform>().Single(child => child.name.StartsWith("GateKey"));
            Assert.True(keyView.gameObject.activeSelf, "The key lies in the open chest.");
            var chestBox = chests[0].GetComponentInChildren<Collider>().bounds;
            Assert.True(chestBox.Contains(keyView.position), "The key lies inside the chest.");
            Use(chests[0]);
            Assert.AreEqual(1,game.State.keyChests);
            Assert.AreEqual(1,KeyRules.Carried(actor), "The key goes into the inventory.");
            Assert.AreEqual(KeyRules.Key(0),LootKinds.InPaws(actor), "Empty paws hold the key.");
            yield return null;
            Assert.False(keyView.gameObject.activeSelf);
            Use(gate);
            Assert.AreEqual(1,game.State.gateKeys);
            Assert.AreEqual(0,KeyRules.Carried(actor), "The key stays in the gate.");
            Assert.False(game.State.gateOpen);
            Use(chests[1]);
            Use(chests[1]);
            Assert.AreEqual(KeyRules.Key(1),LootKinds.InPaws(actor));
            game.Drop(actor.id);
            var loose = game.State.loot.Single(entry => entry.kind == LootKinds.GateKey);
            Assert.AreEqual(0,KeyRules.Carried(actor), "Q drops the key like any other item.");
            game.Recover(loose);
            Assert.False(game.State.loot.Any(entry => entry.kind == LootKinds.GateKey));
            Assert.False(KeyRules.Taken(game.State,1), "A lost key returns to its chest.");
            Use(chests[1]);
            Assert.AreEqual(1,KeyRules.Carried(actor));
            Use(gate);
            Assert.True(KeyRules.Unlocked(game.State));
            Assert.False(game.State.gateOpen);
            Assert.Zero(gateLeaf.Angle);
            var centre = gateLeaf.NavigationOpening.center;
            var paw = centre + Vector3.up * .05f;
            actor.position = new Vector3(centre.x, gateLeaf.NavigationOpening.min.y, centre.z) - gateLeaf.Forward;
            gateLeaf.Drive(paw, actor.position, 12f, .02f);
            gateLeaf.Step(game.State, .02f);
            Assert.That(Mathf.Abs(gateLeaf.Angle), Is.GreaterThan(0f));
            var carried = game.State.items[0];
            Assert.True(RelicRules.Take(actor, carried));
            var view = ActorStage.Body(actor);
            actor.position = map.spawns[0];
            actor.grounded = true;
            view.NoteFooting(actor);
            var capsule = map.GetComponentInChildren<Incubator>();
            actor.coins = 4;
            Use(capsule.GetComponent<Station>());
            Assert.True(game.State.incubatorActive);
            int balance = actor.coins;
            actor.position = map.pits[0].bounds.center;
            actor.grounded = false;
            view.NoteFooting(actor);
            Assert.Zero(actor.hp);
            Assert.That(actor.rebirthIn, Is.GreaterThan(0));
            Assert.True(game.State.incubatorActive);
            Assert.Less(game.State.defeatRemaining, 0f);
            Assert.That(carried.owner, Is.Empty);
            Assert.False(map.InPit(carried.position));
            float revivedBy = Time.realtimeSinceStartup + 7f;
            while (actor.hp == 0 && Time.realtimeSinceStartup < revivedBy) yield return null;
            Assert.AreEqual(100, actor.hp);
            Assert.AreEqual(balance, actor.coins);
        }

        [UnityTest]
        public IEnumerator ClubHitShowsStarsOnlyWhileTheWatcherIsStunned()
        {
            while (!Expedition.I) yield return null;
            Expedition.I.Leave();
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "Menu");
            yield return SceneManager.LoadSceneAsync("Floor1");
            yield return null;
            var body = new GameObject("Stun presentation fixture");
            try
            {
                var position = new Vector3(250f, 50f, 250f);
                var watcher = body.AddComponent<WatcherBrain>();
                watcher.Configure(100, EnemyKind.Blind, position, false);
                Physics.SyncTransforms();
                var attacker = new CrewMember { position = position + Vector3.back * 1.2f };
                attacker.selectedSlot = 1;
                attacker.quickSlots[0] = LootKinds.Slot(LootKinds.Club, "1");
                Assert.IsNull(body.GetComponentInChildren<ParticleSystem>());
                var game = Expedition.I;
                attacker.yaw = 180f;
                game.UseItemInPaws(attacker);
                Assert.AreEqual("stun-club:1", attacker.quickSlots[0], "A miss does not wear the club.");
                attacker.clubRecovery = 0f;
                attacker.yaw = 0f;
                game.UseItemInPaws(attacker);
                Assert.IsNull(attacker.quickSlots[0], "The last hit breaks the club.");
                Assert.AreEqual(Hotbar.Hands, attacker.selectedSlot);
                yield return null;
                yield return null;
                var stars = body.GetComponentInChildren<ParticleSystem>();
                Assert.IsNotNull(stars);
                var particles = new ParticleSystem.Particle[3];
                Assert.AreEqual(3, stars.GetParticles(particles));
                Assert.That(particles[0].position.y, Is.GreaterThan(body.GetComponent<CharacterController>().height));

                var saved = watcher.Capture();
                watcher.Step(Expedition.I.State, ActorTuning.ClubStun + .1f);
                yield return null;
                yield return null;
                Assert.IsFalse(stars.gameObject.activeSelf);
                watcher.RenderReplica(saved);
                yield return null;
                yield return null;
                Assert.IsTrue(stars.gameObject.activeSelf, "A guest renders the same stun from the snapshot.");
                Assert.AreEqual(3, stars.particleCount);
            }
            finally { Object.Destroy(body); }
        }

        [UnityTest]
        public IEnumerator WalkingCatPushesAShutDoorAndCrossesTheThreshold()
        {
            while (!Expedition.I) yield return null;
            var game = Expedition.I;
            game.Leave();
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "Menu");
            yield return SceneManager.LoadSceneAsync("Floor1");
            yield return null;

            var source = WorldMap.Current.GetComponentsInChildren<FloorDoor>().First(door => !door.gate);
            var fixture = new GameObject("Isolated player door fixture");
            fixture.transform.SetPositionAndRotation(new Vector3(270f, 50f, 250f), source.transform.parent.rotation);
            var door = Object.Instantiate(source.gameObject, fixture.transform, false).GetComponent<FloorDoor>();
            door.index = FloorDoor.MaxDoors - 1;
            var oldMode = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                var closed = door.leaf.bounds;
                var through = door.Forward;
                var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ground.transform.SetParent(fixture.transform, true);
                ground.transform.position = new Vector3(closed.center.x, closed.min.y - .1f, closed.center.z);
                ground.transform.localScale = new Vector3(8, .2f, 8);
                var actor = game.State.Find(game.LocalId);
                var start = closed.center - through * 1.2f;
                start.y = closed.min.y + .03f;
                actor.position = start;
                actor.velocity = Vector3.zero;
                var body = ActorStage.Body(actor);
                body.Place(start);
                Physics.SyncTransforms();

                const float dt = .02f;
                body.Move(through * 1.4f, Vector3.zero);
                door.Step(game.State, dt);
                Assert.Zero(door.Angle, "Contact without movement input does not push the door.");

                float largestStep = 0f;
                var input = new PilotInput { move = Vector2.up, yaw = Quaternion.LookRotation(through).eulerAngles.y };
                for (int i = 0; i < 125; i++)
                {
                    CrewMotion.Step(actor, input, dt);
                    float previous = door.Angle;
                    door.Step(game.State, dt);
                    largestStep = Mathf.Max(largestStep, Mathf.Abs(door.Angle - previous));
                    Physics.Simulate(dt);
                    if (Vector3.Dot(actor.position - closed.center, through) > .6f) break;
                }
                Assert.That(door.Angle, Is.GreaterThan(.25f), "Walking into the leaf swings it out of the way.");
                Assert.That(Vector3.Dot(actor.position - closed.center, through), Is.GreaterThan(.6f),
                    "The cat walks through without sprinting or using a paw.");
                Assert.That(largestStep, Is.LessThan(ActorTuning.EnemyDoorSpeed / 90f * dt));
            }
            finally
            {
                Physics.simulationMode = oldMode;
                Object.Destroy(fixture);
                game.Leave();
            }
        }

        [UnityTest]
        public IEnumerator ALatchedPawSwingsTheDoorInBothWalkingDirections()
        {
            while (!Expedition.I) yield return null;
            var game = Expedition.I;
            game.Leave();
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "Menu");
            yield return SceneManager.LoadSceneAsync("Floor1");
            yield return null;
            var source = WorldMap.Current.GetComponentsInChildren<FloorDoor>().First(door => !door.gate);
            var fixture = new GameObject("Isolated paw door fixture");
            fixture.transform.SetPositionAndRotation(new Vector3(270f, 50f, 250f), source.transform.parent.rotation);
            var door = Object.Instantiate(source.gameObject, fixture.transform, false).GetComponent<FloorDoor>();
            door.index = FloorDoor.MaxDoors - 1;
            try
            {
                Physics.SyncTransforms();
                const float dt = .02f;
                var forward = door.Forward;
                var cat = door.leaf.bounds.center - forward * 1.1f;
                for (int i = 0; i < 30 && door.Angle < .35f; i++)
                {
                    door.Drive(door.leaf.bounds.center, cat, 0f, dt, forward * ActorTuning.WalkSpeed);
                    door.Step(game.State, dt);
                    Physics.SyncTransforms();
                }
                Assert.That(door.Angle, Is.GreaterThan(.25f), "Walking drives the gripped leaf with no mouse stroke.");
                for (int i = 0; i < 40 && door.Angle > .05f; i++)
                {
                    door.Drive(door.leaf.bounds.center, cat, 0f, dt, -forward * ActorTuning.WalkSpeed);
                    door.Step(game.State, dt);
                    Physics.SyncTransforms();
                }
                Assert.That(door.Angle, Is.LessThan(.1f), "Reversing the walk closes the leaf.");
            }
            finally
            {
                Object.Destroy(fixture);
                game.Leave();
            }
        }

        [UnityTest]
        public IEnumerator WatcherShovesAShutDoorAwayAndWalksThrough()
        {
            while (!Expedition.I) yield return null;
            var game = Expedition.I;
            game.Leave();
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "Menu");
            yield return SceneManager.LoadSceneAsync("Floor1");
            yield return null;
            var source = WorldMap.Current.GetComponentsInChildren<FloorDoor>().First(door => !door.gate);
            var isolated = new GameObject("Isolated door fixture");
            isolated.transform.SetPositionAndRotation(new Vector3(250f, 50f, 250f), source.transform.parent.rotation);
            var doorObject = Object.Instantiate(source.gameObject, isolated.transform, false);
            var body = new GameObject("Watcher walking through the door");
            try
            {
                var door = doorObject.GetComponent<FloorDoor>();
                door.index = Enumerable.Range(0, FloorDoor.MaxDoors).Reverse()
                    .First(index => WorldMap.Current.GetComponentsInChildren<FloorDoor>().All(other => other.index != index));
                Assert.False(WorldMap.Current.GetComponentsInChildren<FloorDoor>().Any(other => other.index == door.index));
                var closed = door.leaf.bounds;
                var through = door.Forward;
                Vector3 start = closed.center - through * 1.2f;
                start.y = closed.min.y + .05f;
                body.transform.position = start;
                body.AddComponent<WatcherBrain>();
                var capsule = body.GetComponent<CharacterController>();
                capsule.enabled = true;
                Physics.SyncTransforms();
                float lowest = 0f, highest = 0f;
                for (float time = 0f; time < 3f; time += Time.deltaTime)
                {
                    capsule.Move(through * (1.6f * Time.deltaTime));
                    lowest = Mathf.Min(lowest, door.Angle);
                    highest = Mathf.Max(highest, door.Angle);
                    yield return null;
                }
                Assert.That(highest, Is.GreaterThan(.4f), "The stride shoves the leaf open.");
                Assert.That(lowest, Is.GreaterThan(-.02f), "The leaf never swings back into the watcher.");
                Assert.That(Vector3.Dot(body.transform.position - closed.center, through), Is.GreaterThan(.6f),
                    $"The watcher walks through the doorway instead of getting stuck: from {start} to {body.transform.position}.");
            }
            finally
            {
                Object.Destroy(isolated);
                Object.Destroy(body);
                game.Leave();
            }
        }

        [UnityTest]
        public IEnumerator ARatHeadMeetsAShutLeafWithoutPokingThroughIt()
        {
            while (!Expedition.I) yield return null;
            var game = Expedition.I;
            game.Leave();
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "Menu");
            yield return SceneManager.LoadSceneAsync("Floor1");
            yield return null;
            var source = WorldMap.Current.GetComponentsInChildren<FloorDoor>().First(door => !door.gate);
            var isolated = new GameObject("Isolated head door fixture");
            isolated.transform.SetPositionAndRotation(new Vector3(-250f, 50f, 250f), source.transform.parent.rotation);
            var doorObject = Object.Instantiate(source.gameObject, isolated.transform, false);
            var body = new GameObject("Rat walking into the door");
            try
            {
                var door = doorObject.GetComponent<FloorDoor>();
                door.index = Enumerable.Range(0, FloorDoor.MaxDoors).Reverse()
                    .First(index => WorldMap.Current.GetComponentsInChildren<FloorDoor>().All(other => other.index != index));
                var closed = door.leaf.bounds;
                var through = door.Forward;
                var start = closed.center - through * 1.6f;
                start.y = closed.min.y + .05f;
                var brain = body.AddComponent<WatcherBrain>();
                brain.Configure(0, EnemyKind.Possessed, start, false);
                body.transform.rotation = Quaternion.LookRotation(through);
                Physics.SyncTransforms();
                Assert.True(brain.Head(out _, out float radius), "The rat's snout has a hitbox.");
                Assert.That(ActorTuning.EnemyHead(EnemyKind.Possessed, out var local, out _) ? local.z + radius : 0f,
                    Is.GreaterThan(ActorTuning.EnemyRadius), "The snout reaches out past the body.");

                int pokes = 0;
                float highest = 0f;
                for (float time = 0f; time < 3.5f; time += Time.deltaTime)
                {
                    brain.Stride(through, 1.6f, Time.deltaTime);
                    if (brain.Head(out var head, out radius) && door.Overlaps(head, radius - .04f)) pokes++;
                    highest = Mathf.Max(highest, Mathf.Abs(door.Angle));
                    yield return null;
                }
                Assert.That(pokes, Is.Zero, "The snout never cuts into the leaf.");
                Assert.That(highest, Is.GreaterThan(.4f), "The head shoves the leaf open.");
                Assert.That(Vector3.Dot(body.transform.position - closed.center, through), Is.GreaterThan(.6f),
                    "The rat still walks through the doorway.");
            }
            finally
            {
                Object.Destroy(isolated);
                Object.Destroy(body);
                game.Leave();
            }
        }

        [UnityTest]
        public IEnumerator WatcherStuckAtADoorWalksThroughItAndCollidesWithItAgainAfterwards()
        {
            while (!Expedition.I) yield return null;
            var game = Expedition.I;
            game.Leave();
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "Menu");
            yield return SceneManager.LoadSceneAsync("Floor1");
            yield return null;
            var source = WorldMap.Current.GetComponentsInChildren<FloorDoor>().First(door => !door.gate);
            var isolated = new GameObject("Isolated stuck door fixture");
            isolated.transform.SetPositionAndRotation(new Vector3(250f, 50f, -250f), source.transform.parent.rotation);
            var doorObject = Object.Instantiate(source.gameObject, isolated.transform, false);
            var body = new GameObject("Watcher stuck at the door");
            try
            {
                var door = doorObject.GetComponent<FloorDoor>();
                door.index = Enumerable.Range(0, FloorDoor.MaxDoors).Reverse()
                    .First(index => WorldMap.Current.GetComponentsInChildren<FloorDoor>().All(other => other.index != index));
                var closed = door.leaf.bounds;
                var through = door.Forward;
                var start = closed.center - through * (ActorTuning.EnemyRadius + .1f);
                start.y = closed.min.y + .05f;
                body.transform.position = start;
                var brain = body.AddComponent<WatcherBrain>();
                var capsule = body.GetComponent<CharacterController>();
                capsule.enabled = true;
                Physics.SyncTransforms();

                // A leaf met edge-on, along its own face, still gives way instead of standing as a wall.
                var along = Vector3.Cross(Vector3.up, through).normalized;
                Assert.True(door.Yields(closed.center, along, start), "A shove along the leaf turns it away from the enemy.");

                // The watcher tries to walk on but gets nowhere at the shut door.
                float waited = 0f;
                while (waited < ActorTuning.EnemyDoorUnstuckTime - .3f)
                {
                    brain.WatchDoors(Time.deltaTime, true);
                    waited += Time.deltaTime;
                    yield return null;
                }
                Assert.IsNull(brain.Passing, "A short wait at the door is not yet being stuck.");
                Assert.False(Physics.GetIgnoreCollision(door.leaf, capsule));
                for (float time = 0f; time < .6f && !brain.Passing; time += Time.deltaTime)
                {
                    brain.WatchDoors(Time.deltaTime, true);
                    yield return null;
                }
                Assert.AreSame(door, brain.Passing, "Stuck long enough, the watcher passes the door.");
                Assert.True(Physics.GetIgnoreCollision(door.leaf, capsule), "It walks through the leaf.");

                capsule.Move(through * (ActorTuning.EnemyRadius + 2.6f));
                Assert.That(Vector3.Dot(body.transform.position - closed.center, through), Is.GreaterThan(2f),
                    "Nothing of the leaf holds the watcher back.");
                brain.WatchDoors(Time.deltaTime, true);
                Assert.IsNull(brain.Passing, "Out of the doorway, the watcher no longer passes the door.");
                Assert.False(Physics.GetIgnoreCollision(door.leaf, capsule), "It collides with the leaf again.");
            }
            finally
            {
                Object.Destroy(isolated);
                Object.Destroy(body);
                game.Leave();
            }
        }

        [UnityTest]
        public IEnumerator WatcherWalksThroughABrokenLeafThatStillStopsACat()
        {
            while (!Expedition.I) yield return null;
            var game = Expedition.I;
            game.Leave();
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "Menu");
            yield return SceneManager.LoadSceneAsync("Floor1");
            yield return null;
            var source = WorldMap.Current.GetComponentsInChildren<FloorDoor>().First(door => !door.gate);
            var isolated = new GameObject("Isolated broken door fixture");
            isolated.transform.SetPositionAndRotation(new Vector3(-250f, 50f, 250f), source.transform.parent.rotation);
            var doorObject = Object.Instantiate(source.gameObject, isolated.transform, false);
            var body = new GameObject("Watcher crossing the broken leaf");
            try
            {
                var door = doorObject.GetComponent<FloorDoor>();
                door.index = Enumerable.Range(0, FloorDoor.MaxDoors).Reverse()
                    .First(index => WorldMap.Current.GetComponentsInChildren<FloorDoor>().All(other => other.index != index));
                var leafBody = door.motion.GetComponent<Rigidbody>();
                // Break the door, then hold the loose leaf still where it stands.
                typeof(FloorDoor).GetMethod("Loosen", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                    .Invoke(door, null);
                leafBody.isKinematic = true;
                Assert.True(door.Broken);
                var closed = door.leaf.bounds;
                var through = door.Forward;
                Vector3 start = closed.center - through * 1.2f;
                start.y = closed.min.y + .05f;
                body.transform.position = start;
                body.AddComponent<WatcherBrain>();
                var capsule = body.GetComponent<CharacterController>();
                capsule.enabled = true;
                Physics.SyncTransforms();
                capsule.Move(through * 2.4f);
                Assert.That(Vector3.Dot(body.transform.position - closed.center, through), Is.GreaterThan(.8f),
                    "The watcher passes through the broken leaf.");

                var cat = new GameObject("Cat at the broken leaf");
                try
                {
                    cat.transform.position = start;
                    var controller = cat.AddComponent<CharacterController>();
                    controller.radius = ActorTuning.CapsuleRadius;
                    controller.height = 1f;
                    controller.center = Vector3.up * .5f;
                    Physics.SyncTransforms();
                    controller.Move(through * 2.4f);
                    Assert.That(Vector3.Dot(cat.transform.position - closed.center, through), Is.LessThan(0f),
                        "A cat still bumps into the broken leaf.");
                }
                finally { Object.Destroy(cat); }
                yield return null;
            }
            finally
            {
                Object.Destroy(isolated);
                Object.Destroy(body);
                game.Leave();
            }
        }

        [UnityTest]
        public IEnumerator AssistedCatsCrossTheTwoMandatoryUpperPassages()
        {
            while (!Expedition.I) yield return null;
            var game = Expedition.I;
            foreach (int floor in new[]{3,4})
            {
                game.Leave();
                yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "Menu");
                yield return SceneManager.LoadSceneAsync("Floor"+floor);
                yield return null;
                var map = WorldMap.Current;
                var actor = game.State.Find(game.LocalId);
                var across = floor == 3 ? Vector3.left : Vector3.forward;
                var sill = floor == 3 ? "F03_floor_0342" : "F04_static_0052";
                var bounds = map.GetComponentsInChildren<Collider>().Single(c=>c.name == sill).bounds;
                var centre = new Vector3(bounds.center.x,map.spawns[0].y,bounds.center.z);
                actor.position = centre - across * 1.2f;
                actor.velocity = Vector3.zero;
                var helper = new CrewMember {id="assistant",index=1,position=actor.position + Vector3.Cross(across,Vector3.up)*.8f,
                    crouched=true,grounded=true};
                game.State.crew = new[]{actor,helper};
                for(int i=0;i<10;i++) CrewMotion.Step(actor,default,.02f);
                float yaw = Quaternion.LookRotation(across).eulerAngles.y;
                for(int i=0;i<95;i++)
                    CrewMotion.Step(actor,new PilotInput{yaw=yaw,move=Vector2.up,jump=i==0,crouch=true},.02f);
                Assert.Greater(Vector3.Dot(actor.position-centre,across),.7f, "Landing beyond "+sill+" at "+actor.position);
            }
        }

        [UnityTearDown]
        public IEnumerator ReturnToMenu()
        {
            if (Expedition.I) Expedition.I.Leave();
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "Menu");
        }
    }
}
#endif
