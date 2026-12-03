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
