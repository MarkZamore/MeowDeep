
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace MeowDeep
{
    internal sealed class NavigationRoute
    {
        const float SurfaceStep = .14f;
        NavMeshPath path;
        readonly RaycastHit[] hits = new RaycastHit[32];
        readonly List<Vector3> docks = new List<Vector3>(3);
        WorldMap map;
        FloorDoor gate;
        PuzzleBridge bridge;
        Bounds closedGate;
        bool avoidGate;

        internal bool UsedBridge { get; private set; }
        internal Transform UsedPlank { get; private set; }

        internal bool Find(WorldMap world, WorldState state, CrewMember actor, FloorDoor door, PuzzleBridge crossing,
            List<TrailGoal> goals, out TrailGoal destination, out Vector3[] route)
        {
            map = world;
            gate = door;
            bridge = crossing;
            avoidGate = gate && !KeyRules.Unlocked(state);
            if (gate) closedGate = gate.NavigationOpening;
            destination = default;
            route = null;
            UsedBridge = false;
            UsedPlank = null;
            if (map.InPit(actor.position)) return false;
            Vector3 start = actor.position;
            bool onMesh = Sample(start, .85f, .60f, out var feet) &&
                ClearLine(start + Vector3.up * .42f, feet + Vector3.up * .42f, .08f) &&
                (map.floor is not (2 or 3) || Vector3.Distance(start, feet) < .24f ||
                    Supported(start, feet, bridge ? bridge.Deck : null));
            if (onMesh) start = feet;

            int priority = int.MaxValue;
            float shortest = float.PositiveInfinity;
            foreach (var goal in goals)
            {
                if (goal.priority > priority) continue;
                if (!FindApproach(start, onMesh, goal, out var candidate, out var length, out bool usedBridge,
                    out var usedPlank)) continue;
                if (goal.priority == priority && length >= shortest) continue;
                (route, destination, priority, shortest, UsedBridge, UsedPlank) =
                    (candidate, goal, goal.priority, length, usedBridge, usedPlank);
            }
            if (route != null) return true;

            // The moving bridge is excluded from the enemy bake. An island without a connected deck
            // still has a shore from which the cat can wait for the next crossing.
            if (bridge && goals.Count > 0)
            {
                var banks = new List<Vector3>();
                foreach (var plate in bridge.transform.parent.GetComponentsInChildren<PressurePlate>())
                {
                    Vector3 towardsPivot = ActorTuning.Horizontal(bridge.transform.position - plate.transform.position).normalized;
                    var shore = plate.transform.position + towardsPivot * .8f;
                    banks.Add(Sample(shore, .65f, .45f, out var end) ? end : shore);
                }
                foreach (var end in banks)
                {
                    if (map.floor == 2 && !banks.Exists(far => (far - end).sqrMagnitude > 1f && LeadsToGoal(far, goals))) continue;
                    Vector3[] candidate;
                    float length;
                    if (!onMesh || !OnMesh(start, end, out candidate, out length))
                    {
                        if (Vector3.Distance(start, end) > 2.6f || !Supported(start, end, bridge.Deck)) continue;
                        candidate = new[] { start, end };
                        length = Vector3.Distance(start, end);
                    }
                    if (length >= shortest) continue;
                    (route, shortest, destination) = (candidate, length, new TrailGoal(TrailTarget.BridgeBank, 0, end));
                }
            }
            if (route != null || !onMesh) return route != null;
            return TraversalApproach(start, goals, out destination, out route);
        }

        bool TraversalApproach(Vector3 start, List<TrailGoal> goals, out TrailGoal destination, out Vector3[] route)
        {
            destination = default;
            route = null;
            if (goals.Count == 0) return false;
            if (map.floor is 3 or 4)
            {
                string sill = map.floor == 3 ? "F03_floor_0342" : "F04_static_0052";
                Vector3 across = map.floor == 3 ? Vector3.left : Vector3.forward;
                var collider = System.Array.Find(map.GetComponentsInChildren<Collider>(), part => part.name == sill);
                if (collider)
                {
                    var middle = collider.bounds.center;
                    middle.y = map.spawns[0].y;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        // The two step crates on floor 3 start on the near side. The return route uses the pit plank.
                        if (map.floor == 3 && side > 0) continue;
                        if (!Sample(middle + across * (1.5f * side), .7f, .5f, out var lip) ||
                            !Sample(middle - across * (1.5f * side), .7f, .5f, out var landing) ||
                            !LeadsToGoal(landing, goals) || !OnMesh(start, lip, out route, out _)) continue;
                        destination = new TrailGoal(TrailTarget.Climb, map.floor, lip);
                        return true;
                    }
                }
            }
            var plank = FindPlank();
            if (plank && PlankLeadsToGoal(start, goals))
            {
                var box = plank.GetComponentInChildren<BoxCollider>();
                if (!box) return false;
                var goal = new TrailGoal(TrailTarget.Plank, plank.Id, box.bounds.center, fixture: plank.transform);
                if (FindApproach(start, true, goal, out route, out _, out _, out _))
                {
                    destination = goal;
                    return true;
                }
            }
            return false;
        }

        bool LeadsToGoal(Vector3 from, List<TrailGoal> goals)
        {
            foreach (var goal in goals)
                if (FindApproach(from, true, goal, out _, out _, out _, out _, crossings: false)) return true;
            return false;
        }

        bool PlankLeadsToGoal(Vector3 from, List<TrailGoal> goals)
        {
            foreach (var pit in map.pits)
            {
                var bounds = pit.bounds;
                bool spanX = bounds.size.x <= bounds.size.z;
                var span = spanX ? Vector3.right : Vector3.forward;
                var bank = spanX ? Vector3.forward : Vector3.right;
                float halfSpan = spanX ? bounds.extents.x : bounds.extents.z;
                float halfBank = spanX ? bounds.extents.z : bounds.extents.x;
                var middle = new Vector3(bounds.center.x, from.y, bounds.center.z);
                for (int section = -2; section <= 2; section++)
                {
                    var at = middle + bank * (halfBank * section * .4f);
                    var across = span * (halfSpan + .65f);
                    if (!Sample(at - across, .75f, .65f, out var first) || !Sample(at + across, .75f, .65f, out var second)) continue;
                    if (OnMesh(from, first, out _, out _) && LeadsToGoal(second, goals) ||
                        OnMesh(from, second, out _, out _) && LeadsToGoal(first, goals)) return true;
                }
            }
            return false;
        }

        PhysicsProp FindPlank()
        {
            foreach (var prop in PhysicsProp.Live)
                if (prop && prop.Beam && prop.gameObject.scene == map.gameObject.scene) return prop;
            return null;
        }

        bool AcrossPlank(Vector3 start, bool onMesh, Vector3 end, out Vector3[] route, out float length, out Transform plank)
        {
            route = null;
            length = float.PositiveInfinity;
            plank = null;
            var beam = FindPlank();
            if (!beam) return false;
            var box = beam.GetComponentInChildren<BoxCollider>();
            if (!box || Mathf.Abs(Vector3.Dot(box.transform.up, Vector3.up)) < .95f) return false;
            var center = box.transform.TransformPoint(box.center + Vector3.up * (box.size.y * .5f));
            bool longZ = box.size.z >= box.size.x;
            var tip = box.transform.TransformVector((longZ ? Vector3.forward * box.size.z : Vector3.right * box.size.x) * .5f);
            if (!map.InPit(center, true)) return false;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 offset = (tip + tip.normalized * .25f) * side;
                Vector3 firstTip = center + tip * (.90f * side);
                Vector3 lastTip = center - tip * (.90f * side);
                if (!Sample(center + offset, .88f, .45f, out var from) ||
                    !Sample(center - offset, .88f, .45f, out var to) ||
                    !Supported(from, firstTip, beam.transform) || !Supported(firstTip, lastTip, beam.transform) ||
                    !Supported(lastTip, to, beam.transform) ||
                    !OnMesh(to, end, out var second, out _)) continue;
                if (onMesh && OnMesh(start, from, out var first, out _))
                {
                    var along = new List<Vector3>(first) { firstTip, lastTip };
                    Join(along, second, ref route, ref length);
                }
                else if ((start - center).sqrMagnitude < tip.sqrMagnitude && Supported(start, lastTip, beam.transform))
                    Join(new[] { start, lastTip }, second, ref route, ref length);
                else continue;
                plank = beam.transform;
            }
            return route != null;
        }

        bool FindApproach(Vector3 start, bool onMesh, TrailGoal goal, out Vector3[] route,
            out float length, out bool usedBridge, out Transform usedPlank, bool crossings = true)
        {
            route = null;
            length = float.PositiveInfinity;
            usedBridge = false;
            usedPlank = null;
            float standHeight = goal.point.y - (goal.target == TrailTarget.Gate ? gate.NavigationOpening.extents.y - .08f : goal.lift);
            Vector3 ground = new Vector3(goal.point.x, standHeight, goal.point.z);
            int count = goal.target is TrailTarget.Exit or TrailTarget.BarracksDoor ? 1 : goal.target == TrailTarget.Puzzle ? 25 : 17;
            for (int i = goal.target == TrailTarget.Chest ? -1 : 0; i < count; i++)
            {
                float radius = i == 0 ? 0 : i <= 8 ? 1.1f : i <= 16 ? 1.75f : 2.6f;
                Vector3 radial = i < 0 && goal.fixture ? -goal.fixture.forward * 1.36f :
                    Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * radius;
                if (!Sample(ground + radial, i == 0 ? 1.45f : .95f, 1.2f, out var end) || !ApproachVisible(goal, end)) continue;
                if (onMesh && OnMesh(start, end, out var candidate, out var distance))
                {
                    if (distance < length) (route, length, usedBridge, usedPlank) = (candidate, distance, false, null);
                }
                else if (crossings && AcrossBridge(start, onMesh, end, out candidate, out distance) && distance < length)
                    (route, length, usedBridge, usedPlank) = (candidate, distance, true, null);
                else if (crossings && goal.target != TrailTarget.Plank &&
                    AcrossPlank(start, onMesh, end, out candidate, out distance, out var plank) && distance < length)
                    (route, length, usedBridge, usedPlank) = (candidate, distance, false, plank);
            }
            return route != null;
        }

        bool ApproachVisible(TrailGoal goal, Vector3 feet)
        {
            if (goal.target == TrailTarget.BarracksDoor)
                return FloorDoor.BarracksDoor(map.gameObject.scene) is { } door && BarracksFinale.Near(door, feet);
            if (goal.target == TrailTarget.Exit) return (feet - goal.point).sqrMagnitude < 1.1f * 1.1f;
            if (map.InPit(feet)) return false;
            if (goal.target == TrailTarget.Gate && closedGate.Contains(feet + Vector3.up * .4f)) return false;
            float tolerance = goal.target == TrailTarget.Gate ? gate.NavigationOpening.extents.magnitude * .6f : .46f;
            Vector3 look = goal.target == TrailTarget.Gate ? gate.NavigationOpening.ClosestPoint(feet + Vector3.up * 1.05f) : goal.point;
            if (goal.fixture && goal.target is TrailTarget.Chest or TrailTarget.HandIn)
            {
                if (!goal.fixture.TryGetComponent<Station>(out var station)) return false;
                if (goal.target == TrailTarget.HandIn && map.floor == 5 && station.GetComponentInChildren<Collider>() is { } receiver)
                    look = receiver.bounds.center;
                var actor = new CrewMember { position = feet, height = ActorTuning.StandingHeight,
                    held = goal.target == TrailTarget.HandIn ? goal.index : 0 };
                return CrewMotion.Aim(actor, (look - CrewMotion.Eyes(actor)).normalized) == station;
            }
            var eye = feet + Vector3.up * 1.05f;
            float reach = goal.target == TrailTarget.Puzzle ? 3.5f : 2.15f;
            return (look - eye).sqrMagnitude <= reach * reach && ClearLine(eye, look, tolerance, goal.fixture);
        }

        bool ClearLine(Vector3 start, Vector3 end, float tolerance, Transform target = null)
        {
            Vector3 delta = end - start;
            float distance = delta.magnitude - tolerance;
            if (distance <= .001f) return true;
            int count = Physics.RaycastNonAlloc(start, delta.normalized, hits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var collider = hits[i].collider;
                if (target && collider.transform.IsChildOf(target) ||
                    collider is CharacterController || collider.GetComponentInParent<ActorView>() ||
                    collider.GetComponentInParent<PhysicsProp>()) continue;
                var door = collider.GetComponentInParent<FloorDoor>();
                if (door && (!door.gate || !avoidGate)) continue;
                return false;
            }
            return true;
        }

        bool Sample(Vector3 point, float radius, float height, out Vector3 result)
        {
            bool found = NavMesh.SamplePosition(point, out var hit, radius, NavMesh.AllAreas) &&
                Mathf.Abs(hit.position.y - point.y) <= height;
            result = hit.position;
            return found && !map.InPit(result);
        }

        bool OnMesh(Vector3 start, Vector3 end, out Vector3[] corners, out float length)
        {
            corners = null;
            length = 0f;
            path ??= new NavMeshPath();
            if (!NavMesh.CalculatePath(start, end, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
                return false;
            var points = path.corners;
            Vector3 previous = start;
            foreach (var point in points)
            {
                if (CrossesGate(previous, point)) return false;
                length += Vector3.Distance(previous, point);
                previous = point;
            }
            if (CrossesGate(previous, end)) return false;
            if (points.Length < 2) corners = new[] { start, end };
            else corners = points;
            return true;
        }

        bool CrossesGate(Vector3 start, Vector3 end)
        {
            if (!avoidGate) return false;
            start += Vector3.up * .40f;
            end += Vector3.up * .40f;
            Vector3 delta = end - start;
            return delta.sqrMagnitude > .001f && closedGate.IntersectRay(new Ray(start, delta.normalized),
                out float enter) && enter < delta.magnitude;
        }

        bool AcrossBridge(Vector3 start, bool onMesh, Vector3 end, out Vector3[] corners, out float length)
        {
            corners = null;
            length = float.PositiveInfinity;
            if (!bridge || !bridge.Deck || bridge.Progress != (bridge.Active ? 1f : 0f)) return false;
            var deck = bridge.Deck;
            Vector3 pivot = deck.position;
            docks.Clear();
            // Three banks can touch the deck: its tip and the two banks beside the turntable.
            foreach (var direction in new[] { deck.forward, deck.right, -deck.right, -deck.forward })
            {
                for (float offset = 1.25f; offset <= 4.35f; offset += .20f)
                {
                    if (!Sample(pivot + direction * offset, .36f, .29f, out var dock) ||
                        !Supported(pivot, dock, deck)) continue;
                    if (!docks.Exists(existing => (existing - dock).sqrMagnitude < 1f)) docks.Add(dock);
                    break;
                }
            }
            foreach (var last in docks)
            {
                if (!OnMesh(last, end, out var leaving, out _)) continue;
                if ((start - pivot).sqrMagnitude < 6.25f * 6.25f && Supported(start, pivot, deck))
                    Join(new[] { start, pivot }, leaving, ref corners, ref length);
                if (!onMesh) continue;
                foreach (var first in docks)
                {
                    if (first == last || !OnMesh(start, first, out var arriving, out _)) continue;
                    var through = new List<Vector3>(arriving) { pivot };
                    Join(through, leaving, ref corners, ref length);
                }
            }
            return corners != null;
        }

        static void Join(IEnumerable<Vector3> first, Vector3[] second, ref Vector3[] route, ref float length)
        {
            var result = new List<Vector3>(first);
            foreach (var point in second)
            {
                int previous = result.FindLastIndex(corner => (corner - point).sqrMagnitude < .0016f);
                if (previous < 0) result.Add(point);
                else if (previous + 1 < result.Count) result.RemoveRange(previous + 1, result.Count - previous - 1);
            }
            float measured = 0f;
            for (int i = 1; i < result.Count; i++) measured += Vector3.Distance(result[i - 1], result[i]);
            if (result.Count < 2 || measured >= length) return;
            route = result.ToArray();
            length = measured;
        }

        bool Supported(Vector3 start, Vector3 end, Transform deck)
        {
            Vector3 waist = Vector3.up * .45f;
            if (!ClearLine(start + waist, end + waist, .08f)) return false;
            int count = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(start, end) / SurfaceStep));
            int unsupported = 0;
            for (int i = 0; i <= count; ++i)
            {
                Vector3 at = Vector3.Lerp(start, end, i / (float)count);
                // The baked NavMesh is inset from the edges of the banks. Use the actual top
                // surface here so the inset does not look like a gap between touching colliders.
                int hitsAtPoint = Physics.RaycastNonAlloc(at + Vector3.up * .23f, Vector3.down, hits, .47f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                bool solid = false;
                for (int hitIndex = 0; hitIndex < hitsAtPoint; ++hitIndex)
                {
                    var hit = hits[hitIndex];
                    if (hit.normal.y < .65f || map.InPit(hit.point + Vector3.up * .02f) ||
                        hit.collider is CharacterController ||
                        (hit.rigidbody && (!deck || !hit.transform.IsChildOf(deck)))) continue;
                    solid = true;
                    break;
                }
                unsupported = solid ? 0 : unsupported + 1;
                if (unsupported >= 2) return false;
            }
            return true;
        }
    }
}
