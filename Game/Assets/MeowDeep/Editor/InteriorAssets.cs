using System;
using System.Collections.Generic;
using System.Linq;
using Meowdeep.LevelAssets;
using UnityEditor;
using UnityEngine;

namespace MeowDeep.EditorTools
{
    // Interior updates are separate models so the floor's existing mesh and anchor IDs survive a refresh.
    internal static class InteriorAssets
    {
        const string Root = "Assets/MeowdeepLocations";

        [Serializable] sealed class Manifest
        {
            public string[] hide;
            public Part[] objects;
            public Surface[] materials;
            public Lamp[] lights;
            public string[] lampHousings;
        }

        [Serializable] sealed class Lamp
        {
            public string name, previous;
            public Vector3 position;
            public Color color;
            public float energy;
            public bool castShadows;
        }

        [Serializable] sealed class Part
        {
            public string name;
            public string source;
            public bool collider, useOriginal, meshCollider;
            public float x, y, z;
            public Vector3 placementOffset;
        }

        [Serializable] sealed class Surface
        {
            public string key, map, materialAsset;
            public float r, g, b, smooth, metal;
        }

        static Manifest ReadManifest(int floor)
        {
            var asset = JamAssets.Asset<TextAsset>($"{Root}/Data/Interiors/Floor{floor:00}.json");
            return JsonUtility.FromJson<Manifest>(asset.text);
        }

        internal static HashSet<string> ReadReplacedNames(int floor) => ReplacedNames(ReadManifest(floor));

        static HashSet<string> ReplacedNames(Manifest data) => new(data.hide, StringComparer.Ordinal);

        internal static HashSet<string> Place(Transform layout, Transform art, int floor)
        {
            string stem = $"Floor{floor:00}";
            var data = ReadManifest(floor);
            var obsolete = ReplacedNames(data);
            foreach (var node in art.GetComponentsInChildren<Transform>(true))
            {
                if (!obsolete.Contains(node.name) || node.GetComponent<LocationAnchor>()) continue;
                node.gameObject.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(node.gameObject);
            }

            // A point light inside the metal housing would project its own silhouette across the room.
            var housings = new HashSet<string>(data.lampHousings ?? Array.Empty<string>(), StringComparer.Ordinal);
            foreach (var renderer in art.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!housings.Contains(renderer.name)) continue;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }

            foreach (var source in data.lights ?? Array.Empty<Lamp>())
            {
                Transform node;
                if (string.IsNullOrEmpty(source.previous))
                {
                    var light = new GameObject(source.name).AddComponent<Light>();
                    node = light.transform;
                    node.SetParent(layout, false);
                    light.color = source.color.gamma;
                    light.intensity = source.energy * .04f;
                    light.range = Mathf.Clamp(Mathf.Sqrt(source.energy) * .9f, 3f, 15f);
                    if (source.castShadows) light.shadows = LightShadows.Soft;
                }
                else node = art.GetComponentsInChildren<Light>(true).Single(l => l.name == source.previous).transform;
                node.position = source.position;
                if (PrefabUtility.IsPartOfPrefabInstance(node)) PrefabUtility.RecordPrefabInstancePropertyModifications(node);
            }

            var interior = JamAssets.Place($"{Root}/Models/Interiors/{stem}_Interior.fbx", Vector3.zero, layout);
            interior.name = "Artist interior";
            var parts = data.objects.ToDictionary(part => part.name, StringComparer.Ordinal);
            var surfaces = data.materials.ToDictionary(surface => surface.key, surface => MaterialFor(stem, surface),
                StringComparer.Ordinal);
            foreach (var renderer in interior.GetComponentsInChildren<MeshRenderer>())
            {
                var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                var part = parts[renderer.name];
                if (part.useOriginal || obsolete.Contains(renderer.name))
                {
                    renderer.gameObject.SetActive(false);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer.gameObject);
                    continue;
                }
                var expected = new Vector3(part.x, part.y, part.z);
                if (Vector3.Distance(renderer.bounds.center, expected) > .18f)
                    throw new InvalidOperationException($"{stem}: {part.source} centre {renderer.bounds.center} != {expected}");
                if (part.placementOffset != Vector3.zero)
                {
                    renderer.transform.position += part.placementOffset;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer.transform);
                }
                if (housings.Contains(renderer.name))
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.sharedMaterials = renderer.sharedMaterials.Select(material => surfaces[material.name]).ToArray();
                GameObjectUtility.SetStaticEditorFlags(renderer.gameObject, StaticEditorFlags.BatchingStatic);
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer.gameObject);

                if (part.meshCollider)
                {
                    renderer.gameObject.AddComponent<MeshCollider>().sharedMesh = mesh;
                    continue;
                }
                if (!part.collider) continue;
                var collider = renderer.gameObject.AddComponent<BoxCollider>();
                collider.center = mesh.bounds.center;
                collider.size = mesh.bounds.size;
            }
            return obsolete;
        }

        static Material MaterialFor(string stem, Surface surface)
        {
            if (!string.IsNullOrEmpty(surface.materialAsset))
                return JamAssets.Asset<Material>($"{Root}/Materials/Interiors/{surface.materialAsset}.mat");
            string folder = $"{Root}/Materials/Interiors";
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder($"{Root}/Materials", "Interiors");
            string path = $"{folder}/{stem}_{surface.key}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", new Color(surface.r, surface.g, surface.b, 1f).gamma);
            material.SetFloat("_Smoothness", surface.smooth);
            material.SetFloat("_Metallic", surface.metal);
            material.SetTexture("_BaseMap", string.IsNullOrEmpty(surface.map) ? null :
                JamAssets.Asset<Texture2D>($"{Root}/Textures/Interiors/{stem}/{surface.map}"));
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
