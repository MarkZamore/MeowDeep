using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace MeowDeep.Tests
{
    public sealed class CatGaitTests
    {
        GameObject frame, floor;
        ActorRagdollRig rig;
        CatGait gait;
        Animator animator;
        AnimationClip walk, run, crouchWalk;
        Quaternion sampledShoulder, sampledForearm, sampledChest;
        float sampledLift, sampledHipHeight;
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
            animator = cat.GetComponentInChildren<Animator>();
            var clips = animator.runtimeAnimatorController.animationClips;
            walk = clips.First(c => c.name == "Walk");
            run = clips.First(c => c.name == "Run");
            crouchWalk = clips.First(c => c.name == "CrouchWalk");
            Physics.SyncTransforms();
            Tick(Vector3.zero, 0, 1f / 60);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(frame);
            Object.DestroyImmediate(floor);
        }

        void Tick(Vector3 movement, float yaw, float dt, bool sprint = false, bool crouch = false)
        {
            frame.transform.position += movement;
            frame.transform.rotation = Quaternion.Euler(0, yaw, 0);
            gait.Advance(dt, crouch ? 1 : 0, sprint);
            var clip = crouch ? crouchWalk : sprint ? run : walk;
            clip.SampleAnimation(animator.gameObject, clip.length * gait.ClipPhase);
            sampledShoulder = rig.left.upperArm.localRotation;
            sampledForearm = rig.left.forearm.localRotation;
            sampledChest = rig.chest.localRotation;
            sampledLift = rig.left.foot.position.y - origin.y - ankleHeight;
            sampledHipHeight = rig.hips.position.y - origin.y;
            gait.ApplyContacts();
        }

        Transform Support => gait.SupportFoot;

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
        public void RestartAtTheEndOfSwingUsesOnlyTheNewDistance()
        {
            Tick(Vector3.forward * (CatGait.WalkStep * .5f - .003f), 0, 1f / 60);
            float paused = gait.ClipPhase;
            for (int i = 0; i < 60; i++) Tick(Vector3.zero, 0, 1f / 60);
            var left = rig.left.foot.position;
            var right = rig.right.foot.position;
            Tick(Vector3.forward * .002f, 0, 1f / 60);
            Assert.That(gait.ClipPhase, Is.EqualTo(paused + .002f / (2f * CatGait.WalkStep)).Within(.0001f));
            Assert.That(Vector3.Distance(left, rig.left.foot.position), Is.LessThan(.015f));
            Assert.That(Vector3.Distance(right, rig.right.foot.position), Is.LessThan(.015f));
        }

        [Test]
        public void BacktrackingReadsTheAuthoredCycleInReverse()
        {
            Tick(Vector3.forward * .04f, 0, 1f / 60);
            float before = gait.ClipPhase;
            Tick(Vector3.forward * .023f, 0, 1f / 60);
            Tick(Vector3.back * .023f, 0, 1f / 60);
            Assert.That(gait.ClipPhase, Is.EqualTo(before).Within(.0001f));
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        public void ContactCorrectionKeepsTheOriginalClipPoseAndSwingHeight(bool sprint, bool crouch)
        {
            float highest = 0, heightError = 0;
            for (int i = 0; i < 160; i++)
            {
                Tick(Vector3.forward * .012f, 0, 1f / 60, sprint, crouch);
                Assert.AreEqual(sampledShoulder, rig.left.upperArm.localRotation);
                Assert.AreEqual(sampledForearm, rig.left.forearm.localRotation);
                Assert.AreEqual(sampledChest, rig.chest.localRotation);
                if (gait.ClipPhase < .68f || gait.ClipPhase > .82f) continue;
                highest = Mathf.Max(highest, sampledLift);
                float lift = rig.left.foot.position.y - origin.y - ankleHeight;
                heightError = Mathf.Max(heightError, Mathf.Abs(lift - sampledLift));
            }
            Assert.That(highest, Is.GreaterThan(.015f), "The locomotion clip lifts the paw.");
            Assert.That(heightError, Is.LessThan(.001f), "Height of the airborne paw at mid-swing");
            float stopped = gait.ClipPhase;
            for (int i = 0; i < 60; i++) Tick(Vector3.zero, 0, 1f / 60, sprint, crouch);
            Assert.AreEqual(stopped, gait.ClipPhase, "Settling at rest must not advance the clip.");
        }

        [TestCase(false, false, .60f)]
        [TestCase(true, false, .88f)]
        [TestCase(false, true, .40f)]
        public void FeetArmsAndTailShareOneLongerCycle(bool sprint, bool crouch, float step)
        {
            var tail = rig.hips.GetComponentsInChildren<Transform>().First(t => t.name == "Tail.04");
            var clip = crouch ? crouchWalk : sprint ? run : walk;
            float phase = gait.ClipPhase;
            float maxTailAngle = 0, maxShoulderAngle = 0, maxShoulderAccent = 0, maxTailAccent = 0;
            var tailRoot = rig.hips.GetComponentsInChildren<Transform>().First(t => t.name == "Tail.01");
            Quaternion initialTail = tail.localRotation, initialShoulder = rig.left.upperArm.localRotation;
            int footfalls = 0;
            Transform lastSupport = Support;
            for (int i = 0; i < 64; i++)
            {
                Tick(Vector3.forward * (2 * step / 64), 0, 1f / 60, sprint, crouch);
                if (Support && Support != lastSupport) { footfalls++; lastSupport = Support; }
                float expected = Mathf.Repeat(phase + (i + 1) / 64f, 1f);
                Assert.Less(Mathf.Abs(Mathf.DeltaAngle(expected * 360, gait.ClipPhase * 360)), .02f);
                var shoulderPose = rig.left.upperArm.localRotation;
                var tailPose = tail.localRotation;
                clip.SampleAnimation(animator.gameObject, clip.length * expected);
                Assert.Less(Quaternion.Angle(shoulderPose, rig.left.upperArm.localRotation), .08f);
                Assert.Less(Quaternion.Angle(tailPose, tail.localRotation), .08f);
                var tailBase = tailRoot.localRotation;
                gait.WidenSwing(true);
                maxShoulderAccent = Mathf.Max(maxShoulderAccent, Quaternion.Angle(shoulderPose, rig.left.upperArm.localRotation));
                maxTailAccent = Mathf.Max(maxTailAccent, Quaternion.Angle(tailBase, tailRoot.localRotation));
                if (i == 0) { initialTail = tailPose; initialShoulder = shoulderPose; }
                maxShoulderAngle = Mathf.Max(maxShoulderAngle, Quaternion.Angle(initialShoulder, shoulderPose));
                maxTailAngle = Mathf.Max(maxTailAngle, Quaternion.Angle(initialTail, tailPose));
            }
            Assert.AreEqual(2, footfalls);
            Assert.Greater(maxShoulderAngle, 3f);
            Assert.Greater(maxTailAngle, 1f);
            Assert.That(maxShoulderAccent, Is.InRange(1f, 13.1f));
            Assert.That(maxTailAccent, Is.InRange(.5f, 7.2f));
        }

        [Test]
        public void BootSolesClearTheFloorInAllThreeGaits()
        {
            var skins = rig.GetComponentsInChildren<SkinnedMeshRenderer>();
            var samples = new System.Collections.Generic.List<(SkinnedMeshRenderer skin, int[] vertices)>();
            foreach (var skin in skins)
            {
                var bones = skin.bones;
                var weights = skin.sharedMesh.boneWeights;
                var indices = Enumerable.Range(0, weights.Length).Where(i =>
                    weights[i].weight0 > .5f && (bones[weights[i].boneIndex0] == rig.left.foot ||
                    bones[weights[i].boneIndex0] == rig.right.foot)).ToArray();
                if (indices.Length != 0) samples.Add((skin, indices));
            }
            Assert.IsNotEmpty(samples);
            var mesh = new Mesh();
            try
            {
                float lowest = 1f;
                for (int i = 0; i < 125; i++)
                {
                    Tick(Vector3.forward * .051f, 0, 1f / 60f, i >= 45 && i < 85, i >= 85);
                    foreach (var (skin, vertices) in samples)
                    {
                        skin.BakeMesh(mesh);
                        var points = mesh.vertices;
                        foreach (int v in vertices)
                            lowest = Mathf.Min(lowest, skin.transform.TransformPoint(points[v]).y - origin.y);
                    }
                }
                Assert.That(lowest, Is.GreaterThan(-.001f), "lowest boot vertex relative to the floor");
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void WalkingRetainsTheAuthoredUprightHeight()
        {
            float authored = 0f, actual = 0f;
            for (int i = 0; i < 120; i++)
            {
                Tick(Vector3.forward * (ActorTuning.WalkSpeed / 60f), 0f, 1f / 60f);
                if (i < 60) continue;
                actual += rig.hips.position.y - origin.y;
                authored += sampledHipHeight;
            }
            Assert.That(actual / 60f, Is.EqualTo(authored / 60f).Within(.015f),
                "The long step should keep the height of the walking clip.");
        }

        [Test]
        public void LeavingAWalkingStrideRestoresTheRigOffsets()
        {
            var shin = rig.left.shin.localPosition;
            var ankle = rig.left.foot.localPosition;
            for (int i = 0; i < 100; i++)
            {
                Tick(Vector3.forward * (ActorTuning.WalkSpeed / 60f), 0f, 1f / 60f);
                if (Vector3.Distance(shin, rig.left.shin.localPosition) > .005f) break;
            }
            Assert.Greater(Vector3.Distance(shin, rig.left.shin.localPosition), .005f);
            gait.Reset();
            Assert.Less(Vector3.Distance(shin, rig.left.shin.localPosition), .0001f);
            Assert.Less(Vector3.Distance(ankle, rig.left.foot.localPosition), .0001f);
        }

        [TestCase(false, false, ActorTuning.WalkSpeed)]
        [TestCase(true, false, ActorTuning.SprintSpeed)]
        [TestCase(false, true, ActorTuning.WalkSpeed * ActorTuning.CrouchMultiplier)]
        public void TorsoMovesSmoothlyAcrossSuccessiveFootfalls(bool sprint, bool crouch, float speed)
        {
            const float dt = 1f / 60f;
            Vector3 previous = rig.hips.position, lastDelta = Vector3.zero;
            float heightChange = 0f, horizontalChange = 0f;
            bool flight = false;
            for (int i = 0; i < 100; i++)
            {
                Tick(Vector3.forward * (speed * dt), 0, dt, sprint, crouch);
                Vector3 delta = rig.hips.position - previous;
                if (i > 30)
                {
                    heightChange = Mathf.Max(heightChange, Mathf.Abs(delta.y));
                    float change = ActorTuning.Horizontal(delta - lastDelta).magnitude;
                    horizontalChange = Mathf.Max(horizontalChange, change);
                    flight |= !Support;
                }
                previous = rig.hips.position;
                lastDelta = delta;
            }
            Assert.AreEqual(sprint, flight);
            Assert.Less(heightChange, .004f, "vertical pelvis movement per frame at 60 Hz");
            Assert.Less(horizontalChange, .006f, "change in horizontal pelvis displacement across adjacent frames");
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
                Vector3 anchor = support ? support.position : Vector3.zero, left = rig.left.foot.position, right = rig.right.foot.position;
                Tick(velocity * dt, yaw, dt, t < .7f);
                if (support && support == Support) drift = Mathf.Max(drift, Vector3.Distance(anchor, support.position));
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
