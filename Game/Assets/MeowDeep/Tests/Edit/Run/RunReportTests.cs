using NUnit.Framework;
using UnityEngine;

namespace MeowDeep.Tests
{
    public sealed class RunReportTests
    {
        [TestCase(0f, "0:00")]
        [TestCase(65.9f, "1:05")]
        [TestCase(3725f, "1:02:05")]
        [TestCase(-3f, "0:00")]
        [TestCase(float.PositiveInfinity, "99:59:59")]
        public void ClockReadsMinutesAndHours(float seconds, string text) => Assert.AreEqual(text, RunReport.Clock(seconds));

        [Test]
        public void SnapshotCarriesTheTallyAndTheReport()
        {
            var state = new WorldState
            {
                tally = new RunTally { seconds = 42.5f, chests = 3, coins = 2, stuns = 1, falls = 4 },
                report = new RunReport { number = 7, won = true, difficulty = 2, floor = 5, tally = new RunTally { chests = 9 } }
            };
            var copy = JsonUtility.FromJson<WorldState>(JsonUtility.ToJson(state));
            Assert.AreEqual(42.5f, copy.tally.seconds);
            Assert.AreEqual(4, copy.tally.falls);
            Assert.AreEqual(7, copy.report.number);
            Assert.True(copy.report.won);
            Assert.AreEqual(9, copy.report.tally.chests);
            Assert.True(copy.report.Valid());
        }

        [Test]
        public void CheckpointKeepsTheTallyAndRejectsABrokenOne()
        {
            var crew = new[] { new CrewMember { id = "cat", hp = 100 } };
            var entry = RunCheckpoint.AtEntry(2, 1, 1, crew);
            Assert.True(entry.Valid(), "a checkpoint saved before the tally existed stays valid");
            entry.tally = new RunTally { seconds = 300f, stuns = 2 };
            var saved = JsonUtility.FromJson<RunCheckpoint>(JsonUtility.ToJson(entry));
            Assert.True(saved.Valid());
            Assert.AreEqual(2, saved.tally.stuns);
            saved.tally.chests = -1;
            Assert.False(saved.Valid());
            saved.tally = new RunTally { seconds = float.NaN };
            Assert.False(saved.Valid());
        }
    }
}
