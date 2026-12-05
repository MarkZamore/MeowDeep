using UnityEngine;

namespace MeowDeep
{
    // A hint sheet that draws the hidden route of a crate puzzle: the outline of the field, a dotted path
    // through the route cells in their order, a ring at the start and a flag at the end. North of the field is
    // the top of the sheet. The drawing follows the cells, so a reshaped route needs no new art.
    // Put it on a quad whose front faces the reader; the texture replaces the base map of its material.
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Renderer))]
    public sealed class RouteSketch : MonoBehaviour
    {
        [Tooltip("Головоломка, чей маршрут рисуется.")]
        [SerializeField] CrateRoute puzzle;
        [Tooltip("Ширина рисунка в пикселях. Высота следует пропорциям листа.")]
        [SerializeField, Range(64, 512)] int resolution = 256;
        [SerializeField] Color paper = new Color(.93f, .88f, .76f), ink = new Color(.18f, .12f, .09f);

        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap"), MainTexId = Shader.PropertyToID("_MainTex"),
            BaseColorId = Shader.PropertyToID("_BaseColor"), ColorId = Shader.PropertyToID("_Color");

        Texture2D sheet;
        MaterialPropertyBlock block;
        int drawn;

        public Texture2D Sheet => sheet;

        internal void Bind(CrateRoute puzzle)
        {
            this.puzzle = puzzle;
            Draw();
        }

        void OnEnable() => Draw();

        void OnDisable()
        {
            if (sheet) DestroyImmediate(sheet);
            sheet = null;
            drawn = 0;
        }

        void Update()
        {
            // While the route is edited in the Editor the sheet keeps up with the cells.
            if (!Application.isPlaying && Layout() != drawn) Draw();
        }

        int Layout()
        {
            if (!puzzle || !puzzle.Field || !puzzle.Route) return 0;
            int hash = puzzle.Field.localToWorldMatrix.GetHashCode();
            foreach (Transform cell in puzzle.Route) hash = hash * 31 + cell.localToWorldMatrix.GetHashCode();
            return hash == 0 ? 1 : hash;
        }

        [ContextMenu("Перерисовать маршрут")]
        public void Draw()
        {
            var surface = GetComponent<Renderer>();
            var scale = transform.lossyScale;
            float aspect = Mathf.Abs(scale.y) / Mathf.Max(.0001f, Mathf.Abs(scale.x));
            int width = resolution, height = Mathf.Clamp(Mathf.RoundToInt(resolution * aspect), 16, 1024);
            if (!sheet || sheet.width != width || sheet.height != height)
            {
                if (sheet) DestroyImmediate(sheet);
                sheet = new Texture2D(width, height, TextureFormat.RGBA32, false)
                {
                    name = "Route sketch", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp
                };
            }
            var pixels = new Color32[width * height];
            Color32 background = paper, line = ink, faint = Color32.Lerp(paper, ink, .25f);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = background;
            drawn = Layout();
            if (puzzle && puzzle.Field && puzzle.Route)
            {
                // Field X runs to the right of the sheet and field Z to its top, fitted with a margin.
                var field = puzzle.Field;
                var size = field.lossyScale;
                float margin = .1f, fit = Mathf.Min(width * (1f - 2f * margin) / Mathf.Max(.01f, Mathf.Abs(size.x)),
                    height * (1f - 2f * margin) / Mathf.Max(.01f, Mathf.Abs(size.z)));
                Vector2 Map(Vector3 world)
                {
                    var local = field.InverseTransformPoint(world);
                    return new Vector2(width * .5f + local.x * Mathf.Abs(size.x) * fit, height * .5f + local.z * Mathf.Abs(size.z) * fit);
                }
                var corners = new[]
                {
                    Map(field.TransformPoint(-.5f, 0, -.5f)), Map(field.TransformPoint(.5f, 0, -.5f)),
                    Map(field.TransformPoint(.5f, 0, .5f)), Map(field.TransformPoint(-.5f, 0, .5f))
                };
                for (int i = 0; i < 4; i++) Segment(pixels, width, height, corners[i], corners[(i + 1) % 4], 1.2f, 0f, faint);
                // Faint tile lines, a cell apart and aligned to the first cell, so the route can be counted in tiles.
                if (puzzle.Route.childCount > 0)
                {
                    var cell = puzzle.Route.GetChild(0);
                    var origin = field.InverseTransformPoint(cell.position);
                    float stepX = Mathf.Abs(cell.lossyScale.x / Mathf.Max(.0001f, size.x));
                    float stepZ = Mathf.Abs(cell.lossyScale.z / Mathf.Max(.0001f, size.z));
                    if (stepX > .02f)
                        for (float x = origin.x + stepX * .5f - Mathf.Ceil((origin.x + .5f) / stepX) * stepX; x < .5f; x += stepX)
                            if (x > -.5f) Segment(pixels, width, height, Map(field.TransformPoint(x, 0, -.5f)), Map(field.TransformPoint(x, 0, .5f)), .6f, 0f, faint);
                    if (stepZ > .02f)
                        for (float z = origin.z + stepZ * .5f - Mathf.Ceil((origin.z + .5f) / stepZ) * stepZ; z < .5f; z += stepZ)
                            if (z > -.5f) Segment(pixels, width, height, Map(field.TransformPoint(-.5f, 0, z)), Map(field.TransformPoint(.5f, 0, z)), .6f, 0f, faint);
                }
                Vector2? previous = null;
                Vector2 first = default, last = default;
                foreach (Transform cell in puzzle.Route)
                {
                    var point = Map(cell.position);
                    if (previous == null) first = point;
                    else Segment(pixels, width, height, previous.Value, point, 2.2f, width * .045f, line);
                    previous = last = point;
                }
                if (previous != null)
                {
                    Ring(pixels, width, height, first, width * .045f, 1.6f, line);
                    // A flag: a pole and a triangle pennant.
                    float unit = width * .05f;
                    Vector2 top = last + new Vector2(0, unit * 1.6f), foot = last + new Vector2(0, unit), tip = last + new Vector2(unit * 1.1f, unit * 1.3f);
                    Segment(pixels, width, height, last, top, 1.4f, 0f, line);
                    for (float t = 0; t <= 1.001f; t += .1f)
                        Segment(pixels, width, height, Vector2.Lerp(top, foot, t), tip, 1.2f, 0f, line);
                }
            }
            sheet.SetPixels32(pixels);
            sheet.Apply(false);
            block ??= new MaterialPropertyBlock();
            surface.GetPropertyBlock(block);
            block.SetTexture(BaseMapId, sheet);
            block.SetTexture(MainTexId, sheet);
            block.SetColor(BaseColorId, Color.white);
            block.SetColor(ColorId, Color.white);
            surface.SetPropertyBlock(block);
        }

        // A line of round dots `gap` apart, or a solid line when gap is 0.
        static void Segment(Color32[] pixels, int width, int height, Vector2 from, Vector2 to, float radius, float gap, Color32 color)
        {
            float length = Vector2.Distance(from, to);
            float step = gap > 0f ? gap : Mathf.Max(.5f, radius * .5f);
            for (float d = 0f; d <= length + .001f; d += step)
                Dot(pixels, width, height, length > 0f ? Vector2.Lerp(from, to, d / length) : from, radius, color);
        }

        static void Ring(Color32[] pixels, int width, int height, Vector2 centre, float radius, float thickness, Color32 color)
        {
            for (int a = 0; a < 48; a++)
            {
                float angle = a / 48f * Mathf.PI * 2f;
                Dot(pixels, width, height, centre + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, thickness, color);
            }
        }

        static void Dot(Color32[] pixels, int width, int height, Vector2 centre, float radius, Color32 color)
        {
            int x0 = Mathf.FloorToInt(centre.x - radius), x1 = Mathf.CeilToInt(centre.x + radius);
            int y0 = Mathf.FloorToInt(centre.y - radius), y1 = Mathf.CeilToInt(centre.y + radius);
            for (int y = Mathf.Max(0, y0); y <= Mathf.Min(height - 1, y1); y++)
                for (int x = Mathf.Max(0, x0); x <= Mathf.Min(width - 1, x1); x++)
                    if ((x - centre.x) * (x - centre.x) + (y - centre.y) * (y - centre.y) <= radius * radius)
                        pixels[y * width + x] = color;
        }
    }
}
