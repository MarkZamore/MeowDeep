
using NUnit.Framework;

namespace MeowDeep.Tests
{
    public sealed class BarracksFinaleTests
    {
        [Test]
        public void OnlyTheFirstPickupOfTheCombinedArtifactArmsTheDoor()
        {
            var world = new WorldState { floor = 5, ritual = RitualRules.Done, sockets = 31 };
            Assert.False(BarracksFinale.Armed(world));
            Assert.False(BarracksFinale.BeginPickup(world, 5));
            Assert.True(BarracksFinale.BeginPickup(world, 6));
            Assert.False(BarracksFinale.BeginPickup(world, 6));
            Assert.That(world.barracksScene, Is.EqualTo(BarracksScene.Ready));
            Assert.True(BarracksFinale.Valid(world));
            BarracksFinale.Reset(world);
            world.floor = 1;
            Assert.False(BarracksFinale.BeginPickup(world, 6));
        }

        [Test]
        public void AHostCanResumeTheShotFromItsLatestSnapshot()
        {
            var world = new WorldState { floor = 5 };
            BarracksFinale.BeginPickup(world, 6);
            Assert.True(BarracksFinale.Start(world, "first"));
            Assert.False(BarracksFinale.Start(world, "second"));
            Assert.False(BarracksFinale.Advance(world, 8f));

            var received = RadioLink.UnpackWorld(RadioLink.Snapshot(world).data);
            Assert.True(BarracksFinale.Valid(received));
            Assert.That(received.barracksTime, Is.EqualTo(16f));
            Assert.That(received.barracksWitness, Is.EqualTo("first"));
            Assert.True(BarracksFinale.Advance(received, 16f));
            Assert.False(BarracksFinale.Start(received, "second"));
            Assert.True(BarracksFinale.Valid(received));
            received.barracksTime = float.NaN;
            Assert.False(BarracksFinale.Valid(received));
        }

        [Test]
        public void TheKingsAttemptDoesNotActivateTheReceiver()
        {
            Assert.False(FinalReceiver.Matches(0b000111));
            Assert.False(FinalReceiver.Matches(0));
            Assert.True(FinalReceiver.Matches(0b011001));
        }
    }
}
