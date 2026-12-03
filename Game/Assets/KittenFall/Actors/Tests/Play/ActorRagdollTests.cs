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
        public IEnumerator OpenLab()
        {
            session = Expedition.I;
            if (!string.IsNullOrEmpty(session.LocalId))
            {
                session.Leave();
                yield return null;
            }
            yield return SceneManager.LoadSceneAsync("Lab");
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
        public IEnumerator CloseLab()
        {
            Object.Destroy(floor);
            Object.Destroy(obstacle);
            session.Leave();
            yield return null;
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

        void AssertFirstPerson()
        {
            var skin = View().GetComponentInChildren<SkinnedMeshRenderer>();
            Assert.AreEqual(ShadowCastingMode.ShadowsOnly, skin.shadowCastingMode);
            Assert.That(Vector3.Distance(ActorStage.PlayerCamera.transform.position, Head(skin).position), Is.LessThan(.65f));
        }

        static Transform Head(SkinnedMeshRenderer skin)
            => System.Array.Find(skin.bones, bone => bone && bone.name == "head");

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
