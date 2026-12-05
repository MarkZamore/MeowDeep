using System;
using System.IO;
using UnityEngine;

namespace MeowDeep
{
    // The first-run setup after the name: the mist and the spatial sound suggested from the computer, a microphone
    // check with a level meter and the head bob of the camera. It opens once for every SetupVersion.
    public sealed partial class GameScreen
    {
        public const int SetupVersion = 1;
        const int SetupSteps = 3;
        int setupStep;
        readonly MicrophoneCheck micCheck = new MicrophoneCheck();
        Texture2D mistShot, clearShot;
        bool shotsLoaded;

        static bool NeedsSetup => GameSettings.Data.setupVersion < SetupVersion;

        // `suggest` sets the mist and the spatial sound to what suits this computer before the player decides.
        void OpenSetup(bool suggest)
        {
            if (suggest)
            {
                var p = GameSettings.Data;
                p.groundMist = MachineCheck.SuggestMist;
                p.disableBinaural = !MachineCheck.SuggestSpatialSound;
                FloorAtmosphere.ApplySetting();
            }
            setupStep = 0;
            Show(ScreenPage.Setup);
        }

        void SetupStep(int step)
        {
            setupStep = Mathf.Clamp(step, 0, SetupSteps - 1);
            controls.Clear();
            focused = null;
            menuScroll = Vector2.zero;
            menuContentHeight = 0;
        }

        void FinishSetup()
        {
            micCheck.Stop();
            var p = GameSettings.Data;
            int previous = p.setupVersion;
            p.setupVersion = SetupVersion;
            try { GameSettings.Save(); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                p.setupVersion = previous;
                Notify("Не удалось сохранить настройки. " + error.Message);
                return;
            }
            Show(ScreenPage.Main);
        }

        // The microphone listens only on its own step of the setup.
        void TickSetup()
        {
            if (page == ScreenPage.Setup && setupStep == 1) micCheck.Tick();
            else if (micCheck.Recording) micCheck.Stop();
        }

        void SetupPanel()
        {
            var p = GameSettings.Data;
            switch (setupStep)
            {
                case 0:
                    Panel("Графика и звук", 760);
                    StepNote();
                    Note("Видеокарта   " + MachineCheck.Graphics + ",  " + MachineCheck.Gigabytes(MachineCheck.GraphicsMemoryMb));
                    Note("Процессор   " + MachineCheck.Processor + ",  потоков: " + MachineCheck.Threads);
                    Note("Оперативная память   " + MachineCheck.Gigabytes(MachineCheck.MemoryMb));
                    Section("Дымка");
                    Note("Низкий туман медленно стелется у пола на этажах. Он добавляет подземельям глубины, " +
                        "но нагружает видеокарту. Справа видно, как этаж выглядит с дымкой и без неё.");
                    Suggestion(MachineCheck.SuggestMist, MachineCheck.SuggestMist
                        ? "видеокарта справится с ней без потери кадров."
                        : "встроенной или слабой видеокарте она будет стоить кадров.");
                    Toggle("setup/mist", "Дымка", p.groundMist, v => { p.groundMist = v; FloorAtmosphere.ApplySetting(); });
                    Section("Объёмный звук");
                    Note("Каждый звук мира обрабатывается отдельно для левого и правого уха (HRTF). В наушниках слышно, " +
                        "откуда идут шаги, голоса напарников и враги: спереди, сзади, сбоку, сверху или снизу. " +
                        "Обработка идёт на процессоре для каждого звучащего источника.");
                    if (WorldAcoustics.BinauralAvailable)
                    {
                        Suggestion(MachineCheck.SuggestSpatialSound, MachineCheck.SuggestSpatialSound
                            ? "у процессора хватит потоков на обработку звука."
                            : "процессору с " + MachineCheck.Threads + " потоками она отнимет кадры.");
                        Toggle("setup/binaural", "Объёмный звук", !p.disableBinaural, v => p.disableBinaural = !v);
                    }
                    else Note("Сейчас недоступно: Windows выводит звук не в стерео.");
                    ActionRow("setup/next", "Далее", () => SetupStep(1));
                    break;
                case 1:
                    Panel("Проверка микрофона", 470);
                    StepNote();
                    ActionRow("setup/microphone", "Микрофон     " + SoundDevices.MicrophoneLabel, SoundDevices.NextMicrophone);
                    if (SoundDevices.Microphones.Length == 0)
                        Note("Микрофон не найден. Голосовой чат и голосовые команды заработают, когда вы его подключите.", 60);
                    else
                    {
                        if (micCheck.Recording && string.IsNullOrEmpty(p.microphone))
                            Note("Слушаем: " + micCheck.Device);
                        Note("Скажите что-нибудь: шкала покажет, насколько громко вас слышно.");
                        MicrophoneMeter();
                        bool heard = Time.unscaledTime - micCheck.HeardAt < 1.2f;
                        Note(!micCheck.Recording ? "Подключаемся к микрофону…"
                            : heard ? "Слышим вас: голос дойдёт до напарников и команд."
                            : "Пока тихо. Если шкала не двигается, выберите другой микрофон.");
                        Note("В игре микрофон включает клавиша рации " + CrewControls.Label("radio") + ".");
                    }
                    ActionRow("setup/next", "Далее", () => SetupStep(2));
                    ActionRow("setup/back", "Назад", () => SetupStep(0));
                    break;
                default:
                    Panel("Покачивание камеры", 400);
                    StepNote();
                    Note("При ходьбе и беге голова кота покачивается, а в поворотах и при приземлении камера наклоняется. " +
                        "Если от этого укачивает, выключите покачивание: управление и шаги останутся прежними.");
                    Toggle("setup/sway", "Покачивание камеры", p.cameraSway, v => p.cameraSway = v);
                    Note("Эти настройки можно поменять позже в разделе «Настройки».");
                    ActionRow("setup/done", "Готово", FinishSetup);
                    ActionRow("setup/back", "Назад", () => SetupStep(1));
                    break;
            }
        }

        void StepNote() => Note("Шаг " + (setupStep + 1) + " из " + SetupSteps, 28);

        void Section(string caption) => Text(Row(32), caption, 23, Brass, TextAnchor.LowerLeft, true);

        void Suggestion(bool on, string reason) =>
            Note("Рекомендуем " + (on ? "включить" : "выключить") + ": " + reason);

        void MicrophoneMeter()
        {
            var line = Row(26);
            var rail = new Rect(line.x, line.center.y - 6, line.width - 64, 12);
            bool loud = micCheck.Level >= VoiceRules.SpeechLoudness;
            Theme.Meter(rail, micCheck.Level, loud ? Brass : Paper);
            // The mark where speech starts to count, and the loudest moment of the last second and a half.
            Box(new Rect(rail.x + rail.width * VoiceRules.SpeechLoudness - 1, rail.y - 4, 2, rail.height + 8), Muted);
            if (micCheck.Peak > .01f)
                Box(new Rect(rail.x + rail.width * Mathf.Clamp01(micCheck.Peak) - 1, rail.y, 3, rail.height), Paper);
            Text(new Rect(rail.xMax + 8, line.y, 56, line.height), Mathf.RoundToInt(micCheck.Level * 100) + "%", 18,
                Muted, TextAnchor.MiddleRight);
        }

        // Screenshots of the same corner of a floor with and without the mist, right of the menu column.
        // Clicking one picks it.
        void SetupPictures()
        {
            if (setupStep != 0) return;
            if (!shotsLoaded)
            {
                shotsLoaded = true;
                mistShot = Resources.Load<Texture2D>("MeowSetup/mist-on");
                clearShot = Resources.Load<Texture2D>("MeowSetup/mist-off");
            }
            float left = canvas.width * ColumnFraction + 36, width = canvas.width - left - 36;
            if (width < 280) return;
            float gap = 22, picture = (width - gap) * .5f, height = picture * 9f / 16f;
            float limit = canvas.height * .5f;
            if (height > limit) { height = limit; picture = height * 16f / 9f; }
            float total = picture * 2 + gap;
            float x = left + (width - total) * .5f, top = canvas.center.y - (height + 92) * .5f;
            Box(new Rect(x - 18, top - 18, total + 36, height + 110), new Color(0, 0, 0, .62f));
            Text(new Rect(x, top - 6, total, 36), "Как выглядит этаж", 24, Paper, TextAnchor.MiddleCenter, true);
            var p = GameSettings.Data;
            ShotFrame(new Rect(x, top + 38, picture, height), mistShot, "С дымкой", p.groundMist, true);
            ShotFrame(new Rect(x + picture + gap, top + 38, picture, height), clearShot, "Без дымки", !p.groundMist, false);
        }

        void ShotFrame(Rect rect, Texture2D shot, string caption, bool chosen, bool mist)
        {
            if (chosen) Box(new Rect(rect.x - 4, rect.y - 4, rect.width + 8, rect.height + 8), Brass);
            if (shot) GUI.DrawTexture(rect, shot, ScaleMode.ScaleAndCrop);
            else
            {
                Box(rect, new Color(.1f, .11f, .12f, 1));
                Text(rect, "Нет снимка", 18, Muted, TextAnchor.MiddleCenter);
            }
            Text(new Rect(rect.x, rect.yMax + 8, rect.width, 28), caption + (chosen ? "  (выбрано)" : ""), 19,
                chosen ? Brass : Muted, TextAnchor.MiddleCenter, chosen);
            if (GUI.Button(rect, GUIContent.none, GUIStyle.none) && capture == null)
                Click(() => { GameSettings.Data.groundMist = mist; FloorAtmosphere.ApplySetting(); });
        }
    }
}
