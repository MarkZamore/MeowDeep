using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace MeowDeep
{
    // One Vosk model and grammar recognizer on a background thread. The main thread pushes 16 kHz audio
    // and collects JSON results; loading the model and decoding never block a frame.
    internal sealed class VoiceRecognizer : IDisposable
    {
        public const int SampleRate = 16000;
        const int MaxQueued = SampleRate * 4;
        public readonly string Language;
        readonly string modelPath;
        readonly object gate = new object();
        readonly Queue<short[]> audio = new Queue<short[]>();
        readonly Queue<string> results = new Queue<string>();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Thread worker;
        volatile bool stopping, flushRequested, resetRequested;
        volatile int stage; // 0: loading, 1: ready, 2: failed.
        int queued;
        string partial = "", failure = "";

        public bool Ready => stage == 1;
        public bool Failed => stage == 2;
        public int Phrases { get; private set; }
        public string Failure { get { lock (gate) return failure; } }
        public string Partial { get { lock (gate) return partial; } }

        public VoiceRecognizer(string language, string modelPath)
        {
            Language = language;
            this.modelPath = modelPath;
            worker = new Thread(Run) { IsBackground = true, Name = "MeowDeep voice " + language };
            worker.Start();
        }

        public void Push(short[] chunk)
        {
            if (chunk == null || chunk.Length == 0 || stopping) return;
            lock (gate)
            {
                // A stalled decoder must not grow memory: keep the latest four seconds.
                while (queued + chunk.Length > MaxQueued && audio.Count > 0) queued -= audio.Dequeue().Length;
                audio.Enqueue(chunk);
                queued += chunk.Length;
            }
            wake.Set();
        }

        // The speaker released the microphone: decode what is left as one utterance.
        public void Flush()
        {
            flushRequested = true;
            wake.Set();
        }

        public void Discard()
        {
            lock (gate)
            {
                audio.Clear();
                queued = 0;
                partial = "";
            }
            resetRequested = true;
            wake.Set();
        }

        public bool TryTake(out string json)
        {
            lock (gate)
            {
                if (results.Count > 0) { json = results.Dequeue(); return true; }
            }
            json = null;
            return false;
        }

        void Run()
        {
            IntPtr model = IntPtr.Zero, recognizer = IntPtr.Zero;
            try
            {
                if (!Directory.Exists(modelPath)) throw new DirectoryNotFoundException("Нет модели " + Language + ". Выполните python Tools/Dependencies/InstallVosk.py.");
                model = VoskNative.vosk_model_new(VoskNative.NarrowPath(modelPath));
                if (model == IntPtr.Zero) throw new InvalidDataException("Модель " + Language + " не открылась.");
                string grammar = VoiceLexicon.Grammar(Language,
                    word => VoskNative.vosk_model_find_word(model, VoskNative.Utf8(word)) >= 0, out int phrases);
                Phrases = phrases;
                recognizer = VoskNative.vosk_recognizer_new_grm(model, SampleRate, VoskNative.Utf8(grammar));
                if (recognizer == IntPtr.Zero) throw new InvalidDataException("Грамматика " + Language + " не принята.");
                VoskNative.vosk_recognizer_set_words(recognizer, 1);
                stage = 1;
                while (!stopping)
                {
                    wake.WaitOne(200);
                    if (stopping) break;
                    if (resetRequested)
                    {
                        resetRequested = false;
                        VoskNative.vosk_recognizer_reset(recognizer);
                    }
                    bool decoded = false;
                    while (!stopping)
                    {
                        short[] chunk;
                        lock (gate)
                        {
                            if (audio.Count == 0) break;
                            chunk = audio.Dequeue();
                            queued -= chunk.Length;
                        }
                        decoded = true;
                        if (VoskNative.vosk_recognizer_accept_waveform_s(recognizer, chunk, chunk.Length) != 0)
                            Emit(VoskNative.Text(VoskNative.vosk_recognizer_result(recognizer)), true);
                    }
                    if (decoded) Emit(VoskNative.Text(VoskNative.vosk_recognizer_partial_result(recognizer)), false);
                    if (flushRequested)
                    {
                        flushRequested = false;
                        Emit(VoskNative.Text(VoskNative.vosk_recognizer_final_result(recognizer)), true);
                        VoskNative.vosk_recognizer_reset(recognizer);
                    }
                }
            }
            catch (Exception e)
            {
                lock (gate) failure = e.Message;
                stage = 2;
            }
            finally
            {
                if (recognizer != IntPtr.Zero) VoskNative.vosk_recognizer_free(recognizer);
                if (model != IntPtr.Zero) VoskNative.vosk_model_free(model);
            }
        }

        void Emit(string json, bool final)
        {
            lock (gate)
            {
                if (!final) { partial = json; return; }
                partial = "";
                if (results.Count < 16) results.Enqueue(json);
            }
        }

        public void Dispose()
        {
            stopping = true;
            wake.Set();
            // Loading a model cannot be interrupted. The background thread frees it when the load returns.
            worker.Join(500);
        }
    }
}
