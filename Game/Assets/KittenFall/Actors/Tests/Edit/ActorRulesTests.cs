using NUnit.Framework;
using UnityEngine;

namespace MeowDeep.Tests
{
    public sealed class ActorRulesTests
    {
        [TestCase(false, 1, 1.40f, 360f, .55f)]
        [TestCase(false, 1, 1.41f, 106f, .9f)]
        [TestCase(true, 1, 1.12f, 360f, 1f)]
        [TestCase(true, 1, 1.13f, 42.4f, 5f)]
        [TestCase(true, 2, 2.5f, 42.4f, 5f)]
        [TestCase(true, 3, 2.5f, 84.8f, 2f)]
        public void VisionUsesPoseVisibleSamplesAndNearRadius(bool low, int visible, float range,
            float aperture, float delay)
        {
            var field = ActorTuning.Field(low, visible, range);
            Assert.That(field.angle, Is.EqualTo(aperture));
            Assert.That(field.recognition, Is.EqualTo(delay));
        }

        [Test]
        public void AttentionDecaysOnLostSightAndDropsToZeroUnderTable()
        {
            float noticed = ActorTuning.Attention(0, true, .9f, false, .45f);
            Assert.That(noticed, Is.EqualTo(.5f).Within(.0001f));
            Assert.That(ActorTuning.Attention(noticed, false, 1f, false, .2f),
                Is.EqualTo(.23f).Within(.0001f));
            Assert.Zero(ActorTuning.Attention(1, true, .55f, true, .01f));
        }

        [Test]
        public void DiagonalInputRotatesWithTheHeadWithoutIncreasingSpeed()
        {
            var wish = ActorTuning.Wish(Vector2.one, 90f);
            Assert.That(wish.magnitude, Is.EqualTo(1).Within(.0001f));
            Assert.That(wish.x, Is.GreaterThan(0));
            Assert.That(wish.z, Is.LessThan(0));
            Assert.That(ActorTuning.Wish(new Vector2(.4f, 0), 0).x, Is.EqualTo(.4f));
        }

        [Test]
        public void ExhaustionRequiresReleaseEvenAfterSomeRecovery()
        {
            float reserve = .1f;
            bool locked = false;
            Assert.True(ActorTuning.Sprint(true, true, false, .1f, ref reserve, ref locked));
            Assert.True(locked);
            Assert.False(ActorTuning.Sprint(true, true, false, 1f, ref reserve, ref locked));
            Assert.That(reserve, Is.EqualTo(.45f));
            ActorTuning.Sprint(false, true, false, .02f, ref reserve, ref locked);
            Assert.True(ActorTuning.Sprint(true, true, false, .02f, ref reserve, ref locked));
        }

        [TestCase(.95f, .95f, true, true, true, true)]
        [TestCase(.96f, .1f, true, true, true, false)]
        [TestCase(.25f, .96f, true, true, true, false)]
        [TestCase(.25f, 0f, false, true, true, false)]
        [TestCase(.25f, 0f, true, false, true, false)]
        [TestCase(.25f, 0f, true, true, false, false)]
        public void BoostRequiresALivingNearbyGroundedCroucher(float x, float y, bool alive,
            bool low, bool grounded, bool expected)
        {
            Assert.That(ActorTuning.BoostPossible(Vector3.zero, new Vector3(x, y, 0), alive, low, grounded),
                Is.EqualTo(expected));
        }

        [Test]
        public void JumpImpulseMatchesNormalAndAssistedApex()
        {
            float g = ActorTuning.Gravity;
            Assert.That(Mathf.Pow(ActorTuning.JumpSpeed(false), 2) / (2*g), Is.EqualTo(ActorTuning.JumpHeight).Within(.001f));
            Assert.That(ActorTuning.JumpHeight, Is.GreaterThan(.34f), "The jump is higher than the old .34 m.");
            Assert.That(Mathf.Pow(ActorTuning.JumpSpeed(true), 2) / (2*g), Is.EqualTo(1.9f).Within(.001f));
        }

        [Test]
        public void WalkAndSprintAreSlowerWhileCrouchingKeepsItsPace()
        {
            Assert.That(ActorTuning.WalkSpeed, Is.LessThan(3.7f));
            float sprint = ActorTuning.WalkSpeed * ActorTuning.SprintMultiplier;
            Assert.That(sprint, Is.LessThan(3.7f * 1.65f).And.GreaterThan(3.7f * 1.65f * .9f), "Sprinting is only a little slower.");
            Assert.That(ActorTuning.WalkSpeed * ActorTuning.CrouchMultiplier, Is.EqualTo(3.7f * .45f).Within(.01f));
        }

        [Test]
        public void TheWalkEasesInAndOutWithoutOvershooting()
        {
            const float dt = .02f;
            var walk = Vector3.forward * ActorTuning.WalkSpeed;
            var velocity = ActorTuning.Accelerate(Vector3.zero, walk, dt);
            Assert.That(velocity.magnitude, Is.GreaterThan(0f).And.LessThan(ActorTuning.WalkSpeed * .3f),
                "One step only starts the walk.");
            float seconds = dt, previous = velocity.magnitude;
            while (velocity != walk && seconds < 2f)
            {
                velocity = ActorTuning.Accelerate(velocity, walk, dt);
                Assert.That(velocity.magnitude, Is.GreaterThanOrEqualTo(previous).And.LessThanOrEqualTo(ActorTuning.WalkSpeed));
                previous = velocity.magnitude;
                seconds += dt;
            }
            Assert.That(seconds, Is.InRange(.2f, .6f), "The full walk takes a moment, not an instant.");

            seconds = 0f;
            float halfway = -1f;
            while (velocity != Vector3.zero && seconds < 2f)
            {
                velocity = ActorTuning.Accelerate(velocity, Vector3.zero, dt);
                seconds += dt;
                if (halfway < 0f && velocity.magnitude <= ActorTuning.WalkSpeed * .5f) halfway = seconds;
                Assert.That(velocity.z, Is.GreaterThanOrEqualTo(0f), "Stopping never reverses the cat.");
            }
            Assert.That(halfway, Is.InRange(.04f, .2f), "Most of the speed goes quickly.");
            Assert.That(seconds, Is.InRange(.25f, .8f), "The last of it settles softly.");

            var back = ActorTuning.Accelerate(walk, -walk, dt);
            Assert.That(back.z, Is.GreaterThan(0f), "A sharp turn first slows the cat down.");
        }

        [Test]
        public void LoadsInThePawsSpendStaminaAndStopItsRecovery()
        {
            Assert.Zero(ActorTuning.CarryCost(0, 40f));
            float one = ActorTuning.CarryCost(1, 6f), two = ActorTuning.CarryCost(2, 6f), heavy = ActorTuning.CarryCost(2, 40f);
            Assert.That(one, Is.GreaterThan(0f));
            Assert.That(two, Is.GreaterThan(one), "Each gripping paw costs stamina.");
            Assert.That(heavy, Is.GreaterThan(two), "A heavier load costs more.");

            float reserve = ActorTuning.StaminaCapacity;
            bool locked = false;
            Assert.False(ActorTuning.Sprint(false, false, false, one, 1f, ref reserve, ref locked));
            Assert.That(reserve, Is.EqualTo(ActorTuning.StaminaCapacity - one).Within(.0001f), "Carrying spends and does not recover.");
            Assert.True(ActorTuning.Sprint(true, true, false, one, 1f, ref reserve, ref locked));
            Assert.That(reserve, Is.EqualTo(ActorTuning.StaminaCapacity - 2 * one - ActorTuning.SprintCost).Within(.0001f),
                "Sprinting with a load spends both.");
            float before = reserve;
            ActorTuning.Sprint(false, false, false, 0f, 1f, ref reserve, ref locked);
            Assert.That(reserve, Is.EqualTo(before + ActorTuning.StaminaRecovery).Within(.0001f), "Empty paws recover.");
        }

        [Test]
        public void JumpNeedsAndSpendsStamina()
        {
            Assert.True(ActorTuning.CanJump(ActorTuning.JumpCost));
            Assert.False(ActorTuning.CanJump(ActorTuning.JumpCost - .01f));
            float reserve = 1f;
            ActorTuning.Spend(ref reserve, ActorTuning.JumpCost);
            Assert.That(reserve, Is.EqualTo(1f - ActorTuning.JumpCost).Within(.0001f));
            ActorTuning.Spend(ref reserve, 5f);
            Assert.Zero(reserve);
        }

        [Test]
        public void StrongerThrowsCostMoreAndATiredCatThrowsWeaker()
        {
            Assert.That(ActorTuning.TossCost(1f, false), Is.EqualTo(ActorTuning.TossMaxCost).Within(.0001f));
            Assert.That(ActorTuning.TossCost(0f, false), Is.EqualTo(ActorTuning.TossMinCost).Within(.0001f));
            Assert.That(ActorTuning.TossCost(.5f, false), Is.GreaterThan(ActorTuning.TossCost(.2f, false)));
            Assert.That(ActorTuning.TossCost(1f, true), Is.GreaterThan(ActorTuning.TossCost(1f, false)), "The lead weight costs more.");

            Assert.That(ActorTuning.AffordableToss(.8f, ActorTuning.StaminaCapacity, false), Is.EqualTo(.8f));
            Assert.That(ActorTuning.AffordableToss(1f, ActorTuning.TossFullStamina, false), Is.EqualTo(1f), "Enough stamina throws at full strength.");
            float tired = ActorTuning.AffordableToss(1f, .5f, false);
            Assert.That(tired, Is.LessThan(1f).And.GreaterThan(0f));
            Assert.That(ActorTuning.TossCost(tired, false), Is.LessThanOrEqualTo(.5f + .001f), "The throw never spends more than is left.");
            Assert.That(ActorTuning.AffordableToss(1f, ActorTuning.TossMaxCost, false), Is.LessThan(.5f),
                "Stamina for one full throw is still too little to throw far.");
            Assert.That(ActorTuning.TossSpeed(ActorTuning.AffordableToss(1f, 1f, false), false),
                Is.LessThan(ActorTuning.TossSpeed(ActorTuning.AffordableToss(1f, 2f, false), false)), "Less stamina, shorter throw.");
            Assert.Zero(ActorTuning.AffordableToss(1f, 0f, false), "An exhausted cat only tosses the item forward.");
        }

        [Test]
        public void HideoutRequiresWholePlayerInsideTheRoofEdges()
        {
            var table = new GameObject("Test table");
            try
            {
                table.transform.rotation = Quaternion.Euler(0, 40, 0);
                var roof = table.AddComponent<BoxCollider>();
                roof.size = new Vector3(2f, .12f, 2f);
                roof.center = Vector3.up;
                var hideout = table.AddComponent<Hideout>();
                hideout.roof = roof;
                Assert.True(hideout.Covers(table.transform.TransformPoint(new Vector3(.64f, 0, 0))));
                Assert.False(hideout.Covers(table.transform.TransformPoint(new Vector3(.66f, 0, 0))));
                Assert.False(hideout.Covers(table.transform.TransformPoint(Vector3.up * 1.10f)));
            }
            finally { Object.DestroyImmediate(table); }
        }
    }
}
