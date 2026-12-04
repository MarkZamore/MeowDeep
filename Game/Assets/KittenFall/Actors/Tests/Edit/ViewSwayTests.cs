using NUnit.Framework;
using UnityEngine;

namespace MeowDeep.Tests
{
    public sealed class ViewSwayTests
    {
        const float Frame = 1f / 60f;

        static ViewSway.Motion Walk(float speed, float yaw = 0f, bool grounded = true, bool crouched = false) => new ViewSway.Motion
        {
            velocity = Quaternion.Euler(0, yaw, 0) * Vector3.forward * speed + Vector3.down,
            yaw = yaw, grounded = grounded, crouched = crouched, steady = true
        };

        static float Roll(Quaternion tilt) => Mathf.DeltaAngle(0f, tilt.eulerAngles.z);

        // The largest bob over some seconds of the same motion, after the bob has faded in.
        static Vector3 Peak(ViewSway sway, ViewSway.Motion motion, float seconds, out float roll)
        {
            for (float t = 0; t < .6f; t += Frame) sway.Step(motion, Frame);
            var peak = Vector3.zero;
            roll = 0f;
            for (float t = 0; t < seconds; t += Frame)
            {
                sway.Step(motion, Frame);
                peak = Vector3.Max(peak, new Vector3(Mathf.Abs(sway.Offset.x), Mathf.Abs(sway.Offset.y), 0f));
                roll = Mathf.Max(roll, Mathf.Abs(Roll(sway.Tilt)));
            }
            return peak;
        }

        [Test]
        public void AStandingCatHasAStillViewAndTheNormalAngle()
        {
            var sway = new ViewSway();
            for (int i = 0; i < 120; i++) sway.Step(Walk(0f), Frame);
            Assert.That(sway.Offset, Is.EqualTo(Vector3.zero));
            Assert.That(sway.Tilt, Is.EqualTo(Quaternion.identity));
            Assert.That(sway.ItemOffset, Is.EqualTo(Vector3.zero));
            Assert.That(sway.FieldOfView, Is.EqualTo(ActorTuning.PlayerFieldOfView));
        }

        [Test]
        public void WalkingBobsGentlyAndRunningAMoreButStillSmall()
        {
            var walk = Peak(new ViewSway(), Walk(ActorTuning.WalkSpeed), 2f, out float walkRoll);
            Assert.That(walk.y, Is.GreaterThan(ActorTuning.BobHeight * .8f), "The head dips with the steps.");
            Assert.That(walk.x, Is.GreaterThan(ActorTuning.BobSideways * .8f), "The head sways from foot to foot.");
            Assert.That(walkRoll, Is.GreaterThan(.1f).And.LessThan(1f));
            var run = Peak(new ViewSway(), Walk(ActorTuning.SprintSpeed), 2f, out float runRoll);
            Assert.That(run.y, Is.GreaterThan(walk.y));
            Assert.That(run.y, Is.LessThan(.04f), "Even a run moves the head only a few centimetres.");
            Assert.That(runRoll, Is.LessThan(1.5f), "Even a run rolls the view only a little.");
            var creep = Peak(new ViewSway(), Walk(ActorTuning.WalkSpeed * ActorTuning.CrouchMultiplier, crouched: true), 2f, out _);
            Assert.That(creep.y, Is.LessThan(walk.y * .5f), "A crouching walk barely bobs.");
            var flight = Peak(new ViewSway(), Walk(ActorTuning.SprintSpeed, grounded: false), 1f, out _);
            Assert.That(flight.y, Is.LessThan(.001f), "Nothing bobs in the air.");
        }

        [Test]
        public void TheBobFadesOutWhenTheCatStops()
        {
            var sway = new ViewSway();
            Peak(sway, Walk(ActorTuning.WalkSpeed), .5f, out _);
            float largest = 0f;
            for (float t = 0; t < 1.5f; t += Frame)
            {
                sway.Step(Walk(0f), Frame);
                if (t > 1f) largest = Mathf.Max(largest, sway.Offset.magnitude, Mathf.Abs(Roll(sway.Tilt)));
            }
            Assert.That(largest, Is.LessThan(.001f));
        }

        [Test]
        public void RunningWidensTheViewWithinItsClamp()
        {
            var sway = new ViewSway();
            for (int i = 0; i < 120; i++) sway.Step(Walk(ActorTuning.WalkSpeed), Frame);
            Assert.That(sway.FieldOfView, Is.EqualTo(ActorTuning.PlayerFieldOfView).Within(.05f), "A walk keeps the normal angle.");
            sway.Step(Walk(ActorTuning.SprintSpeed), Frame);
            Assert.That(sway.FieldOfView - ActorTuning.PlayerFieldOfView, Is.LessThan(ActorTuning.SprintFieldOfView * .2f),
                "The view widens smoothly, not at once.");
            for (int i = 0; i < 120; i++) sway.Step(Walk(ActorTuning.SprintSpeed), Frame);
            Assert.That(sway.FieldOfView, Is.EqualTo(ActorTuning.PlayerFieldOfView + ActorTuning.SprintFieldOfView).Within(.05f));
            for (int i = 0; i < 120; i++) sway.Step(Walk(ActorTuning.SprintSpeed * 3f), Frame);
            Assert.That(sway.FieldOfView, Is.EqualTo(ActorTuning.PlayerFieldOfView + ActorTuning.SprintFieldOfView).Within(.05f),
                "Speed past a sprint, such as a blow, does not widen it further.");
            for (int i = 0; i < 180; i++) sway.Step(Walk(0f), Frame);
            Assert.That(sway.FieldOfView, Is.EqualTo(ActorTuning.PlayerFieldOfView));
        }

        [Test]
        public void TurningTheViewLeansAndTheHeldItemTrailsWithinLimits()
        {
            var sway = new ViewSway();
            float yaw = 0f;
            for (int i = 0; i < 60; i++)
            {
                yaw += 240f * Frame;
                sway.Step(Walk(0f, yaw), Frame);
            }
            float roll = Roll(sway.Tilt);
            Assert.That(roll, Is.LessThan(-.3f), "Turning right leans the view to the right.");
            Assert.That(roll, Is.GreaterThanOrEqualTo(-ActorTuning.MaxTurnLean - .001f));
            Assert.That(sway.ItemOffset.x, Is.LessThan(-.005f), "The item trails to the left of a right turn.");
            Assert.That(sway.ItemOffset.x, Is.GreaterThanOrEqualTo(-ActorTuning.MaxItemLag - .001f));

            for (int i = 0; i < 60; i++)
            {
                yaw += 3000f * Frame;
                sway.Step(Walk(0f, yaw), Frame);
            }
            Assert.That(Roll(sway.Tilt), Is.GreaterThanOrEqualTo(-ActorTuning.MaxTurnLean - .001f), "A flick leans no further.");
            Assert.That(Mathf.Abs(sway.ItemOffset.x), Is.LessThanOrEqualTo(ActorTuning.MaxItemLag + .001f));

            sway.Step(Walk(0f, yaw + 170f), Frame);
            Assert.That(Mathf.Abs(Roll(sway.Tilt)), Is.LessThanOrEqualTo(ActorTuning.MaxTurnLean + .001f), "A cut is not a turn.");
            for (int i = 0; i < 90; i++) sway.Step(Walk(0f, yaw + 170f), Frame);
            Assert.That(Mathf.Abs(Roll(sway.Tilt)), Is.LessThan(.01f), "The lean settles once the view stops.");
            Assert.That(sway.ItemOffset.magnitude, Is.LessThan(.001f));
        }

        [Test]
        public void ALandingDipsTheHeadBrieflyByTheFallSpeed()
        {
            float Dip(float fall)
            {
                var sway = new ViewSway();
                var air = new ViewSway.Motion { velocity = Vector3.down * fall, grounded = false, steady = true };
                for (int i = 0; i < 10; i++) sway.Step(air, Frame);
                float lowest = 0f;
                for (int i = 0; i < 60; i++)
                {
                    sway.Step(Walk(0f), Frame);
                    lowest = Mathf.Min(lowest, sway.Offset.y);
                }
                Assert.That(sway.Offset.y, Is.EqualTo(0f).Within(.002f), "The head comes back up.");
                return -lowest;
            }

            Assert.That(Dip(.8f), Is.Zero, "A step down a stair does not dip the head.");
            float hop = Dip(2.6f), drop = Dip(6f);
            Assert.That(hop, Is.GreaterThan(.003f));
            Assert.That(drop, Is.GreaterThan(hop));
            Assert.That(Dip(30f), Is.LessThanOrEqualTo(ActorTuning.MaxLandingDip + .001f));
        }

        static float Pitch(Quaternion tilt) => Mathf.DeltaAngle(0f, tilt.eulerAngles.x);

        [Test]
        public void ALeapTipsTheViewUpAndALandingTipsItDownAndAside()
        {
            var sway = new ViewSway();
            for (int i = 0; i < 10; i++) sway.Step(Walk(0f), Frame);
            var rise = new ViewSway.Motion { velocity = Vector3.up * ActorTuning.JumpSpeed(false), grounded = false, steady = true };
            float highest = 0f;
            for (int i = 0; i < 12; i++)
            {
                sway.Step(rise, Frame);
                highest = Mathf.Min(highest, Pitch(sway.Tilt));
            }
            Assert.That(-highest, Is.InRange(ActorTuning.JumpNod * .5f, ActorTuning.JumpNod + .01f), "A leap tips the view up a little.");
            var fall = new ViewSway.Motion { velocity = Vector3.down * 5f, grounded = false, steady = true };
            for (int i = 0; i < 30; i++) sway.Step(fall, Frame);
            float lowest = 0f, aside = 0f;
            for (int i = 0; i < 90; i++)
            {
                sway.Step(Walk(0f), Frame);
                lowest = Mathf.Max(lowest, Pitch(sway.Tilt));
                aside = Mathf.Max(aside, Mathf.Abs(Roll(sway.Tilt)));
            }
            Assert.That(lowest, Is.GreaterThan(.5f).And.LessThanOrEqualTo(ActorTuning.MaxLandingNod + .01f), "A landing tips the view down.");
            Assert.That(aside, Is.GreaterThan(.1f).And.LessThan(lowest), "and a little aside.");
            Assert.That(Pitch(sway.Tilt), Is.EqualTo(0f).Within(.02f), "The view levels out again.");
            Assert.That(Roll(sway.Tilt), Is.EqualTo(0f).Within(.02f));
        }

        [Test]
        public void AKnockedDownCatHasNoSway()
        {
            var sway = new ViewSway();
            Peak(sway, Walk(ActorTuning.SprintSpeed), .5f, out _);
            var down = Walk(ActorTuning.SprintSpeed);
            down.steady = false;
            for (int i = 0; i < 180; i++) sway.Step(down, Frame);
            Assert.That(sway.Offset.magnitude, Is.LessThan(.001f));
            Assert.That(sway.FieldOfView, Is.EqualTo(ActorTuning.PlayerFieldOfView));
        }
    }
}
