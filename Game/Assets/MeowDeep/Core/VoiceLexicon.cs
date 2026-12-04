using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace MeowDeep
{
    // Append only: players send these as numbers in PilotInput. Begin, Word1-Word10 and Stumble belong to the altar
    // ritual of the fifth floor (RitualRules): the start word, its ten words and a word heard too unclearly.
    public enum VoiceCommand
    {
        None, Open, Close, Raise, Lower, Light, Dark, Stop, Meow, Pull,
        Begin, Word1, Word2, Word3, Word4, Word5, Word6, Word7, Word8, Word9, Word10, Stumble
    }

    public readonly struct HeardWord
    {
        public readonly string word;
        public readonly float confidence;
        public HeardWord(string word, float confidence)
        {
            this.word = word;
            this.confidence = confidence;
        }
    }

    // Spoken commands for puzzle segments. Each language lists its own phrases for the same command.
    // The recognizer only listens for these phrases, a few common filler words and "[unk]":
    // filler words absorb ordinary chatter, so "привет" is not misheard as "свет".
    public static class VoiceLexicon
    {
        public const string Russian = "ru", English = "en", Kazakh = "kk";
        public static readonly string[] Languages = { Russian, English, Kazakh };
        static readonly string[] LanguageNames = { "Русский", "English", "Қазақша" };
        public const string Unknown = "[unk]";

        sealed class Entry
        {
            public readonly VoiceCommand command;
            public readonly string phrase;
            public readonly string[] tokens;
            public readonly int order;
            public Entry(VoiceCommand command, string phrase, int order)
            {
                this.command = command;
                this.phrase = phrase;
                this.order = order;
                tokens = Normalize(phrase).Split(' ');
            }
        }

        static readonly Dictionary<string, Entry[]> Commands = new Dictionary<string, Entry[]>
        {
            [Russian] = Table(
                (VoiceCommand.Open, "открой|открыть|откройся|открывай"),
                (VoiceCommand.Close, "закрой|закрыть|закройся|закрывай"),
                (VoiceCommand.Raise, "подними|поднять|поднимись|вверх"),
                (VoiceCommand.Lower, "опусти|опустить|опустись|вниз"),
                (VoiceCommand.Light, "свет|гори|включи свет"),
                (VoiceCommand.Dark, "погаси|темно|тьма|выключи свет|погаси свет"),
                (VoiceCommand.Stop, "стоп|стой|замри"),
                (VoiceCommand.Meow, "мяу"),
                (VoiceCommand.Pull, "переключи|переключить|дёрни|потяни")),
            [English] = Table(
                (VoiceCommand.Open, "open"),
                (VoiceCommand.Close, "close|shut"),
                (VoiceCommand.Raise, "raise|lift|up"),
                (VoiceCommand.Lower, "lower|down"),
                (VoiceCommand.Light, "light|lights on"),
                (VoiceCommand.Dark, "dark|lights off"),
                (VoiceCommand.Stop, "stop|halt|freeze"),
                (VoiceCommand.Meow, "meow"),
                (VoiceCommand.Pull, "pull|switch|flip|toggle")),
            [Kazakh] = Table(
                (VoiceCommand.Open, "аш|ашыл|ашыңыз|ашылсын|есікті аш"),
                (VoiceCommand.Close, "жап|жабыңыз|есікті жап"),
                (VoiceCommand.Raise, "көтер|көтеріл|жоғары"),
                (VoiceCommand.Lower, "түсір|түс|төмен"),
                (VoiceCommand.Light, "жарық|жан|жақ"),
                (VoiceCommand.Dark, "сөн|қараңғы"),
                (VoiceCommand.Stop, "тоқта|тұр"),
                (VoiceCommand.Meow, "мяу"),
                (VoiceCommand.Pull, "тарт|тартыңыз|ауыстыр|ауыстырыңыз")),
        };

        static readonly Dictionary<string, string[]> Fillers = new Dictionary<string, string[]>
        {
            [Russian] = ("привет как дела давай смотри туда сюда где ключ я ты он она мы тут там да нет ну что это " +
                "иди быстрее осторожно сзади идёт вот все бежим помоги сейчас").Split(' '),
            [English] = "hello how are you come here there look where is the key run watch out what that yes no okay go help now".Split(' '),
            [Kazakh] = "сәлем иә жоқ не кел мында қара жақсы қайда кілт мен сен ол біз жүр тез көмек қазір бар".Split(' '),
        };

        // The altar ritual: the start word, then its ten words in RitualRules order. Each player sees and says them
        // in the language of their voice commands; the text chat accepts them in any of the three.
        static readonly Dictionary<string, string[]> Ritual = new Dictionary<string, string[]>
        {
            [Russian] = "старт связь единство узел цепь сплетение слияние союз нить сцепка резонанс".Split(' '),
            [English] = "start link unity knot chain weave fusion union thread coupling resonance".Split(' '),
            [Kazakh] = "старт байланыс бірлік түйін тізбек өрім қосылу одақ жіп ілініс резонанс".Split(' '),
        };

        static readonly Dictionary<VoiceCommand, string[]> Captions = new Dictionary<VoiceCommand, string[]>
        {
            [VoiceCommand.Open] = new[] { "Открыть", "Open", "Ашу" },
            [VoiceCommand.Close] = new[] { "Закрыть", "Close", "Жабу" },
            [VoiceCommand.Raise] = new[] { "Поднять", "Raise", "Көтеру" },
            [VoiceCommand.Lower] = new[] { "Опустить", "Lower", "Түсіру" },
            [VoiceCommand.Light] = new[] { "Свет", "Light", "Жарық" },
            [VoiceCommand.Dark] = new[] { "Погасить", "Darkness", "Сөндіру" },
            [VoiceCommand.Stop] = new[] { "Стоп", "Stop", "Тоқта" },
            [VoiceCommand.Meow] = new[] { "Мяу", "Meow", "Мяу" },
            [VoiceCommand.Pull] = new[] { "Рычаг", "Lever", "Тұтқа" },
        };

        static Entry[] Table(params (VoiceCommand command, string phrases)[] rows)
        {
            var entries = new List<Entry>();
            foreach (var (command, phrases) in rows)
                foreach (var phrase in phrases.Split('|')) entries.Add(new Entry(command, phrase, entries.Count));
            // Longer phrases first, so "погаси свет" wins over "свет".
            entries.Sort((a, b) => a.tokens.Length != b.tokens.Length ? b.tokens.Length.CompareTo(a.tokens.Length) : a.order.CompareTo(b.order));
            return entries.ToArray();
        }

        public static bool Known(string language) => Array.IndexOf(Languages, language) >= 0;

        // Settings keep an explicit choice. Until the interface has its own language setting the game is in Russian.
        public static string Resolve(string preferred) => Known(preferred) ? preferred : Russian;

        public static string LanguageName(string language)
        {
            int index = Array.IndexOf(Languages, language);
            return index < 0 ? language : LanguageNames[index];
        }

        public static string Next(string language)
        {
            int index = Array.IndexOf(Languages, Resolve(language));
            return Languages[(index + 1) % Languages.Length];
        }

        public static string Caption(VoiceCommand command, string language)
        {
            int index = Array.IndexOf(Languages, Resolve(language));
            if (command == VoiceCommand.Stumble) return WrongWord[index];
            if (IsRitual(command))
            {
                string word = RitualCaption(command == VoiceCommand.Begin ? -1 : RitualWord(command), language);
                return word.Substring(0, 1) + word.Substring(1).ToLower(CultureInfo.InvariantCulture);
            }
            return Captions.TryGetValue(command, out var names) ? names[index] : "";
        }

        static readonly string[] WrongWord = { "Не то слово", "Wrong word", "Басқа сөз" };

        public static IEnumerable<VoiceCommand> All()
        {
            for (var command = VoiceCommand.Open; command <= Last; command++) yield return command;
        }

        // The last puzzle command; the ritual words follow it up to Highest.
        public const VoiceCommand Last = VoiceCommand.Pull;
        public const VoiceCommand Highest = VoiceCommand.Stumble;

        public static bool IsRitual(VoiceCommand command) => command >= VoiceCommand.Begin && command <= VoiceCommand.Stumble;

        // The ritual word of a command: 0-9, RitualRules.Stumble, or -2 for any other command.
        public static int RitualWord(VoiceCommand command) => command switch
        {
            >= VoiceCommand.Word1 and <= VoiceCommand.Word10 => command - VoiceCommand.Word1,
            VoiceCommand.Stumble => RitualRules.Stumble,
            _ => -2,
        };

        // The word over the altar in the player's language, in capitals; -1 is the start word.
        public static string RitualCaption(int word, string language)
        {
            var words = Ritual[Resolve(language)];
            return word is >= -1 and < RitualRules.WordCount ? words[word + 1].ToUpper(CultureInfo.InvariantCulture) : "";
        }

        // A spoken ritual word: Begin, a word, or Stumble when the word was heard without enough confidence.
        public static VoiceCommand MatchRitual(string language, IReadOnlyList<HeardWord> heard, float minConfidence)
        {
            if (heard == null) return VoiceCommand.None;
            var words = Ritual[Resolve(language)];
            foreach (var word in heard)
                foreach (var token in Normalize(word.word).Split(' '))
                {
                    int index = Array.IndexOf(words, token);
                    if (index < 0) continue;
                    if (word.confidence < minConfidence) return index == 0 ? VoiceCommand.None : VoiceCommand.Stumble;
                    return index == 0 ? VoiceCommand.Begin : VoiceCommand.Word1 + (index - 1);
                }
            return VoiceCommand.None;
        }

        // A chat line of one word, in any language: a word of the ritual, or a stumble for any other word, a misspelt
        // ritual word among them. A longer line is talk.
        public static VoiceCommand MatchRitual(string text)
        {
            string token = Normalize(text);
            if (token.Length == 0 || token.Contains(' ')) return VoiceCommand.None;
            foreach (var words in Ritual.Values)
                for (int i = 0; i < words.Length; i++)
                    if (token == words[i]) return i == 0 ? VoiceCommand.Begin : VoiceCommand.Word1 + (i - 1);
            return VoiceCommand.Stumble;
        }

        // What the altar makes of an utterance while it waits for a word of the ritual: that word, or a stumble for any
        // other short answer. That is one or two other words, or a word the model does not know, which Vosk reports as
        // no words at all. speech is how long the utterance was loud and longest its longest loud stretch, in seconds:
        // a click or a cough is too short, and a long utterance is talk.
        public static VoiceCommand MatchAnswer(string language, IReadOnlyList<HeardWord> heard, float minConfidence,
            float speech, float longest)
        {
            var command = MatchRitual(language, heard, minConfidence);
            if (command != VoiceCommand.None) return command;
            if (longest < VoiceRules.WordSpeech || speech > VoiceRules.TalkSpeech) return VoiceCommand.None;
            int tokens = 0;
            if (heard != null)
                foreach (var word in heard)
                    foreach (var token in Normalize((word.word ?? "").Replace(Unknown, " ")).Split(' '))
                        if (token.Length > 0) tokens++;
            return tokens <= VoiceRules.AnswerWords ? VoiceCommand.Stumble : VoiceCommand.None;
        }

        // The command that undoes another: "закрой" for "открой". None when there is no pair.
        public static VoiceCommand Opposite(VoiceCommand command) => command switch
        {
            VoiceCommand.Open => VoiceCommand.Close,
            VoiceCommand.Close => VoiceCommand.Open,
            VoiceCommand.Raise => VoiceCommand.Lower,
            VoiceCommand.Lower => VoiceCommand.Raise,
            VoiceCommand.Light => VoiceCommand.Dark,
            VoiceCommand.Dark => VoiceCommand.Light,
            _ => VoiceCommand.None,
        };

        public static string[] Phrases(VoiceCommand command, string language)
        {
            var list = new List<Entry>();
            if (Commands.TryGetValue(Resolve(language), out var entries))
                foreach (var entry in entries)
                    if (entry.command == command) list.Add(entry);
            list.Sort((a, b) => a.order.CompareTo(b.order));
            return list.ConvertAll(entry => entry.phrase).ToArray();
        }

        public static string Normalize(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            var builder = new StringBuilder(text.Length);
            bool space = false;
            foreach (char raw in text.ToLower(CultureInfo.InvariantCulture))
            {
                char c = raw == 'ё' ? 'е' : raw;
                if (char.IsWhiteSpace(c) || char.IsPunctuation(c) || char.IsSymbol(c)) { space = builder.Length > 0; continue; }
                if (space) builder.Append(' ');
                builder.Append(c);
                space = false;
            }
            return builder.ToString();
        }

        // A JSON grammar for Vosk. Phrases with a word the model cannot recognize are left out.
        public static string Grammar(string language, Func<string, bool> known, out int phrases)
        {
            language = Resolve(language);
            var items = new List<string>();
            bool Usable(string phrase)
            {
                foreach (var word in phrase.Split(' '))
                    if (known != null && !known(word)) return false;
                return true;
            }
            foreach (var entry in Commands[language])
                if (Usable(entry.phrase) && !items.Contains(entry.phrase)) items.Add(entry.phrase);
            foreach (var word in Ritual[language])
                if (Usable(word) && !items.Contains(word)) items.Add(word);
            phrases = items.Count;
            foreach (var filler in Fillers[language])
                if (Usable(filler) && !items.Contains(filler)) items.Add(filler);
            items.Add(Unknown);
            var json = new StringBuilder("[");
            for (int i = 0; i < items.Count; i++)
            {
                if (i > 0) json.Append(',');
                json.Append('"');
                foreach (char c in items[i])
                {
                    if (c == '"' || c == '\\') json.Append('\\');
                    json.Append(c);
                }
                json.Append('"');
            }
            return json.Append(']').ToString();
        }

        // The first command phrase heard with enough confidence in every word.
        public static VoiceCommand Match(string language, IReadOnlyList<HeardWord> heard, float minConfidence,
            out string phrase, out float confidence)
        {
            phrase = "";
            confidence = 0;
            if (heard == null || heard.Count == 0 || !Commands.TryGetValue(Resolve(language), out var entries)) return VoiceCommand.None;
            var tokens = new List<string>(heard.Count);
            var scores = new List<float>(heard.Count);
            foreach (var word in heard)
                foreach (var token in Normalize(word.word).Split(' '))
                {
                    if (token.Length == 0) continue;
                    tokens.Add(token);
                    scores.Add(word.confidence);
                }
            for (int start = 0; start < tokens.Count; start++)
            {
                foreach (var entry in entries)
                {
                    if (start + entry.tokens.Length > tokens.Count) continue;
                    float lowest = 1;
                    bool same = true;
                    for (int i = 0; i < entry.tokens.Length && same; i++)
                    {
                        same = tokens[start + i] == entry.tokens[i];
                        lowest = Mathf.Min(lowest, scores[start + i]);
                    }
                    if (!same) continue;
                    if (lowest >= minConfidence)
                    {
                        phrase = entry.phrase;
                        confidence = lowest;
                        return entry.command;
                    }
                    // A doubtful phrase hides the shorter ones inside it: an unsure "выключи свет" is not "свет".
                    start += entry.tokens.Length - 1;
                    break;
                }
            }
            return VoiceCommand.None;
        }

        public static VoiceCommand Match(string language, string text, out string phrase)
        {
            var words = new List<HeardWord>();
            foreach (var token in Normalize(text).Split(' '))
                if (token.Length > 0) words.Add(new HeardWord(token, 1));
            return Match(language, words, 0, out phrase, out _);
        }
    }

    // Microphone loudness and how far enemies hear it.
    public static class VoiceRules
    {
        public const float SilenceDb = -50f, ShoutDb = -12f;
        // Below this loudness (about -39 dBFS) speech stays quiet enough for enemies to miss it.
        public const float QuietLoudness = .3f;
        public const float WhisperRadius = 3f, ShoutRadius = 16f;
        public const float NoiseInterval = .45f;
        public const float MinConfidence = .85f;
        // An utterance counts as said aloud above this loudness (about -42 dBFS), below the level enemies hear.
        public const float SpeechLoudness = .2f;
        // While the altar waits for a word, an utterance with a loud stretch of at least WordSpeech seconds and at most
        // TalkSpeech seconds loud in all, of up to AnswerWords words, is an answer. Anything longer is talk.
        public const float WordSpeech = .15f, TalkSpeech = 1.5f;
        public const int AnswerWords = 2;
        // A word of the altar ritual counts from this confidence. Below it the word is a stumble, which restarts the
        // row, so it is lower than for commands: a word said a little unclearly should still count.
        public const float RitualConfidence = .6f;
        // How far a spoken command reaches a door, gate or switch.
        public const float Reach = 7f, CloseReach = 2.5f, ViewAngle = 60f;

        public static float Decibels(float rms) => rms <= 1e-5f ? -100f : 20f * Mathf.Log10(rms);
        public static float Loudness(float decibels) => Mathf.Clamp01((decibels - SilenceDb) / (ShoutDb - SilenceDb));

        public static float NoiseRadius(float loudness)
        {
            if (!(loudness >= QuietLoudness)) return 0;
            return Mathf.Lerp(WhisperRadius, ShoutRadius, (Mathf.Min(loudness, 1) - QuietLoudness) / (1 - QuietLoudness));
        }

        // A spoken word swings a lever for this long, until its handle has clearly passed the switch angle.
        public const float LeverPushTime = .6f, LeverPushSpeed = 5f;

        // A puzzle door with a spoken lock: once its plates and levers hold it still waits for the word.
        // An open door closes when they stop holding or on the opposite word, unless it stays open.
        public static bool LockedDoorOpen(bool ready, bool wasOpen, bool stayOpen, bool spoken, bool hushed)
        {
            if (wasOpen) return stayOpen || ready && !hushed;
            return ready && spoken;
        }

        // Lower is better. Infinity: the target is out of reach or behind the speaker.
        public static float Score(Vector3 eyes, Vector3 look, Vector3 target)
        {
            Vector3 offset = target - eyes;
            float distance = offset.magnitude;
            if (distance > Reach) return float.PositiveInfinity;
            float angle = distance < .01f ? 0 : Vector3.Angle(look, offset);
            if (angle > ViewAngle && distance > CloseReach) return float.PositiveInfinity;
            return distance * (1 + angle / 30f);
        }
    }
}
