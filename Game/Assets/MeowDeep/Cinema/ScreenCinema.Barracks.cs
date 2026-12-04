
using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Video;

namespace MeowDeep
{
    public sealed partial class ScreenCinema
    {
        VideoPlayer barracksVideo;
        bool barracksRequested, barracksFailed, barracksStarted;
        double barracksCorrection;

        void UpdateBarracks()
        {
            var state = Expedition.I?.State;
            if (state == null || state.scene != "Floor5" || state.transitioning ||
                SceneManager.GetActiveScene().name != state.scene ||
                state.barracksScene is BarracksScene.Locked or BarracksScene.Seen)
            {
                if (barracksRequested) ReleaseBarracks();
                return;
            }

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
            barracksCorrection = 0;
        }
    }
}
