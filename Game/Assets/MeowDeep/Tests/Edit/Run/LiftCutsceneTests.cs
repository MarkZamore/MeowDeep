using System;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace MeowDeep.Tests
{
    public sealed class LiftCutsceneTests
    {
        [TestCase(1)]
        [TestCase(3)]
        public void OnlyTheLocalArtifactArmsASingleFilmOnEachVisit(int floor)
        {
            var state = new WorldState { floor = floor, crew = new[] { new CrewMember { id = "carrier" } } };
            FloorCutscene.ArmLift(state, 2);
            Assert.False(FloorCutscene.Start(state, "carrier"));
            FloorCutscene.ArmLift(state, floor);
            Assert.True(FloorCutscene.Start(state, "carrier"));
            Assert.That(state.cutsceneTime, Is.EqualTo(5f));
            Assert.True(FloorCutscene.Valid(state));
            Assert.True(FloorCutscene.Advance(state, 5f));
            FloorCutscene.ArmLift(state, floor);
            Assert.False(FloorCutscene.Start(state, "carrier"));
        }

        [Test]
        public void TheThresholdOnlyDetectsCrossingsInTheOpeningTowardTheReceiver()
        {
            var opening = new Bounds(new Vector3(0, 1, 0), new Vector3(.2f, 2f, 2f));
            var inside = Vector3.right * 3;
            Assert.True(FloorCutscene.Entered(opening, inside, -Vector3.right, Vector3.right));
            Assert.False(FloorCutscene.Entered(opening, inside, Vector3.right, -Vector3.right));
            Assert.False(FloorCutscene.Entered(opening, inside, Vector3.right, Vector3.right * 2));
            Assert.False(FloorCutscene.Entered(opening, inside, new Vector3(-1, 0, 2), new Vector3(1, 0, 2)));
            Assert.False(FloorCutscene.Entered(opening, inside, new Vector3(-1, 3, 0), new Vector3(1, 3, 0)));
        }

        [Test]
        public void ViewingHistoryIsIndependentForTheThreeFloors()
        {
            string directory = Path.Combine(Application.temporaryCachePath, "LiftCutscene", Guid.NewGuid().ToString("N"));
            string first = Guid.NewGuid().ToString("N"), repeat = Guid.NewGuid().ToString("N");
            GameSettings.UseTestDirectory(directory);
            try
            {
                GameSettings.RememberCutsceneViewing(1, first);
                GameSettings.UseTestDirectory(directory);
                Assert.False(GameSettings.SawCutsceneInAnotherRun(1, first));
                Assert.True(GameSettings.SawCutsceneInAnotherRun(1, repeat));
                Assert.False(GameSettings.SawCutsceneInAnotherRun(3, repeat));
                Assert.False(GameSettings.SawCutsceneInAnotherRun(5, repeat));
                GameSettings.RememberCutsceneViewing(3, first);
                Assert.True(GameSettings.SawCutsceneInAnotherRun(3, repeat));
                Assert.False(GameSettings.SawCutsceneInAnotherRun(5, repeat));
            }
            finally { GameSettings.UseTestDirectory(null); }
        }
    }
}
