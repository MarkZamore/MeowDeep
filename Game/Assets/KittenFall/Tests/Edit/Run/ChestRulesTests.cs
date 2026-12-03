using NUnit.Framework;

namespace MeowDeep.Tests
{
    public class ChestRulesTests
    {
        [Test]
        public void TwoOpensOfTheSameChestPayOnlyTheFirstPlayer()
        {
            var state = new WorldState();
            var first = new CrewMember { id = "first", hp = 100 };
            var second = new CrewMember { id = "second", hp = 100 };
            Assert.True(ExpeditionChest.Open(state, first, 1, 4, null));
            Assert.False(ExpeditionChest.Open(state, second, 1, 4, null));
            Assert.AreEqual(1, first.coins);
            Assert.AreEqual(0, second.coins);
            Assert.AreEqual(2, state.openedChests);
        }

        [Test]
        public void MimicOpensWhenAwakeAndNeverPays()
        {
            var state = new WorldState { mimicChestIndex = 2 };
            var player = new CrewMember { id = "opener", hp = 100 };
            Assert.False(ExpeditionChest.Open(state, player, 2, 4, _ => false));
            Assert.AreEqual(0, state.openedChests);
            Assert.True(ExpeditionChest.Open(state, player, 2, 4, id => id == player.id));
            Assert.False(ExpeditionChest.Open(state, player, 2, 4, null));
            Assert.AreEqual(4, state.openedChests);
            Assert.Zero(player.coins);
        }
    }
}
