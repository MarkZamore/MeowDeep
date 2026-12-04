using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeowDeep
{
    // The microphone and speakers chosen in the sound settings. An empty choice follows Windows.
    public static class SoundDevices
    {
        const int LabelLength = 38;
        static string[] inputs = Array.Empty<string>();
        static List<SpeakerDevice> outputs = new List<SpeakerDevice>();
        static float inputsAt = float.NegativeInfinity, outputsAt = float.NegativeInfinity;

        // Unity's microphone names, read at most once a second.
        public static string[] Microphones
        {
            get
            {
                float now = Time.unscaledTime;
                if (now - inputsAt > 1 || now < inputsAt)
                {
                    inputs = UnityEngine.Microphone.devices;
                    inputsAt = now;
                }
                return inputs;
            }
        }

        // Output devices Windows lists as active, read at most every two seconds.
        public static IReadOnlyList<SpeakerDevice> Speakers
        {
            get
            {
                float now = Time.unscaledTime;
                if (now - outputsAt > 2 || now < outputsAt)
                {
                    outputsAt = now;
                    try { outputs = Wasapi.Speakers(); }
                    catch (Exception e)
                    {
                        outputs = new List<SpeakerDevice>();
                        Debug.LogWarning("MeowDeep: could not list speakers. " + e.Message);
                    }
                }
                return outputs;
            }
        }

        // The microphone voice chat and voice commands record from. Null: the chosen one is not connected
        // or none is chosen, so each recorder takes the first one Windows lists.
        public static string Microphone => Resolve(GameSettings.Data.microphone, Microphones);

        public static string Resolve(string chosen, IReadOnlyList<string> connected)
        {
            if (string.IsNullOrEmpty(chosen) || connected == null) return null;
            foreach (var name in connected)
                if (name == chosen) return chosen;
            return null;
        }

        public static bool SpeakerConnected(string id)
        {
            foreach (var device in Speakers)
                if (device.id == id) return true;
            return false;
        }

        // The choice after current in "default, then every connected device" order.
        public static string Next(string current, IReadOnlyList<string> connected)
        {
            int index = -1;
            for (int i = 0; i < connected.Count; i++)
                if (connected[i] == current) index = i;
            return index + 1 < connected.Count ? connected[index + 1] : "";
        }

        public static void NextMicrophone()
        {
            var data = GameSettings.Data;
            data.microphone = Next(data.microphone, Microphones);
        }

        public static void NextSpeakers()
        {
            var data = GameSettings.Data;
            var list = Speakers;
            var ids = new List<string>(list.Count);
            foreach (var device in list) ids.Add(device.id);
            data.speakers = Next(data.speakers, ids);
            data.speakersName = "";
            foreach (var device in list)
                if (device.id == data.speakers) data.speakersName = device.name;
        }

        public static string MicrophoneLabel
        {
            get
            {
                string chosen = GameSettings.Data.microphone;
                if (string.IsNullOrEmpty(chosen)) return "По умолчанию";
                return Short(chosen) + (Microphone == null ? "  (не подключён)" : "");
            }
        }

        public static string SpeakersLabel
        {
            get
            {
                var data = GameSettings.Data;
                if (string.IsNullOrEmpty(data.speakers)) return "По умолчанию";
                foreach (var device in Speakers)
                    if (device.id == data.speakers) return Short(device.name);
                return Short(string.IsNullOrEmpty(data.speakersName) ? data.speakers : data.speakersName) + "  (не подключены)";
            }
        }

        static string Short(string name) => name.Length <= LabelLength ? name : name.Substring(0, LabelLength - 1) + "…";
    }
}
