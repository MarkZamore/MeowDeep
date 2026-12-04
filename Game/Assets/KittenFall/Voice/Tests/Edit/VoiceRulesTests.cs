using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace MeowDeep.Tests
{
    public sealed class VoiceRulesTests
    {
        static List<HeardWord> Heard(params (string word, float confidence)[] words) =>
            words.Select(w => new HeardWord(w.word, w.confidence)).ToList();

        [TestCase("ru", "открой", VoiceCommand.Open)]
        [TestCase("ru", "Ну открой уже!", VoiceCommand.Open)]
        [TestCase("ru", "погаси свет", VoiceCommand.Dark)]
        [TestCase("ru", "выключи свет", VoiceCommand.Dark)]
        [TestCase("ru", "включи свет", VoiceCommand.Light)]
        [TestCase("ru", "стой", VoiceCommand.Stop)]
        [TestCase("en", "lights off", VoiceCommand.Dark)]
        [TestCase("en", "please shut it", VoiceCommand.Close)]
        [TestCase("kk", "есікті аш", VoiceCommand.Open)]
        [TestCase("kk", "қараңғы", VoiceCommand.Dark)]
        [TestCase("ru", "переключи рычаг", VoiceCommand.Pull)]
        [TestCase("ru", "дёрни", VoiceCommand.Pull)]
        [TestCase("ru", "дерни", VoiceCommand.Pull)]
        [TestCase("en", "pull the lever", VoiceCommand.Pull)]
        [TestCase("kk", "тұтқаны тарт", VoiceCommand.Pull)]
        [TestCase("ru", "где ключ", VoiceCommand.None)]
        [TestCase("en", "открой", VoiceCommand.None)]
        public void TextMatchesTheLongestPhraseOfTheChosenLanguage(string language, string text, VoiceCommand expected)
        {
            Assert.AreEqual(expected, VoiceLexicon.Match(language, text, out _));
        }

        [Test]
        public void EveryWordOfAPhraseNeedsConfidence()
        {
            var command = VoiceLexicon.Match("ru", Heard(("открой", .9f)), VoiceRules.MinConfidence, out var phrase, out var confidence);
            Assert.AreEqual(VoiceCommand.Open, command);
            Assert.AreEqual("открой", phrase);
            Assert.AreEqual(.9f, confidence, 1e-5f);
            Assert.AreEqual(VoiceCommand.None, VoiceLexicon.Match("ru", Heard(("открой", .6f)), VoiceRules.MinConfidence, out _, out _));
            // An unsure "выключи" must not leave "свет" to turn the light on.
            Assert.AreEqual(VoiceCommand.None,
                VoiceLexicon.Match("ru", Heard(("выключи", .5f), ("свет", .99f)), VoiceRules.MinConfidence, out _, out _));
            // The first confident command of an utterance wins.
            Assert.AreEqual(VoiceCommand.Close,
                VoiceLexicon.Match("ru", Heard(("давай", 1), ("закрой", .95f), ("открой", 1)), VoiceRules.MinConfidence, out _, out _));
        }

        [Test]
        public void GrammarKeepsOnlyWordsTheModelKnowsAndEndsWithUnknown()
        {
            string all = VoiceLexicon.Grammar("ru", null, out int phrases);
            Assert.AreEqual(VoiceLexicon.All().Sum(c => VoiceLexicon.Phrases(c, "ru").Length), phrases);
            StringAssert.StartsWith("[\"", all);
            StringAssert.EndsWith(",\"[unk]\"]", all);
            StringAssert.Contains("\"погаси свет\"", all);
            StringAssert.Contains("\"где\"", all);

            string partial = VoiceLexicon.Grammar("ru", word => word != "свет", out int fewer);
            Assert.Less(fewer, phrases);
            StringAssert.DoesNotContain("свет", partial);
            StringAssert.Contains("\"погаси\"", partial);
        }

        [Test]
        public void EveryLanguageNamesEveryCommand()
        {
            foreach (var language in VoiceLexicon.Languages)
                foreach (var command in VoiceLexicon.All())
                {
                    Assert.IsNotEmpty(VoiceLexicon.Phrases(command, language), $"{language} {command}");
                    Assert.IsNotEmpty(VoiceLexicon.Caption(command, language), $"{language} {command}");
                }
            Assert.AreEqual("ru", VoiceLexicon.Resolve("de"));
            Assert.AreEqual("en", VoiceLexicon.Next("ru"));
            Assert.AreEqual("ru", VoiceLexicon.Next("kk"));
        }

        [Test]
        public void OppositeWordsComeInPairs()
        {
            Assert.AreEqual(VoiceCommand.Close, VoiceLexicon.Opposite(VoiceCommand.Open));
            Assert.AreEqual(VoiceCommand.Open, VoiceLexicon.Opposite(VoiceCommand.Close));
            Assert.AreEqual(VoiceCommand.Lower, VoiceLexicon.Opposite(VoiceCommand.Raise));
            Assert.AreEqual(VoiceCommand.Light, VoiceLexicon.Opposite(VoiceCommand.Dark));
            Assert.AreEqual(VoiceCommand.None, VoiceLexicon.Opposite(VoiceCommand.Pull));
            Assert.AreEqual(VoiceCommand.None, VoiceLexicon.Opposite(VoiceCommand.None));
        }

        [Test]
        public void AVoiceLockedDoorOpensOnlyWhenReadyAndToldTo()
        {
            Assert.IsFalse(VoiceRules.LockedDoorOpen(true, false, false, false, false), "ready but silent");
            Assert.IsFalse(VoiceRules.LockedDoorOpen(false, false, false, true, false), "spoken but not ready");
            Assert.IsTrue(VoiceRules.LockedDoorOpen(true, false, false, true, false));
            Assert.IsTrue(VoiceRules.LockedDoorOpen(true, true, false, false, false), "stays open while ready");
            Assert.IsFalse(VoiceRules.LockedDoorOpen(false, true, false, false, false), "closes when the lever goes back");
            Assert.IsFalse(VoiceRules.LockedDoorOpen(true, true, false, false, true), "closes on the opposite word");
            Assert.IsTrue(VoiceRules.LockedDoorOpen(false, true, true, false, true), "a door that stays open stays open");
        }

        [Test]
        public void QuietSpeechStaysSilentAndAShoutCarriesFurthest()
        {
            Assert.AreEqual(-20f, VoiceRules.Decibels(.1f), 1e-3f);
            Assert.AreEqual(0f, VoiceRules.Loudness(-60));
            Assert.AreEqual(1f, VoiceRules.Loudness(-6));
            Assert.AreEqual(0f, VoiceRules.NoiseRadius(.29f));
            Assert.AreEqual(0f, VoiceRules.NoiseRadius(float.NaN));
            Assert.AreEqual(VoiceRules.WhisperRadius, VoiceRules.NoiseRadius(VoiceRules.QuietLoudness), 1e-4f);
            Assert.AreEqual(VoiceRules.ShoutRadius, VoiceRules.NoiseRadius(1), 1e-4f);
            Assert.Less(VoiceRules.NoiseRadius(.5f), VoiceRules.NoiseRadius(.8f));
        }

        [Test]
        public void ACommandReachesWhatTheCatFacesNearby()
        {
            Vector3 eyes = Vector3.up, look = Vector3.forward;
            float ahead = VoiceRules.Score(eyes, look, eyes + Vector3.forward * 3);
            float aside = VoiceRules.Score(eyes, look, eyes + new Vector3(2, 0, 2.2f));
            Assert.Less(ahead, aside);
            Assert.IsTrue(float.IsPositiveInfinity(VoiceRules.Score(eyes, look, eyes + Vector3.forward * 8)));
            Assert.IsTrue(float.IsPositiveInfinity(VoiceRules.Score(eyes, look, eyes + Vector3.back * 4)));
            // Right beside the cat, a door answers even when it is out of view.
            Assert.IsFalse(float.IsPositiveInfinity(VoiceRules.Score(eyes, look, eyes + Vector3.back * 2)));
        }

        [Test]
        public void ASwitchTurnsOnlyTowardsTheOtherState()
        {
            var body = new GameObject("Switch");
            try
            {
                var lamp = body.AddComponent<VoiceSwitch>();
                lamp.index = 2;
                lamp.startsOn = true;
                var state = new WorldState();
                Assert.IsTrue(lamp.IsOn(state));
                Assert.IsFalse(lamp.Accepts(state, VoiceCommand.Light));
                Assert.IsTrue(lamp.Accepts(state, VoiceCommand.Dark));
                lamp.Obey(state, VoiceCommand.Dark, null);
                Assert.AreEqual(1 << 2, state.voiceSwitches);
                Assert.IsFalse(lamp.IsOn(state));
                lamp.Obey(state, VoiceCommand.Dark, null);
                Assert.AreEqual(1 << 2, state.voiceSwitches);
                lamp.toggleCommand = VoiceCommand.Meow;
                lamp.Obey(state, VoiceCommand.Meow, null);
                Assert.IsTrue(lamp.IsOn(state));
                Assert.IsFalse(lamp.Accepts(state, VoiceCommand.Open));
            }
            finally { Object.DestroyImmediate(body); }
        }

        [Test]
        public void TheFloorGateRisesByVoiceOnlyOnceBothKeysAreInIt()
        {
            var body = new GameObject("Gate");
            try
            {
                var gate = body.AddComponent<FloorDoor>();
                gate.gate = true;
                var floor = new WorldState { phase = "Dungeon", difficulty = 2 };
                Assert.IsFalse(gate.Accepts(floor, VoiceCommand.Open));
                floor.keyChests = KeyRules.Both;
                Assert.IsFalse(gate.Accepts(floor, VoiceCommand.Open), "Keys taken from the chests are not in the gate yet.");
                floor.gateKeys = 1;
                Assert.IsFalse(gate.Accepts(floor, VoiceCommand.Open));
                floor.gateKeys = KeyRules.Both;
                Assert.IsTrue(gate.Accepts(floor, VoiceCommand.Raise));
                Assert.IsFalse(gate.Accepts(floor, VoiceCommand.Light));
                var room = new WorldState { phase = VoiceRoom.Phase };
                Assert.IsTrue(gate.Accepts(room, VoiceCommand.Open));
                gate.Obey(room, VoiceCommand.Open, null);
                Assert.IsTrue(room.gateOpen);
                Assert.IsFalse(gate.Accepts(room, VoiceCommand.Raise));

                var door = body.AddComponent<FloorDoor>();
                door.index = 4;
                Assert.IsTrue(door.Accepts(room, VoiceCommand.Open));
                Assert.IsFalse(door.Accepts(room, VoiceCommand.Raise));
            }
            finally { Object.DestroyImmediate(body); }
        }
    }
}
