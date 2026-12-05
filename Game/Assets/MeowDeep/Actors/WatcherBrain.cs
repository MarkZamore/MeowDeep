using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace MeowDeep
{
    [DefaultExecutionOrder(150)]
    public sealed class WatcherBrain : MonoBehaviour
    {
        static readonly List<WatcherBrain> instances = new List<WatcherBrain>();
        public static WatcherBrain Current => instances.Count > 0 ? instances[0] : null;
        internal static IReadOnlyList<WatcherBrain> All => instances;
        // Every machine: the enemy whose attack is on show within reach of `point`, if any.
        internal static WatcherBrain StrikingNear(Vector3 point)
        {
            WatcherBrain nearest = null;
            float best = (ActorTuning.MaxAttackRange + 1f) * (ActorTuning.MaxAttackRange + 1f);
            foreach (var enemy in instances)
            {
                if (!enemy || enemy.mode != Attack) continue;
                float distance = (enemy.transform.position - point).sqrMagnitude;
                if (distance < best) { best = distance; nearest = enemy; }
            }
            return nearest;
        }
        // A body that stands in the world: door leaves stop short of it.
        internal bool Solid => deployed && !Disguised && capsule && capsule.enabled;
        internal Collider Body => capsule;
        // The head hitbox: a sphere round the snout where it reaches out past the body (ActorTuning.EnemyHead).
        internal bool Head(out Vector3 centre, out float radius)
        {
            centre = default;
            if (!ActorTuning.EnemyHead(Kind, out var local, out radius) || !Solid) return false;
            centre = transform.position + transform.rotation * local;
            return true;
        }
        public int Id { get; private set; }
        public EnemyKind Kind { get; private set; }
        public bool Disguised { get; private set; }
        public string Mode => mode;
        public Vector3 Eyes => transform.position + Vector3.up * ActorTuning.EnemyEye * scale.y;
        public float AttentionFor(string id) => attention.TryGetValue(id, out float value) ? value : 0f;

        const string Patrol = "Patrol", Chase = "Chase", Investigate = "Investigate", Search = "Search", Attack = "Attack";
        const string Stunned = "Stunned";
        const float MimicRevealTime = .5f;
        readonly Dictionary<string, float> attention = new Dictionary<string, float>();
        readonly HashSet<Hideout> remembered = new HashSet<Hideout>();
        readonly Dictionary<int, float> visited = new Dictionary<int, float>();
        NavMeshPath route;
        readonly RaycastHit[] hits = new RaycastHit[24];
        static readonly float[] detours = { 0, 30, -30, 60, -60, 90, -90 };

        WorldMap map;
        Transform skin;
        Animator animator;
        Vector3 skinScale;
        CharacterController capsule;
        string mode = Patrol, victim = "", lastVisualMode;
        Vector3 clue, destination, lastProgress;
        Vector3 lastFootPosition;
        float footTravel;
        float alertAfter = float.NegativeInfinity;
        int foot;
        Vector3[] corners = Array.Empty<Vector3>();
        RatSwarm rats;
        ParticleSystem stunSparks, revealSmoke;
        Material smokeMaterial;
        float revealIn;
        Material sparkMaterial;
        ParticleSystem.Particle[] stunStars;
        string markedPlayer = "";
        bool ratReportPending;
        Vector3 ratReportPoint;
        float moveAnimation;
        // Host only: the cat this enemy struck last and the time left before it may strike again
        // (ActorTuning.AttackCooldown).
        string bitten = "";
        float rest;
        // Host only: how this kind moves and strikes, the pause after a strike that landed, the calm after a chase
        // given up beyond the leash, how long a short-winded chaser has run and pants, and the age of a rat report.
        ActorTuning.EnemyProfile profile = ActorTuning.Enemy(EnemyKind.Possessed);
        float respite, calm, chaseTime, winded;
        bool landed;
        internal ActorTuning.EnemyProfile Profile => profile;
        internal bool Calm => calm > 0f;
        internal bool Winded => winded > 0f;
        // Host diagnostics: patrol legs abandoned because the enemy stopped getting anywhere.
        internal int PatrolStalls { get; private set; }
        internal int PatrolNode => node;
        Vector3 scale = Vector3.one;
        Vector3[] PatrolPoints => EnemyTerritory.For(map);
        int corner, node = -1;
        float pause, remainingSearch, strikeTime, pathRefresh, progressTime, spawnRetry, pursuitRetry, stunRemaining;
        bool struck, deployed, inspectedCover, forcefulStrike;
        // Host only: the door this enemy walks through after it got stuck there, and how long it has been stuck.
        FloorDoor passing, approachedDoor;
        Vector3 doorStuckFrom, doorApproach, travelDirection;
        float passingSince, doorStuck, shovedAt = float.NegativeInfinity;
        int doorwayDetour = -1;
        bool striding;
        internal FloorDoor Passing => passing;

        void Awake()
        {
            instances.Add(this);
            route = new NavMeshPath();
            map = WorldMap.Current;
            capsule = gameObject.AddComponent<CharacterController>();
            capsule.radius = ActorTuning.EnemyRadius;
            capsule.height = 1.98f;
            capsule.center = Vector3.up * .99f;
            capsule.skinWidth = .035f;
            capsule.stepOffset = .2f;
            FloorDoor.PassBrokenLeaves(capsule);
            capsule.minMoveDistance = 0;
            capsule.enabled = false;
            CrewMotion.NoiseMade += Heard;
        }

        void OnDestroy()
        {
            instances.Remove(this);
            CrewMotion.NoiseMade -= Heard;
            ReleaseDoor();
            if (sparkMaterial) Destroy(sparkMaterial);
            if (smokeMaterial) Destroy(smokeMaterial);
        }

        void OnDisable()
        {
            ResetFootsteps();
            if (stunSparks) stunSparks.gameObject.SetActive(false);
            if (revealSmoke) revealSmoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        public void Configure(int id, EnemyKind kind, Vector3 spawn, bool disguised, float chestHeight = 0f)
        {
            Id = id;
            Kind = kind;
            Disguised = kind == EnemyKind.Mimic && disguised;
            profile = ActorTuning.Enemy(kind);
            scale = ActorTuning.VisualScale(kind);
            if (kind == EnemyKind.Mimic)
            {
                float height = chestHeight > .2f ? chestHeight : .85f;
                capsule.radius = Mathf.Min(height * .41f, ActorTuning.EnemyRadius);
                capsule.height = height;
                capsule.center = Vector3.up * (height * .5f);
                capsule.stepOffset = Mathf.Min(.2f, height * .25f);
                scale *= height / 1.98f;
            }
            if (kind == EnemyKind.RatKing && rats == null) rats = new RatSwarm(transform, PatrolPoints);
            Place(spawn);
        }

        void EnsureSkin()
        {
            if (skin) return;
            animator = EnemyAppearance.Create(Kind, transform);
            skin = animator.transform;
            if (Kind == EnemyKind.Mimic) skin.localScale *= capsule.height / 1.98f;
            skinScale = skin.localScale;
        }

        public void WakeMimic(string actorId)
        {
            if (!Disguised || !deployed) return;
            Disguised = false;
            revealIn = MimicRevealTime;
            PlayRevealSmoke();
            var opener = Expedition.I ? Expedition.I.State.Find(actorId) : null;
            InvestigateClue(opener?.position ?? transform.position);
            if (opener != null) Face(opener.position - transform.position, 360f);
        }

        void PlayRevealSmoke()
        {
            if (!revealSmoke)
            {
                var source = new GameObject("Mimic smoke");
                source.SetActive(false);
                source.transform.SetParent(transform, false);
                source.transform.localPosition = Vector3.up * (capsule.height * .5f);
                revealSmoke = source.AddComponent<ParticleSystem>();
                var main = revealSmoke.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = .8f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(.55f, .85f);
                main.startSpeed = 0f;
                main.startSize = new ParticleSystem.MinMaxCurve(.36f, .65f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(.31f, .24f, .37f, .8f),
                    new Color(.60f, .53f, .63f, .7f));
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 38;
                var emission = revealSmoke.emission;
                emission.rateOverTime = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 32) });
                var shape = revealSmoke.shape;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = capsule.height * .45f;
                var velocity = revealSmoke.velocityOverLifetime;
                velocity.x = new ParticleSystem.MinMaxCurve(-.35f, .35f);
                velocity.y = new ParticleSystem.MinMaxCurve(.22f, .9f);
                velocity.z = new ParticleSystem.MinMaxCurve(-.35f, .35f);
                velocity.enabled = true;
                var growth = revealSmoke.sizeOverLifetime;
                growth.size = new ParticleSystem.MinMaxCurve(1.5f, AnimationCurve.Linear(0, .48f, 1, 1));
                growth.enabled = true;
                var fade = revealSmoke.colorOverLifetime;
                var gradient = new Gradient();
                gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                    new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(.86f, .35f), new GradientAlphaKey(0, 1) });
                fade.color = gradient;
                fade.enabled = true;
                smokeMaterial = new Material(Resources.Load<Shader>("MeowDeep/MimicSmoke"));
                revealSmoke.GetComponent<ParticleSystemRenderer>().sharedMaterial = smokeMaterial;
                source.SetActive(true);
            }
            revealSmoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            revealSmoke.Play();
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
            if (actor == null || actor.hp <= 0 || Disguised || revealIn > 0f) return default;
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

        void Place(Vector3 point)
        {
            EnsureSkin();
            capsule.enabled = false;
            transform.SetPositionAndRotation(point + Vector3.up * .025f, Quaternion.identity);
            ResetFootsteps();
            deployed = true;
            capsule.enabled = !Disguised;
            skin.gameObject.SetActive(!Disguised);
            markedPlayer = "";
            ratReportPending = false;
            ratReportPoint = default;
            moveAnimation = 0f;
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
            stunRemaining = revealIn = 0;
            respite = calm = chaseTime = winded = 0;
            landed = false;
            lastVisualMode = null;
            ReleaseDoor();
            TrackDoor(null, transform.position);
            travelDirection = Vector3.zero;
            shovedAt = float.NegativeInfinity;
            ResetProgress();
        }

        // A club swing: the first body along the view within reach, or else the nearest enemy within ClubAim degrees
        // of the view and that reach with nothing solid between, such as a mimic below the swing.
        internal static bool StunInFrontOf(CrewMember actor)
        {
            var eyes = CrewMotion.Eyes(actor);
            var direction = CrewMotion.Look(actor) * Vector3.forward;
            int scenery = Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Crew");
            var hits = Physics.SphereCastAll(eyes, ActorTuning.ClubRadius, direction, ActorTuning.ClubReach, scenery,
                QueryTriggerInteraction.Collide);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var hit in hits)
            {
                if (hit.collider.TryGetComponent<WatcherBrain>(out var watcher))
                {
                    if (watcher.Stun(actor.position)) return true;
                    break;
                }
                if (!hit.collider.isTrigger) break;
                var king = hit.collider.GetComponentInParent<WatcherBrain>();
                if (king && king.rats?.TryStun(hit.collider) == true) return true;
            }
            var heading = ActorTuning.Horizontal(direction);
            if (heading.sqrMagnitude < .0001f) heading = Quaternion.Euler(0, actor.yaw, 0) * Vector3.forward;
            WatcherBrain struck = null;
            float nearest = float.PositiveInfinity;
            foreach (var enemy in instances)
            {
                if (!enemy || !enemy.Solid || enemy.stunRemaining > 0 || enemy.revealIn > 0f ||
                    Mathf.Abs(enemy.transform.position.y - actor.position.y) > 1.2f) continue;
                var body = enemy.transform.position + Vector3.up * Mathf.Min(.6f, enemy.capsule.height * .5f);
                float reach = Struck(enemy, eyes, heading, enemy.transform.position, enemy.capsule.radius, body, actor.id);
                // The head counts as well: it reaches out past the body, towards the cat.
                if (enemy.Head(out var head, out float headRadius))
                    reach = Mathf.Min(reach, Struck(enemy, eyes, heading, head, headRadius, head, actor.id));
                if (reach > ActorTuning.ClubReach || reach >= nearest) continue;
                struck = enemy;
                nearest = reach;
            }
            return struck && struck.Stun(actor.position);
        }

        // How far the swing from `eyes` must reach to land on a round part of the enemy at `centre`: infinite when the
        // part lies outside ClubAim of the view or behind something solid.
        static float Struck(WatcherBrain enemy, Vector3 eyes, Vector3 heading, Vector3 centre, float radius, Vector3 aim,
            string actorId)
        {
            var offset = ActorTuning.Horizontal(centre - eyes);
            float reach = offset.magnitude - radius;
            if (offset.sqrMagnitude > .01f && Vector3.Angle(heading, offset) > ActorTuning.ClubAim ||
                !enemy.Clear(eyes, aim, actorId)) return float.PositiveInfinity;
            return reach;
        }

        bool Stun(Vector3 source)
        {
            if (!deployed || Disguised || stunRemaining > 0) return false;
            InvestigateClue(source);
            mode = Stunned;
            stunRemaining = ActorTuning.ClubStun;
            return true;
        }

        internal void Tick(Expedition session, float dt)
        {
            if (!session.IsHost || !map || session.State.scene != gameObject.scene.name || session.State.transitioning) return;
            if (!deployed) return;
            Step(session.State, dt);
        }

        internal void Step(WorldState state, float dt)
        {
            moveAnimation = 0f;
            if (!deployed || Disguised) return;
            if (revealIn > 0f)
            {
                revealIn = Mathf.Max(0f, revealIn - dt);
                if (revealIn <= 0f && NavMesh.SamplePosition(transform.position, out var ground, 1.2f, NavMesh.AllAreas))
                    transform.position = ground.position + Vector3.up * .025f;
                ShowRevealProgress();
                return;
            }
            WatchDoors(dt, striding);
            striding = false;
            if (stunRemaining > 0)
            {
                stunRemaining = Mathf.Max(0, stunRemaining - dt);
                if (stunRemaining == 0) InvestigateClue(clue);
            }
            else Decide(state, dt);

            // Set the scouts' world poses after the king has moved or turned their parent transform.
            if (rats != null && !state.transitioning)
            {
                string witness = rats.Tick(state.crew, dt, out var sighting);
                if (!string.IsNullOrEmpty(witness))
                {
                    markedPlayer = witness;
                    ratReportPoint = sighting;
                    ratReportPending = true;
                }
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
            state.stunRemaining = stunRemaining;
            state.revealIn = revealIn;
            state.markedPlayer = markedPlayer;
            state.ratReportPending = ratReportPending;
            state.ratReportPoint = ratReportPoint;
            state.moveAnimation = moveAnimation;
            if (rats != null) rats.Capture(state);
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
            EnsureSkin();
            capsule.enabled = false;
            transform.SetPositionAndRotation(saved.position, Quaternion.Euler(0, saved.yaw, 0));
            deployed = saved.deployed;
            Disguised = saved.disguised;
            bool revealStarted = saved.revealIn > 0f && revealIn <= 0f;
            revealIn = saved.revealIn;
            if (revealStarted) PlayRevealSmoke();
            ShowRevealProgress();
            mode = string.IsNullOrEmpty(saved.mode) ? Patrol : saved.mode;
            pause = saved.pause;
            strikeTime = saved.strikeTime;
            stunRemaining = saved.stunRemaining;
            markedPlayer = saved.markedPlayer ?? "";
            ratReportPoint = saved.ratReportPoint;
            ratReportPending = saved.ratReportPending;
            moveAnimation = saved.moveAnimation;
            if (rats != null)
            {
                rats.Apply(saved, false);
                rats.SetVisible(deployed);
            }
        }

        void ShowRevealProgress()
        {
            bool visible = deployed && !Disguised;
            capsule.enabled = visible && revealIn <= 0f;
            if (Kind == EnemyKind.Mimic)
            {
                float emerged = Mathf.InverseLerp(.21f, 0f, revealIn);
                visible &= emerged > 0f;
                if (visible) skin.localScale = skinScale * Mathf.Lerp(.25f, 1f, Mathf.SmoothStep(0f, 1f, emerged));
            }
            if (skin.gameObject.activeSelf != visible) skin.gameObject.SetActive(visible);
        }

        internal void Restore(WatcherState saved)
        {
            if (saved == null || !saved.Valid()) return;
            ReleaseDoor();
            RenderReplica(saved);
            TrackDoor(null, transform.position);
            travelDirection = Vector3.zero;
            rats?.Apply(saved, true);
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
            calm = Mathf.Max(0f, calm - dt);
            float nearestClose = float.PositiveInfinity, nearestSeen = float.PositiveInfinity;
            // The struck cat is left alone while it lies or gets up, and for the cooldown after it stands.
            rest = Mathf.Max(0, rest - dt);
            var struckCat = string.IsNullOrEmpty(bitten) ? null : state.Find(bitten);
            if (struckCat != null && struckCat.hp > 0 && !struckCat.CanAct) rest = Mathf.Max(rest, profile.cooldown);
            else if (rest <= 0) bitten = "";
            foreach (var actor in state.crew)
            {
                if (actor.hp <= 0) { attention.Remove(actor.id); continue; }
                float distance = FlatDistance(actor.position, transform.position);
                var sight = Inspect(actor);
                // An enemy walking back from a chase it gave up notices only a cat that comes within arm's length.
                bool noticing = (sight.sees || sight.nearby) && (calm <= 0f || distance <= sight.field.proximity);
                float accumulated = ActorTuning.Attention(AttentionFor(actor.id), noticing, sight.field.recognition, sight.sheltered, dt);
                attention[actor.id] = accumulated;
                if (sight.sees)
                {
                    foreach (var table in Hideout.Active)
                        if (FlatDistance(table.transform.position, actor.position) <= 1.8f) remembered.Add(table);
                }
                if (noticing && accumulated >= 1f && distance < nearestSeen)
                {
                    seen = actor;
                    nearestSeen = distance;
                }
                // A knocked-down cat is never struck, nor one still within its grace after it got up.
                if (distance <= profile.range && actor.CanAct && actor.biteProtection <= 0f && !sight.sheltered &&
                    distance < nearestClose && InReach(actor, false))
                {
                    close = actor;
                    nearestClose = distance;
                }
            }
            if (mode == Attack)
            {
                strikeTime += dt;
                if (!struck && strikeTime >= profile.windup)
                {
                    struck = true;
                    var target = state.Find(victim);
                    if (target != null && target.hp > 0 && target.biteProtection <= 0f && InReach(target, true))
                    {
                        float force = forcefulStrike ? profile.lunge : profile.force;
                        Expedition.I?.Bite(target.id, profile.damage, target.position - transform.position, force);
                        bitten = target.id;
                        landed = true;
                    }
                }
                if (strikeTime >= profile.duration)
                {
                    rest = profile.cooldown;
                    if (landed)
                    {
                        // The enemy stands over its blow for a moment before it goes after anyone again.
                        landed = false;
                        respite = profile.respite;
                        mode = Search;
                        remainingSearch = profile.search;
                        pathRefresh = 0;
                        ResetProgress();
                    }
                    else InvestigateClue(clue);
                }
                return;
            }
            if (respite > 0f)
            {
                respite = Mathf.Max(0f, respite - dt);
                ResetChase(dt);
                var lying = state.Find(bitten);
                if (lying != null) Face(lying.position - transform.position, 240f * dt);
                return;
            }
            if (close != null && rest <= 0f)
            {
                Face(close.position - transform.position, 360);
                forcefulStrike = mode == Chase;
                mode = Attack;
                victim = close.id;
                clue = close.position;
                struck = landed = false;
                strikeTime = 0;
                return;
            }
            // Never beyond the leash: a chase or a search that draws the enemy that far from its patrol is given up.
            if (mode != Patrol && !EnemyTerritory.Within(map, transform.position, profile.leash))
            {
                GiveUp();
                return;
            }
            var targetActor = seen;
            if (targetActor != null && Time.time >= pursuitRetry)
            {
                if (mode != Chase || victim != targetActor.id) { ResetProgress(); pathRefresh = 0; }
                mode = Chase;
                victim = targetActor.id;
                clue = targetActor.position;
                if (!Travel(clue, ChaseSpeed(dt), dt))
                {
                    pursuitRetry = Time.time + 1.1f;
                    InvestigateClue(clue);
                }
                return;
            }
            ResetChase(dt);
            if (ratReportPending)
            {
                ratReportPending = false;
                // A report from beyond the leash, or while the enemy walks back calm, is let go.
                if (calm <= 0f && EnemyTerritory.Within(map, ratReportPoint, profile.leash)) InvestigateClue(ratReportPoint);
                else if (mode == Chase) InvestigateClue(clue);
            }
            else if (mode == Chase) InvestigateClue(clue);
            if (mode == Patrol) PatrolStep(dt);
            else SearchStep(dt);
        }

        // A short-winded chaser runs at full speed for `burst` seconds, then pants at a walk for `winded` seconds.
        float ChaseSpeed(float dt)
        {
            if (profile.burst <= 0f) return profile.pursuit;
            if (winded > 0f)
            {
                winded = Mathf.Max(0f, winded - dt);
                if (winded <= 0f) chaseTime = 0f;
                return profile.windedSpeed;
            }
            chaseTime += dt;
            if (chaseTime >= profile.burst) winded = profile.winded;
            return profile.pursuit;
        }

        void ResetChase(float dt)
        {
            if (winded > 0f)
            {
                winded = Mathf.Max(0f, winded - dt);
                if (winded <= 0f) chaseTime = 0f;
            }
            else chaseTime = Mathf.Max(0f, chaseTime - dt);
        }

        // Lost: the enemy turns back to the nearest point of its patrol and, while it walks there, neither hears
        // noise nor notices a cat beyond arm's length.
        void GiveUp()
        {
            mode = Patrol;
            victim = markedPlayer = "";
            ratReportPending = false;
            calm = ActorTuning.EnemyCalmTime;
            foreach (var id in new List<string>(attention.Keys)) attention[id] = 0f;
            node = NearestPatrol();
            corners = Array.Empty<Vector3>();
            pause = .4f;
            pathRefresh = 0;
            ResetProgress();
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
            if (!deployed || Disguised || revealIn > 0f || stunRemaining > 0 || mode == Chase || mode == Attack ||
                calm > 0f || respite > 0f) return;
            radius *= ActorTuning.HearingMultiplier(Kind, escaping);
            // A noise beyond the enemy's rooms does not draw it out of them.
            if (FlatDistance(transform.position, source) <= radius && EnemyTerritory.Within(map, source, profile.leash))
                InvestigateClue(source);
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
                    Travel(destination, profile.investigate, dt)) return;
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
                remainingSearch = profile.search;
            }
            remainingSearch -= dt;
            if (remainingSearch <= 0)
            {
                mode = Patrol;
                markedPlayer = "";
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
            if (!Travel(destination, calm > 0f ? profile.patrol * 1.25f : profile.patrol, dt))
            {
                PatrolStalls++;
                visited[node] = Time.time;
                node = NearestPatrol();
                corners = Array.Empty<Vector3>();
                pause = .15f;
            }
        }

        // The next patrol point: the one visited longest ago, and of those never visited the closest along the floor.
        // Every point is considered, not only those in sight, so the enemy moves on from room to room instead of
        // pacing one, and makes the same round of its rooms again and again.
        int SelectNeighbor()
        {
            var points = PatrolPoints;
            if (!NavMesh.SamplePosition(transform.position, out var from, 1f, NavMesh.AllAreas)) return -1;
            int choice = -1;
            float oldest = 0f, shortest = 0f;
            for (int i = 0; i < points.Length; i++)
            {
                if (i == node && points.Length > 1) continue;
                if (!NavMesh.SamplePosition(points[i], out var to, 1.2f, NavMesh.AllAreas) ||
                    !NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, route) ||
                    route.status != NavMeshPathStatus.PathComplete) continue;
                float time = visited.TryGetValue(i, out float stamp) ? stamp : float.NegativeInfinity;
                float length = Length(route.corners);
                if (choice < 0 || time < oldest || time == oldest && length < shortest)
                {
                    choice = i;
                    oldest = time;
                    shortest = length;
                }
            }
            return choice;
        }

        static float Length(Vector3[] corners)
        {
            float length = 0f;
            for (int i = 1; i < corners.Length; i++) length += Vector3.Distance(corners[i - 1], corners[i]);
            return length;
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
            striding = true;
            pathRefresh -= dt;
            if (pathRefresh <= 0 || corners.Length == 0)
            {
                pathRefresh = .32f;
                if (!PathTo(goal)) return false;
            }
            while (corner < corners.Length && FlatDistance(transform.position, corners[corner]) < .14f) corner++;
            if (corner >= corners.Length)
            {
                if (FlatDistance(transform.position, goal) < .35f) return true;
                // A quick enemy reaches the end of a path planned for where its quarry was: plan on from here at once
                // instead of breaking off the chase.
                pathRefresh = .32f;
                if (!PathTo(goal)) return false;
                while (corner < corners.Length && FlatDistance(transform.position, corners[corner]) < .14f) corner++;
                if (corner >= corners.Length) return FlatDistance(transform.position, goal) < .35f;
            }
            var direction = ActorTuning.Horizontal(corners[corner] - transform.position).normalized;
            travelDirection = direction;
            var forward = Bypass(direction);
            if (forward.sqrMagnitude > 0)
            {
                Face(forward, 420 * dt);
                var before = transform.position;
                Stride(forward, speed, dt);
                if (FlatDistance(before, transform.position) > dt * .12f)
                    moveAnimation = mode == Chase ? 2f : 1f;
            }
            // Only real ground covered counts as progress. Shoving a leaf that turns gives a little more time, but a
            // leaf that keeps bouncing off its stop no longer keeps the enemy rubbing against it for ever.
            if (FlatDistance(lastProgress, transform.position) >= .25f) ResetProgress();
            progressTime += dt;
            bool crossing = approachedDoor && !passing || passing && Time.time - passingSince < ActorTuning.EnemyDoorPassTime;
            return crossing || progressTime < (Time.time - shovedAt < .4f ? 2f : 1.1f);
        }

        // Walking into a door leaf shoves it away along the stride; it never swings back into the enemy, so the
        // enemy does not get stuck opening the same door again and again. Enemies walk through broken leaves.
        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            var stride = ActorTuning.Horizontal(hit.moveDirection);
            if (stride.sqrMagnitude < .04f) return;
            var door = hit.collider.GetComponentInParent<FloorDoor>();
            if (!door || door.Broken || !door.IsLeaf(hit.collider)) return;
            if (door.Shove(this, hit.point, stride)) shovedAt = Time.time;
        }

        // One step of walking along `forward`, held back where the head meets a door leaf.
        internal void Stride(Vector3 forward, float speed, float dt)
        {
            var stride = forward * (speed * dt);
            if (HeadMeetsLeaf(stride)) stride = Vector3.zero;
            capsule.Move(stride + Vector3.down * (1.5f * dt));
        }

        // The head reaches the leaf before the body does: the enemy shoves the leaf with it, or breaks the door, and
        // waits for the leaf to give way instead of pushing its snout through. A leaf it is passing never stops it.
        bool HeadMeetsLeaf(Vector3 stride)
        {
            if (stride.sqrMagnitude < 1e-8f || !Head(out var centre, out float radius)) return false;
            var door = FloorDoor.Nearest(gameObject.scene, transform.position, ActorTuning.EnemyDoorReach);
            if (!door || door == passing || !door.HeadMeets(centre, stride, radius)) return false;
            if (door.Shove(this, centre + stride.normalized * radius, stride.normalized)) shovedAt = Time.time;
            return !door.Broken;
        }

        // Host: an enemy that has tried to walk on beside a door for EnemyDoorUnstuckTime without covering
        // EnemyDoorProgress shoves the leaf away and walks through it. It collides with the leaf again once it has
        // left the doorway, or after EnemyDoorPassTime when the leaf no longer cuts into it.
        internal void WatchDoors(float dt, bool trying)
        {
            var feet = transform.position;
            if (passing)
            {
                bool clear = !passing.Overlaps(feet, ActorTuning.EnemyRadius + .05f);
                if (clear && (Time.time - passingSince >= ActorTuning.EnemyDoorPassTime ||
                    !passing.Near(feet, ActorTuning.EnemyRadius + .3f))) ReleaseDoor();
            }
            else passing = null;
            var door = FloorDoor.Nearest(gameObject.scene, feet, ActorTuning.EnemyDoorReach);
            if (door != approachedDoor) TrackDoor(door, feet);
            if (!door || door == passing) return;
            float progress = doorApproach.sqrMagnitude > .1f ? Vector3.Dot(feet - doorStuckFrom, doorApproach) :
                FlatDistance(doorStuckFrom, feet);
            if (!trying || progress >= ActorTuning.EnemyDoorProgress)
            {
                doorStuck = 0f;
                doorStuckFrom = feet;
            }
            if (trying) doorStuck += dt;
            if (doorStuck < ActorTuning.EnemyDoorUnstuckTime) return;
            doorStuck = 0;
            doorStuckFrom = feet;
            ReleaseDoor();
            passing = door;
            doorwayDetour = -1;
            passingSince = Time.time;
            door.Pass(capsule, true);
            door.SwingAwayFrom(feet);
            pathRefresh = 0;
            ResetProgress();
        }

        void TrackDoor(FloorDoor door, Vector3 feet)
        {
            approachedDoor = door;
            doorApproach = travelDirection;
            doorStuckFrom = feet;
            doorStuck = 0f;
            doorwayDetour = -1;
        }

        void ReleaseDoor()
        {
            if (passing && capsule) passing.Pass(capsule, false);
            passing = null;
        }

        Vector3 Bypass(Vector3 direction)
        {
            if (!NavMesh.SamplePosition(transform.position, out var footing, .4f, NavMesh.AllAreas))
                return Vector3.zero;
            // In a doorway the enemy keeps to the way it chose, and picks another only while that one is blocked.
            int committed = doorwayDetour;
            for (int k = committed >= 0 ? -1 : 0; k < detours.Length; k++)
            {
                if (k == committed) continue;
                int i = k < 0 ? committed : k;
                var ray = Quaternion.AngleAxis(detours[i], Vector3.up) * direction;
                // Look ahead along the body instead of rejecting the floor the capsule rests on.
                var offset = Vector3.up * Mathf.Min(.55f, capsule.height * .5f);
                float radius = Mathf.Max(.04f, capsule.radius - .06f);
                int n = Physics.SphereCastNonAlloc(transform.position + offset, radius,
                    ray, hits, .65f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                bool blocked = false;
                for (int j = 0; j < n; j++)
                    if (hits[j].collider != capsule && hits[j].normal.y < .6f && !Gives(hits[j], ray) &&
                        !(mode == Chase && CrewMotion.IsActor(hits[j].collider, victim))) { blocked = true; break; }
                if (blocked || NavMesh.Raycast(footing.position, footing.position + ray * .35f, out _, NavMesh.AllAreas)) continue;
                if (approachedDoor && !passing) doorwayDetour = i;
                return ray;
            }
            return Vector3.zero;
        }

        // A door leaf ahead is no obstacle while a shove along the way would still turn it, and a broken leaf never is.
        bool Gives(RaycastHit hit, Vector3 ray)
        {
            if (!(hit.collider.GetComponentInParent<FloorDoor>() is FloorDoor door) || !door.IsLeaf(hit.collider)) return false;
            if (door.Broken || door == passing) return true;
            var point = hit.distance > 0f ? hit.point : hit.collider.ClosestPoint(transform.position + Vector3.up * .55f);
            return door.Yields(point, ray, transform.position);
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
            return difference.sqrMagnitude <= profile.range * profile.range &&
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
            if (!session || session.State.scene != gameObject.scene.name)
            {
                ResetFootsteps();
                return;
            }
            string displayed = mode;
            if (!skin || !skin.gameObject.activeSelf)
            {
                ResetFootsteps();
                return;
            }
            if (lastVisualMode != displayed)
            {
                if (displayed == Stunned) animator.ResetTrigger("Attack");
                // A quicker kind plays its walk and run faster, so that its feet keep up with the ground.
                var pace = ActorTuning.Enemy(Kind);
                animator.speed = displayed == Stunned ? 0f : displayed == Chase ? pace.pursuit / ActorTuning.PursuitSpeed
                    : displayed == Patrol ? pace.patrol / ActorTuning.PatrolSpeed : 1f;
                // The sting marks a fresh sighting: not a chase resumed after a bite, and not again within the cooldown.
                if (displayed == Chase && lastVisualMode != Attack && Time.time >= alertAfter)
                {
                    Soundscape.Alert(transform.position);
                    alertAfter = Time.time + ActorTuning.AlertSoundCooldown;
                }
                if (displayed == Search) animator.SetTrigger("LookAround");
                else
                {
                    animator.ResetTrigger("LookAround");
                    bool interrupt = displayed != Stunned && (lastVisualMode == Search ||
                        animator.GetCurrentAnimatorStateInfo(0).IsName("LookAround") ||
                        animator.GetNextAnimatorStateInfo(0).IsName("LookAround"));
                    if (interrupt)
                    {
                        var clip = displayed == Attack ? "Attack" : moveAnimation > 1.5f ? "Run" :
                            moveAnimation > 0f ? "Walk" : "Idle";
                        animator.Play("Base Layer." + clip, 0, 0f);
                    }
                    else if (displayed == Attack) animator.SetTrigger("Attack");
                }
                lastVisualMode = displayed;
            }
            float speed = displayed is Patrol or Chase or Investigate ? moveAnimation : 0f;
            animator.SetFloat("Speed", speed);
            Vector3 position = transform.position;
            float moved = FlatDistance(position, lastFootPosition);
            lastFootPosition = position;
            if (session.State.transitioning || speed <= 0f || moved > 2f)
            {
                footTravel = 0f;
                return;
            }
            footTravel += moved;
            if (footTravel >= ActorTuning.EnemyStride)
            {
                footTravel %= ActorTuning.EnemyStride;
                Soundscape.EnemyStep(position, foot++);
            }
        }

        void ResetFootsteps()
        {
            lastFootPosition = transform.position;
            footTravel = 0f;
        }

        void LateUpdate()
        {
            var session = Expedition.I;
            bool stunned = deployed && !Disguised && stunRemaining > 0f && session &&
                session.State.scene == gameObject.scene.name && !session.State.transitioning;
            if (!stunned)
            {
                if (stunSparks && stunSparks.gameObject.activeSelf) stunSparks.gameObject.SetActive(false);
                return;
            }
            if (!stunSparks)
            {
                stunSparks = GoldSparks.Create(transform, "Stun stars", true, out sparkMaterial);
                stunStars = new ParticleSystem.Particle[3];
            }
            if (!stunSparks.gameObject.activeSelf)
            {
                stunSparks.gameObject.SetActive(true);
                stunSparks.Play();
            }
            float phase = Time.time * 4.8f;
            float height = Mathf.Max(capsule.height, ActorTuning.EnemyEye * scale.y) + .24f;
            Color gold = GoldSparks.Gold;
            gold.a *= Mathf.Clamp01(stunRemaining / .23f);
            for (int i = 0; i < stunStars.Length; i++)
            {
                float angle = phase + i * (2f * Mathf.PI / stunStars.Length);
                stunStars[i] = new ParticleSystem.Particle
                {
                    position = new Vector3(.30f * Mathf.Cos(angle), height + .06f * Mathf.Sin(2f * angle),
                        .22f * Mathf.Sin(angle)),
                    startLifetime = 1f, remainingLifetime = 1f, startColor = gold,
                    startSize = .12f + .025f * Mathf.Sin(angle), rotation = i * 32f + phase * 18f
                };
            }
            stunSparks.SetParticles(stunStars, stunStars.Length);
        }
    }
}
