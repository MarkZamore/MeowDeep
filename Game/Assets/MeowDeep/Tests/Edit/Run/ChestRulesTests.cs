using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace MeowDeep.Tests
{
    public class ChestRulesTests
    {
        [Test]
        public void TwoOpensOfTheSameChestPayOnlyTheFirstPlayer()
        {
            var state = new WorldState();
            ChestRules.Layout(state, ChestRules.PerFloor);
            var first = new CrewMember { id = "first", hp = 100 };
            var second = new CrewMember { id = "second", hp = 100 };
            Assert.True(ChestRules.Open(state, first, 1, null));
            Assert.False(ChestRules.Open(state, second, 1, null));
            Assert.AreEqual(1, first.coins + (ChestRules.AvailableGear(state, 1) == null ? 0 : 1));
            Assert.AreEqual(0, second.coins);
            Assert.AreEqual(2, state.openedChests);
        }

        [Test]
        public void MimicOpensWhenAwakeAndNeverPays()
        {
            var state = new WorldState { mimicChestIndex = 2 };
            ChestRules.Layout(state, ChestRules.PerFloor);
            var player = new CrewMember { id = "opener", hp = 100 };
            Assert.False(ChestRules.Open(state, player, 2, _ => false));
            Assert.AreEqual(0, state.openedChests);
            Assert.True(ChestRules.Open(state, player, 2, id => id == player.id));
            Assert.False(ChestRules.Open(state, player, 2, null));
            Assert.AreEqual(4, state.openedChests);
            Assert.Zero(player.coins);
            Assert.False(state.chestGearFound);
        }

        [Test]
        public void EverySeedHasTwoDistinctKeyChestsAndDoesNotUseTheMimic()
        {
            var layouts = new HashSet<int>();
            for (int seed = 0; seed < 120; seed++)
            {
                var state = new WorldState { floor = 2 + seed % 4, difficulty = 2, runId = seed.ToString(), mimicChestIndex = seed % 5 - 1 };
                ChestRules.Layout(state, ChestRules.PerFloor);
                var keys = Enumerable.Range(0, ChestRules.PerFloor).Select(i => ChestRules.KeyAt(state, i));
                CollectionAssert.AreEqual(new[] { 0, 1 }, keys.Where(key => key >= 0));
                Assert.AreEqual(-1, ChestRules.KeyAt(state, state.mimicChestIndex));
                int mask = state.keyChestMask;
                layouts.Add(mask);
                ChestRules.Layout(state, ChestRules.PerFloor);
                Assert.AreEqual(mask, state.keyChestMask);
            }
            Assert.AreEqual(6, layouts.Count);
        }

        [Test]
        public void DifficultyOneHasOneRealKeyAndScrollWrapsInBothDirections()
        {
            for (int mimic = -1; mimic < ChestRules.PerFloor; mimic++)
            {
                var state = new WorldState { floor = 4, difficulty = 1, mimicChestIndex = mimic };
                ChestRules.Layout(state, ChestRules.PerFloor);
                Assert.That(Enumerable.Range(0, ChestRules.PerFloor).Count(i => ChestRules.KeyAt(state, i) >= 0), Is.EqualTo(1));
                Assert.AreEqual(-1, ChestRules.KeyAt(state, mimic));
            }
            Assert.AreEqual(1, Hotbar.ScrollFrom(Hotbar.Hands, 1));
            Assert.AreEqual(3, Hotbar.ScrollFrom(Hotbar.Hands, -1));
            Assert.AreEqual(1, Hotbar.ScrollFrom(3, 1));
            Assert.AreEqual(3, Hotbar.ScrollFrom(1, -1));
        }

        [Test]
        public void CoinsAreTheUsualRewardAndAllShopItemsCanDrop()
        {
            var gearKinds = new HashSet<string>();
            var actor = new CrewMember();
            for (int seed = 0; seed < 250; seed++)
            {
                var state = new WorldState { floor = 1 + seed % 3, runId = seed.ToString() };
                ChestRules.Layout(state, ChestRules.PerFloor);
                for (int i = 0; i < ChestRules.PerFloor; i++)
                {
                    Assert.True(ChestRules.Open(state, actor, i, null));
                    if (ChestRules.AvailableGear(state, i) is { } kind) gearKinds.Add(kind);
                }
            }
            Assert.That(actor.coins, Is.InRange(850, 950));
            CollectionAssert.AreEquivalent(ShopCatalog.Items.Select(item => item.kind), gearKinds);
        }

        [Test]
        public void ARequiredChestPaysTheRunGuaranteeAndGearWaitsForAnEmptySlot()
        {
            var actor = new CrewMember { id = "cat" };
            var entry = RunCheckpoint.AtEntry(4, 1, 7, new[] { actor });
            var state = new WorldState { floor = 4, mimicChestIndex = 0, chestGearFound = entry.chestGearFound };
            ChestRules.Layout(state, ChestRules.PerFloor);
            Assert.True(ChestRules.Open(state, actor, 0, _ => true));
            Assert.False(state.chestGearFound);
            int chest = Enumerable.Range(1, 3).Single(i => ChestRules.KeyAt(state, i) == 0);
            Assert.True(ChestRules.Open(state, actor, chest, null));
            Assert.True(state.chestGearFound);
            string kind = ChestRules.AvailableGear(state, chest);
            Assert.NotNull(kind);
            Assert.True(KeyRules.KeyShown(state, 0, true));
            for (int slot = 0; slot < Hotbar.Size; slot++) actor.quickSlots[slot] = LootKinds.Slot(LootKinds.Club, "");
            Assert.False(ChestRules.ClaimGear(state, actor, chest));
            Assert.AreEqual(kind, ChestRules.AvailableGear(state, chest));
            actor.quickSlots[0] = null;
            Assert.True(ChestRules.ClaimGear(state, actor, chest));
            Assert.False(ChestRules.ClaimGear(state, actor, chest));
            Assert.AreEqual(LootKinds.Slot(kind, ""), actor.quickSlots[0]);

            entry.chestGearFound = state.chestGearFound;
            Assert.True(JsonUtility.FromJson<RunCheckpoint>(JsonUtility.ToJson(entry)).chestGearFound);
            ChestRules.Layout(state, ChestRules.PerFloor);
            Assert.True(state.chestGearFound, "A new floor keeps the expedition's drop history.");
        }
    }
}
