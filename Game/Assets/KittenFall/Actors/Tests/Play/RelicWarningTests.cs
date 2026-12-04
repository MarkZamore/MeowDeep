#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace MeowDeep.Tests
{
    public sealed class RelicWarningTests
    {
        string profile;
        bool encountersDisabled;

        [UnityTest, Timeout(90000)]
        public IEnumerator HeldRelicsWarnBeforeDamageAndBlindness()
        {
            profile = Path.Combine(Application.temporaryCachePath, "MeowDeep-relics-" + Guid.NewGuid().ToString("N"));
            GameSettings.UseTestDirectory(profile);
            RunStore.TestUserDataOverride = profile;
            encountersDisabled = EncounterRules.TestDisabled;
            EncounterRules.TestDisabled = true;

            yield return SceneManager.LoadSceneAsync("Menu");
            var game = Expedition.I;
            game.Leave();
            yield return SceneManager.LoadSceneAsync("Floor5");
            var cat = game.State.Find(game.LocalId);
            var views = WorldMap.Current.GetComponent<WorldDisplay>().items;
            Assert.True(game.IsSolo);

            int health = cat.hp;
            float furnaceEmission = Emission(views[0]);
            Assert.True(RelicRules.Take(cat, game.State.items[0]));
            yield return new WaitUntil(() => cat.carryElapsed >= 5.4f);
            Assert.That(Emission(views[0]), Is.GreaterThan(furnaceEmission * 1.5f));
            Assert.AreEqual(health, cat.hp);
            yield return new WaitUntil(() => cat.hp < health);
            yield return null;
            Assert.AreEqual(health - 10, cat.hp);
            Assert.That(Emission(views[0]), Is.EqualTo(furnaceEmission).Within(.001f));
            game.Drop(cat.id);

            float eyeEmission = Emission(views[4]);
            Assert.True(RelicRules.Take(cat, game.State.items[4]));
            float eyeTakenAt = Time.fixedTime;
            yield return new WaitUntil(() => cat.carryElapsed >= 5.25f);
            Assert.That(Emission(views[4]), Is.GreaterThan(eyeEmission * 1.5f));
            yield return new WaitUntil(() => cat.carryElapsed >= 5.5f);
            Assert.That(Emission(views[4]), Is.LessThan(eyeEmission * 1.3f));
            yield return new WaitUntil(() => cat.carryElapsed >= 5.75f);
            Assert.That(Emission(views[4]), Is.GreaterThan(eyeEmission * 1.5f));
            Assert.Zero(cat.flash);
            yield return new WaitUntil(() => cat.flash > 0f);
            Assert.That(Time.fixedTime - eyeTakenAt - cat.carryElapsed, Is.EqualTo(6f).Within(.05f));
            Assert.That(cat.flash + cat.carryElapsed, Is.EqualTo(2f).Within(.05f));
            yield return new WaitUntil(() => cat.flash <= 0f);
            Assert.That(cat.carryElapsed, Is.EqualTo(2f).Within(.15f));

            yield return new WaitUntil(() => cat.carryElapsed >= 5.25f);
            Assert.That(Emission(views[4]), Is.GreaterThan(eyeEmission * 1.5f));
            Assert.Zero(cat.flash);
            game.Drop(cat.id);
            yield return null;
            Assert.Zero(cat.held);
            Assert.That(Emission(views[4]), Is.EqualTo(eyeEmission).Within(.001f));
        }

        static float Emission(GameObject view)
        {
            int property = Shader.PropertyToID("_EmissionColor");
            var block = new MaterialPropertyBlock();
            foreach (var renderer in view.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                for (int slot = 0; slot < materials.Length; slot++)
                {
                    var material = materials[slot];
                    if (!material || !material.IsKeywordEnabled("_EMISSION")) continue;
                    renderer.GetPropertyBlock(block, slot);
                    return block.isEmpty ? material.GetColor(property).maxColorComponent : block.GetColor(property).maxColorComponent;
                }
            }
            Assert.Fail(view.name + " needs an emissive material to show the warning.");
            return 0f;
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            if (Expedition.I) Expedition.I.Leave();
            yield return null;
            EncounterRules.TestDisabled = encountersDisabled;
            RunStore.TestUserDataOverride = null;
            GameSettings.UseTestDirectory(null);
            if (Directory.Exists(profile)) Directory.Delete(profile, true);
        }
    }
}
#endif
