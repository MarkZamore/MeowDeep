using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using UnityEngine;

namespace MeowDeep
{
    // The local player's microphone. It measures loudness for enemy hearing and feeds voice commands to
    // Vosk while the radio key keeps the microphone on. Network sessions already record for voice chat:
    // LAN and Photon pass their frames to Feed. Solo play opens the default microphone itself.
    [DefaultExecutionOrder(-300)]
    public sealed class VoiceEar : MonoBehaviour
    {
        [Serializable] sealed class VoskWord { public string word = ""; public float conf; }
        [Serializable] sealed class VoskResult { public string text = "", partial = ""; public VoskWord[] result; }
        struct Frame { public float[] samples; public int rate; }
        enum AltarEar { Deaf, Start, Words }
        // What the HUD shows for speech in which Vosk found no word it knows.
        const string Unheard = "…";

        static VoiceEar instance;
        static readonly ConcurrentQueue<Frame> external = new ConcurrentQueue<Frame>();
        static int externalBacklog;

        public static bool MicOpen { get; private set; }
        public static float Loudness { get; private set; }
        public static float Decibels { get; private set; } = -100f;
        public static float NoiseLevel => MicOpen && Hearing ? Loudness : 0;
        public static bool Hearing => instance && Time.unscaledTime - instance.lastFrame < .5f;
        public static string Language => instance?.recognizer?.Language ?? GameSettings.Language;
        public static string Device => instance ? instance.device : "";
        public static string LastText { get; private set; } = "";
        public static string LastPhrase { get; private set; } = "";
        public static VoiceCommand LastCommand { get; private set; }
        public static float LastConfidence { get; private set; }
        public static float LastTime { get; private set; } = -100f;
        public static string Partial { get; private set; } = "";
        public static string Status => instance ? instance.Describe() : "";
        public static bool Recognizing => instance && instance.recognizer != null && instance.recognizer.Ready;

        VoiceRecognizer recognizer;
        string failedLanguage, failure = "", device = "";
        AudioClip clip;
        int readPosition, clipRate;
        float lastFrame = -100f, microphoneRetry;
        // Seconds the utterance being recognized has been loud, in all and in its longest stretch.
        float speech, run, longest;
        bool wasOpen;
        float[] scratch = Array.Empty<float>();
        readonly List<short> pending = new List<short>(VoiceRecognizer.SampleRate);
        double resamplePhase;
        float resampleSum;
        int resampleCount, resampleRate;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (!instance) new GameObject("MeowDeep Voice").AddComponent<VoiceEar>();
        }

        void Awake()
        {
            if (instance && instance != this) { Destroy(gameObject); return; }
            instance = this;
            DontDestroyOnLoad(gameObject);
        }

        void OnDestroy()
        {
            if (instance != this) return;
            StopMicrophone();
            recognizer?.Dispose();
            recognizer = null;
            instance = null;
        }

        // Voice chat frames, from any thread. The main thread measures and decodes them in Update.
        public static void Feed(float[] samples, int count, int rate)
        {
            if (samples == null || count <= 0 || rate < 8000 || count > samples.Length) return;
            if (System.Threading.Interlocked.Increment(ref externalBacklog) > 200)
            {
                System.Threading.Interlocked.Decrement(ref externalBacklog);
                return;
            }
            var copy = new float[count];
            Array.Copy(samples, copy, count);
            external.Enqueue(new Frame { samples = copy, rate = rate });
        }

        static bool InWorld(out Expedition game)
        {
            game = Expedition.I;
            return game && WorldMap.Current && !string.IsNullOrEmpty(game.LocalId) &&
                game.State.scene == WorldMap.Current.gameObject.scene.name;
        }

        void Update()
        {
            bool world = InWorld(out var game);
            bool open = world && RadioKey.Open;
            if (clip && device != WantedMicrophone()) StopMicrophone();
            if (world && game.IsSolo && open) StartMicrophone();
            if (!world || !game.IsSolo) StopMicrophone();
            KeepRecognizer(world);
            if (open != wasOpen)
            {
                if (open) { recognizer?.Discard(); pending.Clear(); speech = run = longest = 0; }
                else FlushPending();
            }
            wasOpen = open;
            MicOpen = open;
            while (external.TryDequeue(out var frame))
            {
                System.Threading.Interlocked.Decrement(ref externalBacklog);
                Hear(frame.samples, frame.samples.Length, 1, frame.rate);
            }
            ReadMicrophone();
            if (!Hearing) Loudness = Mathf.MoveTowards(Loudness, 0, Time.unscaledDeltaTime * 2);
            Collect();
        }

        void KeepRecognizer(bool world)
        {
            string language = GameSettings.Language;
            bool wanted = world && GameSettings.Data.voiceCommands;
            if (recognizer != null && (!GameSettings.Data.voiceCommands || recognizer.Language != language))
            {
                recognizer.Dispose();
                recognizer = null;
                Partial = "";
            }
            if (recognizer == null && wanted && failedLanguage != language)
            {
                if (!VoskNative.Load(out failure)) { failedLanguage = language; return; }
                failure = "";
                recognizer = new VoiceRecognizer(language, VoskNative.ModelDirectory(language));
            }
            if (recognizer != null && recognizer.Failed)
            {
                failure = recognizer.Failure;
                failedLanguage = recognizer.Language;
                recognizer.Dispose();
                recognizer = null;
            }
        }

        void StartMicrophone()
        {
            if (clip || Time.unscaledTime < microphoneRetry) return;
            if (Microphone.devices.Length == 0)
            {
                device = "";
                microphoneRetry = Time.unscaledTime + 2;
                return;
            }
            device = WantedMicrophone();
            Microphone.GetDeviceCaps(device, out int low, out int high);
            clipRate = low == 0 && high == 0 ? VoiceRecognizer.SampleRate : Mathf.Clamp(VoiceRecognizer.SampleRate, low, high);
            clip = Microphone.Start(device, true, 1, clipRate);
            readPosition = 0;
            if (!clip) microphoneRetry = Time.unscaledTime + 2;
        }

        // The microphone chosen in the settings, or the first one Windows lists.
        static string WantedMicrophone()
        {
            var connected = SoundDevices.Microphones;
            return SoundDevices.Microphone ?? (connected.Length > 0 ? connected[0] : "");
        }

        void StopMicrophone()
        {
            if (!clip) return;
            // Only the solo microphone belongs to this component; voice chat ends its own.
            if (Microphone.IsRecording(device)) Microphone.End(device);
            Destroy(clip);
            clip = null;
        }

        void ReadMicrophone()
        {
            if (!clip) return;
            if (!Microphone.IsRecording(device)) { StopMicrophone(); microphoneRetry = Time.unscaledTime + 1; return; }
            int position = Microphone.GetPosition(device);
            int frames = clip.samples;
            if (position < 0 || position >= frames) return;
            int available = (position - readPosition + frames) % frames;
            if (available == 0) return;
            int channels = Mathf.Max(1, clip.channels);
            if (scratch.Length < available * channels) scratch = new float[available * channels];
            var window = scratch.Length == available * channels ? scratch : new float[available * channels];
            // A looping clip wraps the read around its end.
            clip.GetData(window, readPosition);
            readPosition = position;
            Hear(window, available, channels, clip.frequency);
        }

        void Hear(float[] samples, int frames, int channels, int rate)
        {
            if (frames <= 0) return;
            lastFrame = Time.unscaledTime;
            double power = 0;
            bool recognizing = MicOpen && recognizer != null && recognizer.Ready;
            for (int i = 0; i < frames; i++)
            {
                float mono = 0;
                for (int c = 0; c < channels; c++) mono += samples[i * channels + c];
                mono /= channels;
                power += mono * mono;
                if (recognizing) Resample(mono, rate);
            }
            float db = VoiceRules.Decibels((float)Math.Sqrt(power / frames));
            float loud = VoiceRules.Loudness(db);
            if (recognizing)
            {
                float seconds = frames / (float)rate;
                if (loud < VoiceRules.SpeechLoudness) run = 0;
                else
                {
                    speech += seconds;
                    run += seconds;
                    longest = Mathf.Max(longest, run);
                }
            }
            // Rise at once, fall over about a third of a second.
            Loudness = loud >= Loudness ? loud : Mathf.Max(loud, Loudness - frames / (float)rate * 3f);
            Decibels = db;
            if (pending.Count >= VoiceRecognizer.SampleRate / 10) SendPending();
        }

        void Resample(float sample, int rate)
        {
            if (rate != resampleRate) { resampleRate = rate; resamplePhase = 0; resampleSum = 0; resampleCount = 0; }
            if (rate <= VoiceRecognizer.SampleRate)
            {
                // Rare low-rate devices: repeat samples to reach 16 kHz.
                resamplePhase += VoiceRecognizer.SampleRate / (double)rate;
                while (resamplePhase >= 1) { resamplePhase -= 1; pending.Add(ToShort(sample)); }
                return;
            }
            // Average each window of input samples into one 16 kHz sample (a simple low-pass for 48 kHz voice chat).
            resampleSum += sample;
            resampleCount++;
            resamplePhase += VoiceRecognizer.SampleRate / (double)rate;
            if (resamplePhase < 1) return;
            resamplePhase -= 1;
            pending.Add(ToShort(resampleSum / resampleCount));
            resampleSum = 0;
            resampleCount = 0;
        }

        static short ToShort(float sample) => (short)Mathf.Clamp(Mathf.RoundToInt(sample * 32767f), -32768, 32767);

        void SendPending()
        {
            if (pending.Count == 0 || recognizer == null) { pending.Clear(); return; }
            recognizer.Push(pending.ToArray());
            pending.Clear();
        }

        void FlushPending()
        {
            SendPending();
            recognizer?.Flush();
        }

        void Collect()
        {
            if (recognizer == null) return;
            Partial = Parse(recognizer.Partial, out _, true);
            while (recognizer.TryTake(out var json))
            {
                string text = Parse(json, out var words, false);
                float said = speech, stretch = longest;
                speech = run = longest = 0;
                // An empty result is silence or speech with no word Vosk knows. Only the altar listens for the latter.
                if (text.Length == 0 && AltarHearing() != AltarEar.Words) continue;
                var command = Judge(Language, text, words, said, stretch, out string phrase, out float confidence);
                if (text.Length > 0 || command != VoiceCommand.None) Report(text.Length > 0 ? text : Unheard, command, phrase, confidence);
            }
        }

        static string Parse(string json, out List<HeardWord> words, bool partial)
        {
            words = new List<HeardWord>();
            if (string.IsNullOrEmpty(json)) return "";
            VoskResult result;
            try { result = JsonUtility.FromJson<VoskResult>(json); }
            catch (ArgumentException) { return ""; }
            string text = partial ? result.partial : result.text;
            if (result.result != null)
                foreach (var word in result.result) words.Add(new HeardWord(word.word, word.conf));
            else if (!string.IsNullOrEmpty(text))
                foreach (var token in text.Split(' ')) if (token.Length > 0) words.Add(new HeardWord(token, 1));
            return Clean(text);
        }

        static string Clean(string text) =>
            VoiceLexicon.Normalize((text ?? "").Replace(VoiceLexicon.Unknown, " "));

        // A command, or near an awake altar its start word and then its words: while the altar waits for a word,
        // any other short answer is a wrong word, even a command.
        static VoiceCommand Judge(string language, string text, List<HeardWord> words, float speech, float longest,
            out string phrase, out float confidence)
        {
            phrase = "";
            confidence = 0;
            var command = AltarHearing() switch
            {
                AltarEar.Words => VoiceLexicon.MatchAnswer(language, words, VoiceRules.RitualConfidence, speech, longest),
                AltarEar.Start => VoiceLexicon.MatchRitual(language, words, VoiceRules.RitualConfidence),
                _ => VoiceCommand.None,
            };
            if (command != VoiceCommand.None)
            {
                phrase = text;
                confidence = 1;
                return command;
            }
            return VoiceLexicon.Match(language, words, VoiceRules.MinConfidence, out phrase, out confidence);
        }

        static void Report(string text, VoiceCommand command, string phrase, float confidence)
        {
            LastText = text;
            LastCommand = command;
            LastPhrase = phrase;
            LastConfidence = confidence;
            LastTime = Time.unscaledTime;
            if (command != VoiceCommand.None && Expedition.I && Expedition.I.QueueVoiceCommand(command)) Soundscape.Click();
        }

        // How the altar listens to the local cat: not at all (no awake altar, or the cat is out of its hall), for the
        // start word, or for the words of the ritual. The host checks the same reach.
        static AltarEar AltarHearing()
        {
            var game = Expedition.I;
            var state = game ? game.State : null;
            var map = WorldMap.Current;
            if (!map || !RitualRules.Awake(state) || state.ritual == RitualRules.Done && !RitualRules.Practice(state)) return AltarEar.Deaf;
            var actor = state.Find(game.LocalId);
            if (actor == null || !RitualRules.Hears(actor.position, Expedition.Home(map, 6))) return AltarEar.Deaf;
            return state.ritual == RitualRules.Chanting ? AltarEar.Words : AltarEar.Start;
        }

        // The console's "voice say": the same path as a recognized utterance of one clear word, at full confidence.
        // "[unk]" stands for a word the model does not know, which Vosk reports as no words at all.
        public static VoiceCommand Simulate(string text)
        {
            string clean = Clean(text);
            var words = new List<HeardWord>();
            foreach (var token in clean.Split(' ')) if (token.Length > 0) words.Add(new HeardWord(token, 1));
            if (words.Count == 0 && !(text ?? "").Contains(VoiceLexicon.Unknown)) return VoiceCommand.None;
            const float said = .5f;
            var command = Judge(GameSettings.Language, clean, words, said, said, out string phrase, out _);
            Report(clean.Length > 0 ? clean : Unheard, command, phrase, command == VoiceCommand.None ? 0 : 1);
            return command;
        }

        string Describe()
        {
            if (!GameSettings.Data.voiceCommands) return "Голосовые команды выключены";
            if (recognizer != null) return recognizer.Ready ? "Модель готова (" + recognizer.Phrases + " фраз)" : "Загрузка модели…";
            if (!string.IsNullOrEmpty(failure)) return failure;
            return InWorld(out _) ? "Подготовка…" : "Модель загрузится в игре";
        }
    }
}
