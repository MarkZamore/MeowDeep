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
        public void AGroupIsSolvedOnlyWithItsRealPlatesAndNoDecoy()
        {
            // Floor 1: two real plates and three decoys.
            var group = new MechanismRules.Tally { plates = 2, pressed = 2 };
            Assert.True(MechanismRules.Met(group, -1, 0, -1), "Both real plates pressed solve the plates puzzle.");
            group.pressed = 1;
            Assert.False(MechanismRules.Met(group, -1, 0, -1), "One real plate is not enough.");
            group.pressed = 2;
            group.decoys = 1;
            Assert.False(MechanismRules.Met(group, -1, 0, -1), "A pressed decoy spoils the answer.");

            var vanes = new MechanismRules.Tally { vanes = 3, aimed = 2 };
            Assert.False(MechanismRules.Met(vanes, 0, 0, -1), "Every vane must point the right way.");
            vanes.aimed = 3;
            Assert.True(MechanismRules.Met(vanes, 0, 0, -1));
            Assert.True(MechanismRules.Met(new MechanismRules.Tally(), -1, 0, -1), "An empty group asks for nothing.");
        }

        [Test]
        public void APedestalStaysOpenOnceSolved()
        {
            Assert.False(MechanismRules.Latched(false, false));
            Assert.True(MechanismRules.Latched(true, false));
            Assert.True(MechanismRules.Latched(false, true), "Taking a crate off later does not lock the artifact again.");
        }

        [Test]
        public void ABridgeTurnsOnlyFromRestAndWhileNobodyStandsOnIt()
        {
            Assert.True(MechanismRules.BridgeTurned(true, false, true, false), "A pulled lever turns a clear bridge.");
            Assert.False(MechanismRules.BridgeTurned(true, false, true, true), "A cat on the deck holds the bridge.");
            Assert.False(MechanismRules.BridgeTurned(true, false, false, false), "A bridge still swinging back finishes first.");
            Assert.True(MechanismRules.BridgeTurned(true, true, false, true), "A started turn does not stop for a cat.");
            Assert.False(MechanismRules.BridgeTurned(false, true, true, false), "Returning the lever turns it back.");
        }

        [Test]
        public void AVaneStepsClockwiseThroughItsCompassPoints()
        {
            Assert.AreEqual(Compass.East, MechanismRules.NextHeading(Compass.North, false));
            Assert.AreEqual(Compass.North, MechanismRules.NextHeading(Compass.West, false), "The arrow comes round to north.");
            Assert.AreEqual(Compass.NorthEast, MechanismRules.NextHeading(Compass.North, true));
            Assert.AreEqual(Compass.North, MechanismRules.NextHeading(Compass.NorthWest, true));
            Assert.AreEqual(Compass.North, MechanismRules.Snap(Compass.NorthEast, false));
            Assert.AreEqual(Compass.South, MechanismRules.Snap(Compass.SouthWest, false), "Four points have no diagonals.");
            Assert.AreEqual(90f, MechanismRules.Bearing(Compass.East));
            Assert.AreEqual(270f, MechanismRules.Bearing(Compass.West));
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
