using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MeowDeep.Actor.PlayTests")]

namespace MeowDeep
{
    [DefaultExecutionOrder(150)]
    public sealed class WatcherBrain : MonoBehaviour
    {
        static readonly List<WatcherBrain> instances = new List<WatcherBrain>();
        public static WatcherBrain Current => instances.Count > 0 ? instances[0] : null;
        public int Id { get; private set; }
        public EnemyKind Kind { get; private set; }
        public bool Disguised { get; private set; }
        public string Mode => mode;
        public Vector3 Eyes => transform.position + Vector3.up * ActorTuning.EnemyEye * scale.y;
        public float AttentionFor(string id) => attention.TryGetValue(id, out float value) ? value : 0f;

        const string Patrol = "Patrol", Chase = "Chase", Investigate = "Investigate", Search = "Search", Attack = "Attack";
        readonly Dictionary<string, float> attention = new Dictionary<string, float>();
        readonly HashSet<Hideout> remembered = new HashSet<Hideout>();
        readonly Dictionary<int, float> visited = new Dictionary<int, float>();
        NavMeshPath route;
        readonly RaycastHit[] hits = new RaycastHit[24];
        static readonly float[] detours = { 0, 30, -30, 60, -60, 90, -90 };

        WorldMap map;
        Transform skin;
        Animator animator;
        CharacterController capsule;
        string mode = Patrol, victim = "", lastVisualMode;
        Vector3 clue, destination, lastProgress;
        Vector3[] corners = Array.Empty<Vector3>();
        RatSwarm rats;
        string markedPlayer = "";
        Vector3 baseSkinScale, scale = Vector3.one;
        Vector3[] PatrolPoints => !map ? Array.Empty<Vector3>()
            : Kind == EnemyKind.Golem && map.guardPatrol.Length > 0 ? map.guardPatrol : map.patrol;
        int corner, node = -1, animationState;
        float pause, remainingSearch, strikeTime, pathRefresh, progressTime, spawnRetry, visualTime, pursuitRetry;
        bool struck, deployed, inspectedCover, forcefulStrike;

        void Awake()
        {
            instances.Add(this);
            route = new NavMeshPath();
            map = WorldMap.Current;
            skin = ActorView.AttachVisual(transform, "Enemy");
            // The authored eye sockets are 0.924 m above the FBX origin.
            baseSkinScale = skin.localScale * (ActorTuning.EnemyEye / .924f);
            skin.localScale = baseSkinScale;
            animator = skin.GetComponentInChildren<Animator>();
            capsule = gameObject.AddComponent<CharacterController>();
            capsule.radius = ActorTuning.EnemyRadius;
            capsule.height = 1.98f;
            capsule.center = Vector3.up * .99f;
            capsule.skinWidth = .035f;
            capsule.stepOffset = .2f;
            capsule.minMoveDistance = 0;
            capsule.enabled = false;
            skin.gameObject.SetActive(false);
            CrewMotion.NoiseMade += Heard;
        }

        void OnDestroy()
        {
            instances.Remove(this);
            CrewMotion.NoiseMade -= Heard;
        }

        public void Configure(int id, EnemyKind kind, Vector3 spawn, bool disguised)
        {
            Id = id;
            Kind = kind;
            Disguised = kind == EnemyKind.Mimic && disguised;
            scale = ActorTuning.VisualScale(kind);
            skin.localScale = Vector3.Scale(baseSkinScale, scale);
            Paint();
            if (kind == EnemyKind.RatKing && rats == null) rats = new RatSwarm(transform);
            Place(spawn);
        }

        void Paint()
        {
            var ink = new MaterialPropertyBlock();
            foreach (var surface in skin.GetComponentsInChildren<Renderer>(true))
            {
                var materials = surface.sharedMaterials;
                // The Watcher's Night and Burgundy maps are already very dark. Its pale Ghost
                // fur map preserves the authored texture detail when changing their hue.
                var pale = Array.Find(materials, material => material && material.name == "Ghost");
                for (int i = 0; i < materials.Length; i++)
                {
                    var material = materials[i];
                    if (!material || material.name != "Night" && material.name != "Ghost" &&
                        material.name != "Burgundy" && material.name != "Violet") continue;
                    if (Kind == EnemyKind.Possessed)
                    {
                        surface.SetPropertyBlock(null, i);
                        continue;
                    }
                    surface.GetPropertyBlock(ink, i);
                    if (pale && pale.HasProperty("_BaseMap") && pale.GetTexture("_BaseMap"))
                        ink.SetTexture("_BaseMap", pale.GetTexture("_BaseMap"));
                    Color color = ActorTuning.EnemyColor(Kind);
                    float shade = material.name == "Burgundy" ? .60f : material.name == "Night" ? .85f : 1.2f;
                    ink.SetColor("_BaseColor", new Color(color.r * shade, color.g * shade, color.b * shade));
                    surface.SetPropertyBlock(ink, i);
                }
            }
        }

        public void WakeMimic(string actorId)
        {
            if (!Disguised || !deployed) return;
            Disguised = false;
            skin.gameObject.SetActive(true);
            capsule.enabled = true;
            var opener = Expedition.I ? Expedition.I.State.Find(actorId) : null;
            InvestigateClue(opener?.position ?? transform.position);
            if (opener != null) Face(opener.position - transform.position, 360f);
        }

        public readonly struct Sight
        {
            public readonly ActorTuning.Vision field;
            public readonly int samples;
            public readonly bool sheltered, sees, nearby;
            internal Sight(ActorTuning.Vision field, int samples, bool sheltered, bool sees, bool nearby = false)
            {
                this.field = field;
                this.samples = samples;
                this.sheltered = sheltered;
                this.sees = sees;
                this.nearby = nearby;
            }
        }

        public ActorTuning.Vision Sense(CrewMember actor) => Inspect(actor).field;

        public Sight Inspect(CrewMember actor)
        {
            if (actor == null || actor.hp <= 0 || Disguised) return default;
            var offset = ActorTuning.Horizontal(actor.position - transform.position);
            float distance = offset.magnitude;
            bool sheltered = actor.crouched && Hideout.Safe(actor.position);
            if (Kind == EnemyKind.Blind)
            {
                var nearField = new ActorTuning.Vision(0f, 0f, .45f, ActorTuning.BlindProximity);
                bool nearby = !sheltered && distance <= nearField.proximity &&
                    Mathf.Abs(actor.position.y - transform.position.y) < .9f &&
                    Clear(transform.position + Vector3.up * .47f, actor.position + Vector3.up * .47f, actor.id);
                return new Sight(nearField, 0, sheltered, false, nearby);
            }
            int samples = sheltered || distance > 6.8f ? 0 : Samples(actor);
            var field = ActorTuning.Field(actor.crouched, samples, distance);
            bool sees = samples != 0 && distance <= field.distance &&
                (field.angle >= 360 || Vector3.Angle(transform.forward, offset) <= field.angle * .5f);
            return new Sight(field, samples, sheltered, sees);
        }

        public bool DeployInLab()
        {
            if (!map || map.floor != 6 || !Expedition.I || !Expedition.I.IsHost || !RadioLink.CanAdvance) return false;
            var crew = Expedition.I.State.crew;
            if (SafeSpawn(map.enemy, crew)) { Place(map.enemy); return true; }
            foreach (var point in map.patrol)
                if (SafeSpawn(point, crew)) { Place(point); return true; }
            return false;
        }

        bool SafeSpawn(Vector3 point, CrewMember[] crew)
        {
            if (!NavMesh.SamplePosition(point, out var nav, 1f, NavMesh.AllAreas)) return false;
            foreach (var member in crew)
            {
                if (member.hp <= 0) continue;
                if (FlatDistance(point, member.position) < 4f) return false;
                if (Clear(CrewMotion.Eyes(member), point + Vector3.up * 1.3f, member.id)) return false;
            }
            return true;
        }

        void Place(Vector3 point)
        {
            capsule.enabled = false;
            transform.SetPositionAndRotation(point + Vector3.up * .025f, Quaternion.identity);
            deployed = true;
            capsule.enabled = !Disguised;
            skin.gameObject.SetActive(!Disguised);
            markedPlayer = "";
            if (Kind == EnemyKind.RatKing) rats.Place();
            rats?.SetVisible(Kind == EnemyKind.RatKing);
            attention.Clear();
            remembered.Clear();
            visited.Clear();
            corners = Array.Empty<Vector3>();
            node = NearestPatrol();
            mode = Patrol;
            victim = "";
            pause = 4f;
            ResetProgress();
        }

        internal void Tick(Expedition session, float dt)
        {
            if (!session.IsHost || !map || session.State.scene != gameObject.scene.name || session.State.transitioning) return;
            if (!deployed)
            {
                if (map.floor != 6 || Time.time < spawnRetry) return;
                spawnRetry = Time.time + .8f;
                if (!DeployInLab()) return;
            }
            Step(session.State, dt);
        }

        internal void Step(WorldState state, float dt)
        {
            if (!deployed || Disguised) return;
            Decide(state, dt);
            if (Kind == EnemyKind.RatKing && !state.transitioning)
            {
                string touched = rats.Tick(state.crew, dt);
                if (!string.IsNullOrEmpty(touched)) markedPlayer = touched;
            }
        }

        internal void CopyPresentationTo(WatcherState state)
        {
            state.id = Id;
            state.kind = Kind;
            state.position = transform.position;
            state.yaw = transform.eulerAngles.y;
            state.mode = mode;
            state.deployed = deployed;
            state.disguised = Disguised;
            state.pause = pause;
            state.strikeTime = strikeTime;
            state.markedPlayer = markedPlayer;
            if (Kind == EnemyKind.RatKing)
            {
                if (state.ratPositions == null || state.ratPositions.Length != RatSwarm.Count)
                    state.ratPositions = new Vector3[RatSwarm.Count];
                rats.CopyPositionsTo(state.ratPositions);
            }
            else state.ratPositions = Array.Empty<Vector3>();
        }

        internal WatcherState Capture()
        {
            // Snapshot relative durations because each Player has its own Unity clock.
            var state = new WatcherState
            {
                struck = struck, inspectedCover = inspectedCover, forcefulStrike = forcefulStrike, victim = victim,
                clue = clue, destination = destination, lastProgress = lastProgress, corners = corners,
                corner = corner, node = node, remainingSearch = remainingSearch,
                pathRefresh = pathRefresh, progressTime = progressTime,
                spawnRetry = Mathf.Max(0, spawnRetry - Time.time),
                pursuitRetry = Mathf.Max(0, pursuitRetry - Time.time),
                noticed = new string[attention.Count], attention = new float[attention.Count],
                visited = new int[visited.Count], visitAges = new float[visited.Count],
                rememberedCover = new Vector3[remembered.Count]
            };
            CopyPresentationTo(state);
            int i = 0;
            foreach (var sample in attention)
            {
                state.noticed[i] = sample.Key;
                state.attention[i++] = sample.Value;
            }
            i = 0;
            foreach (var sample in visited)
            {
                state.visited[i] = sample.Key;
                state.visitAges[i++] = Mathf.Max(0, Time.time - sample.Value);
            }
            i = 0;
            foreach (var cover in remembered) state.rememberedCover[i++] = cover.transform.position;
            return state;
        }

        internal void Restore(WorldState world)
        {
            if (world.watcher == null || !world.watcher.Valid()) return;
            Restore(world.watcher);
            transform.SetPositionAndRotation(world.enemyPosition, Quaternion.Euler(0, world.enemyYaw, 0));
            mode = string.IsNullOrEmpty(world.enemyMode) ? Patrol : world.enemyMode;
        }

        internal void RenderReplica(WatcherState saved)
        {
            capsule.enabled = false;
            transform.SetPositionAndRotation(saved.position, Quaternion.Euler(0, saved.yaw, 0));
            deployed = saved.deployed;
            Disguised = saved.disguised;
            capsule.enabled = deployed && !Disguised;
            if (skin.gameObject.activeSelf != capsule.enabled) skin.gameObject.SetActive(capsule.enabled);
            mode = string.IsNullOrEmpty(saved.mode) ? Patrol : saved.mode;
            pause = saved.pause;
            strikeTime = saved.strikeTime;
            markedPlayer = saved.markedPlayer ?? "";
            if (Kind == EnemyKind.RatKing)
            {
                rats.SetPositions(saved.ratPositions);
                rats.SetVisible(deployed);
            }
        }

        internal void Restore(WatcherState saved)
        {
            if (saved == null || !saved.Valid()) return;
            RenderReplica(saved);
            if (Kind == EnemyKind.RatKing && Expedition.I) rats.PrimeContacts(Expedition.I.State.crew);
            victim = saved.victim;
            clue = saved.clue;
            destination = saved.destination;
            lastProgress = saved.lastProgress;
            corners = saved.corners ?? Array.Empty<Vector3>();
            corner = saved.corner;
            node = saved.node;
            pause = saved.pause;
            remainingSearch = saved.remainingSearch;
            strikeTime = saved.strikeTime;
            pathRefresh = saved.pathRefresh;
            progressTime = saved.progressTime;
            spawnRetry = Time.time + saved.spawnRetry;
            pursuitRetry = Time.time + saved.pursuitRetry;
            struck = saved.struck;
            forcefulStrike = saved.forcefulStrike;
            inspectedCover = saved.inspectedCover;
            attention.Clear();
            visited.Clear();
            remembered.Clear();
            for (int i = 0; i < saved.noticed.Length; ++i) attention[saved.noticed[i]] = saved.attention[i];
            for (int i = 0; i < saved.visited.Length; ++i) visited[saved.visited[i]] = Time.time - saved.visitAges[i];
            foreach (var cover in Hideout.Active)
                if (Array.IndexOf(saved.rememberedCover, cover.transform.position) >= 0) remembered.Add(cover);
        }

        void Decide(WorldState state, float dt)
        {
            CrewMember close = null, seen = null;
            var marked = string.IsNullOrEmpty(markedPlayer) ? null : state.Find(markedPlayer);
            if (marked == null || marked.hp <= 0)
            {
                marked = null;
                markedPlayer = "";
            }
            float nearestClose = float.PositiveInfinity, nearestSeen = float.PositiveInfinity;
            foreach (var actor in state.crew)
            {
                if (actor.hp <= 0) { attention.Remove(actor.id); continue; }
                float distance = FlatDistance(actor.position, transform.position);
                var sight = Inspect(actor);
                float accumulated = ActorTuning.Attention(AttentionFor(actor.id), sight.sees || sight.nearby, sight.field.recognition, sight.sheltered, dt);
                attention[actor.id] = accumulated;
                if (sight.sees)
                {
                    foreach (var table in Hideout.Active)
                        if (FlatDistance(table.transform.position, actor.position) <= 1.8f) remembered.Add(table);
                    if (actor == marked && accumulated >= 1f)
                    {
                        marked = null;
                        markedPlayer = "";
                    }
                }
                if ((sight.sees || sight.nearby) && accumulated >= 1f && distance < nearestSeen)
                {
                    seen = actor;
                    nearestSeen = distance;
                }
                if (distance <= ActorTuning.AttackRange && !sight.sheltered && distance < nearestClose && InReach(actor, false))
                {
                    close = actor;
                    nearestClose = distance;
                }
            }
            if (mode == Attack)
            {
                strikeTime += dt;
                if (!struck && strikeTime >= ActorTuning.AttackWindup)
                {
                    struck = true;
                    var target = state.Find(victim);
                    if (target != null && target.hp > 0 && InReach(target, true))
                    {
                        float force = forcefulStrike ? ActorTuning.LungingBiteForce : ActorTuning.BiteForce;
                        Expedition.I.Damage(target.id, ActorTuning.BiteDamage, target.position - transform.position, force);
                    }
                }
                if (strikeTime >= ActorTuning.AttackDuration) InvestigateClue(clue);
                return;
            }
            if (close != null && (marked == null || close == marked))
            {
                Face(close.position - transform.position, 360);
                forcefulStrike = mode == Chase;
                mode = Attack;
                victim = close.id;
                clue = close.position;
                struck = false;
                strikeTime = 0;
                return;
            }
            var targetActor = marked ?? seen;
            if (targetActor != null && Time.time >= pursuitRetry)
            {
                if (mode != Chase || victim != targetActor.id) { ResetProgress(); pathRefresh = 0; }
                mode = Chase;
                victim = targetActor.id;
                clue = targetActor.position;
                if (!Travel(clue, ActorTuning.PursuitSpeed, dt))
                {
                    pursuitRetry = Time.time + 1.1f;
                    InvestigateClue(clue);
                }
                return;
            }
            if (mode == Chase) InvestigateClue(clue);
            if (mode == Patrol) PatrolStep(dt);
            else SearchStep(dt);
        }

        void Heard(Vector3 source, float radius)
        {
            var session = Expedition.I;
            if (!session || !session.IsHost || !RadioLink.CanAdvance || session.State.transitioning ||
                session.State.scene != gameObject.scene.name) return;
            Hear(source, radius, session.State.exitOpen);
        }

        internal void Hear(Vector3 source, float radius, bool escaping)
        {
            if (!deployed || Disguised || mode == Chase || mode == Attack) return;
            radius *= ActorTuning.HearingMultiplier(Kind, escaping);
            if (FlatDistance(transform.position, source) <= radius) InvestigateClue(source);
        }

        void InvestigateClue(Vector3 position)
        {
            mode = Investigate;
            victim = "";
            clue = position;
            destination = position;
            inspectedCover = false;
            pathRefresh = 0;
            ResetProgress();
        }

        void SearchStep(float dt)
        {
            if (mode == Investigate)
            {
                if (FlatDistance(transform.position, destination) > ActorTuning.ArrivalDistance &&
                    Travel(destination, ActorTuning.PursuitSpeed, dt)) return;
                if (!inspectedCover)
                {
                    inspectedCover = true;
                    Hideout near = null;
                    float nearest = float.PositiveInfinity;
                    foreach (var table in Hideout.Active)
                    {
                        float distance = FlatDistance(table.transform.position, clue);
                        if (distance >= nearest || distance > (remembered.Contains(table) ? 4.5f : 3f)) continue;
                        nearest = distance;
                        near = table;
                    }
                    if (near && near.roof)
                    {
                        var edge = near.roof.ClosestPoint(transform.position);
                        var outward = ActorTuning.Horizontal(transform.position - near.roof.bounds.center).normalized;
                        var target = edge + outward * (ActorTuning.EnemyRadius + .12f);
                        if (NavMesh.SamplePosition(target, out var nav, 1.2f, NavMesh.AllAreas))
                        {
                            destination = nav.position;
                            pathRefresh = 0;
                            ResetProgress();
                            return;
                        }
                    }
                }
                mode = Search;
                remainingSearch = ActorTuning.SearchTime;
            }
            remainingSearch -= dt;
            transform.Rotate(Vector3.up, dt * ActorTuning.SearchTurn);
            if (remainingSearch <= 0)
            {
                mode = Patrol;
                node = NearestPatrol();
                corners = Array.Empty<Vector3>();
                pause = .2f;
            }
        }

        int NearestPatrol()
        {
            float best = float.PositiveInfinity;
            int selected = -1;
            for (int i = 0; i < PatrolPoints.Length; i++)
            {
                float distance = (PatrolPoints[i] - transform.position).sqrMagnitude;
                if (distance < best) { best = distance; selected = i; }
            }
            return selected;
        }

        void PatrolStep(float dt)
        {
            if (PatrolPoints.Length == 0) return;
            if (pause > 0) { pause -= dt; return; }
            if (corners.Length == 0 || FlatDistance(transform.position, destination) <= ActorTuning.ArrivalDistance)
            {
                if (corners.Length != 0) { pause = 1.5f; visited[node] = Time.time; corners = Array.Empty<Vector3>(); return; }
                int next = SelectNeighbor();
                if (next < 0) { pause = 1.1f; return; }
                node = next;
                destination = PatrolPoints[node];
                pathRefresh = 0;
                ResetProgress();
            }
            if (!Travel(destination, ActorTuning.PatrolSpeed, dt))
            {
                visited[node] = Time.time;
                node = NearestPatrol();
                corners = Array.Empty<Vector3>();
                pause = .15f;
            }
        }

        int SelectNeighbor()
        {
            int choice = -1;
            float oldest = float.PositiveInfinity, shortest = float.PositiveInfinity;
            if (!NavMesh.SamplePosition(transform.position, out var from, 1f, NavMesh.AllAreas)) return -1;
            for (int i = 0; i < PatrolPoints.Length; i++)
            {
                if (i == node && PatrolPoints.Length > 1) continue;
                var target = PatrolPoints[i];
                if (!NavMesh.SamplePosition(target, out var to, 1f, NavMesh.AllAreas) ||
                    NavMesh.Raycast(from.position, to.position, out _, NavMesh.AllAreas)) continue;
                float time = visited.TryGetValue(i, out float timestamp) ? timestamp : float.NegativeInfinity;
                float distance = (target - transform.position).sqrMagnitude;
                if (time < oldest || time == oldest && distance < shortest)
                {
                    oldest = time;
                    shortest = distance;
                    choice = i;
                }
            }
            if (choice >= 0) return choice;
            // Curved corridors may not see another patrol node along a straight NavMesh ray.
            for (int i = 0; i < PatrolPoints.Length; i++)
            {
                if (i == node || !PathTo(PatrolPoints[i])) continue;
                float time = visited.TryGetValue(i, out float stamp) ? stamp : float.NegativeInfinity;
                if (choice < 0 || time < oldest) { choice = i; oldest = time; }
            }
            return choice;
        }

        bool PathTo(Vector3 goal)
        {
            if (!NavMesh.SamplePosition(transform.position, out var a, 1f, NavMesh.AllAreas) ||
                !NavMesh.SamplePosition(goal, out var b, 1.2f, NavMesh.AllAreas)) return false;
            if (!NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, route) ||
                route.status != NavMeshPathStatus.PathComplete) return false;
            corners = route.corners;
            corner = 0;
            return corners.Length > 0;
        }

        bool Travel(Vector3 goal, float speed, float dt)
        {
            pathRefresh -= dt;
            if (pathRefresh <= 0 || corners.Length == 0)
            {
                pathRefresh = .32f;
                if (!PathTo(goal)) return false;
            }
            while (corner < corners.Length && FlatDistance(transform.position, corners[corner]) < .14f) corner++;
            if (corner >= corners.Length) return FlatDistance(transform.position, goal) < .35f;
            var direction = ActorTuning.Horizontal(corners[corner] - transform.position).normalized;
            var forward = Bypass(direction);
            if (forward.sqrMagnitude > 0)
            {
                Face(forward, 420 * dt);
                capsule.Move((forward * speed + Vector3.down * 1.5f) * dt);
            }
            if (FlatDistance(lastProgress, transform.position) >= .25f) ResetProgress();
            progressTime += dt;
            return progressTime < 1.1f;
        }

        Vector3 Bypass(Vector3 direction)
        {
            foreach (float angle in detours)
            {
                var ray = Quaternion.AngleAxis(angle, Vector3.up) * direction;
                // Look ahead along the body instead of rejecting the floor the capsule rests on.
                var offset = Vector3.up * .55f;
                int n = Physics.SphereCastNonAlloc(transform.position + offset, ActorTuning.EnemyRadius - .06f,
                    ray, hits, .65f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                bool blocked = false;
                for (int i = 0; i < n; i++)
                    if (hits[i].collider != capsule && hits[i].normal.y < .6f &&
                        !(mode == Chase && CrewMotion.IsActor(hits[i].collider, victim))) { blocked = true; break; }
                if (!blocked && !NavMesh.Raycast(transform.position, transform.position + ray * .35f, out _, NavMesh.AllAreas)) return ray;
            }
            return Vector3.zero;
        }

        void ResetProgress() { progressTime = 0; lastProgress = transform.position; }

        void Face(Vector3 direction, float amount)
        {
            direction = ActorTuning.Horizontal(direction);
            if (direction.sqrMagnitude > .0001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), amount);
        }

        static float FlatDistance(Vector3 a, Vector3 b) => ActorTuning.Horizontal(b - a).magnitude;

        bool InReach(CrewMember actor, bool checkFront)
        {
            if (actor.crouched && Hideout.Safe(actor.position)) return false;
            var hand = transform.position + Vector3.up * .58f;
            var target = actor.position + Vector3.up * .44f;
            Vector3 difference = target - hand;
            return difference.sqrMagnitude <= ActorTuning.AttackRange * ActorTuning.AttackRange &&
                (!checkFront || Vector3.Dot(transform.forward, difference) >= 0f) && Clear(hand, target, actor.id);
        }

        int Samples(CrewMember actor)
        {
            var eyes = Eyes;
            Vector3 head = actor.position + Vector3.up * (actor.crouched ? .69f : 1.12f);
            Vector3 shoulders = actor.position + Vector3.up * (actor.crouched ? .39f : .62f);
            Vector3 side = Quaternion.Euler(0, actor.yaw, 0) * Vector3.right * .19f;
            return (Clear(eyes, head, actor.id) ? 1 : 0) + (Clear(eyes, shoulders + side, actor.id) ? 1 : 0)
                + (Clear(eyes, shoulders - side, actor.id) ? 1 : 0);
        }

        bool Clear(Vector3 from, Vector3 to, string actorId)
        {
            Vector3 delta = to - from;
            int n = Physics.RaycastNonAlloc(from, delta.normalized, hits, delta.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var obstacle = hits[i].collider;
                if (obstacle != capsule && !CrewMotion.IsActor(obstacle, actorId)) return false;
            }
            return true;
        }

        void Update()
        {
            var session = Expedition.I;
            if (!session || session.State.scene != gameObject.scene.name) return;
            string displayed = mode;
            if (!skin.gameObject.activeSelf) return;
            if (lastVisualMode != displayed)
            {
                if (displayed == Chase) Soundscape.Alert(transform.position);
                visualTime = 0;
                lastVisualMode = displayed;
            }
            visualTime += Time.deltaTime;
            bool attack = displayed == Attack;
            float t = session.IsHost ? strikeTime : Mathf.Max(strikeTime, visualTime);
            float tilt = attack ? t < ActorTuning.AttackWindup ? -24f * t / ActorTuning.AttackWindup
                : 32f * Mathf.Clamp01(1 - (t - ActorTuning.AttackWindup) / .32f) : 0;
            skin.localRotation = Quaternion.Euler(tilt, 0, 0);
            if (!animator) return;
            string name = attack || displayed == Search || displayed == Patrol && pause > 0 ? "Idle" : displayed == Chase ? "Run" : "Walk";
            int hash = Animator.StringToHash(name);
            if (hash != animationState && animator.HasState(0, hash)) animator.CrossFadeInFixedTime(hash, .12f);
            animationState = hash;
        }
    }
}
