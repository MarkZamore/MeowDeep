
using System;
using Meowdeep.LevelAssets;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace MeowDeep
{
    // The recording set evaluates the same poses when the Timeline is scrubbed and when frames are exported.
    public sealed class RatKingShot : MonoBehaviour
    {
        public const float Duration = 24f;
        public Camera cameraView;
        public Transform king, model, head;
        public AnimationClip walk, idle;
        public LocationMotion entrance, outside;
        public LocationMotion[] handles;
        public Vector3[] liftRoute;
        public Vector3 liftWallFacing;
        public float Length => liftRoute is { Length: > 1 } ? FloorCutscene.LiftDuration : Duration;
        bool IsLift => liftRoute is { Length: > 1 };

        static readonly Vector3 Start = new Vector3(47.55f, .035f, 1.32f);
        static readonly Vector3 One = new Vector3(48.54f, .035f, 6.52f);
        static readonly Vector3 Two = new Vector3(48.54f, .035f, 8.05f);
        static readonly Vector3 Three = new Vector3(48.54f, .035f, 9.59f);
        static readonly Vector3 Farewell = new Vector3(48.32f, .035f, 14.78f);
        static readonly Vector3 Turn = new Vector3(48.05f, .035f, -2.69f);
        static readonly Vector3 Outside = new Vector3(53.55f, .035f, -2.69f);
        static readonly Vector3 Eye = new Vector3(39.32f, 1.38f, .76f);
        static readonly Vector3 Gaze = new Vector3(48.0f, 1.42f, 6.18f);
        const float PortalFacing = -69f;

        static readonly (float from, float to, Vector3 start, Vector3 end)[] Walks =
        {
            (.65f, 3.9f, Start, One),
            (4.96f, 5.92f, One, Two),
            (6.93f, 7.92f, Two, Three),
            (9.02f, 11.82f, Three, Farewell),
            (15.58f, 20.40f, Farewell, Turn),
            (20.40f, 22.12f, Turn, Outside)
        };
        static readonly (float time, float yaw)[] Facing =
        {
            (0, 11), (3.53f, 11), (4.21f, 90), (4.65f, 90), (4.96f, 0),
            (5.92f, 0), (6.22f, 90), (6.61f, 90), (6.93f, 0),
            (7.92f, 0), (8.24f, 90), (8.68f, 90), (9.02f, -9),
            (10.65f, -9), (12.02f, PortalFacing), (14.48f, PortalFacing),
            (15.58f, PortalFacing + 180f), (16.49f, 180), (19.99f, 180),
            (20.67f, 90), (24f, 90)
        };

        Transform chest, neck;
        PlayableGraph poseGraph;
        AnimationMixerPlayable mixer;
        AnimationClipPlayable walking, resting;
        (SkinnedMeshRenderer skin, Mesh mesh, GameObject display)[] bakedSkins;
        Renderer portalSurface;
        MaterialPropertyBlock portalProperties;
        Vector3 modelPosition, modelScale;
        Quaternion modelRotation;

        public void Sample(float elapsed)
        {
            if (IsLift)
            {
                SampleLift(elapsed);
                return;
            }
            float t = Mathf.Clamp(elapsed, 0f, Duration);
            Vector3 feet = Start;
            float travelled = 0f, stride = 0f;
            foreach (var step in Walks)
            {
                if (t < step.from) break;
                float time = Mathf.Clamp01((t - step.from) / (step.to - step.from));
                float distance = Vector3.Distance(step.start, step.end);
                feet = Vector3.Lerp(step.start, step.end, time);
                travelled += distance * time;
                stride = t < step.to ? Ease(step.from, step.from + .16f, t) *
                    (1f - Ease(step.to - .16f, step.to, t)) : 0f;
                if (t < step.to) break;
            }
            king.SetPositionAndRotation(feet, Quaternion.Euler(0f, Yaw(t), 0f));
            Pose(t, travelled, stride);
            float sadness = Ease(12.05f, 12.65f, t) - Ease(13.83f, 14.45f, t);
            chest.position += (king.forward * .10f - Vector3.up * .14f) * sadness;
            Bow(chest, 15f * sadness);
            Bow(neck, 14f * sadness);
            Bow(head, 25f * sadness);
            BakeSkins();

            Door(entrance, 1f);
            Door(outside, Ease(19.94f, 20.66f, t) - Ease(22.03f, 22.83f, t));
            float reset = Ease(22.15f, 22.7f, t);
            handles[0].SetOpenFraction(Ease(4.27f, 4.55f, t) * (1f - reset));
            handles[1].SetOpenFraction(Ease(6.27f, 6.54f, t) * (1f - reset));
            handles[2].SetOpenFraction(Ease(8.3f, 8.57f, t) * (1f - reset));

            FrameView(t);
        }

        public void FrameView(float t)
        {
            if (IsLift) return;
            cameraView.transform.SetPositionAndRotation(Eye, Quaternion.LookRotation(Gaze - Eye, Vector3.up));
            cameraView.fieldOfView = 70f - 22f * (Ease(2f, 3.92f, t) - Ease(15.45f, 17.4f, t));
        }

        void Pose(float t, float travelled, float stride)
        {
            if (!poseGraph.IsValid())
            {
                modelPosition = model.localPosition;
                modelRotation = model.localRotation;
                modelScale = model.localScale;
                var bones = model.GetComponentsInChildren<Transform>(true);
                chest = Array.Find(bones, bone => bone.name == "DEF-chest");
                neck = Array.Find(bones, bone => bone.name == "DEF-neck");
                var animator = model.GetComponent<Animator>();
                animator.enabled = true;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                poseGraph = PlayableGraph.Create("Rat King pose");
                poseGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                mixer = AnimationMixerPlayable.Create(poseGraph, 2);
                walking = AnimationClipPlayable.Create(poseGraph, walk);
                resting = AnimationClipPlayable.Create(poseGraph, idle);
                poseGraph.Connect(resting, 0, mixer, 0);
                poseGraph.Connect(walking, 0, mixer, 1);
                AnimationPlayableOutput.Create(poseGraph, "Rat King rig", animator).SetSourcePlayable(mixer);
                poseGraph.Play();
                PrepareRenderers();
            }
            walking.SetTime(Mathf.Repeat(travelled / (IsLift ? 2.5f : 1.8f) * walk.length, walk.length));
            resting.SetTime(Mathf.Repeat(t, idle.length));
            mixer.SetInputWeight(0, 1f - stride);
            mixer.SetInputWeight(1, stride);
            poseGraph.Evaluate(0f);
            model.SetLocalPositionAndRotation(modelPosition, modelRotation);
            model.localScale = modelScale;
        }

        void Bow(Transform bone, float degrees) =>
            bone.rotation = Quaternion.AngleAxis(degrees, king.right) * bone.rotation;

        void BakeSkins()
        {
            // The display mesh inherits the renderer transform, including its scale.
            foreach (var part in bakedSkins) part.skin.BakeMesh(part.mesh, useScale: true);
        }

        void SampleLift(float t)
        {
            const float start = .24f, end = 3.34f;
            float total = 0f;
            for (int i = 1; i < liftRoute.Length; i++) total += Vector3.Distance(liftRoute[i - 1], liftRoute[i]);
            float time = Mathf.InverseLerp(start, end, t);
            float travelled = total * Mathf.Lerp(time, Mathf.SmoothStep(0f, 1f, time), .45f);
            Vector3 feet = LiftPoint(travelled);
            Vector3 direction = LiftPoint(Mathf.Min(total, travelled + .35f)) - LiftPoint(Mathf.Max(0f, travelled - .35f));
            direction.y = 0f;
            var heading = Quaternion.LookRotation(direction, Vector3.up);
            var settled = Quaternion.LookRotation(liftWallFacing, Vector3.up);
            king.SetPositionAndRotation(feet, Quaternion.Slerp(heading, settled, Ease(3.03f, 3.58f, t)));
            float weight = Ease(start, start + .2f, t) * (1f - Ease(end - .4f, end, t));
            Pose(t, travelled, weight);
            BakeSkins();
        }

        Vector3 LiftPoint(float distance)
        {
            for (int i = 1; i < liftRoute.Length; i++)
            {
                float segment = Vector3.Distance(liftRoute[i - 1], liftRoute[i]);
                if (distance <= segment) return Vector3.Lerp(liftRoute[i - 1], liftRoute[i], distance / Mathf.Max(segment, .001f));
                distance -= segment;
            }
            return liftRoute[liftRoute.Length - 1];
        }

        void PrepareRenderers()
        {
            // A manually evaluated editor frame needs the newly posed skin before the render request.
            var skins = model.GetComponentsInChildren<SkinnedMeshRenderer>(false);
            bakedSkins = new (SkinnedMeshRenderer, Mesh, GameObject)[skins.Length];
            for (int i = 0; i < skins.Length; i++)
            {
                var skin = skins[i];
                var display = new GameObject("Sampled skin", typeof(MeshFilter), typeof(MeshRenderer))
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
                display.transform.SetParent(skin.transform, false);
                var mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                display.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = display.GetComponent<MeshRenderer>();
                renderer.sharedMaterials = skin.sharedMaterials;
                renderer.shadowCastingMode = skin.shadowCastingMode;
                renderer.receiveShadows = skin.receiveShadows;
                skin.forceRenderingOff = true;
                bakedSkins[i] = (skin, mesh, display);
            }

            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                var art = root.GetComponentInChildren<DungeonFloor>(true);
                if (!art) continue;
                var surface = art.transform.Find("Geometry/F05_static_0189");
                if (!surface || !surface.TryGetComponent(out portalSurface)) continue;
                portalProperties = new MaterialPropertyBlock();
                portalSurface.GetPropertyBlock(portalProperties);
                var dormant = new MaterialPropertyBlock();
                portalSurface.GetPropertyBlock(dormant);
                dormant.SetColor("_BaseColor", new Color(.22f, .30f, .26f));
                dormant.SetColor("_EmissionColor", Color.black);
                portalSurface.SetPropertyBlock(dormant);
                break;
            }
        }

        void OnDisable() => ReleasePose();

        public void ReleasePose()
        {
            if (poseGraph.IsValid()) poseGraph.Destroy();
            if (portalSurface) portalSurface.SetPropertyBlock(portalProperties);
            if (bakedSkins == null) return;
            foreach (var part in bakedSkins)
            {
                if (part.skin) part.skin.forceRenderingOff = false;
                if (Application.isPlaying)
                {
                    Destroy(part.display);
                    Destroy(part.mesh);
                }
                else
                {
                    DestroyImmediate(part.display);
                    DestroyImmediate(part.mesh);
                }
            }
            bakedSkins = null;
        }

        static float Ease(float start, float end, float t) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, end, t));

        static float Yaw(float t)
        {
            for (int i = 1; i < Facing.Length; i++)
                if (t <= Facing[i].time)
                    return Mathf.LerpAngle(Facing[i - 1].yaw, Facing[i].yaw, Ease(Facing[i - 1].time, Facing[i].time, t));
            return Facing[Facing.Length - 1].yaw;
        }

        static void Door(LocationMotion motion, float open)
        {
            Vector3 axis = motion.transform.parent ? motion.transform.parent.InverseTransformDirection(Vector3.up) : Vector3.up;
            var rotation = Quaternion.AngleAxis(90f * open, axis) * motion.closedLocalRotation;
            motion.transform.SetLocalPositionAndRotation(motion.closedLocalPosition, rotation);
        }
    }
}
