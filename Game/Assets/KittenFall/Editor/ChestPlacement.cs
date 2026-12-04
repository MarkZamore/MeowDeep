using System;
using System.Collections.Generic;
using System.Linq;
using Meowdeep.LevelAssets;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace MeowDeep.EditorTools
{
    internal static class ChestPlacement
    {
        internal const string Prefab = JamAssets.Fixtures + "/Resources/ExpeditionChest.prefab";
        const int Scenery = Physics.DefaultRaycastLayers;
        static readonly float[] LidSweep = { 0f, 20f, 40f, 60f, 80f, 100f };

        internal static Vector3[] RemoveArtistChests(IEnumerable<LocationAnchor> anchors)
        {
            var positions = new List<Vector3>();
            foreach (var anchor in anchors.Where(a => a.role == "chest"))
            {
                var body = anchor.GetComponentInChildren<Renderer>(true);
                positions.Add(body ? body.bounds.center : anchor.transform.position);
                anchor.gameObject.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(anchor.gameObject);
            }
            return positions.ToArray();
        }

        internal static void Place(WorldMap map, Vector3[] originals)
        {
            var spawn = map.spawns[0];
            var gates = map.GetComponentsInChildren<FloorDoor>()
                .Where(door => door.gate && door.leaf).Select(door => door.leaf.bounds).ToArray();
            var stations = map.GetComponentsInChildren<Station>().Select(s => s.transform.position).ToArray();
            var patrol = map.patrol.Concat(map.enemySpawns).Concat(map.guardPatrol).ToArray();
            var sites = NavMesh.CalculateTriangulation();
            var path = new NavMeshPath();
            var placements = new List<(Vector3 position, Quaternion rotation)>();
            var fixture = JamAssets.Asset<GameObject>(Prefab).GetComponent<ExpeditionChest>();
            var hinge = fixture.lid;
            var lidParts = hinge.GetComponentsInChildren<MeshFilter>().Select(mesh =>
            {
                var bounds = mesh.sharedMesh.bounds;
                return (center: hinge.InverseTransformPoint(mesh.transform.TransformPoint(bounds.center)),
                    half: Vector3.Scale(bounds.extents, mesh.transform.lossyScale),
                    rotation: Quaternion.Inverse(hinge.rotation) * mesh.transform.rotation);
            }).ToArray();
            Physics.SyncTransforms();

            bool LidClear(Vector3 position, Quaternion rotation)
            {
                var pivot = position + rotation * hinge.localPosition;
                foreach (float angle in LidSweep)
                {
                    var turn = rotation * Quaternion.AngleAxis(angle, fixture.hingeAxis);
                    foreach (var part in lidParts)
                        if (Physics.CheckBox(pivot + turn * part.center, part.half, turn * part.rotation,
                            Scenery, QueryTriggerInteraction.Ignore)) return false;
                }
                return true;
            }

            Vector3[] RouteTo(Vector3 point, float radius)
            {
                if (!NavMesh.SamplePosition(point, out var stand, radius, NavMesh.AllAreas) ||
                    !NavMesh.CalculatePath(spawn, stand.position, NavMesh.AllAreas, path) ||
                    path.status != NavMeshPathStatus.PathComplete) return null;
                return path.corners;
            }

            static bool Blocks(Vector3[] corners, Bounds barrier, Vector3 origin, Quaternion inverse)
            {
                for (int i = 1; i < corners.Length; i++)
                {
                    var start = inverse * (corners[i - 1] - origin + Vector3.up * .4f);
                    var step = inverse * (corners[i] - corners[i - 1]);
                    if (barrier.IntersectRay(new Ray(start, step.normalized), out float distance) && distance <= step.magnitude)
                        return true;
                }
                return false;
            }

            // Keep the paths as well as their endpoints clear. A chest on a narrow turn can cut off a distant room.
            var protectedRoutes = patrol.Append(map.exit).Concat(map.spawns).Distinct()
                .Select(point => RouteTo(point, .45f)).Where(route => route != null).ToList();
            var standingClearance = new Bounds(Vector3.up * .4f, new Vector3(2.14f, 1.8f, 1.94f));
            for (int i = 0; i < gates.Length; i++) gates[i].Expand(new Vector3(.35f, 1.2f, .35f));

            bool TryPlace(Vector3 candidate, bool byWall, float gap = 5f)
            {
                if (!Physics.Raycast(candidate + Vector3.up * .76f, Vector3.down, out var ground, 1.9f, Scenery,
                    QueryTriggerInteraction.Ignore) || ground.normal.y < .92f) return false;
                var point = ground.point;
                if (map.spawns.Any(p => Vector3.Distance(p, point) < 3.6f) || map.InPit(point, true) ||
                    patrol.Any(p => Vector3.Distance(p, point) < 1.5f) ||
                    stations.Any(s => Vector3.Distance(s, point) < 1.6f) ||
                    placements.Any(p => Vector3.Distance(p.position, point) < gap)) return false;
                for (int i = 0; i < 8; i++)
                {
                    var rotate = Quaternion.Euler(0, 45f * i, 0);
                    var inverse = Quaternion.Inverse(rotate);
                    var front = rotate * Vector3.back;
                    if (byWall && !Physics.Raycast(point + Vector3.up * .40f, -front, 1.5f, Scenery, QueryTriggerInteraction.Ignore))
                        continue;
                    if (Physics.CheckBox(point + Vector3.up * .34f, new Vector3(.56f, .31f, .39f), rotate, Scenery,
                        QueryTriggerInteraction.Ignore)) continue;
                    bool solid = true;
                    foreach (float side in new[] { -.47f, .47f })
                        foreach (float depth in new[] { -.32f, .32f })
                            solid &= Physics.Raycast(point + rotate * new Vector3(side, .15f, depth), Vector3.down,
                                .27f, Scenery, QueryTriggerInteraction.Ignore);
                    var approach = point + front * 1.36f;
                    if (!solid || !LidClear(point, rotate) || Physics.Linecast(approach + Vector3.up * 1.15f, point + Vector3.up * .5f,
                        Scenery, QueryTriggerInteraction.Ignore)) continue;
                    var route = RouteTo(approach, .35f);
                    if (route == null || gates.Any(gate => Blocks(route, gate, Vector3.zero, Quaternion.identity)) ||
                        Blocks(route, standingClearance, point, inverse) ||
                        protectedRoutes.Any(existing => Blocks(existing, standingClearance, point, inverse)) ||
                        placements.Any(existing => Blocks(route, standingClearance, existing.position, Quaternion.Inverse(existing.rotation))))
                        continue;
                    placements.Add((point, rotate));
                    protectedRoutes.Add(route);
                    return true;
                }
                return false;
            }

            foreach (var original in originals)
            {
                if (TryPlace(original, false)) continue;
                for (int i = 0; i < 8; i++)
                    if (TryPlace(original + Quaternion.Euler(0, i * 45f, 0) * Vector3.forward * .9f, false)) break;
            }

            var centres = Enumerable.Range(0, sites.indices.Length / 3).Select(i =>
                    (sites.vertices[sites.indices[i * 3]] + sites.vertices[sites.indices[i * 3 + 1]] +
                    sites.vertices[sites.indices[i * 3 + 2]]) / 3)
                .Where(p => Mathf.Abs(p.y - spawn.y) < 1.5f).ToArray();
            var candidates = centres
                .GroupBy(p => new Vector2Int(Mathf.FloorToInt(p.x / 1.4f), Mathf.FloorToInt(p.z / 1.4f)))
                .Select(cell => cell.First()).ToArray();
            while (placements.Count < ChestRules.PerFloor)
            {
                var ordered = candidates.OrderByDescending(p => placements.Select(q => Vector3.Distance(q.position, p))
                    .Append(Vector3.Distance(spawn, p) * .8f).Min()).ToArray();
                if (!ordered.Any(p => TryPlace(p, true)) && !ordered.Any(p => TryPlace(p, false)) &&
                    !centres.Except(candidates).Any(p => TryPlace(p, false)) &&
                    !ordered.Any(p => TryPlace(p, false, 3.6f)))
                {
                    throw new InvalidOperationException($"Floor {map.floor}: only {placements.Count} reachable chest sites around {spawn}: " +
                        string.Join(", ", placements.Select(p => p.position)) + ".");
                }
            }
            map.chestSpots = placements.Select(p => p.position).ToArray();
            map.chests = new ExpeditionChest[placements.Count];
            for (int i = 0; i < placements.Count; i++)
            {
                var placement = placements[i];
                var chest = JamAssets.Place(Prefab, placement.position, map.transform);
                chest.transform.SetPositionAndRotation(placement.position, placement.rotation);
                chest.name = $"Expedition Chest {i + 1}";
                var station = chest.GetComponent<Station>();
                station.index = i;
                PrefabUtility.RecordPrefabInstancePropertyModifications(station);
                map.chests[i] = chest.GetComponent<ExpeditionChest>();
            }
            EditorUtility.SetDirty(map);
        }
    }
}
