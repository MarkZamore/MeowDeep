
using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.Video;

namespace MeowDeep
{
    public sealed partial class ScreenCinema
    {
        VideoPlayer barracksVideo;
        GUIStyle barracksSkipStyle;
        bool barracksRequested, barracksFailed, barracksStarted;
        bool barracksWantsSkip, barracksNearEnd;
        string barracksWatchedRun;
        int barracksWatchedEpoch;
        double barracksCorrection, barracksNextReport;

        void UpdateBarracks()
        {
            var state = Expedition.I?.State;
            if (state == null || state.scene != "Floor5" || state.transitioning ||
                SceneManager.GetActiveScene().name != state.scene ||
                state.barracksScene is BarracksScene.Locked or BarracksScene.Seen)
            {
                if (barracksRequested)
                {
                    if (state?.barracksScene == BarracksScene.Seen && !state.barracksSkipped && !barracksFailed &&
                        barracksNearEnd && barracksWatchedRun == state.runId && barracksWatchedEpoch == state.sceneEpoch)
                        GameSettings.RememberBarracksViewing(state.runId);
                    ReleaseBarracks();
                }
                return;
            }

            if (BarracksFinale.Playing(state)) UpdateBarracksVote(state);
            if (!barracksRequested)
            {
                barracksRequested = true;
                var footage = Resources.Load<VideoClip>(BarracksFinale.Clip);
                if (!footage)
                {
                    barracksFailed = true;
                    return;
                }
                barracksVideo = gameObject.AddComponent<VideoPlayer>();
                barracksVideo.playOnAwake = false;
                barracksVideo.clip = footage;
                barracksVideo.audioOutputMode = VideoAudioOutputMode.None;
                barracksVideo.renderMode = VideoRenderMode.APIOnly;
                barracksVideo.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
                barracksVideo.waitForFirstFrame = true;
                barracksVideo.skipOnDrop = true;
                barracksVideo.errorReceived += BarracksVideoError;
                barracksVideo.Prepare();
            }

            if (barracksFailed || !BarracksFinale.Playing(state) || !barracksVideo || !barracksVideo.isPrepared)
                return;
            if (!RadioLink.CanAdvance)
            {
                barracksVideo.Pause();
                return;
            }

            double elapsed = Math.Min(BarracksFinale.Duration - .05, BarracksFinale.Duration - state.barracksTime);
            double now = Time.unscaledTimeAsDouble;
            if (!barracksStarted || now >= barracksCorrection && Math.Abs(barracksVideo.time - elapsed) > .65)
            {
                barracksStarted = true;
                barracksVideo.time = elapsed;
                barracksCorrection = now + .85;
            }
            if (!barracksVideo.isPlaying && state.barracksTime > .15f) barracksVideo.Play();
            if (barracksStarted && barracksVideo.texture && barracksVideo.frame >= 0 && barracksVideo.frameRate > 0)
            {
                double shown = barracksVideo.frame / barracksVideo.frameRate;
                if (elapsed <= 1 && shown <= 1)
                {
                    barracksWatchedRun = state.runId;
                    barracksWatchedEpoch = state.sceneEpoch;
                }
                if (shown >= BarracksFinale.Duration - .8f) barracksNearEnd = true;
            }
        }

        void UpdateBarracksVote(WorldState state)
        {
            if (!RadioLink.CanAdvance || !GameSettings.SawBarracksInAnotherRun(state.runId)) return;
            if (BarracksFinale.CanVote(state) && Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                barracksWantsSkip = true;
                consumedFrame = Time.frameCount;
                barracksNextReport = 0;
            }
            double now = Time.unscaledTimeAsDouble;
            if (now < barracksNextReport) return;
            string id = Expedition.I.LocalId;
            if (!BarracksFinale.KnowsViewer(state, id)) RadioLink.SendBarracksViewer(false);
            else if (barracksWantsSkip && BarracksFinale.CanVote(state) && !BarracksFinale.HasVote(state, id))
                RadioLink.SendBarracksViewer(true);
            else return;
            barracksNextReport = now + .45;
        }

        void BarracksVideoError(VideoPlayer source, string message)
        {
            barracksFailed = true;
            Debug.LogWarning("[MeowDeep] Barracks cutscene playback: " + message);
        }

        bool DrawBarracks()
        {
            var state = Expedition.I?.State;
            if (!BarracksFinale.Playing(state)) return false;
            if (Event.current.type != EventType.Repaint) return true;
            var screen = new Rect(0, 0, Screen.width, Screen.height);
            Color tint = GUI.color;
            int depth = GUI.depth;
            GUI.depth = -9000;
            GUI.color = Color.black;
            GUI.DrawTexture(screen, Texture2D.whiteTexture);
            if (!barracksFailed && barracksStarted && barracksVideo && barracksVideo.texture)
            {
                float elapsed = BarracksFinale.Duration - state.barracksTime;
                float fade = Mathf.Clamp01(Mathf.Min(elapsed, state.barracksTime) / .22f);
                GUI.color = new Color(1f, 1f, 1f, fade);
                GUI.DrawTexture(screen, barracksVideo.texture, ScaleMode.ScaleToFit);
            }
            if (BarracksFinale.CanVote(state) && GameSettings.SawBarracksInAnotherRun(state.runId))
            {
                barracksSkipStyle ??= new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleRight, wordWrap = false, font = GameTypography.Font
                };
                barracksSkipStyle.fontSize = Mathf.Max(14, Screen.height / 42);
                barracksSkipStyle.normal.textColor = Color.white;
                int pad = barracksSkipStyle.fontSize;
                string action = BarracksFinale.HasVote(state, Expedition.I.LocalId)
                    ? "Голос учтён" : "Esc — пропустить";
                string label = $"{action} ({BarracksFinale.CountVotes(state)}/{state.crew.Length})";
                float width = barracksSkipStyle.CalcSize(new GUIContent(label)).x + pad;
                var box = new Rect(screen.width - pad - width, pad, width, pad * 1.9f);
                GUI.color = new Color(0f, 0f, 0f, .72f);
                GUI.DrawTexture(box, Texture2D.whiteTexture);
                DrawStoryLabel(new Rect(box.x, box.y, box.width - pad * .45f, box.height), label, barracksSkipStyle);
            }
            GUI.depth = depth;
            GUI.color = tint;
            return true;
        }

        void ReleaseBarracks()
        {
            if (barracksVideo)
            {
                barracksVideo.errorReceived -= BarracksVideoError;
                barracksVideo.Stop();
                Destroy(barracksVideo);
            }
            barracksVideo = null;
            barracksRequested = barracksStarted = barracksFailed = false;
            barracksWantsSkip = barracksNearEnd = false;
            barracksWatchedRun = null;
            barracksCorrection = barracksNextReport = 0;
        }
    }
}
