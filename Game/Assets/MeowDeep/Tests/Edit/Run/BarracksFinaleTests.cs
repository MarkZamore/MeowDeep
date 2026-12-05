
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

        [Test]
        public void EveryoneMustHaveSeenTheFilmAndVoteOnce()
        {
            var world = StartFor("host", "guest");
            Assert.True(BarracksFinale.RegisterViewer(world, "guest", false));
            Assert.False(BarracksFinale.RegisterViewer(world, "guest", true));
            Assert.False(BarracksFinale.RegisterViewer(world, "outsider", false));
            Assert.True(BarracksFinale.RegisterViewer(world, "host", false));
            Assert.True(BarracksFinale.CanVote(world));
            Assert.True(BarracksFinale.RegisterViewer(world, "guest", true));
            Assert.False(BarracksFinale.RegisterViewer(world, "guest", true));
            Assert.That(BarracksFinale.CountVotes(world), Is.EqualTo(1));
            Assert.False(BarracksFinale.Advance(world, 1f));
            Assert.True(BarracksFinale.RegisterViewer(world, "host", true));
            Assert.True(BarracksFinale.Advance(world, 1f));
            Assert.True(world.barracksSkipped);
            Assert.True(BarracksFinale.Valid(world));
        }

        [Test]
        public void ANewViewerBlocksTheVoteAndTheSuccessorKeepsRemainingVotes()
        {
            var world = StartFor("host", "guest");
            BarracksFinale.RegisterViewer(world, "guest", false);
            BarracksFinale.RegisterViewer(world, "host", false);
            BarracksFinale.RegisterViewer(world, "guest", true);
            var host = world.crew[0];
            var guest = world.crew[1];
            var newcomer = new CrewMember { id = "newcomer" };
            world.crew = new[] { host, guest, newcomer };
            Assert.False(BarracksFinale.CanVote(world));
            Assert.False(BarracksFinale.Advance(world, 1f));
            var transferred = RadioLink.UnpackWorld(RadioLink.Snapshot(world).data);
            Assert.True(BarracksFinale.Valid(transferred));
            Assert.True(BarracksFinale.HasVote(transferred, "guest"));
            transferred.crew = new[] { guest };
            BarracksFinale.RemoveViewer(transferred, "host");
            BarracksFinale.RemoveViewer(transferred, "newcomer");
            Assert.True(BarracksFinale.Advance(transferred, .1f));
            Assert.True(transferred.barracksSkipped);
        }

        static WorldState StartFor(string host, string guest)
        {
            var world = new WorldState
            {
                floor = 5,
                crew = new[] { new CrewMember { id = host }, new CrewMember { id = guest } }
            };
            BarracksFinale.BeginPickup(world, 6);
            BarracksFinale.Start(world, host);
            return world;
        }
    }
}
