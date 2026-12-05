
using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.Video;

namespace MeowDeep
{
    public sealed partial class ScreenCinema
    {
        VideoPlayer floorFilmVideo;
        GUIStyle floorFilmSkipStyle;
        bool floorFilmRequested, floorFilmFailed, floorFilmStarted;
        bool floorFilmWantsSkip, floorFilmNearEnd, floorFilmFromStart, floorFilmObserved;
        string floorFilmRun;
        int floorFilmEpoch, floorFilmFloor;
        double floorFilmCorrection, floorFilmNextReport;

        void UpdateFloorFilm()
        {
            var state = Expedition.I?.State;
            Scene activeScene = SceneManager.GetActiveScene();
            FloorCutscenePause.Sync(state, activeScene);
            bool matchingScene = state != null && FloorCutscene.Supports(state.floor) &&
                                 !state.transitioning && activeScene.name == state.scene;
            bool sameVisit = matchingScene && floorFilmEpoch == state.sceneEpoch && floorFilmFloor == state.floor &&
                             floorFilmRun == state.runId;
            if (floorFilmRequested && !sameVisit) ReleaseFloorFilm();
            if (!matchingScene ||
                state.cutscenePhase is FloorCutscenePhase.Locked or FloorCutscenePhase.Seen)
            {
                if (floorFilmRequested)
                {
                    if (state.cutscenePhase == FloorCutscenePhase.Seen && floorFilmObserved)
                    {
                        if (!state.cutsceneSkipped && !floorFilmFailed && floorFilmFromStart && floorFilmNearEnd)
                            GameSettings.RememberCutsceneViewing(state.floor, state.runId);
                        if (state.cutsceneWitness == Expedition.I.LocalId)
                            GameScreen.ShowLiftThought(state.floor);
                    }
                    ReleaseFloorFilm();
                }
                return;
            }

            bool playing = FloorCutscene.Playing(state);
            if (playing)
            {
                floorFilmObserved = true;
                UpdateFloorFilmVote(state);
            }
            if (!floorFilmRequested)
            {
                floorFilmRequested = true;
                floorFilmRun = state.runId;
                floorFilmEpoch = state.sceneEpoch;
                floorFilmFloor = state.floor;
                var footage = Resources.Load<VideoClip>(FloorCutscene.Clip(state.floor));
                if (!footage)
                {
                    floorFilmFailed = true;
                    return;
                }
                floorFilmVideo = gameObject.AddComponent<VideoPlayer>();
                floorFilmVideo.playOnAwake = false;
                floorFilmVideo.clip = footage;
                floorFilmVideo.audioOutputMode = VideoAudioOutputMode.None;
                floorFilmVideo.renderMode = VideoRenderMode.APIOnly;
                floorFilmVideo.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
                floorFilmVideo.waitForFirstFrame = true;
                floorFilmVideo.skipOnDrop = true;
                floorFilmVideo.errorReceived += FloorFilmVideoError;
                floorFilmVideo.Prepare();
            }

            if (floorFilmFailed || !playing || !floorFilmVideo || !floorFilmVideo.isPrepared)
                return;
            if (!RadioLink.CanAdvance)
            {
                floorFilmVideo.Pause();
                return;
            }

            float duration = FloorCutscene.Duration(state.floor);
            double elapsed = Math.Min(duration - .05, duration - state.cutsceneTime);
            double now = Time.unscaledTimeAsDouble;
            if (!floorFilmStarted || now >= floorFilmCorrection && Math.Abs(floorFilmVideo.time - elapsed) > .65)
            {
                floorFilmStarted = true;
                floorFilmVideo.time = elapsed;
                floorFilmCorrection = now + .85;
            }
            if (!floorFilmVideo.isPlaying && state.cutsceneTime > .15f) floorFilmVideo.Play();
            if (floorFilmStarted && floorFilmVideo.texture && floorFilmVideo.frame >= 0 && floorFilmVideo.frameRate > 0)
            {
                double shown = floorFilmVideo.frame / floorFilmVideo.frameRate;
                if (elapsed <= 1 && shown <= 1) floorFilmFromStart = true;
                if (shown >= duration - .8f) floorFilmNearEnd = true;
            }
        }

        void UpdateFloorFilmVote(WorldState state)
        {
            if (!RadioLink.CanAdvance || !GameSettings.SawCutsceneInAnotherRun(state.floor, state.runId)) return;
            if (FloorCutscene.CanVote(state) && Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                floorFilmWantsSkip = true;
                consumedFrame = Time.frameCount;
                floorFilmNextReport = 0;
            }
            double now = Time.unscaledTimeAsDouble;
            if (now < floorFilmNextReport) return;
            string id = Expedition.I.LocalId;
            if (!FloorCutscene.KnowsViewer(state, id)) RadioLink.SendCutsceneViewer(false);
            else if (floorFilmWantsSkip && FloorCutscene.CanVote(state) && !FloorCutscene.HasVote(state, id))
                RadioLink.SendCutsceneViewer(true);
            else return;
            floorFilmNextReport = now + .45;
        }

        void FloorFilmVideoError(VideoPlayer source, string message)
        {
            floorFilmFailed = true;
            Debug.LogWarning("[MeowDeep] Floor cutscene playback: " + message);
        }

        bool DrawFloorFilm()
        {
            var state = Expedition.I?.State;
            if (!FloorCutscene.Playing(state)) return false;
            if (Event.current.type != EventType.Repaint) return true;
            var screen = new Rect(0, 0, Screen.width, Screen.height);
            Color tint = GUI.color;
            int depth = GUI.depth;
            GUI.depth = -9000;
            GUI.color = Color.black;
            GUI.DrawTexture(screen, Texture2D.whiteTexture);
            if (!floorFilmFailed && floorFilmStarted && floorFilmVideo && floorFilmVideo.texture)
            {
                float elapsed = FloorCutscene.Duration(state.floor) - state.cutsceneTime;
                float fade = Mathf.Clamp01(Mathf.Min(elapsed, state.cutsceneTime) / .22f);
                GUI.color = new Color(1f, 1f, 1f, fade);
                GUI.DrawTexture(screen, floorFilmVideo.texture, ScaleMode.ScaleToFit);
            }
            if (FloorCutscene.CanVote(state) && GameSettings.SawCutsceneInAnotherRun(state.floor, state.runId))
            {
                floorFilmSkipStyle ??= new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleRight, wordWrap = false, font = GameTypography.Font
                };
                floorFilmSkipStyle.fontSize = Mathf.Max(14, Screen.height / 42);
                floorFilmSkipStyle.normal.textColor = Color.white;
                int pad = floorFilmSkipStyle.fontSize;
                string action = FloorCutscene.HasVote(state, Expedition.I.LocalId)
                    ? "Голос учтён" : "Esc — пропустить";
                string label = $"{action} ({FloorCutscene.CountVotes(state)}/{state.crew.Length})";
                float width = floorFilmSkipStyle.CalcSize(new GUIContent(label)).x + pad;
                var box = new Rect(screen.width - pad - width, pad, width, pad * 1.9f);
                GUI.color = new Color(0f, 0f, 0f, .72f);
                GUI.DrawTexture(box, Texture2D.whiteTexture);
                DrawStoryLabel(new Rect(box.x, box.y, box.width - pad * .45f, box.height), label, floorFilmSkipStyle);
            }
            GUI.depth = depth;
            GUI.color = tint;
            return true;
        }

        void ReleaseFloorFilm()
        {
            if (floorFilmVideo)
            {
                floorFilmVideo.errorReceived -= FloorFilmVideoError;
                floorFilmVideo.Stop();
                Destroy(floorFilmVideo);
            }
            floorFilmVideo = null;
            floorFilmRequested = floorFilmStarted = floorFilmFailed = false;
            floorFilmWantsSkip = floorFilmNearEnd = floorFilmFromStart = floorFilmObserved = false;
            floorFilmRun = null;
            floorFilmCorrection = floorFilmNextReport = 0;
        }
    }
}
