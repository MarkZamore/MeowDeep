using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace MeowDeep
{
    [DefaultExecutionOrder(150)]
    public sealed class WatcherBrain : MonoBehaviour
    {
        public static WatcherBrain Current { get; private set; }
        public Vector3 Eyes => transform.position + Vector3.up * ActorTuning.EnemyEye;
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
        int corner, node = -1, animationState, authorityEpoch;
        float pause, remainingSearch, strikeTime, pathRefresh, progressTime, spawnRetry, visualTime, checkKeyAfter;
        bool struck, deployed, inspectedCover, forcefulStrike;

        void Awake()
        {
            Current = this;
            route = new NavMeshPath();
            map = WorldMap.Current;
            skin = ActorView.AttachVisual(transform, "Enemy");
            // The authored eye sockets are 0.924 m above the FBX origin.
            skin.localScale *= ActorTuning.EnemyEye / .924f;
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
            if (Current == this) Current = null;
            CrewMotion.NoiseMade -= Heard;
        }

        public readonly struct Sight
        {
            public readonly ActorTuning.Vision field;
            public readonly int samples;
            public readonly bool sheltered, sees;
            internal Sight(ActorTuning.Vision field, int samples, bool sheltered, bool sees)
            {
                this.field = field;
                this.samples = samples;
                this.sheltered = sheltered;
                this.sees = sees;
            }
        }

        public ActorTuning.Vision Sense(CrewMember actor) => Inspect(actor).field;

        public Sight Inspect(CrewMember actor)
        {
            if (actor == null || actor.hp <= 0)
                return new Sight(ActorTuning.Field(false, 3, float.MaxValue), 0, false, false);
            var offset = ActorTuning.Horizontal(actor.position - transform.position);
            float distance = offset.magnitude;
            bool sheltered = actor.crouched && Hideout.Safe(actor.position);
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
            capsule.enabled = true;
            deployed = true;
            skin.gameObject.SetActive(true);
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
            if (!map || session.State.scene != gameObject.scene.name) return;
            if (authorityEpoch != session.State.hostEpoch)
            {
                authorityEpoch = session.State.hostEpoch;
                if (session.State.watcher != null) Restore(session.State);
            }
            if (!deployed)
            {
                if (map.floor != 6) Place(map.enemy);
                else
                {
                    if (Time.time < spawnRetry) return;
                    spawnRetry = Time.time + .8f;
                    if (!DeployInLab()) return;
                }
            }
            Decide(session.State, dt);
            if (session.State.transitioning) return;
            session.State.enemyPosition = transform.position;
            session.State.enemyYaw = transform.eulerAngles.y;
            session.State.enemyMode = mode;
        }

        internal WatcherState Capture()
        {
            // Snapshot relative durations because each Player has its own Unity clock.
            var state = new WatcherState
            {
                deployed = deployed, struck = struck, inspectedCover = inspectedCover, forcefulStrike = forcefulStrike, victim = victim,
                clue = clue, destination = destination, lastProgress = lastProgress, corners = corners,
                corner = corner, node = node, pause = pause, remainingSearch = remainingSearch,
                strikeTime = strikeTime, pathRefresh = pathRefresh, progressTime = progressTime,
                spawnRetry = Mathf.Max(0, spawnRetry - Time.time),
                checkKeyAfter = Mathf.Max(0, checkKeyAfter - Time.time),
                noticed = new string[attention.Count], attention = new float[attention.Count],
                visited = new int[visited.Count], visitAges = new float[visited.Count],
                rememberedCover = new Vector3[remembered.Count]
            };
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
            var saved = world.watcher;
            if (saved == null || !saved.Valid()) return;
            authorityEpoch = world.hostEpoch;
            capsule.enabled = false;
            transform.SetPositionAndRotation(world.enemyPosition, Quaternion.Euler(0, world.enemyYaw, 0));
            deployed = saved.deployed;
            capsule.enabled = deployed;
            skin.gameObject.SetActive(deployed);
            mode = string.IsNullOrEmpty(world.enemyMode) ? Patrol : world.enemyMode;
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
            checkKeyAfter = Time.time + saved.checkKeyAfter;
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
            float nearestClose = float.PositiveInfinity, nearestSeen = float.PositiveInfinity;
            foreach (var actor in state.crew)
            {
                if (actor.hp <= 0) { attention.Remove(actor.id); continue; }
                float distance = FlatDistance(actor.position, transform.position);
                var sight = Inspect(actor);
                float accumulated = ActorTuning.Attention(AttentionFor(actor.id), sight.sees, sight.field.recognition, sight.sheltered, dt);
                attention[actor.id] = accumulated;
                if (sight.sees)
                {
                    foreach (var table in Hideout.Active)
                        if (FlatDistance(table.transform.position, actor.position) <= 1.8f) remembered.Add(table);
                    if (accumulated >= 1f && distance < nearestSeen) { seen = actor; nearestSeen = distance; }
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
            if (close != null)
            {
                Face(close.position - transform.position, 360);
                forcefulStrike = mode == Chase;
                mode = Attack;
                state.enemyMode = Attack;
                victim = close.id;
                clue = close.position;
                struck = false;
                strikeTime = 0;
                return;
            }
            if (seen != null)
            {
                if (mode != Chase || victim != seen.id) { ResetProgress(); pathRefresh = 0; }
                mode = Chase;
                victim = seen.id;
                clue = seen.position;
                if (!Travel(clue, ActorTuning.PursuitSpeed, dt)) InvestigateClue(clue);
                return;
            }
            if (Time.time >= checkKeyAfter && KeyClue(state, out Vector3 key))
            {
                if (mode != Chase) { ResetProgress(); pathRefresh = 0; }
                mode = Chase;
                clue = key;
                victim = "";
                if (Travel(clue, ActorTuning.PursuitSpeed, dt)) return;
                checkKeyAfter = Time.time + 1.1f;
            }
            if (mode == Chase) InvestigateClue(clue);
            if (mode == Patrol) PatrolStep(dt);
            else SearchStep(dt);
        }

        bool KeyClue(WorldState state, out Vector3 position)
        {
            foreach (var item in state.items)
            {
                if (item.id != 6 || !item.active) continue;
                var carrier = string.IsNullOrEmpty(item.owner) ? null : state.Find(item.owner);
                position = carrier == null ? item.position : carrier.position;
                return true;
            }
            position = default;
            return false;
        }

        void Heard(Vector3 source, float radius)
        {
            if (!deployed || mode == Chase || mode == Attack || !Expedition.I || !Expedition.I.IsHost || !RadioLink.CanAdvance) return;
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
            for (int i = 0; i < map.patrol.Length; i++)
            {
                float distance = (map.patrol[i] - transform.position).sqrMagnitude;
                if (distance < best) { best = distance; selected = i; }
            }
            return selected;
        }

        void PatrolStep(float dt)
        {
            if (map.patrol.Length == 0) return;
            if (pause > 0) { pause -= dt; return; }
            if (corners.Length == 0 || FlatDistance(transform.position, destination) <= ActorTuning.ArrivalDistance)
            {
                if (corners.Length != 0) { pause = 1.5f; visited[node] = Time.time; corners = Array.Empty<Vector3>(); return; }
                int next = SelectNeighbor();
                if (next < 0) { pause = 1.1f; return; }
                node = next;
                destination = map.patrol[node];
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
            for (int i = 0; i < map.patrol.Length; i++)
            {
                if (i == node && map.patrol.Length > 1) continue;
                var target = map.patrol[i];
                if (!NavMesh.SamplePosition(transform.position, out var from, 1f, NavMesh.AllAreas) ||
                    !NavMesh.SamplePosition(target, out var to, 1f, NavMesh.AllAreas) ||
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
            for (int i = 0; i < map.patrol.Length; i++)
            {
                if (i == node || !PathTo(map.patrol[i])) continue;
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
            var state = session.State;
            string displayed = state.enemyMode;
            if (!session.IsHost)
            {
                bool visible = !string.IsNullOrEmpty(displayed);
                skin.gameObject.SetActive(visible);
                if (!visible) { capsule.enabled = false; return; }
                capsule.enabled = false;
                transform.SetPositionAndRotation(state.enemyPosition, Quaternion.Euler(0, state.enemyYaw, 0));
                capsule.enabled = true;
            }
            if (!skin.gameObject.activeSelf) return;
            if (lastVisualMode != displayed)
            {
                if (displayed == Chase) Soundscape.Alert(transform.position);
                visualTime = 0;
                lastVisualMode = displayed;
            }
            visualTime += Time.deltaTime;
            bool attack = displayed == Attack;
            float t = session.IsHost ? strikeTime : visualTime;
            float tilt = attack ? t < ActorTuning.AttackWindup ? -24f * t / ActorTuning.AttackWindup
                : 32f * Mathf.Clamp01(1 - (t - ActorTuning.AttackWindup) / .32f) : 0;
            skin.localRotation = Quaternion.Euler(tilt, 0, 0);
            if (!animator) return;
            string name = attack || displayed == Search || session.IsHost && pause > 0 ? "Idle" : displayed == Chase ? "Run" : "Walk";
            int hash = Animator.StringToHash(name);
            if (hash != animationState && animator.HasState(0, hash)) animator.CrossFadeInFixedTime(hash, .12f);
            animationState = hash;
        }
    }
}
