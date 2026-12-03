using System.Collections.Generic;
using UnityEngine;

namespace MeowDeep
{
    // The look of a key chest. The artist chests are one mesh with the lid fused to the body, so on its
    // first frame the chest cuts the lid off along the seam where most of its vertices meet, hinges it at the
    // back edge and puts a lining and the key inside. A model that already shows an open chest keeps its mesh
    // and gets the key on the lowest wide floor inside it. The host decides when the lid opens and who has the
    // key; every machine shows the same from the session state.
    [DisallowMultipleComponent]
    public sealed class KeyChest : MonoBehaviour
    {
        const float OpenAngle = 105f, Swing = 170f, Wall = .085f;

        Station station;
        Transform hinge, keyView;
        Vector3 hingeAxis, keySpot, keyAlong = Vector3.right;
        float openAngle, angle;
        readonly List<Object> made = new List<Object>();
        bool built;

        public bool HasLid { get; private set; }
        public Vector3 KeySpot { get { Build(); return transform.TransformPoint(keySpot); } }
        public float LidAngle => angle;
        public bool KeyVisible => keyView && keyView.gameObject.activeSelf;

        public static KeyChest Of(Station station)
        {
            if (!station || station.kind != StationKind.KeyChest) return null;
            var chest = station.GetComponent<KeyChest>();
            if (!chest) chest = station.gameObject.AddComponent<KeyChest>();
            chest.Build();
            return chest;
        }

        void Awake() => Build();

        void OnDestroy()
        {
            foreach (var item in made) Discard(item);
        }

        static void Discard(Object item)
        {
            if (!item) return;
            if (Application.isPlaying) Destroy(item);
            else DestroyImmediate(item);
        }

        // Every key chest of a scene, made ready to show its lid and key.
        public static void Prepare(UnityEngine.SceneManagement.Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
                foreach (var station in root.GetComponentsInChildren<Station>(true))
                    Of(station);
        }

        void Build()
        {
            if (built) return;
            built = true;
            station = GetComponent<Station>();
            var filter = GetComponent<MeshFilter>();
            var mesh = filter ? filter.sharedMesh : null;
            if (mesh && mesh.isReadable && Split(filter, mesh)) HasLid = true;
            else keySpot = OpenFloor();
            ShowKey();
        }

        // Cuts the lid off a closed chest. Returns false for a mesh that is not one closed chest.
        bool Split(MeshFilter filter, Mesh mesh)
        {
            var vertices = mesh.vertices;
            if (vertices.Length < 8 || mesh.subMeshCount < 1) return false;
            var up = transform.InverseTransformDirection(Vector3.up).normalized;
            if (!Closed(mesh, vertices, up, out float seam, out float bottom)) return false;

            // The longer horizontal side carries the hinge. The walls are measured halfway up the body, where
            // the lid does not overhang them; the lock sticks out of the front wall at mid-length.
            float Along(Vector3 p, Vector3 axis) => Vector3.Dot(p, axis);
            float low = bottom + (seam - bottom) * .25f, high = seam - .01f;
            bool Band(Vector3 p) => Along(p, up) > low && Along(p, up) < high;
            var walls = new List<Vector3>();
            foreach (var p in vertices) if (Band(p)) walls.Add(p);
            if (walls.Count < 8) return false;
            var (length, depth) = Sides(walls, up);
            float minL = float.MaxValue, maxL = float.MinValue;
            foreach (var p in vertices)
                if (Band(p)) { minL = Mathf.Min(minL, Along(p, length)); maxL = Mathf.Max(maxL, Along(p, length)); }
            if (minL >= maxL) return false;
            float midL = (minL + maxL) * .5f, span = maxL - minL;
            float minD = float.MaxValue, maxD = float.MinValue, lockMin = float.MaxValue, lockMax = float.MinValue;
            foreach (var p in vertices)
            {
                if (!Band(p)) continue;
                float d = Along(p, depth);
                if (Mathf.Abs(Along(p, length) - midL) > span * .25f) { minD = Mathf.Min(minD, d); maxD = Mathf.Max(maxD, d); }
                else if (Mathf.Abs(Along(p, length) - midL) < span * .12f) { lockMin = Mathf.Min(lockMin, d); lockMax = Mathf.Max(lockMax, d); }
            }
            if (minD >= maxD) return false;
            float midD = (minD + maxD) * .5f;
            var front = lockMax - maxD >= minD - lockMin ? depth : -depth;
            // The hinge sits on the back edge of the seam, behind the lid's rim if the lid overhangs the wall.
            float back = front == depth ? minD : -maxD;
            foreach (var p in vertices)
                if (Mathf.Abs(Along(p, up) - seam) < .02f) back = Mathf.Min(back, Along(p, front));

            var body = Instantiate(mesh);
            var lid = Instantiate(mesh);
            body.name = mesh.name + " body";
            lid.name = mesh.name + " lid";
            made.Add(body);
            made.Add(lid);
            int lidTriangles = 0;
            var stays = new List<int>();
            var lifts = new List<int>();
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                var triangles = mesh.GetTriangles(sub);
                stays.Clear();
                lifts.Clear();
                for (int i = 0; i + 2 < triangles.Length; i += 3)
                {
                    Vector3 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
                    float centre = Vector3.Dot((a + b + c) / 3f, up);
                    bool lifted = centre > seam + .004f ||
                        Mathf.Abs(centre - seam) <= .004f && Vector3.Dot(Vector3.Cross(b - a, c - a), up) < 0;
                    var target = lifted ? lifts : stays;
                    target.Add(triangles[i]);
                    target.Add(triangles[i + 1]);
                    target.Add(triangles[i + 2]);
                }
                lidTriangles += lifts.Count / 3;
                body.SetTriangles(stays, sub);
                lid.SetTriangles(lifts, sub);
            }
            if (lidTriangles == 0)
            {
                Discard(body);
                Discard(lid);
                made.Clear();
                return false;
            }
            body.RecalculateBounds();
            lid.RecalculateBounds();
            filter.sharedMesh = body;

            var materials = GetComponent<MeshRenderer>().sharedMaterials;
            // On the back edge of the seam, halfway along the chest.
            var pivot = up * seam + length * midL + front * back;
            hinge = new GameObject("Lid hinge").transform;
            hinge.SetParent(transform, false);
            hinge.localPosition = pivot;
            var lidObject = new GameObject("Lid");
            lidObject.transform.SetParent(hinge, false);
            lidObject.transform.localPosition = -pivot;
            lidObject.AddComponent<MeshFilter>().sharedMesh = lid;
            lidObject.AddComponent<MeshRenderer>().sharedMaterials = materials;

            // The lid swings its front up and over the back.
            hingeAxis = length;
            keyAlong = length;
            openAngle = Vector3.Dot(Quaternion.AngleAxis(OpenAngle, hingeAxis) * front, up) > 0 ? OpenAngle : -OpenAngle;

            // The lining stands inside the walls, from a floor above the bottom planks up to the seam.
            float floor = bottom + Mathf.Min(.11f, (seam - bottom) * .25f);
            Vector3 P(float l, float d, float h) => length * l + depth * d + up * h;
            float l0 = minL + Wall, l1 = maxL - Wall, d0 = minD + Wall, d1 = maxD - Wall;
            var material = Lining(materials.Length > 0 ? materials[0] : null);
            Panel(transform, "Lining", material, Vector3.zero, P(l0, d0, floor), P(l1, d0, floor), P(l1, d1, floor), P(l0, d1, floor),
                P(l0, d0, seam - .01f), P(l1, d0, seam - .01f), P(l1, d1, seam - .01f), P(l0, d1, seam - .01f));
            // The lid is hollow too: a board under it shows when it is up.
            float rim = seam + .004f;
            Panel(lidObject.transform, "Lid lining", material, -up, P(l0, d0, rim), P(l0, d1, rim), P(l1, d1, rim), P(l1, d0, rim));
            keySpot = up * (floor + .012f) + length * midL + depth * midD;
            return true;
        }

        Material Lining(Material source)
        {
            // The copy keeps the shader variants the build has. The floor atlases are metal with full gloss,
            // read from a metallic map: a board without its UVs would turn into a mirror of the room, so the
            // lining reads a black map instead and stays matte wood.
            var material = source ? new Material(source) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.name = "Key chest lining";
            var colour = new Color(.2f, .12f, .07f);
            foreach (var map in new[] { "_BaseMap", "_MainTex", "_BumpMap", "_ParallaxMap", "_OcclusionMap", "_EmissionMap" })
                if (material.HasProperty(map)) material.SetTexture(map, null);
            foreach (var map in new[] { "_MetallicGlossMap", "_SpecGlossMap" })
                if (material.HasProperty(map)) material.SetTexture(map, Texture2D.blackTexture);
            foreach (var (name, value) in new[] { ("_Metallic", 0f), ("_Smoothness", .08f), ("_Glossiness", .08f),
                ("_GlossMapScale", .08f), ("_EnvironmentReflections", 0f), ("_SpecularHighlights", 0f) })
                if (material.HasProperty(name)) material.SetFloat(name, value);
            if (material.HasProperty("_SpecColor")) material.SetColor("_SpecColor", Color.black);
            if (material.HasProperty("_EmissionColor")) material.SetColor("_EmissionColor", Color.black);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", colour);
            if (material.HasProperty("_Color")) material.SetColor("_Color", colour);
            made.Add(material);
            return material;
        }

        // Four corners make one board that shows towards `facing`. Eight corners make an open box, floor then
        // rim, whose floor and walls show inwards.
        void Panel(Transform parent, string name, Material material, Vector3 facing, params Vector3[] corners)
        {
            var quads = corners.Length == 4
                ? new[] { (0, 1, 2, 3) }
                : new[] { (0, 1, 2, 3), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0) };
            var centre = Vector3.zero;
            foreach (var corner in corners) centre += corner / corners.Length;
            var points = new List<Vector3>();
            var triangles = new List<int>();
            foreach (var (a, b, c, d) in quads)
            {
                int start = points.Count;
                points.Add(corners[a]); points.Add(corners[b]); points.Add(corners[c]); points.Add(corners[d]);
                // A triangle a, b, c shows towards Cross(b - a, c - a).
                var normal = Vector3.Cross(corners[b] - corners[a], corners[c] - corners[a]);
                var middle = (corners[a] + corners[b] + corners[c] + corners[d]) * .25f;
                var want = corners.Length == 4 ? facing : centre - middle;
                if (Vector3.Dot(normal, want) > 0) triangles.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
                else triangles.AddRange(new[] { start, start + 2, start + 1, start, start + 3, start + 2 });
            }
            var mesh = new Mesh { name = "Key chest " + name.ToLowerInvariant() };
            mesh.SetVertices(points);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            made.Add(mesh);
            var view = new GameObject(name);
            view.transform.SetParent(parent, false);
            view.AddComponent<MeshFilter>().sharedMesh = mesh;
            view.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        // A closed chest: almost all triangles join into one piece, and a large share of the vertices lie on
        // the seam between the body and the lid.
        static bool Closed(Mesh mesh, Vector3[] vertices, Vector3 up, out float seam, out float bottom)
        {
            seam = bottom = 0;
            float top = float.MinValue;
            bottom = float.MaxValue;
            foreach (var p in vertices)
            {
                float h = Vector3.Dot(p, up);
                bottom = Mathf.Min(bottom, h);
                top = Mathf.Max(top, h);
            }
            float height = top - bottom;
            if (height < .1f) return false;
            const float Bin = .005f;
            var counts = new Dictionary<int, int>();
            foreach (var p in vertices)
            {
                float h = Vector3.Dot(p, up);
                if (h < bottom + height * .35f || h > bottom + height * .8f) continue;
                int bin = Mathf.FloorToInt(h / Bin);
                counts.TryGetValue(bin, out int n);
                counts[bin] = n + 1;
            }
            int best = 0, bestBin = 0;
            foreach (var pair in counts)
                if (pair.Value > best) { best = pair.Value; bestBin = pair.Key; }
            if (best < vertices.Length * .3f) return false;
            double sum = 0;
            int taken = 0;
            foreach (var p in vertices)
            {
                float h = Vector3.Dot(p, up);
                if (Mathf.FloorToInt(h / Bin) != bestBin) continue;
                sum += h;
                taken++;
            }
            seam = (float)(sum / taken);
            return LargestPiece(mesh, vertices) > .9f;
        }

        // Share of the triangles in the largest connected piece, with coincident vertices welded.
        static float LargestPiece(Mesh mesh, Vector3[] vertices)
        {
            var weld = new Dictionary<Vector3Int, int>();
            var parent = new int[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var key = Vector3Int.RoundToInt(vertices[i] * 2000f);
                if (!weld.TryGetValue(key, out int first)) weld[key] = first = i;
                parent[i] = first;
            }
            int Root(int x)
            {
                while (parent[x] != x) x = parent[x] = parent[parent[x]];
                return x;
            }
            int total = 0;
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                var triangles = mesh.GetTriangles(sub);
                total += triangles.Length / 3;
                for (int i = 0; i + 2 < triangles.Length; i += 3)
                {
                    int a = Root(triangles[i]);
                    parent[Root(triangles[i + 1])] = a;
                    parent[Root(triangles[i + 2])] = a;
                }
            }
            if (total == 0) return 0;
            var sizes = new Dictionary<int, int>();
            int largest = 0;
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                var triangles = mesh.GetTriangles(sub);
                for (int i = 0; i + 2 < triangles.Length; i += 3)
                {
                    int r = Root(triangles[i]);
                    sizes.TryGetValue(r, out int n);
                    sizes[r] = ++n;
                    largest = Mathf.Max(largest, n);
                }
            }
            return largest / (float)total;
        }

        // The horizontal sides of the walls, longer first: the turn of the smallest rectangle around them.
        // The artist meshes are not always square to their own axes.
        static (Vector3 length, Vector3 depth) Sides(List<Vector3> walls, Vector3 up)
        {
            var a0 = Vector3.Cross(up, Mathf.Abs(up.x) < .9f ? Vector3.right : Vector3.forward).normalized;
            var b0 = Vector3.Cross(up, a0).normalized;
            float bestArea = float.MaxValue;
            Vector3 bestA = a0, bestB = b0;
            float bestSpanA = 0, bestSpanB = 0;
            for (float turn = 0; turn < 90f; turn += .5f)
            {
                float radians = turn * Mathf.Deg2Rad;
                var a = a0 * Mathf.Cos(radians) + b0 * Mathf.Sin(radians);
                var b = Vector3.Cross(up, a).normalized;
                float minA = float.MaxValue, maxA = float.MinValue, minB = float.MaxValue, maxB = float.MinValue;
                foreach (var p in walls)
                {
                    float x = Vector3.Dot(p, a), y = Vector3.Dot(p, b);
                    if (x < minA) minA = x;
                    if (x > maxA) maxA = x;
                    if (y < minB) minB = y;
                    if (y > maxB) maxB = y;
                }
                float area = (maxA - minA) * (maxB - minB);
                if (area >= bestArea - 1e-6f) continue;
                bestArea = area;
                bestA = a;
                bestB = b;
                bestSpanA = maxA - minA;
                bestSpanB = maxB - minB;
            }
            return bestSpanA >= bestSpanB ? (bestA, bestB) : (bestB, bestA);
        }

        // An open chest in the model: the key lies on the lowest flat floor wide enough to hold it.
        Vector3 OpenFloor()
        {
            var shape = GetComponent<Collider>();
            var bounds = shape ? shape.bounds : new Bounds(transform.position, Vector3.one);
            Vector3 best = transform.InverseTransformPoint(new Vector3(bounds.center.x, bounds.max.y + .02f, bounds.center.z));
            if (!shape) return best;
            const float Step = .08f, Window = .16f;
            float lowest = float.MaxValue, ground = bounds.min.y + .06f;
            bool Hit(Vector3 at, out float height)
            {
                height = 0;
                var ray = new Ray(new Vector3(at.x, bounds.max.y + .5f, at.z), Vector3.down);
                if (!shape.Raycast(ray, out var hit, bounds.size.y + 1f) || hit.normal.y < .8f) return false;
                height = hit.point.y;
                return true;
            }
            for (float x = bounds.min.x; x <= bounds.max.x; x += Step)
                for (float z = bounds.min.z; z <= bounds.max.z; z += Step)
                {
                    var at = new Vector3(x, 0, z);
                    if (!Hit(at, out float height) || height < ground || height >= lowest) continue;
                    bool flat = true;
                    foreach (var offset in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                        if (!Hit(at + offset * Window, out float near) || Mathf.Abs(near - height) > .02f) { flat = false; break; }
                    if (!flat) continue;
                    lowest = height;
                    best = transform.InverseTransformPoint(new Vector3(x, height + .015f, z));
                }
            return best;
        }

        void ShowKey()
        {
            var prefab = Resources.Load<GameObject>("MeowDeep/" + LootKinds.Find(LootKinds.GateKey).visual);
            GameObject view;
            if (prefab) view = Instantiate(prefab, transform, false);
            else
            {
                view = GameObject.CreatePrimitive(PrimitiveType.Cube);
                view.transform.SetParent(transform, false);
                view.transform.localScale = new Vector3(.22f, .02f, .06f);
            }
            view.name = "Gate key";
            foreach (var shape in view.GetComponentsInChildren<Collider>()) Discard(shape);
            keyView = view.transform;
            // The key model lies flat along its X axis: here it lies on the chest floor, a little askew to the chest.
            var along = Vector3.ProjectOnPlane(transform.TransformDirection(keyAlong), Vector3.up);
            if (along.sqrMagnitude < .01f) along = Vector3.forward;
            keyView.localPosition = keySpot;
            keyView.rotation = Quaternion.LookRotation(along, Vector3.up) * Quaternion.Euler(0, -75, 0);
            var scale = transform.lossyScale;
            keyView.localScale = Vector3.Scale(keyView.localScale, new Vector3(1 / Mathf.Max(.01f, Mathf.Abs(scale.x)),
                1 / Mathf.Max(.01f, Mathf.Abs(scale.y)), 1 / Mathf.Max(.01f, Mathf.Abs(scale.z))));
            // A faint warm light so the key catches the eye in a dark chest.
            var light = new GameObject("Key glow");
            light.transform.SetParent(keyView, false);
            light.transform.position = keyView.position + Vector3.up * .3f;
            var glow = light.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(1f, .78f, .42f);
            glow.range = .9f;
            glow.intensity = .9f;
            glow.shadows = LightShadows.None;
            view.SetActive(false);
        }

        void LateUpdate()
        {
            var game = Expedition.I;
            if (!game || game.State.scene != gameObject.scene.name || !station) return;
            Show(game.State, Time.deltaTime);
        }

        // Shows the lid and the key for this state; moves the lid at most `dt` seconds of its swing.
        public void Show(WorldState state, float dt)
        {
            Build();
            int index = station ? station.index : 0;
            if (hinge)
            {
                float goal = KeyRules.LidOpen(state, index) ? openAngle : 0f;
                angle = Mathf.MoveTowards(angle, goal, Swing * dt);
                hinge.localRotation = Quaternion.AngleAxis(angle, hingeAxis);
            }
            bool shown = KeyRules.KeyShown(state, index, HasLid) && (!hinge || Mathf.Abs(angle) > 25f);
            if (keyView && keyView.gameObject.activeSelf != shown) keyView.gameObject.SetActive(shown);
        }
    }
}
