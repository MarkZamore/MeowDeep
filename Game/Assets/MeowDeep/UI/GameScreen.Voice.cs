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
            if (game.State.phase == VoiceRoom.Phase) VoiceRoomPanel(h);
        }

        void VoiceRoomPanel(float h)
        {
            string language = GameSettings.Language;
            var area = new Rect(28, 92, 430, Mathf.Min(560, h - 92 - 128));
            Theme.Panel(area, hud: true);
            Box(new Rect(area.x, area.y, 3, area.height), Brass);
            float x = area.x + 16, width = area.width - 32, y = area.y + 10;
            void Line(string value, int size, Color color, bool heavy = false, float height = 24)
            {
                if (y + height > area.yMax - 6) return;
                Text(new Rect(x, y, width, height), value, size, color, TextAnchor.MiddleLeft, heavy, true);
                y += height;
            }
            Line("Проверка голоса", 22, Brass, true, 32);
            Line("Язык: " + VoiceLexicon.LanguageName(language) + "   (Настройки, вкладка Профиль)", 15, Paper);
            Line(VoiceEar.Status, 15, VoiceEar.Recognizing ? Paper : new Color(1, .62f, .45f), false, 40);
            string device = VoiceEar.Device;
            Line("Микрофон: " + (string.IsNullOrEmpty(device) ? (VoiceEar.Hearing ? "голосовой чат" : "включится вместе с рацией") : device), 15, Muted);
            Line(RadioKey.Hint(), 16, VoiceEar.MicOpen ? Brass : Paper, true);

            var meter = new Rect(x, y + 6, width, 10);
            float loudness = VoiceEar.Hearing ? VoiceEar.Loudness : 0;
            Gauge(meter, loudness, VoiceEar.MicOpen ? Color.Lerp(new Color(.63f, .77f, .68f), new Color(.93f, .42f, .22f), loudness) : new Color(.45f, .48f, .5f));
            Box(new Rect(meter.x + meter.width * VoiceRules.QuietLoudness - 1, meter.y - 4, 2, meter.height + 8), Paper);
            y += 22;
            float radius = VoiceRules.NoiseRadius(VoiceEar.NoiseLevel);
            Line((VoiceEar.Hearing ? Mathf.RoundToInt(VoiceEar.Decibels) + " дБ" : "нет звука") +
                 (radius > 0 ? "   слышно за " + radius.ToString("0") + " м" : "   враги не слышат"), 15, Muted);
            string heard = !string.IsNullOrEmpty(VoiceEar.Partial) ? VoiceEar.Partial : VoiceEar.LastText;
            Line("Слышу: " + (string.IsNullOrEmpty(heard) ? "…" : heard), 16, Paper);
            Line("Команда: " + (VoiceEar.LastCommand == VoiceCommand.None ? "нет" :
                VoiceLexicon.Caption(VoiceEar.LastCommand, language) + "   " + VoiceEar.LastConfidence.ToString("0.00")), 16, Paper);
            Line("Алтарь: " + AltarProgress(Expedition.I.State, language), 16, Paper);
            y += 6;
            Box(new Rect(x, y, width, 1), new Color(Paper.r, Paper.g, Paper.b, .25f));
            y += 6;
            foreach (var command in VoiceLexicon.All())
            {
                var phrases = VoiceLexicon.Phrases(command, language);
                string examples = string.Join(", ", phrases, 0, Mathf.Min(3, phrases.Length));
                Line(VoiceLexicon.Caption(command, language) + ":  " + examples, 15, Paper, false, 22);
            }
            y += 4;
            Line("Смотрите на дверь, решётку, лампу или рычаг. Дверь в нише откроется словом, когда рычаг включён. Страж за дверью слеп и идёт на звук. " +
                "За аркой на западе алтарь пятого этажа: «старт», затем слова над пьедесталом.", 14, Muted, false, 76);
        }

        static string AltarProgress(WorldState state, string language) => state.ritual switch
        {
            RitualRules.Chanting => "«" + VoiceLexicon.RitualCaption(state.ritualWord, language) + "»   " +
                state.ritualCount + " из " + RitualRules.Needed + ", ошибок " + state.ritualMisses,
            RitualRules.Done => "пройден, «" + VoiceLexicon.Caption(VoiceCommand.Begin, language).ToLowerInvariant() + "» начнёт заново",
            _ => "ждёт «" + VoiceLexicon.Caption(VoiceCommand.Begin, language).ToLowerInvariant() + "»",
        };
    }
}
