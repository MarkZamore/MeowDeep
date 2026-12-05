using System;
using UnityEngine;
using UnityEngine.AI;

namespace MeowDeep
{
    internal sealed class RatSwarm
    {
        public const int Count = 3;
        const float RoamSpeed = 2f, ReturnSpeed = 3.8f, SightingRadius = 1.35f, ReportDistance = .95f;
        const float Retry = .35f, GiveUpAfter = 4f;
        const float Radius = .31f, Height = 1.08f, Eye = .55f;
        const float StepClearance = .20f, SurfaceTolerance = .03f;
        static readonly int Speed = Animator.StringToHash("Speed");
        static readonly Vector3 ProbeBottom = Vector3.up * (Radius + StepClearance);
        static readonly Vector3 ProbeTop = Vector3.up * (Height - Radius);
        static readonly int Crew = LayerMask.GetMask("Crew");
        static readonly int Cover = Physics.DefaultRaycastLayers & ~Crew;

        sealed class Scout
        {
            public Transform body;
            public Animator animator;
            public Collider hitbox;
            public Vector3 position, target;
            public Quaternion heading;
            public readonly RatScoutState state = new();
            public readonly NavMeshPath path = new();
            public Vector3[] corners = Array.Empty<Vector3>();
            public float refresh, blocked;
            public int corner;
        }

        readonly Transform king;
        readonly Vector3[] patrol;
        readonly Scout[] scouts = new Scout[Count];

        public RatSwarm(Transform king, Vector3[] patrol)
        {
            this.king = king;
            this.patrol = patrol;
            for (int i = 0; i < Count; i++)
            {
                var animator = EnemyAppearance.CreateFollower(king);
                var body = animator.transform;
                body.name = "Крыса " + (i + 1);
                var hitbox = body.gameObject.AddComponent<CapsuleCollider>();
                var scale = body.lossyScale;
                hitbox.radius = Radius / Mathf.Max(scale.x, scale.z);
                hitbox.height = Height / scale.y;
                hitbox.center = Vector3.up * (.5f * hitbox.height);
                hitbox.isTrigger = true;
                // Keep the club hitbox in sight queries and give only player movement a solid body.
                var collision = new GameObject("Scout body") { layer = LayerMask.NameToLayer("Ignore Raycast") };
                collision.transform.SetParent(body, false);
                var solid = collision.AddComponent<CapsuleCollider>();
                solid.radius = hitbox.radius;
                solid.height = hitbox.height;
                solid.center = hitbox.center;
                solid.excludeLayers = ~Crew;
                scouts[i] = new Scout { body = body, animator = animator, hitbox = hitbox };
            }
        }

        public void Place()
        {
            if (!NavMesh.SamplePosition(king.position, out var ground, .5f, NavMesh.AllAreas))
                ground.position = king.position;
            for (int i = 0; i < Count; i++)
            {
                var scout = scouts[i];
                var point = ground.position;
                for (int offset = 0; offset < 12; offset++)
                {
                    var direction = Quaternion.Euler(0f, 90f + i * 90f + offset * 60f, 0f) * king.forward;
                    float distance = offset < 6 ? 1.25f : 1.85f;
                    if (!NavMesh.SamplePosition(ground.position + direction * distance, out var spot, .45f, NavMesh.AllAreas) ||
                        NavMesh.Raycast(ground.position, spot.position, out _, NavMesh.AllAreas) ||
                        (spot.position - ground.position).sqrMagnitude < 1f ||
                        Physics.CheckCapsule(spot.position + ProbeBottom, spot.position + ProbeTop, Radius, Cover,
                            QueryTriggerInteraction.Ignore)) continue;
                    bool occupied = false;
                    for (int placed = 0; placed < i; placed++)
                        occupied |= (scouts[placed].position - spot.position).sqrMagnitude < 4f * Radius * Radius;
                    if (occupied) continue;
                    point = spot.position;
                    break;
                }
                scout.state.patrol = i * patrol.Length / Count - 1;
                scout.state.contact = null;
                scout.state.stunned = 0f;
                ResumePatrol(scout);
                scout.heading = king.rotation;
                Move(scout, point, 0f);
            }
        }

        static void ResumePatrol(Scout scout)
        {
            scout.state.witness = null;
            scout.refresh = scout.blocked = 0f;
            scout.corners = Array.Empty<Vector3>();
        }

        public bool TryStun(Collider hit)
        {
            var scout = Array.Find(scouts, candidate => candidate.hitbox == hit);
            if (scout == null || scout.state.stunned > 0f) return false;
            ResumePatrol(scout);
            scout.state.stunned = ActorTuning.ClubStun;
            Move(scout, scout.position, 0f);
            return true;
        }

        public string Tick(CrewMember[] crew, float dt, out Vector3 sighting)
        {
            string reported = null;
            sighting = default;
            foreach (var scout in scouts)
            {
                var state = scout.state;
                if (state.stunned > 0f)
                {
                    state.stunned = Mathf.Max(0f, state.stunned - dt);
                    state.contact = Nearby(scout, crew)?.id;
                    Move(scout, scout.position, 0f);
                    continue;
                }
                if (string.IsNullOrEmpty(state.witness))
                {
                    var cat = Nearby(scout, crew);
                    if (cat != null && cat.id != state.contact)
                    {
                        state.witness = cat.id;
                        state.sighting = cat.position;
                        scout.corners = Array.Empty<Vector3>();
                        scout.refresh = scout.blocked = 0f;
                    }
                    state.contact = cat?.id;
                }
                if (dt <= 0f)
                {
                    scout.body.SetPositionAndRotation(scout.position, scout.heading);
                    continue;
                }
                bool returning = !string.IsNullOrEmpty(state.witness);
                if (returning && CanReport(scout))
                {
                    reported = state.witness;
                    sighting = state.sighting;
                    state.contact = Nearby(scout, crew)?.id;
                    ResumePatrol(scout);
                    returning = false;
                }
                scout.refresh -= dt;
                if (scout.refresh <= 0f && (scout.corners.Length == 0 || returning))
                {
                    scout.refresh = Retry;
                    if (returning) Route(scout, king.position);
                    else PickPatrol(scout);
                }
                Vector3 before = scout.position;
                Follow(scout, returning ? ReturnSpeed : RoamSpeed, dt);
                if ((scout.position - before).sqrMagnitude > .000001f) scout.blocked = 0f;
                else scout.blocked += dt;
                if (scout.blocked >= GiveUpAfter)
                {
                    state.contact = Nearby(scout, crew)?.id;
                    ResumePatrol(scout);
                }
            }
            return reported;
        }

        static CrewMember Nearby(Scout scout, CrewMember[] crew)
        {
            CrewMember selected = null;
            float nearest = SightingRadius * SightingRadius;
            foreach (var actor in crew)
            {
                Vector3 offset = actor.position - scout.position;
                float distance = ActorTuning.Horizontal(offset).sqrMagnitude;
                if (actor.hp <= 0 || Mathf.Abs(offset.y) > .4f || distance >= nearest ||
                    Physics.Linecast(scout.position + Vector3.up * Eye, actor.position + Vector3.up * Eye,
                        Cover, QueryTriggerInteraction.Ignore)) continue;
                nearest = distance;
                selected = actor;
            }
            return selected;
        }

        bool CanReport(Scout scout)
        {
            var offset = king.position - scout.position;
            if (Mathf.Abs(offset.y) > .45f || offset.sqrMagnitude > ReportDistance * ReportDistance) return false;
            var start = scout.position + Vector3.up * Eye;
            var end = king.position + Vector3.up * Eye;
            return !Physics.Linecast(start, end, out var hit, Cover, QueryTriggerInteraction.Ignore) ||
                hit.collider.transform == king;
        }

        void PickPatrol(Scout scout)
        {
            for (int i = 0; i < patrol.Length; i++)
            {
                int next = (scout.state.patrol + 1) % patrol.Length;
                scout.state.patrol = next;
                var point = patrol[next];
                if ((point - scout.position).sqrMagnitude < 1f || Array.Exists(scouts, other => other != scout &&
                    other.corners.Length > 0 && (other.target - point).sqrMagnitude < .8f)) continue;
                if (Route(scout, point)) return;
            }
        }

        static bool Route(Scout scout, Vector3 goal)
        {
            scout.corners = Array.Empty<Vector3>();
            scout.corner = 0;
            if (!NavMesh.SamplePosition(scout.position, out var from, .5f, NavMesh.AllAreas) ||
                !NavMesh.SamplePosition(goal, out var to, .85f, NavMesh.AllAreas) ||
                !NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, scout.path) ||
                scout.path.status != NavMeshPathStatus.PathComplete) return false;
            scout.target = to.position;
            scout.corners = scout.path.corners;
            return true;
        }

        static void Follow(Scout scout, float speed, float dt)
        {
            while (scout.corner < scout.corners.Length &&
                (scout.corners[scout.corner] - scout.position).sqrMagnitude < .0009f)
                scout.corner++;
            if (scout.corner >= scout.corners.Length)
            {
                scout.corners = Array.Empty<Vector3>();
                Move(scout, scout.position, 0f);
                return;
            }
            var origin = scout.position;
            float stride = speed * dt;
            var next = Vector3.MoveTowards(origin, scout.corners[scout.corner], stride);
            // A path corner can sit on a polygon seam. Follow the computed corridor and use
            // the surface only for footing, since a new ray from the seam can hit its own edge.
            if (!NavMesh.SamplePosition(next, out var surface, .22f, NavMesh.AllAreas) ||
                ActorTuning.Horizontal(surface.position - next).sqrMagnitude > SurfaceTolerance * SurfaceTolerance)
            {
                Move(scout, origin, 0f);
                return;
            }
            next = Vector3.MoveTowards(origin, surface.position, stride);
            var step = next - origin;
            if (step.sqrMagnitude > .000001f &&
                Physics.CapsuleCast(origin + ProbeBottom, origin + ProbeTop, Radius, step.normalized, out var hit,
                    step.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                var door = ReachArms.DoorLeaf(hit.collider);
                if (door) door.PushByRat(hit.point, step, origin);
                next = origin + step.normalized * Mathf.Max(0f, hit.distance - .01f);
            }
            Move(scout, next, (next - origin).sqrMagnitude > .000001f ? speed == ReturnSpeed ? 2f : 1f : 0f);
        }

        static void Move(Scout scout, Vector3 point, float animationSpeed)
        {
            var direction = ActorTuning.Horizontal(point - scout.position);
            if (direction.sqrMagnitude > .000001f && animationSpeed > 0f) scout.heading = Quaternion.LookRotation(direction);
            scout.position = point;
            scout.body.SetPositionAndRotation(point, scout.heading);
            scout.animator.SetFloat(Speed, animationSpeed);
        }

        public void Capture(WatcherState saved)
        {
            if (saved.ratPositions?.Length != Count) saved.ratPositions = new Vector3[Count];
            if (saved.ratScouts?.Length != Count) saved.ratScouts = new RatScoutState[Count];
            for (int i = 0; i < Count; i++)
            {
                saved.ratPositions[i] = scouts[i].position;
                var source = scouts[i].state;
                var state = saved.ratScouts[i] ??= new RatScoutState();
                state.CopyFrom(source);
                state.yaw = scouts[i].heading.eulerAngles.y;
                state.speed = scouts[i].animator.GetFloat(Speed);
            }
        }

        public void Apply(WatcherState saved, bool host)
        {
            if (saved.ratPositions?.Length != Count) return;
            for (int i = 0; i < Count; i++)
            {
                var scout = scouts[i];
                var state = saved.ratScouts?.Length == Count ? saved.ratScouts[i] : null;
                if (state != null) scout.heading = Quaternion.Euler(0f, state.yaw, 0f);
                if (host)
                {
                    ResumePatrol(scout);
                    if (state != null) scout.state.CopyFrom(state);
                }
                scout.position = saved.ratPositions[i];
                Move(scout, scout.position, state?.speed ?? 0f);
            }
        }

        public void SetVisible(bool visible)
        {
            foreach (var scout in scouts) scout.body.gameObject.SetActive(visible);
        }
    }
}
