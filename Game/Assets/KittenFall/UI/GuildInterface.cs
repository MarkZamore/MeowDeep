using System;
using UnityEngine;

namespace MeowDeep
{
    [CreateAssetMenu(menuName = "MeowDeep/Interface theme")]
    public sealed class GuildInterface : ScriptableObject
    {
        static GuildInterface current;
        public static GuildInterface Current => current ? current : current = Resources.Load<GuildInterface>("GuildInterface");

        [Header("Surfaces")]
        public Color panel, button, selected, metal, gold, ivory, muted, glass;
        [Header("Sprites")]
        public Texture2D mainButton, mainButtonFocused, buttonImage, buttonFocused;
        public Texture2D inputFrame, inputFocused, dialogFrame, dialogFill, hudFrame;
        public Texture2D roomCard, lobbyLock, titleDivider, focusMarker;
        public Texture2D sliderTrack, sliderFill, sliderThumb, meterTrack, meterFill;
        public Texture2D slot, slotSelected, emote, emoteSelected;
        [Header("Engraving")]
        [Range(0, 4)] public float stroke = 1;
        [Range(0, 28)] public float corner = 12;
        [Tooltip("Path of one engraved corner, mirrored at all four corners. Coordinates are relative to corner size.")]
        public Vector2[] engraving;
        [Header("Main menu")]
        [Range(.25f, .6f)] public float columnWidth = .382f;
        public Rect titleBounds = new Rect(.043f,.106f,.329f,.16f);
        public Rect firstButton = new Rect(.043f,.29f,.329f,.078f);
        [Range(.05f,.14f)] public float buttonSpacing = .093f;
        [Serializable]
        public class ControlOverride
        {
            public string id;
            public Vector2 offset, extraSize;
            public string caption;
        }
        [Tooltip("Optional offsets in interface units and replacement captions for named controls.")]
        public ControlOverride[] controls;

        public void Adjust(string id, ref Rect bounds, ref string caption)
        {
            if (controls == null) return;
            foreach (var item in controls)
            {
                if (item == null || item.id != id) continue;
                bounds.position += item.offset;
                bounds.size += item.extraSize;
                if (!string.IsNullOrEmpty(item.caption)) caption = item.caption;
                return;
            }
        }

        public static void Line(Vector2 a, Vector2 b, float thickness, Color color)
        {
            if (Event.current.type != EventType.Repaint || thickness <= 0) return;
            var delta = b - a;
            var matrix = GUI.matrix;
            var tint = GUI.color;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg, a);
            GUI.color = color;
            GUI.DrawTexture(new Rect(a.x, a.y - thickness / 2, delta.magnitude, thickness), Texture2D.whiteTexture);
            GUI.color = tint;
            GUI.matrix = matrix;
        }

        public static void Draw(Rect bounds, Texture2D image, ScaleMode mode = ScaleMode.StretchToFill, float opacity = 1)
        {
            if (!image || Event.current.type != EventType.Repaint) return;
            var color = GUI.color;
            GUI.color = new Color(color.r, color.g, color.b, color.a * opacity);
            GUI.DrawTexture(bounds, image, mode);
            GUI.color = color;
        }

        public void Panel(Rect bounds, bool hud = false, float opacity = 1)
        {
            if (Event.current.type != EventType.Repaint) return;
            var frame = hud ? hudFrame : dialogFrame;
            if (hud || !dialogFill)
            {
                var previous = GUI.color;
                GUI.color = hud ? glass : panel;
                GUI.color = new Color(GUI.color.r, GUI.color.g, GUI.color.b, GUI.color.a * opacity);
                var inset = new Rect(bounds.x + 2, bounds.y + 2, bounds.width - 4, bounds.height - 4);
                GUI.DrawTexture(inset, Texture2D.whiteTexture);
                GUI.color = previous;
            }
            else
            {
                var inset = new Rect(bounds.x + 5, bounds.y + 5, bounds.width - 10, bounds.height - 10);
                Draw(inset, dialogFill, opacity: opacity);
            }
            if (frame) Draw(bounds, frame, opacity: opacity);
            else Plate(bounds, Color.clear);
        }

        public void Control(Rect bounds, Texture2D image, bool active, bool inset = false)
        {
            if (image)
            {
                if (inset) FillInset(bounds, active ? selected : button);
                Draw(bounds, image);
            }
            else Plate(bounds, active ? selected : button, active);
        }

        public void Field(Rect bounds, bool active)
        {
            var image = active ? inputFocused : inputFrame;
            if (image)
            {
                FillInset(bounds, button);
                Draw(bounds, image);
            }
            else Plate(bounds, button, active);
        }

        static void FillInset(Rect bounds, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            var previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(bounds.x + 6, bounds.y + 4, bounds.width - 12, bounds.height - 8),
                Texture2D.whiteTexture);
            GUI.color = previous;
        }

        public void Meter(Rect bounds, float fraction, Color tint, bool slider = false)
        {
            if (Event.current.type != EventType.Repaint) return;
            var track = slider ? sliderTrack : meterTrack;
            var fill = slider ? sliderFill : meterFill;
            var previous = GUI.color;
            GUI.color = track ? Color.white : metal;
            GUI.DrawTexture(bounds, track ? track : Texture2D.whiteTexture);
            float amount = Mathf.Clamp01(fraction);
            if (amount > 0)
            {
                var clip = new Rect(bounds.x, bounds.y, bounds.width * amount, bounds.height);
                GUI.color = tint;
                GUI.DrawTextureWithTexCoords(clip, fill ? fill : Texture2D.whiteTexture, new Rect(0, 0, amount, 1));
            }
            GUI.color = previous;
        }

        public void Plate(Rect r, Color fill, bool active = false)
        {
            if (Event.current.type != EventType.Repaint) return;
            var tint = GUI.color;
            GUI.color = fill;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = tint;
            var edge = active ? gold : metal;
            var extent = Mathf.Min(corner, Mathf.Min(r.width, r.height) * .24f);
            for (int i = 0; i < 4; i++)
            {
                float sx = (i & 1) == 0 ? 1 : -1;
                float sy = i < 2 ? 1 : -1;
                var origin = new Vector2(sx > 0 ? r.xMin + 1 : r.xMax - 1, sy > 0 ? r.yMin + 1 : r.yMax - 1);
                Vector2 Point(float x, float y) => origin + new Vector2(x * sx, y * sy);
                Line(Point(extent,0), Point(r.width / 2,0), stroke, edge);
                Line(Point(0,extent), Point(0,r.height / 2), stroke, edge);
                if (engraving == null) continue;
                for (int j = 1; j < engraving.Length; j++)
                {
                    var a = engraving[j-1] * extent;
                    var b = engraving[j] * extent;
                    Line(Point(a.x,a.y), Point(b.x,b.y), stroke, edge);
                }
            }
        }
    }
}
