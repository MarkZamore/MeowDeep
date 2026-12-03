using System.Collections.Generic;
using NUnit.Framework;
using System;
using UnityEngine;
using UnityEngine.Audio;

namespace MeowDeep.Tests
{
    public sealed class InterfaceAssetsTests
    {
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
    }
}
