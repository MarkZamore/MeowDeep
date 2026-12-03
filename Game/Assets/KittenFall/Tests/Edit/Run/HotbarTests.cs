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

        [Test] public void ThreeSlotsAreTheWholeInventory()
        {
            Assert.True(Hotbar.Put("Предмет 1"));
            Assert.True(Hotbar.Put("Предмет 2"));
            Assert.True(Hotbar.Put("Предмет 3"));
            Assert.False(Hotbar.Put("Предмет 4"));
            Assert.AreEqual("Предмет 2", Hotbar.Item(2));
            Assert.Null(Hotbar.Item(4));
        }
    }
}
