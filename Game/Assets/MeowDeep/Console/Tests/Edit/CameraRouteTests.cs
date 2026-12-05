using NUnit.Framework;
using UnityEngine;

namespace MeowDeep.Tests
{
    public class CameraRouteTests
    {
        static ShotMark At(string name, Vector3 p) =>
            new ShotMark { name = name, position = p, rotation = Quaternion.identity, fov = 70 };

        [TestCase("Сцена_05-A", true)]
        [TestCase("..", false)]
        [TestCase("../clip", false)]
        [TestCase("take 1", false)]
        [TestCase("", false)]
        public void NamesAreSafePathComponents(string name, bool allowed)
            => Assert.That(CameraRoute.ValidName(name), Is.EqualTo(allowed));

        [Test]
        public void NamesStopAtForty()
        {
            Assert.IsTrue(CameraRoute.ValidName(new string('a', 40)));
            Assert.IsFalse(CameraRoute.ValidName(new string('a', 41)));
        }

        [Test]
        public void ShotInterpolatesThroughBothEndsAndMiddleMark()
        {
            var path = new[]{ At("A", Vector3.zero), At("B", Vector3.forward), At("C", Vector3.right) };
            for (var i = 0; i < path.Length; i++)
            {
                CameraRoute.Sample(path, i / 2f, out var p, out var rotation, out var fov);
                Assert.That(Vector3.Distance(p, path[i].position), Is.LessThan(.0001f));
                Assert.That(rotation, Is.EqualTo(Quaternion.identity));
                Assert.That(fov, Is.EqualTo(70f));
            }
        }

        [Test]
        public void LoadedRouteMustMatchLayoutAndReferenceExistingUniqueMarks()
        {
            var route = new CameraRoute { layout = "Floor4/x", lastPath = new[] {"A","B"} };
            route.marks.Add(At("A", Vector3.zero));
            Assert.IsFalse(route.IsValid("Floor4/x"));
            route.marks.Add(At("B", Vector3.right));
            Assert.IsFalse(route.IsValid("Floor4/other"));
            Assert.IsTrue(route.IsValid("Floor4/x"));
            route.marks.Add(At("a", Vector3.up));
            Assert.IsFalse(route.IsValid("Floor4/x"));
        }
    }
}
