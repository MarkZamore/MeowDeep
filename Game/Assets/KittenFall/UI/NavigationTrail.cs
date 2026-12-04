
using System.Collections.Generic;
using UnityEngine;

namespace MeowDeep
{
    internal sealed class NavigationTrail
    {
        internal const string Action = "navigationTrail";
        internal const float Cooldown = 5f, Spacing = .65f, VisibleLength = 12f, Speed = ActorTuning.SprintSpeed * 1.10f;
        const float EndHold = 1.1f;
        readonly NavigationRoute planner = new NavigationRoute();
        readonly List<TrailGoal> goals = new List<TrailGoal>();
        readonly Dictionary<string[], int> lastLines = new Dictionary<string[], int>();
        readonly System.Random random = new System.Random();
        readonly RaycastHit[] surfaces = new RaycastHit[16];
        readonly List<Stamp> stamps = new List<Stamp>();
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<Color32> colors = new List<Color32>();
        readonly List<int> triangles = new List<int>();

        WorldMap map;
        FloorDoor gate;
        PuzzleBridge bridge;
        Transform plank;
        Vector3 plankPosition;
        Quaternion plankRotation;
        TrailGoal active;
        GameObject view;
        Mesh mesh;
        Material material;
        Texture2D mask;
        float readyAt, started, subtitleUntil, nextValidate, length, bridgePose;
        int sceneEpoch;
        bool usesBridge, gateWasOpen;
        string thought;

        readonly struct Stamp
        {
            internal readonly Vector3 center, right, forward;
            internal readonly float distance;

            internal Stamp(Vector3 point, Vector3 right, Vector3 forward, float distance)
            {
                center = point;
                this.right = right;
                this.forward = forward;
                this.distance = distance;
            }
        }

        internal static bool Available(WorldMap world, WorldState state) =>
            world && state != null && state.phase == "Dungeon" && state.floor is >= 1 and <= 5 &&
            state.floor == world.floor && state.scene == world.gameObject.scene.name && !state.transitioning &&
            !BarracksFinale.Playing(state);

        internal static float Recharge(float remaining) => 1 - Mathf.Clamp01(remaining / Cooldown);
        internal float Charge => Recharge(readyAt - Time.unscaledTime);
        internal float ThoughtAlpha => Mathf.Clamp01((subtitleUntil - Time.unscaledTime) / .45f);
        internal string Thought => ThoughtAlpha > 0f ? thought : null;

        internal void Tick(WorldMap world, WorldState state, CrewMember actor)
        {
            if (world != map || state?.sceneEpoch != sceneEpoch)
            {
                Clear();
                readyAt = 0f;
                lastLines.Clear();
                map = world;
                sceneEpoch = state?.sceneEpoch ?? 0;
                gate = null;
                bridge = null;
                if (map)
                {
                    foreach (var door in map.GetComponentsInChildren<FloorDoor>())
                        if (door.gate) { gate = door; break; }
                    bridge = map.GetComponentInChildren<PuzzleBridge>();
                }
            }

            if (!Available(world, state) || !(actor?.hp > 0))
            {
                Clear();
                return;
            }
            float now = Time.unscaledTime;
            if (now >= subtitleUntil) thought = null;
            if (thought == null && stamps.Count == 0) return;

            if (now >= nextValidate)
            {
                nextValidate = now + .2f;
                NavigationGoals.Collect(world, state, actor, gate, goals);
                bool bank = active.target == TrailTarget.BridgeBank;
                bool traversal = bank || active.target is TrailTarget.Climb or TrailTarget.Plank;
                bool movingPlank = plank && ((plank.position - plankPosition).sqrMagnitude > .04f ||
                    Quaternion.Angle(plank.rotation, plankRotation) > 5f);
                bool lostPlank = active.target == TrailTarget.Plank && !active.fixture;
                if (state.gateOpen != gateWasOpen || (!traversal && !goals.Exists(goal => active.StillMatches(goal))) ||
                    ((usesBridge || bank) && bridge && Mathf.Abs(bridge.Progress - bridgePose) > .001f) ||
                    movingPlank || lostPlank)
                {
                    Clear();
                    return;
                }
            }
            if (stamps.Count > 0) Draw(now - started);
        }

        internal bool Activate(WorldMap world, WorldState state, CrewMember actor)
        {
            if (!Available(world, state) || actor?.CanAct != true || Time.unscaledTime < readyAt) return false;
            NavigationGoals.Collect(world, state, actor, gate, goals);
            if (!planner.Find(world, state, actor, gate, bridge, goals, out var goal, out var points)) return false;
            if (!EnsureView()) return false;
            Clear();
            active = goal;
            bridgePose = bridge ? bridge.Progress : 0f;
            usesBridge = planner.UsedBridge;
            gateWasOpen = state.gateOpen;
            plank = planner.UsedPlank ? planner.UsedPlank : active.target == TrailTarget.Plank ? active.fixture : null;
            if (plank)
            {
                plankPosition = plank.position;
                plankRotation = plank.rotation;
            }

            float now = Time.unscaledTime;
            started = now;
            readyAt = now + Cooldown;
            nextValidate = now + .2f;

            string[] lines = TrailThoughts.For(active);
            int last = lastLines.TryGetValue(lines, out var index) ? index : -1;
            int next = TrailThoughts.Pick(last, random.Next);
            lastLines[lines] = next;
            thought = lines[next];
            subtitleUntil = now + 3.8f;

            StampRoute(points, Quaternion.Euler(0f, actor.yaw, 0f) * Vector3.forward);
            Draw(0f);
            return true;
        }

        void StampRoute(Vector3[] route, Vector3 facing)
        {
            length = 0f;
            float next = .42f;
            Vector3 forward = facing;
            for (int i = 1; i < route.Length; ++i)
            {
                Vector3 step = route[i] - route[i - 1];
                float distance = step.magnitude;
                if (distance < .01f) continue;
                forward = step / distance;
                float end = length + distance;
                while (next <= end)
                {
                    Place(route[i - 1] + forward * (next - length), forward, next);
                    next += Spacing;
                }
                length = end;
            }

            Vector3 finish = route[route.Length - 1];
            if (length < .35f) Place(finish + facing * .22f, facing, 0f);
            else if (stamps.Count == 0 || length - stamps[stamps.Count - 1].distance > .33f)
                Place(finish, forward, length);
        }

        void Place(Vector3 point, Vector3 along, float distance)
        {
            int count = Physics.RaycastNonAlloc(point + Vector3.up * .54f, Vector3.down, surfaces, 1.10f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            Vector3 normal = Vector3.up;
            Vector3 center = point;
            for (int i = 0; i < count; ++i)
            {
                var hit = surfaces[i];
                bool onPlank = plank && hit.transform.IsChildOf(plank);
                if (hit.normal.y < .65f || hit.distance >= nearest || map.InPit(hit.point + Vector3.up * .02f) ||
                    hit.collider is CharacterController || hit.collider.GetComponentInParent<FloorDoor>() ||
                    (!onPlank && (hit.collider.GetComponentInParent<PhysicsProp>() ||
                        hit.rigidbody && !hit.rigidbody.isKinematic))) continue;
                nearest = hit.distance;
                normal = hit.normal;
                center = hit.point;
            }
            if (float.IsPositiveInfinity(nearest)) return;
            Vector3 forward = Vector3.ProjectOnPlane(along, normal).normalized;
            Vector3 right = Vector3.Cross(normal, forward);
            if (right.sqrMagnitude < .5f) return;
            stamps.Add(new Stamp(center + normal * .023f, right * .24f, forward * .26f, distance));
        }

        internal static (float tail, float head) Window(float length, float time)
        {
            float passed = time * Speed + .43f;
            float head = Mathf.Min(length, passed);
            float tail = Mathf.Max(0f, head - VisibleLength);
            float after = Mathf.Max(0f, (passed - length) / Speed - EndHold);
            return (tail + after * Speed, head);
        }

        void Draw(float elapsed)
        {
            if (!mesh) return;
            (float tail, float head) = Window(length, elapsed);
            if (tail > length)
            {
                stamps.Clear();
                mesh.Clear();
                return;
            }
            vertices.Clear();
            uv.Clear();
            colors.Clear();
            triangles.Clear();
            foreach (Stamp stamp in stamps)
            {
                if (stamp.distance + .01f < tail || stamp.distance > head + .01f) continue;
                float alpha = tail < .001f ? 1f : Mathf.Clamp01((stamp.distance - tail) / .38f);
                AddQuad(stamp, new Color32(255, 255, 255, (byte)(alpha * 255)));
            }
            mesh.Clear();
            if (vertices.Count == 0) return;
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
        }

        void AddQuad(Stamp stamp, Color32 color)
        {
            int start = vertices.Count;
            vertices.Add(stamp.center - stamp.right - stamp.forward);
            vertices.Add(stamp.center + stamp.right - stamp.forward);
            vertices.Add(stamp.center + stamp.right + stamp.forward);
            vertices.Add(stamp.center - stamp.right + stamp.forward);
            uv.Add(Vector2.zero);
            uv.Add(Vector2.right);
            uv.Add(Vector2.one);
            uv.Add(Vector2.up);
            for (int i = 0; i < 4; ++i) colors.Add(color);
            triangles.Add(start);
            triangles.Add(start + 2);
            triangles.Add(start + 1);
            triangles.Add(start);
            triangles.Add(start + 3);
            triangles.Add(start + 2);
        }

        bool EnsureView()
        {
            if (view) return true;
            var shader = Resources.Load<Shader>("MeowDeep/NavigationPaw");
            if (!shader) return false;
            if (!mask) mask = MakePaw(true);
            if (!material) material = new Material(shader) { mainTexture = mask, hideFlags = HideFlags.DontSave };
            if (!mesh)
            {
                mesh = new Mesh { name = "Navigation paw prints", hideFlags = HideFlags.DontSave };
                mesh.MarkDynamic();
            }
            view = new GameObject("Navigation Trail", typeof(MeshFilter), typeof(MeshRenderer));
            view.hideFlags = HideFlags.DontSave;
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(view, map.gameObject.scene);
            view.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = view.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return true;
        }

        internal void Clear()
        {
            stamps.Clear();
            if (mesh && mesh.vertexCount > 0) mesh.Clear();
            thought = null;
            subtitleUntil = 0f;
        }

        internal void Dispose()
        {
            if (view) Object.Destroy(view);
            if (mesh) Object.Destroy(mesh);
            if (material) Object.Destroy(material);
            if (mask) Object.Destroy(mask);
        }

        internal static Texture2D MakePaw(bool glow)
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, true)
            {
                name = "Navigation paw", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; ++y)
            for (int x = 0; x < size; ++x)
            {
                var p = new Vector2((x + .5f) / size, (y + .5f) / size);
                float d = Mathf.Min(Oval(p, .50f, .37f, .20f, .14f, 0f),
                    Mathf.Min(Oval(p, .38f, .34f, .105f, .090f, -.4f), Oval(p, .62f, .34f, .105f, .090f, .4f)));
                d = Mathf.Min(d, Oval(p, .25f, .57f, .071f, .096f, -.56f));
                d = Mathf.Min(d, Oval(p, .41f, .70f, .077f, .102f, -.22f));
                d = Mathf.Min(d, Oval(p, .59f, .70f, .077f, .102f, .22f));
                d = Mathf.Min(d, Oval(p, .75f, .57f, .071f, .096f, .56f));
                byte core = (byte)(Mathf.Clamp01(.5f - d * size) * 255);
                byte halo = (byte)((1f - Mathf.SmoothStep(0f, 1f, Mathf.Max(0f, d) / .135f)) * 255);
                pixels[y * size + x] = glow ? new Color32(core, halo, 0, 255) : new Color32(255, 255, 255, core);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        static float Oval(Vector2 p, float x, float y, float rx, float ry, float tilt)
        {
            p -= new Vector2(x, y);
            float a = Mathf.Sin(tilt), b = Mathf.Cos(tilt);
            var local = new Vector2((p.x * b + p.y * a) / rx, (p.y * b - p.x * a) / ry);
            return (local.magnitude - 1f) * Mathf.Min(rx, ry);
        }
    }
}
