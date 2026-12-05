using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MeowDeep.EditorTools
{
    // Widen the authored arcs at import so the Animator blends them normally with attacks and idle.
    internal sealed class EnemyStrideImport : AssetPostprocessor
    {
        void OnPostprocessAnimation(GameObject root, AnimationClip clip)
        {
            if (!assetPath.StartsWith("Assets/MeowdeepEnemies/", StringComparison.Ordinal)) return;
            string take = clip.name.Substring(clip.name.LastIndexOf('|') + 1);
            if (take != "Walk" && take != "Run") return;
            string model = Path.GetFileNameWithoutExtension(assetPath);
            WidenSteps(root, clip, model switch
            {
                "mimic" => 1.85f, "small_rat" => 1.75f, "blind_rat" => 1.35f, _ => 1.55f
            });
            foreach (var binding in AnimationUtility.GetCurveBindings(clip))
            {
                if (binding.type != typeof(Transform) || binding.propertyName != "m_LocalRotation.x") continue;
                string bone = Path.GetFileName(binding.path).Replace("DEF-", "").Replace("_", "").ToLowerInvariant();
                float gain = SwingGain(bone);
                if (gain > 1f) WidenRotation(clip, binding.path, gain);
            }
        }

        static float SwingGain(string bone)
        {
            if (bone.StartsWith("upperarm.")) return 1.25f;
            if (bone == "tail.01" || bone == "tail01" || bone == "lid" || bone == "cape" || bone == "cape.01")
                return 1.20f;
            return 1f;
        }

        sealed class Leg
        {
            public Transform foot, end, shin, thigh;
            public float centre;
        }

        static void WidenSteps(GameObject root, AnimationClip clip, float gain)
        {
            // Sample on a disposable copy: later clips and the model's bind pose use the original hierarchy.
            var rig = UnityEngine.Object.Instantiate(root);
            try
            {
                var legs = rig.GetComponentsInChildren<Transform>(true)
                    .Where(b => b.name.EndsWith("foot.L", StringComparison.OrdinalIgnoreCase) ||
                                b.name.EndsWith("foot.R", StringComparison.OrdinalIgnoreCase))
                    .Select(foot =>
                    {
                        // Digitigrade rigs keep their hock-to-toe pose below the solved knee.
                        var end = foot.parent.name.IndexOf("hock", StringComparison.OrdinalIgnoreCase) >= 0 ? foot.parent : foot;
                        return new Leg { foot = foot, end = end, shin = end.parent, thigh = end.parent.parent };
                    }).ToArray();
                var forward = rig.transform.forward;
                int frames = Mathf.Max(2, Mathf.RoundToInt(clip.length * clip.frameRate));
                for (int i = 0; i < frames; i++)
                {
                    clip.SampleAnimation(rig, clip.length * i / frames);
                    foreach (var leg in legs) leg.centre += Vector3.Dot(leg.foot.position, forward) / frames;
                }
                var bones = legs.SelectMany(l => new[] { l.thigh, l.shin, l.end }).ToArray();
                var poses = bones.Select(_ => new Quaternion[frames + 1]).ToArray();
                for (int i = 0; i <= frames; i++)
                {
                    clip.SampleAnimation(rig, clip.length * i / frames);
                    foreach (var leg in legs)
                        Reach(leg, forward, (Vector3.Dot(leg.foot.position, forward) - leg.centre) * (gain - 1f));
                    for (int j = 0; j < bones.Length; j++) poses[j][i] = bones[j].localRotation;
                }
                for (int j = 0; j < bones.Length; j++)
                    WriteRotations(clip, AnimationUtility.CalculateTransformPath(bones[j], rig.transform), poses[j]);
            }
            finally { UnityEngine.Object.DestroyImmediate(rig); }
        }

        static void Reach(Leg leg, Vector3 forward, float extra)
        {
            var hip = leg.thigh.position;
            var knee = leg.shin.position;
            var oldEnd = leg.end.position;
            var rotation = leg.end.rotation;
            var delta = oldEnd - hip;
            float upper = Vector3.Distance(hip, knee), lower = Vector3.Distance(knee, oldEnd);
            var across = Vector3.ProjectOnPlane(delta, forward);
            float reach = Mathf.Max(delta.magnitude, (upper + lower) * .995f);
            float limit = Mathf.Sqrt(Mathf.Max(0f, reach * reach - across.sqrMagnitude));
            var target = across + forward * Mathf.Clamp(Vector3.Dot(delta, forward) + extra, -limit, limit);
            float d = target.magnitude;
            if (d < .00001f) return;
            var axis = target / d;
            var pole = Vector3.ProjectOnPlane(knee - hip, delta);
            if (pole.sqrMagnitude < 1e-12f) pole = forward;
            pole = Vector3.ProjectOnPlane(pole, axis).normalized;
            float along = (upper * upper - lower * lower + d * d) / (2f * d);
            float bend = Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
            var newKnee = axis * along + pole * bend;
            leg.thigh.rotation = Quaternion.FromToRotation(knee - hip, newKnee) * leg.thigh.rotation;
            leg.shin.rotation = Quaternion.FromToRotation(leg.end.position - leg.shin.position,
                hip + target - leg.shin.position) * leg.shin.rotation;
            leg.end.rotation = rotation;
        }

        static EditorCurveBinding[] Rotations(string path) =>
            "xyzw".Select(axis => EditorCurveBinding.FloatCurve(path, typeof(Transform), "m_LocalRotation." + axis)).ToArray();

        static void WriteRotations(AnimationClip clip, string path, Quaternion[] poses)
        {
            var bindings = Rotations(path);
            var curves = bindings.Select(_ => new AnimationCurve()).ToArray();
            var previous = poses[0];
            for (int i = 0; i < poses.Length; i++)
            {
                var pose = poses[i];
                if (Quaternion.Dot(previous, pose) < 0f) pose = new Quaternion(-pose.x, -pose.y, -pose.z, -pose.w);
                for (int axis = 0; axis < 4; axis++) curves[axis].AddKey(clip.length * i / (poses.Length - 1), pose[axis]);
                previous = pose;
            }
            AnimationUtility.SetEditorCurves(clip, bindings, curves);
        }

        static void WidenRotation(AnimationClip clip, string path, float gain)
        {
            var bindings = Rotations(path);
            var source = bindings.Select(b => AnimationUtility.GetEditorCurve(clip, b)).ToArray();
            if (source.Any(curve => curve == null)) return;
            int frames = Mathf.Max(2, Mathf.RoundToInt(clip.length * clip.frameRate));
            var poses = new Quaternion[frames + 1];
            var sum = Vector4.zero;
            for (int i = 0; i <= frames; i++)
            {
                float t = clip.length * i / frames;
                var pose = new Quaternion(source[0].Evaluate(t), source[1].Evaluate(t),
                    source[2].Evaluate(t), source[3].Evaluate(t)).normalized;
                poses[i] = pose;
                if (i < frames)
                {
                    float sign = Quaternion.Dot(poses[0], pose) < 0f ? -1f : 1f;
                    sum += new Vector4(pose.x, pose.y, pose.z, pose.w) * sign;
                }
            }
            var centre = new Quaternion(sum.x, sum.y, sum.z, sum.w).normalized;
            for (int i = 0; i <= frames; i++) poses[i] = Quaternion.SlerpUnclamped(centre, poses[i], gain);
            WriteRotations(clip, path, poses);
        }
    }
}
