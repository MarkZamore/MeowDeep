using System;
using System.Collections.Generic;
using System.Linq;
using Meowdeep.LevelAssets;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace MeowDeep.EditorTools
{
    public static class ArtistFloors
    {
        public static void Install()
        {
            for (int floor = 1; floor <= 5; floor++) BuildLayout(floor);
            FloorCommands.RebuildFromLayouts();
        }

        internal static GameObject BuildLayout(int floor)
        {
            var root = new GameObject("Layout");
            try
            {
                var art = JamAssets.Place($"Assets/MeowdeepLocations/Prefabs/Floor{floor:00}.prefab", Vector3.zero, root.transform);
                foreach (var surface in art.GetComponentsInChildren<NavMeshSurface>()) surface.enabled = false;
                var anchors = art.GetComponent<DungeonFloor>().anchors.OrderBy(a => a.id, StringComparer.Ordinal);
                int door = 0, socket = 0;
                foreach (var a in anchors)
                {
                    switch (a.role)
                    {
                        case "door":
                        case "locked_gate":
                            bool gate = a.role == "locked_gate";
                            var station = StationAt(a, gate ? StationKind.Gate : StationKind.Door, gate ? 0 : door++);
                            var leaf = a.gameObject.AddComponent<FloorDoor>();
                            leaf.gate = gate;
                            leaf.index = gate ? FloorDoor.GateDoorIndex : station.index;
                            leaf.motion = a.GetComponentInChildren<LocationMotion>();
                            leaf.leaf = a.GetComponentInChildren<Collider>();
                            foreach (var obstacle in a.GetComponentsInChildren<NavMeshObstacle>())
                                obstacle.enabled = gate;
                            break;
                        case "carry_crate":
                            a.GetComponent<Rigidbody>().isKinematic = false;
                            a.gameObject.AddComponent<PhysicsProp>();
                            break;
                        case "altar_socket": StationAt(a, StationKind.Socket, socket++); break;
                    }
                }
                if (door > 31 || socket != (floor == 5 ? 5 : 0)) throw new InvalidOperationException(art.name);
                var replaced = InteriorAssets.Place(root.transform, art.transform, floor);
                PlaceIncubator(root.transform, floor);
                if (floor <= 4) MerchantPlacement.PlaceFloor(root.transform, art.transform, floor);
                if (floor <= 4) PuzzleAssets.PlaceInRoom(root.transform, art.transform, floor);
                CrossingAssets.PlaceInLayout(root.transform, art.transform, floor);
                if (floor == 5) AltarAssets.PlaceInLayout(root.transform, art.transform);
                if (floor <= 4) PlaceElevatorReceiver(root.transform, floor);
                else PlaceFinalReceiver(root.transform, art.GetComponent<DungeonFloor>());
                FloorGeometryPacking.Apply(root, art.GetComponent<DungeonFloor>(), replaced);
                foreach (var component in art.GetComponentsInChildren<Component>(true))
                    if (component) PrefabUtility.RecordPrefabInstancePropertyModifications(component);
                return PrefabUtility.SaveAsPrefabAsset(root, $"Assets/Rooms/Floor{floor}/Layout.prefab");
            }
            finally { Object.DestroyImmediate(root); }
        }

        static void PlaceFinalReceiver(Transform layout, DungeonFloor art)
        {
            var levers = art.anchors.Where(a => a.role == "lever")
                .OrderBy(a => a.sourceName, StringComparer.Ordinal).ToArray();
            if (levers.Length != 6 || levers.Where((a, i) => !a.sourceName.StartsWith(
                (i + 1).ToString("00") + " ", StringComparison.Ordinal)).Any())
                throw new InvalidOperationException("Expected the six numbered Barracks levers.");

            var controls = new FinalLever[6];
            for (int i = 0; i < controls.Length; i++)
            {
                StationAt(levers[i], StationKind.FinalLever, i + 1);
                controls[i] = levers[i].gameObject.AddComponent<FinalLever>();
            }

            HidePanelPart(art.anchors.Single(a => a.role == "elevator_button").gameObject);
            PlacePortalSurface(layout, art.transform);
            var ring = art.anchors.Single(a => a.id == "F05_ritual_visual_0180");
            var light = art.GetComponentsInChildren<Light>(true)
                .Single(l => l.name == "F05_light_0942");
            var portal = new[] { ring.gameObject, light.gameObject };
            foreach (var effect in portal) HidePanelPart(effect);

            var receiver = JamAssets.Place(JamAssets.Fixtures + "/Receiver.prefab",
                new Vector3(46.0f, 0f, 15.2f), layout);
            receiver.name = "Final receiver";
            var glow = PrepareOfferingStand(receiver.transform).gameObject;
            PlaceOfferingPedestal(receiver.transform);
            glow.SetActive(false);
            var panel = Vector3.Lerp(controls[2].transform.position, controls[3].transform.position, .5f);
            receiver.AddComponent<FinalReceiver>().Bind(controls, new Vector3(panel.x - 1.3f, .04f, panel.z), glow, portal);
            PrefabUtility.RecordPrefabInstancePropertyModifications(glow);
        }

        static void PlacePortalSurface(Transform layout, Transform art)
        {
            var curtain = art.Find("Geometry/F05_static_0189").gameObject;
            curtain.SetActive(true);
            PrefabUtility.RecordPrefabInstancePropertyModifications(curtain);
            // Seal the full wall bay behind the sculpted malachite face, including the arch and sill.
            JamAssets.Shape("Portal backing", PrimitiveType.Cube, layout,
                new Vector3(47.54f, 2.05f, 16.97f), new Vector3(5.70f, 4.46f, .22f), "Slate");
        }

        static Vector3 ReceiverPoint(Transform stand) =>
            stand.Find("Halo").position + Vector3.up * .06f;

        static void PlaceElevatorReceiver(Transform layout, int floor)
        {
            var art = layout.GetComponentInChildren<DungeonFloor>();
            var button = art.anchors.Single(a => a.role == "elevator_button");
            HidePanelPart(button.gameObject);
            // The panel console and its handle are separate meshes in the exported scenery.
            var (consoleName, handleName) = floor switch
            {
                1 => ("F01_static_0280", "F01_static_0293"),
                2 => ("F02_static_0132", "F02_static_0145"),
                3 => ("F03_static_0007", "F03_static_0020"),
                4 => ("F04_static_0007", "F04_static_0020"),
                _ => throw new ArgumentOutOfRangeException(nameof(floor))
            };
            foreach (var partName in new[] { consoleName, handleName })
            {
                var part = art.transform.Find("Geometry/" + partName);
                if (part) HidePanelPart(part.gameObject);
            }
            if (layout.Find("Receiver")) return;
            // Put the stand beside the cabin entrance, clear of the cabin and its passage.
            var position = floor switch
            {
                1 => new Vector3(.876f, 0f, -56.4217f),
                2 => new Vector3(29.97f, 0f, 1.53f),
                4 => new Vector3(26.01f, 0f, -23.67f),
                3 => new Vector3(24.34f, 0f, -13.02f),
                _ => throw new ArgumentOutOfRangeException(nameof(floor))
            };
            var stand = JamAssets.Place(JamAssets.Fixtures + "/Receiver.prefab", position, layout);
            var halo = PrepareOfferingStand(stand.transform);
            var glowRenderer = halo.GetComponent<MeshRenderer>();
            glowRenderer.enabled = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(glowRenderer);
            if (floor <= 3)
            {
                // The lift stand is part of the artist interior. Bind its interaction to the bowl.
                if (floor == 1)
                {
                    stand.transform.localRotation = Quaternion.Euler(0, 180f, 0);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(stand.transform);
                }
                var box = stand.AddComponent<BoxCollider>();
                box.center = new Vector3(.075f, .72f, 0);
                box.size = new Vector3(1.1835f, 1.4394f, 1.0335f);
                return;
            }
            stand.transform.localRotation = Quaternion.Euler(0, 90f, 0);
            PrefabUtility.RecordPrefabInstancePropertyModifications(stand.transform);
            PlaceOfferingPedestal(stand.transform);
        }

        static Transform PrepareOfferingStand(Transform stand)
        {
            foreach (string part in new[] { "Shoe", "Stem", "Plinth" })
                HidePanelPart(stand.Find(part).gameObject);
            var halo = stand.Find("Halo");
            halo.localPosition = Vector3.up * .94f;
            PrefabUtility.RecordPrefabInstancePropertyModifications(halo);
            return halo;
        }

        static void PlaceOfferingPedestal(Transform stand)
        {
            var pedestal = JamAssets.Place("Assets/MeowdeepLocations/Models/Interiors/LiftOfferingPedestal.fbx",
                Vector3.zero, stand);
            var shape = pedestal.GetComponentInChildren<MeshFilter>();
            shape.gameObject.AddComponent<MeshCollider>().sharedMesh = shape.sharedMesh;
        }

        static void HidePanelPart(GameObject part)
        {
            part.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(part);
        }

        // Patch the saved layouts and the station position in the four scenes without regenerating the dungeon.
        public static void InstallElevatorReceivers()
        {
            for (int floor = 1; floor <= 4; floor++)
            {
                string path = $"Assets/Rooms/Floor{floor}/Layout.prefab";
                var layout = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    PlaceElevatorReceiver(layout.transform, floor);
                    var button = layout.GetComponentInChildren<DungeonFloor>().anchors.Single(a => a.role == "elevator_button");
                    if (button.TryGetComponent(out Station oldStation) &&
                        PrefabUtility.IsAddedComponentOverride(oldStation))
                        Object.DestroyImmediate(oldStation);
                    if (!PrefabUtility.SaveAsPrefabAsset(layout, path))
                        throw new InvalidOperationException("Could not save " + path);
                }
                finally { PrefabUtility.UnloadPrefabContents(layout); }

                var scene = EditorSceneManager.OpenScene(JamProject.ScenePath("Floor" + floor), OpenSceneMode.Single);
                var map = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<WorldMap>()).Single();
                map.handIn = ReceiverPoint(map.transform.Find("Layout/Receiver"));
                EditorUtility.SetDirty(map);
                if (!EditorSceneManager.SaveScene(scene))
                    throw new InvalidOperationException("Could not save " + scene.path);
            }
        }

        // Wall positions in the five spawn rooms, with the return point facing into the room.
        internal static void PlaceIncubator(Transform layout, int floor)
        {
            var (position, yaw) = floor switch
            {
                1 => (new Vector3(1.7791f, 0, -53.85f), 90f),
                2 => (new Vector3(29.313f, 0, 3.58f), 270f),
                3 => (new Vector3(23.772f, 0, -10.80f), 270f),
                4 => (new Vector3(31.30f, 0, -23.60f), 0f),
                5 => (new Vector3(33.35075f, 0, -4.25242f), 0f),
                _ => throw new ArgumentOutOfRangeException(nameof(floor))
            };
            var capsule = JamAssets.Place("Assets/Environment/Incubator/Resources/MeowDeep/Incubator.prefab",
                position, layout);
            capsule.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            PrefabUtility.RecordPrefabInstancePropertyModifications(capsule.transform);
            var shell = capsule.transform.Find("Incubator");
            if (floor != 4)
                HidePanelPart(shell.gameObject); // This floor already includes the artist's capsule.
            else
            {
                shell.localScale = Vector3.one;
                shell.localRotation *= Quaternion.Euler(0, 180f, 0);
                PrefabUtility.RecordPrefabInstancePropertyModifications(shell);
            }
            var box = capsule.GetComponent<BoxCollider>();
            box.size = floor switch
            {
                1 => new Vector3(2.573f, 1f, 1.15f),
                2 => new Vector3(2.0355f, .9f, 1.9833f),
                3 => new Vector3(2.2833f, 3.9757f, 2.2248f),
                5 => new Vector3(2.64f, 4.48f, 2.64f),
                _ => new Vector3(2.573f, 4.48f, 2.507f)
            };
            if (floor == 5) box.isTrigger = true; // The visible capsule already has solid mesh colliders.
            box.center = Vector3.up * (box.size.y * .5f);
            if (floor == 1)
            {
                // Leave the corners of the rounded plinth clear of the adjacent shelf.
                var plinth = capsule.AddComponent<BoxCollider>();
                plinth.center = box.center;
                plinth.size = new Vector3(2.10f, 1f, 2.507f);
            }
            if (floor <= 2)
            {
                // The canopy is narrower than the plinth. Keep the space around it clear.
                var canopy = capsule.AddComponent<BoxCollider>();
                canopy.center = floor == 1 ? new Vector3(0, 2.74f, -.3772f) : new Vector3(0, 2.2221f, -.2982f);
                canopy.size = floor == 1 ? new Vector3(2.2983f, 3.48f, 1.1247f) : new Vector3(1.8183f, 2.6442f, .8897f);
            }
            var station = capsule.GetComponent<Incubator>();
            float approach = floor switch { 2 => 1.50f, 3 => 1.62f, _ => 1.90f };
            station.cradle = new Vector3(0, .035f, approach);
            station.glow.transform.localPosition = station.cradle + Vector3.up * 1.05f;
            PrefabUtility.RecordPrefabInstancePropertyModifications(box);
            PrefabUtility.RecordPrefabInstancePropertyModifications(station);
            PrefabUtility.RecordPrefabInstancePropertyModifications(station.glow.transform);
        }

        static Station StationAt(LocationAnchor anchor, StationKind kind, int index)
        {
            var station = anchor.gameObject.AddComponent<Station>();
            station.kind = kind;
            station.index = index;
            if (!anchor.GetComponentInChildren<Collider>())
            {
                var trigger = anchor.gameObject.AddComponent<SphereCollider>();
                trigger.radius = .45f / Mathf.Max(.001f, anchor.transform.lossyScale.magnitude / Mathf.Sqrt(3));
                trigger.isTrigger = true;
            }
            return station;
        }

        internal static void Configure(WorldMap map, GameObject layout)
        {
            var floor = layout.GetComponentInChildren<DungeonFloor>();
            var anchors = floor.anchors.OrderBy(a => a.id, StringComparer.Ordinal).ToArray();
            var originalChests = ChestPlacement.RemoveArtistChests(anchors);
            Vector3 At(string role) => anchors.Single(a => a.role == role).transform.position;
            var spawn = At("spawn");
            map.pits = anchors.Where(a => a.role == "pit").Select(a => a.GetComponent<Collider>()).ToArray();
            WorldAuthor.Bake(map.gameObject, "Floor" + map.floor);
            Physics.SyncTransforms();
            Vector3 Ground(Vector3 target, float radius)
            {
                if (!NavMesh.SamplePosition(target, out var hit, radius, NavMesh.AllAreas))
                    throw new InvalidOperationException($"Floor {map.floor}: no navigation near {target}");
                return hit.position;
            }
            var nav = NavMesh.CalculateTriangulation();
            var nearSpawn = Enumerable.Range(0,nav.indices.Length/3).Select(i =>
                (nav.vertices[nav.indices[3*i]] + nav.vertices[nav.indices[3*i+1]] + nav.vertices[nav.indices[3*i+2]]) / 3)
                .Where(p => Mathf.Abs(p.y - spawn.y) < .6f).OrderBy(p => (p-spawn).sqrMagnitude).ToArray();
            var probe = new NavMeshPath();
            Vector3 start = Ground(spawn, 4);
            foreach (var seed in nearSpawn.TakeWhile(p => Vector3.Distance(p,spawn)<10f).Prepend(start))
            {
                if (nearSpawn.Where(p => Vector3.Distance(p,seed)>8f).Take(80).Any(p =>
                    NavMesh.CalculatePath(seed,p,NavMesh.AllAreas,probe) && probe.status == NavMeshPathStatus.PathComplete))
                { start = seed; break; }
            }
            var path = new NavMeshPath();
            bool Reachable(Vector3 p) => NavMesh.CalculatePath(start, p, NavMesh.AllAreas, path) &&
                path.status == NavMeshPathStatus.PathComplete;
            var pads = new List<Vector3>();
            for (int r = 0; r <= 6 && pads.Count < 6; r++)
                for (int i = 0; i < 12 && pads.Count < 6; i++)
                {
                    var near = start + Quaternion.Euler(0,i*30,0) * Vector3.forward * r;
                    if (NavMesh.SamplePosition(near,out var hit,.8f,NavMesh.AllAreas) &&
                        !pads.Any(p => Vector3.Distance(p,hit.position)<.95f) && Reachable(hit.position))
                        pads.Add(hit.position);
                }
            if (pads.Count != 6) throw new InvalidOperationException("Insufficient spawn pads on " + map.floor);
            map.spawns = pads.ToArray();
            var sites = new List<Vector3>();
            for (int i = 0; i < nav.indices.Length; i += 3)
            {
                var centre = (nav.vertices[nav.indices[i]] + nav.vertices[nav.indices[i+1]] + nav.vertices[nav.indices[i+2]]) / 3;
                if (Mathf.Abs(centre.y - start.y) < 1.8f && !anchors.Any(a => Vector3.Distance(a.transform.position,centre)<2)
                    && Reachable(centre)) sites.Add(centre);
            }
            var spread = new List<Vector3>{start};
            for (int i=0; i<13; i++)
            {
                var next = sites.OrderByDescending(p => spread.Min(q => (p-q).sqrMagnitude)).First();
                sites.Remove(next);
                spread.Add(next);
            }
            map.enemySpawns = spread.Skip(1).Take(7).ToArray();
            map.enemy = map.enemySpawns[0];
            map.patrol = map.enemySpawns;
            map.finalReceiver = layout.GetComponentInChildren<FinalReceiver>();
            map.handIn = ReceiverPoint(map.finalReceiver ? map.finalReceiver.transform : layout.transform.Find("Receiver"));
            var exitAnchor = map.floor == 5 ? map.handIn : At("elevator");
            map.exit = Ground(exitAnchor,4);
            if (map.floor == 5 || !Reachable(map.exit))
            {
                var approaches = new List<Vector3>();
                for (int ring = 1; ring <= 10; ring++)
                    for (int i = 0; i < 24; i++)
                    {
                        var point = exitAnchor + Quaternion.Euler(0,15*i,0)*Vector3.forward*(ring*.45f);
                        point.y = spawn.y;
                        if (NavMesh.SamplePosition(point,out var hit,.55f,NavMesh.AllAreas) && Reachable(hit.position))
                            approaches.Add(hit.position);
                    }
                if (approaches.Count != 0)
                    map.exit = approaches.OrderBy(p => (p-exitAnchor).sqrMagnitude).First();
            }
            map.guardPatrol = sites.OrderBy(p => (p-map.handIn).sqrMagnitude).Take(4).ToArray();
            // The room puzzle's pedestal holds the floor's artifact in place of the artist's pedestal.
            var puzzlePedestal = layout.GetComponentInChildren<PuzzlePedestal>();
            map.parts = Enumerable.Repeat(puzzlePedestal ? puzzlePedestal.Spot : At("pedestal") + Vector3.up * .3f, 5).ToArray();
            if (map.floor == 5)
            {
                map.sockets = anchors.Where(a => a.role == "altar_socket").Select(a=>a.transform.position).ToArray();
                var altar = At("altar");
                // The four artifacts brought from the upper floors wait in the altar hall, on the floor below the dais
                // in front of the sockets they fill.
                for (int i=0;i<4;i++) map.parts[i] = HallSpot(map.sockets[i], map.parts.Take(i).ToArray()) + Vector3.up * .35f;
                Vector3 HallSpot(Vector3 socket, Vector3[] taken)
                {
                    var outward = Vector3.ProjectOnPlane(socket - altar, Vector3.up).normalized;
                    for (float radius = 3.2f; radius <= 4.8f; radius += .2f)
                        for (int turn = 0; turn < 9; turn++)
                        {
                            float yaw = (turn + 1) / 2 * 8f * (turn % 2 == 0 ? 1 : -1);
                            var probe = altar + Quaternion.Euler(0, yaw, 0) * outward * radius;
                            probe.y = spawn.y;
                            if (NavMesh.SamplePosition(probe, out var hit, .4f, NavMesh.AllAreas) && hit.position.y < spawn.y + .08f &&
                                !taken.Any(p => Vector3.Distance(p, hit.position) < 1.2f) && Reachable(hit.position))
                                return hit.position;
                        }
                    throw new InvalidOperationException("Floor 5: no free floor for an artifact in the altar hall");
                }
                // The last artifact appears over the central pedestal when the altar ritual is done.
                var ritual = layout.GetComponentInChildren<AltarRitual>(true);
                var nearestSocket = map.sockets.OrderBy(p=>(p-spawn).sqrMagnitude).First();
                map.key = ritual ? ritual.ArtifactSpot : Vector3.Lerp(altar, nearestSocket, .76f) + Vector3.up * .88f;
                map.GetComponent<WorldDisplay>().offerings = anchors.Where(a => a.role == "ritual_visual" &&
                    a.sourceName.StartsWith("Подношение",StringComparison.Ordinal)).OrderBy(a=>a.sourceName,StringComparer.Ordinal)
                    .Select(a=>a.gameObject).ToArray();
            }
            ChestPlacement.Place(map, originalChests);
            WorldAuthor.Bake(map.gameObject, "Floor" + map.floor);
        }
    }
}
