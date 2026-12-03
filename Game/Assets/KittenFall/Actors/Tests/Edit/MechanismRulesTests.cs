using NUnit.Framework;

namespace MeowDeep.Tests
{
    public sealed class MechanismRulesTests
    {
        [Test]
        public void APlateIsPressedOnlyByEnoughWeight()
        {
            Assert.True(MechanismRules.Pressed(6f, 5f), "A light crate presses a five kilogram plate.");
            Assert.True(MechanismRules.Pressed(5f, 5f));
            Assert.False(MechanismRules.Pressed(4.9f, 5f));
            Assert.False(MechanismRules.Pressed(0f, 0f), "An empty plate is never pressed.");
        }

        [Test]
        public void ALeverSwitchesOnlyPastItsDeadBand()
        {
            Assert.False(MechanismRules.LeverOn(-30f, false, 0f, 8f));
            Assert.False(MechanismRules.LeverOn(5f, false, 0f, 8f), "Just past the middle the lever keeps its state.");
            Assert.True(MechanismRules.LeverOn(5f, true, 0f, 8f));
            Assert.True(MechanismRules.LeverOn(9f, false, 0f, 8f));
            Assert.False(MechanismRules.LeverOn(-9f, true, 0f, 8f));
            Assert.True(MechanismRules.LeverOn(25f, false, 15f, 8f), "The switch angle moves the middle.");
        }

        [Test]
        public void ADoorCountsTheNeededPlatesAndLeversOfItsGroup()
        {
            Assert.True(MechanismRules.Enough(2, 3, 2), "Two of three plates are enough when two are needed.");
            Assert.False(MechanismRules.Enough(1, 3, 2));
            Assert.False(MechanismRules.Enough(2, 3, -1), "Minus one needs every plate of the group.");
            Assert.True(MechanismRules.Enough(3, 3, -1));
            Assert.True(MechanismRules.Enough(0, 0, -1), "A group without plates needs none.");
            Assert.True(MechanismRules.Enough(0, 4, 0), "Zero needs none.");
            Assert.False(MechanismRules.Enough(2, 2, 3), "A door cannot need more parts than its group has.");

            Assert.True(MechanismRules.DoorOpen(2, 3, 2, 1, 1, 1, false, false));
            Assert.False(MechanismRules.DoorOpen(2, 3, 2, 0, 1, 1, false, false), "Both conditions must hold.");
            Assert.False(MechanismRules.DoorOpen(1, 3, 2, 0, 1, 1, true, false), "A door closes when its conditions break.");
            Assert.True(MechanismRules.DoorOpen(1, 3, 2, 0, 1, 1, true, true), "A door that stays open stays open.");
            Assert.False(MechanismRules.DoorOpen(1, 3, 2, 0, 1, 1, false, true), "Staying open needs a first opening.");
        }

        [Test]
        public void TheLeafSinksSmoothly()
        {
            Assert.AreEqual(0f, MechanismRules.Ease(-1f));
            Assert.AreEqual(1f, MechanismRules.Ease(2f));
            Assert.AreEqual(.5f, MechanismRules.Ease(.5f), 1e-5f);
            Assert.Less(MechanismRules.Ease(.1f), .1f, "The leaf starts slowly.");
        }
    }
}
