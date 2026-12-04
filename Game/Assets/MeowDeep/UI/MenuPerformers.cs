using UnityEngine;
using UnityEngine.InputSystem;

namespace MeowDeep
{
    public sealed class MenuPerformers
    {
        // Lead, left, right: the same coat indices used by the guild wardrobe.
        static readonly int[] MenuCoats = { 0, 4, 5 };
        readonly Transform[] cats=new Transform[3];
        readonly Vector3[] origins=new Vector3[3];
        readonly Quaternion[] facing=new Quaternion[3];
        readonly Animator leadAnimator;
        readonly Transform head, chest, leftEye, rightEye;
        readonly Camera camera;
        Vector2 eyes, face, torso;
        Quaternion headBase, chestBase, leftEyeBase, rightEyeBase;
        bool posed;
        float phase;
        MenuPerformers()
        {
            for(int i=0;i<3;i++)
            {
                cats[i]=GameObject.Find("MenuCat"+(i+1))?.transform;
                if(!cats[i]) continue;
                var appearance = cats[i].GetComponent<CatAppearance>();
                if (appearance) appearance.SetCoat(MenuCoats[i], cats[i].GetComponentsInChildren<Renderer>(true), null);
                origins[i]=cats[i].localPosition; facing[i]=cats[i].localRotation;
            }
            if (!cats[0]) return;
            leadAnimator = cats[0].GetComponentInChildren<Animator>();
            camera = Camera.main;
            var rig = cats[0].GetComponentInChildren<ActorRagdollRig>();
            if (!rig || !rig.head) return;
            head = rig.head;
            chest = rig.chest;
            foreach (var bone in head.GetComponentsInChildren<Transform>(true))
            {
                if (bone.name == "Eye.L") leftEye = bone;
                if (bone.name == "Eye.R") rightEye = bone;
            }
        }
        public static MenuPerformers Locate()=>new MenuPerformers();
        public void React(int focus)
        {
            if (!leadAnimator) return;
            string state = focus == 0 || focus == 2 || focus == 3 ? "Joy" : focus == 5 ? "Sad" : "Idle";
            leadAnimator.CrossFadeInFixedTime(state, .12f, 0, 0f);
        }
        public void Tick()
        {
            if (posed)
            {
                head.localRotation = headBase;
                if (chest) chest.localRotation = chestBase;
                if (leftEye) leftEye.localRotation = leftEyeBase;
                if (rightEye) rightEye.localRotation = rightEyeBase;
                posed = false;
            }
            phase+=Time.unscaledDeltaTime;
            for(int i=0;i<cats.Length;i++)
            {
                var cat=cats[i]; if(!cat) continue;
                float sway=Mathf.Sin(phase*(.85f+i*.19f)+2.1f*i);
                Vector3 p=origins[i]+Vector3.up*(sway*.025f);
                Quaternion rotation=Quaternion.Euler(0,sway*(2.2f+i),sway*(1.4f+i*.6f));
                cat.localPosition=p; cat.localRotation=facing[i]*rotation;
            }
        }
        public void Aim(bool active)
        {
            if (!head || !camera || posed) return;
            var target = Vector2.zero;
            if (active && Mouse.current != null)
            {
                var pointer = Mouse.current.position.ReadValue();
                if (camera.pixelRect.Contains(pointer))
                {
                    var eyeCenter = leftEye && rightEye ? (leftEye.position + rightEye.position) * .5f : head.position;
                    var from = camera.WorldToViewportPoint(eyeCenter);
                    var to = camera.ScreenToViewportPoint(pointer);
                    var delta = to - from;
                    float horizontal = delta.x < 0f ? from.x : 1f - from.x;
                    float vertical = delta.y < 0f ? from.y : 1f - from.y;
                    target = new Vector2(Mathf.Clamp(delta.x / Mathf.Max(.1f, horizontal), -1f, 1f),
                        Mathf.Clamp(delta.y / Mathf.Max(.1f, vertical), -1f, 1f));
                }
            }
            eyes = Follow(eyes, target, 20f);
            face = Follow(face, new Vector2(Beyond(target.x, .10f), Beyond(target.y, .13f)), 8f);
            torso = Follow(torso, new Vector2(Beyond(target.x, .57f), 0), 4f);
            headBase = head.localRotation;
            if (chest) chestBase = chest.localRotation;
            if (leftEye) leftEyeBase = leftEye.localRotation;
            if (rightEye) rightEyeBase = rightEye.localRotation;
            Turn(chest, torso * 13f);
            Turn(head, Vector2.Scale(face, new Vector2(19f, 12f)));
            Turn(leftEye, eyes * 10f);
            Turn(rightEye, eyes * 10f);
            posed = true;
        }

        static Vector2 Follow(Vector2 current, Vector2 target, float speed) =>
            Vector2.Lerp(current, target, 1 - Mathf.Exp(-Time.unscaledDeltaTime * speed));

        static float Beyond(float value, float threshold) =>
            Mathf.Sign(value) * Mathf.InverseLerp(threshold, 1, Mathf.Abs(value));

        void Turn(Transform bone, Vector2 angles)
        {
            if (!bone) return;
            bone.rotation = Quaternion.AngleAxis(-angles.x, Vector3.up) *
                Quaternion.AngleAxis(angles.y, camera.transform.right) * bone.rotation;
        }
    }
}
