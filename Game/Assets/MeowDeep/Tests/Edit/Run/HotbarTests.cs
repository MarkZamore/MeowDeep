using NUnit.Framework;

namespace MeowDeep.Tests
{
    public sealed class HotbarTests
    {
        [SetUp, TearDown] public void Empty() => Hotbar.Clear();

        [Test] public void SameKeyReturnsToHands()
        {
            var cat = new CrewMember { id = "cat" };
            Assert.True(Hotbar.Select(2, cat));
            Assert.AreEqual(2, Hotbar.Selected);
            Assert.True(Hotbar.Select(3, cat));
            Assert.AreEqual(3, Hotbar.Selected);
            Assert.True(Hotbar.Select(3, cat));
            Assert.AreEqual(Hotbar.Hands, Hotbar.Selected);
        }

        [Test] public void ArtifactKeepsTheHands()
        {
            var cat = new CrewMember { id = "cat" };
            Assert.True(Hotbar.Select(1, cat));
            cat.held = 3;
            Hotbar.Sync(cat);
            Assert.AreEqual(Hotbar.Hands, Hotbar.Selected);
            Assert.False(Hotbar.Select(2, cat));
            Assert.AreEqual(Hotbar.Hands, Hotbar.Selected);
        }

        [Test] public void PawsAreEmptyOnlyWithoutAnArtifactOrASelectedItem()
        {
            var cat = new CrewMember { id = "cat" };
            cat.quickSlots[1] = LootKinds.Slot(LootKinds.TestCube, "");
            Assert.True(LootKinds.PawsEmpty(cat), "An item in the grid leaves the paws free.");
            cat.selectedSlot = 2;
            Assert.False(LootKinds.PawsEmpty(cat), "The selected item is in the paws.");
            cat.selectedSlot = 3;
            Assert.True(LootKinds.PawsEmpty(cat), "An empty selected slot holds nothing.");
            cat.selectedSlot = Hotbar.Hands;
            cat.held = 2;
            Assert.False(LootKinds.PawsEmpty(cat), "An artifact fills the paws.");
        }

        [Test] public void TheTestCubeIsAnItemThatStaysInTheLobby()
        {
            string cube = LootKinds.Slot(LootKinds.TestCube, "");
            Assert.True(LootKinds.Parse(cube, out var kind, out _));
            Assert.True(LootKinds.Find(kind).box);
            Assert.True(LootKinds.LobbyOnly(cube));
            Assert.False(LootKinds.LobbyOnly(LootKinds.SoulOf("cat")));
            Assert.AreEqual("Тестовый куб", LootKinds.Label(cube));
        }

        [Test] public void ThreeSlotsAreTheWholeInventory()
        {
            Assert.True(Hotbar.Put("Предмет 1"));
            Assert.True(Hotbar.Put("Предмет 2"));
            Assert.True(Hotbar.Put("Предмет 3"));
            Assert.False(Hotbar.Put("Предмет 4"));
            Assert.AreEqual("Предмет 2", Hotbar.Item(2));
            Assert.Null(Hotbar.Item(4));
        }

        [Test] public void LanternWearFollowsTheItemAndPausesInsideTheInventory()
        {
            const float tick = .02f;
            var cat = new CrewMember { selectedSlot = 1 };
            cat.quickSlots[0] = LootKinds.Slot(LootKinds.Lantern, "");
            var state = new WorldState { crew = new[] { cat } };
            Assert.False(Expedition.WearLanterns(state, tick));
            Assert.True(LootKinds.TryDurability(cat.quickSlots[0], out int remaining, out int maximum));
            Assert.AreEqual(maximum - 2, remaining, "Old saves with empty tags start at full charge.");

            cat.quickSlots[0] = LootKinds.Slot(LootKinds.Lantern, "4");
            cat.selectedSlot = Hotbar.Hands;
            Assert.False(Expedition.WearLanterns(state, tick));
            Assert.AreEqual("lantern:4", cat.quickSlots[0]);
            Assert.True(LootKinds.Parse(cat.quickSlots[0], out var kind, out var tag));
            var dropped = new Loot { kind = kind, tag = tag, loose = true };
            state.loot = new[] { dropped };
            cat.quickSlots[0] = null;
            Assert.False(Expedition.WearLanterns(state, tick));
            Assert.AreEqual("2", dropped.tag);
            cat.quickSlots[0] = LootKinds.Slot(dropped.kind, dropped.tag);
            cat.selectedSlot = 1;
            state.loot = new[] { new Loot { kind = LootKinds.Lantern, tag = "1" }, new Loot { kind = LootKinds.Potion } };
            Assert.True(Expedition.WearLanterns(state, tick));
            Assert.That(cat.quickSlots[0], Is.Null);
            Assert.AreEqual(Hotbar.Hands, cat.selectedSlot);
            Assert.AreEqual(1, state.loot.Length);
            Assert.AreEqual(LootKinds.Potion, state.loot[0].kind);
        }
    }
}
