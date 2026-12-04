
using Meowdeep.LevelAssets;
using UnityEngine;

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

        static readonly Vector3 Start = new Vector3(47.55f, .035f, 1.32f);
        static readonly Vector3 One = new Vector3(48.54f, .035f, 6.52f);
        static readonly Vector3 Two = new Vector3(48.54f, .035f, 8.05f);
        static readonly Vector3 Three = new Vector3(48.54f, .035f, 9.59f);
        static readonly Vector3 Farewell = new Vector3(47.95f, .035f, 8.93f);
        static readonly Vector3 Turn = new Vector3(48.05f, .035f, -2.69f);
        static readonly Vector3 Outside = new Vector3(53.55f, .035f, -2.69f);
        static readonly Vector3 Panel = new Vector3(49.85f, 1.63f, 8.47f);

        static readonly (float from, float to, Vector3 start, Vector3 end)[] Walks =
        {
            (1.75f, 5.10f, Start, One),
            (6.25f, 7.42f, One, Two),
            (8.47f, 9.65f, Two, Three),
            (10.55f, 11.24f, Three, Farewell),
            (13.05f, 19.05f, Farewell, Turn),
            (19.05f, 21.35f, Turn, Outside)
        };
        static readonly (float time, float yaw)[] Facing =
        {
            (0, 11), (4.8f, 11), (5.38f, 90), (5.91f, 90), (6.27f, 0),
            (7.42f, 0), (7.78f, 90), (8.13f, 90), (8.49f, 0),
            (9.65f, 0), (9.98f, 90), (10.42f, 90), (10.72f, 218), (11.24f, 218),
            (11.67f, 180), (18.65f, 180), (19.28f, 90), (24f, 90)
        };

        Transform[] bones;
        Vector3[] walkPositions;
        Quaternion[] walkRotations;
        Vector3 modelPosition, modelScale;
        Quaternion modelRotation;
        bool started;

        public void Sample(float elapsed)
        {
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
            head.rotation = Quaternion.AngleAxis(25f * (Ease(11.86f, 12.22f, t) -
                Ease(12.55f, 13.02f, t)), king.right) * head.rotation;

            Door(entrance, 1f);
            Door(outside, Ease(18.92f, 19.68f, t) - Ease(21.32f, 22.0f, t));
            float reset = Ease(21.4f, 21.9f, t);
            handles[0].SetOpenFraction(Ease(5.50f, 5.73f, t) * (1f - reset));
            handles[1].SetOpenFraction(Ease(7.83f, 8.06f, t) * (1f - reset));
            handles[2].SetOpenFraction(Ease(10.03f, 10.27f, t) * (1f - reset));

            Vector3 eye = Vector3.Lerp(new Vector3(38.05f, 1.28f, .35f), new Vector3(41.45f, 1.36f, .80f),
                Ease(.32f, 2.65f, t));
            eye += new Vector3(2.75f, .02f, 2.60f) * Ease(2.8f, 5.9f, t);
            eye += new Vector3(.88f, .03f, 1.14f) * Ease(6.1f, 10.3f, t);
            eye -= new Vector3(.74f, .04f, 1.22f) * Ease(13f, 20.65f, t);
            Vector3 focus = feet + new Vector3(.20f, 1.28f, .24f);
            float panelFocus = Ease(4.15f, 5.34f, t) - Ease(10.36f, 11.12f, t);
            focus += new Vector3(.58f, .31f, .22f) * panelFocus;
            focus = Vector3.Lerp(focus, new Vector3(50.85f, 1.42f, -2.63f), Ease(20.32f, 21.25f, t));
            focus = Vector3.Lerp(focus, Panel, Ease(21.65f, 22.54f, t));
            cameraView.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(focus - eye, Vector3.up));
            cameraView.fieldOfView = 61f - 23f * (Ease(2.55f, 4.85f, t) - Ease(21.7f, 23.68f, t));
        }

        void Pose(float t, float travelled, float stride)
        {
            if (!started)
            {
                started = true;
                bones = model.GetComponentsInChildren<Transform>(true);
                walkPositions = new Vector3[bones.Length];
                walkRotations = new Quaternion[bones.Length];
                modelPosition = model.localPosition;
                modelRotation = model.localRotation;
                modelScale = model.localScale;
            }
            walk.SampleAnimation(model.gameObject, Mathf.Repeat(travelled / 1.9f * walk.length, walk.length));
            for (int i = 1; i < bones.Length; i++)
            {
                walkPositions[i] = bones[i].localPosition;
                walkRotations[i] = bones[i].localRotation;
            }
            idle.SampleAnimation(model.gameObject, Mathf.Repeat(t, idle.length));
            for (int i = 1; i < bones.Length; i++)
            {
                bones[i].localPosition = Vector3.Lerp(bones[i].localPosition, walkPositions[i], stride);
                bones[i].localRotation = Quaternion.Slerp(bones[i].localRotation, walkRotations[i], stride);
            }
            model.SetLocalPositionAndRotation(modelPosition, modelRotation);
            model.localScale = modelScale;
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
