using System;
using System.Collections.Generic;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using static MeowDeep.EditorTools.JamAssets;

namespace MeowDeep.EditorTools
{
    internal static class WorldAuthor
    {
        // Rebuild only Lobby from the artist prefab, keeping the scene and navigation GUIDs.
        public static void RebuildLobby()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            Lobby();
            if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, JamProject.ScenePath("Lobby")))
                throw new InvalidOperationException("Could not save Lobby.");
        }

        internal static Transform GuildHall(Transform parent = null)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.49f, .36f, .25f);
            RenderSettings.ambientEquatorColor = new Color(.38f, .27f, .18f);
            RenderSettings.ambientGroundColor = new Color(.23f, .16f, .11f);
            return Place("Assets/MeowdeepLobby/MeowdeepLobby.prefab", Vector3.zero, parent).transform;
        }

        internal static void Lobby()
        {
            var root = new GameObject("Зал ночной гильдии");
            var map = root.AddComponent<WorldMap>();
            var art = GuildHall(root.transform);
            Transform Marker(string name) => art.Find("InteractionPoints/Interact_" + name);
            void StationOn(string name, StationKind kind) => art.Find(name).gameObject.AddComponent<Station>().kind = kind;
            var pads = Enumerable.Range(1, 6).Select(i => art.Find($"SpawnPoints/Spawn_Player_{i:00}")).ToArray();
            map.spawns = pads.Select(pad => pad.position + Vector3.up * .025f).ToArray();
            map.lobbySpawnYaw = pads[0].eulerAngles.y;
            map.shop = Marker("Shop").position;
            map.color = Marker("Wardrobe").position;
            map.slots = Marker("RunSettings").position;
            map.exit = Marker("LevelStart").position;
            map.lobbyDoor = art.Find("Door");
            StationOn("Door", StationKind.Departure);
            StationOn("Colliders/Furniture_55", StationKind.Shop);
            StationOn("Colliders/Furniture_94", StationKind.Slots);
            StationOn("Colliders/Furniture_83", StationKind.Color);
            // The wardrobe also responds when looking back at its interaction area from the aisle.
            var wardrobe = Marker("Wardrobe");
            var zone = wardrobe.gameObject.AddComponent<BoxCollider>();
            zone.isTrigger = true;
            zone.size = new Vector3(2.3f, 1.1f, 2.3f);
            zone.center = Vector3.up * .55f;
            wardrobe.gameObject.AddComponent<Station>().kind = StationKind.Color;
            ConfigureMirror(art, root.transform);
            PlaceLobbyParkour(map, art);
            Bake(root, "Lobby");
            var camera = JamProject.CameraAt(map.spawns[0] + Vector3.up, map.exit + Vector3.up);
            GameplayLighting.Configure(root.transform, camera);
        }

        // Patch the saved guild hall in place so the lobby's authored overrides keep their file IDs.
        public static void InstallLobbyParkour()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(JamProject.ScenePath("Lobby"));
            var map = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<WorldMap>()).Single();
            PlaceLobbyParkour(map, map.lobbyDoor.parent);
            Bake(map.gameObject, "Lobby");
            if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("Could not save the lobby parkour.");
        }

        static void PlaceLobbyParkour(WorldMap map, Transform art)
        {
            var stand = art.Find("Colliders/ScratchPostBase");
            if (!stand) throw new InvalidOperationException("The guild hall is missing the scratch post base.");
            map.scratchPost = stand;
            var baseBox = stand.GetComponent<BoxCollider>();
            baseBox.center = Vector3.down * .05f;
            baseBox.size = new Vector3(baseBox.size.x, .18f, baseBox.size.z);
            PrefabUtility.RecordPrefabInstancePropertyModifications(baseBox);

            // Top and underside of each circular cushion in SM_Play, from the artist's exported mesh.
            var tiers = new[]
            {
                (x: -3.968f, z: 1.804f, under: .769f, top: .961f, diameter: .85f),
                (x: -4.453f, z: 2.768f, under: 1.209f, top: 1.401f, diameter: .91f),
                (x: -5.152f, z: 1.965f, under: 1.849f, top: 2.041f, diameter: 1.05f)
            };
            var previous = map.transform.Find("Scratch post collision");
            if (previous) UnityEngine.Object.DestroyImmediate(previous.gameObject);
            var physics = new GameObject("Scratch post collision").transform;
            physics.SetParent(map.transform, false);
            for (int i = 0; i < tiers.Length; i++)
            {
                var tier = tiers[i];
                var board = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                board.name = "Scratch post tier " + (i + 1);
                board.transform.SetParent(physics, false);
                board.transform.position = new Vector3(tier.x, (tier.under + tier.top) * .5f, tier.z);
                board.transform.localScale = new Vector3(tier.diameter, (tier.top - tier.under) * .5f, tier.diameter);
                var filter = board.GetComponent<MeshFilter>();
                var surface = filter.sharedMesh;
                UnityEngine.Object.DestroyImmediate(board.GetComponent<Collider>());
                UnityEngine.Object.DestroyImmediate(board.GetComponent<MeshRenderer>());
                UnityEngine.Object.DestroyImmediate(filter);
                board.AddComponent<MeshCollider>().sharedMesh = surface;

                var post = new GameObject("Scratch post support " + (i + 1));
                post.transform.SetParent(physics, false);
                post.transform.position = new Vector3(tier.x, (tier.under + .18f) * .5f, tier.z);
                var stem = post.AddComponent<CapsuleCollider>();
                stem.radius = .18f;
                stem.height = tier.under - .18f;
            }
        }

        static void ConfigureMirror(Transform art, Transform parent)
        {
            var glass = art.Find("Geometry/SM_MirrorGlass").GetComponent<MeshRenderer>();
            // The artist mounted this upright pane flush with the east wall.
            var bounds = glass.bounds;
            if (bounds.size.x >= Mathf.Min(bounds.size.y, bounds.size.z) * .1f)
                throw new InvalidOperationException("Expected the wardrobe glass on the east wall.");
            var mirror = new GameObject("Wardrobe mirror").AddComponent<LobbyMirror>();
            mirror.transform.SetParent(parent, false);
            mirror.transform.SetPositionAndRotation(bounds.center - Vector3.right * bounds.extents.x,
                Quaternion.LookRotation(Vector3.left, Vector3.up));
            mirror.size = new Vector2(bounds.size.z, bounds.size.y);
            mirror.glass = glass;
            mirror.shader = Asset<Shader>("Assets/MeowDeep/World/LobbyMirror.shader");
        }

        internal static void Floor(int n)
        {
            string name = "Floor"+n;
            var root = new GameObject(name+" interior");
            var map = root.AddComponent<WorldMap>();
            var visuals = root.AddComponent<WorldDisplay>();
            map.floor = n;
            var layout = Place($"Assets/Rooms/Floor{n}/Layout.prefab",Vector3.zero,root.transform);
            ArtistFloors.Configure(map,layout);
            root.AddComponent<DungeonLighting>();
            var atmosphere = root.AddComponent<FloorAtmosphere>();
            Volume fog = null;
            if (n == 1)
            {
                atmosphere.fogDensity = .064f;
                var atmosphereSettings = new SerializedObject(atmosphere);
                atmosphereSettings.FindProperty("mistHeight").floatValue = 1.1f;
                atmosphereSettings.FindProperty("mistColor").colorValue = new Color(.242991269f, .298993558f, .3160377f);
                atmosphereSettings.ApplyModifiedPropertiesWithoutUndo();
                var fogProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/Floor1Fog.asset");
                if (!fogProfile) throw new System.IO.FileNotFoundException("Missing the Floor1 fog profile.");
                fog = new GameObject("Floor1 Fog").AddComponent<Volume>();
                fog.transform.SetParent(root.transform, false);
                fog.isGlobal = true;
                fog.sharedProfile = fogProfile;
            }
            visuals.socketLamps = Array.Empty<Renderer>();
            visuals.items = new GameObject[6];
            for(int id=1;id<=6;id++)
            {
                var view = Place("Assets/Artifacts/Relic"+id+".prefab",id==6?map.key:map.parts[id-1],root.transform);
                visuals.items[id-1]=view;
                view.SetActive(false);
            }
            var camera = JamProject.CameraAt(map.spawns[0]+Vector3.up,map.parts[Math.Min(4,n-1)]);
            ConfigureFloorEnvironment(n, camera);
            GameplayLighting.Configure(root.transform, camera, fog, GameplayLighting.FloorAmbientMultiplier(n),
                GameplayLighting.DungeonProfilePath);
            GameplayLighting.ConfigurePointLights(root.transform, bluePalette: n == 3);
            if (n == 1)
                AddFloor1Spotlight(root.transform, camera.transform);
        }

        static void ConfigureFloorEnvironment(int floor, Camera camera)
        {
            const string folder = "Assets/MeowArt/Skyboxes/";
            RenderSettings.skybox = Asset<Material>(folder + "Moonless Golf.mat");
            RenderSettings.customReflectionTexture = null;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            if (floor >= 1 && floor <= 5)
            {
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = floor switch
                {
                    1 => new Color(.37f, .275f, .194f),
                    2 => new Color(.325f, .247f, .17f),
                    3 => new Color(.13f, .18f, .28f),
                    5 => new Color(.19f, .135f, .095f),
                    _ => new Color(.13f, .20f, .115f)
                };
            }
            camera.clearFlags = CameraClearFlags.Skybox;
            RenderSettings.fog = floor > 1;
            if (RenderSettings.fog)
            {
                RenderSettings.fogMode = FogMode.ExponentialSquared;
                RenderSettings.fogDensity = .019f;
                RenderSettings.fogColor = floor switch
                {
                    2 => new Color(.0966f, .092f, .1081f),
                    3 => new Color(.0805f, .1104f, .0989f),
                    4 => new Color(.069f, .1035f, .1127f),
                    _ => new Color(.0989f, .092f, .092f),
                };
            }
        }

        static void AddFloor1Spotlight(Transform parent, Transform camera)
        {
            var forward = Vector3.ProjectOnPlane(camera.forward, Vector3.up).normalized;
            var entrance = camera.position;
            var light = JamProject.Lamp("Floor1 Passage Spotlight", LightType.Spot,
                entrance + Vector3.up * 1.4f, new Color(.79f, .88f, 1f), 4f, 8f);
            light.transform.SetParent(parent, true);
            light.transform.rotation = Quaternion.LookRotation(forward * 4f - Vector3.up * 1.8f);
            light.spotAngle = 45f;
            light.innerSpotAngle = 26f;
            light.shadows = LightShadows.Soft;
        }

        internal static void Bake(GameObject root,string name)
        {
            Physics.SyncTransforms();
            var shapes=new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(root.transform,Physics.AllLayers,NavMeshCollectGeometry.PhysicsColliders,0,new List<NavMeshBuildMarkup>(),shapes);
            // Doors, loose props and the turning bridge of a puzzle move, so they are no ground for the watchers.
            shapes.RemoveAll(s=>s.component is Collider hit && (hit.isTrigger || hit.GetComponentInParent<FloorDoor>() ||
                hit.GetComponentInParent<PhysicsProp>() || hit.GetComponentInParent<PuzzleBridge>()));
            // The low sill faces of the merged Barracks wall cores rasterize across doorways.
            // The individual wall and arch colliders still define the openings in the bake.
            if (name == "Floor5")
                shapes.RemoveAll(source => source.component && source.component.name == "F05_static_0884");
            int water=LayerMask.NameToLayer("Water");
            for(int i=0;i<shapes.Count;i++)
            {
                var s=shapes[i];
                if (!s.component) continue;
                var modifier = s.component.GetComponent<NavMeshModifier>();
                if (modifier && modifier.overrideArea) s.area = modifier.area;
                if (s.component.gameObject.layer == water) s.area = NavMesh.GetAreaFromName("Not Walkable");
                shapes[i] = s;
            }
            // Nor is the floor of a puzzle chasm: a thin unwalkable slab over its floor. A bank or island standing in
            // the chasm rises above the slab, so its top stays walkable.
            foreach (var pit in root.GetComponentsInChildren<PuzzlePit>())
            {
                var box = pit.GetComponent<BoxCollider>();
                var size = Vector3.Scale(box.size, pit.transform.lossyScale);
                var bottom = pit.transform.TransformPoint(box.center - Vector3.up * box.size.y * .5f);
                float slab = Mathf.Min(size.y, .55f);
                shapes.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(bottom + pit.transform.up * slab * .5f, pit.transform.rotation, Vector3.one),
                    size = new Vector3(size.x, slab, size.z),
                    area = NavMesh.GetAreaFromName("Not Walkable")
                });
            }
            var bounds=new Bounds(root.transform.position,Vector3.zero);
            foreach (var collider in root.GetComponentsInChildren<Collider>())
                if (collider.enabled && !collider.isTrigger) bounds.Encapsulate(collider.bounds);
            bounds.Expand(1f);
            var settings=NavMesh.GetSettingsByIndex(0);
            settings.agentRadius=.50f; settings.agentHeight=1.8f; settings.agentClimb=.22f;
            settings.overrideVoxelSize=true; settings.voxelSize=.09f;
            string path=Root+"/Navigation/"+name+".asset";
            var data=AssetDatabase.LoadAssetAtPath<NavMeshData>(path);
            if (!data) { data=new NavMeshData(settings.agentTypeID); AssetDatabase.CreateAsset(data,path); }
            if (!NavMeshBuilder.UpdateNavMeshData(data,settings,shapes,bounds))
                throw new InvalidOperationException("Navigation bake failed: "+name);
            EditorUtility.SetDirty(data);
            var surface=root.GetComponent<NavMeshSurface>();
            if (!surface) surface=root.AddComponent<NavMeshSurface>();
            surface.RemoveData();
            surface.navMeshData=data;
            if (surface.isActiveAndEnabled) surface.AddData();
            EditorUtility.SetDirty(surface);
            AssetDatabase.SaveAssetIfDirty(data);
        }
    }
}
