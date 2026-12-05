using UnityEngine;

namespace MeowDeep
{
    // Plays the game on the speakers chosen in the settings. Unity mixes for the system default device;
    // with another device chosen, the listener hands its final mix to a WASAPI stream on that device and
    // stays silent itself. If the device fails, sound returns to the default device until it is back.
    [DefaultExecutionOrder(-290)]
    public sealed class SpeakerRoute : MonoBehaviour
    {
        const float Retry = 3f, ListenerCheck = .5f;
        static SpeakerRoute instance;
        static volatile WasapiOutput output;
        string routed = "";
        float retryAt, listenerAt;
        AudioListener listener;

        // Why the chosen speakers are not playing, for the settings page.
        public static string Problem { get; private set; } = "";
        public static bool Routed => output != null && output.Live;
        internal static AudioListener Listener => instance && instance.listener && instance.listener.isActiveAndEnabled
            ? instance.listener : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (!instance) new GameObject("MeowDeep Speakers").AddComponent<SpeakerRoute>();
        }

        void Awake()
        {
            if (instance && instance != this) { Destroy(gameObject); return; }
            instance = this;
            DontDestroyOnLoad(gameObject);
            AudioSettings.OnAudioConfigurationChanged += Reconfigured;
        }

        void OnDestroy()
        {
            if (instance != this) return;
            AudioSettings.OnAudioConfigurationChanged -= Reconfigured;
            Stop();
            instance = null;
        }

        void OnApplicationQuit() => Stop();

        // Unity restarted its output, possibly at another rate: open the stream again.
        void Reconfigured(bool deviceChanged)
        {
            Stop();
            retryAt = 0;
        }

        void Update()
        {
            KeepTap();
            bool windows = Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor;
            string wanted = windows ? GameSettings.Data.speakers ?? "" : "";
            var current = output;
            if (current != null && current.Failed)
            {
                Problem = current.Failure + ". Звук идёт на устройство по умолчанию.";
                Stop();
                retryAt = Time.unscaledTime + Retry;
            }
            if (wanted != routed)
            {
                Stop();
                routed = wanted;
                retryAt = 0;
                Problem = "";
            }
            if (output != null || routed == "" || Time.unscaledTime < retryAt) return;
            if (!SoundDevices.SpeakerConnected(routed))
            {
                Problem = "Динамики не подключены. Звук идёт на устройство по умолчанию.";
                retryAt = Time.unscaledTime + Retry;
                return;
            }
            output = new WasapiOutput(routed, AudioSettings.outputSampleRate, Channels(AudioSettings.speakerMode));
            Problem = "";
        }

        // Every scene brings its own camera and listener: give the active one the tap.
        void KeepTap()
        {
            if (listener && listener.isActiveAndEnabled) return;
            if (Time.unscaledTime < listenerAt) return;
            listenerAt = Time.unscaledTime + ListenerCheck;
            foreach (var candidate in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
            {
                if (!candidate.isActiveAndEnabled) continue;
                listener = candidate;
                listenerAt = 0f;
                if (!listener.TryGetComponent<SpeakerTap>(out _)) listener.gameObject.AddComponent<SpeakerTap>();
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
                if (SteamAudio.SteamAudioManager.Singleton)
                    SteamAudio.SteamAudioManager.NotifyAudioListenerChangedTo(listener.transform);
#endif
                break;
            }
        }

        static void Stop()
        {
            var old = output;
            output = null;
            old?.Dispose();
        }

        internal static int Channels(AudioSpeakerMode mode) => mode switch
        {
            AudioSpeakerMode.Mono => 1,
            AudioSpeakerMode.Quad => 4,
            AudioSpeakerMode.Surround => 5,
            AudioSpeakerMode.Mode5point1 => 6,
            AudioSpeakerMode.Mode7point1 => 8,
            _ => 2,
        };

        // Audio thread: the listener's final mix.
        internal static void Feed(float[] data, int channels)
        {
            var current = output;
            if (current == null || current.Failed || current.Channels != channels) return;
            current.Write(data);
            if (current.Live) System.Array.Clear(data, 0, data.Length);
        }
    }
}
