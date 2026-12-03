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
                Assert.That(Vector3.Distance(ArmRules.Shoulder(frame, false, s), open), Is.EqualTo(s.length).Within(.001f));
            }
            finally { Object.DestroyImmediate(wall); }
        }
    }
}
