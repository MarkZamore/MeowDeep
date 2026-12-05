using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace MeowDeep.Tests
{
    public sealed class EncounterRulesTests
    {
        [TestCase(1, EnemyKind.Possessed)]
        [TestCase(2, EnemyKind.Blind)]
        [TestCase(3, EnemyKind.Golem)]
        [TestCase(4, EnemyKind.Mimic)]
        [TestCase(5, EnemyKind.RatKing)]
        public void EachFloorHasOneEnemyOfItsOwnKindAndRostersRepeatFromEntry(int floor, EnemyKind kind)
        {
            for (int i = 0; i < 64; i++)
            {
                string runId = i.ToString("x32");
                var original = new WorldState { floor = floor, runId = runId };
                var resumed = new WorldState { floor = floor, runId = runId };
                EncounterRules.Fill(original, 4);
                EncounterRules.Fill(resumed, 4);
                Assert.AreEqual(1, original.watchers.Length);
                Assert.AreEqual(kind, original.watchers[0].kind);
                Assert.AreEqual(kind, resumed.watchers[0].kind);
                Assert.AreEqual(original.mimicChestIndex, resumed.mimicChestIndex);
                Assert.AreEqual(kind == EnemyKind.Mimic, original.mimicChestIndex >= 0);
                Assert.True(EncounterRules.Valid(original));
            }
        }

        [Test]
        public void TheBarracksKeepTheirOneKingAfterTheOcularAndNoneOnceTheFinaleIsArmed()
        {
            var world = new WorldState { floor = 5, runId = "70e6a587a8bb4fa6a05ca6d665abc800" };
            EncounterRules.Fill(world, 4);
            var king = world.watchers[0];
            world.finalArtifactTaken = true;
            EncounterRules.Fill(world, 4);
            Assert.AreEqual(1, world.watchers.Length);
            Assert.AreSame(king, world.watchers[0]);
            var successor = JsonUtility.FromJson<WorldState>(JsonUtility.ToJson(world));
            var saved = successor.watchers;
            EncounterRules.Fill(successor, 4);
            Assert.AreSame(saved, successor.watchers);
            Assert.True(EncounterRules.Valid(successor));

            var armed = new WorldState { floor = 5, runId = world.runId, cutscenePhase = FloorCutscenePhase.Ready };
            EncounterRules.Fill(armed, 4);
            Assert.IsEmpty(armed.watchers);
            Assert.True(EncounterRules.Valid(armed));
        }

        [Test]
        public void DuplicateIdsImpossibleTypesAndMissingRatsInvalidateSnapshot()
        {
            var world = new WorldState { floor = 5, watchers = new[] {
                new WatcherState { id = 1, kind = EnemyKind.RatKing, deployed = true, ratPositions = new Vector3[3] }
            } };
            Assert.True(EncounterRules.Valid(world));
            world.watchers[0].id = 2;
            Assert.False(EncounterRules.Valid(world));
            world.watchers[0].id = 1;
            world.floor = 4;
            Assert.False(EncounterRules.Valid(world), "The king belongs to the Barracks only.");
            world.floor = 5;
            world.watchers[0].ratPositions = new Vector3[2];
            Assert.False(EncounterRules.Valid(world));
            world.watchers[0].ratPositions = new Vector3[3];
            world.watchers = new[] { world.watchers[0], new WatcherState { id = 2, kind = EnemyKind.Blind } };
            Assert.False(EncounterRules.Valid(world), "One enemy on a floor.");
        }
    }
}
