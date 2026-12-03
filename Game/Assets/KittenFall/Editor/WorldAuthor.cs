using System;
using System.Collections.Generic;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static MeowDeep.EditorTools.JamAssets;

namespace MeowDeep.EditorTools
{
    internal static class WorldAuthor
    {
        internal static void Lobby()
        {
            JamProject.Daylight();
            var root = new GameObject("Departure hall");
            var map = root.AddComponent<WorldMap>();
            map.floor=0;
            var group = root.transform;
            Shape("Terrazzo",PrimitiveType.Cube,group,new Vector3(0,-.22f,0),new Vector3(28,.44f,20),"Chalk");
            // The brass lines run flush with the floor and indicate the paths from the spawn pads.
            for (int i=-2;i<=2;i++)
                Shape("Inlay",PrimitiveType.Cube,group,new Vector3(0,.001f,i*4),new Vector3(27,.002f,.035f),"Brass",false);
            Border(group,new Vector3(0,2,10),new Vector3(28,4,.3f));
            Border(group,new Vector3(0,2,-10),new Vector3(28,4,.3f));
            Border(group,new Vector3(14,2,0),new Vector3(.3f,4,20));
            Border(group,new Vector3(-14,2,0),new Vector3(.3f,4,20));
            map.spawns = new Vector3[6];
            for(int i=0;i<6;i++)
            {
                var p=new Vector3(-11+i%3*2.6f,.10f,6-i/3*2.6f);
                map.spawns[i] = p+Vector3.up*.12f;
                Shape("Spawn pad "+(i+1),PrimitiveType.Cube,group,p,new Vector3(2.25f,.20f,2.25f),"Paper");
                Shape("Brass roundel",PrimitiveType.Cylinder,group,p+Vector3.up*.102f,new Vector3(.75f,.004f,.75f),"Brass",false);
            }
            // Placeholder shop stand. The run starts from the desk with everyone in the lobby.
            map.shop = new Vector3(9,.56f,5);
            var shop = Shape("Shop stand",PrimitiveType.Cube,group,map.shop,Vector3.one*1.12f,"Brass");
            shop.AddComponent<Station>().kind = StationKind.Shop;
            Inscription(group,new Vector3(9,1.39f,5),"МАГАЗИН", .12f);
            map.slots = new Vector3(10,.65f,-5.3f);
            var desk = Shape("Run desk",PrimitiveType.Cube,group,map.slots,new Vector3(1.9f,1.28f,1.05f),"Slate");
            desk.AddComponent<Station>().kind=StationKind.Slots;
            for(int i=-1;i<=1;i++)
                Shape("Slot lamp",PrimitiveType.Cylinder,desk.transform,new Vector3(i*.24f,.52f,0),new Vector3(.09f,.025f,.18f),"Glass",false);
            Inscription(group,new Vector3(10,1.57f,-5.3f),"ЖУРНАЛ ЗАБЕГОВ", .085f);
            map.color = new Vector3(-10,.02f,-6);
            var swatch = Shape("Fur color",PrimitiveType.Cube,group,map.color,new Vector3(3,.08f,3),"Ink");
            swatch.AddComponent<Station>().kind = StationKind.Color;
            Shape("Spare platform",PrimitiveType.Cube,group,new Vector3(.3f,.11f,-4.6f),new Vector3(7,.22f,5),"Paper");
            // A loose test cube to try picking up, dropping and throwing, ahead of the spawn pads.
            map.testCube = new Vector3(-3.4f,0,4.7f);
            Bake(root,"Lobby");
            // Crates move, so they stay out of the navigation bake.
            ReachAssets.Stock("Lobby");
            JamProject.CameraAt(map.spawns[0]+Vector3.up, map.shop);
        }

        static void Inscription(Transform group,Vector3 at,string value,float scale)
        {
            var go = new GameObject(value);
            go.transform.SetParent(group,false);
            go.transform.position = at;
            go.transform.rotation = Quaternion.Euler(0,90,0);
            var label=go.AddComponent<TextMesh>();
            label.text=value; label.fontSize=80; label.characterSize=scale;
            label.anchor=TextAnchor.MiddleCenter; label.alignment=TextAlignment.Center;
            label.color=new Color(.18f,.16f,.135f);
        }

        static void Border(Transform parent,Vector3 center,Vector3 size)
        {
            var boundary = new GameObject("Boundary");
            boundary.transform.SetParent(parent,false);
            boundary.transform.position=center;
            boundary.AddComponent<BoxCollider>().size=size;
        }

        internal static void Floor(int n)
        {
            bool lab = n==6;
            string name = lab ? "Lab" : "Floor"+n;
            var root = new GameObject(name+" interior");
            var map = root.AddComponent<WorldMap>();
            var visuals = root.AddComponent<WorldDisplay>();
            map.floor = n;
            if (lab)
            {
                Place(StageLayouts.LabPath,Vector3.zero,root.transform);
                map.spawns = StageKits.Spawns;
                map.parts = Enumerable.Repeat(StageKits.LocalPart,5).ToArray();
                map.handIn = StageKits.HandIn; map.exit = StageKits.Exit; map.key = StageKits.Key;
                map.enemy = StageKits.Enemy; map.patrol = StageKits.Patrol;
                map.sockets = StageKits.Sockets;
                Array.Copy(StageKits.ReturnedParts,map.parts,4);
                JamProject.Daylight();
            }
            else
            {
                var layout = Place($"Assets/Rooms/Floor{n}/Layout.prefab",Vector3.zero,root.transform);
                ArtistFloors.Configure(map,layout);
                var atmosphere = root.AddComponent<FloorAtmosphere>();
                if (n == 1)
                {
                    var fogProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/Floor1Fog.asset");
                    if (!fogProfile) throw new System.IO.FileNotFoundException("Missing the Floor1 fog profile.");
                    atmosphere.useLegacyFog = false;
                    atmosphere.useProceduralSky = false;
                    atmosphere.fogDensity = .122f;
                    var atmosphereSettings = new SerializedObject(atmosphere);
                    atmosphereSettings.FindProperty("mistHeight").floatValue = 1.1f;
                    atmosphereSettings.ApplyModifiedPropertiesWithoutUndo();
                    var fog = new GameObject("Floor1 Fog").AddComponent<Volume>();
                    fog.transform.SetParent(root.transform, false);
                    fog.isGlobal = true;
                    fog.sharedProfile = fogProfile;
                }
            }
            if (lab)
            {
                var fixtureRoot = new GameObject("Fixtures").transform;
                fixtureRoot.SetParent(root.transform,false);
                foreach (var p in map.parts.Distinct())
                    Place(Fixtures+"/Cradle.prefab",Ground(p),fixtureRoot);
                Place(Fixtures+"/Receiver.prefab",Ground(map.handIn),fixtureRoot);
                var lift=Place(Fixtures+"/Lift.prefab",Ground(map.exit),fixtureRoot);
                visuals.exitLamp=lift.transform.Find("Indicator").GetComponent<Renderer>();
                visuals.openMaterial=Mat("Glass"); visuals.closedMaterial=Mat("Brass");
                visuals.socketLamps=new Renderer[map.sockets.Length];
                for(int i=0;i<map.sockets.Length;i++)
                {
                    var socket = Place(Fixtures+"/Socket.prefab",Ground(map.sockets[i]),fixtureRoot);
                    socket.GetComponent<Station>().index=i;
                    visuals.socketLamps[i]=socket.transform.Find("Indicator").GetComponent<Renderer>();
                }
                if (n>=5) Place(Fixtures+"/Cradle.prefab",Ground(map.key),fixtureRoot);
            }
            else visuals.socketLamps = Array.Empty<Renderer>();
            if (lab) Bake(root,name);
            visuals.items = new GameObject[6];
            for(int id=1;id<=6;id++)
            {
                var view = Place("Assets/Artifacts/Relic"+id+".prefab",id==6?map.key:map.parts[id-1],root.transform);
                visuals.items[id-1]=view;
                view.SetActive(false);
            }
            if (lab) ReachAssets.Stock("Lab");
            var camera = JamProject.CameraAt(map.spawns[0]+Vector3.up,map.parts[Math.Min(4,n-1)]);
            if (n == 1)
            {
                camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
                ConfigureFloor1Sky(camera);
                AddFloor1Spotlight(root.transform, camera.transform);
            }
        }

        static void ConfigureFloor1Sky(Camera camera)
        {
            const string folder = "Assets/MeowArt/Skyboxes/";
            RenderSettings.skybox = Asset<Material>(folder + "Moonless Golf.mat");
            RenderSettings.customReflectionTexture = Asset<Cubemap>(folder + "moonless_golf_1k.hdr");
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            camera.clearFlags = CameraClearFlags.Skybox;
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
            var scattering = light.gameObject.AddComponent<VolumetricAdditionalLight>();
            scattering.Scattering = 2f;
        }

        static Vector3 Ground(Vector3 p) => new Vector3(p.x,0,p.z);

        internal static void Bake(GameObject root,string name)
        {
            Physics.SyncTransforms();
            var shapes=new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(root.transform,Physics.AllLayers,NavMeshCollectGeometry.PhysicsColliders,0,new List<NavMeshBuildMarkup>(),shapes);
            shapes.RemoveAll(s=>s.component is Collider hit && (hit.isTrigger || hit.GetComponentInParent<FloorDoor>() || hit.GetComponentInParent<PhysicsProp>()));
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
