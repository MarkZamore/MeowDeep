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
                hitbox.radius = .15f / Mathf.Max(scale.x, scale.z);
                hitbox.height = .40f / scale.y;
                hitbox.center = Vector3.up * (.17f / scale.y);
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
            for (int i = 0; i < Count; i++)
            {
                var scout = scouts[i];
                var point = king.position;
                for (int offset = 0; offset < 6; offset++)
                {
                    var direction = Quaternion.Euler(0f, 90f + i * 90f + offset * 60f, 0f) * king.forward;
                    if (!NavMesh.SamplePosition(king.position + direction * 1.25f, out var spot, .65f, NavMesh.AllAreas) ||
                        NavMesh.Raycast(king.position, spot.position, out _, NavMesh.AllAreas)) continue;
                    if (Array.Exists(scouts, other => other != scout && (other.position - spot.position).sqrMagnitude < .3f)) continue;
                    point = spot.position;
                    break;
                }
                scout.state.patrol = i * patrol.Length / Count - 1;
                scout.state.contact = null;
                scout.state.stunned = 0f;
                ResumePatrol(scout);
                scout.heading = king.rotation;
                scout.state.gaitPhase = 0f;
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
                // The king turns independently. Restore the rat's world pose before testing the path.
                scout.body.SetPositionAndRotation(scout.position, scout.heading);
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
                if (dt <= 0f) continue;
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
                    Physics.Linecast(scout.position + Vector3.up * .18f, actor.position + Vector3.up * .18f,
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
            var start = scout.position + Vector3.up * .18f;
            var end = king.position + Vector3.up * .18f;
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
            var next = Vector3.MoveTowards(origin, scout.corners[scout.corner], speed * dt);
            if (NavMesh.SamplePosition(next, out var surface, .18f, NavMesh.AllAreas))
                next = NavMesh.Raycast(origin, surface.position, out var edge, NavMesh.AllAreas) ? edge.position : surface.position;
            var step = next - origin;
            if (step.sqrMagnitude > .000001f &&
                Physics.SphereCast(origin + Vector3.up * .17f, .11f, step.normalized, out var hit,
                    step.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                next = origin + step.normalized * Mathf.Max(0f, hit.distance - .01f);
            Move(scout, next, (next - origin).sqrMagnitude > .000001f ? speed == ReturnSpeed ? 2f : 1f : 0f);
        }

        static void Move(Scout scout, Vector3 point, float animationSpeed)
        {
            var direction = ActorTuning.Horizontal(point - scout.position);
            if (animationSpeed > 0f)
            {
                scout.state.gaitPhase = EnemyGait.Scout.Advance(scout.state.gaitPhase, direction.magnitude, animationSpeed > 1.5f);
                if (direction.sqrMagnitude > .000001f) scout.heading = Quaternion.LookRotation(direction);
            }
            scout.position = point;
            scout.body.SetPositionAndRotation(point, scout.heading);
            scout.animator.SetFloat(EnemyGait.Phase, scout.state.gaitPhase);
            scout.animator.SetFloat("Speed", animationSpeed);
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
                state.speed = scouts[i].animator.GetFloat("Speed");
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
                scout.state.gaitPhase = state?.gaitPhase ?? 0f;
                scout.position = saved.ratPositions[i];
                Move(scout, scout.position, state?.speed ?? 0f);
            }
        }

        // Keep the hitboxes parented to the king for club hits, but the scouts walk in world space.
        public void RestoreWorldPoses()
        {
            foreach (var scout in scouts) scout.body.SetPositionAndRotation(scout.position, scout.heading);
        }

        public void SetVisible(bool visible)
        {
            foreach (var scout in scouts) scout.body.gameObject.SetActive(visible);
        }
    }
}
