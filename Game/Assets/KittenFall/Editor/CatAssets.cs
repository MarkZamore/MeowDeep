using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static MeowDeep.EditorTools.JamAssets;

namespace MeowDeep.EditorTools
{
    public static class CatAssets
    {
        const string Source = "Assets/MeowdeepCats";
        static readonly string[] Coats = { "Original", "Smoke", "Chocolate", "Calico", "Tabby", "Siamese" };

        public static void Build()
        {
            var root = new GameObject("Cat");
            var model = Place(Source + "/Prefabs/Cat_Original.prefab", Vector3.zero, root.transform);
            var animator = model.GetComponentInChildren<Animator>();
            animator.applyRootMotion = false;
            animator.runtimeAnimatorController = Asset<RuntimeAnimatorController>(Cast + "/Cat.controller");
            var bones = model.GetComponentsInChildren<Transform>().ToDictionary(t => t.name);
            ActorRagdollRig.Limbs Limb(string side) => new ActorRagdollRig.Limbs
            {
                upperArm = bones["UpperArm." + side], forearm = bones["Forearm." + side], hand = bones["Hand." + side],
                thigh = bones["Thigh." + side], shin = bones["Shin." + side], foot = bones["Foot." + side]
            };
            var rig = root.AddComponent<ActorRagdollRig>();
            rig.hips = bones["Hips"];
            rig.chest = bones["Chest"];
            rig.head = bones["Head"];
            rig.left = Limb("L");
            rig.right = Limb("R");
            var appearance = root.AddComponent<CatAppearance>();
            appearance.coats = Coats.Select(c => Asset<Material>($"{Source}/Materials/M_Cat_{c}.mat")).ToArray();
            appearance.leftArm = bones["Arm_L"].GetComponent<SkinnedMeshRenderer>();
            appearance.rightArm = bones["Arm_R"].GetComponent<SkinnedMeshRenderer>();
            FurArms(appearance, bones["Body"].GetComponent<SkinnedMeshRenderer>());
            var arms = new GameObject("ReachArms");
            var reach = arms.AddComponent<ReachArms>();
            var savedArms = AssetDatabase.LoadAssetAtPath<GameObject>(ReachAssets.ArmsPrefab);
            if (savedArms) EditorUtility.CopySerialized(savedArms.GetComponent<ReachArms>(), reach);
            var settings = new SerializedObject(reach);
            settings.FindProperty("left").objectReferenceValue = Arm(arms.transform, appearance.leftArm, rig.left);
            settings.FindProperty("right").objectReferenceValue = Arm(arms.transform, appearance.rightArm, rig.right);
            settings.ApplyModifiedPropertiesWithoutUndo();
            SavePrefab(arms, ReachAssets.ArmsPrefab);
            SavePrefab(root, Cast + "/Cat.prefab");
        }

        // The artist atlases paint the sleeves and paws alike in every coat, so a new coat would leave the arms as
        // they were. Each arm keeps its toe pads on the atlas; the rest of it moves to a second submesh that
        // CatAppearance fills with the fur colour of the coat, measured on the ears.
        static void FurArms(CatAppearance appearance, SkinnedMeshRenderer body)
        {
            var atlases = appearance.coats.Select(Atlas).ToArray();
            var meshes = new List<Mesh>();
            foreach (var arm in new[] { appearance.leftArm, appearance.rightArm })
            {
                var source = arm.sharedMesh;
                var uv = source.uv;
                var triangles = source.triangles;
                var pads = new List<int>();
                var fur = new List<int>();
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    bool pad = Pad(atlases[0].GetPixelBilinear(uv[triangles[i]].x, uv[triangles[i]].y)) &&
                        Pad(atlases[0].GetPixelBilinear(uv[triangles[i + 1]].x, uv[triangles[i + 1]].y)) &&
                        Pad(atlases[0].GetPixelBilinear(uv[triangles[i + 2]].x, uv[triangles[i + 2]].y));
                    (pad ? pads : fur).AddRange(new[] { triangles[i], triangles[i + 1], triangles[i + 2] });
                }
                var mesh = Object.Instantiate(source);
                mesh.subMeshCount = 2;
                mesh.SetTriangles(pads, 0);
                mesh.SetTriangles(fur, 1);
                meshes.Add(SaveMesh(mesh, meshes.Count == 0 ? "L" : "R"));
            }
            AssetDatabase.SaveAssets();
            appearance.leftArm.sharedMesh = meshes[0];
            appearance.rightArm.sharedMesh = meshes[1];
            foreach (var arm in new[] { appearance.leftArm, appearance.rightArm })
                arm.sharedMaterials = new[] { appearance.coats[0], appearance.coats[0] };
            appearance.furs = atlases.Select(atlas => EarFur(body, atlas)).ToArray();
            foreach (var atlas in atlases) Object.DestroyImmediate(atlas);
        }

        // Updates only the arms of the saved cat and paw prefabs, keeping every other edit in them.
        [MenuItem("MeowDeep/Rebuild cat arm colours")]
        public static void RebuildFurArms()
        {
            const string catPath = Cast + "/Cat.prefab";
            var cat = PrefabUtility.LoadPrefabContents(catPath);
            Mesh[] meshes;
            Material[] materials;
            try
            {
                var appearance = cat.GetComponent<CatAppearance>();
                FurArms(appearance, cat.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Body"));
                meshes = new[] { appearance.leftArm.sharedMesh, appearance.rightArm.sharedMesh };
                materials = appearance.leftArm.sharedMaterials;
                PrefabUtility.SaveAsPrefabAsset(cat, catPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(cat); }
            var arms = PrefabUtility.LoadPrefabContents(ReachAssets.ArmsPrefab);
            try
            {
                foreach (var skin in arms.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    skin.sharedMesh = meshes[skin.name.EndsWith("_L") ? 0 : 1];
                    skin.sharedMaterials = materials;
                }
                PrefabUtility.SaveAsPrefabAsset(arms, ReachAssets.ArmsPrefab);
            }
            finally { PrefabUtility.UnloadPrefabContents(arms); }
        }

        static bool Pad(Color texel) => texel.r > .7f && texel.g < .6f && texel.b > .45f;

        // The outer fur of both ears, without the pink inside and the dark seams.
        static Color EarFur(SkinnedMeshRenderer body, Texture2D atlas)
        {
            var mesh = body.sharedMesh;
            var uv = mesh.uv;
            var weights = mesh.boneWeights;
            Color sum = Color.clear;
            int count = 0;
            for (int v = 0; v < uv.Length; v++)
            {
                if (weights[v].weight0 < .9f || !body.bones[weights[v].boneIndex0].name.StartsWith("Ear.")) continue;
                var texel = atlas.GetPixelBilinear(uv[v].x, uv[v].y);
                if (Pad(texel) || texel.r + texel.g + texel.b < .15f) continue;
                sum += texel;
                count++;
            }
            var fur = count > 0 ? sum / count : Color.white;
            fur.a = 1;
            return fur;
        }

        // A readable copy of the coat's colour atlas in sRGB, as the material colours expect.
        static Texture2D Atlas(Material coat)
        {
            var source = coat.GetTexture("_BaseMap");
            var target = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.sRGB);
            Graphics.Blit(source, target);
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var atlas = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
            atlas.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            atlas.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            return atlas;
        }

        // One asset per arm. Writing over a saved mesh keeps the prefab references to it.
        static Mesh SaveMesh(Mesh mesh, string side)
        {
            string path = $"{Cast}/CatArm_{side}.asset";
            mesh.name = "CatArm_" + side;
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!saved)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            EditorUtility.CopySerialized(mesh, saved);
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(saved);
            return saved;
        }

        // Reuse the FBX mesh and bind poses. Sleeve bones stretch; the hand stays at the grip with its original size.
        static ReachArmView Arm(Transform parent, SkinnedMeshRenderer source, ActorRagdollRig.Limbs limb)
        {
            var frame = new GameObject(source.name).transform;
            frame.SetParent(parent, false);
            var axis = limb.hand.position - limb.upperArm.position;
            frame.SetPositionAndRotation(limb.upperArm.position, Quaternion.LookRotation(axis, Vector3.forward));
            var view = frame.gameObject.AddComponent<ReachArmView>();
            var sleeve = new GameObject("Sleeve").transform;
            sleeve.SetParent(frame, false);
            var paw = new GameObject("Paw").transform;
            paw.SetParent(frame, false);
            paw.localPosition = Vector3.forward * axis.magnitude;
            Transform CopyFrame(Transform original, Transform holder)
            {
                var copy = new GameObject(original.name).transform;
                copy.SetPositionAndRotation(original.position, original.rotation);
                copy.localScale = original.lossyScale;
                copy.SetParent(holder, true);
                return copy;
            }
            var skin = CopyFrame(source.transform, frame).gameObject.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = source.sharedMesh;
            skin.sharedMaterials = source.sharedMaterials;
            skin.bones = source.bones.Select(b => CopyFrame(b, b == limb.hand || b.IsChildOf(limb.hand) ? paw : sleeve)).ToArray();
            skin.rootBone = frame;
            skin.updateWhenOffscreen = true;
            var settings = new SerializedObject(view);
            settings.FindProperty("sleeve").objectReferenceValue = sleeve;
            settings.FindProperty("paw").objectReferenceValue = paw;
            settings.FindProperty("restLength").floatValue = axis.magnitude;
            settings.ApplyModifiedPropertiesWithoutUndo();
            frame.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            return view;
        }
    }
}
