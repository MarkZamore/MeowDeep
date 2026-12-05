using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace MeowDeep
{
    // Host: where the floor's enemy patrols. The points lie on the routes the cats walk between the floor's goals
    // (chests, the puzzle pedestal, the key gate, the altar), away from the start and the way out and in open floor,
    // so that the enemy meets the cats where they play, roams from room to room and does not rub against the walls.
    // Rooms behind the shut key gate, a shut puzzle door or a pit are not walked: the enemy keeps to the floor it can
    // reach from where it appears. The plan depends only on the floor's navigation and fixtures, so a successor host
    // finds the same points.
    internal static class EnemyTerritory
    {
        internal const float StartClearance = 13f;   // Metres between any patrol point and the start or the lift.
        internal const float ExitClearance = 11f;    // Metres between any patrol point and the way out.
        internal const float Roominess = 1.1f;       // Metres from a point to the edge of the walkable area (walls +.5 m).
        internal const float Spacing = 6.5f;         // Metres between patrol points.
        internal const int MaxPoints = 9;
        const float SampleStep = 1.5f, Grid = 1.5f, GoalReach = 8f, ChestClearance = 2.2f;
        static readonly float[] rings = { 1f, 2f, 3f };

        static WorldMap planned;
        static Vector3[] points = Array.Empty<Vector3>();
        // Tests: notes on how the last plan came about.
        internal static System.Text.StringBuilder Trace;

        internal static Vector3[] For(WorldMap map)
        {
            if (!map) return Array.Empty<Vector3>();
            if (planned != map)
            {
                points = Plan(map);
                planned = map;
            }
            return points;
        }

        internal static bool Within(WorldMap map, Vector3 point, float leash)
        {
            var nodes = For(map);
            if (nodes.Length == 0) return true;
            foreach (var node in nodes)
                if (ActorTuning.Horizontal(node - point).sqrMagnitude <= leash * leash && Mathf.Abs(node.y - point.y) < 3f)
                    return true;
            return false;
        }

        static Vector3[] Plan(WorldMap map)
        {
            var authored = map.patrol ?? Array.Empty<Vector3>();
            if (map.floor is < 1 or > 5 || map.spawns == null || map.spawns.Length == 0 ||
                !NavMesh.SamplePosition(map.spawns[0], out var start, 2f, NavMesh.AllAreas)) return authored;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                float relax = attempt == 0 ? 1f : .7f;
                var plan = Plan(map, start.position, relax);
                if (plan.Length >= 3) return plan;
            }
            return authored;
        }

        static Vector3[] Plan(WorldMap map, Vector3 start, float relax)
        {
            var gateDoor = FloorDoor.Gate(map.gameObject.scene);
            var gate = gateDoor ? gateDoor.NavigationOpening : default;
            if (gateDoor) gate.Expand(new Vector3(.6f, 0f, .6f));
            var path = new NavMeshPath();
            // A route that leads through the shut gate does not count: the enemy cannot follow it.
            bool Open(Vector3 from, Vector3 to)
            {
                if (!NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
                    return false;
                if (!gateDoor) return true;
                var corners = path.corners;
                for (int c = 1; c < corners.Length; c++)
                {
                    var leg = corners[c] - corners[c - 1];
                    float length = leg.magnitude;
                    if (length < .001f) continue;
                    if (gate.Contains(corners[c]) || gate.IntersectRay(new Ray(corners[c - 1], leg / length), out float hit) &&
                        hit <= length) return false;
                }
                return true;
            }
            var avoid = new List<Vector3>(map.spawns) { start };
            var deck = map.LiftDeck;
            if (deck) avoid.Add(deck.bounds.center);
            bool Kept(Vector3 point)
            {
                if (Mathf.Abs(point.y - start.y) > 1.8f || map.InPit(point, true)) return false;
                foreach (var spot in avoid)
                    if (Flat(spot, point) < StartClearance * relax) return false;
                if (Flat(map.exit, point) < ExitClearance * relax) return false;
                foreach (var chest in map.chestSpots)
                    if (Flat(chest, point) < ChestClearance) return false;
                return true;
            }

            // The goals of the floor, then every route between them, the start and the way out.
            var goals = Goals(map, start);
            goals.RemoveAll(goal => !Open(start, goal));
            Trace?.AppendLine($"  plan x{relax}: start {start}, exit {map.exit}, {goals.Count} goals: {string.Join(" ", goals)}");
            var stops = new List<Vector3> { start };
            stops.AddRange(goals);
            if (NavMesh.SamplePosition(map.exit, out var exit, 2f, NavMesh.AllAreas) && Open(start, exit.position))
                stops.Add(exit.position);
            var seen = new HashSet<Vector2Int>();
            var samples = new List<Vector3>();
            for (int i = 0; i < stops.Count; i++)
                for (int j = i + 1; j < stops.Count; j++)
                {
                    if (!Open(stops[i], stops[j]))
                    {
                        Trace?.AppendLine($"    no route {stops[i]} -> {stops[j]} ({path.status})");
                        continue;
                    }
                    var corners = path.corners;
                    for (int c = 1; c < corners.Length; c++)
                    {
                        var a = corners[c - 1];
                        var b = corners[c];
                        int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(a, b) / SampleStep));
                        for (int s = 0; s < steps; s++)
                        {
                            var point = Vector3.Lerp(a, b, s / (float)steps);
                            var cell = new Vector2Int(Mathf.RoundToInt(point.x / Grid), Mathf.RoundToInt(point.z / Grid));
                            if (seen.Add(cell) && Kept(point)) samples.Add(point);
                        }
                    }
                }

            // Each route sample moves to the roomiest floor close by; narrow passages are only walked through.
            var spots = new List<Vector3>();
            foreach (var sample in samples)
            {
                if (!Roomiest(sample, Roominess * relax, out var spot) || !Kept(spot) || !Open(start, spot)) continue;
                bool duplicate = false;
                foreach (var other in spots)
                    if ((other - spot).sqrMagnitude < 1f) { duplicate = true; break; }
                if (!duplicate) spots.Add(spot);
            }
            Trace?.AppendLine($"    {samples.Count} route samples kept, {spots.Count} roomy spots");
            if (spots.Count == 0) return Array.Empty<Vector3>();

            // First a point beside each goal, then the farthest of the rest, so that the patrol reaches every room.
            var chosen = new List<Vector3>();
            float spacing = Spacing * relax;
            bool Spaced(Vector3 point)
            {
                foreach (var other in chosen)
                    if (Flat(other, point) < spacing) return false;
                return true;
            }
            foreach (var goal in goals)
            {
                int best = -1;
                float nearest = GoalReach * GoalReach;
                for (int i = 0; i < spots.Count; i++)
                {
                    float distance = ActorTuning.Horizontal(spots[i] - goal).sqrMagnitude;
                    if (distance < nearest && Mathf.Abs(spots[i].y - goal.y) < 1.2f && Spaced(spots[i]) && Visible(goal, spots[i]))
                    {
                        nearest = distance;
                        best = i;
                    }
                }
                if (best >= 0 && chosen.Count < MaxPoints) chosen.Add(spots[best]);
            }
            if (chosen.Count == 0) chosen.Add(spots[0]);
            while (chosen.Count < MaxPoints)
            {
                int best = -1;
                float farthest = spacing;
                for (int i = 0; i < spots.Count; i++)
                {
                    float distance = float.PositiveInfinity;
                    foreach (var other in chosen) distance = Mathf.Min(distance, Flat(other, spots[i]));
                    if (distance > farthest) { farthest = distance; best = i; }
                }
                if (best < 0) break;
                chosen.Add(spots[best]);
            }
            return chosen.ToArray();
        }

        static List<Vector3> Goals(WorldMap map, Vector3 start)
        {
            var goals = new List<Vector3>();
            void Add(Vector3 point)
            {
                if (!NavMesh.SamplePosition(point, out var hit, 2.5f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - start.y) > 1.8f)
                    return;
                foreach (var other in goals)
                    if ((other - hit.position).sqrMagnitude < 4f) return;
                goals.Add(hit.position);
            }
            foreach (var chest in map.chestSpots) Add(chest);
            foreach (var part in map.parts) Add(part);
            foreach (var socket in map.sockets) Add(socket);
            foreach (var station in map.GetComponentsInChildren<Station>(true))
                if (station.kind is StationKind.Gate or StationKind.Part or StationKind.Socket or StationKind.Vane)
                    Add(station.transform.position);
            return goals;
        }

        // The point near `sample` farthest from the edge of the walkable floor, preferring the closest one that is
        // roomy enough. A point that sees `sample` along the floor keeps the patrol on the same route.
        static bool Roomiest(Vector3 sample, float roominess, out Vector3 spot)
        {
            spot = sample;
            if (!NavMesh.SamplePosition(sample, out var here, .6f, NavMesh.AllAreas)) return false;
            sample = spot = here.position;
            float best = Clearance(sample);
            if (best >= roominess) return true;
            foreach (float radius in rings)
            {
                for (int i = 0; i < 12; i++)
                {
                    var probe = sample + Quaternion.Euler(0, i * 30f, 0) * Vector3.forward * radius;
                    if (!NavMesh.SamplePosition(probe, out var hit, .5f, NavMesh.AllAreas) ||
                        Mathf.Abs(hit.position.y - sample.y) > .5f || NavMesh.Raycast(sample, hit.position, out _, NavMesh.AllAreas))
                        continue;
                    float clearance = Clearance(hit.position);
                    if (clearance > best) { best = clearance; spot = hit.position; }
                }
                if (best >= roominess) return true;
            }
            return false;
        }

        internal static float Clearance(Vector3 point) =>
            NavMesh.FindClosestEdge(point, out var edge, NavMesh.AllAreas) ? edge.distance : 0f;

        static bool Visible(Vector3 from, Vector3 to) => !NavMesh.Raycast(from, to, out _, NavMesh.AllAreas) ||
            Vector3.Distance(from, to) < 4f;

        static float Flat(Vector3 a, Vector3 b) => ActorTuning.Horizontal(b - a).magnitude;
    }
}
