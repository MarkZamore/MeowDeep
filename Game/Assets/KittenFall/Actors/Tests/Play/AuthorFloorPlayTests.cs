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
        public IEnumerator BothKeyChestsUnlockTheGateAndPitDeathOverridesSoloRebirth()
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
            var chests = fixtures.Where(s => s.kind == StationKind.KeyChest).OrderBy(s=>s.index).ToArray();

            void Use(Station target)
            {
                var bounds = target.GetComponentInChildren<Collider>().bounds;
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
            var blockingBox = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                blockingBox.transform.position = closed.center;
                blockingBox.AddComponent<Rigidbody>().isKinematic = true;
                Physics.SyncTransforms();
                door.Push(closed.center + Vector3.forward);
                Assert.AreNotEqual(0,game.State.openDoors & (1<<door.index));
                door.Use(game.State,actor.position);
                Assert.AreNotEqual(0,game.State.openDoors & (1<<door.index), "Crate blocks the doorway");
                blockingBox.SetActive(false);
                door.Use(game.State,actor.position);
                Assert.Zero(game.State.openDoors & (1<<door.index));
            }
            finally { Object.DestroyImmediate(blockingBox); }
            Use(gate);
            Assert.False(game.State.gateOpen);
            var firstChest = KeyChest.Of(chests[0]);
            Assert.True(firstChest.HasLid, "The fused lid of the artist chest is cut off.");
            Assert.False(firstChest.KeyVisible, "The key hides under the closed lid.");
            Use(chests[0]);
            Assert.True(KeyRules.LidOpen(game.State,0));
            Assert.False(KeyRules.Taken(game.State,0), "The first use only opens the chest.");
            yield return new WaitForSeconds(.9f);
            Assert.That(Mathf.Abs(firstChest.LidAngle), Is.GreaterThan(100f));
            Assert.True(firstChest.KeyVisible, "The key lies in the open chest.");
            var chestBox = chests[0].GetComponentInChildren<Collider>().bounds;
            Assert.True(chestBox.Contains(firstChest.KeySpot), "The key lies inside the chest.");
            var boards = firstChest.GetComponentsInChildren<MeshRenderer>().Where(r => r.name.EndsWith("ining")).ToArray();
            Assert.AreEqual(2, boards.Length, "The body and the lid are lined.");
            foreach (var board in boards)
            {
                var lining = board.sharedMaterial;
                Assert.That(lining.GetFloat("_Metallic"), Is.Zero, board.name + " is matte wood, not metal.");
                Assert.That(lining.GetFloat("_Smoothness"), Is.LessThan(.2f), board.name + " does not mirror the room.");
                Assert.AreSame(Texture2D.blackTexture, lining.GetTexture("_MetallicGlossMap"));
            }
            Use(chests[0]);
            Assert.AreEqual(1,game.State.keyChests);
            Assert.AreEqual(1,KeyRules.Carried(actor), "The key goes into the inventory.");
            Assert.AreEqual(KeyRules.Key(0),LootKinds.InPaws(actor), "Empty paws hold the key.");
            yield return null;
            Assert.False(firstChest.KeyVisible);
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
            Assert.True(game.State.gateOpen);
            var carried = game.State.items[0];
            Assert.True(RelicRules.Take(actor, carried));
            var view = ActorStage.Body(actor);
            actor.position = map.spawns[0];
            actor.grounded = true;
            view.NoteFooting(actor);
            actor.rebirthPaid = true;
            actor.position = map.pits[0].bounds.center;
            actor.grounded = false;
            view.NoteFooting(actor);
            Assert.Zero(actor.hp);
            Assert.Zero(actor.rebirthIn);
            Assert.False(actor.rebirthPaid);
            Assert.Zero(game.State.defeatRemaining);
            Assert.That(carried.owner, Is.Empty);
            Assert.False(map.InPit(carried.position));
        }

        [UnityTest]
        public IEnumerator WatcherPushesAnOpenDoorOutOfItsPath()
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
            var body = new GameObject("Watcher testing the open door");
            try
            {
                var door = doorObject.GetComponent<FloorDoor>();
                var closed = door.leaf.bounds;
                int bit = 1 << door.index;
                door.Use(game.State, closed.center);
                Assert.AreNotEqual(0, game.State.openDoors & bit);
                int swing = game.State.reversedDoors & bit;
                yield return new WaitForSeconds(.45f);
                var open = door.leaf.bounds;
                var approach = open.extents.x < open.extents.z ? Vector3.right : Vector3.forward;
                Vector3 start = open.center - approach * 1.15f;
                start.y = open.min.y + .05f;

                body.transform.position = start;
                body.AddComponent<WatcherBrain>();
                var capsule = body.GetComponent<CharacterController>();
                capsule.enabled = true;
                Physics.SyncTransforms();
                var hit = capsule.Move(approach * 1.4f);
                Assert.AreNotEqual(swing, game.State.reversedDoors & bit,
                    $"Contact: {hit}, closed at {closed.center}, open at {open.center}, moved from {start} to {body.transform.position}.");
                Assert.AreNotEqual(0, game.State.openDoors & bit);

                yield return new WaitForSeconds(.8f);
                Physics.SyncTransforms();
                capsule.Move(approach * 1.6f);
                Assert.That(Vector3.Dot(body.transform.position - open.center, approach), Is.GreaterThan(.2f));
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
