#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace MeowDeep.Tests
{
    // Walks each floor's enemy along its patrol for several minutes of game time on the real floor: it must reach every
    // part of its territory, keep out of the start and the way out, not pace one room and not stand against a wall.
    // A summary of every run goes to Build/Checks/enemy-patrol.txt.
    public sealed class EnemyPatrolFloorTests
    {
        const float Simulated = 240f, Step = .05f;
        static readonly int[] Floors = { 1, 2, 3, 4, 5 };
        static string Report => Path.GetFullPath(Path.Combine(Application.dataPath, "../../Build/Checks/enemy-patrol.txt"));
        bool disabled;
        float capture;

        [UnitySetUp]
        public IEnumerator KeepTheDirectorsEnemiesAway()
        {
            disabled = EncounterRules.TestDisabled;
            capture = Time.captureDeltaTime;
            EncounterRules.TestDisabled = true;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            Time.captureDeltaTime = capture;
            EncounterRules.TestDisabled = disabled;
            if (Expedition.I) Expedition.I.Leave();
            yield return null;
        }

        static string V(Vector3 v) => string.Format(CultureInfo.InvariantCulture, "({0:0.0}, {1:0.0}, {2:0.0})", v.x, v.y, v.z);

        [UnityTest]
        public IEnumerator TheFloorsEnemyRoamsItsRoomsAwayFromTheStartAndTheWayOut([ValueSource(nameof(Floors))] int floor)
        {
            while (!Expedition.I) yield return null;
            var game = Expedition.I;
            game.Leave();
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "Menu");
            yield return SceneManager.LoadSceneAsync("Floor" + floor);
            yield return null;
            var map = WorldMap.Current;
            Assert.AreEqual(floor, map.floor);
            var kind = EncounterRules.KindOf(floor).Value;
            var log = new StringBuilder();
            EnemyTerritory.Trace = log;
            log.AppendLine($"Floor {floor}: {kind}");
            var points = EnemyTerritory.For(map);
            EnemyTerritory.Trace = null;
            log.AppendLine($"  {points.Length} patrol points");
            Assert.That(points.Length, Is.InRange(4, EnemyTerritory.MaxPoints), "Patrol points");
            var starts = new List<Vector3>(map.spawns);
            if (map.LiftDeck) starts.Add(map.LiftDeck.bounds.center);
            float Flat(Vector3 a, Vector3 b) => ActorTuning.Horizontal(b - a).magnitude;
            float FromStart(Vector3 p) => starts.Min(s => Flat(s, p));
            foreach (var point in points)
            {
                float clearance = EnemyTerritory.Clearance(point);
                log.AppendLine($"  point {V(point)} clearance {clearance:0.00} m, start {FromStart(point):0.0} m, exit {Flat(map.exit, point):0.0} m");
                Assert.GreaterOrEqual(FromStart(point), EnemyTerritory.StartClearance * .7f - .01f, V(point));
                Assert.GreaterOrEqual(Flat(map.exit, point), EnemyTerritory.ExitClearance * .7f - .01f, V(point));
                Assert.GreaterOrEqual(clearance, EnemyTerritory.Roominess * .7f - .01f, V(point));
                Assert.False(map.InPit(point, true), V(point));
            }

            var body = new GameObject(kind + " patrol check");
            SceneManager.MoveGameObjectToScene(body, map.gameObject.scene);
            body.transform.SetParent(map.transform, true);
            var brain = body.AddComponent<WatcherBrain>();
            brain.Configure(1, kind, points[0], false);
            var empty = new WorldState();
            Time.captureDeltaTime = Step;
            var reached = new HashSet<int>();
            var cells = new Dictionary<Vector2Int, float>();
            float still = 0f, longestStill = 0f, nearestStart = float.PositiveInfinity, nearestExit = float.PositiveInfinity;
            float rubbing = 0f, moving = 0f, travelled = 0f;
            var anchor = brain.transform.position;
            var last = anchor;
            float speed = ActorTuning.Enemy(kind).patrol;
            var trail = new List<Vector3>();
            var stalls = new List<Vector3>();
            var rubs = new Dictionary<Vector2Int, float>();
            int stalled = 0;
            for (float time = 0f; time < Simulated; time += Step)
            {
                yield return null;
                if (WorldMap.Current != map) Assert.Fail("The floor unloaded during the patrol.");
                int heading = brain.PatrolNode;
                brain.Step(empty, Step);
                var here = brain.transform.position;
                trail.Add(here);
                if (brain.PatrolStalls != stalled)
                {
                    stalled = brain.PatrolStalls;
                    stalls.Add(here);
                    log.AppendLine($"  stall at {V(here)} on the way to point {heading} {(heading >= 0 ? V(points[heading]) : "")} after {time:0} s");
                }
                float moved = Flat(last, here);
                travelled += moved;
                last = here;
                for (int i = 0; i < points.Length; i++)
                    if (Flat(points[i], here) < 1.2f) reached.Add(i);
                var cell = new Vector2Int(Mathf.FloorToInt(here.x / 8f), Mathf.FloorToInt(here.z / 8f));
                cells[cell] = cells.TryGetValue(cell, out float spent) ? spent + Step : Step;
                nearestStart = Mathf.Min(nearestStart, FromStart(here));
                nearestExit = Mathf.Min(nearestExit, Flat(map.exit, here));
                if (Flat(anchor, here) > 1f) { anchor = here; still = 0f; }
                else longestStill = Mathf.Max(longestStill, still += Step);
                var state = brain.Capture();
                if (state.mode == "Patrol" && state.pause <= 0f)
                {
                    moving += Step;
                    if (moved < speed * Step * .25f)
                    {
                        rubbing += Step;
                        var spot = new Vector2Int(Mathf.FloorToInt(here.x / 2f), Mathf.FloorToInt(here.z / 2f));
                        rubs[spot] = rubs.TryGetValue(spot, out float rubbed) ? rubbed + Step : Step;
                    }
                }
            }
            float busiest = cells.Values.Max() / Simulated;
            log.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "  reached {0}/{1} points, travelled {2:0} m, longest stand {3:0.0} s, stalls {4}, rubbing {5:0}% of walking, " +
                "busiest 8 m cell {6:0}% of the time, nearest start {7:0.0} m, nearest exit {8:0.0} m, cells {9}",
                reached.Count, points.Length, travelled, longestStill, brain.PatrolStalls, 100f * rubbing / Mathf.Max(moving, .01f),
                100f * busiest, nearestStart, nearestExit, cells.Count));
            Object.Destroy(body);
            for (int i = 0; i < points.Length; i++)
                if (!reached.Contains(i)) log.AppendLine($"  never reached point {i} {V(points[i])}");
            // Where the walking enemy made no headway, and the door there, if any.
            foreach (var rub in rubs.OrderByDescending(pair => pair.Value).Take(6))
            {
                var spot = new Vector3(rub.Key.x * 2f + 1f, points[0].y, rub.Key.y * 2f + 1f);
                var door = FloorDoor.Nearest(map.gameObject.scene, spot, 3f);
                log.AppendLine(string.Format(CultureInfo.InvariantCulture, "  rubbed {0:0.0} s near {1}{2}", rub.Value, V(spot),
                    door ? $" by door {door.name}{(door.gate ? " (gate)" : "")}" : ""));
            }
            Draw(map, floor, points, trail, stalls);
            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            File.AppendAllText(Report, log.ToString());
            Debug.Log(log.ToString());

            Assert.AreEqual(points.Length, reached.Count, "Every patrol point is reached.\n" + log);
            Assert.Less(longestStill, 8f, "The enemy never stands for long.\n" + log);
            // A small territory (the fourth floor's chest rooms before the bridge) has few cells to share the time.
            Assert.Less(busiest, Mathf.Max(.3f, 1.6f / cells.Count), "No room holds the enemy most of the time.\n" + log);
            Assert.Less(rubbing / Mathf.Max(moving, .01f), .15f, "The enemy does not walk into walls.\n" + log);
            Assert.LessOrEqual(brain.PatrolStalls, 3, "Patrol legs are not abandoned.\n" + log);
            Assert.Greater(nearestStart, 5f, "The enemy keeps out of the start.\n" + log);
        }

        // A top-down picture of the floor: walkable area grey, start green, way out red, goals yellow, patrol points
        // blue, the enemy's trail light blue and its stalls magenta.
        static void Draw(WorldMap map, int floor, Vector3[] points, List<Vector3> trail, List<Vector3> stalls)
        {
            var nav = NavMesh.CalculateTriangulation();
            var bounds = new Bounds(map.spawns[0], Vector3.zero);
            foreach (var v in nav.vertices) if (Mathf.Abs(v.y - map.spawns[0].y) < 3f) bounds.Encapsulate(v);
            const int size = 1024;
            float scale = (size - 20) / Mathf.Max(bounds.size.x, bounds.size.z);
            var image = new Texture2D(size, size, TextureFormat.RGB24, false);
            var pixels = Enumerable.Repeat(new Color32(24, 24, 28, 255), size * size).ToArray();
            Vector2 P(Vector3 w) => new Vector2(10 + (w.x - bounds.min.x) * scale, 10 + (w.z - bounds.min.z) * scale);
            void Put(int x, int y, Color32 c) { if (x >= 0 && y >= 0 && x < size && y < size) pixels[y * size + x] = c; }
            for (int t = 0; t < nav.indices.Length; t += 3)
            {
                Vector3 a3 = nav.vertices[nav.indices[t]], b3 = nav.vertices[nav.indices[t + 1]], c3 = nav.vertices[nav.indices[t + 2]];
                if (Mathf.Abs((a3.y + b3.y + c3.y) / 3f - map.spawns[0].y) > 2.5f) continue;
                Vector2 a = P(a3), b = P(b3), c = P(c3);
                int minX = Mathf.FloorToInt(Mathf.Min(a.x, b.x, c.x)), maxX = Mathf.CeilToInt(Mathf.Max(a.x, b.x, c.x));
                int minY = Mathf.FloorToInt(Mathf.Min(a.y, b.y, c.y)), maxY = Mathf.CeilToInt(Mathf.Max(a.y, b.y, c.y));
                float area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
                if (Mathf.Abs(area) < 1e-4f) continue;
                for (int y = minY; y <= maxY; y++)
                    for (int x = minX; x <= maxX; x++)
                    {
                        float w0 = ((b.x - x) * (c.y - y) - (c.x - x) * (b.y - y)) / area;
                        float w1 = ((c.x - x) * (a.y - y) - (a.x - x) * (c.y - y)) / area;
                        if (w0 >= -.01f && w1 >= -.01f && 1f - w0 - w1 >= -.01f) Put(x, y, new Color32(92, 92, 100, 255));
                    }
            }
            void Dot(Vector3 w, int radius, Color32 c)
            {
                var p = P(w);
                for (int y = -radius; y <= radius; y++)
                    for (int x = -radius; x <= radius; x++)
                        if (x * x + y * y <= radius * radius) Put(Mathf.RoundToInt(p.x) + x, Mathf.RoundToInt(p.y) + y, c);
            }
            void Ring(Vector3 w, float metres, Color32 c)
            {
                var p = P(w);
                float r = metres * scale;
                for (int i = 0; i < 720; i++)
                {
                    float angle = i * Mathf.PI / 360f;
                    Put(Mathf.RoundToInt(p.x + Mathf.Cos(angle) * r), Mathf.RoundToInt(p.y + Mathf.Sin(angle) * r), c);
                }
            }
            // Floor reachable from the start along the navigation, lighter.
            var probe = new NavMeshPath();
            for (int t = 0; t < nav.indices.Length; t += 3)
            {
                var centre = (nav.vertices[nav.indices[t]] + nav.vertices[nav.indices[t + 1]] + nav.vertices[nav.indices[t + 2]]) / 3f;
                if (Mathf.Abs(centre.y - map.spawns[0].y) > 2.5f) continue;
                if (NavMesh.CalculatePath(map.spawns[0], centre, NavMesh.AllAreas, probe) && probe.status == NavMeshPathStatus.PathComplete)
                    Dot(centre, 1, new Color32(130, 130, 140, 255));
            }
            void Box(Bounds b, Color32 c)
            {
                for (float x = b.min.x; x <= b.max.x; x += .1f) { Dot(new Vector3(x, 0, b.min.z), 1, c); Dot(new Vector3(x, 0, b.max.z), 1, c); }
                for (float z = b.min.z; z <= b.max.z; z += .1f) { Dot(new Vector3(b.min.x, 0, z), 1, c); Dot(new Vector3(b.max.x, 0, z), 1, c); }
            }
            foreach (var door in Object.FindObjectsByType<FloorDoor>(FindObjectsSortMode.None))
            {
                if (door.gameObject.scene != map.gameObject.scene || !door.leaf) continue;
                Box(door.gate ? door.NavigationOpening : door.leaf.bounds, door.gate ? new Color32(255, 40, 40, 255) : new Color32(255, 255, 255, 255));
            }
            foreach (var door in Object.FindObjectsByType<PuzzleDoor>(FindObjectsSortMode.None))
                if (door.gameObject.scene == map.gameObject.scene)
                    foreach (var r in door.GetComponentsInChildren<Renderer>()) Box(r.bounds, new Color32(255, 140, 0, 255));
            for (int i = 0; i < trail.Count; i += 2) Dot(trail[i], 1, new Color32(120, 200, 255, 255));
            foreach (var spawn in map.spawns) Dot(spawn, 4, new Color32(60, 220, 90, 255));
            Ring(map.spawns[0], EnemyTerritory.StartClearance, new Color32(60, 220, 90, 255));
            Dot(map.exit, 6, new Color32(240, 60, 60, 255));
            Ring(map.exit, EnemyTerritory.ExitClearance, new Color32(240, 60, 60, 255));
            foreach (var chest in map.chestSpots) Dot(chest, 5, new Color32(250, 210, 40, 255));
            foreach (var part in map.parts) Dot(part, 5, new Color32(250, 150, 30, 255));
            foreach (var station in map.GetComponentsInChildren<Station>(true))
                if (station.kind is StationKind.Gate or StationKind.Socket or StationKind.Vane)
                    Dot(station.transform.position, 5, new Color32(250, 120, 200, 255));
            foreach (var point in points)
            {
                Dot(point, 6, new Color32(40, 90, 255, 255));
                Ring(point, ActorTuning.Enemy(EncounterRules.KindOf(floor).Value).leash, new Color32(40, 90, 255, 255));
            }
            foreach (var stall in stalls) Dot(stall, 4, new Color32(255, 0, 255, 255));
            image.SetPixels32(pixels);
            image.Apply();
            File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(Report), $"enemy-patrol-floor{floor}.png"), image.EncodeToPNG());
            Object.Destroy(image);
        }
    }
}
#endif
