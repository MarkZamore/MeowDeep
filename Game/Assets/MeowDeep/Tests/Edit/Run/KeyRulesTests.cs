using NUnit.Framework;

namespace MeowDeep.Tests
{
    public sealed class KeyRulesTests
    {
        static WorldState Floor(int difficulty = 2) => new WorldState { phase = "Dungeon", floor = 1, difficulty = difficulty };

        [Test] public void AClosedChestShowsItsKeyOnlyOnceTheLidIsUp()
        {
            var state = Floor();
            var cat = new CrewMember { id = "cat" };
            Assert.False(KeyRules.KeyShown(state, 0, true));
            Assert.False(KeyRules.Take(state, cat, 0, true), "The key cannot be taken through the lid.");
            Assert.True(KeyRules.OpenLid(state, 0));
            Assert.False(KeyRules.OpenLid(state, 0), "The lid opens once.");
            Assert.True(KeyRules.KeyShown(state, 0, true));
            Assert.True(KeyRules.KeyShown(state, 1, false), "An open model shows its key from the start.");
            Assert.False(KeyRules.KeyShown(state, 1, true));
        }

        [Test] public void TheKeyGoesIntoAFreeQuickSlotAndThePawsWhenTheyAreEmpty()
        {
            var state = Floor();
            var cat = new CrewMember { id = "cat" };
            cat.quickSlots[0] = LootKinds.Slot(LootKinds.TestCube, "");
            KeyRules.OpenLid(state, 1);
            Assert.True(KeyRules.Take(state, cat, 1, true));
            Assert.AreEqual(KeyRules.Key(1), cat.quickSlots[1]);
            Assert.AreEqual(2, cat.selectedSlot, "Empty paws take the key.");
            Assert.AreEqual(KeyRules.Key(1), LootKinds.InPaws(cat));
            Assert.True(KeyRules.Taken(state, 1));
            Assert.False(KeyRules.KeyShown(state, 1, true), "The chest is empty now.");
            Assert.False(KeyRules.Take(state, cat, 1, true), "Each chest holds one key.");
            Assert.AreEqual("Ключ от решётки", LootKinds.Label(KeyRules.Key(1)));

            var carrier = new CrewMember { id = "carrier", held = 3 };
            KeyRules.OpenLid(state, 0);
            Assert.True(KeyRules.Take(state, carrier, 0, true));
            Assert.AreEqual(KeyRules.Key(0), carrier.quickSlots[0]);
            Assert.AreEqual(Hotbar.Hands, carrier.selectedSlot, "An artifact stays in the paws.");
        }

        [Test] public void AFullInventoryOrAFallenCatLeavesTheKeyInTheChest()
        {
            var state = Floor();
            KeyRules.OpenLid(state, 0);
            var full = new CrewMember { id = "full" };
            for (int i = 0; i < Hotbar.Size; i++) full.quickSlots[i] = LootKinds.SoulOf("x" + i);
            Assert.False(KeyRules.Take(state, full, 0, true));
            var fallen = new CrewMember { id = "fallen", hp = 0 };
            Assert.False(KeyRules.Take(state, fallen, 0, true));
            Assert.False(KeyRules.Taken(state, 0));
        }

        [Test] public void BothInsertedKeysReleaseTheLock()
        {
            var state = Floor();
            var first = new CrewMember { id = "first" };
            var second = new CrewMember { id = "second" };
            KeyRules.OpenLid(state, 0);
            KeyRules.OpenLid(state, 1);
            KeyRules.Take(state, first, 0, true);
            KeyRules.Take(state, second, 1, true);
            Assert.AreEqual(1, KeyRules.Carried(first));
            Assert.AreEqual(0, KeyRules.Insert(state, new CrewMember { id = "empty" }));

            Assert.AreEqual(1, KeyRules.Insert(state, first));
            Assert.Null(first.quickSlots[0]);
            Assert.AreEqual(Hotbar.Hands, first.selectedSlot);
            Assert.False(KeyRules.Unlocked(state));
            Assert.False(state.gateOpen, "One key does not open the gate.");

            Assert.AreEqual(1, KeyRules.Insert(state, second));
            Assert.True(KeyRules.Unlocked(state));
            Assert.False(state.gateOpen, "The key does not move the leaf.");
        }

        [TestCase(0)]
        [TestCase(1)]
        public void EitherKeyReleasesTheLockOnDifficultyOne(int chest)
        {
            var state = Floor(1);
            var cat = new CrewMember { id = "cat" };
            Assert.True(KeyRules.Take(state, cat, chest, false));
            Assert.AreEqual(1, KeyRules.Insert(state, cat));
            Assert.True(KeyRules.Unlocked(state));
            Assert.False(state.gateOpen, "The key does not move the leaf.");
        }

        [Test] public void OneCatCanCarryBothKeys()
        {
            var state = Floor();
            var cat = new CrewMember { id = "cat" };
            for (int chest = 0; chest < KeyRules.Chests; chest++)
            {
                KeyRules.OpenLid(state, chest);
                Assert.True(KeyRules.Take(state, cat, chest, true));
            }
            Assert.AreEqual(2, KeyRules.Carried(cat));
            Assert.AreEqual(2, KeyRules.Insert(state, cat));
            Assert.False(state.gateOpen, "The key does not move the leaf.");
            Assert.AreEqual(0, KeyRules.Carried(cat));
        }

        [Test] public void ALostKeyReturnsToItsOpenChest()
        {
            var state = Floor();
            var cat = new CrewMember { id = "cat" };
            Assert.True(KeyRules.Take(state, cat, 1, false));
            cat.quickSlots[0] = null;
            KeyRules.Return(state, 1);
            Assert.False(KeyRules.Taken(state, 1));
            Assert.True(KeyRules.LidOpen(state, 1));
            Assert.True(KeyRules.KeyShown(state, 1, true));
        }

        [Test] public void KeysAreFloorItems()
        {
            Assert.True(KeyRules.IsKey(KeyRules.Key(0), out int chest));
            Assert.AreEqual(0, chest);
            Assert.False(KeyRules.IsKey(LootKinds.Slot(LootKinds.GateKey, "7"), out _));
            Assert.False(KeyRules.IsKey(LootKinds.SoulOf("cat"), out _));
            Assert.True(LootKinds.FloorOnly(KeyRules.Key(1)));
            Assert.True(LootKinds.FloorOnly(LootKinds.Slot(LootKinds.TestCube, "")));
            Assert.False(LootKinds.FloorOnly(LootKinds.SoulOf("cat")));
            var kind = LootKinds.Find(LootKinds.GateKey);
            Assert.True(kind.box, "A loose key lies flat.");
            Assert.Less(kind.size.y, kind.size.x);
        }
    }
}
