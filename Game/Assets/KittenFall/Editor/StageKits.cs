#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MeowDeep.EditorTools
{
    // Stage coordinates are in metres, measured at the top of the tiles.
    public static class StageKits
    {
        public static readonly Vector3 LocalPart = new Vector3(0f, .95f, 1.7f);
        public static readonly Vector3 HandIn = new Vector3(10f, .9f, 2.5f);
        public static readonly Vector3 Exit = new Vector3(10f, .15f, -2.5f);
        public static readonly Vector3 Enemy = new Vector3(-1f, 0f, -3.8f);
        public static readonly Vector3 Key = new Vector3(10f, .95f, 0f);
        public static readonly Vector3[] Spawns =
        {
            new Vector3(-11.6f, .03f, -2), new Vector3(-10, .03f, -2), new Vector3(-8.4f, .03f, -2),
            new Vector3(-11.6f, .03f, 2), new Vector3(-10, .03f, 2), new Vector3(-8.4f, .03f, 2)
        };
        public static readonly Vector3[] ReturnedParts =
        {
            new Vector3(5, .95f, -3), new Vector3(5, .95f, -1),
            new Vector3(5, .95f, 1), new Vector3(5, .95f, 3)
        };
        public static readonly Vector3[] Sockets =
        {
            new Vector3(7.3f, .80f, -3.6f), new Vector3(7.3f, .80f, -1.8f), new Vector3(7.3f, .80f, 0),
            new Vector3(7.3f, .80f, 1.8f), new Vector3(7.3f, .80f, 3.6f)
        };
        public static readonly Vector3[] Patrol =
        {
            Enemy, Vector3.zero, new Vector3(-4, 0, 0), new Vector3(-8, 0, .3f),
            new Vector3(-10.5f, 0, -3.5f), new Vector3(-8, 0, -1), new Vector3(-3, 0, 0),
            new Vector3(2, 0, 0), new Vector3(5.6f, 0, .0f), new Vector3(9, 0, .2f),
            new Vector3(10.8f, 0, -3.5f), new Vector3(8.2f, 0, -1.2f),
            new Vector3(4.5f, 0, .4f), new Vector3(.5f, 0, 3.3f)
        };

        static readonly string[] ModuleNames = { "Tile", "Wall", "Ceiling", "Prop", "Lamp", "Table" };
        static readonly string[] ModuleFolders = { "Floors", "Walls", "Ceilings", "Props", "Props", "Props" };
        static readonly string[] RoomNames = { "Room01-Arrival", "Room02-Gallery", "Room03-Vault" };
        static readonly float[] RoomCentres = { -9, 0, 9 };
        static readonly float[][] TileEdges =
        {
            new float[] { -14, -10, -6, -4 },
            new float[] { -4, 0, 4 },
            new float[] { 4, 6, 10, 14 }
        };
        static readonly Color[] LightColors =
        {
            new Color(1, .68f, .38f), new Color(1, .78f, .54f), new Color(.6f, .9f, .91f),
            new Color(.55f, .87f, .76f), new Color(1, .59f, .42f)
        };

        public static GameObject Build(int floor)
        {
            if (floor < 1 || floor > 5)
                throw new ArgumentOutOfRangeException(nameof(floor));
            string roomDir = $"Assets/Rooms/Floor{floor}";
            EnsureFolder(roomDir);
            var parts = BuildParts(floor);
            var rooms = new GameObject[3];
            for (int i = 0; i < rooms.Length; i++)
            {
                var room = new GameObject(RoomNames[i]);
                try
                {
                    BuildRoom(room.transform, parts, floor, i);
                    rooms[i] = Save(room, $"{roomDir}/{room.name}.prefab");
                }
                finally { Object.DestroyImmediate(room); }
            }
            var layout = new GameObject("Layout");
            try
            {
                for (int i = 0; i < rooms.Length; i++)
                    Place(rooms[i], layout.transform, RoomNames[i], new Vector3(RoomCentres[i], 0, 0));
                return Save(layout, $"{roomDir}/Layout.prefab");
            }
            finally { Object.DestroyImmediate(layout); }
        }

        static Dictionary<string, GameObject> BuildParts(int floor)
        {
            string folder = $"Assets/Environment/Floor{floor}";
            string fbx = $"Assets/Textures/Meowdeep/Meowdeep_Stage{floor:00}.fbx";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            if (!model) throw new FileNotFoundException("Stage art import missing", fbx);
            var meshes = model.GetComponentsInChildren<MeshFilter>(true);
            var parts = new Dictionary<string, GameObject>();
            for (int i = 0; i < ModuleNames.Length; i++)
            {
                string name = ModuleNames[i];
                var source = meshes.SingleOrDefault(m => m.name == name || m.sharedMesh.name == name);
                if (!source || !source.sharedMesh) throw new InvalidDataException(fbx + " has no mesh " + name);
                string dir = $"{folder}/{ModuleFolders[i]}";
                EnsureFolder(dir);
                var module = new GameObject(name);
                try
                {
                    var geometry = new GameObject("Model");
                    geometry.transform.SetParent(module.transform, false);
                    // Preserve the FBX basis, including Blender's axis conversion at its root.
                    geometry.transform.localPosition = source.transform.position;
                    geometry.transform.localRotation = source.transform.rotation;
                    geometry.transform.localScale = source.transform.lossyScale;
                    geometry.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
                    var renderer = geometry.AddComponent<MeshRenderer>();
                    renderer.sharedMaterials = source.GetComponent<MeshRenderer>().sharedMaterials;
                    AddPhysics(module, name, renderer.bounds);
                    if (name == "Lamp") AddLamp(module, floor);
                    parts.Add(name, Save(module, $"{dir}/{name}.prefab"));
                }
                finally { Object.DestroyImmediate(module); }
            }
            if (floor == 4) parts.Add("Canal", BuildCanal(folder + "/Floors"));
            return parts;
        }

        static void AddPhysics(GameObject obj, string kind, Bounds bounds)
        {
            if (kind == "Lamp") return;
            if (kind == "Table")
            {
                var roof = Box(obj, new Vector3(0, 1.045f, 0), new Vector3(2.15f, .15f, 1.2f));
                foreach (float x in new[] { -.98f, .98f })
                    foreach (float z in new[] { -.51f, .51f })
                        Box(obj, new Vector3(x, .5f, z), new Vector3(.115f, 1, .115f));
                obj.AddComponent<Hideout>().roof = roof;
                return;
            }
            Box(obj, bounds.center - obj.transform.position, bounds.size);
        }

        static BoxCollider Box(GameObject obj, Vector3 center, Vector3 size)
        {
            var box = obj.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
            return box;
        }

        static void AddLamp(GameObject module, int floor)
        {
            var bracket = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bracket.name = "Bracket";
            bracket.transform.SetParent(module.transform, false);
            bracket.transform.localPosition = new Vector3(0, .018f, .11f);
            bracket.transform.localScale = new Vector3(.38f, .045f, .50f);
            bracket.GetComponent<MeshRenderer>().sharedMaterial =
                AssetDatabase.LoadAssetAtPath<Material>("Assets/MeowArt/Materials/Brass.mat");
            Object.DestroyImmediate(bracket.GetComponent<BoxCollider>());
            var bulb = new GameObject("Light");
            bulb.transform.SetParent(module.transform, false);
            bulb.transform.localPosition = new Vector3(0, .30f, -.22f);
            var light = bulb.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 7.6f;
            light.intensity = floor == 4 ? 2.25f : 2.8f;
            light.color = LightColors[floor - 1];
            light.shadows = LightShadows.None;
        }

        static GameObject BuildCanal(string folder)
        {
            const string name = "Canal";
            string path = folder + "/CanalWater.mat";
            var water = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!water)
            {
                water = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                water.name = "CanalWater";
                AssetDatabase.CreateAsset(water, path);
            }
            water.SetColor("_BaseColor", new Color(.086f, .305f, .29f));
            water.SetFloat("_Metallic", .32f);
            water.SetFloat("_Smoothness", .89f);
            EditorUtility.SetDirty(water);
            var canal = new GameObject(name);
            try
            {
                var surface = GameObject.CreatePrimitive(PrimitiveType.Cube);
                surface.name = "Surface";
                surface.transform.SetParent(canal.transform, false);
                surface.transform.localPosition = new Vector3(0, -.135f, 0);
                surface.transform.localScale = new Vector3(1, .025f, 1);
                surface.GetComponent<MeshRenderer>().sharedMaterial = water;
                Object.DestroyImmediate(surface.GetComponent<BoxCollider>());
                var zone = Box(canal, new Vector3(0, -.20f, 0), new Vector3(1, .29f, 1));
                zone.isTrigger = true;
                canal.layer = LayerMask.NameToLayer("Water");
                canal.AddComponent<FloodWater>();
                return Save(canal, folder + "/" + name + ".prefab");
            }
            finally { Object.DestroyImmediate(canal); }
        }

        static void BuildRoom(Transform room, Dictionary<string, GameObject> parts, int floor, int index)
        {
            float origin = RoomCentres[index];
            var edges = TileEdges[index];
            for (int k = 0; k < edges.Length - 1; k++)
            {
                float width = edges[k + 1] - edges[k];
                float x = (edges[k] + edges[k + 1]) * .5f - origin;
                var scale = new Vector3(width * .25f, 1, 1);
                for (int row = 0; row < 3; row++)
                {
                    float z = -4 + 4 * row;
                    if (floor != 4 || index != 1)
                        Place(parts["Tile"], room, $"Floor {k}-{row}", new Vector3(x, 0, z), 0, scale);
                    Place(parts["Ceiling"], room, $"Ceiling {k}-{row}", new Vector3(x, 3.06f, z), 0, scale);
                }
                Place(parts["Wall"], room, $"North wall {k}", new Vector3(x, 0, 6), 0, scale);
                Place(parts["Wall"], room, $"South wall {k}", new Vector3(x, 0, -6), 180, scale);
            }
            if (floor == 4 && index == 1) CanalFloor(room, parts);
            // One side owns each interior wall. The missing middle panel makes a four metre doorway.
            for (int row = 0; row < 3; row++)
            {
                float z = -4 + 4 * row;
                if (index == 0)
                    Place(parts["Wall"], room, "West boundary " + row, new Vector3(-14 - origin, 0, z), 90);
                if (index == 2 || row != 1)
                    Place(parts["Wall"], room, "East boundary " + row,
                        new Vector3(edges[edges.Length - 1] - origin, 0, z), 90);
            }
            float tableX = index == 0 ? -8.3f : index == 1 ? .7f : 11.8f;
            Place(parts["Table"], room, "Shelter", new Vector3(tableX - origin, 0, 4.55f));

            float propX = index == 0 ? -12.15f : index == 1 ? 1.25f : 12.05f;
            Place(parts["Prop"], room, "Workstation", new Vector3(propX - origin, 0, -4.78f), floor * 7);
            if (index == 0)
                Place(parts["Prop"], room, "Supply station", new Vector3(-12.4f - origin, 0, 4.47f), 34);
            for (int i = 0; i < 2; i++)
            {
                float x = i == 0 ? -1.6f : 1.5f;
                float side = i == 0 ? 1 : -1;
                Place(parts["Lamp"], room, i == 0 ? "North lantern" : "South lantern",
                    new Vector3(x, 1.46f, side * 5.55f), i == 0 ? 0 : 180);
            }
        }

        static void CanalFloor(Transform room, Dictionary<string, GameObject> parts)
        {
            float[] edges = { -4, -3.37f, -2.20f, 2.20f, 3.37f, 4 };
            for (int i = 0; i < edges.Length - 1; i++)
            {
                float width = edges[i + 1] - edges[i];
                float x = (edges[i + 1] + edges[i]) * .5f;
                bool channel = i == 1 || i == 3;
                for (int row = 0; row < 3; row++)
                {
                    float z = row * 4 - 4;
                    var bed = Place(parts["Tile"], room, $"Canal slab {i}-{row}",
                        new Vector3(x, channel ? -.32f : 0, z), 0, new Vector3(width * .25f, 1, 1));
                    if (channel)
                    {
                        bed.layer = LayerMask.NameToLayer("Water");
                        Place(parts["Canal"], room, $"Water {i}-{row}", new Vector3(x, 0, z),
                            0, new Vector3(width, 1, 4));
                    }
                }
                if (channel)
                    Place(parts["Tile"], room, "Footbridge " + i, new Vector3(x, .075f, 0),
                        0, new Vector3(width * .25f + .09f, .40f, .60f));
            }
        }

        static GameObject Place(GameObject asset, Transform parent, string name, Vector3 pos,
            float yaw = 0, Vector3? scale = null)
        {
            var obj = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            obj.name = name;
            obj.transform.localPosition = pos;
            obj.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            obj.transform.localScale = scale ?? Vector3.one;
            return obj;
        }

        static GameObject Save(GameObject source, string path)
        {
            var saved = PrefabUtility.SaveAsPrefabAsset(source, path, out bool success);
            if (!success || !saved)
                throw new IOException("Could not author prefab " + path);
            return saved;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int cut = path.LastIndexOf('/');
            if (cut < 0) throw new InvalidDataException(path);
            string parent = path.Substring(0, cut);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(cut + 1));
        }
    }
}
#endif
