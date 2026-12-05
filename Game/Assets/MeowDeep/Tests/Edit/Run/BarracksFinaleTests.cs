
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
            Assert.That(world.cutscenePhase, Is.EqualTo(FloorCutscenePhase.Ready));
            Assert.True(FloorCutscene.Valid(world));
            FloorCutscene.Reset(world);
            world.floor = 1;
            Assert.False(BarracksFinale.BeginPickup(world, 6));
        }

        [Test]
        public void AHostCanResumeTheShotFromItsLatestSnapshot()
        {
            var world = new WorldState { floor = 5 };
            BarracksFinale.BeginPickup(world, 6);
            Assert.True(FloorCutscene.Start(world, "first"));
            Assert.False(FloorCutscene.Start(world, "second"));
            Assert.False(FloorCutscene.Advance(world, 8f));

            var received = RadioLink.UnpackWorld(RadioLink.Snapshot(world).data);
            Assert.True(FloorCutscene.Valid(received));
            Assert.That(received.cutsceneTime, Is.EqualTo(16f));
            Assert.That(received.cutsceneWitness, Is.EqualTo("first"));
            Assert.True(FloorCutscene.Advance(received, 16f));
            Assert.False(FloorCutscene.Start(received, "second"));
            Assert.True(FloorCutscene.Valid(received));
            received.cutsceneTime = float.NaN;
            Assert.False(FloorCutscene.Valid(received));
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
            Assert.True(FloorCutscene.RegisterViewer(world, "guest", false));
            Assert.False(FloorCutscene.RegisterViewer(world, "guest", true));
            Assert.False(FloorCutscene.RegisterViewer(world, "outsider", false));
            Assert.True(FloorCutscene.RegisterViewer(world, "host", false));
            Assert.True(FloorCutscene.CanVote(world));
            Assert.True(FloorCutscene.RegisterViewer(world, "guest", true));
            Assert.False(FloorCutscene.RegisterViewer(world, "guest", true));
            Assert.That(FloorCutscene.CountVotes(world), Is.EqualTo(1));
            Assert.False(FloorCutscene.Advance(world, 1f));
            Assert.True(FloorCutscene.RegisterViewer(world, "host", true));
            Assert.True(FloorCutscene.Advance(world, 1f));
            Assert.True(world.cutsceneSkipped);
            Assert.True(FloorCutscene.Valid(world));
        }

        [Test]
        public void ANewViewerBlocksTheVoteAndTheSuccessorKeepsRemainingVotes()
        {
            var world = StartFor("host", "guest");
            FloorCutscene.RegisterViewer(world, "guest", false);
            FloorCutscene.RegisterViewer(world, "host", false);
            FloorCutscene.RegisterViewer(world, "guest", true);
            var host = world.crew[0];
            var guest = world.crew[1];
            var newcomer = new CrewMember { id = "newcomer" };
            world.crew = new[] { host, guest, newcomer };
            Assert.False(FloorCutscene.CanVote(world));
            Assert.False(FloorCutscene.Advance(world, 1f));
            var transferred = RadioLink.UnpackWorld(RadioLink.Snapshot(world).data);
            Assert.True(FloorCutscene.Valid(transferred));
            Assert.True(FloorCutscene.HasVote(transferred, "guest"));
            transferred.crew = new[] { guest };
            FloorCutscene.RemoveViewer(transferred, "host");
            FloorCutscene.RemoveViewer(transferred, "newcomer");
            Assert.True(FloorCutscene.Advance(transferred, .1f));
            Assert.True(transferred.cutsceneSkipped);
        }

        static WorldState StartFor(string host, string guest)
        {
            var world = new WorldState
            {
                floor = 5,
                crew = new[] { new CrewMember { id = host }, new CrewMember { id = guest } }
            };
            BarracksFinale.BeginPickup(world, 6);
            FloorCutscene.Start(world, host);
            return world;
        }
    }
}
