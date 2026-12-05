using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace MeowDeep.Tests
{
    public sealed class ActorRagdollTests
    {
        static readonly Vector3 Start = new Vector3(250, 50, 250);
        Expedition session;
        CrewMember actor;
        GameObject floor, obstacle;

        [UnitySetUp]
        public IEnumerator OpenFloor()
        {
            session = Expedition.I;
            if (!string.IsNullOrEmpty(session.LocalId))
            {
                session.Leave();
                yield return null;
            }
            yield return SceneManager.LoadSceneAsync("Floor1");
            actor = session.State.Find(session.LocalId);
            Assert.NotNull(actor);
            floor = Box(Start + Vector3.down * .1f, new Vector3(24f, .2f, 24f));
            actor.position = Start + Vector3.up * .03f;
            actor.yaw = 0;
            actor.velocity = Vector3.zero;
            Physics.SyncTransforms();
            yield return new WaitForFixedUpdate();
        }

        [UnityTearDown]
        public IEnumerator CloseFloor()
        {
            Object.Destroy(floor);
            Object.Destroy(obstacle);
            session.Leave();
            yield return null;
        }

        [Test]
        public void WardrobeUpdatesTheBodyAndBothReachPawsWithoutChangingPupils()
        {
            var view = View();
            var appearance = view.GetComponentInChildren<CatAppearance>();
            var block = new MaterialPropertyBlock();
            var map = Shader.PropertyToID("_BaseMap");
            var tint = Shader.PropertyToID("_BaseColor");
            Assert.AreEqual(CrewMember.CoatCount, appearance.furs.Length);
            int arms = 0;
            for (int color = 0; color < CrewMember.CoatCount; color++)
            {
                actor.color = color;
                view.Present(actor, false, true);
                foreach (var skin in appearance.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (skin.name.StartsWith("Pupil")) Assert.AreEqual("M_Cat_Pupils", skin.sharedMaterial.name);
                    else if (skin.name.StartsWith("Arm")) Arm(skin, color);
                    else Check(skin, appearance.coats[color]);
                }
                foreach (var paw in view.Arms.Surfaces()) Arm(paw, color);
            }
            Assert.AreEqual(4 * CrewMember.CoatCount, arms);
            // The atlases paint the arms alike, so the fur colours themselves must tell the coats apart.
            Assert.Greater(Difference(appearance.furs[0], appearance.furs[2]), .1f);
            Assert.Greater(Difference(appearance.furs[2], appearance.furs[4]), .1f);

            void Check(Renderer skin, Material coat)
            {
                Assert.AreSame(coat, skin.sharedMaterial);
                skin.GetPropertyBlock(block);
                Assert.AreSame(coat.GetTexture(map), block.GetTexture(map));
            }

            // Sleeves and toe pads keep the coat atlas. Only the paw fur receives the wardrobe tint.
            void Arm(Renderer skin, int color)
            {
                arms++;
                var coat = appearance.coats[color];
                Assert.AreEqual(2, skin.sharedMaterials.Length, skin.name);
                if (color == 0)
                {
                    // The wrist is at |x| = 0.312 m in the artist mesh. The shoulder and sleeve stay on the atlas.
                    var mesh = ((SkinnedMeshRenderer)skin).sharedMesh;
                    var painted = mesh.GetSubMesh(0).bounds;
                    var fur = mesh.GetSubMesh(1).bounds;
                    Assert.Less(Mathf.Abs(painted.center.x) - painted.extents.x, .20f, skin.name);
                    Assert.Greater(Mathf.Abs(fur.center.x) - fur.extents.x, .29f, skin.name);
                }
                Assert.AreSame(coat, skin.sharedMaterials[0]);
                skin.GetPropertyBlock(block, 0);
                Assert.AreSame(coat.GetTexture(map), block.GetTexture(map));
                skin.GetPropertyBlock(block, 1);
                Assert.AreSame(Texture2D.whiteTexture, block.GetTexture(map));
                Assert.Less(Difference(appearance.furs[color], block.GetColor(tint)), .01f);
            }

            static float Difference(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);
        }

        [UnityTest]
        public IEnumerator FirstPersonBodyKeepsAnimatingForTheMirrorAndShadow()
        {
            yield return new WaitForSeconds(.1f);
            var view = View();
            var stage = Object.FindFirstObjectByType<ActorStage>();
            stage.enabled = false;
            try
            {
                Transform shin = null;
                foreach (var bone in view.GetComponentsInChildren<Transform>()) if (bone.name == "Shin.L") shin = bone;
                Assert.NotNull(shin);
                float low = float.MaxValue, high = float.MinValue, until = Time.time + .8f;
                while (Time.time < until)
                {
                    actor.sprinting = actor.grounded = true;
                    actor.velocity = Vector3.forward * ActorTuning.WalkSpeed * ActorTuning.SprintMultiplier;
                    actor.position += actor.velocity * Time.deltaTime;
                    view.Present(actor, true, true);
                    yield return null;
                    float angle = Mathf.DeltaAngle(0, shin.localEulerAngles.x);
                    low = Mathf.Min(low, angle);
                    high = Mathf.Max(high, angle);
                }
                Assert.AreEqual(ShadowCastingMode.ShadowsOnly, view.GetComponentInChildren<SkinnedMeshRenderer>().shadowCastingMode);
                Assert.Greater(high - low, 10f, "The legs must keep running while the camera sees only the shadow.");
            }
            finally { stage.enabled = true; }
        }

        [UnityTest]
        public IEnumerator FirstPersonCameraMatchesTheArtistEyesStandingAndCrouching()
        {
            yield return new WaitForSeconds(.25f);
            CheckEyes("Idle");
            actor.crouchHold = 1f;
            yield return new WaitForSeconds(.25f);
            Assert.True(actor.crouched);
            CheckEyes("Crouch");

            void CheckEyes(string pose)
            {
                var camera = ActorStage.PlayerCamera;
                Assert.AreEqual(62f, camera.fieldOfView);
                Assert.That(camera.transform.position.y, Is.EqualTo(CrewMotion.Eyes(actor).y).Within(.025f));
                var reference = Object.Instantiate(Resources.Load<GameObject>("MeowDeep/Cat"));
                try
                {
                    var animator = reference.GetComponentInChildren<Animator>();
                    var clip = System.Array.Find(animator.runtimeAnimatorController.animationClips, entry => entry.name == pose);
                    Assert.NotNull(clip);
                    clip.SampleAnimation(animator.gameObject, clip.length * .5f);
                    int count = 0;
                    foreach (var skin in reference.GetComponentsInChildren<SkinnedMeshRenderer>())
                    {
                        if (!skin.name.StartsWith("Pupil")) continue;
                        count++;
                        var mesh = new Mesh();
                        skin.BakeMesh(mesh);
                        // The reference prefab is at its authored size; the player's cat is drawn CatScale times larger.
                        var pupil = skin.transform.TransformPoint(mesh.bounds.center) * ActorTuning.CatScale;
                        Object.Destroy(mesh);
                        Assert.That(camera.transform.position.y - actor.position.y, Is.EqualTo(pupil.y).Within(.025f * ActorTuning.CatScale));
                    }
                    Assert.AreEqual(2, count);
                }
                finally { Object.Destroy(reference); }

                // The camera sits on the face of the player's own cat, as far ahead of its body as its pupils.
                var forward = Quaternion.Euler(0, actor.yaw, 0) * Vector3.forward;
                float cameraAhead = Vector3.Dot(camera.transform.position - actor.position, forward);
                int pupils = 0;
                foreach (var skin in ActorStage.Body(actor).GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (!skin.name.StartsWith("Pupil")) continue;
                    pupils++;
                    var mesh = new Mesh();
                    skin.BakeMesh(mesh, true);
                    var centre = skin.transform.position + skin.transform.rotation * mesh.bounds.center;
                    Object.Destroy(mesh);
                    Assert.That(cameraAhead, Is.EqualTo(Vector3.Dot(centre - actor.position, forward)).Within(.06f),
                        pose + ": the camera sits on the cat's face, at its eyes.");
                }
                Assert.AreEqual(2, pupils);
            }
        }

        [UnityTest]
        public IEnumerator SoloDeathReturnsToLobbyOnTheNextSimulationStep()
        {
            Assert.True(session.IsSolo);
            session.Damage(actor.id, 100);
            Assert.Zero(session.State.defeatRemaining);
            for (int frame = 0; frame < 25 && session.State.scene != "Lobby"; frame++)
                yield return new WaitForFixedUpdate();
            Assert.AreEqual("Lobby", session.State.scene);
            for (int frame = 0; frame < 120 && session.State.transitioning; frame++) yield return null;
            Assert.AreEqual("Lobby", SceneManager.GetActiveScene().name);
            Assert.AreEqual(100, session.State.Find(session.LocalId).hp);
        }

        [Test]
        public void ArtistLocomotionTracksMotionAndHoldsTheCrouchPose()
        {
            var view = View();
            var animator = view.GetComponentInChildren<Animator>();
            actor.grounded = true;
            actor.velocity = Vector3.zero;
            Check("Idle");
            actor.velocity = Vector3.forward;
            Check("Walk");
            actor.sprinting = true;
            Check("Run");
            actor.sprinting = false;
            actor.crouched = true;
            Check("CrouchWalk");
            // The crouch clip advances on its own clock even with the standing gait phase held fixed.
            var shin = view.GetComponentInChildren<ActorRagdollRig>().left.shin;
            var first = shin.localRotation;
            animator.SetFloat("GaitPhase", .25f);
            animator.Update(.18f);
            Assert.Greater(Quaternion.Angle(first, shin.localRotation), 1f);
            var timedPose = shin.localRotation;
            animator.SetFloat("GaitPhase", .75f);
            animator.Update(0);
            Assert.Less(Quaternion.Angle(timedPose, shin.localRotation), .1f);
            actor.velocity = Vector3.zero;
            Check("Crouch");
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).normalizedTime, Is.EqualTo(.5f).Within(.01f));
            actor.crouched = false;
            actor.grounded = false;
            actor.velocity = Vector3.up;
            Check("Jump");
            actor.velocity = Vector3.down;
            Check("Jump");
            actor.grounded = true;
            Check("Idle");

            void Check(string name)
            {
                view.Present(actor, false, true);
                animator.Update(0);
                animator.Update(.15f);
                animator.Update(0);
                Assert.True(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer." + name), name);
            }
        }

        [UnityTest]
        public IEnumerator WeakHitUsesTheControllerAndStopsAgainstAWall()
        {
            obstacle = Box(Start + new Vector3(0, .8f, .45f), new Vector3(2f, 1.6f, .1f));
            Physics.SyncTransforms();
            session.Damage(actor.id, 8, Vector3.forward, .9f);
            Assert.AreEqual(CrewReaction.Hit, actor.reaction);
            Assert.False(actor.CanAct);
            yield return WaitFor(CrewReaction.Normal);
            Assert.AreEqual(92, actor.hp);
            Assert.That(actor.position.z - Start.z, Is.InRange(.05f, .21f));
            Assert.True(View().Controller.enabled);
        }

        [UnityTest]
        public IEnumerator WeakHitRisesThenLandsFartherAlongTheArc()
        {
            Vector3 initial = actor.position;
            Vector3 apex = initial;
            session.Damage(actor.id, 8, Vector3.forward, .9f);
            for (int frame = 0; frame < 30 && !actor.CanAct; frame++)
            {
                yield return new WaitForFixedUpdate();
                if (actor.position.y > apex.y) apex = actor.position;
            }
            Assert.That(apex.y - initial.y, Is.InRange(.045f, .14f));
            Assert.That(apex.z - initial.z, Is.GreaterThan(.12f));
            Assert.That(actor.position.z - apex.z, Is.GreaterThan(.06f));
            Assert.That(actor.position.y, Is.EqualTo(initial.y).Within(.04f));
            Assert.True(actor.grounded && actor.CanAct);
        }

        [UnityTest]
        public IEnumerator StrongBlowThrowsTheCatAlongAHighArc()
        {
            Vector3 initial = actor.position;
            float apex = initial.y;
            session.Damage(actor.id, 11, Vector3.forward, 1.45f);
            Assert.AreEqual(CrewReaction.Ragdoll, actor.reaction, "A strong blow skips the stagger and throws the cat at once.");
            Assert.True(actor.fallForward);
            bool rising = true;
            for (int frame = 0; frame < 150 && actor.reaction == CrewReaction.Ragdoll; frame++)
            {
                yield return new WaitForFixedUpdate();
                apex = Mathf.Max(apex, actor.position.y);
                if (rising && actor.position.y < apex - .05f) rising = false;
                if (!rising && actor.position.y < initial.y + .3f) break;
            }
            Assert.That(apex - initial.y, Is.GreaterThan(.45f), "The cat rises well above a stagger.");
            Assert.That(actor.position.z - initial.z, Is.GreaterThan(2.2f), "The cat lands metres away along the blow.");
            Assert.That(Mathf.Abs(actor.position.x - initial.x), Is.LessThan(1.2f));
            Assert.AreEqual(89, actor.hp);
        }

        [UnityTest]
        public IEnumerator KnockdownWaitsForHeadroomAndDeathInterruptsRecovery()
        {
            session.Damage(actor.id, 11, Vector3.back, 1.45f);
            Assert.AreEqual(CrewReaction.Ragdoll, actor.reaction);
            Assert.False(actor.fallForward);
            yield return new WaitForSeconds(.3f);
            Assert.That(actor.ragdollPose.Length, Is.GreaterThanOrEqualTo(7));
            Assert.False(View().Controller.enabled);
            AssertFirstPerson();
            // Close the room overhead as soon as the flight ends, before the cat settles.
            for (int frame = 0; frame < 150 && actor.position.y > Start.y + .35f; frame++) yield return new WaitForFixedUpdate();
            Assert.AreEqual(CrewReaction.Ragdoll, actor.reaction);

            obstacle = Box(new Vector3(actor.position.x, Start.y + .93f, actor.position.z), new Vector3(10f, .2f, 10f));
            Physics.SyncTransforms();
            float elapsed = actor.reactionTime;
            session.Damage(actor.id, 3, Vector3.forward, 1.2f);
            Assert.AreEqual(elapsed, actor.reactionTime, "A blow on a cat that is already down pushes it without restarting recovery.");
            yield return new WaitForSeconds(1.1f);
            Assert.AreEqual(CrewReaction.Ragdoll, actor.reaction);

            obstacle.SetActive(false);
            Physics.SyncTransforms();
            yield return WaitFor(CrewReaction.GetUp);
            Assert.False(actor.CanAct);
            session.State.incubatorActive = true;
            session.State.incubatorPoint = Start;
            session.Damage(actor.id, 100, Vector3.back, 1.45f);
            Assert.AreEqual(CrewReaction.Ragdoll, actor.reaction);
            Assert.AreEqual(0, actor.hp);
            yield return new WaitForSeconds(1.1f);
            Assert.AreEqual(CrewReaction.Ragdoll, actor.reaction);
            Assert.False(View().Controller.enabled);
            var skin = View().GetComponentInChildren<SkinnedMeshRenderer>();
            Assert.AreEqual(ShadowCastingMode.On, skin.shadowCastingMode);
            var toCamera = ActorStage.PlayerCamera.transform.position - Head(skin).position;
            Assert.That(Vector3.ProjectOnPlane(toCamera, Vector3.up).magnitude, Is.GreaterThan(.85f));
        }

        [UnityTest]
        public IEnumerator RecreatedBodyContinuesFromCheckpointPoseAndMomentum()
        {
            session.Damage(actor.id, 11, Vector3.forward, 1.45f);
            yield return WaitFor(CrewReaction.Ragdoll);
            var saved = JsonUtility.FromJson<CrewMember>(JsonUtility.ToJson(actor));
            Assert.That(saved.ragdollPose, Is.Not.Empty);
            // Move the checkpoint clear of contacts and give every joint the same velocity.
            for (int i = 0; i < saved.ragdollPose.Length; i++)
            {
                saved.ragdollPose[i].position += Vector3.up * 3f;
                saved.ragdollPose[i].linearVelocity = Vector3.right * 2f;
                saved.ragdollPose[i].angularVelocity = Vector3.zero;
            }
            Object.DestroyImmediate(View().gameObject);
            actor.ragdollPose = saved.ragdollPose;
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(CrewReaction.Ragdoll, actor.reaction);
            Assert.That(actor.position.y, Is.GreaterThan(Start.y + 2f));
            float forwardSpeed = 0;
            foreach (var joint in actor.ragdollPose) forwardSpeed += joint.linearVelocity.x;
            Assert.That(forwardSpeed / actor.ragdollPose.Length, Is.GreaterThan(1f));
            Assert.False(View().Controller.enabled);
        }

        [UnityTest]
        public IEnumerator KnockdownRecoversOnOpenGroundAndRestoresControl()
        {
            session.Damage(actor.id, 11, Vector3.forward, 1.45f);
            Assert.True(actor.fallForward);
            yield return null;
            yield return null;
            AssertFirstPerson();
            yield return WaitFor(CrewReaction.GetUp);
            Assert.False(actor.CanAct);
            AssertFirstPerson();
            yield return WaitFor(CrewReaction.Normal);
            Assert.True(actor.CanAct);
            Assert.True(View().Controller.enabled);
            Assert.That(actor.position.y, Is.EqualTo(Start.y).Within(.08f));
        }

        [UnityTest]
        public IEnumerator CatThrownUnderALowTableCrawlsOutAndStands()
        {
            session.Damage(actor.id, 11, Vector3.back, 1.45f);
            yield return new WaitForSeconds(.3f);
            for (int frame = 0; frame < 150 && actor.position.y > Start.y + .35f; frame++) yield return new WaitForFixedUpdate();
            // A table too low for an upright cat and too wide for the short shuffle beside the body.
            var under = actor.position;
            obstacle = Table(under, 2.4f, .45f);
            Physics.SyncTransforms();
            yield return WaitFor(CrewReaction.GetUp);
            yield return WaitFor(CrewReaction.Normal);
            Assert.True(actor.CanAct);
            Assert.True(View().Controller.enabled);
            var offset = actor.position - under;
            Assert.That(Mathf.Max(Mathf.Abs(offset.x), Mathf.Abs(offset.z)), Is.GreaterThan(1.2f), "The cat stands up beside the table.");
            Assert.That(actor.position.y, Is.EqualTo(Start.y).Within(.08f));
        }

        [UnityTest]
        public IEnumerator ThrowIntoAThinWallStaysOnTheNearSide()
        {
            const float wall = 1.2f;
            obstacle = Box(Start + new Vector3(0, 1.5f, wall), new Vector3(6f, 3f, .04f));
            Physics.SyncTransforms();
            session.Damage(actor.id, 11, Vector3.forward, 1.45f);
            float farthest = float.MinValue;
            for (int frame = 0; frame < 120; frame++)
            {
                yield return new WaitForFixedUpdate();
                if (actor.ragdollPose == null) continue;
                foreach (var joint in actor.ragdollPose) farthest = Mathf.Max(farthest, joint.position.z);
            }
            Assert.That(farthest, Is.LessThan(Start.z + wall), "No part of the body passes through the wall.");
            Assert.That(actor.position.z, Is.LessThan(Start.z + wall));
        }

        [UnityTest]
        public IEnumerator ThrowOffTheEdgeOfTheLevelReturnsTheCatToSafeFooting()
        {
            // High above the floor, with nothing below the floor.
            var high = Start + Vector3.up * 400f;
            floor.transform.position = high + Vector3.down * .1f;
            actor.position = high + new Vector3(11.2f, .03f, 0f);
            actor.velocity = Vector3.zero;
            Physics.SyncTransforms();
            for (int i = 0; i < 6; i++) yield return new WaitForFixedUpdate();
            Assert.True(actor.grounded);
            var safe = actor.position;

            session.Damage(actor.id, 11, Vector3.right, 1.45f);
            Assert.AreEqual(CrewReaction.Ragdoll, actor.reaction);
            yield return WaitFor(CrewReaction.Normal);
            Assert.True(actor.CanAct);
            Assert.That(Vector3.Distance(actor.position, safe), Is.LessThan(.3f), $"Returned to {actor.position}, stood at {safe}.");
            Assert.AreEqual(89, actor.hp);
        }

        static GameObject Table(Vector3 center, float size, float clearance)
        {
            var table = new GameObject("Table");
            var top = Box(center + Vector3.up * (clearance + .04f), new Vector3(size, .08f, size));
            top.transform.SetParent(table.transform, true);
            float corner = size * .5f - .1f;
            foreach (var x in new[] { -corner, corner })
            foreach (var z in new[] { -corner, corner })
                Box(center + new Vector3(x, clearance * .5f, z), new Vector3(.08f, clearance, .08f)).transform.SetParent(table.transform, true);
            return table;
        }

        void AssertFirstPerson()
        {
            var skin = View().GetComponentInChildren<SkinnedMeshRenderer>();
            Assert.AreEqual(ShadowCastingMode.ShadowsOnly, skin.shadowCastingMode);
            Assert.That(Vector3.Distance(ActorStage.PlayerCamera.transform.position, Head(skin).position), Is.LessThan(.65f));
        }

        static Transform Head(SkinnedMeshRenderer skin)
            => skin.GetComponentInParent<ActorRagdollRig>().head;

        IEnumerator WaitFor(CrewReaction reaction)
        {
            float end = Time.realtimeSinceStartup + 7f;
            while (actor.reaction != reaction && Time.realtimeSinceStartup < end) yield return null;
            Assert.AreEqual(reaction, actor.reaction, $"HP={actor.hp}, position={actor.position}, elapsed={actor.reactionTime}");
            yield return null;
        }

        ActorView View()
        {
            foreach (var view in Object.FindObjectsByType<ActorView>(FindObjectsSortMode.None))
                if (view.Id == actor.id) return view;
            Assert.Fail("No view for the player.");
            return null;
        }

        static GameObject Box(Vector3 position, Vector3 size)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.transform.position = position;
            box.transform.localScale = size;
            return box;
        }
    }
}
