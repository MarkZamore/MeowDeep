using NUnit.Framework;
using UnityEngine;

namespace MeowDeep.Tests
{
    public sealed class ActorWorldTests
    {
        static readonly Vector3 Field = new Vector3(500, 100, 500);

        [Test]
        public void FirstPersonRayRejectsOcclusionAndTargetsTheNearestVisibleStation()
        {
            var actor = new CrewMember { id = "ray", position = Field, yaw = 0, pitch = 0 };
            var stand = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var cover = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                var target = stand.AddComponent<Station>();
                target.kind = StationKind.Part;
                stand.transform.position = CrewMotion.Eyes(actor) + Vector3.forward * 2.34f;
                stand.transform.localScale = Vector3.one * .1f;
                cover.transform.position = CrewMotion.Eyes(actor) + Vector3.forward;
                Physics.SyncTransforms();
                Assert.IsNull(CrewMotion.Aim(actor));
                cover.SetActive(false);
                Physics.SyncTransforms();
                Assert.AreSame(target, CrewMotion.Aim(actor));
                target.kind = StationKind.Slots;
                Assert.IsNull(CrewMotion.Aim(actor));
                stand.transform.position -= Vector3.forward * .15f;
                Physics.SyncTransforms();
                Assert.AreSame(target, CrewMotion.Aim(actor));
                actor.yaw = 90f;
                Assert.IsNull(CrewMotion.Aim(actor));
            }
            finally
            {
                Object.DestroyImmediate(stand);
                Object.DestroyImmediate(cover);
            }
        }

#if UNITY_EDITOR
        [Test]
        public void CrouchedAndStandingPlayersCanAimPastTheLipOfTheAuthoredCradle()
        {
            var cradleAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Environment/Fixtures/Cradle.prefab");
            var relicAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Artifacts/Relic4.prefab");
            Assert.NotNull(cradleAsset);
            Assert.NotNull(relicAsset);
            var cradle = Object.Instantiate(cradleAsset, Field, Quaternion.identity);
            var relic = Object.Instantiate(relicAsset, Field + Vector3.up * .95f, Quaternion.identity);
            try
            {
                Physics.SyncTransforms();
                foreach (float height in new[] { ActorTuning.CrouchHeight, ActorTuning.StandingHeight })
                {
                    for (int side = 0; side < 4; side++)
                    {
                        var actor = new CrewMember { id = "inspector", height = height,
                            position = Field + Quaternion.Euler(0, side * 90f, 0) * Vector3.forward * 1.4f };
                        var angle = Quaternion.LookRotation(relic.transform.position - CrewMotion.Eyes(actor)).eulerAngles;
                        actor.yaw = angle.y;
                        actor.pitch = Mathf.DeltaAngle(0, angle.x);
                        Assert.That(CrewMotion.Aim(actor), Is.SameAs(relic.GetComponent<Station>()),
                            $"The stand occluded the relic from side {side} at capsule height {height}.");
                    }
                }
            }
            finally { Object.DestroyImmediate(cradle); Object.DestroyImmediate(relic); }
        }
#endif

        [Test]
        public void WatcherSeesExposedHeadLosesSightBehindWallAndDetectsNearbyFromAnyAngle()
        {
            var root = new GameObject("Perception fixture");
            var obstruction = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                root.transform.position = Field;
                var watcher = root.AddComponent<WatcherBrain>();
                var actor = new CrewMember { id = "hidden", position = Field + Vector3.forward * 2.5f, crouched = true };
                obstruction.transform.position = Field + new Vector3(0, .61f, 1.25f);
                obstruction.transform.localScale = new Vector3(2, 1.22f, .04f);
                Physics.SyncTransforms();
                var partial = watcher.Inspect(actor);
                Assert.That(partial.samples, Is.EqualTo(1));
                Assert.That(partial.field.recognition, Is.EqualTo(5f));
                Assert.True(partial.sees);
                obstruction.transform.localScale = new Vector3(2, 4, .1f);
                Physics.SyncTransforms();
                Assert.False(watcher.Inspect(actor).sees);
                obstruction.SetActive(false);
                root.transform.rotation = Quaternion.Euler(0, 180, 0);
                Physics.SyncTransforms();
                Assert.False(watcher.Inspect(actor).sees);
                actor.position = Field + Vector3.forward;
                Assert.True(watcher.Inspect(actor).sees);
                Assert.That(watcher.Inspect(actor).field.angle, Is.EqualTo(360f));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(obstruction);
            }
        }

        [TestCase(0f)]
        [TestCase(.31f)]
        public void ARunningJumpLandsOnAStepCrate(float sideways)
        {
            var previousMap = WorldMap.Current;
            var room = new GameObject("Crate jump fixture");
            room.AddComponent<WorldMap>();
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.SetParent(room.transform);
            ground.transform.position = Field + Vector3.down * .1f;
            ground.transform.localScale = new Vector3(8f, .2f, 8f);
            var crate = new GameObject("Step crate");
            crate.transform.SetParent(room.transform);
            crate.transform.position = Field;
            var box = crate.AddComponent<BoxCollider>();
            box.size = new Vector3(.65f, .56f, .56f);
            box.center = Vector3.up * .28f;
            var prop = crate.AddComponent<PhysicsProp>();
            prop.Body.constraints = RigidbodyConstraints.FreezeAll;
            var actor = new CrewMember { id = "crate-jump", position = Field + new Vector3(sideways, .02f, -1.4f) };
            var view = ActorStage.Body(actor);
            Physics.SyncTransforms();
            try
            {
                var forward = new PilotInput { move = Vector2.up };
                for (int i = 0; i < 10; ++i) CrewMotion.Integrate(actor, forward, .02f, view);
                Assert.True(actor.grounded);
                forward.jump = true;
                CrewMotion.Integrate(actor, forward, .02f, view);
                forward.jump = false;
                float apex = actor.position.y;
                for (int i = 0; i < 40; ++i)
                {
                    // Brake over the crate instead of running off the far side.
                    if (actor.position.z >= Field.z - .2f) forward.move = Vector2.zero;
                    CrewMotion.Integrate(actor, forward, .02f, view);
                    apex = Mathf.Max(apex, actor.position.y);
                    if (actor.grounded && actor.position.y > Field.y + .5f) break;
                }
                Assert.That(actor.position.y, Is.GreaterThan(Field.y + .5f),
                    $"The jump peaked at {apex - Field.y:0.000} m and ended {actor.position.z - Field.z:0.000} m from the centre.");
                Assert.True(actor.grounded);
            }
            finally
            {
                Object.DestroyImmediate(room);
                if (previousMap) { previousMap.enabled = false; previousMap.enabled = true; }
            }
        }

        [Test]
        public void JumpWithCrouchedPartnerReachesTheHigherLedge()
        {
            var saved = Expedition.I.State.crew;
            var previousMap = WorldMap.Current;
            var map = new GameObject("Jump fixture");
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            float Apex(bool assist)
            {
                var actor = new CrewMember { id = assist ? "boost" : "jump", position = Field + Vector3.up * .03f };
                var helper = new CrewMember
                {
                    id = "partner", position = Field + Vector3.right * .82f, crouched = assist, grounded = true
                };
                Expedition.I.State.crew = new[] { actor, helper };
                for (int i = 0; i < 10; i++) CrewMotion.Step(actor, default, .02f);
                Assert.True(actor.grounded);
                float start = actor.position.y;
                CrewMotion.Step(actor, new PilotInput { jump = true }, .02f);
                float high = actor.position.y;
                for (int i = 0; i < 80; i++)
                {
                    CrewMotion.Step(actor, default, .02f);
                    high = Mathf.Max(high, actor.position.y);
                    if (actor.grounded) break;
                }
                Assert.True(actor.grounded);
                return high - start;
            }
            try
            {
                map.AddComponent<WorldMap>();
                ground.transform.position = Field + Vector3.down * .12f;
                ground.transform.localScale = new Vector3(8, .24f, 8);
                Physics.SyncTransforms();
                Assert.That(Apex(false), Is.InRange(ActorTuning.JumpHeight - .05f, ActorTuning.JumpHeight + .05f));
                // Both attempts use the same physical start point. Retire the former collision body.
                var first = map.GetComponentInChildren<ActorView>();
                if (first) first.Controller.enabled = false;
                Assert.That(Apex(true), Is.InRange(1.83f, 1.96f));

                // A jump spends stamina, and a cat without enough of it stays on the ground.
                var tired = new CrewMember
                {
                    id = "tired", position = Field + new Vector3(0, .03f, 2.5f), stamina = ActorTuning.JumpCost * .5f
                };
                Expedition.I.State.crew = new[] { tired };
                for (int i = 0; i < 10; i++) CrewMotion.Step(tired, default, .02f);
                Assert.True(tired.grounded);
                float stand = tired.position.y;
                CrewMotion.Step(tired, new PilotInput { jump = true }, .02f);
                for (int i = 0; i < 10; i++) CrewMotion.Step(tired, default, .02f);
                Assert.That(tired.position.y - stand, Is.LessThan(.02f), "Without stamina the cat cannot jump.");
                tired.stamina = ActorTuning.StaminaCapacity;
                CrewMotion.Step(tired, new PilotInput { jump = true }, .02f);
                Assert.That(tired.stamina, Is.EqualTo(ActorTuning.StaminaCapacity - ActorTuning.JumpCost).Within(.02f));
                Assert.False(tired.grounded, "A rested cat jumps.");
            }
            finally
            {
                Expedition.I.State.crew = saved;
                Object.DestroyImmediate(map);
                Object.DestroyImmediate(ground);
                if (previousMap) { previousMap.enabled = false; previousMap.enabled = true; }
            }
        }

        [Test]
        public void MotorWalksAgainstWallAndKeepsCrouchedBeneathLowRoof()
        {
            var oldMap = WorldMap.Current;
            var map = new GameObject("Motor fixture");
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var roof = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                map.AddComponent<WorldMap>();
                floor.transform.position = Field + Vector3.down * .10f;
                floor.transform.localScale = new Vector3(8, .2f, 8);
                wall.transform.position = Field + new Vector3(0, 1f, 2);
                wall.transform.localScale = new Vector3(6, 2f, .15f);
                roof.SetActive(false);
                Physics.SyncTransforms();
                var actor = new CrewMember { id = "motor", position = Field + Vector3.up * .03f };
                var forward = new PilotInput { move = Vector2.up };
                for (int i = 0; i < 80; i++) CrewMotion.Step(actor, forward, .02f);
                Assert.That(actor.position.z - Field.z, Is.InRange(1.3f, 1.85f));
                var crouch = new PilotInput { crouch = true };
                for (int i = 0; i < 16; i++) CrewMotion.Step(actor, crouch, .02f);
                Assert.That(actor.height, Is.EqualTo(ActorTuning.CrouchHeight).Within(.01f));
                roof.transform.position = actor.position + Vector3.up * 1.09f;
                roof.transform.localScale = new Vector3(2, .12f, 2);
                roof.SetActive(true);
                Physics.SyncTransforms();
                for (int i = 0; i < 24; i++) CrewMotion.Step(actor, default, .02f);
                Assert.True(actor.crouched);
                roof.SetActive(false);
                Physics.SyncTransforms();
                for (int i = 0; i < 18; i++) CrewMotion.Step(actor, default, .02f);
                Assert.That(actor.height, Is.EqualTo(ActorTuning.StandingHeight).Within(.01f));
            }
            finally
            {
                Object.DestroyImmediate(map);
                Object.DestroyImmediate(floor);
                Object.DestroyImmediate(wall);
                Object.DestroyImmediate(roof);
                if (oldMap) { oldMap.enabled = false; oldMap.enabled = true; }
            }
        }
    }
}
