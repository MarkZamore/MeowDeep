using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MeowDeep
{
    public sealed class SenseDisplay : MonoBehaviour
    {
        struct Sound { public Vector3 center; public float radius, expires; public bool signal; }
        public bool vision, proximity, noise, bounds;
        bool sendingSignal;
        Mesh lines;
        Material material;
        MeshRenderer display;
        readonly List<Vector3> points = new List<Vector3>();
        readonly List<int> indices = new List<int>();
        readonly List<Color> colors = new List<Color>();
        readonly List<Sound> recent = new List<Sound>();
        readonly Collider[] nearby = new Collider[512];
        readonly Vector3[] corners = new Vector3[8];

        void Awake()
        {
            var child = new GameObject("MeowDeep AI probes");
            child.transform.SetParent(transform, false);
            lines = new Mesh { name = "MeowDeep perception traces" };
            lines.MarkDynamic();
            child.AddComponent<MeshFilter>().sharedMesh = lines;
            display = child.AddComponent<MeshRenderer>();
            display.shadowCastingMode = ShadowCastingMode.Off;
            display.receiveShadows = false;
            var shader = Resources.Load<Shader>("MeowDeepSenseLines");
            if (shader) display.sharedMaterial = material = new Material(shader);
            display.enabled = false;
        }

        void OnEnable() => CrewMotion.NoiseMade += Hear;
        void OnDisable() => CrewMotion.NoiseMade -= Hear;
        void OnDestroy() { if (lines) Destroy(lines); if (material) Destroy(material); }

        public void Clear()
        {
            vision = proximity = noise = bounds = false;
            recent.Clear();
            if (display) display.enabled = false;
        }

        public void Signal(Vector3 at)
        {
            sendingSignal = true;
            try { CrewMotion.Noise(at, ActorTuning.DropNoise); }
            finally { sendingSignal = false; }
        }

        void Hear(Vector3 center, float radius)
        {
            if (!noise) return;
            if (recent.Count >= 64) recent.RemoveAt(0);
            recent.Add(new Sound { center = center, radius = radius, expires = Time.unscaledTime + 1.4f, signal = sendingSignal });
        }

        void Segment(Vector3 a, Vector3 b, Color c)
        {
            indices.Add(points.Count); points.Add(a); colors.Add(c);
            indices.Add(points.Count); points.Add(b); colors.Add(c);
        }

        void Arc(Vector3 center, Vector3 x, Vector3 y, float start, float end, Color c, int steps)
        {
            Vector3 Point(float degrees)
            {
                float t = degrees * Mathf.Deg2Rad;
                return center + x * Mathf.Cos(t) + y * Mathf.Sin(t);
            }
            Vector3 last = Point(start);
            for (int i = 1; i <= steps; i++)
            {
                Vector3 next = Point(Mathf.Lerp(start, end, (float)i / steps));
                Segment(last, next, c);
                last = next;
            }
        }

        void WireSphere(Vector3 p, float radius, Color c)
        {
            for (int i = 0; i < 4; i++)
                Arc(p, Quaternion.Euler(0, i * 45, 0) * Vector3.right * radius, Vector3.up * radius, 0, 360, c, 28);
            for (int i = -1; i <= 1; i++)
            {
                float height = i * radius * .5f;
                float r = Mathf.Sqrt(radius * radius - height * height);
                Arc(p + Vector3.up * height, Vector3.right * r, Vector3.forward * r, 0, 360, c, 28);
            }
        }

        void Sector(Vector3 apex, Vector3 forward, ActorTuning.Vision field, Color color)
        {
            float half = field.angle * .5f;
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            Arc(apex, forward * field.distance, right * field.distance, -half, half, color, 32);
            Segment(apex, apex + Quaternion.Euler(0, -half, 0) * forward * field.distance, color);
            Segment(apex, apex + Quaternion.Euler(0, half, 0) * forward * field.distance, color);
        }

        void DrawColliderBounds(Vector3 origin)
        {
            int count = Physics.OverlapSphereNonAlloc(origin, 12f, nearby, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Collide);
            for (int index = 0; index < count; index++)
            {
                var hit = nearby[index];
                var color = hit.isTrigger ? new Color(1f, .78f, .15f, .85f) : new Color(.15f, .88f, 1f, .85f);
                var volume = hit is BoxCollider box ? new Bounds(box.center, box.size) : hit.bounds;
                var localToWorld = hit is BoxCollider ? hit.transform.localToWorldMatrix : Matrix4x4.identity;
                var min = volume.min;
                var max = volume.max;
                for (int corner = 0; corner < corners.Length; corner++)
                    corners[corner] = localToWorld.MultiplyPoint3x4(new Vector3((corner & 1) == 0 ? min.x : max.x,
                        (corner & 2) == 0 ? min.y : max.y, (corner & 4) == 0 ? min.z : max.z));
                for (int corner = 0; corner < corners.Length; corner++)
                    for (int axis = 1; axis <= 4; axis <<= 1)
                        if ((corner & axis) == 0) Segment(corners[corner], corners[corner | axis], color);
            }
            System.Array.Clear(nearby, 0, count);
        }

        void LateUpdate()
        {
            if (!vision && !proximity && !noise && !bounds) { display.enabled = false; return; }
            points.Clear(); colors.Clear(); indices.Clear();
            var game = Expedition.I;
            var observer = game ? game.State.Find(game.LocalId) : null;
            if (bounds && ActorStage.PlayerCamera)
                DrawColliderBounds(ActorStage.PlayerCamera.transform.position);
            foreach (var brain in EncounterDirector.Brains)
            {
                if (observer == null || (!vision && !proximity)) break;
                if (!brain || brain.Disguised) continue;
                var field = brain.Sense(observer);
                var floor = brain.transform.position + Vector3.up * .03f;
                var forward = Vector3.ProjectOnPlane(brain.transform.forward, Vector3.up).normalized;
                if (vision && brain.Kind != EnemyKind.Blind)
                {
                    var color = new Color(.26f, .86f, 1, .9f);
                    Sector(brain.Eyes, forward, field, color);
                    Sector(floor, forward, field, color);
                }
                if (proximity)
                {
                    var color = new Color(.38f, 1, .38f, .85f);
                    WireSphere(brain.Eyes, field.proximity, color);
                    Arc(floor, Vector3.right * field.proximity, Vector3.forward * field.proximity, 0, 360, color, 36);
                }
            }
            for (int i = recent.Count - 1; i >= 0; i--)
            {
                var s = recent[i];
                float left = s.expires - Time.unscaledTime;
                if (left <= 0 || !noise) { recent.RemoveAt(i); continue; }
                var color = s.signal ? new Color(1, .43f, .08f) : new Color(1, .88f, .16f);
                color.a = Mathf.Clamp01(left / 1.4f);
                var basePoint = s.center + Vector3.up * .04f;
                WireSphere(basePoint, Mathf.Min(.20f, s.radius * .1f), color);
                Arc(basePoint, Vector3.right * s.radius, Vector3.forward * s.radius, 0, 360, color, 48);
            }
            display.enabled = points.Count != 0 && material;
            if (!display.enabled) return;
            lines.Clear();
            lines.SetVertices(points);
            lines.SetColors(colors);
            lines.SetIndices(indices, MeshTopology.Lines, 0);
        }
    }
}
