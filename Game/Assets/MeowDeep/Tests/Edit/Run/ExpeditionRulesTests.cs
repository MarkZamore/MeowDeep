using System;
using System.IO;
using NUnit.Framework;

namespace MeowDeep.Tests
{
    public sealed class ExpeditionRulesTests
    {
        string temp;
        RunStore disk;
        readonly CrewMember[] crew =
        {
            new CrewMember { id = "first", hp = 75 }, new CrewMember { id = "second", hp = 0 }
        };

        [SetUp] public void Open()
        {
            temp = Path.Combine(Path.GetTempPath(), "MeowDeep-tests-" + Guid.NewGuid().ToString("N"));
            disk = new RunStore(temp, false);
        }

        [TearDown] public void Close()
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
        }

        [TestCase(0), TestCase(1), TestCase(2), TestCase(3), TestCase(4), TestCase(5)]
        public void CheckpointRestoresCoatAndLegacyEntryPreservesLobbyChoice(int color)
        {
            crew[0].color = color;
            var entry = RunCheckpoint.AtEntry(1, 1, 0, crew);
            disk.Save(disk.Read(1), entry);
            var restored = new CrewMember { id = crew[0].id };
            disk.Read(1).checkpoint.Restore(restored);
            Assert.AreEqual(color, restored.color);
            new EntryHealth { id = restored.id }.Restore(restored);
            Assert.AreEqual(color, restored.color);
        }

        [Test] public void EmptySlotAndSelectionWriteNothing()
        {
            Assert.AreEqual(SlotCondition.Empty, disk.Read(2).status);
            Assert.AreEqual(1, disk.Unlocked);
            Assert.False(Directory.Exists(temp));
        }

        [Test] public void ReliableActionsCanArriveAfterNewerMotionWithoutRewindingOrRepeating()
        {
            var controls = new Expedition.Controls();
            var actor = new CrewMember { yaw = 78 };
            controls.Receive(new PilotInput { sequence = 13, yaw = 72, sprint = true }, 10.0);
            var first = new PilotInput { sequence = 10, yaw = 12, jump = true, interact = true, emote = 3 };
            controls.Receive(first, 10.1);
            controls.Receive(first, 10.11);
            controls.Receive(new PilotInput { sequence = 12, yaw = 22, drop = true, colorSelection = 2 }, 10.12);
            var input = controls.Read(10.13, actor, out var action);
            Assert.AreEqual(13, controls.Sequence);
            Assert.AreEqual(72, input.yaw);
            Assert.True(input.sprint && input.jump && input.interact);
            Assert.AreEqual(3, input.emote);
            Assert.AreEqual(12, action.yaw);
            input = controls.Read(10.15, actor, out action);
            Assert.True(input.drop);
            Assert.AreEqual(2, input.colorSelection);
            Assert.False(input.interact || input.jump);
            controls.Receive(first, 10.20);
            input = controls.Read(10.4, actor, out action);
            Assert.AreEqual(0, action.sequence);
            Assert.AreEqual(78, input.yaw);
            Assert.False(input.sprint || input.jump || input.interact || input.drop);
        }

        [Test] public void WardrobeAndQuickSlotEdgesSurviveNewerMotionAndAreConsumedOnce()
        {
            var controls = new Expedition.Controls();
            var actor = new CrewMember();
            var choose = new PilotInput { sequence = 4, colorSelection = 3 };
            var select = new PilotInput { sequence = 5, quickSlot = 2 };
            var motion = new PilotInput { sequence = 6, yaw = 35 };
            Assert.True(choose.HasAction && select.HasAction);
            Assert.False(motion.HasAction);
            controls.Receive(motion, 1);
            controls.Receive(choose, 1);
            controls.Receive(choose, 1);
            controls.Receive(select, 1);
            var first = controls.Read(1, actor, out _);
            Assert.AreEqual(3, first.colorSelection);
            Assert.AreEqual(35, first.yaw);
            var second = controls.Read(1, actor, out _);
            Assert.Zero(second.colorSelection);
            Assert.AreEqual(2, second.quickSlot);
            Assert.False(controls.Read(1, actor, out _).HasAction);
        }

        [Test] public void TwoPlayersKeepHealthByIdentityAcrossReopen()
        {
            var saved = RunCheckpoint.AtEntry(3, 2, 3, crew);
            disk.Save(disk.Read(2), saved);
            var restarted = new RunStore(temp, false);
            var slot = restarted.Read(2);
            Assert.AreEqual(SlotCondition.Active, slot.status);
            Assert.AreEqual(3, slot.floor);
            Assert.AreEqual(2, slot.difficulty);
            var roundtrip = UnityEngine.JsonUtility.FromJson<RunCheckpoint>(
                File.ReadAllText(Path.Combine(temp, "runs", "slot-2.json")));
            Assert.AreEqual(75, roundtrip.HealthFor("first"));
            Assert.AreEqual(0, roundtrip.HealthFor("second"));
            Assert.AreEqual(100, roundtrip.HealthFor("new-member"));
            Assert.AreEqual(SlotCondition.Empty, new RunStore(temp, true).Read(2).status);
        }

        [Test] public void ModifiedFileSurvivesStaleStartAndDefeat()
        {
            var older = disk.Save(disk.Read(1), RunCheckpoint.AtEntry(1, 1, 0, crew));
            var newer = disk.Save(older, RunCheckpoint.AtEntry(2, 1, 1, crew));
            Assert.Throws<IOException>(() => disk.Save(older, RunCheckpoint.AtEntry(1, 1, 0, crew)));
            Assert.Throws<IOException>(() => disk.Wipe(older));
            Assert.True(newer.SameVersion(disk.Read(1)));
        }

        [Test] public void EntryGearAndWalletRoundTripByIdentityAndLegacySavesUseEmptySlots()
        {
            var player = new CrewMember { id = "owner", coins = 42, selectedSlot = 2,
                quickSlots = new[] { "Фонарь", "Бинт", "Карта" } };
            var entry = RunCheckpoint.AtEntry(2, 1, 1, new[] { player });
            var slot = disk.Save(disk.Read(1), entry);
            player.quickSlots[0] = "";
            slot.checkpoint.Restore(player);
            Assert.AreEqual("Фонарь", player.quickSlots[0]);
            Assert.AreEqual(42, player.coins);
            Assert.AreEqual(2, player.selectedSlot);
            var old = RunCheckpoint.AtEntry(2, 1, 1, crew);
            old.version = 1;
            foreach (var member in old.health) member.quickSlots = null;
            var legacy = disk.Save(disk.Read(2), old);
            var returned = new CrewMember { id = "first", coins = 7 };
            legacy.checkpoint.Restore(returned);
            Assert.AreEqual(75, returned.hp);
            Assert.AreEqual(0, returned.coins);
            Assert.That(returned.quickSlots, Has.Length.EqualTo(3));
            Assert.That(returned.quickSlots, Is.All.Null.Or.Empty);
        }

        [Test] public void CorruptSaveNeedsItsOwnRevisionToReplace()
        {
            var first = disk.Save(disk.Read(3), RunCheckpoint.AtEntry(1, 1, 0, crew));
            File.WriteAllText(Path.Combine(temp, "runs", "slot-3.json"), "{}");
            var invalid = disk.Read(3);
            Assert.AreEqual(SlotCondition.Corrupt, invalid.status);
            Assert.Throws<IOException>(() => disk.Wipe(first));
            Assert.AreEqual(SlotCondition.Active, disk.Save(invalid, RunCheckpoint.AtEntry(1, 1, 0, crew)).status);
        }

        [Test] public void ReplayVictoryCannotRaiseOrLowerLimitTwice()
        {
            var slot = disk.Save(disk.Read(1), RunCheckpoint.AtEntry(5, 3, 15, crew));
            var result = disk.Complete(slot);
            Assert.AreEqual(SlotCondition.Finished, result.status);
            Assert.True(result.Available);
            Assert.AreEqual(4, disk.Unlocked);
            Assert.AreEqual(SlotCondition.Finished, disk.Complete(disk.Read(1)).status);
            var easier = disk.Save(disk.Read(2), RunCheckpoint.AtEntry(5, 1, 15, crew));
            disk.Complete(easier);
            Assert.AreEqual(4, disk.Unlocked);
        }

        [Test] public void OnlyOneClaimantCanTakeAnAvailableRelic()
        {
            var item = new Relic { id = 3, active = true };
            var a = new CrewMember { id = "a" };
            var b = new CrewMember { id = "b", hp = 0 };
            Assert.False(RelicRules.Take(b, item));
            Assert.True(RelicRules.Take(a, item));
            b.hp = 100;
            Assert.False(RelicRules.Take(b, item));
            Assert.AreEqual("a", item.owner);
            Assert.AreEqual(0, b.held);
        }

        [Test] public void PersonalWinsSurviveReplayAndPreserveLegacyDifficulty()
        {
            var folder = Path.Combine(temp, "runs");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "progress.json"), "{\"version\":1,\"unlocked\":4}");
            string run = Guid.NewGuid().ToString("N");
            disk.RecordVictory(run, 1);
            new RunStore(temp, false).RecordVictory(run, 1);
            Assert.AreEqual(1, disk.Victories);
            Assert.AreEqual(4, disk.Unlocked);
            disk.RecordVictory(Guid.NewGuid().ToString("N"), 4);
            Assert.AreEqual(2, disk.Victories);
            Assert.AreEqual(5, disk.Unlocked);
            Assert.AreEqual(0, new RunStore(temp, true).Victories);
        }

        [Test] public void SpectatorHostCanFinishTransferredSlotWithoutPersonalReward()
        {
            var entry = disk.Save(disk.Read(1), RunCheckpoint.AtEntry(5, 4, 15, crew));
            Assert.AreEqual(SlotCondition.Finished, disk.Complete(entry, false).status);
            Assert.AreEqual(0, disk.Victories);
            Assert.AreEqual(1, disk.Unlocked);
        }

        [Test] public void IncompleteWatcherMemoryAndMismatchedRunEntriesCannotResume()
        {
            var world = new WorldState { phase = "Lobby", watcher = new WatcherState() };
            Assert.True(world.MigrationDataValid());
            world.watcher.noticed = new[] { "crew" };
            Assert.False(world.MigrationDataValid());
            world.watcher.attention = new[] { .5f };
            Assert.True(world.MigrationDataValid());
            world.watcher.visitAges = new[] { float.NaN };
            Assert.False(world.MigrationDataValid());
            world.watcher = null;
            world.entry = RunCheckpoint.AtEntry(3, 1, 3, crew);
            world.runId = world.entry.runId;
            world.floor = 4;
            world.slot = 1;
            world.phase = "Dungeon";
            Assert.False(world.MigrationDataValid());
            world.floor = 3;
            Assert.True(world.MigrationDataValid());
        }

        [Test] public void OlderMigrationAndDefeatKeepTheSuccessorsLaterOrFinishedCheckpoint()
        {
            var older = RunCheckpoint.AtEntry(4, 1, 7, crew);
            var recovered = disk.Recovery(older.runId);
            var next = RunCheckpoint.AtEntry(5, 1, 15, crew, older.runId);
            var ahead = recovered.Save(recovered.Read(1), next);
            var bound = recovered.SaveTransferred(ahead, older);
            recovered.LoseAtFloor(bound, older.floor);
            Assert.True(ahead.SameVersion(recovered.Read(1)));
            var finished = recovered.Complete(ahead, false);
            bound = recovered.SaveTransferred(finished, older);
            recovered.LoseAtFloor(bound, 5);
            Assert.True(finished.SameVersion(recovered.Read(1)));
            Assert.Throws<IOException>(() => recovered.SaveTransferred(bound, RunCheckpoint.AtEntry(5, 1, 15, crew)));
        }

        [Test] public void FiveDistinctFragmentsOneKeyAndManualHandoff()
        {
            var world = new WorldState { phase = "Dungeon", floor = 5, items = new Relic[6] };
            var a = new CrewMember { id = "carrier" };
            int fused = 0;
            for (int i = 0; i < 6; i++) world.items[i] = new Relic { id = i + 1, active = i < 5 };
            for (int socket = 0; socket < 5; socket++)
            {
                var item = world.items[4 - socket];
                Assert.True(RelicRules.Take(a, item));
                Assert.False(RelicRules.Offer(world, a, item));
                if (socket != 0) Assert.False(RelicRules.Fuse(world, a, item, 0, ref fused));
                Assert.True(RelicRules.Fuse(world, a, item, socket, ref fused));
                Assert.False(RelicRules.Fuse(world, a, item, socket, ref fused));
                // The altar ritual, not the last socket, brings the last artifact.
                Assert.False(world.items[5].active);
            }
            Assert.AreEqual(31, fused);
            world.fusedParts = fused;
            Assert.AreEqual(RitualRules.Answer.Began, RitualRules.Begin(world, count => 0));
            for (int word = 0; word < RitualRules.Needed; word++)
                Assert.AreEqual(word + 1 < RitualRules.Needed ? RitualRules.Answer.Correct : RitualRules.Answer.Completed,
                    RitualRules.Hear(world, world.ritualWord, count => 0));
            Assert.True(world.items[5].active);
            Assert.False(world.exitOpen);
            var key = world.items[5];
            Assert.True(RelicRules.Take(a, key));
            Assert.True(RelicRules.Offer(world, a, key));
            Assert.False(RelicRules.Offer(world, a, key));
            Assert.True(world.exitOpen);
            Assert.False(key.active);
            Assert.AreEqual(0, a.held);
        }
    }
}
