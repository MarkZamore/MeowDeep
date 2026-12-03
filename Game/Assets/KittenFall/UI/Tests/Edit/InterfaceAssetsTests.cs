using System.Collections.Generic;
using NUnit.Framework;
using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Audio;

namespace MeowDeep.Tests
{
    public sealed class InterfaceAssetsTests
    {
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
        public void SoundBanksRouteToFourIndependentMixerBuses()
        {
            var mixer=Resources.Load<AudioMixer>("MeowAudio/MeowDeep");
            Assert.NotNull(mixer);
            foreach(string bus in new[]{"Music","World","Interface","Voice"})
                Assert.That(mixer.FindMatchingGroups(bus),Has.Length.EqualTo(1),bus);
            foreach(string path in new[]{"music/menu-loop","music/dungeon-loop","ambience/room-tone",
                    "sfx/step-stone-01","sfx/step-stone-02","sfx/step-stone-03","sfx/ingredient-pickup",
                    "sfx/enemy-alert","sfx/relic-bell","ui/ui-hover","ui/ui-click"})
            {
                var clip=Resources.Load<AudioClip>("MeowAudio/"+path);
                Assert.NotNull(clip,path);
                Assert.Greater(clip.length,.1f,path);
            }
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
