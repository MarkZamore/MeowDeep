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
        }

        [Serializable] sealed class Part
        {
            public string name;
            public string source;
            public bool collider, useOriginal;
            public float x, y, z;
        }

        [Serializable] sealed class Surface
        {
            public string key, map;
            public float r, g, b, smooth, metal;
        }

        internal static void Place(Transform layout, Transform art, int floor)
        {
            string stem = $"Floor{floor:00}";
            var asset = JamAssets.Asset<TextAsset>($"{Root}/Data/Interiors/{stem}.json");
            var data = JsonUtility.FromJson<Manifest>(asset.text);
            var obsolete = new HashSet<string>(data.hide, StringComparer.Ordinal);
            foreach (var node in art.GetComponentsInChildren<Transform>(true))
            {
                if (!obsolete.Contains(node.name) || node.GetComponent<LocationAnchor>()) continue;
                node.gameObject.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(node.gameObject);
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
                if (part.useOriginal)
                {
                    renderer.gameObject.SetActive(false);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer.gameObject);
                    continue;
                }
                var expected = new Vector3(part.x, part.y, part.z);
                if (Vector3.Distance(renderer.bounds.center, expected) > .18f)
                    throw new InvalidOperationException($"{stem}: {part.source} centre {renderer.bounds.center} != {expected}");
                renderer.sharedMaterials = renderer.sharedMaterials.Select(material => surfaces[material.name]).ToArray();
                GameObjectUtility.SetStaticEditorFlags(renderer.gameObject, StaticEditorFlags.BatchingStatic);
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer.gameObject);

                if (!part.collider) continue;
                var collider = renderer.gameObject.AddComponent<BoxCollider>();
                collider.center = mesh.bounds.center;
                collider.size = mesh.bounds.size;
            }
        }

        static Material MaterialFor(string stem, Surface surface)
        {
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
