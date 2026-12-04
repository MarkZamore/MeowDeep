using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeowDeep
{
    internal sealed class MerchantVisit
    {
        bool greeted;
        float unseenSince = float.PositiveInfinity;

        internal void Addressed()
        {
            greeted = true;
            unseenSince = float.PositiveInfinity;
        }

        internal bool Observe(bool visible, bool canGreet, float now)
        {
            if (!visible)
            {
                unseenSince = Mathf.Min(now, unseenSince);
                if (now - unseenSince >= 20f) greeted = false;
                return false;
            }
            if (now - unseenSince >= 20f) greeted = false;
            unseenSince = float.PositiveInfinity;
            if (greeted || !canGreet) return false;
            Addressed();
            return true;
        }

        internal static bool Visible(Vector3 eyes, Vector3 target, Station counter, string buyerId)
        {
            Vector3 direction = target - eyes;
            float distance = direction.magnitude;
            if (distance > 12f) return false;
            if (distance < .001f) return true;
            foreach (var hit in Physics.RaycastAll(eyes, direction / distance, distance,
                         Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.gameObject == counter.gameObject) continue;
                var actor = hit.collider.GetComponentInParent<ActorView>();
                if (!actor || actor.Id != buyerId) return false;
            }
            return true;
        }
    }

    public sealed partial class GameScreen
    {
        readonly MerchantDialogue merchantDialogue = new MerchantDialogue();
        MerchantVisit merchantVisit;
        Transform merchantLeftEye, merchantRightEye;
        Station merchantCounter;
        float nextMerchantCheck;
        string merchantLine;
        internal static string MerchantSubtitle => instance ? instance.merchantLine : null;
        float lineStart, lineEnd;
        const float RevealTime = .7f, BounceTime = .24f, FadeTime = .18f;

        void EnterMerchantScene()
        {
            merchantLine = null;
            merchantLeftEye = merchantRightEye = null;
            merchantCounter = null;
            merchantVisit = new MerchantVisit();
            nextMerchantCheck = 0;
            var map = WorldMap.Current;
            if (!map || map.floor < 1 || map.floor > 4 || map.gameObject.scene.name != scene) return;
            var mouse = map.transform.Find("Layout/MouseSeller");
            if (!mouse) return;
            foreach (var bone in mouse.GetComponentsInChildren<Transform>())
            {
                if (bone.name == "Eye.L") merchantLeftEye = bone;
                if (bone.name == "Eye.R") merchantRightEye = bone;
            }
            merchantCounter = Array.Find(map.GetComponentsInChildren<Station>(), s => s.kind == StationKind.Shop);
        }

        void MerchantSays(MerchantCue cue)
        {
            var map = WorldMap.Current;
            if (!map || !Expedition.I.ShopsOpen || Local?.CanAct != true) return;
            merchantVisit?.Addressed();
            merchantLine = merchantDialogue.Pick(map.floor, cue);
            if (merchantLine == null) return;
            lineStart = Time.unscaledTime;
            lineEnd = lineStart + RevealTime + Mathf.Clamp(merchantLine.Length / 16f, 2f, 5f) + FadeTime;
        }

        void UpdateMerchant()
        {
            float now = Time.unscaledTime;
            if (Local?.CanAct != true || !Expedition.I.ShopsOpen)
            {
                merchantLine = null;
                return;
            }
            if (now >= lineEnd) merchantLine = null;
            if (now < nextMerchantCheck || !merchantCounter || !merchantLeftEye || !merchantRightEye) return;
            nextMerchantCheck = now + .2f;
            Vector3 eyes = (merchantLeftEye.position + merchantRightEye.position) * .5f;
            bool visible = MerchantVisit.Visible(eyes, CrewMotion.Eyes(Local), merchantCounter, Local.id);
            bool canGreet = page == ScreenPage.Play && !ScreenCinema.BlocksInput && !DirectorConsole.BlocksInput && merchantLine == null;
            if (merchantVisit.Observe(visible, canGreet, now)) MerchantSays(MerchantCue.Greet);
        }

        GUIStyle merchantStyle;
        string layoutText;
        float layoutWidth;
        struct Letter { public GUIContent glyph; public Vector2 position; }
        readonly List<Letter> letters = new List<Letter>();
        float subtitleHeight;

        void LayoutSubtitle(float maxWidth)
        {
            merchantStyle ??= new GUIStyle(plain) { fontSize = 35, alignment = TextAnchor.UpperLeft, wordWrap = false,
                clipping = TextClipping.Overflow };
            layoutText = merchantLine;
            layoutWidth = maxWidth;
            letters.Clear();
            var rows = new List<string>();
            string row = "";
            float Width(string s) => merchantStyle.CalcSize(new GUIContent(s)).x;
            foreach (string word in merchantLine.Split(' '))
            {
                string candidate = row.Length == 0 ? word : row + " " + word;
                if (row.Length > 0 && Width(candidate) > maxWidth)
                {
                    rows.Add(row);
                    row = word;
                }
                else row = candidate;
            }
            rows.Add(row);
            float y = 0;
            foreach (string value in rows)
            {
                var content = new GUIContent(value);
                float width = Width(value);
                var area = new Rect(0, 0, width + 8, 50);
                for (int i = 0; i < value.Length; i++)
                {
                    if (value[i] == ' ') continue;
                    float x = merchantStyle.GetCursorPixelPosition(area, content, i).x;
                    letters.Add(new Letter { glyph = new GUIContent(value[i].ToString()), position = new Vector2(x - width * .5f, y) });
                }
                y += 45;
            }
            subtitleHeight = y;
        }

        void DrawMerchantSubtitle()
        {
            if (Event.current.type != EventType.Repaint || merchantLine == null || DirectorConsole.HideHud ||
                (page != ScreenPage.Play && page != ScreenPage.Shop)) return;
            float width = Mathf.Min(canvas.width - 64, 760);
            if (layoutText != merchantLine || layoutWidth != width) LayoutSubtitle(width);
            float bottom = QuickSlotCaptionTop(canvas.height) - 12;
            float top = bottom - subtitleHeight;
            float age = Time.unscaledTime - lineStart;
            float opacity = Mathf.Clamp01((lineEnd - Time.unscaledTime) / FadeTime);
            for (int i = 0; i < letters.Count; i++)
            {
                float delay = (RevealTime - BounceTime) * i / Mathf.Max(1, letters.Count - 1);
                float t = Mathf.Clamp01((age - delay) / BounceTime);
                if (t == 0) break;
                Letter letter = letters[i];
                var rect = new Rect(canvas.center.x + letter.position.x,
                    top + letter.position.y - 6 * Mathf.Sin(Mathf.PI * t), 52, 48);
                float alpha = opacity * Mathf.Min(1, t * 3);
                merchantStyle.normal.textColor = new Color(.03f, .025f, .025f, alpha * .95f);
                GUI.Label(new Rect(rect.x + 1.5f, rect.y + 2, rect.width, rect.height), letter.glyph, merchantStyle);
                merchantStyle.normal.textColor = new Color(Paper.r, Paper.g, Paper.b, alpha);
                GUI.Label(rect, letter.glyph, merchantStyle);
            }
        }
    }
}
