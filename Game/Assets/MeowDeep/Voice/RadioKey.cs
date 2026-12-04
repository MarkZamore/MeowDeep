using UnityEngine;

namespace MeowDeep
{
    // One answer to "is the microphone on" for the LAN radio, Photon Voice, voice commands and enemy hearing.
    // Settings choose voice activation (always on), a toggle on the radio key or holding it (V by default).
    public static class RadioKey
    {
        public const int VoiceActivation = 0, Toggle = 1, Hold = 2;
        static int mode = -1, frame = -1;
        static bool toggled;

        public static bool Open
        {
            get
            {
                Tick();
                if (mode == VoiceActivation) return true;
                return mode == Toggle ? toggled : !GameScreen.BlocksInput && CrewControls.Held("radio");
            }
        }

        static void Tick()
        {
            if (frame == Time.frameCount) return;
            frame = Time.frameCount;
            int current = GameSettings.Data.radioMode;
            if (current != mode) { mode = current; toggled = false; }
            if (mode == Toggle && !GameScreen.BlocksInput && CrewControls.Pressed("radio")) toggled = !toggled;
        }

        public static string Hint()
        {
            string key = CrewControls.Label("radio");
            switch (GameSettings.Data.radioMode)
            {
                case VoiceActivation: return "Микрофон включён всегда";
                case Toggle: return "Нажмите " + key + ", чтобы включить микрофон";
                default: return "Удерживайте " + key + " и говорите";
            }
        }
    }
}
