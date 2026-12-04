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
        public void AStepTowardsAHeldDoorPushesItAndAStepBackPullsIt()
        {
            var toGrip = new Vector3(0, 1.2f, .9f);
            Assert.That(ArmRules.DoorIntent(Vector3.forward, toGrip), Is.EqualTo(1), "Walking towards the paw pushes.");
            Assert.That(ArmRules.DoorIntent(new Vector3(.5f, 0, .8f), toGrip), Is.EqualTo(1), "A slanted step still pushes.");
            Assert.That(ArmRules.DoorIntent(Vector3.back, toGrip), Is.EqualTo(-1), "Stepping back pulls.");
            Assert.That(ArmRules.DoorIntent(Vector3.right, toGrip), Is.Zero, "Walking along the leaf leaves it.");
            Assert.That(ArmRules.DoorIntent(Vector3.zero, toGrip), Is.Zero, "Standing still only holds it.");
            Assert.That(ArmRules.DoorIntent(Vector3.forward, Vector3.up), Is.Zero, "A grip right above the cat has no way to go.");
        }

        [Test]
        public void AShoveOpensAClosedDoorToItsSideAndClosesAnOpenOne()
        {
            Assert.That(FloorDoor.NextSwing(0, .3f), Is.EqualTo(1));
            Assert.That(FloorDoor.NextSwing(0, -.3f), Is.EqualTo(-1));
            Assert.That(FloorDoor.NextSwing(1, -.3f), Is.EqualTo(0), "A shove back closes the leaf.");
            Assert.That(FloorDoor.NextSwing(-1, .3f), Is.EqualTo(0));
            Assert.That(FloorDoor.NextSwing(1, .3f), Is.EqualTo(1), "A leaf open all the way stays open.");
            Assert.That(FloorDoor.NextSwing(-1, -.3f), Is.EqualTo(-1));
            Assert.That(FloorDoor.NextSwing(0, 0f), Is.EqualTo(0), "A shove along the leaf does not turn it.");
        }
    }
}
