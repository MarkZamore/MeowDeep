using NUnit.Framework;
using UnityEngine;

namespace MeowDeep.Tests
{
    public sealed class ArmRulesTests
    {
        const float Gravity = 9.81f;
        static readonly Vector3 Field = new Vector3(-600, 80, 600);

        [Test]
        public void PawStretchesInExtendTimeAndFoldsBackFaster()
        {
            var s = ArmSettings.Default;
            float extend = 0;
            for (int i = 0; i < 4; i++) extend = ArmRules.Extend(extend, true, s, .02f);
            Assert.That(extend, Is.EqualTo(.08f / s.extendTime).Within(.0001f));
            for (int i = 0; i < 10; i++) extend = ArmRules.Extend(extend, true, s, .02f);
            Assert.That(extend, Is.EqualTo(1f));
            int steps = 0;
            while (extend > 0) { extend = ArmRules.Extend(extend, false, s, .02f); steps++; }
            Assert.That(steps * .02f, Is.LessThanOrEqualTo(s.retractTime + .0201f));
        }

        [Test]
        public void OnePawHoldsALightCrateButNoPawPairLiftsAHeavyOne()
        {
            var s = ArmSettings.Default;
            var still = Vector3.zero;
            var light = ArmRules.Pull(Vector3.zero, Vector3.zero, still, 6f, 1, Gravity, s);
            Assert.That(light.y, Is.EqualTo(6f * Gravity).Within(.01f), "A light crate hangs still under one paw.");
            var heavy = ArmRules.Pull(Vector3.zero, Vector3.up * .5f, still, 40f, 1, Gravity, s);
            Assert.That(heavy.magnitude, Is.EqualTo(s.strength).Within(.01f));
            Assert.That(heavy.y, Is.LessThan(40f * Gravity), "One paw cannot lift the heavy crate.");
            var pair = ArmRules.Pull(Vector3.zero, Vector3.up * .5f, still, 40f, 2, Gravity, s);
            Assert.That(2 * pair.y, Is.LessThan(40f * Gravity), "Even two paws cannot lift the heavy crate.");
            var team = ArmRules.Pull(Vector3.zero, Vector3.up * .5f, still, 40f, 3, Gravity, s);
            Assert.That(3 * team.y, Is.GreaterThan(40f * Gravity), "Three paws of two cats lift it together.");
        }

        [Test]
        public void HeavyCrateGetsTheWholeStrengthAsHorizontalDrag()
        {
            var s = ArmSettings.Default;
            var drag = ArmRules.Pull(Vector3.zero, Vector3.forward * 1f, Vector3.zero, 40f, 1, Gravity, s);
            Assert.That(drag.z, Is.EqualTo(s.strength).Within(.01f));
            Assert.That(drag.y, Is.EqualTo(0f).Within(.01f));
        }

        [Test]
        public void GripBreaksOnlyPastTheStretchLimitAndLoadsStayWithinReach()
        {
            var s = ArmSettings.Default;
            float limit = s.length * s.stretchLimit;
            Assert.False(ArmRules.Overstretched(Vector3.zero, Vector3.forward * (limit - .01f), s));
            Assert.True(ArmRules.Overstretched(Vector3.zero, Vector3.forward * (limit + .01f), s));
            Assert.That(ArmRules.Hold(.1f, s), Is.EqualTo(s.minHold));
            Assert.That(ArmRules.Hold(5f, s), Is.EqualTo(s.length));
        }

        [Test]
        public void ShouldersSitBesideTheEyesAndTurnWithTheBody()
        {
            var s = ArmSettings.Default;
            var frame = new ArmFrame(Vector3.zero, 90f, 40f, "cat");
            var left = ArmRules.Shoulder(frame, true, s);
            var right = ArmRules.Shoulder(frame, false, s);
            Assert.That(left.z, Is.EqualTo(s.shoulder.x).Within(.0001f), "Facing +X, the left shoulder points to +Z.");
            Assert.That(right.z, Is.EqualTo(-s.shoulder.x).Within(.0001f));
            Assert.That(left.y, Is.EqualTo(s.shoulder.y).Within(.0001f), "Pitch does not move the shoulders.");
        }

        [Test]
        public void GripKindDependsOnWhatThePawTouches()
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var crate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var pinned = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var sensor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var partner = new GameObject("Partner");
            try
            {
                crate.AddComponent<Rigidbody>();
                pinned.AddComponent<Rigidbody>().isKinematic = true;
                sensor.GetComponent<Collider>().isTrigger = true;
                partner.AddComponent<ActorView>();
                var capsule = partner.GetComponent<CharacterController>();
                Assert.That(ArmRules.Classify(wall.GetComponent<Collider>(), "cat"), Is.EqualTo(ArmGrip.Surface));
                Assert.That(ArmRules.Classify(crate.GetComponent<Collider>(), "cat"), Is.EqualTo(ArmGrip.Prop));
                Assert.That(ArmRules.Classify(pinned.GetComponent<Collider>(), "cat"), Is.EqualTo(ArmGrip.Surface));
                Assert.That(ArmRules.Classify(sensor.GetComponent<Collider>(), "cat"), Is.EqualTo(ArmGrip.None));
                Assert.That(ArmRules.Classify(capsule, "cat"), Is.EqualTo(ArmGrip.Crew));
                // An unbound view has no id: classified as one's own body, it is never gripped.
                Assert.That(ArmRules.Classify(capsule, null), Is.EqualTo(ArmGrip.None));
            }
            finally
            {
                Object.DestroyImmediate(wall);
                Object.DestroyImmediate(crate);
                Object.DestroyImmediate(pinned);
                Object.DestroyImmediate(sensor);
                Object.DestroyImmediate(partner);
            }
        }

        [Test]
        public void OpenPawStopsOnTheWallUnderTheCrosshairOnlyOnceItReachesIt()
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                var s = ArmSettings.Default;
                wall.transform.position = Field + new Vector3(0, 0, .9f);
                wall.transform.localScale = new Vector3(3, 3, .1f);
                Physics.SyncTransforms();
                var frame = new ArmFrame(Field, 0, 0, "cat");
                Assert.False(ArmRules.Probe(frame, false, s, .3f, out var shortHand, out _));
                Assert.That(shortHand.z - Field.z, Is.LessThan(.85f));
                Assert.True(ArmRules.Probe(frame, false, s, 1f, out var hand, out var contact));
                Assert.That(contact.collider.gameObject, Is.SameAs(wall));
                Assert.That(hand.z - Field.z, Is.EqualTo(.85f - s.handRadius).Within(.02f), "The paw rests on the wall face.");
                wall.SetActive(false);
                Physics.SyncTransforms();
                Assert.False(ArmRules.Probe(frame, false, s, 1f, out var open, out _));
                // The open paw stops at its side of the crosshair, at most one arm length from the shoulder.
                Assert.That(Vector3.Distance(ArmRules.Shoulder(frame, false, s), open), Is.InRange(s.length - .03f, s.length + .001f));
            }
            finally { Object.DestroyImmediate(wall); }
        }

        [Test]
        public void EachPawAimsToItsOwnSideOfTheCrosshairSoThePawsNeverCross()
        {
            var s = ArmSettings.Default;
            foreach (float yaw in new[] { 0f, 90f, 215f })
            {
                var frame = new ArmFrame(Field, yaw, 10f, "cat");
                var right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
                Assert.False(ArmRules.Probe(frame, true, s, 1f, out var left, out _));
                Assert.False(ArmRules.Probe(frame, false, s, 1f, out var other, out _));
                Assert.That(Vector3.Dot(other - left, right), Is.GreaterThan(2f * s.spread - .02f),
                    "The stretched paws stay apart on their own sides.");
                Assert.That(Vector3.Dot(left - Field, right), Is.LessThan(0f));
                Assert.That(Vector3.Dot(other - Field, right), Is.GreaterThan(0f));
            }
        }

        [Test]
        public void HeldLoadTurnsBackToItsHoldPoseAndStopsSwingingWithinThePawStrength()
        {
            var s = ArmSettings.Default;
            var inertia = Vector3.one;
            var still = Quaternion.identity;
            var swing = ArmRules.Steady(still, still, new Vector3(.5f, 0, 0), Vector3.zero, still, inertia, 2, s);
            Assert.That(swing.x, Is.EqualTo(-.5f * s.steady).Within(.001f), "A swinging load is braked.");
            var turning = ArmRules.Steady(still, still, Vector3.up, Vector3.up, still, inertia, 1, s);
            Assert.That(turning.magnitude, Is.LessThan(.001f), "A load turning with the body is left alone.");
            var tipped = ArmRules.Steady(Quaternion.Euler(-10f, 0, 0), still, Vector3.zero, Vector3.zero, still, inertia, 2, s);
            Assert.That(tipped.x, Is.GreaterThan(0f), "A tipped load is turned back to its hold pose.");
            Assert.That(Mathf.Abs(tipped.y) + Mathf.Abs(tipped.z), Is.LessThan(.001f));
            var wild = ArmRules.Steady(still, still, new Vector3(0, 0, 100f), Vector3.zero, still, Vector3.one * 50f, 1, s);
            Assert.That(wild.magnitude, Is.EqualTo(s.strength * .15f).Within(.01f), "The torque is limited by paw strength.");
        }

        [Test]
        public void BothPawsTurnABeamByItsInertiaButOnePawOnlyByItsStrength()
        {
            var s = ArmSettings.Default;
            var still = Quaternion.identity;
            var tipped = Quaternion.Euler(-30f, 0, 0);
            var plank = new Vector3(40f, 40f, .8f);
            var crate = ArmRules.Steady(tipped, still, Vector3.zero, Vector3.zero, still, plank, 2, s);
            var dragged = ArmRules.Steady(tipped, still, Vector3.zero, Vector3.zero, still, plank, 1, s, true);
            var carried = ArmRules.Steady(tipped, still, Vector3.zero, Vector3.zero, still, plank, 2, s, true);
            Assert.That(crate.magnitude, Is.EqualTo(s.strength * .3f).Within(.01f), "A crate's turn is limited by both paws.");
            Assert.That(dragged.magnitude, Is.EqualTo(s.strength * .15f).Within(.01f), "One paw on a plank only drags it.");
            Assert.That(carried.magnitude, Is.GreaterThan(crate.magnitude * 3f), "Both paws keep a long plank level.");
            Assert.That(carried.magnitude, Is.LessThanOrEqualTo(ArmRules.BeamTurn * 40f + .01f));
            Assert.That(carried.x, Is.GreaterThan(0f), "The plank is turned back to its hold pose.");
            Assert.IsTrue(ArmRules.Carries(true, 2));
            Assert.IsFalse(ArmRules.Carries(true, 1));
            Assert.IsFalse(ArmRules.Carries(false, 2));
        }

        [Test]
        public void AHeldFaceStaysOnTheSideOfItsShoulder()
        {
            var shoulder = new Vector3(0, .8f, 0);
            var front = new Vector3(0, 1.2f, .8f);
            Assert.That(ArmRules.FaceTowards(front, Vector3.back, shoulder, .25f), Is.EqualTo(front),
                "A front face in front of the shoulder needs no change.");
            var top = new Vector3(0, 1.3f, .8f);
            var lowered = ArmRules.FaceTowards(top, Vector3.up, shoulder, .25f);
            Assert.That(lowered.y, Is.LessThan(shoulder.y), "A load held by its top face stays below the shoulder.");
            Assert.That(lowered.x, Is.EqualTo(0f));
            Assert.That(lowered.z, Is.EqualTo(top.z));
        }

        [Test]
        public void GripTethersTheCatWithinOneArmLength()
        {
            const float limit = 1.1f;
            var shoulder = new Vector3(.17f, 1.2f, 0f);
            var anchor = new Vector3(0, .4f, .5f);
            var before = Vector3.zero;
            var away = new Vector3(0, 0, -2f);
            var held = ArmRules.Tether(before, away, shoulder, anchor, limit);
            Assert.That((anchor - held - shoulder).magnitude, Is.EqualTo(limit).Within(.01f), "Walking away stops at the arm length.");
            Assert.That(held.z, Is.LessThan(0f).And.GreaterThan(-1f));
            var closer = new Vector3(.3f, 0, .2f);
            Assert.That(ArmRules.Tether(before, closer, shoulder, anchor, limit), Is.EqualTo(closer), "Moving inside the reach is free.");
            var fall = new Vector3(0, -.5f, -2f);
            Assert.That(ArmRules.Tether(before, fall, shoulder, anchor, limit).y, Is.EqualTo(-.5f), "Falling is not held back.");
            // A grip that already moved beyond the limit does not pull the cat, it only stops it moving further.
            var far = new Vector3(0, .4f, 3f);
            var stay = ArmRules.Tether(before, away, shoulder, far, limit);
            Assert.That(stay.z, Is.EqualTo(0f).Within(.01f));
        }

        [Test]
        public void TheMouseStrokeTravelsAsAWrappedTotal()
        {
            Assert.That(DoorRules.AddDrag(3590f, 20f), Is.EqualTo(10f).Within(.001f));
            Assert.That(DoorRules.AddDrag(5f, -10f), Is.EqualTo(3595f).Within(.001f));
            Assert.That(DoorRules.DragDelta(10f, 3590f), Is.EqualTo(20f).Within(.001f), "A stroke across the wrap is still short.");
            Assert.That(DoorRules.DragDelta(3590f, 10f), Is.EqualTo(-20f).Within(.001f));
            Assert.That(DoorRules.DragDelta(250f, 250f), Is.Zero, "A repeated input does not turn the leaf again.");
        }

        // A door like the floors' doors seen from above: the hinge at the origin, the shut leaf along +x, turning a
        // quarter round the up axis. A positive angle swings it to -z.
        static readonly Vector3 Hinge = Vector3.zero;

        static DoorRules.Leaf TestLeaf()
        {
            var corners = new Vector3[8];
            int i = 0;
            for (int x = 0; x < 2; x++)
                for (int y = 0; y < 2; y++)
                    for (int z = 0; z < 2; z++)
                        corners[i++] = new Vector3(x == 0 ? .05f : .95f, y * 2f, z == 0 ? -.03f : .03f);
            return DoorRules.Measure(corners, Hinge, Vector3.up, 90f);
        }

        [Test]
        public void MeasureFindsTheLeafAlongItsFreeEdge()
        {
            var leaf = TestLeaf();
            Assert.That(Vector3.Distance(leaf.along, Vector3.right), Is.LessThan(.001f));
            Assert.That(Vector3.Distance(leaf.across, Vector3.back), Is.LessThan(.001f), "A positive angle opens the leaf to -z.");
            Assert.That(leaf.near, Is.EqualTo(.05f).Within(.001f));
            Assert.That(leaf.far, Is.EqualTo(.95f).Within(.001f));
            Assert.That(leaf.half, Is.EqualTo(.03f).Within(.001f));
            var turn = DoorRules.Turn(leaf, new Vector3(.8f, 1f, 0f));
            Assert.That(Vector3.Distance(turn, Vector3.back * (.8f * 90f * Mathf.Deg2Rad)), Is.LessThan(.001f));
        }

        [Test]
        public void BodyPushRequiresForwardEffortAndIsWeakerThanAnEnemyShove()
        {
            Assert.Zero(DoorRules.BodyPushSpeed(Vector3.right * ActorTuning.WalkSpeed, Vector3.back));
            Assert.Zero(DoorRules.BodyPushSpeed(Vector3.forward * .5f, Vector3.back));
            Assert.Zero(DoorRules.BodyPushSpeed(Vector3.back * ActorTuning.WalkSpeed, Vector3.back));
            Assert.That(DoorRules.BodyPushSpeed(Vector3.forward * 1.5f, Vector3.back), Is.GreaterThan(0f));
            float sprint = DoorRules.BodyPushSpeed(Vector3.forward * ActorTuning.SprintSpeed, Vector3.back);
            Assert.That(sprint, Is.EqualTo(ActorTuning.DoorBodySpeed).And.LessThan(ActorTuning.EnemyDoorSpeed));
        }

        [Test]
        public void AMouseStrokeForwardPushesTheLeafAwayAndAFasterStrokeSwingsItFaster()
        {
            var leaf = TestLeaf();
            var grip = new Vector3(.8f, 1f, 0f);
            var eye = new Vector3(.5f, 1.2f, .8f);
            var turn = DoorRules.Turn(leaf, grip - Hinge);
            float push = DoorRules.PawSpin(grip - eye, turn, 1f, .02f, 90f);
            Assert.That(push, Is.GreaterThan(0f));
            // A small step of that spin moves the gripped point away from the cat.
            var moved = Quaternion.AngleAxis(push * .02f * 90f, Vector3.up) * (grip - Hinge) + Hinge;
            Assert.That(ActorTuning.Horizontal(moved - eye).magnitude, Is.GreaterThan(ActorTuning.Horizontal(grip - eye).magnitude),
                "A stroke forward pushes the leaf away from the cat.");
            Assert.That(DoorRules.PawSpin(grip - eye, turn, -1f, .02f, 90f), Is.EqualTo(-push).Within(1e-5f), "A stroke back pulls it.");
            Assert.That(DoorRules.PawSpin(grip - eye, turn, 2f, .02f, 90f), Is.EqualTo(push * 2f).Within(1e-4f), "A faster stroke swings it faster.");
            float limit = ActorTuning.DoorPawSpeed / 90f;
            Assert.That(DoorRules.PawSpin(grip - eye, turn, 500f, .02f, 90f), Is.EqualTo(limit).Within(1e-4f), "A paw has a top speed.");
            Assert.That(DoorRules.PawSpin(grip - Hinge, turn, 3f, .02f, 90f), Is.Zero.Within(1e-4f), "A stroke along the leaf does not turn it.");
            Assert.That(DoorRules.PawSpin(grip - eye, turn, 3f, 0f, 90f), Is.Zero);
        }

        [Test]
        public void AFreeLeafKeepsItsMomentumSlowsDownBouncesAndLatches()
        {
            float spin = 5f;
            Assert.That(DoorRules.Advance(.95f, ref spin, .02f), Is.EqualTo(1f));
            Assert.That(spin, Is.EqualTo(-5f * ActorTuning.DoorBounce).Within(1e-5f), "The leaf bounces off its stop.");
            spin = -5f;
            Assert.That(DoorRules.Advance(-.95f, ref spin, .02f), Is.EqualTo(-1f));
            Assert.That(spin, Is.GreaterThan(0f));
            spin = 1f;
            Assert.That(DoorRules.Advance(.2f, ref spin, .1f), Is.EqualTo(.3f).Within(1e-5f));
            float coasting = DoorRules.Coast(1f, .1f, 90f);
            Assert.That(coasting, Is.LessThan(1f).And.GreaterThan(.5f), "A free leaf keeps most of its spin for a moment.");
            Assert.That(DoorRules.Coast(.1f, 1f, 90f), Is.Zero, "The hinge stops a slow leaf.");
            Assert.That(DoorRules.Steer(0f, 2f, 1, .01f, 90f), Is.EqualTo(ActorTuning.DoorPawAcceleration / 90f * .01f).Within(1e-5f));
            Assert.That(DoorRules.Steer(0f, 2f, 2, .01f, 90f), Is.EqualTo(ActorTuning.DoorPawAcceleration / 90f * .02f).Within(1e-5f),
                "Two paws speed the leaf up twice as fast.");
            Assert.True(DoorRules.Latches(.02f, .1f, 90f), "A slow leaf near the frame latches.");
            Assert.False(DoorRules.Latches(.1f, 0f, 90f), "A leaf open wider does not.");
            Assert.False(DoorRules.Latches(.02f, 1f, 90f), "A fast leaf swings past the latch.");
        }

        [Test]
        public void AnEnemyShovesTheLeafTheWayItWalks()
        {
            var arm = new Vector3(.8f, 0f, 0f);
            Assert.That(DoorRules.ShoveSide(arm, Vector3.back, Vector3.up), Is.EqualTo(1), "Walking to -z turns the leaf to -z.");
            Assert.That(DoorRules.ShoveSide(arm, Vector3.forward, Vector3.up), Is.EqualTo(-1));
            Assert.That(DoorRules.ShoveSide(arm, new Vector3(.3f, 0f, -1f), Vector3.up), Is.EqualTo(1), "A slanted stride still shoves.");
            Assert.That(DoorRules.ShoveSide(arm, Vector3.right, Vector3.up), Is.Zero, "Walking along the leaf does not turn it.");
            Assert.That(DoorRules.ShoveSide(Vector3.zero, Vector3.back, Vector3.up), Is.Zero, "A shove at the hinge does not turn it.");
        }

        [Test]
        public void AShoveAtTheHingeOrAlongTheLeafTurnsItAwayFromTheEnemy()
        {
            var leaf = TestLeaf();
            Assert.That(DoorRules.AwaySide(leaf, Hinge, new Vector3(.5f, 0f, .6f), 0f), Is.EqualTo(1),
                "An enemy on +z swings the shut leaf to -z.");
            Assert.That(DoorRules.AwaySide(leaf, Hinge, new Vector3(.5f, 0f, -.6f), 0f), Is.EqualTo(-1));
            // The leaf open a quarter runs along -z and opens further to -x; an enemy on its -x face swings it back.
            Assert.That(DoorRules.AwaySide(leaf, Hinge, new Vector3(-.4f, 0f, -.5f), 1f), Is.EqualTo(-1));
            var enemy = new Vector3(.5f, 0f, .6f);
            int side = DoorRules.AwaySide(leaf, Hinge, enemy, 0f);
            Assert.False(DoorRules.Strikes(leaf, Hinge, enemy, ActorTuning.EnemyRadius, 0f, side * .3f),
                "The way away never turns the leaf into the enemy.");
        }

        [Test]
        public void TheLeafStopsAtABodyButMayLeaveIt()
        {
            var leaf = TestLeaf();
            var cat = new Vector3(.5f, 0f, .3f);
            const float radius = .25f;
            Assert.That(DoorRules.Depth(leaf, Hinge, cat, radius, 0f), Is.LessThan(0f), "The shut leaf is clear of the cat.");
            Assert.That(DoorRules.Depth(leaf, Hinge, cat, radius, -.2f), Is.GreaterThan(0f));
            Assert.True(DoorRules.Strikes(leaf, Hinge, cat, radius, 0f, -.2f), "The leaf may not swing into the cat.");
            Assert.False(DoorRules.Strikes(leaf, Hinge, cat, radius, -.2f, 0f), "It may swing out of the cat.");
            Assert.False(DoorRules.Strikes(leaf, Hinge, cat, radius, 0f, .3f), "It may swing away from the cat.");
            // A fast step that would jump over a thin body still meets it in the middle.
            var thin = new Vector3(.6f, 0f, .6f);
            Assert.True(DoorRules.Strikes(leaf, Hinge, thin, .08f, 0f, -1f));
        }
    }
}
