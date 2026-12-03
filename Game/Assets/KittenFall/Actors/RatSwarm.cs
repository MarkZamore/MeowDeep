using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace MeowDeep
{
    internal sealed class RatSwarm
    {
        public const int Count = 3;
        const float Speed = 3.8f;
        const float ContactRadius = ActorTuning.CapsuleRadius + .14f;
        static readonly Vector3[] formation =
        {
            new Vector3(-.55f, 0, -.86f), new Vector3(.57f, 0, -1.12f), new Vector3(-.12f, 0, -1.6f)
        };
        readonly Animator[] animators = new Animator[Count];
        readonly Transform king;
        readonly Transform[] rats = new Transform[Count];
        readonly Vector3[] positions = new Vector3[Count];
        readonly Quaternion[] headings = new Quaternion[Count];
        readonly NavMeshPath[] paths = new NavMeshPath[Count];
        readonly Vector3[][] corners = new Vector3[Count][];
        readonly int[] cursor = new int[Count];
        readonly float[] refresh = new float[Count];
        readonly HashSet<string> previousContacts = new HashSet<string>();
        readonly HashSet<string> contacts = new HashSet<string>();
        readonly int coverMask = Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Crew");

        public RatSwarm(Transform king)
        {
            this.king = king;
            for (int i = 0; i < Count; ++i)
            {
                animators[i] = EnemyAppearance.CreateFollower(king);
                rats[i] = animators[i].transform;
                rats[i].name = "Крыса " + (i + 1);
                headings[i] = king.rotation;
                positions[i] = king.position;
                corners[i] = Array.Empty<Vector3>();
                paths[i] = new NavMeshPath();
            }
        }

        Vector3 FollowPoint(Vector3 origin, int i)
        {
            var target = origin + king.rotation * formation[i];
            if (!NavMesh.SamplePosition(target, out var sample, .65f, NavMesh.AllAreas)) return origin;
            return NavMesh.Raycast(origin, sample.position, out var edge, NavMesh.AllAreas) ? edge.position : sample.position;
        }

        public void Place()
        {
            previousContacts.Clear();
            bool onMesh = NavMesh.SamplePosition(king.position, out var ground, .9f, NavMesh.AllAreas);
            for (int i = 0; i < Count; ++i)
            {
                positions[i] = onMesh ? FollowPoint(ground.position, i) : king.position;
                headings[i] = king.rotation;
                rats[i].SetPositionAndRotation(positions[i], headings[i]);
                refresh[i] = 0;
            }
        }

        void Follow(int i, Vector3 target, float dt)
        {
            var start = positions[i];
            var next = target;
            if (NavMesh.Raycast(start, target, out _, NavMesh.AllAreas))
            {
                refresh[i] -= dt;
                if (refresh[i] <= 0)
                {
                    refresh[i] = .35f;
                    cursor[i] = 0;
                    corners[i] = NavMesh.CalculatePath(start, target, NavMesh.AllAreas, paths[i]) &&
                        paths[i].status == NavMeshPathStatus.PathComplete ? paths[i].corners : Array.Empty<Vector3>();
                }
                while (cursor[i] < corners[i].Length &&
                    ActorTuning.Horizontal(corners[i][cursor[i]] - start).sqrMagnitude < .000004f)
                    ++cursor[i];
                if (cursor[i] >= corners[i].Length) return;
                next = corners[i][cursor[i]];
            }
            else refresh[i] = 0;

            var step = Vector3.MoveTowards(start, next, Speed * dt);
            if (NavMesh.SamplePosition(step, out var surface, .25f, NavMesh.AllAreas))
                MoveVisual(i, NavMesh.Raycast(start, surface.position, out var edge, NavMesh.AllAreas)
                    ? edge.position : surface.position);
        }

        void MoveVisual(int i, Vector3 point)
        {
            var direction = ActorTuning.Horizontal(point - positions[i]);
            if (direction.sqrMagnitude > .000001f) headings[i] = Quaternion.LookRotation(direction);
            animators[i].SetFloat("Speed", direction.sqrMagnitude > .000001f ? 2f : 0f);
            positions[i] = point;
            rats[i].SetPositionAndRotation(point, headings[i]);
        }

        public string Tick(CrewMember[] crew, float dt)
        {
            bool onMesh = NavMesh.SamplePosition(king.position, out var ground, .9f, NavMesh.AllAreas);
            for (int i = 0; i < Count; ++i)
            {
                // The owner can move or turn this frame. Restore the rat's independent world pose first.
                rats[i].SetPositionAndRotation(positions[i], headings[i]);
                if (onMesh) Follow(i, FollowPoint(ground.position, i), dt);
            }
            return UpdateContacts(crew);
        }

        public void PrimeContacts(CrewMember[] crew) => UpdateContacts(crew);

        string UpdateContacts(CrewMember[] crew)
        {
            contacts.Clear();
            string newcomer = null;
            foreach (var position in positions)
            {
                var back = position + Vector3.up * .1f;
                foreach (var actor in crew)
                {
                    if (actor.hp <= 0 || contacts.Contains(actor.id)) continue;
                    var feet = actor.position;
                    if (Mathf.Abs(feet.y - position.y) > .24f ||
                        ActorTuning.Horizontal(feet - position).sqrMagnitude > ContactRadius * ContactRadius ||
                        Physics.Linecast(back, feet + Vector3.up * .1f, coverMask, QueryTriggerInteraction.Ignore)) continue;
                    contacts.Add(actor.id);
                    if (newcomer == null && !previousContacts.Contains(actor.id)) newcomer = actor.id;
                }
            }
            previousContacts.Clear();
            previousContacts.UnionWith(contacts);
            return newcomer;
        }

        public void CopyPositionsTo(Vector3[] target) => Array.Copy(positions, target, Count);

        public void SetPositions(Vector3[] points)
        {
            if (points == null || points.Length != Count) return;
            for (int i = 0; i < Count; ++i) MoveVisual(i, points[i]);
        }

        public void SetVisible(bool visible)
        {
            foreach (var rat in rats) rat.gameObject.SetActive(visible);
        }
    }
}
