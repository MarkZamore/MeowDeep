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
            // The commands, then the start word and the ten words of the altar ritual.
            Assert.AreEqual(VoiceLexicon.All().Sum(c => VoiceLexicon.Phrases(c, "ru").Length) + RitualRules.WordCount + 1, phrases);
            StringAssert.Contains("\"старт\"", all);
            StringAssert.Contains("\"резонанс\"", all);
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
        public void TheAltarHearsItsWordsAndAnUnsureWordIsAStumble()
        {
            float sure = VoiceRules.RitualConfidence;
            Assert.AreEqual(VoiceCommand.Begin, VoiceLexicon.MatchRitual("ru", Heard(("старт", .95f)), sure));
            Assert.AreEqual(VoiceCommand.Word1, VoiceLexicon.MatchRitual("ru", Heard(("ну", 1), ("связь", .9f)), sure));
            Assert.AreEqual(VoiceCommand.Word10, VoiceLexicon.MatchRitual("ru", Heard(("резонанс", 1)), sure));
            Assert.AreEqual(VoiceCommand.Word3, VoiceLexicon.MatchRitual("en", Heard(("knot", 1)), sure));
            Assert.AreEqual(VoiceCommand.Word9, VoiceLexicon.MatchRitual("kk", Heard(("ілініс", 1)), sure));
            Assert.AreEqual(VoiceCommand.Stumble, VoiceLexicon.MatchRitual("ru", Heard(("единство", .4f)), sure));
            // A word said a little unclearly still counts: the ritual is kinder than a command.
            Assert.AreEqual(VoiceCommand.Word2, VoiceLexicon.MatchRitual("ru", Heard(("единство", .7f)), sure));
            Assert.Less(VoiceRules.RitualConfidence, VoiceRules.MinConfidence);
            // An unsure start word or plain talk does nothing.
            Assert.AreEqual(VoiceCommand.None, VoiceLexicon.MatchRitual("ru", Heard(("старт", .4f)), sure));
            Assert.AreEqual(VoiceCommand.None, VoiceLexicon.MatchRitual("ru", Heard(("где", 1), ("ключ", 1)), sure));
            Assert.AreEqual(VoiceCommand.None, VoiceLexicon.MatchRitual("en", Heard(("связь", 1)), sure));
            Assert.AreEqual(VoiceCommand.None, VoiceLexicon.Match("ru", Heard(("связь", 1)), sure, out _, out _));
            Assert.AreEqual(VoiceCommand.None, VoiceLexicon.Match("ru", "старт", out _));
        }

        [TestCase("старт", VoiceCommand.Begin)]
        [TestCase("  Старт! ", VoiceCommand.Begin)]
        [TestCase("start", VoiceCommand.Begin)]
        [TestCase("СВЯЗЬ", VoiceCommand.Word1)]
        [TestCase("сплетение", VoiceCommand.Word5)]
        [TestCase("Resonance.", VoiceCommand.Word10)]
        [TestCase("бірлік", VoiceCommand.Word2)]
        [TestCase("сплетенние", VoiceCommand.Stumble)]
        [TestCase("рзонанс", VoiceCommand.Stumble)]
        [TestCase("цеп", VoiceCommand.Stumble)]
        [TestCase("привет", VoiceCommand.Stumble)]
        [TestCase("кошка!", VoiceCommand.Stumble)]
        [TestCase("цепь связь", VoiceCommand.None)]
        [TestCase("ребята, давайте", VoiceCommand.None)]
        [TestCase("", VoiceCommand.None)]
        [TestCase(" !? ", VoiceCommand.None)]
        public void AChatLineOfOneWordAnswersTheAltar(string text, VoiceCommand expected)
        {
            Assert.AreEqual(expected, VoiceLexicon.MatchRitual(text));
        }

        // While the altar waits for a word any other short answer is a wrong word: one or two other words, even a
        // command, or a word the model does not know, which reaches the game as no words. A click, a cough or talk is not.
        [Test]
        public void AnyOtherShortAnswerToTheAltarIsAWrongWord()
        {
            float sure = VoiceRules.RitualConfidence, word = .45f;
            Assert.AreEqual(VoiceCommand.Word1, VoiceLexicon.MatchAnswer("ru", Heard(("связь", 1)), sure, word, word));
            Assert.AreEqual(VoiceCommand.Begin, VoiceLexicon.MatchAnswer("ru", Heard(("старт", 1)), sure, word, word));
            Assert.AreEqual(VoiceCommand.Stumble, VoiceLexicon.MatchAnswer("ru", Heard(("стоп", 1)), sure, word, word));
            Assert.AreEqual(VoiceCommand.Stumble, VoiceLexicon.MatchAnswer("ru", Heard(("как", .88f), ("ну", 1)), sure, word, word));
            Assert.AreEqual(VoiceCommand.Stumble, VoiceLexicon.MatchAnswer("ru", Heard(), sure, word, word));
            Assert.AreEqual(VoiceCommand.Stumble, VoiceLexicon.MatchAnswer("ru", Heard((VoiceLexicon.Unknown, 1)), sure, word, word));
            Assert.AreEqual(VoiceCommand.Stumble, VoiceLexicon.MatchAnswer("en", null, sure, VoiceRules.TalkSpeech, VoiceRules.WordSpeech));
            Assert.AreEqual(VoiceCommand.None, VoiceLexicon.MatchAnswer("ru", Heard(), sure, .1f, VoiceRules.WordSpeech - .01f), "A click");
            Assert.AreEqual(VoiceCommand.None, VoiceLexicon.MatchAnswer("ru", Heard(), sure, VoiceRules.TalkSpeech + .1f, word), "Talk");
            Assert.AreEqual(VoiceCommand.None, VoiceLexicon.MatchAnswer("ru", Heard(("где", 1), ("ключ", 1), ("давай", 1)), sure, word, word));
            // A ritual word inside talk still answers, as before.
            Assert.AreEqual(VoiceCommand.Word2, VoiceLexicon.MatchAnswer("ru", Heard(("ну", 1), ("давай", 1), ("единство", 1)), sure, 2f, word));
        }

        [Test]
        public void TheHudNamesTheWordsOfTheRitual()
        {
            Assert.AreEqual("Связь", VoiceLexicon.Caption(VoiceCommand.Word1, "ru"));
            Assert.AreEqual("Resonance", VoiceLexicon.Caption(VoiceCommand.Word10, "en"));
            Assert.AreEqual("Старт", VoiceLexicon.Caption(VoiceCommand.Begin, "kk"));
            Assert.AreEqual("Не то слово", VoiceLexicon.Caption(VoiceCommand.Stumble, "ru"));
            Assert.AreEqual("Wrong word", VoiceLexicon.Caption(VoiceCommand.Stumble, "en"));
        }

        [Test]
        public void EveryLanguageNamesEveryRitualWord()
        {
            foreach (var language in VoiceLexicon.Languages)
                for (int word = -1; word < RitualRules.WordCount; word++)
                {
                    string caption = VoiceLexicon.RitualCaption(word, language);
                    Assert.IsNotEmpty(caption, $"{language} {word}");
                    Assert.AreEqual(caption.ToUpperInvariant(), caption);
                    var spoken = VoiceLexicon.MatchRitual(language, Heard((caption.ToLowerInvariant(), 1)), VoiceRules.MinConfidence);
                    Assert.AreEqual(word < 0 ? VoiceCommand.Begin : VoiceCommand.Word1 + word, spoken, $"{language} {word}");
                }
            Assert.AreEqual("СВЯЗЬ", VoiceLexicon.RitualCaption(0, "ru"));
            Assert.AreEqual("РЕЗОНАНС", VoiceLexicon.RitualCaption(9, "ru"));
            Assert.AreEqual(VoiceCommand.Stumble, VoiceLexicon.Highest);
            Assert.AreEqual(RitualRules.Stumble, VoiceLexicon.RitualWord(VoiceCommand.Stumble));
            Assert.AreEqual(9, VoiceLexicon.RitualWord(VoiceCommand.Word10));
            Assert.AreEqual(-2, VoiceLexicon.RitualWord(VoiceCommand.Open));
            Assert.IsFalse(VoiceLexicon.All().Any(VoiceLexicon.IsRitual));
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
