using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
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
            Directory.CreateDirectory("Assets/Artifacts");
            AssetDatabase.Refresh();
            Character("Wayfarer","Cat");
            Character("Watcher","Enemy");
            var model = Asset<GameObject>("Assets/MeowArt/Models/Relics.fbx");
            for (int id=1; id<=6; id++)
            {
                string name = "Relic" + id;
                var mesh = model.GetComponentsInChildren<MeshFilter>(true).Single(m => m.name == name);
                var root = new GameObject(name);
                var detail = Object.Instantiate(mesh.gameObject,root.transform,false);
                // FBX mesh coordinates can have a converted local basis. Preserve its imported world rotation/scale.
                detail.transform.SetLocalPositionAndRotation(Vector3.zero,mesh.transform.rotation);
                detail.transform.localScale = mesh.transform.lossyScale;
                var hit = root.AddComponent<SphereCollider>();
                hit.radius = .23f;
                hit.isTrigger = true;
                var station = root.AddComponent<Station>();
                station.kind = id == 6 ? StationKind.Key : StationKind.Part;
                station.index = id;
                SavePrefab(root,"Assets/Artifacts/" + name + ".prefab");
            }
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

        internal static void BuildChest()
        {
            var chest = new GameObject("ExpeditionChest");
            var body = chest.transform;
            void Board(string name, Transform parent, Vector3 center, Vector3 size, string material)
                => Shape(name, PrimitiveType.Cube, parent, center, size, material, false);

            Board("Floor", body, new Vector3(0,.08f,0), new Vector3(1.06f,.12f,.72f), "Pine");
            foreach (int side in new[] { -1, 1 })
            {
                Board("End panel", body, new Vector3(side*.496f,.30f,0), new Vector3(.068f,.40f,.69f), "Leather");
                Board("Long panel", body, new Vector3(0,.30f,side*.337f), new Vector3(.94f,.40f,.054f), "Pine");
                Board("Protective rim", body, new Vector3(0,.485f,side*.357f), new Vector3(1.06f,.04f,.028f), "Copper");
                foreach (int band in new[] { -1, 1 })
                    Board("Iron binding", body, new Vector3(band*.34f,.285f,side*.364f),
                        new Vector3(.068f,.40f,.024f), "Oxide");
            }

            var hinge = new GameObject("Hinged lid").transform;
            hinge.SetParent(body, false);
            hinge.localPosition = new Vector3(0,.51f,.36f);
            // Five staves follow an elliptical arch between the front lip and the hinge.
            Vector3 Edge(int i)
            {
                float angle = Mathf.Lerp(-Mathf.PI*.5f, Mathf.PI*.5f, i/5f);
                return new Vector3(0,.165f*Mathf.Cos(angle),.36f*Mathf.Sin(angle)-.36f);
            }
            for (int i = 0; i < 5; i++)
            {
                var a = Edge(i);
                var b = Edge(i+1);
                var rotation = Quaternion.Euler(-Mathf.Atan2(b.y-a.y,b.z-a.z)*Mathf.Rad2Deg,0,0);
                var center = (a+b)*.5f;
                float depth = Vector3.Distance(a,b);
                var stave = Shape("Lid stave", PrimitiveType.Cube, hinge, center,
                    new Vector3(1.07f,.046f,depth+.005f), "Pine", false);
                stave.transform.localRotation = rotation;
                foreach (int side in new[] { -1, 1 })
                {
                    var strap = Shape("Lid binding", PrimitiveType.Cube, hinge,
                        center + Vector3.right*(side*.34f) + rotation*Vector3.up*.028f,
                        new Vector3(.07f,.018f,depth+.01f), "Oxide", false);
                    strap.transform.localRotation = rotation;
                }
            }
            Board("Lock plate", hinge, new Vector3(0,-.025f,-.738f), new Vector3(.105f,.145f,.026f), "Brass");
            Board("Keyhole", hinge, new Vector3(0,-.047f,-.754f), new Vector3(.021f,.039f,.009f), "Ink");
            var collider = chest.AddComponent<BoxCollider>();
            collider.center = new Vector3(0,.325f,0);
            collider.size = new Vector3(1.09f,.65f,.77f);
            chest.AddComponent<Station>().kind = StationKind.Chest;
            chest.AddComponent<ExpeditionChest>().lid = hinge;
            if (!AssetDatabase.IsValidFolder(Fixtures + "/Resources")) AssetDatabase.CreateFolder(Fixtures, "Resources");
            SavePrefab(chest, Fixtures + "/Resources/ExpeditionChest.prefab");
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

        private static void Character(string modelName,string prefabName)
        {
            string path = "Assets/MeowArt/Models/" + modelName + ".fbx";
            var clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .Where(c=>!c.name.StartsWith("__",StringComparison.Ordinal)).ToArray();
            string controllerPath = Cast + "/" + prefabName + ".controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (!controller) controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            var machine = controller.layers[0].stateMachine;
            foreach (var clip in clips)
            {
                string name = clip.name.Split('|').Last();
                var state = machine.states.Select(c=>c.state).FirstOrDefault(s=>s.name==name) ?? machine.AddState(name);
                state.motion = clip;
                if (name=="Idle") machine.defaultState = state;
            }
            var root = new GameObject(prefabName);
            var visual = Place(path,Vector3.zero,root.transform);
            var animator = visual.GetComponent<Animator>();
            if (!animator) animator = visual.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.runtimeAnimatorController = controller;
            SavePrefab(root,Cast+"/"+prefabName+".prefab");
        }
    }
}
