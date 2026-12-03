using System;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;

namespace MeowDeep
{
    [Serializable]
    public sealed class Preferences
    {
        public string installationId, playerName = "", hostAddress = "127.0.0.1", steamId = "";
        public bool fullscreen, vSync = true, showFps, showPing, signalNoise = true;
        public float sensitivity = 1f, brightness = 1f;
        public float masterVolume = .85f, musicVolume = .55f, worldVolume = .85f, voiceVolume = 1f, uiVolume = .8f;
        public int radioMode = 2;
        public string[] bindings;
    }

    public static class GameSettings
    {
        static Preferences data;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        public static string UserData => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "UserData"));
        static string Filename => Path.Combine(UserData, "settings.json");
        public static Preferences Data => data ?? Load();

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
                if (string.IsNullOrWhiteSpace(data.playerName)) data.playerName = Environment.UserName;
                data.sensitivity = Mathf.Clamp(data.sensitivity, .1f, 3f);
                data.brightness = Mathf.Clamp(data.brightness, .5f, 1.5f);
                data.radioMode = Mathf.Clamp(data.radioMode, 0, 2);
                data.bindings = CrewControls.Repair(data.bindings);
                if (fresh) Write();
            }
            finally { gate.ReleaseMutex(); }
            return data;
        }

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
            if (!Application.isEditor)
            {
                var mode = Data.fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
                if (Screen.fullScreenMode != mode) Screen.fullScreenMode = mode;
            }
            Soundscape.ApplyLevels();
        }
    }
}
