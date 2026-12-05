using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Meowdeep.LevelAssets;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace MeowDeep.EditorTools
{
    public static class FloorGeometryPacking
    {
        const string LocationAssets = "Assets/MeowdeepLocations";

        // Both paths update only Layout prefab instances. The source FBX and floor prefab remain editable.
        public static void OptimizeSavedLayouts()
        {
            if (!Application.isBatchMode)
                throw new InvalidOperationException("Use -executeMethod in batch mode.");
            var arguments = Environment.GetCommandLineArgs();
            int floorArgument = Array.IndexOf(arguments, "-meowGeometryFloors");
            int stageArgument = Array.IndexOf(arguments, "-meowGeometryStage");
            var floors = floorArgument < 0 ? Enumerable.Range(1, 5).ToArray()
                : arguments[floorArgument + 1].Split(',').Select(int.Parse).Distinct().ToArray();
            string stage = stageArgument < 0 ? "all" : arguments[stageArgument + 1];
            if (floors.Any(floor => floor is < 1 or > 5) || stage is not ("trim" or "share" or "all"))
                throw new ArgumentException("Expected floors 1–5 and stage trim, share or all.");

            foreach (int floor in floors)
            {
                string path = $"Assets/Rooms/Floor{floor}/Layout.prefab";
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var art = root.GetComponentInChildren<DungeonFloor>(true);
                    int changed = Apply(root, art, InteriorAssets.ReadReplacedNames(floor),
                        stage != "share", stage != "trim");
                    if (changed != 0 && !PrefabUtility.SaveAsPrefabAsset(root, path))
                        throw new IOException("Could not update " + path);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
        }

        internal static int Apply(GameObject layout, DungeonFloor art, HashSet<string> replaced, bool trim = true, bool share = true)
        {
            if (!art || !art.transform.Find("Geometry"))
                throw new InvalidOperationException("Missing authored floor geometry in " + layout.name);

            int floor = art.floorNumber;
            var geometry = art.transform.Find("Geometry");
            string source = $"{LocationAssets}/Models/Floor{floor:00}.fbx";
            string prefix = $"F{floor:00}_";
            var consumers = SerializedConsumers(layout);
            var filters = new List<MeshFilter>();
            foreach (Transform child in geometry)
            {
                var go = child.gameObject;
                if (child.childCount != 0 || !IsArchitecture(go.name, prefix) ||
                    !go.TryGetComponent(out MeshFilter filter) || !filter.sharedMesh ||
                    AssetDatabase.GetAssetPath(filter.sharedMesh) != source ||
                    !go.TryGetComponent(out MeshRenderer renderer) ||
                    go.GetComponents<Component>().Length != 3 ||
                    consumers.Contains(go) || consumers.Contains(child) || consumers.Contains(filter) ||
                    consumers.Contains(renderer) || consumers.Contains(filter.sharedMesh))
                    continue;
                filters.Add(filter);
            }

            int removed = 0, reused = 0;
            var canonical = new Dictionary<string, Mesh>(StringComparer.Ordinal);
            var fingerprints = new Dictionary<Mesh, string>();
            foreach (var filter in filters.OrderBy(x => x.name, StringComparer.Ordinal))
            {
                var go = filter.gameObject;
                var renderer = go.GetComponent<MeshRenderer>();
                if (!go.activeInHierarchy)
                {
                    if (!trim || go.activeSelf || !replaced.Contains(go.name) ||
                        GameObjectUtility.AreStaticEditorFlagsSet(go, StaticEditorFlags.OccluderStatic))
                        continue;

                    filter.sharedMesh = null;
                    renderer.sharedMaterials = Array.Empty<Material>();
                    PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                    removed++;
                    continue;
                }

                if (!share || !renderer.enabled || replaced.Contains(go.name)) continue;
                var mesh = filter.sharedMesh;
                if (!fingerprints.TryGetValue(mesh, out string key))
                    fingerprints.Add(mesh, key = Fingerprint(mesh));
                if (key == null) continue;
                if (!canonical.TryGetValue(key, out var first))
                {
                    canonical.Add(key, mesh);
                    continue;
                }
                if (first == mesh) continue;
                filter.sharedMesh = first;
                PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
                reused++;
            }

            Debug.Log($"Floor{floor} geometry packing: {removed} hidden references removed, {reused} identical mesh references shared.");
            return removed + reused;
        }

        static bool IsArchitecture(string name, string prefix) =>
            name.StartsWith(prefix + "static_", StringComparison.Ordinal) ||
            name.StartsWith(prefix + "floor_", StringComparison.Ordinal) ||
            name.StartsWith(prefix + "ceiling_", StringComparison.Ordinal);

        static HashSet<Object> SerializedConsumers(GameObject layout)
        {
            var references = new HashSet<Object>();
            foreach (var component in layout.GetComponentsInChildren<Component>(true))
            {
                if (!component || component is Transform or MeshFilter or MeshRenderer) continue;
                using var serialized = new SerializedObject(component);
                var property = serialized.GetIterator();
                while (property.Next(true))
                {
                    if (property.propertyType != SerializedPropertyType.ObjectReference ||
                        property.propertyPath is "m_GameObject" or "m_CorrespondingSourceObject" or "m_PrefabInstance" or "m_PrefabAsset")
                        continue;
                    var target = property.objectReferenceValue;
                    if (target) references.Add(target);
                }
            }
            return references;
        }

        static string Fingerprint(Mesh mesh)
        {
            if (mesh.blendShapeCount != 0 || mesh.HasVertexAttribute(VertexAttribute.BlendIndices) ||
                mesh.HasVertexAttribute(VertexAttribute.BlendWeight) || mesh.bindposes.Length != 0)
                return null;
            using var buffer = new MemoryStream();
            using var writer = new BinaryWriter(buffer);
            using var snapshot = MeshUtility.AcquireReadOnlyMeshData(mesh);
            var data = snapshot[0];
            WriteBounds(writer, mesh.bounds);
            writer.Write(mesh.isReadable);
            writer.Write(data.vertexCount);
            writer.Write((int)data.indexFormat);
            var attributes = mesh.GetVertexAttributes();
            writer.Write(attributes.Length);
            foreach (var attribute in attributes)
            {
                writer.Write((int)attribute.attribute);
                writer.Write((int)attribute.format);
                writer.Write(attribute.dimension);
                writer.Write(attribute.stream);
            }
            writer.Write(data.vertexBufferCount);
            for (int stream = 0; stream < data.vertexBufferCount; stream++)
            {
                writer.Write(data.GetVertexBufferStride(stream));
                var bytes = data.GetVertexData<byte>(stream).ToArray();
                writer.Write(bytes.Length);
                writer.Write(bytes);
            }
            var indices = data.GetIndexData<byte>().ToArray();
            writer.Write(indices.Length);
            writer.Write(indices);
            writer.Write(data.subMeshCount);
            for (int i = 0; i < data.subMeshCount; i++)
            {
                var submesh = data.GetSubMesh(i);
                writer.Write((int)submesh.topology);
                writer.Write(submesh.indexStart);
                writer.Write(submesh.indexCount);
                writer.Write(submesh.baseVertex);
                writer.Write(submesh.firstVertex);
                writer.Write(submesh.vertexCount);
                WriteBounds(writer, submesh.bounds);
            }
            writer.Flush();
            buffer.Position = 0;
            using var hash = SHA256.Create();
            return Convert.ToBase64String(hash.ComputeHash(buffer));
        }

        static void WriteBounds(BinaryWriter writer, Bounds bounds)
        {
            var center = bounds.center;
            var size = bounds.size;
            writer.Write(center.x);
            writer.Write(center.y);
            writer.Write(center.z);
            writer.Write(size.x);
            writer.Write(size.y);
            writer.Write(size.z);
        }
    }
}
