
using UnityEngine;

namespace MeowDeep
{
    public sealed partial class GameScreen
    {
        readonly NavigationTrail navigation = new NavigationTrail();
        Texture2D navigationPaw, navigationRing, navigationTrack;
        int ringSegment = -1;

        void DrawNavigation(Rect cell)
        {
            const int segments = 64;
            if (Event.current.type != EventType.Repaint) return;
            bool available = NavigationTrail.Available(WorldMap.Current, Expedition.I?.State);
            bool ready = available && navigation.Charge >= 1f;
            Color ink = available ? Brass : new Color(.49f, .49f, .49f);
            Theme.Control(cell, ready ? Theme.slotSelected : Theme.slot, ready, inset: true);
            if (!navigationPaw) navigationPaw = NavigationTrail.MakePaw(false);
            if (!navigationTrack)
                navigationTrack = MakeIcon(64, 64, (x, y) => Mathf.Abs(Vector2.Distance(new Vector2(x, y), new Vector2(32, 32)) - 27) - 1.65f);
            var center = new Rect(cell.center.x - 24, cell.y + 2, 48, 48);
            DrawTinted(center, navigationTrack, new Color(.45f, .45f, .45f, .65f));
            DrawTinted(new Rect(center.x + 6, center.y + 6, 36, 36), navigationPaw, ink);
            if (available)
            {
                int segment = Mathf.FloorToInt(navigation.Charge * segments);
                if (segment == segments) DrawTinted(center, navigationTrack, ink);
                else if (segment > 0)
                {
                    if (ringSegment != segment)
                    {
                        if (navigationRing) Destroy(navigationRing);
                        ringSegment = segment;
                        navigationRing = MakeIcon(64, 64, (x, y) =>
                        {
                            float angle = Mathf.Repeat(Mathf.Atan2(x - 32, 32 - y) / (2 * Mathf.PI), 1f);
                            float ring = Mathf.Abs(Vector2.Distance(new Vector2(x, y), new Vector2(32, 32)) - 27) - 1.65f;
                            return angle <= segment / (float)segments ? ring : 1f;
                        });
                    }
                    DrawTinted(center, navigationRing, ink);
                }
            }
            Text(new Rect(cell.x, cell.yMax - 19, cell.width, 17), CrewControls.Label(NavigationTrail.Action), 14,
                ink, TextAnchor.MiddleCenter, true);
        }

        void DrawNavigationThought()
        {
            string thought = navigation.Thought;
            if (page != ScreenPage.Play || string.IsNullOrEmpty(thought) || BarracksSubtitle != null ||
                Event.current.type != EventType.Repaint) return;
            float width = Mathf.Min(700f, canvas.width - 72f);
            var panel = new Rect(canvas.center.x - width * .5f, QuickSlotCaptionTop(canvas.height) - 69f, width, 56f);
            float opacity = navigation.ThoughtAlpha;
            Box(panel, new Color(.025f, .022f, .02f, .80f * opacity));
            Text(new Rect(panel.x + 18, panel.y, panel.width - 36, panel.height), thought, 22,
                new Color(Paper.r, Paper.g, Paper.b, opacity), TextAnchor.MiddleCenter, false, true);
        }

        void DisposeNavigation()
        {
            navigation.Dispose();
            if (navigationPaw) Destroy(navigationPaw);
            if (navigationTrack) Destroy(navigationTrack);
            if (navigationRing) Destroy(navigationRing);
        }
    }
}
