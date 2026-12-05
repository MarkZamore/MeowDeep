using System.Collections.Generic;
using NUnit.Framework;
using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Audio;

namespace MeowDeep.Tests
{
    public sealed class InterfaceAssetsTests
    {
        [TestCase("en")]
        [TestCase("kk")]
        public void OlderVoiceLanguagePreferencesLoadWithTheRussianModel(string language)
        {
            string profile = Path.Combine(Application.temporaryCachePath, "VoiceLocale", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(profile);
            string path = Path.Combine(profile, "settings.json");
            try
            {
                File.WriteAllText(path, JsonUtility.ToJson(new Preferences { language = language, showFps = true }));
                GameSettings.UseTestDirectory(profile);
                Assert.AreEqual(VoiceLexicon.Russian, GameSettings.Language);
                Assert.AreEqual(VoiceLexicon.Russian, GameSettings.Data.language);
                Assert.IsTrue(GameSettings.Data.showFps);
            }
            finally
            {
                GameSettings.UseTestDirectory(null);
                File.Delete(path);
                Directory.Delete(profile);
            }
        }

        [Test]
        public void NamesCountVisibleCharactersAndNormalizeBeforeSaving()
        {
            Assert.IsTrue(GameSettings.TryPlayerName("  C\u0327ат  ",out var normalized));
            Assert.AreEqual("Çат",normalized);
            string cats=string.Concat(Enumerable.Repeat("😺",32));
            Assert.IsTrue(GameSettings.TryPlayerName(cats,out _));
            Assert.IsFalse(GameSettings.TryPlayerName(cats+"😺",out _));
            string flags=string.Concat(Enumerable.Repeat("🇰🇿",32));
            Assert.IsTrue(GameSettings.TryPlayerName(flags,out _));
            Assert.IsFalse(GameSettings.TryPlayerName(flags+"а",out _));
            Assert.IsTrue(GameSettings.TryPlayerName("Котёнок :3",out _));
        }

        [TestCase(" ")]
        [TestCase("\u200B")]
        [TestCase("\u0301")]
        [TestCase("За\u202Eд")]
        [TestCase("Имя\n")]
        [TestCase("Кот\t2")]
        public void InvisibleNamesAndDisplayControlCharactersAreRejected(string name)
        {
            Assert.IsFalse(GameSettings.TryPlayerName(name,out _));
        }
        [Test]
        public void ReopeningDamagedBindingsKeepsValidChoicesAndRestoresAllControls()
        {
            var repaired=CrewControls.Repair(new[] {"Mouse5","Mouse5","invalid","Escape","W"});
            Assert.AreEqual(CrewControls.Actions.Length,repaired.Length);
            Assert.AreEqual("Mouse5",repaired[0]);
            Assert.AreEqual("W",repaired[4]);
            Assert.AreEqual(repaired.Length,new HashSet<string>(repaired).Count);
            CollectionAssert.DoesNotContain(repaired,"Escape");
            CollectionAssert.DoesNotContain(repaired,"invalid");
        }
        [Test]
        public void DefaultRadioUsesThePhysicalVKey()
        {
            var bindings=CrewControls.Repair(null);
            Assert.AreEqual("V",bindings[Array.IndexOf(CrewControls.Actions,"radio")]);
        }
        [Test]
        public void QDropsAndThrowsAndEKeepsInteracting()
        {
            var bindings=CrewControls.Repair(null);
            Assert.AreEqual("Q",bindings[Array.IndexOf(CrewControls.Actions,"drop")]);
            Assert.AreEqual(-1,Array.IndexOf(CrewControls.Actions,"throw"),"The throw shares the drop key.");
            CollectionAssert.DoesNotContain(bindings,"G");
            Assert.AreEqual("E",bindings[Array.IndexOf(CrewControls.Actions,"interact")]);
            Assert.AreEqual("B",bindings[Array.IndexOf(CrewControls.Actions,"emote")]);
            Assert.AreEqual(CrewControls.Actions.Length,CrewControls.Captions.Length);
        }
        [Test]
        public void SavedBindingsLoseTheSeparateThrowKey()
        {
            // Version 2 kept the throw on G after the paws.
            string[] second={"W","S","A","D","LeftShift","LeftCtrl","Space","E","Q","V","B","Mouse1","Mouse2","G"};
            var upgraded=CrewControls.Repair(CrewControls.Upgrade(second,2));
            Assert.AreEqual(CrewControls.Actions.Length,upgraded.Length);
            Assert.AreEqual("Q",upgraded[Array.IndexOf(CrewControls.Actions,"drop")]);
            CollectionAssert.DoesNotContain(upgraded,"G");

            // Version 1 opened the emotes with G: they move to B, and nothing takes G.
            string[] old={"W","S","A","D","LeftShift","LeftCtrl","Space","E","Q","V","G","Mouse1","Mouse2"};
            upgraded=CrewControls.Repair(CrewControls.Upgrade(old,0));
            Assert.AreEqual("B",upgraded[Array.IndexOf(CrewControls.Actions,"emote")]);
            Assert.AreEqual("E",upgraded[Array.IndexOf(CrewControls.Actions,"interact")]);
            Assert.AreEqual(upgraded.Length,new HashSet<string>(upgraded).Count);

            // Emotes the player had moved stay where they are.
            var moved=(string[])old.Clone();
            moved[Array.IndexOf(CrewControls.Actions,"emote")]="T";
            upgraded=CrewControls.Repair(CrewControls.Upgrade(moved,0));
            Assert.AreEqual("T",upgraded[Array.IndexOf(CrewControls.Actions,"emote")]);

            // Current bindings are left alone, even with the emotes on G.
            var current=CrewControls.Repair(null);
            current[Array.IndexOf(CrewControls.Actions,"emote")]="G";
            CollectionAssert.AreEqual(current,CrewControls.Upgrade(current,CrewControls.Version));
        }
        [Test]
        public void SoundBanksRouteToFourIndependentMixerBuses()
        {
            var mixer=Resources.Load<AudioMixer>("MeowAudio/MeowDeep");
            Assert.NotNull(mixer);
            foreach(string bus in new[]{"Music","World","Interface","Voice"})
                Assert.That(mixer.FindMatchingGroups(bus),Has.Length.EqualTo(1),bus);
            foreach(string path in new[]{"music/menu-loop","music/dungeon-loop","ambience/room-tone",
                    "sfx/step-stone-01","sfx/step-stone-02","sfx/step-stone-03","sfx/ingredient-pickup",
                    "sfx/enemy-step-01","sfx/enemy-step-02","sfx/enemy-step-03","sfx/item-thud","sfx/door-break",
                    "sfx/enemy-alert","sfx/relic-bell","ui/ui-hover","ui/ui-click",
                    "sfx/sneak-step-01","sfx/sneak-step-02","sfx/sneak-step-03","sfx/cat-hurt","sfx/enemy-hit",
                    "sfx/chest-open","sfx/door-creak","ui/ui-purchase","sfx/key-found","sfx/prop-drag","sfx/item-equip","sfx/paw-reach",
                    "sfx/prop-fall","ui/ui-trail"})
            {
                var clip=Resources.Load<AudioClip>("MeowAudio/"+path);
                Assert.NotNull(clip,path);
                Assert.Greater(clip.length,.1f,path);
            }
            // The carried bell rings every 1.1 s, and each ring restarts the clip.
            Assert.Less(Resources.Load<AudioClip>("MeowAudio/sfx/relic-bell").length,1.1f);
        }
        [TestCase(0f,0f,1f,0f,0f,0f)]
        [TestCase(0f,180f,0f,0f,1f,0f)]
        [TestCase(0f,90f,0f,1f,0f,0f)]
        [TestCase(0f,-90f,0f,0f,0f,1f)]
        [TestCase(90f,0f,0f,0f,0f,1f)]
        [TestCase(90f,90f,1f,0f,0f,0f)]
        public void DamageFrameLightsOnlyTheSideTheHitCameFrom(float yaw,float attackerBearing,float top,float right,float bottom,float left)
        {
            // The attacker stands at attackerBearing (world degrees) from the victim; the push points away from it.
            var toAttacker=Quaternion.Euler(0,attackerBearing,0)*Vector3.forward;
            var member=new CrewMember {yaw=yaw,hitDirection=-toAttacker};
            var edges=GameScreen.HurtEdges(GameScreen.HitAngle(member));
            Assert.AreEqual(top,edges.x,.001f,"top");
            Assert.AreEqual(right,edges.y,.001f,"right");
            Assert.AreEqual(bottom,edges.z,.001f,"bottom");
            Assert.AreEqual(left,edges.w,.001f,"left");
        }
        [Test]
        public void DiagonalHitFadesIntoTheTwoNeighbouringEdges()
        {
            var edges=GameScreen.HurtEdges(135);
            Assert.AreEqual(0,edges.x,.001f);
            Assert.AreEqual(1,edges.y,.001f);
            Assert.AreEqual(1,edges.z,.001f);
            Assert.AreEqual(0,edges.w,.001f);
        }
    }
}
