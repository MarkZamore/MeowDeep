using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Meowdeep.LobbyArt.Editor
{
    public static class LobbyBuilder
    {
        const string Root = "Assets/MeowdeepLobby";
        const string ModelPath = Root + "/MeowdeepLobby.fbx";
        const string PrefabPath = Root + "/MeowdeepLobby.prefab";

        [Serializable] class Entry
        {
            public string name;
            public float[] p, size, color;
            public float yaw, energy, range;
        }

        [Serializable] class Layout
        {
            public Entry[] markers, colliders, lights;
            public float[] doorPivot, doorCenter, doorSize, mirrorPosition;
        }

        static Vector3 V(float[] a) => new Vector3(a[0], a[1], a[2]);

        [MenuItem("Tools/Meowdeep/Build Lobby Prefab")]
        public static void Build()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            importer.globalScale = 1;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.addCollider = false;
            importer.isReadable = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.generateSecondaryUV = false;
            importer.SaveAndReimport();

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var source = AssetDatabase.LoadAssetAtPath<TextAsset>(Root + "/LobbyLayout.json");
            var layout = JsonUtility.FromJson<Layout>(source.text);
            var holder = new GameObject("MeowdeepLobby");
            try
            {
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(model);
                PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                visual.name = "Geometry";
                visual.transform.SetParent(holder.transform, false);
                var nodes = visual.GetComponentsInChildren<Transform>().ToDictionary(t => t.name);
                Vector3 origin = nodes["BasisOrigin"].position;
                Vector3 east = nodes["BasisEast"].position - origin;
                Vector3 north = nodes["BasisNorth"].position - origin;
                Vector3 up = nodes["BasisUp"].position - origin;
                if (origin.magnitude > .003f || Mathf.Abs(east.magnitude - 1) > .003f ||
                    (up - Vector3.up).magnitude > .003f || Mathf.Abs(north.magnitude - 1) > .003f)
                    throw new InvalidOperationException("Unexpected FBX scale or orientation.");
                Vector3 Direction(Vector3 d) => east * d.x + north * d.y + up * d.z;
                Vector3 Position(float[] p) => origin + Direction(V(p));
                Vector3 Size(float[] d) => new Vector3(d[0], d[2], d[1]);
                foreach (string basis in new[] {"BasisOrigin", "BasisEast", "BasisNorth", "BasisUp"})
                    Object.DestroyImmediate(nodes[basis].gameObject);
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) throw new InvalidOperationException("URP/Lit is unavailable.");
                if (!AssetDatabase.IsValidFolder(Root + "/Materials"))
                    AssetDatabase.CreateFolder(Root, "Materials");
                int tris = 0, surfaces = 0;
                foreach (var renderer in visual.GetComponentsInChildren<MeshRenderer>())
                {
                    string zone = renderer.name.Substring(3);
                    renderer.sharedMaterial = MaterialFor(shader, zone);
                    var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                    tris += (int)mesh.GetIndexCount(0) / 3;
                    surfaces++;
                    if (zone != "Door" && zone != "MirrorGlass")
                        GameObjectUtility.SetStaticEditorFlags(renderer.gameObject,
                            StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI);
                }
                var collision = Group(holder.transform, "Colliders");
                foreach (var spec in layout.colliders)
                {
                    var part = Group(collision, spec.name);
                    part.position = Position(spec.p);
                    part.rotation = Quaternion.LookRotation(Direction(new Vector3(
                        -Mathf.Sin(spec.yaw * Mathf.Deg2Rad), Mathf.Cos(spec.yaw * Mathf.Deg2Rad), 0)), up);
                    part.gameObject.AddComponent<BoxCollider>().size = Size(spec.size);
                }
                var door = Group(holder.transform, "Door");
                door.position = Position(layout.doorPivot);
                nodes["SM_Door"].SetParent(door, true);
                var doorCollider = door.gameObject.AddComponent<BoxCollider>();
                doorCollider.center = door.InverseTransformPoint(Position(layout.doorCenter));
                doorCollider.size = Size(layout.doorSize);

                var spawns = Group(holder.transform, "SpawnPoints");
                var interact = Group(holder.transform, "InteractionPoints");
                foreach (var spec in layout.markers)
                {
                    var marker = Group(spec.name.StartsWith("Spawn_", StringComparison.Ordinal) ? spawns : interact, spec.name);
                    marker.position = Position(spec.p);
                    marker.rotation = Quaternion.LookRotation(north, up);
                }
                var lights = Group(holder.transform, "Lighting");
                foreach (var spec in layout.lights)
                {
                    var point = Group(lights, spec.name);
                    point.position = Position(spec.p);
                    var light = point.gameObject.AddComponent<Light>();
                    light.type = LightType.Point;
                    light.color = new Color(spec.color[0], spec.color[1], spec.color[2]);
                    light.range = spec.range;
                    light.intensity = Mathf.Clamp(spec.energy / 105f, .22f, 2.3f);
                    light.renderMode = LightRenderMode.Auto;
                    light.shadows = LightShadows.None;
                }

                var reflection = Group(lights, "MirrorReflectionProbe");
                reflection.position = Position(layout.mirrorPosition);
                var probe = reflection.gameObject.AddComponent<ReflectionProbe>();
                probe.mode = ReflectionProbeMode.Realtime;
                probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
                probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
                probe.boxProjection = true;
                probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
                probe.backgroundColor = new Color(.10f, .09f, .08f);
                probe.size = new Vector3(13, 5.4f, 10.5f);
                probe.center = reflection.InverseTransformPoint(Position(new[] {0f, 0f, 2.4f}));
                probe.resolution = 128;
                probe.importance = 2;
                if (spawns.childCount != 6) throw new InvalidOperationException("Expected six spawns.");
                var prefab = PrefabUtility.SaveAsPrefabAsset(holder, PrefabPath);
                if (prefab == null) throw new InvalidOperationException("Failed to save lobby prefab.");
                AssetDatabase.SaveAssets();
                Debug.Log($"MEOWDEEP_LOBBY_OK groups={surfaces} tris={tris} spawns={spawns.childCount} " +
                          $"colliders={holder.GetComponentsInChildren<Collider>().Length} lights={layout.lights.Length} north={north}");
            }
            finally { Object.DestroyImmediate(holder); }
        }

        static Transform Group(Transform parent, string name)
        {
            var result = new GameObject(name).transform;
            result.SetParent(parent, false);
            return result;
        }

        static Material MaterialFor(Shader shader, string name)
        {
            string path = Root + "/Materials/M_" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            material.SetFloat("_Smoothness", .24f);
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Metallic", 0f);
            if (name == "MirrorGlass")
            {
                material.SetColor("_BaseColor", new Color(.94f, .97f, 1f));
                material.SetFloat("_Metallic", 1f);
                material.SetFloat("_Smoothness", .95f);
            }
            else if (name == "Fire")
            {
                material.SetColor("_BaseColor", new Color(1f, .55f, .24f));
                material.SetColor("_EmissionColor", new Color(3f, 1.45f, .46f));
                material.EnableKeyword("_EMISSION");
            }
            else
            {
                string texturePath = Root + "/T_" + name + "_BaseColor.png";
                var ti = (TextureImporter)AssetImporter.GetAtPath(texturePath);
                if (ti == null) throw new InvalidOperationException("Missing texture " + texturePath);
                ti.sRGBTexture = true;
                ti.maxTextureSize = 4096;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
                material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
            }
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}

