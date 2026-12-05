using UnityEngine;

namespace MeowDeep
{
    public sealed partial class GameScreen
    {
        const float VoiceToast = 2.6f;

        void VoiceHud()
        {
            var game = Expedition.I;
            if (game == null || Local == null) return;
            float w = canvas.width, h = canvas.height;
            float age = Time.unscaledTime - VoiceEar.LastTime;
            if (age < VoiceToast && !string.IsNullOrEmpty(VoiceEar.LastText))
            {
                var command = VoiceEar.LastCommand;
                string line = "«" + VoiceEar.LastText + "»" + (command == VoiceCommand.None ? "" :
                    "   " + VoiceLexicon.Caption(command, VoiceEar.Language));
                var rect = new Rect(canvas.center.x - 230, h * .62f, 460, 38);
                float alpha = Mathf.Clamp01((VoiceToast - age) / .5f);
                Theme.Panel(rect, hud: true, opacity: alpha);
                Color ink = command == VoiceCommand.None ? Muted : Brass;
                ink.a = alpha;
                Text(rect, line, 19, ink, TextAnchor.MiddleCenter, command != VoiceCommand.None);
            }
        }
    }
}
