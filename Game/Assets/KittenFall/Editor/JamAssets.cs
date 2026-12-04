using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MeowDeep.EditorTools
{
    internal static class JamAssets
    {
        internal const string Root = "Assets/KittenFall";
        internal const string Fixtures = "Assets/Environment/Fixtures";
        internal const string Cast = "Assets/Characters/Resources/MeowDeep";
        internal static Material Mat(string name) =>
            AssetDatabase.LoadAssetAtPath<Material>("Assets/MeowArt/Materials/" + name + ".mat")
            ?? throw new FileNotFoundException(name);

        internal static T Asset<T>(string path) where T : Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new FileNotFoundException(path);

        internal static GameObject Place(string path, Vector3 position, Transform parent = null)
        {
            var obj = (GameObject)PrefabUtility.InstantiatePrefab(Asset<GameObject>(path),parent);
            obj.transform.localPosition = position;
            return obj;
        }

        internal static GameObject Shape(string name, PrimitiveType primitive, Transform parent,
            Vector3 pos, Vector3 dims, string material, bool solid = true)
        {
            var obj = GameObject.CreatePrimitive(primitive);
            obj.name = name;
            obj.transform.SetParent(parent,false);
            obj.transform.localPosition = pos;
            obj.transform.localScale = dims;
            obj.GetComponent<Renderer>().sharedMaterial = Mat(material);
            var primitiveCollider = obj.GetComponent<Collider>();
            if (!solid) Object.DestroyImmediate(primitiveCollider);
            else if (primitive == PrimitiveType.Cylinder)
            {
                // A capsule's round caps cannot flatten to match the plinth's thin disk.
                // Match the stationary fixture mesh so a crouched cat can aim across the rim.
                Object.DestroyImmediate(primitiveCollider);
                obj.AddComponent<MeshCollider>().sharedMesh = obj.GetComponent<MeshFilter>().sharedMesh;
            }
            return obj;
        }

        internal static void SavePrefab(GameObject root, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (!PrefabUtility.SaveAsPrefabAsset(root, path))
                throw new IOException("Could not author " + path);
            Object.DestroyImmediate(root);
        }

        internal static void Build()
        {
            Directory.CreateDirectory(Cast);
            Directory.CreateDirectory(Fixtures);
            AssetDatabase.Refresh();
            CatAssets.Build();
            BuildRelics();
            MakeStand("Cradle",false);
            MakeStand("Receiver",true);
            var socket = new GameObject("Socket");
            Shape("Foot",PrimitiveType.Cylinder,socket.transform,new Vector3(0,.16f,0),new Vector3(.66f,.16f,.66f),"Slate");
            Shape("Indicator",PrimitiveType.Cylinder,socket.transform,new Vector3(0,.34f,0),new Vector3(.50f,.035f,.50f),"Brass");
            socket.AddComponent<Station>().kind = StationKind.Socket;
            SavePrefab(socket,Fixtures+"/Socket.prefab");
            var lift = new GameObject("Lift");
            Shape("Lift deck",PrimitiveType.Cube,lift.transform,new Vector3(0,.05f,0),new Vector3(2.7f,.10f,2.7f),"Mica");
            Shape("Indicator",PrimitiveType.Cylinder,lift.transform,new Vector3(0,.107f,0),new Vector3(2.28f,.008f,2.28f),"Brass",false);
            lift.AddComponent<Station>().kind = StationKind.Exit;
            SavePrefab(lift, Fixtures + "/Lift.prefab");
            BuildChest();
        }

        // These are the original loose-body bounds, before LooseItems applies its contact margin.
        // Their heights also keep the grip and the clearance above each pedestal consistent.
        static readonly (string model, Vector3 body)[] Relics = {
            ("Furnace", new Vector3(.33165526f, .36837587f, .33165523f)),
            ("Bell", new Vector3(.328f, .38980296f, .328f)),
            ("Jester", new Vector3(.296f, .3709261f, .14244747f)),
            ("Anchor", new Vector3(.358f, .3647291f, .35799995f)),
            ("Eye", new Vector3(.224f, .26299998f, .3057265f)),
            ("FinalKey", new Vector3(.2078748f, .39099994f, .04374864f))
        };

        public static void BuildRelics()
        {
            const string folder = "Assets/Artifacts";
            Directory.CreateDirectory(folder);
            for (int i = 0; i < Relics.Length; i++)
            {
                var (name, size) = Relics[i];
                bool key = i == 5;
                string path = key ? "Assets/MeowArt/Models/FinalKey.fbx" : $"Assets/MeowdeepArtifacts/{name}/{name}.fbx";
                var model = Asset<GameObject>(path);
                var root = new GameObject("Relic" + (i + 1));
                try
                {
                    var hit = root.AddComponent<SphereCollider>();
                    hit.radius = .23f;
                    hit.isTrigger = true;
                    var station = root.AddComponent<Station>();
                    station.kind = key ? StationKind.Key : StationKind.Part;
                    station.index = i + 1;
                    var body = root.AddComponent<BoxCollider>();
                    body.enabled = false;
                    body.size = size;

                    var visual = new GameObject("Visual").transform;
                    visual.SetParent(root.transform, false);
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, visual);
                    var bounds = instance.GetComponentsInChildren<MeshRenderer>(true).Single().bounds;
                    float scale = size.y / bounds.size.y;
                    // The artist models face +Z. In the paws their front faces the player's camera.
                    visual.localRotation = key ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
                    visual.localScale = Vector3.one * scale;
                    visual.localPosition = visual.localRotation * (-bounds.center * scale);

                    if (!PrefabUtility.SaveAsPrefabAsset(root, $"{folder}/{root.name}.prefab"))
                        throw new IOException("Could not author " + root.name);
                }
                finally { Object.DestroyImmediate(root); }
            }
        }

        internal static void BuildChest()
        {
            var model = Asset<GameObject>("Assets/MeowArt/Models/ExpeditionChest.fbx");
            var chest = new GameObject("ExpeditionChest");
            var meshes = model.GetComponentsInChildren<MeshFilter>();
            var markers = model.GetComponentsInChildren<Transform>();
            var hinge = new GameObject("Hinged lid").transform;
            hinge.SetParent(chest.transform, false);
            hinge.localPosition = meshes.Single(mesh => mesh.name == "ChestLid").transform.position;
            var contents = new GameObject("Contents").transform;
            contents.SetParent(chest.transform, false);
            contents.localPosition = markers.Single(t => t.name == "ChestContents").position;
            foreach (var mesh in meshes)
            {
                bool moving = mesh.name.StartsWith("ChestLid", StringComparison.Ordinal);
                var parent = moving ? hinge : chest.transform;
                var visual = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
                visual.transform.SetParent(parent, false);
                visual.transform.localPosition = mesh.transform.position - (moving ? hinge.localPosition : Vector3.zero);
                visual.transform.localRotation = mesh.transform.rotation;
                visual.transform.localScale = mesh.transform.lossyScale;
                visual.GetComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                visual.GetComponent<MeshRenderer>().sharedMaterials = mesh.GetComponent<MeshRenderer>().sharedMaterials;
            }
            var collider = chest.AddComponent<BoxCollider>();
            collider.center = new Vector3(0, .34f, 0);
            collider.size = new Vector3(.94f, .68f, .75f);
            chest.AddComponent<Station>().kind = StationKind.Chest;
            var fixture = chest.AddComponent<ExpeditionChest>();
            fixture.lid = hinge;
            fixture.contents = contents;
            var hingeAxis = (markers.Single(t => t.name == "ChestHingeRight").position - hinge.localPosition).normalized;
            var towardFront = contents.localPosition - hinge.localPosition;
            fixture.hingeAxis = Vector3.Cross(hingeAxis, towardFront).y < 0 ? -hingeAxis : hingeAxis;
            SavePrefab(chest, ChestPlacement.Prefab);
        }

        private static void MakeStand(string name, bool receiver)
        {
            var stand = new GameObject(name);
            Shape("Shoe",PrimitiveType.Cylinder,stand.transform,new Vector3(0,.09f,0),new Vector3(.70f,.09f,.70f),"Slate");
            Shape("Stem",PrimitiveType.Cylinder,stand.transform,new Vector3(0,.43f,0),new Vector3(.33f,.29f,.33f),"Copper");
            Shape("Plinth",PrimitiveType.Cylinder,stand.transform,new Vector3(0,.72f,0),new Vector3(.62f,.055f,.62f),"Cream");
            if (receiver)
            {
                Shape("Halo",PrimitiveType.Cylinder,stand.transform,new Vector3(0,.815f,0),new Vector3(.45f,.04f,.45f),"Glass");
                stand.AddComponent<Station>().kind=StationKind.HandIn;
            }
            SavePrefab(stand,Fixtures+"/"+name+".prefab");
        }
    }
}
