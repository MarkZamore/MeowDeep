using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;

namespace MeowDeep
{
    [Serializable]
    public sealed class Preferences
    {
        public string installationId, playerName = "", hostAddress = "127.0.0.1";
        public bool nameConfirmed;
        public bool fullscreen = true, vSync = true, showFps, showPing, signalNoise = true;
        public int windowWidth = 1280, windowHeight = 720;
        public float sensitivity = 1f, brightness = 1f;
        public float masterVolume = .85f, musicVolume = .55f, worldVolume = .85f, voiceVolume = 1f, uiVolume = .8f;
        public bool disableBinaural;
        // The low mist on the floors and the head bob of the first-person camera.
        public bool groundMist = true, cameraSway = true;
        // FirstRunSetup.Version once the player has gone through the first-run setup.
        public int setupVersion;
        public int radioMode = 2;
        public string language = VoiceLexicon.Russian; // Interface language; for now it selects the voice command model.
        public bool voiceCommands = true;
        // Unity's microphone name and the WASAPI endpoint ID of the speakers; empty follows Windows.
        public string microphone = "", speakers = "", speakersName = "";
        public string[] bindings;
        public int controlsVersion; // CrewControls.Version of the saved bindings; 0 in files from before it existed.
        public string barracksFirstRun = "", barracksSecondRun = "";
        public string floor1FirstViewing = "", floor1SecondViewing = "", floor3FirstViewing = "", floor3SecondViewing = "";
    }

    public static class GameSettings
    {
        static Preferences data;
        static bool displayOverridden;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        public static string UserData
        {
            get
            {
#if UNITY_EDITOR
                if (testDirectory != null) return testDirectory;
#endif
                return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "UserData"));
            }
        }
#if UNITY_EDITOR
        static string testDirectory;
        public static void UseTestDirectory(string path)
        {
            testDirectory = path;
            data = null;
        }
#endif
        static string Filename => Path.Combine(UserData, "settings.json");
        public static Preferences Data => data ?? Load();
        public static string Language => VoiceLexicon.Resolve(Data.language);

        internal static bool SawBarracksInAnotherRun(string runId) => SawCutsceneInAnotherRun(5, runId);

        internal static bool SawCutsceneInAnotherRun(int floor, string runId)
        {
            if (!Guid.TryParseExact(runId, "N", out _)) return false;
            var prefs = Data;
            var (first, second) = floor switch
            {
                1 => (prefs.floor1FirstViewing, prefs.floor1SecondViewing),
                3 => (prefs.floor3FirstViewing, prefs.floor3SecondViewing),
                5 => (prefs.barracksFirstRun, prefs.barracksSecondRun),
                _ => ("", "")
            };
            return DifferentRun(first, runId) || DifferentRun(second, runId);
        }

        static bool DifferentRun(string watched, string current) =>
            watched != current && Guid.TryParseExact(watched, "N", out _);

        internal static void RememberBarracksViewing(string runId) => RememberCutsceneViewing(5, runId);

        internal static void RememberCutsceneViewing(int floor, string runId)
        {
            var prefs = Data;
            switch (floor)
            {
                case 1: SaveViewing(runId, ref prefs.floor1FirstViewing, ref prefs.floor1SecondViewing); break;
                case 3: SaveViewing(runId, ref prefs.floor3FirstViewing, ref prefs.floor3SecondViewing); break;
                case 5: SaveViewing(runId, ref prefs.barracksFirstRun, ref prefs.barracksSecondRun); break;
            }
        }

        static void SaveViewing(string runId, ref string first, ref string second)
        {
            if (!Guid.TryParseExact(runId, "N", out _)) return;
            if (first == runId || second == runId || Guid.TryParseExact(second, "N", out _)) return;
            string previousFirst = first, previousSecond = second;
            if (Guid.TryParseExact(first, "N", out _)) second = runId;
            else first = runId;
            try { Save(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                first = previousFirst;
                second = previousSecond;
                Debug.LogWarning("Не удалось сохранить просмотр катсцены. " + error.Message);
            }
        }

        public static bool TryPlayerName(string raw, out string name)
        {
            name = "";
            if (string.IsNullOrWhiteSpace(raw) || raw.Length > 256) return false;
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (char.IsControl(c) || c == '\u2028' || c == '\u2029') return false;
                if (!char.IsSurrogate(c)) continue;
                if (!char.IsSurrogatePair(raw, i)) return false;
                i++;
            }
            string candidate;
            try { candidate = raw.Normalize(NormalizationForm.FormC).Trim(); }
            catch (ArgumentException) { return false; }

            var elements = StringInfo.GetTextElementEnumerator(candidate);
            int length = 0;
            bool previousEmoji = false, joinEmoji = false, unpairedFlag = false;
            while (elements.MoveNext())
            {
                string element = elements.GetTextElement();
                int first = char.ConvertToUtf32(element, 0);
                for (int i = 0; i < element.Length;)
                {
                    int scalar = char.ConvertToUtf32(element, i);
                    var category = CharUnicodeInfo.GetUnicodeCategory(element, i);
                    if (category == UnicodeCategory.Format && scalar != 0x200D ||
                        category == UnicodeCategory.OtherNotAssigned) return false;
                    i += char.IsSurrogatePair(element, i) ? 2 : 1;
                }
                // Older Mono versions split joined emoji and flag pairs into several text elements.
                if (first == 0x200D)
                {
                    if (!previousEmoji || joinEmoji) return false;
                    joinEmoji = true;
                    continue;
                }
                bool emoji = first >= 0x1F000 && first <= 0x1FAFF || first >= 0x2300 && first <= 0x27FF;
                bool flag = first >= 0x1F1E6 && first <= 0x1F1FF && element.Length == 2;
                bool modifier = first >= 0x1F3FB && first <= 0x1F3FF;
                var leading = CharUnicodeInfo.GetUnicodeCategory(element, 0);
                if (leading == UnicodeCategory.NonSpacingMark || leading == UnicodeCategory.EnclosingMark ||
                    leading == UnicodeCategory.SpacingCombiningMark || joinEmoji && !emoji || modifier && !previousEmoji)
                    return false;
                if (!joinEmoji && !(flag && unpairedFlag) && !modifier && ++length > 32) return false;
                unpairedFlag = flag && !unpairedFlag;
                previousEmoji = emoji;
                joinEmoji = false;
            }
            if (length == 0 || joinEmoji) return false;
            name = candidate;
            return true;
        }

        public static bool ConfirmPlayerName(string raw)
        {
            if (!TryPlayerName(raw, out var name)) return false;
            var prefs = Data;
            string previousName = prefs.playerName;
            bool confirmed = prefs.nameConfirmed;
            prefs.playerName = name;
            prefs.nameConfirmed = true;
            try { Save(); }
            catch
            {
                prefs.playerName = previousName;
                prefs.nameConfirmed = confirmed;
                throw;
            }
            return true;
        }

        static Preferences Load()
        {
            // Several LAN players can open the same unpacked build for the first time.
            using var gate = new Mutex(false, @"Local\MeowDeep.Settings");
            try { gate.WaitOne(); } catch (AbandonedMutexException) { }
            try
            {
                data = new Preferences();
                if (File.Exists(Filename))
                {
                    try { JsonUtility.FromJsonOverwrite(File.ReadAllText(Filename), data); }
                    catch (ArgumentException e) { Debug.LogWarning("Параметры восстановлены: " + e.Message); }
                }
                bool fresh = !Guid.TryParse(data.installationId, out _);
                if (fresh) data.installationId = Guid.NewGuid().ToString("D");
                if (TryPlayerName(data.playerName, out var normalized)) data.playerName = normalized;
                else data.nameConfirmed = false;
                data.sensitivity = Mathf.Clamp(data.sensitivity, .1f, 3f);
                data.brightness = Mathf.Clamp(data.brightness, .5f, 1.5f);
                data.radioMode = Mathf.Clamp(data.radioMode, 0, 2);
                data.language = VoiceLexicon.Resolve(data.language);
                data.microphone = Device(data.microphone);
                data.speakers = Device(data.speakers);
                data.speakersName = Device(data.speakersName);
                data.bindings = CrewControls.Repair(CrewControls.Upgrade(data.bindings, data.controlsVersion));
                data.controlsVersion = CrewControls.Version;
                if (fresh) Write();
            }
            finally { gate.ReleaseMutex(); }
            return data;
        }

        static string Device(string name) => string.IsNullOrEmpty(name) || name.Length > 512 ? "" : name;

        public static void Save()
        {
            _ = Data;
            using var gate = new Mutex(false, @"Local\MeowDeep.Settings");
            try { gate.WaitOne(); } catch (AbandonedMutexException) { }
            try { Write(); } finally { gate.ReleaseMutex(); }
        }

        static void Write()
        {
            Directory.CreateDirectory(UserData);
            string temporary = Filename + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, JsonUtility.ToJson(data, true), Utf8);
                if (File.Exists(Filename)) File.Replace(temporary, Filename, null);
                else File.Move(temporary, Filename);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        public static void Apply()
        {
            QualitySettings.vSyncCount = Data.vSync ? 1 : 0;
            Soundscape.ApplyLevels();
        }

        internal static bool Fullscreen => Application.isEditor ? Data.fullscreen : Screen.fullScreen;

        internal static void ApplyStartupDisplay()
        {
            if (Application.isEditor || Application.isBatchMode) return;
            displayOverridden = Array.Exists(Environment.GetCommandLineArgs(), argument =>
                argument is "-screen-fullscreen" or "-screen-width" or "-screen-height" or "-window-mode");
            if (!displayOverridden) ApplyDisplay();
        }

        internal static void SetFullscreen(bool fullscreen)
        {
            if (!displayOverridden) RememberWindowSize();
            Data.fullscreen = fullscreen;
            displayOverridden = false;
            if (!Application.isEditor && !Application.isBatchMode) ApplyDisplay();
            Save();
        }

        internal static void SaveDisplayOnQuit()
        {
            if (Application.isEditor || Application.isBatchMode || displayOverridden) return;
            bool changed = Data.fullscreen != Fullscreen;
            Data.fullscreen = Fullscreen;
            if (RememberWindowSize() || changed) Save();
        }

        static bool RememberWindowSize()
        {
            if (Application.isEditor || Application.isBatchMode || Screen.fullScreenMode != FullScreenMode.Windowed)
                return false;
            int width = Screen.width;
            int height = Screen.height;
            if (width <= 0 || height <= 0 || (Data.windowWidth == width && Data.windowHeight == height))
                return false;
            Data.windowWidth = width;
            Data.windowHeight = height;
            return true;
        }

        static void ApplyDisplay()
        {
            var display = Screen.mainWindowDisplayInfo;
            if (Data.fullscreen)
            {
                Screen.SetResolution(display.width, display.height, FullScreenMode.FullScreenWindow);
                return;
            }

            int width = Math.Min(Data.windowWidth > 0 ? Data.windowWidth : 1280, display.workArea.width);
            int height = Math.Min(Data.windowHeight > 0 ? Data.windowHeight : 720, display.workArea.height);
            Screen.SetResolution(width, height, FullScreenMode.Windowed);
        }
    }
}
