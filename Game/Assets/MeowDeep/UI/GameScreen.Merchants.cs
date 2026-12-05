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
        Transform merchantLeftEye, merchantRightEye, merchantSeller;
        Station merchantCounter;
        float nextMerchantCheck;
        string merchantLine;
        internal static string MerchantSubtitle => instance ? instance.merchantLine : null;
        float lineStart, lineEnd, doorLineStart, doorLineEnd;
        string floorThought;
        float floorThoughtStart, floorThoughtEnd;
        bool nearBarracksDoor;
        const string DoorThought = "Кажется мне пока сюда рано...";
        internal static string BarracksSubtitle => instance && Time.unscaledTime < instance.doorLineEnd ? DoorThought : null;
        internal static string LiftSubtitle => instance && Time.unscaledTime < instance.floorThoughtEnd ? instance.floorThought : null;
        const float RevealTime = .7f, BounceTime = .24f, FadeTime = .18f;

        internal static void ShowLiftThought(int floor)
        {
            if (!instance || FloorCutscene.Thought(floor) is not { } line) return;
            instance.floorThought = line;
            instance.floorThoughtStart = Time.unscaledTime;
            instance.floorThoughtEnd = Time.unscaledTime + RevealTime + Mathf.Max(2f, line.Length / 16f) + FadeTime;
        }

        void EnterMerchantScene()
        {
            merchantLine = null;
            floorThought = null;
            floorThoughtEnd = 0f;
            doorLineStart = doorLineEnd = 0f;
            nearBarracksDoor = false;
            merchantLeftEye = merchantRightEye = null;
            merchantCounter = null;
            merchantSeller = null;
            merchantVisit = new MerchantVisit();
            nextMerchantCheck = 0;
            var map = WorldMap.Current;
            if (!map || map.floor < 0 || map.floor > 4 || map.gameObject.scene.name != scene) return;
            if (map.floor == 0)
            {
                foreach (var root in map.gameObject.scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>())
                    if (!merchantSeller && t.name == "CatSeller") merchantSeller = t;
            }
            else merchantSeller = map.transform.Find("Layout/MouseSeller");
            if (!merchantSeller) return;
            foreach (var bone in merchantSeller.GetComponentsInChildren<Transform>())
            {
                if (bone.name == "Eye.L") merchantLeftEye = bone;
                if (bone.name == "Eye.R") merchantRightEye = bone;
            }
            // The lobby cat only speaks when the shop opens or closes: without a counter it never greets.
            if (map.floor > 0)
                merchantCounter = Array.Find(map.GetComponentsInChildren<Station>(), s => s.kind == StationKind.Shop);
        }

        Vector3? MerchantMouth()
        {
            if (merchantLeftEye && merchantRightEye) return (merchantLeftEye.position + merchantRightEye.position) * .5f;
            if (!merchantSeller) return null;
            var renderers = merchantSeller.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return merchantSeller.position + Vector3.up;
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            return new Vector3(bounds.center.x, bounds.max.y - bounds.size.y * .2f, bounds.center.z);
        }

        void MerchantSays(MerchantCue cue)
        {
            var map = WorldMap.Current;
            if (!map || !Expedition.I.ShopsOpen || Local?.CanAct != true) return;
            merchantVisit?.Addressed();
            merchantLine = merchantDialogue.Pick(map.floor, cue, out string voice);
            if (merchantLine == null) return;
            var mouth = MerchantMouth();
            float spoken = mouth.HasValue ? Soundscape.MerchantVoice(voice, mouth.Value) : 0;
            lineStart = Time.unscaledTime;
            lineEnd = lineStart + RevealTime + Mathf.Max(Mathf.Clamp(merchantLine.Length / 16f, 2f, 5f), spoken - RevealTime) + FadeTime;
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

        void UpdateBarracksThought()
        {
            var state = Expedition.I?.State;
            var map = WorldMap.Current;
            var player = Local;
            if (!map || state?.floor != 5 || BarracksFinale.Armed(state) || player?.CanAct != true)
            {
                nearBarracksDoor = false;
                doorLineEnd = 0f;
                return;
            }
            var door = FloorDoor.BarracksDoor(map.gameObject.scene);
            bool near = door && BarracksFinale.Near(door, player.position);
            if (near && !nearBarracksDoor && page == ScreenPage.Play && !BlocksInput)
            {
                doorLineStart = Time.unscaledTime;
                doorLineEnd = doorLineStart + 3.3f;
                nearBarracksDoor = true;
            }
            if (!near) nearBarracksDoor = false;
        }

        void LayoutSubtitle(string line, float maxWidth)
        {
            merchantStyle ??= new GUIStyle(plain) { fontSize = 35, alignment = TextAnchor.UpperLeft, wordWrap = false,
                clipping = TextClipping.Overflow };
            layoutText = line;
            layoutWidth = maxWidth;
            letters.Clear();
            var rows = new List<string>();
            string row = "";
            float Width(string s) => merchantStyle.CalcSize(new GUIContent(s)).x;
            foreach (string word in line.Split(' '))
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

        void DrawDialogueSubtitle()
        {
            if (Event.current.type != EventType.Repaint || DirectorConsole.HideHud ||
                (page != ScreenPage.Play && page != ScreenPage.Shop)) return;
            float now = Time.unscaledTime;
            if (page == ScreenPage.Play && now < floorThoughtEnd)
                DrawSubtitle(floorThought, floorThoughtStart, floorThoughtEnd);
            else if (page == ScreenPage.Play && now < doorLineEnd)
                DrawSubtitle(DoorThought, doorLineStart, doorLineEnd);
            else if (merchantLine != null && now < lineEnd)
                DrawSubtitle(merchantLine, lineStart, lineEnd);
            else if (page == ScreenPage.Play && navigation.Thought is { } trail)
                DrawSubtitle(trail, navigation.ThoughtStart, navigation.ThoughtEnd);
        }

        void DrawSubtitle(string line, float start, float end)
        {
            float width = Mathf.Min(canvas.width - 64, 760);
            if (layoutText != line || layoutWidth != width) LayoutSubtitle(line, width);
            float bottom = QuickSlotCaptionTop(canvas.height) - 12;
            float top = bottom - subtitleHeight;
            float age = Time.unscaledTime - start;
            float opacity = Mathf.Clamp01((end - Time.unscaledTime) / FadeTime);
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
