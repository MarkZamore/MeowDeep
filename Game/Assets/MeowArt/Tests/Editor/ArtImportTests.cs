using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace MeowDeep.Tests
{
    public sealed class ArtImportTests
    {
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        public void FloorFbxRetainsEveryModuleAndItsPaintedSurfaces(int floor)
        {
            string path = $"Assets/Textures/Meowdeep/Meowdeep_Stage{floor:00}.fbx";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(model, path);
            var filters = model.GetComponentsInChildren<MeshFilter>(true);
            CollectionAssert.AreEquivalent(new[] { "Tile", "Wall", "Ceiling", "Prop", "Lamp", "Table" },
                filters.Select(filter => filter.name));
            foreach (var filter in filters)
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                Assert.IsNotNull(renderer, filter.name);
                Assert.Greater(renderer.sharedMaterials.Length, 0, filter.name);
                foreach (var surface in renderer.sharedMaterials)
                {
                    Assert.IsNotNull(surface, filter.name);
                    StringAssert.StartsWith("Assets/MeowArt/Materials/", AssetDatabase.GetAssetPath(surface));
                    Assert.AreEqual("Universal Render Pipeline/Lit", surface.shader.name);
                    Assert.IsNotNull(surface.GetTexture("_BaseMap"), surface.name);
                }
            }
        }

        [TestCase("Wayfarer")]
        [TestCase("Watcher")]
        public void IdleAndLocomotionLoopWhileReactionsCanEnd(string name)
        {
            string path = $"Assets/MeowArt/Models/{name}.fbx";
            var expected = new Dictionary<string, bool>
            {
                { "Idle", true }, { "Walk", true }, { "Run", true }, { "Crouch", true },
                { "Hold", true }, { "Joy", false }, { "Sorrow", false }
            };
            var takes = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .Where(clip => !clip.name.StartsWith("__")).ToArray();
            Assert.AreEqual(expected.Count, takes.Length, path);
            foreach (var clip in takes)
            {
                string take = clip.name.Split('|').Last();
                Assert.IsTrue(expected.TryGetValue(take, out bool loop), take);
                Assert.AreEqual(loop, AnimationUtility.GetAnimationClipSettings(clip).loopTime, take);
            }
        }
    }
}
