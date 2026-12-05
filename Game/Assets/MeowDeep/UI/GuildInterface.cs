using System;
using System.Collections.Generic;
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

        readonly Dictionary<Texture2D, Texture2D> backings = new Dictionary<Texture2D, Texture2D>();

        const float DialogSideCut = .175f, DialogCrestCut = .075f, DialogVerticalCut = .22f;
        float DialogAspect => dialogFrame ? (float)dialogFrame.width / dialogFrame.height : 1f;

        public float DialogBand(Rect bounds) =>
            Mathf.Min(64f, Mathf.Min(bounds.height, bounds.width / DialogAspect) * DialogVerticalCut);

        public void Panel(Rect bounds, bool hud = false, float opacity = 1)
        {
            if (Event.current.type != EventType.Repaint) return;
            var frame = hud ? hudFrame : dialogFrame;
            if (!frame)
            {
                Plate(bounds, hud ? glass : panel);
                return;
            }
            if (hud)
            {
                FillFrame(bounds, frame, glass, opacity);
                Draw(bounds, frame, opacity: opacity);
                return;
            }

            float band = DialogBand(bounds);
            float pixelsPerUv = band * DialogAspect / DialogVerticalCut;
            float side = pixelsPerUv * DialogSideCut;
            float crest = pixelsPerUv * DialogCrestCut;
            // Stretch the straight runs between the corners and the central crest.
            ReadOnlySpan<float> u = stackalloc float[] { 0, DialogSideCut, .5f - DialogCrestCut,
                .5f + DialogCrestCut, 1 - DialogSideCut, 1 };
            ReadOnlySpan<float> v = stackalloc float[] { 0, DialogVerticalCut, 1 - DialogVerticalCut, 1 };
            ReadOnlySpan<float> x = stackalloc float[] { bounds.x, bounds.x + side, bounds.center.x - crest,
                bounds.center.x + crest, bounds.xMax - side, bounds.xMax };
            ReadOnlySpan<float> y = stackalloc float[] { bounds.y, bounds.y + band, bounds.yMax - band, bounds.yMax };
            var tint = GUI.color;
            GUI.color = (dialogFill ? Color.white : panel) * new Color(1, 1, 1, opacity);
            DrawSlices(Backing(frame, dialogFill), u, v, x, y);
            GUI.color = tint * new Color(1, 1, 1, opacity);
            DrawSlices(frame, u, v, x, y);
            GUI.color = tint;
        }

        static void DrawSlices(Texture2D image, ReadOnlySpan<float> u, ReadOnlySpan<float> v,
            ReadOnlySpan<float> x, ReadOnlySpan<float> y)
        {
            for (int row = 0; row < y.Length - 1; row++)
                for (int column = 0; column < x.Length - 1; column++)
                {
                    var slice = Rect.MinMaxRect(x[column], y[row], x[column + 1], y[row + 1]);
                    slice = GUIUtility.AlignRectToDevice(slice, out int widthInPixels, out int heightInPixels);
                    if (widthInPixels <= 0 || heightInPixels <= 0) continue;
                    var uv = Rect.MinMaxRect(u[column], 1 - v[row + 1], u[column + 1], 1 - v[row]);
                    // Adjacent quads share a device pixel so filtering cannot reveal the scene through a seam.
                    if (column < x.Length - 2)
                    {
                        slice.width += slice.width / widthInPixels;
                        uv.width += uv.width / widthInPixels;
                    }
                    if (row < y.Length - 2)
                    {
                        slice.height += slice.height / heightInPixels;
                        uv.yMin -= uv.height / heightInPixels;
                    }
                    GUI.DrawTextureWithTexCoords(slice, image, uv);
                }
        }

        public void Control(Rect bounds, Texture2D image, bool active, bool inset = false)
        {
            if (image)
            {
                if (inset) FillFrame(bounds, image, active ? selected : button);
                Draw(bounds, image);
            }
            else Plate(bounds, active ? selected : button, active);
        }

        public void Field(Rect bounds, bool active)
        {
            var image = active ? inputFocused : inputFrame;
            if (image)
            {
                FillFrame(bounds, image, button);
                Draw(bounds, image);
            }
            else Plate(bounds, button, active);
        }

        Texture2D Backing(Texture2D frame, Texture2D fill = null)
        {
            if (!backings.TryGetValue(frame, out var backing))
                backings.Add(frame, backing = CreateBacking(frame, fill));
            return backing;
        }

        void FillFrame(Rect bounds, Texture2D frame, Color color, float opacity = 1f)
        {
            if (Event.current.type != EventType.Repaint) return;
            var previous = GUI.color;
            GUI.color = color;
            Draw(bounds, Backing(frame), opacity: opacity);
            GUI.color = previous;
        }

        static Texture2D CreateBacking(Texture2D frame, Texture2D fill)
        {
            const int width = 384, height = 192;
            var pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
            pixels.name = frame.name + " backing";
            pixels.hideFlags = HideFlags.HideAndDontSave;
            pixels.wrapMode = TextureWrapMode.Clamp;
            var buffer = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            Color32[] Sample(Texture2D source)
            {
                Graphics.Blit(source, buffer);
                RenderTexture.active = buffer;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                return pixels.GetPixels32();
            }
            try
            {
                var border = Sample(frame);
                var painted = fill ? Sample(fill) : null;
                var left = new int[height];
                var right = new int[height];
                var bottom = new int[width];
                var top = new int[width];
                Array.Fill(left, width);
                Array.Fill(bottom, height);
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        if (border[y * width + x].a < 140) continue;
                        left[y] = Math.Min(left[y], x);
                        right[y] = x;
                        bottom[x] = Math.Min(bottom[x], y);
                        top[x] = y;
                    }
                // Keep the filler inside the visible outline while leaving the frame's filigree exposed.
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        int i = y * width + x;
                        bool inside = x > left[y] && x < right[y] && y > bottom[x] && y < top[x];
                        border[i] = !inside ? default : painted == null ? new Color32(255, 255, 255, 255) : painted[i];
                    }
                pixels.SetPixels32(border);
                pixels.Apply(false, true);
                return pixels;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(buffer);
            }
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
