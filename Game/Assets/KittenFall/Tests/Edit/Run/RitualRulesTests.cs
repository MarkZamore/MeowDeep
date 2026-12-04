using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace MeowDeep.Tests
{
    public sealed class RitualRulesTests
    {
        static WorldState AwakeAltar()
        {
            var world = new WorldState { phase = "Dungeon", floor = 5, sockets = 31, fusedParts = 31, items = new Relic[6] };
            for (int i = 0; i < 6; i++) world.items[i] = new Relic { id = i + 1 };
            return world;
        }

        static int Other(WorldState world) => (world.ritualWord + 1) % RitualRules.WordCount;

        [Test]
        public void TheAltarWakesOnlyWithAllFiveArtifactsOnTheFifthFloor()
        {
            var world = AwakeAltar();
            Assert.True(RitualRules.Awake(world));
            world.fusedParts = 15;
            Assert.False(RitualRules.Awake(world));
            Assert.AreEqual(RitualRules.Answer.Ignored, RitualRules.Begin(world, count => 0));
            world.fusedParts = 31;
            world.floor = 4;
            Assert.False(RitualRules.Awake(world));
            Assert.False(RitualRules.Complete(world));
            Assert.False(world.items[5].active);
        }

        [Test]
        public void WordsWaitForTheStartWord()
        {
            var world = AwakeAltar();
            Assert.AreEqual(RitualRules.Answer.Ignored, RitualRules.Hear(world, world.ritualWord, count => 0));
            Assert.AreEqual(0, world.ritualPulse);
            Assert.AreEqual(RitualRules.Answer.Began, RitualRules.Begin(world, count => count - 1));
            Assert.AreEqual(RitualRules.Chanting, world.ritual);
            Assert.AreEqual(RitualRules.WordCount - 1, world.ritualWord);
            Assert.AreEqual(1 << world.ritualWord, world.ritualShown);
            Assert.AreEqual(1, world.ritualPulse);
            int first = world.ritualWord;
            Assert.AreEqual(RitualRules.Answer.Missed, RitualRules.Begin(world, count => 0), "During the ritual the start word is a wrong word.");
            Assert.AreEqual(2, world.ritualPulse);
            Assert.AreEqual(1, world.ritualMisses);
            Assert.AreNotEqual(first, world.ritualWord);
        }

        [Test]
        public void ThePracticeAltarOfTheSpeechRoomIsAlwaysAwakeAndBeginsAgain()
        {
            var world = new WorldState { phase = VoiceRoom.Phase, scene = VoiceRoom.Scene, floor = 0, items = new Relic[0] };
            Assert.True(RitualRules.Practice(world));
            Assert.True(RitualRules.Awake(world), "No artifacts to bring.");
            Assert.AreEqual(RitualRules.Answer.Began, RitualRules.Begin(world, count => 0));
            for (int i = 0; i < RitualRules.Needed - 1; i++)
                Assert.AreEqual(RitualRules.Answer.Correct, RitualRules.Hear(world, world.ritualWord, count => 0));
            Assert.AreEqual(RitualRules.Answer.Completed, RitualRules.Hear(world, world.ritualWord, count => 0));
            Assert.AreEqual(RitualRules.Done, world.ritual);
            Assert.True(RitualRules.Valid(world));
            Assert.AreEqual(RitualRules.Answer.Began, RitualRules.Begin(world, count => 1), "The start word begins the practice again.");
            Assert.AreEqual(0, world.ritualCount);
            Assert.True(RitualRules.Valid(world));

            var lobby = new WorldState { phase = "Lobby", scene = "Lobby", floor = 0, ritual = RitualRules.Chanting };
            Assert.False(RitualRules.Awake(lobby));
            Assert.False(RitualRules.Valid(lobby));
            var floor5 = AwakeAltar();
            Assert.False(RitualRules.Practice(floor5));
            RitualRules.Begin(floor5, count => 0);
            RitualRules.Complete(floor5);
            Assert.AreEqual(RitualRules.Answer.Ignored, RitualRules.Begin(floor5, count => 0), "The altar of the fifth floor works once.");
        }

        [Test]
        public void ThreeWordsInARowBringTheLastArtifact()
        {
            var world = AwakeAltar();
            RitualRules.Begin(world, count => 0);
            var seen = new HashSet<int> { world.ritualWord };
            Assert.AreEqual(RitualRules.Answer.Correct, RitualRules.Hear(world, world.ritualWord, count => 0));
            Assert.AreEqual(1, world.ritualCount);
            Assert.True(seen.Add(world.ritualWord), "The next word is a new one.");
            Assert.AreEqual(RitualRules.Answer.Correct, RitualRules.Hear(world, world.ritualWord, count => 0));
            Assert.True(seen.Add(world.ritualWord));
            Assert.False(world.items[5].active);
            Assert.AreEqual(RitualRules.Answer.Completed, RitualRules.Hear(world, world.ritualWord, count => 0));
            Assert.AreEqual(RitualRules.Done, world.ritual);
            Assert.AreEqual(RitualRules.Needed, world.ritualCount);
            Assert.True(world.items[5].active);
            Assert.AreEqual(RitualRules.Answer.Ignored, RitualRules.Hear(world, world.ritualWord, count => 0));
            Assert.AreEqual(RitualRules.Answer.Ignored, RitualRules.Begin(world, count => 0));
            Assert.True(RitualRules.Valid(world));
        }

        [Test]
        public void AMistakeOrAStumbleStartsTheRowAgainAsOftenAsItTakes()
        {
            var world = AwakeAltar();
            RitualRules.Begin(world, count => 0);
            for (int round = 0; round < 5; round++)
            {
                RitualRules.Hear(world, world.ritualWord, count => 0);
                RitualRules.Hear(world, world.ritualWord, count => 0);
                Assert.AreEqual(2, world.ritualCount);
                int before = world.ritualWord;
                var answer = round % 2 == 0
                    ? RitualRules.Hear(world, Other(world), count => 0)
                    : RitualRules.Hear(world, RitualRules.Stumble, count => 0);
                Assert.AreEqual(RitualRules.Answer.Missed, answer);
                Assert.AreEqual(0, world.ritualCount);
                Assert.AreEqual(round + 1, world.ritualMisses);
                Assert.AreNotEqual(before, world.ritualWord, "A new word follows the mistake.");
                Assert.AreEqual(1 << world.ritualWord, world.ritualShown);
                Assert.AreEqual(RitualRules.Chanting, world.ritual);
                Assert.False(world.items[5].active);
            }
            for (int i = 0; i < RitualRules.Needed; i++) RitualRules.Hear(world, world.ritualWord, count => 0);
            Assert.True(world.items[5].active);
        }

        [Test]
        public void TheWordsComeInARandomOrderWithoutRepeatsInARow()
        {
            var random = new System.Random(7);
            var orders = new HashSet<string>();
            for (int run = 0; run < 40; run++)
            {
                var world = AwakeAltar();
                RitualRules.Begin(world, count => random.Next(count));
                var row = new List<int> { world.ritualWord };
                for (int i = 0; i < RitualRules.Needed - 1; i++)
                {
                    RitualRules.Hear(world, world.ritualWord, count => random.Next(count));
                    Assert.False(row.Contains(world.ritualWord), "No word comes twice in one row.");
                    row.Add(world.ritualWord);
                }
                orders.Add(string.Join(",", row));
                int last = world.ritualWord;
                RitualRules.Hear(world, Other(world), count => random.Next(count));
                Assert.AreNotEqual(last, world.ritualWord);
            }
            Assert.Greater(orders.Count, 20);
        }

        [Test]
        public void ResetAndValidationGuardTheSnapshot()
        {
            var world = AwakeAltar();
            RitualRules.Begin(world, count => 3);
            RitualRules.Hear(world, Other(world), count => 0);
            Assert.True(RitualRules.Valid(world));
            world.ritualWord = RitualRules.WordCount;
            Assert.False(RitualRules.Valid(world));
            world.ritualWord = 0;
            world.ritualCount = RitualRules.Needed + 1;
            Assert.False(RitualRules.Valid(world));
            world.ritualCount = 0;
            world.ritualShown = 1 << RitualRules.WordCount;
            Assert.False(RitualRules.Valid(world));
            world.ritualShown = 0;
            world.ritual = 3;
            Assert.False(RitualRules.Valid(world));
            world.ritual = RitualRules.Chanting;
            world.floor = 3;
            Assert.False(RitualRules.Valid(world), "Only the fifth floor has an altar.");
            RitualRules.Reset(world);
            Assert.True(RitualRules.Valid(world));
            Assert.AreEqual(RitualRules.Idle, world.ritual);
            Assert.AreEqual(0, world.ritualMisses + world.ritualPulse + world.ritualShown + world.ritualCount);
        }

        [Test]
        public void TheAltarHearsTheWholeHallButNotTheFloorBelow()
        {
            var altar = new Vector3(-33.85f, 1.27f, 11.17f);
            Assert.True(RitualRules.Hears(altar + new Vector3(6, -1.2f, 6), altar));
            Assert.True(RitualRules.Hears(altar + new Vector3(0, -1.27f, RitualRules.Reach), altar));
            Assert.False(RitualRules.Hears(altar + new Vector3(7, 0, 7), altar));
            Assert.False(RitualRules.Hears(altar + new Vector3(1, -RitualRules.ReachHeight - .1f, 0), altar));
        }
    }
}
