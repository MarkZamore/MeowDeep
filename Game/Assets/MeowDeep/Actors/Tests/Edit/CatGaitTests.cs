using NUnit.Framework;
using UnityEngine;

namespace MeowDeep.Tests
{
    public sealed class CatGaitTests
    {
        GameObject frame, floor;
        ActorRagdollRig rig;
        CatGait gait;
        Vector3 origin;
        float ankleHeight;

        [SetUp]
        public void SetUp()
        {
            origin = new Vector3(12, 40, 8);
            floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = origin - Vector3.up * .1f;
            floor.transform.localScale = new Vector3(30, .2f, 30);
            frame = new GameObject("Gait test");
            frame.transform.position = origin;
            var cat = Object.Instantiate(Resources.Load<GameObject>("MeowDeep/Cat"), frame.transform, false);
            cat.transform.localScale *= ActorTuning.CatScale;
            rig = cat.GetComponent<ActorRagdollRig>();
            ankleHeight = rig.left.foot.position.y - origin.y;
            gait = new CatGait(frame.transform, rig);
            Physics.SyncTransforms();
            Tick(Vector3.zero, 0, 1f / 60);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(frame);
            Object.DestroyImmediate(floor);
        }

        void Tick(Vector3 movement, float yaw, float dt, bool sprint = false)
        {
            frame.transform.position += movement;
            frame.transform.rotation = Quaternion.Euler(0, yaw, 0);
            gait.Advance(dt, 0, sprint);
            gait.Pose(0, true);
        }

        Transform Support => gait.ClipPhase < .5f ? rig.left.foot : rig.right.foot;

        [Test]
        public void PhaseDependsOnTravelAtDifferentFrameRatesAndSpeeds()
        {
            float Travel(int frames, float duration)
            {
                frame.transform.position = origin;
                gait.Reset();
                Tick(Vector3.zero, 0, duration / frames);
                for (int i = 0; i < frames; i++)
                    Tick(Vector3.forward * (2.35f / frames), 0, duration / frames);
                return gait.ClipPhase;
            }
            Assert.That(Travel(30, 2), Is.EqualTo(Travel(120, 1)).Within(.001f));
        }

        [Test]
        public void ShouldersCounterSwingAndHipsRemainSmoothAtGameplaySpeeds()
        {
            const float dt = 1f / 60;
            float worstRise = 0, largestSameSideSwing = 0;
            for (int i = 0; i < 270; i++)
            {
                float t = i * dt;
                float speed = Mathf.Lerp(0, ActorTuning.SprintSpeed, Mathf.SmoothStep(0, 1, t * .55f));
                float oldHeight = rig.hips.position.y;
                Tick(Vector3.forward * (dt * speed), 0, dt, speed > ActorTuning.WalkSpeed);
                worstRise = Mathf.Max(worstRise, Mathf.Abs(rig.hips.position.y - oldHeight));
                float hands = (rig.left.hand.position - rig.left.upperArm.position).z -
                    (rig.right.hand.position - rig.right.upperArm.position).z;
                float feet = rig.left.foot.position.z - rig.right.foot.position.z;
                largestSameSideSwing = Mathf.Max(largestSameSideSwing, feet * hands);
            }
            Assert.That(worstRise, Is.LessThan(.035f), "maximum vertical pelvis movement per 60 Hz frame");
            Assert.That(largestSameSideSwing, Is.LessThan(.0001f), "forward foot accompanies opposite hand");
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void FeetStayPlantedThroughReversalPivotAndStop(int hz)
        {
            float dt = 1f / hz;
            float drift = 0, lowest = 1, restMotion = 0;
            for (int i = 0; i < 4 * hz; i++)
            {
                float t = i * dt;
                Vector3 velocity = t < .7f ? Vector3.forward * ActorTuning.SprintSpeed :
                    t < 1.25f ? Vector3.back * ActorTuning.WalkSpeed : t < 1.9f ? Vector3.right * 1.6f : Vector3.zero;
                float yaw = 155f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.4f, 2.4f, t));
                Transform support = Support;
                Vector3 anchor = support.position, left = rig.left.foot.position, right = rig.right.foot.position;
                Tick(velocity * dt, yaw, dt, t < .7f);
                if (support == Support) drift = Mathf.Max(drift, Vector3.Distance(anchor, support.position));
                lowest = Mathf.Min(lowest, Mathf.Min(rig.left.foot.position.y, rig.right.foot.position.y) - origin.y - ankleHeight);
                if (t > 3f)
                    restMotion = Mathf.Max(restMotion, Vector3.Distance(left, rig.left.foot.position),
                        Vector3.Distance(right, rig.right.foot.position));
            }
            Assert.That(drift, Is.LessThan(.001f), "world-space drift during a continuous stance");
            Assert.That(lowest, Is.GreaterThan(-.001f), "lowest sole above the test floor");
            Assert.That(restMotion, Is.LessThan(.001f), "both paws settle at rest");
        }
    }
}
