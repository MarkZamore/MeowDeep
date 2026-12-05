using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace MeowDeep.Tests
{
    public sealed class EncounterRulesTests
    {
        [TestCase(1, 1, new[] { EnemyKind.Possessed })]
        [TestCase(2, 2, new[] { EnemyKind.Mimic, EnemyKind.Blind })]
        [TestCase(3, 2, new[] { EnemyKind.Mimic, EnemyKind.Blind, EnemyKind.Possessed })]
        [TestCase(4, 3, new[] { EnemyKind.Mimic, EnemyKind.Blind, EnemyKind.Possessed, EnemyKind.Golem })]
        [TestCase(5, 3, new[] { EnemyKind.Mimic, EnemyKind.Blind, EnemyKind.Possessed, EnemyKind.Golem, EnemyKind.RatKing })]
        public void EveryAllowedTypeOccursAndRostersRepeatFromEntry(int floor, int count, EnemyKind[] types)
        {
            var observed = new HashSet<EnemyKind>();
            for (int i = 0; i < 64; i++)
            {
                string runId = i.ToString("x32");
                var original = new WorldState { floor = floor, runId = runId };
                var resumed = new WorldState { floor = floor, runId = runId };
                EncounterRules.Fill(original, 4);
                EncounterRules.Fill(resumed, 4);
                var roster = Array.ConvertAll(original.watchers, slot => slot.kind);
                Assert.AreEqual(count, roster.Length);
                CollectionAssert.AllItemsAreUnique(roster);
                CollectionAssert.AreEqual(roster, Array.ConvertAll(resumed.watchers, slot => slot.kind));
                Assert.AreEqual(original.mimicChestIndex, resumed.mimicChestIndex);
                Assert.True(EncounterRules.Valid(original));
                observed.UnionWith(roster);
            }
            CollectionAssert.AreEquivalent(types, observed);
        }

        [Test]
        public void FourthSeatRemainsOneMobileEnemyThroughRetryAndHandover()
        {
            var world = new WorldState { floor = 5, runId = "70e6a587a8bb4fa6a05ca6d665abc800" };
            EncounterRules.Fill(world, 4);
            var original = (WatcherState[])world.watchers.Clone();
            world.finalArtifactTaken = true;
            EncounterRules.Fill(world, 4);
            Assert.AreEqual(4, world.watchers.Length);
            Assert.AreNotEqual(EnemyKind.Mimic, world.watchers[3].kind);
            for (int i = 0; i < original.Length; ++i) Assert.AreSame(original[i], world.watchers[i]);
            var successor = JsonUtility.FromJson<WorldState>(JsonUtility.ToJson(world));
            var saved = successor.watchers;
            EncounterRules.Fill(successor, 4);
            Assert.AreSame(saved, successor.watchers);
            Assert.True(EncounterRules.Valid(successor));
            successor.finalArtifactTaken = false;
            Assert.False(EncounterRules.Valid(successor));
        }

        [Test]
        public void DuplicateIdsImpossibleTypesAndMissingRatsInvalidateSnapshot()
        {
            var world = new WorldState { floor = 5, watchers = new[] {
                new WatcherState { id = 1, kind = EnemyKind.Blind },
                new WatcherState { id = 2, kind = EnemyKind.RatKing, deployed = true, ratPositions = new Vector3[3] }
            } };
            Assert.True(EncounterRules.Valid(world));
            world.watchers[1].id = 1;
            Assert.False(EncounterRules.Valid(world));
            world.watchers[1].id = 2;
            world.floor = 4;
            Assert.False(EncounterRules.Valid(world));
            world.floor = 5;
            world.watchers[1].ratPositions = new Vector3[2];
            Assert.False(EncounterRules.Valid(world));
        }
    }
}
